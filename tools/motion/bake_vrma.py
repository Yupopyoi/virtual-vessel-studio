"""Makes a VRM animation (.vrma) of the app's own from rotations baked from a tracking recording.

python -I tools/motion/bake_vrma.py <baked.json> <motion.vrma> [--return-seconds 0.8]

The JSON comes from tools/unity/bake-motion.ps1 (avatar detailed design 7.12): per VRM humanoid bone, its place at
rest and a rotation per frame from the reference pose in the avatar root's space, in Unity's axes. The upper body is
kept; the legs are left out, as the camera did not see them, so they stand still under the hips during the motion.
With --return-seconds the motion ends by easing back to its first pose, so a movement cut from a longer recording
ends where it began. Uses only the standard library.
"""
import argparse
import json
import math
import struct

FRAMES_PER_SECOND = 30.0

# The VRM 1.0 humanoid's parents (VRMC_vrm humanoid); a bone missing from the bake hangs from its nearest ancestor.
PARENTS = {
    'spine': 'hips', 'chest': 'spine', 'upperChest': 'chest', 'neck': 'upperChest', 'head': 'neck',
    'leftShoulder': 'upperChest', 'leftUpperArm': 'leftShoulder', 'leftLowerArm': 'leftUpperArm', 'leftHand': 'leftLowerArm',
    'rightShoulder': 'upperChest', 'rightUpperArm': 'rightShoulder', 'rightLowerArm': 'rightUpperArm', 'rightHand': 'rightLowerArm',
}
for side in ('left', 'right'):
    for finger, first in (('Thumb', 'Metacarpal'), ('Index', 'Proximal'), ('Middle', 'Proximal'), ('Ring', 'Proximal'), ('Little', 'Proximal')):
        joints = ['Metacarpal', 'Proximal', 'Distal'] if finger == 'Thumb' else ['Proximal', 'Intermediate', 'Distal']
        parent = side + 'Hand'
        for joint in joints:
            name = side + finger + joint
            PARENTS[name] = parent
            parent = name

LEFT_OUT = {'leftUpperLeg', 'leftLowerLeg', 'leftFoot', 'leftToes', 'rightUpperLeg', 'rightLowerLeg', 'rightFoot', 'rightToes'}


