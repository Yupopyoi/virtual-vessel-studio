"""Writes the small FBX files that test the FBX loader (VRChat avatar import detailed design 14).

The files are ASCII FBX 7.4, made by this script so they can be kept in the repository under the
project's license. Each file holds the same scene in a different coordinate system, so a loader that
converts axes and units like Unity gives the same world positions for both.

The scene:
    Armature (Null)
        Hips > Spine > Chest > Neck > Head > Hair > Tip, and Hair (two siblings with the same name)
                                      Head > Prop (a mesh with a geometric translation)
                       Chest > UpperArm.L (rotated) > LowerArm.L > Tip (the same name under another parent), Hand.L
                       Chest > UpperArm.R (rotated) > LowerArm.R > Hand.R
    Body (a box mesh skinned to Hips, Spine, and Chest, with two materials and blend shapes
          "Smile", which has an in-between shape at 50, and "Blink")
    A take "Take 001" of one second at 30 frames a second, for the animation reader: UpperArm.L turns about
    the front axis from its rest (-30 degrees) to 60 degrees, and Hips rises from 100 to 110 cm, both linearly.

Run with: python tests/samples/fbx/make_test_fbx.py
"""

import math
import os

# Bones in the Y-up, centimeter space of the first file: name, parent, local translation, local rotation
# about one axis (axis index, degrees). Parents come before children.
BONES = [
    ("Hips", "Armature", (0.0, 100.0, 0.0), None),
    ("Spine", "Hips", (0.0, 10.0, 0.0), None),
    ("Chest", "Spine", (0.0, 15.0, 0.0), None),
    ("Neck", "Chest", (0.0, 20.0, 0.0), None),
    ("Head", "Neck", (0.0, 10.0, 0.0), None),
    ("Hair", "Head", (0.0, 5.0, 0.0), None),
    ("Hair", "Head", (0.0, 5.0, 2.0), None),
    ("Tip", "Hair", (0.0, 3.0, 0.0), None),
    ("UpperArm.L", "Chest", (5.0, 15.0, 0.0), (2, -30.0)),
    ("LowerArm.L", "UpperArm.L", (25.0, 0.0, 0.0), None),
    ("Tip", "LowerArm.L", (25.0, 0.0, 0.0), None),
    ("Hand.L", "LowerArm.L", (25.0, 0.0, 0.0), None),
    ("UpperArm.R", "Chest", (-5.0, 15.0, 0.0), (2, 30.0)),
    ("LowerArm.R", "UpperArm.R", (-25.0, 0.0, 0.0), None),
    ("Hand.R", "LowerArm.R", (-25.0, 0.0, 0.0), None),
]

# The box of the Body mesh: x and z from -10 to 10, y from 90 to 130.
BOX_VERTICES = [
    (-10.0, 90.0, 10.0), (10.0, 90.0, 10.0), (10.0, 130.0, 10.0), (-10.0, 130.0, 10.0),
    (-10.0, 90.0, -10.0), (10.0, 90.0, -10.0), (10.0, 130.0, -10.0), (-10.0, 130.0, -10.0),
]

# Counter-clockwise seen from outside, as FBX expects; with the material of each face (1 = Skin on top).
BOX_FACES = [
    ((0, 1, 2, 3), (0.0, 0.0, 1.0), 0),
    ((5, 4, 7, 6), (0.0, 0.0, -1.0), 0),
    ((4, 0, 3, 7), (-1.0, 0.0, 0.0), 0),
    ((1, 5, 6, 2), (1.0, 0.0, 0.0), 0),
    ((3, 2, 6, 7), (0.0, 1.0, 0.0), 1),
    ((4, 5, 1, 0), (0.0, -1.0, 0.0), 0),
]

# Bone weights per vertex: the bottom follows Hips, the top mostly Chest.
BOX_WEIGHTS = {
    "Hips": {0: 1.0, 1: 1.0, 4: 1.0, 5: 1.0},
    "Spine": {2: 0.25, 3: 0.25, 6: 0.25, 7: 0.25},
    "Chest": {2: 0.75, 3: 0.75, 6: 0.75, 7: 0.75},
}