def multiply(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def inverse(q):
    return (-q[0], -q[1], -q[2], q[3])


def normalized(q):
    n = math.sqrt(sum(c * c for c in q)) or 1.0
    return tuple(c / n for c in q)


def slerp(a, b, t):
    dot = sum(x * y for x, y in zip(a, b))
    if dot < 0:
        b = tuple(-c for c in b)
        dot = -dot
    if dot > 0.9995:
        return normalized(tuple(x + ((y - x) * t) for x, y in zip(a, b)))
    theta = math.acos(dot)
    s = math.sin(theta)
    return tuple(((math.sin((1 - t) * theta) * x) + (math.sin(t * theta) * y)) / s for x, y in zip(a, b))


def to_gltf_rotation(q):
    """Unity (left-handed, the avatar facing +Z) to glTF: the reverse of the app's reader, a reflection through X."""
    return (q[0], -q[1], -q[2], q[3])


def to_gltf_position(p):
    return (-p[0], p[1], p[2])


def with_return(rotations, seconds):
    """The frames, then easing from the last pose back to the first over the given seconds."""
    count = int(round(seconds * FRAMES_PER_SECOND))
    if count <= 0 or not rotations:
        return rotations
    first, last = rotations[0], rotations[-1]
    added = []
    for i in range(1, count + 1):
        t = i / count
        eased = t * t * (3 - (2 * t))
        added.append(slerp(last, first, eased))
    return rotations + added


def present_parent(name, bones):
    parent = PARENTS.get(name)
    while parent is not None and parent not in bones:
        parent = PARENTS.get(parent)
    return parent


def build(baked, return_seconds):
    bones = {name: bone for name, bone in baked['bones'].items() if name not in LEFT_OUT}
    if 'hips' not in bones:
        raise SystemExit('The bake has no hips.')

    names = ['hips'] + sorted(n for n in bones if n != 'hips')
    index = {name: i for i, name in enumerate(names)}
    frames = None
    world = {}
    for name in names:
        rotations = [normalized(tuple(q)) for q in bones[name]['rotations']]
        # The hips hold still: their recorded turn came from the tracking idle, whose movement of the hips is not baked.
        if name == 'hips':
            rotations = [(0.0, 0.0, 0.0, 1.0)] * len(rotations)
        world[name] = [to_gltf_rotation(q) for q in with_return(rotations, return_seconds)]
        frames = len(world[name])

    binary = bytearray()
    views, accessors, samplers, channels = [], [], [], []

    def accessor(values, kind, count, minmax=False):
        offset = len(binary)
        binary.extend(struct.pack('<%df' % len(values), *values))
        views.append({'buffer': 0, 'byteOffset': offset, 'byteLength': len(values) * 4})
        entry = {'bufferView': len(views) - 1, 'componentType': 5126, 'count': count, 'type': kind}
        if minmax:
            entry['min'] = [min(values)]
            entry['max'] = [max(values)]
        accessors.append(entry)
        return len(accessors) - 1

    times = accessor([i / FRAMES_PER_SECOND for i in range(frames)], 'SCALAR', frames, minmax=True)
    nodes = []
    for name in names:
        parent = present_parent(name, bones)
        rest = to_gltf_position(bones[name]['rest'])
        if parent is not None:
            above = to_gltf_position(bones[parent]['rest'])
            rest = tuple(a - b for a, b in zip(rest, above))
        node = {'name': name, 'translation': [round(c, 6) for c in rest]}
        children = [index[n] for n in names if present_parent(n, bones) == name]
        if children:
            node['children'] = children
        nodes.append(node)

        local = []
        for f in range(frames):
            q = world[name][f]
            if parent is not None:
                q = multiply(inverse(world[parent][f]), q)
            local.extend(normalized(q))
        output = accessor(local, 'VEC4', frames)
        samplers.append({'input': times, 'output': output, 'interpolation': 'LINEAR'})
        channels.append({'sampler': len(samplers) - 1, 'target': {'node': index[name], 'path': 'rotation'}})

    gltf = {
        'asset': {'version': '2.0', 'generator': 'Virtual Vessel Studio tools/motion/bake_vrma.py'},
        'scene': 0,
        'scenes': [{'nodes': [0]}],
        'nodes': nodes,
        'animations': [{'channels': channels, 'samplers': samplers}],
        'buffers': [{'byteLength': len(binary)}],
        'bufferViews': views,
        'accessors': accessors,
        'extensionsUsed': ['VRMC_vrm_animation'],
        'extensions': {'VRMC_vrm_animation': {
            'specVersion': '1.0',
            'humanoid': {'humanBones': {name: {'node': index[name]} for name in names}},
        }},
    }
    return glb(gltf, bytes(binary))


def glb(gltf, binary):
    text = json.dumps(gltf, separators=(',', ':')).encode('utf-8')
    text += b' ' * ((4 - (len(text) % 4)) % 4)
    binary += b'\0' * ((4 - (len(binary) % 4)) % 4)
    total = 12 + 8 + len(text) + 8 + len(binary)
    return (struct.pack('<III', 0x46546C67, 2, total)
            + struct.pack('<II', len(text), 0x4E4F534A) + text
            + struct.pack('<II', len(binary), 0x004E4942) + binary)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('baked')
    parser.add_argument('output')
    parser.add_argument('--return-seconds', type=float, default=0.0)
    args = parser.parse_args()
    with open(args.baked, encoding='utf-8') as f:
        baked = json.load(f)
    if abs(float(baked.get('framesPerSecond', FRAMES_PER_SECOND)) - FRAMES_PER_SECOND) > 1e-6:
        raise SystemExit('The bake must be 30 frames a second.')
    data = build(baked, args.return_seconds)
    with open(args.output, 'wb') as f:
        f.write(data)
    print(f'{args.output}: {len(data)} bytes')


if __name__ == '__main__':
    main()