# The Prop mesh: one triangle under Head, with a geometric translation that would apply to it only. Unity's
# importer leaves geometric transforms out, and so does the loader.
PROP_TRANSLATION = (0.0, 5.0, 0.0)
PROP_GEOMETRIC_TRANSLATION = (0.0, 0.0, 3.0)
PROP_VERTICES = [(-1.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 2.0, 0.0)]

TOP = (2, 3, 6, 7)

# The take: per bone, the local translation or rotation (about one axis) at its first and last key.
TAKE_NAME = "Take 001"
TAKE_SECONDS = 1.0
TAKE_ROTATIONS = {"UpperArm.L": (2, -30.0, 60.0)}
TAKE_TRANSLATIONS = {"Hips": ((0.0, 100.0, 0.0), (0.0, 110.0, 0.0))}

# FBX's time unit: ticks a second.
KTIME_PER_SECOND = 46186158000


class Space:
    """A coordinate system to write the scene in, from the Y-up centimeter space above."""

    def __init__(self, name, up_axis, front_axis, front_sign, unit_scale_factor, convert):
        self.name = name
        self.up_axis = up_axis
        self.front_axis = front_axis
        self.front_sign = front_sign
        # FBX's UnitScaleFactor: centimeters per file unit.
        self.unit_scale_factor = unit_scale_factor
        self._convert = convert

    def point(self, p):
        x, y, z = self._convert(p)
        s = 1.0 / self.unit_scale_factor
        return (x * s, y * s, z * s)

    def direction(self, d):
        return self._convert(d)

    def rotation(self, rotation):
        """Euler degrees (X, Y, Z) for a rotation about one axis of the source space."""
        if rotation is None:
            return (0.0, 0.0, 0.0)
        axis, degrees = rotation
        unit = [0.0, 0.0, 0.0]
        unit[axis] = 1.0
        mapped = self._convert(tuple(unit))
        euler = [0.0, 0.0, 0.0]
        for i, value in enumerate(mapped):
            if value != 0.0:
                euler[i] = degrees * value
        return tuple(euler)


SPACES = [
    # Maya's default: Y up, right handed, centimeters.
    Space("test-rig-yup-cm", 1, 2, 1, 1.0, lambda p: p),
    # Z up with -Y to the front, right handed, meters: x stays, up goes to z, front (+z) goes to -y.
    Space("test-rig-zup-m", 2, 1, -1, 100.0, lambda p: (p[0], -p[2], p[1])),
]


def rotation_matrix(euler):
    """FBX's default order (XYZ): X is applied first, for column vectors."""
    rx, ry, rz = (math.radians(a) for a in euler)
    cx, sx, cy, sy, cz, sz = math.cos(rx), math.sin(rx), math.cos(ry), math.sin(ry), math.cos(rz), math.sin(rz)
    x = [[1, 0, 0], [0, cx, -sx], [0, sx, cx]]
    y = [[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]
    z = [[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]]
    return mul3(z, mul3(y, x))


def mul3(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)] for i in range(3)]


def matrix(rotation, translation):
    r = rotation_matrix(rotation)
    return [r[0] + [translation[0]], r[1] + [translation[1]], r[2] + [translation[2]], [0, 0, 0, 1]]


def mul4(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def rigid_inverse(m):
    r = [[m[j][i] for j in range(3)] for i in range(3)]
    t = [-sum(r[i][k] * m[k][3] for k in range(3)) for i in range(3)]
    return [r[0] + [t[0]], r[1] + [t[1]], r[2] + [t[2]], [0, 0, 0, 1]]


def column_major(m):
    return [m[row][col] for col in range(4) for row in range(4)]


def number(value):
    if abs(value) < 1e-12:
        value = 0.0
    text = repr(round(value, 10))
    return text[:-2] if text.endswith(".0") else text


def array(name, values, indent):
    pad = "\t" * indent
    return f"{pad}{name}: *{len(values)} {{\n{pad}\ta: {','.join(number(v) for v in values)}\n{pad}}}\n"


def properties(entries, indent):
    pad = "\t" * indent
    lines = [f"{pad}Properties70:  {{\n"]
    for entry in entries:
        lines.append(f"{pad}\tP: {entry}\n")
    lines.append(f"{pad}}}\n")
    return "".join(lines)


def vector_property(name, kind, value):
    return f'"{name}", "{kind}", "", "A",{",".join(number(v) for v in value)}'


def write_scene(space, folder):
    ids = iter(range(1000, 100000))
    objects = []
    connections = []

    def model(name, kind, translation, rotation, extra=()):
        node_id = next(ids)
        entries = [vector_property("Lcl Translation", "Lcl Translation", translation),
                   vector_property("Lcl Rotation", "Lcl Rotation", rotation)]
        entries.extend(extra)
        objects.append(f'\tModel: {node_id}, "Model::{name}", "{kind}" {{\n\t\tVersion: 232\n'
                       + properties(entries, 2) + '\t\tShading: T\n\t\tCulling: "CullingOff"\n\t}\n')
        if kind in ("LimbNode", "Null"):
            attribute = next(ids)
            objects.append(f'\tNodeAttribute: {attribute}, "NodeAttribute::", "{kind}" {{\n'
                           f'\t\tTypeFlags: "{"Skeleton" if kind == "LimbNode" else "Null"}"\n\t}}\n')
            connections.append(("OO", attribute, node_id))
        return node_id

    root_id = 0
    armature = model("Armature", "Null", (0, 0, 0), (0, 0, 0))
    connections.append(("OO", armature, root_id))

    # Bones, with their global matrices in the file's space for the bind pose.
    bone_ids = {}
    bone_globals = {"Armature": matrix((0, 0, 0), (0, 0, 0))}
    parent_ids = {"Armature": armature}
    first_ids = {}
    for name, parent, translation, rotation in BONES:
        local_t = space.point(translation)
        local_r = space.rotation(rotation)
        node_id = model(name, "LimbNode", local_t, local_r)
        connections.append(("OO", node_id, parent_ids[parent]))
        parent_ids.setdefault(name, node_id)
        first_ids.setdefault(name, node_id)
        bone_globals.setdefault(name, mul4(bone_globals[parent], matrix(local_r, local_t)))
        bone_ids.setdefault(name, node_id)

    # Materials, shared by both meshes.
    material_ids = {}
    for name, color in (("Cloth", (0.2, 0.4, 0.8)), ("Skin", (1.0, 0.8, 0.7))):
        material_id = next(ids)
        material_ids[name] = material_id
        objects.append(f'\tMaterial: {material_id}, "Material::{name}", "" {{\n\t\tVersion: 102\n'
                       '\t\tShadingModel: "lambert"\n\t\tMultiLayer: 0\n'
                       + properties([f'"DiffuseColor", "Color", "", "A",{",".join(number(c) for c in color)}'], 2)
                       + "\t}\n")

    # Body: the skinned box.
    body = model("Body", "Mesh", (0, 0, 0), (0, 0, 0))
    connections.append(("OO", body, root_id))
    connections.append(("OO", material_ids["Cloth"], body))
    connections.append(("OO", material_ids["Skin"], body))
    body_geometry = next(ids)
    vertices = [c for p in BOX_VERTICES for c in space.point(p)]
    polygon_indices = []
    normals = []
    uvs = []
    uv_indices = []
    materials = []
    corner_uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for face, normal, material in BOX_FACES:
        for corner, index in enumerate(face):
            polygon_indices.append(index if corner < len(face) - 1 else -index - 1)
            normals.extend(space.direction(normal))
            uv_indices.append(corner)
        materials.append(material)
    for uv in corner_uvs:
        uvs.extend(uv)
    objects.append(
        f'\tGeometry: {body_geometry}, "Geometry::Body", "Mesh" {{\n'
        + array("Vertices", vertices, 2) + array("PolygonVertexIndex", polygon_indices, 2)
        + "\t\tGeometryVersion: 124\n"
        + '\t\tLayerElementNormal: 0 {\n\t\t\tVersion: 102\n\t\t\tName: ""\n'
        + '\t\t\tMappingInformationType: "ByPolygonVertex"\n\t\t\tReferenceInformationType: "Direct"\n'
        + array("Normals", normals, 3) + "\t\t}\n"
        + '\t\tLayerElementUV: 0 {\n\t\t\tVersion: 101\n\t\t\tName: "UVMap"\n'
        + '\t\t\tMappingInformationType: "ByPolygonVertex"\n\t\t\tReferenceInformationType: "IndexToDirect"\n'
        + array("UV", uvs, 3) + array("UVIndex", uv_indices, 3) + "\t\t}\n"
        + '\t\tLayerElementMaterial: 0 {\n\t\t\tVersion: 101\n\t\t\tName: ""\n'
        + '\t\t\tMappingInformationType: "ByPolygon"\n\t\t\tReferenceInformationType: "IndexToDirect"\n'
        + array("Materials", materials, 3) + "\t\t}\n"
        + "\t\tLayer: 0 {\n\t\t\tVersion: 100\n"
        + '\t\t\tLayerElement:  {\n\t\t\t\tType: "LayerElementNormal"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n'
        + '\t\t\tLayerElement:  {\n\t\t\t\tType: "LayerElementMaterial"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n'
        + '\t\t\tLayerElement:  {\n\t\t\t\tType: "LayerElementUV"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n'
        + "\t\t}\n\t}\n")
    connections.append(("OO", body_geometry, body))

    # The skin: one cluster per bone. The mesh is at the origin, so Transform is the inverse of the bone's
    # global matrix (geometry to bone) and TransformLink is the bone's global matrix.
    skin = next(ids)
    objects.append(f'\tDeformer: {skin}, "Deformer::", "Skin" {{\n\t\tVersion: 101\n\t\tLink_DeformAcuracy: 50\n\t}}\n')
    connections.append(("OO", skin, body_geometry))
    for bone, weights in BOX_WEIGHTS.items():
        cluster = next(ids)
        indexes = sorted(weights)
        link = bone_globals[bone]
        objects.append(
            f'\tDeformer: {cluster}, "SubDeformer::", "Cluster" {{\n\t\tVersion: 100\n\t\tUserData: "", ""\n'
            + array("Indexes", indexes, 2) + array("Weights", [weights[i] for i in indexes], 2)
            + array("Transform", column_major(rigid_inverse(link)), 2)
            + array("TransformLink", column_major(link), 2) + "\t}\n")
        connections.append(("OO", cluster, skin))
        connections.append(("OO", bone_ids[bone], cluster))

    # Blend shapes: Smile lifts the top by 2 cm at full weight and by 1 cm at its in-between (50);
    # Blink moves vertex 0 to the front by 1 cm.
    blend = next(ids)
    objects.append(f'\tDeformer: {blend}, "Deformer::Shapes", "BlendShape" {{\n\t\tVersion: 100\n\t}}\n')
    connections.append(("OO", blend, body_geometry))

    def channel(name, shapes):
        channel_id = next(ids)
        weights = [w for w, _, _ in shapes]
        objects.append(f'\tDeformer: {channel_id}, "SubDeformer::{name}", "BlendShapeChannel" {{\n'
                       '\t\tVersion: 100\n\t\tDeformPercent: 0\n' + array("FullWeights", weights, 2) + "\t}\n")
        connections.append(("OO", channel_id, blend))
        for _, shape_name, offsets in shapes:
            shape = next(ids)
            indexes = sorted(offsets)
            deltas = [c for i in indexes for c in space.direction(offsets[i])]
            deltas = [d / space.unit_scale_factor for d in deltas]
            objects.append(f'\tGeometry: {shape}, "Geometry::{shape_name}", "Shape" {{\n\t\tVersion: 100\n'
                           + array("Indexes", indexes, 2) + array("Vertices", deltas, 2)
                           + array("Normals", [0.0] * len(deltas), 2) + "\t}\n")
            connections.append(("OO", shape, channel_id))

    channel("Smile", [(50.0, "Smile50", {i: (0.0, 1.0, 0.0) for i in TOP}),
                      (100.0, "Smile", {i: (0.0, 2.0, 0.0) for i in TOP})])
    channel("Blink", [(100.0, "Blink", {0: (0.0, 0.0, 1.0)})])

    # Prop: an unskinned triangle under Head.
    prop = model("Prop", "Mesh", space.point(PROP_TRANSLATION), (0, 0, 0),
                 [vector_property("GeometricTranslation", "Vector3D", space.point(PROP_GEOMETRIC_TRANSLATION))])
    connections.append(("OO", prop, first_ids["Head"]))
    connections.append(("OO", material_ids["Cloth"], prop))
    prop_geometry = next(ids)
    prop_normal = space.direction((0.0, 0.0, 1.0))
    objects.append(
        f'\tGeometry: {prop_geometry}, "Geometry::Prop", "Mesh" {{\n'
        + array("Vertices", [c for p in PROP_VERTICES for c in space.point(p)], 2)
        + array("PolygonVertexIndex", [0, 1, -3], 2) + "\t\tGeometryVersion: 124\n"
        + '\t\tLayerElementNormal: 0 {\n\t\t\tVersion: 102\n\t\t\tName: ""\n'
        + '\t\t\tMappingInformationType: "ByPolygonVertex"\n\t\t\tReferenceInformationType: "Direct"\n'
        + array("Normals", list(prop_normal) * 3, 3) + "\t\t}\n"
        + '\t\tLayerElementMaterial: 0 {\n\t\t\tVersion: 101\n\t\t\tName: ""\n'
        + '\t\t\tMappingInformationType: "AllSame"\n\t\t\tReferenceInformationType: "IndexToDirect"\n'
        + array("Materials", [0], 3) + "\t\t}\n"
        + "\t\tLayer: 0 {\n\t\t\tVersion: 100\n"
        + '\t\t\tLayerElement:  {\n\t\t\t\tType: "LayerElementNormal"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n'
        + '\t\t\tLayerElement:  {\n\t\t\t\tType: "LayerElementMaterial"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n'
        + "\t\t}\n\t}\n")
    connections.append(("OO", prop_geometry, prop))

    # The take: a stack with one layer, and per animated property a curve node with a linear curve per axis.
    stop = round(TAKE_SECONDS * KTIME_PER_SECOND)
    stack = next(ids)
    objects.append(f'\tAnimationStack: {stack}, "AnimStack::{TAKE_NAME}", "" {{\n'
                   + properties(['"LocalStart", "KTime", "Time", "",0', f'"LocalStop", "KTime", "Time", "",{stop}',
                                 '"ReferenceStart", "KTime", "Time", "",0', f'"ReferenceStop", "KTime", "Time", "",{stop}'], 2)
                   + "\t}\n")
    layer = next(ids)
    objects.append(f'\tAnimationLayer: {layer}, "AnimLayer::BaseLayer", "" {{\n\t}}\n')
    connections.append(("OO", layer, stack))

    def animate(bone, prop, short, first, last):
        node = next(ids)
        objects.append(f'\tAnimationCurveNode: {node}, "AnimCurveNode::{short}", "" {{\n'
                       + properties([f'"d|{axis}", "Number", "", "A",{number(first[i])}'
                                     for i, axis in enumerate("XYZ")], 2) + "\t}\n")
        connections.append(("OO", node, layer))
        connections.append(("OP", node, first_ids[bone], prop))
        for i, axis in enumerate("XYZ"):
            curve = next(ids)
            objects.append(f'\tAnimationCurve: {curve}, "AnimCurve::", "" {{\n\t\tDefault: {number(first[i])}\n'
                           "\t\tKeyVer: 4009\n" + array("KeyTime", [0, stop], 2)
                           + array("KeyValueFloat", [first[i], last[i]], 2)
                           + array("KeyAttrFlags", [4], 2) + array("KeyAttrDataFloat", [0, 0, 0, 0], 2)
                           + array("KeyAttrRefCount", [2], 2) + "\t}\n")
            connections.append(("OP", curve, node, f"d|{axis}"))

    for bone, (axis, first, last) in TAKE_ROTATIONS.items():
        animate(bone, "Lcl Rotation", "R", space.rotation((axis, first)), space.rotation((axis, last)))
    for bone, (first, last) in TAKE_TRANSLATIONS.items():
        animate(bone, "Lcl Translation", "T", space.point(first), space.point(last))

    header = (
        "; FBX 7.4.0 project file\n"
        "; Made by tests/samples/fbx/make_test_fbx.py for the FBX loader tests. Apache License 2.0.\n"
        "; ----------------------------------------------------\n\n"
        "FBXHeaderExtension:  {\n\tFBXHeaderVersion: 1003\n\tFBXVersion: 7400\n"
        '\tCreator: "Virtual Vessel Studio test generator"\n}\n'
        "GlobalSettings:  {\n\tVersion: 1000\n"
        + properties([
            f'"UpAxis", "int", "Integer", "",{space.up_axis}',
            '"UpAxisSign", "int", "Integer", "",1',
            f'"FrontAxis", "int", "Integer", "",{space.front_axis}',
            f'"FrontAxisSign", "int", "Integer", "",{space.front_sign}',
            '"CoordAxis", "int", "Integer", "",0',
            '"CoordAxisSign", "int", "Integer", "",1',
            f'"OriginalUpAxis", "int", "Integer", "",{space.up_axis}',
            '"OriginalUpAxisSign", "int", "Integer", "",1',
            f'"UnitScaleFactor", "double", "Number", "",{number(space.unit_scale_factor)}',
            f'"OriginalUnitScaleFactor", "double", "Number", "",{number(space.unit_scale_factor)}',
            # 30 frames a second (FBX's eFrames30).
            '"TimeMode", "enum", "", "",6',
        ], 1)
        + "}\n"
        'Documents:  {\n\tCount: 1\n\tDocument: 1, "", "Scene" {\n\t\tRootNode: 0\n\t}\n}\n'
        "References:  {\n}\n")
    # Autodesk's FBX SDK (Unity's importer) reads only the object types declared here, with their counts.
    kinds = {}
    for text in objects:
        kind = text.split(":", 1)[0].strip()
        kinds[kind] = kinds.get(kind, 0) + 1
    definitions = f"Definitions:  {{\n\tVersion: 100\n\tCount: {sum(kinds.values()) + 1}\n"
    definitions += '\tObjectType: "GlobalSettings" {\n\t\tCount: 1\n\t}\n'
    for kind, count in kinds.items():
        definitions += f'\tObjectType: "{kind}" {{\n\t\tCount: {count}\n\t}}\n'
    definitions += "}\n"
    body_text = definitions + "Objects:  {\n" + "".join(objects) + "}\n"
    connection_text = "Connections:  {\n" + "".join(
        f'\tC: "{c[0]}",{c[1]},{c[2]}' + (f', "{c[3]}"' if len(c) > 3 else "") + "\n" for c in connections) + "}\n"

    path = os.path.join(folder, space.name + ".fbx")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(header + body_text + connection_text)
    return path


def main():
    folder = os.path.dirname(os.path.abspath(__file__))
    for space in SPACES:
        print(write_scene(space, folder))


if __name__ == "__main__":
    main()
