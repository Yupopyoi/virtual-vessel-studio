# VRChat Avatar Import Detailed Design

## 1. Purpose

This document defines the detailed design of loading VRChat avatars (unitypackage) entirely inside the application (system design 7.3, "Loading VRChat Avatars (unitypackage)"), and of avatar appearance settings (system design 7.15).

This document covers the following.

- Reading the contents of a unitypackage and listing the avatars in it
- FBX loading (ufbx), as a part shared with FBX avatars (system design 7.3)
- Human bone mapping, mouth shapes, blinks, gaze, expression candidates, and secondary motion (PhysBone → SpringBone)
- The appearance description and appearance settings (lilToon, MToon, and ones close to the VRChat standard shaders; Poiyomi approximated)
- Showing and hiding outfits that are included from the start (choosing which meshes are shown)
- Packages without avatar settings whose prefab shows a humanoid model, such as Unity-chan's (6.2, 6.8)

The following are out of scope and handled in later designs.

- Changing into separately sold outfits (Modular Avatar and similar)
- VRChat menu gimmicks, Contacts, and reproducing the Animator
- Automatic bone mapping for standalone FBX avatars without a unitypackage (the FBX loading part is built here)
- PSD images

Related system design: 7.2 to 7.4, 7.11 to 7.15, and 6.9 to 6.11 Data Root

Related detailed design: Avatar detailed design (`avatar.md`). This document defines one of its per-format loaders (`avatar.md` chapter 4) and the appearance settings.

History of decisions: decision record `docs/en/decisions/avatar-vrchat-import.md` (survey, the five-avatar check, computing the IDs that point at bones, licenses)

Prototype referenced: none. The five avatars checked (avatars A to E) are outside the repository and are not added to it, because the works' terms forbid redistribution.

### Overview

```mermaid
flowchart LR
    Pkg[".unitypackage (user's file)"] --> Import["AvatarImporter<br/>check and copy into the Data Root"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/"]
    Store --> L1

    subgraph Vrchat["VirtualVessel.Avatar.Vrchat"]
        L1["[1] VrchatAvatarLoader"] --> L2["[2] VRChat interpretation<br/>VrchatAvatarReader"]
        L1 --> L3["[3] Shader interpretation<br/>ShaderFamilies, VrchatMaterialLooks"]
    end
    subgraph UnityAssets["VirtualVessel.Avatar.UnityAssets"]
        L4["[4] UnityPackageReader<br/>UnityYaml / UnityFileId"]
    end
    subgraph Fbx["VirtualVessel.Avatar.Fbx"]
        L5["[5] FbxSceneLoader (ufbx)"]
    end

    L2 --> L4
    L3 --> L4
    L1 --> L5
    L1 --> Model["IAvatarModel<br/>Rig / Expressions / Appearance"]
    Model --> Ctrl["AvatarController (unchanged)"]
```

---

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Check a unitypackage, copy it into the Data Root, and register it | Avatar (`AvatarImporter`, with per-format checks added) |
| Extract a unitypackage and index Unity assets (GUID, path, YAML) | [4] `UnityPackageReader` |
| Read Unity's text format (YAML) | [4] `UnityYaml` |
| Compute the IDs settings use to point at bones (fileID) | [4] `UnityFileId` |
| Interpret the VRChat avatar descriptor, PhysBones, and constraints | [2] `VrchatAvatarReader`, `VrchatMotionSetup` |
| Build the appearance description from material values | [3] `ShaderFamilies` (telling the family), `VrchatMaterialLooks` (mapping the values) |
| Build Unity Meshes and Transforms from an FBX's shape and skeleton | [5] `FbxSceneLoader` (native: `VirtualVessel.Model.Native.dll`) |
| Combine [2] to [5] into one avatar | [1] `VrchatAvatarLoader` |
| Create materials from the appearance description and apply the user's settings | [1] (`VrchatLook` makes the materials; `VrchatAppearance` applies the user's changes) |
| The appearance settings screen | UI (the avatar card on the setup screen; `docs/en/ui/screens/setup.md`) |

---

## 3. Module Boundaries

- Everything is inside the Avatar module. Other modules use only `IAvatarService` (`avatar.md` chapter 3). VRChat, Unity asset, ufbx, and lilToon types do not leave Avatar.
- [4] (`VirtualVessel.Avatar.UnityAssets`) knows neither VRChat nor shaders, only Unity's file formats. It does not depend on UnityEngine either (`noEngineReferences`) and is tested as plain C#.
- [2] and [3] know only the names and meanings of VRChat components and shader values, and do not create Unity objects. Their results are in this system's form (`VrchatAvatarDescription`, `MaterialLook`).
- [5] creates Unity Meshes and Transforms from an FBX file. ufbx types are confined to `VirtualVessel.Avatar.Fbx` and the native DLL. The standalone FBX avatar loader (later) uses the same [5].
- Only [1] connects [2] to [5] with `IAvatarModel`.
- Secondary motion uses UniVRM's SpringBone runtime (6.6). UniVRM types are used only inside `VirtualVessel.Avatar.Vrchat`.

---

## 4. Main Classes and Interfaces

| Name | Layer | Kind | Summary |
|---|---|---|---|
| `UnityPackageReader` | [4] | Class | Reads a unitypackage (tar.gz) and indexes `UnityAsset` by GUID (path, body, `.meta`). Extraction limits and checks (chapter 12) |
| `UnityAsset` | [4] | Class | One asset: GUID, original path (reference only), body bytes or cache file, `.meta` text |
| `UnityYaml` | [4] | Static class | Reads Unity's text format (a sequence of `--- !u!<classId> &<fileId>` documents) into a list of `UnityYamlDocument` (pure function) |
| `UnityYamlDocument` | [4] | Class | One object: classId, fileId, `stripped`, a value tree (map, list, scalar) |
| `UnityObjectRef` | [4] | Struct | A `{fileID, guid, type}` reference |
| `UnityFileId` | [4] | Static class | ModelImporter ID computation (XXH64, 6.4). `Xxh64` is written in-house |
| `ModelImporterSettings` | [4] | Class | An FBX `.meta`: `humanDescription` (bone mapping), `globalScale`, `useFileScale`, `bakeAxisConversion`, `externalObjects` (material remaps), and so on |
| `PrefabResolver` | [4] | Class | Opens a prefab, resolves nested prefabs (`PrefabInstance`, `m_Modifications`, `stripped`), and builds the object tree |
| `VrchatAvatarReader` | [2] | Static class | Finds the VRChat avatar descriptor in a prefab and combines the three readers below into `VrchatAvatarDescription` and the report (`AvatarImportReport`). Building the report (`BuildReport`) is a pure function |
| `ModelPrefab`, `FaceShapeGuess` | [2] | Static classes | A prefab without the descriptor that shows a humanoid model (6.2): its model, the values of a prefab saved unpacked (through `UnpackedPrefab`, shared with outfits), and the face guessed from BlendShape names (6.8). Pure apart from reading the package's files |
| `ModelScenePaths` | [2] | Class | The paths of a model's nodes below its root and the file IDs Unity gives them; shared by avatars and outfits built from a model. Pure |
| `TgaImage` | [3] | Static class | Decodes TGA images (6.10). Pure |
| `VrchatDescriptor` | [2] | Static class | Reads the descriptor and the Humanoid mapping: bones (without the jaw), mouth, blinks, eyes, number of expression candidates |
| `VrchatComponents` | [2] | Static class | Reads components: PhysBones, colliders, constraints, contacts, other tools' components |
| `VrchatMaterials` | [3] | Static class | Collects the materials the avatar uses (model remaps and references in its prefabs) and gives their shader families and unreadable textures |
| `VrchatPackageScanner` | [1] | Static class | The avatars in a package (`AvatarCandidate`), full versions first and Quest or other lightweight versions (by name, or by using only mobile shaders) last |
| `AvatarImportReport`, `AvatarCandidate` | Avatar | Class | The format-independent report and candidate (chapter 11), used by the UI |
| `VrchatAvatarDescription` | [2] | Class | This system's form: the FBX used, mouth shape mapping, blinks, gaze bones, expression candidates, secondary motion, constraints, and the renderers shown |
| `VrchatScripts` | [2] | Static class | Script GUIDs and fileIds that identify VRChat components (avatar descriptor, PhysBone, PhysBoneCollider, constraints) |
| `VrchatMotionSetup` | [2] | Static class | Reads PhysBones, colliders, and rotation constraints, and the transforms they point to (6.6, 6.14); reading only, no Unity objects |
| `VrchatSpringBones` | [1] | Class | Turns PhysBones into SpringBone joint chains with mapped values (`ToJoint`, pure function, 6.6) and runs the secondary motion each frame |
| `ShaderFamilies` (`ShaderFamily`) | [3] | Static class | Tells a material's shader family: by the shader's GUID first, else by property names (pure function, 6.7) |
| `VrchatMaterialLooks` | [3] | Static class | Makes a `MaterialLook` drawn with lilToon from the author's material: every value for lilToon, the main texture and color, shadow, and render mode for others (pure function, 6.7, 6.9) |
| `FbxReader` | [5] | Static class | Reads an FBX with the native plugin (ufbx) into an `FbxScene`. Holds the P/Invoke. Callable from any thread |
| `FbxScene` (`FbxNode`, `FbxMesh`, `FbxBlendShape`) | [5] | Class | The FBX's nodes and meshes as values in Unity's space only (no Unity objects) |
| `FbxSceneLoader`, `FbxSceneObjects` | [5] | Static class, class | Creates the Transform tree, SkinnedMeshRenderers, MeshRenderers, and Meshes (with BlendShapes) from an `FbxScene`, with the same order, names, units, and axes as Unity's import (6.5). Main thread |
| `VrchatAvatarLoader` | [1] | Class (`IAvatarLoader`) | Assembles one avatar (8.2). `Format` is `vrchat`; the extension is `.unitypackage` |
| `VrchatAvatarModel` | [1] | Class (`IAvatarModel`) | One loaded avatar: rig, expressions, face shapes, appearance, running secondary motion |
| `HumanoidRig` | Avatar | Class (`IAvatarRig`) | A normalized skeleton built from the Humanoid bone mapping (6.3). Also used for standalone FBX avatars |
| `VrchatAvatarExpressions` | [1] | Class (`IAvatarExpressions`) | Mouth, blinks, expression clips, and gaze (6.8). Moving face shapes by name is `BlendShapeFaceShapes`, shared with VRM |
| `MaterialLook` | [3] | Class | The appearance description (6.9): shader, values, colors, textures, render queue |
| `IAvatarAppearance`, `MaterialLookOverride`, `AvatarMaterialState`, `AvatarMeshState` | Avatar | Interface, class | The look the user changes per material, and which meshes show; saved in the Avatar Profile (7.1, 7.2) |
| `VrchatLook` | [1] | Class | Loads the materials' images with their `.meta` settings, makes lilToon materials from `MaterialLook`, and applies them to renderers (6.10) |
| `VrchatAppearance` | [1] | Class (`IAvatarAppearance`) | Applies the user's changes: per material the shader (lilToon or one of URP's), shadow, outline, rim light, and which meshes show (7.1) |
| `AvatarShaderCatalog` | [1] | ScriptableObject | References to the shaders the application includes (lilToon variants, URP's), so builds include them (`Resources/AvatarShaderCatalog.asset`, 6.10) |

---

## 5. Public API

### 5.1 Additions to IAvatarService

```csharp
public interface IAvatarService
{
    // In addition to the current members (avatar.md 5.1)

    // Registration (6.2). choose lets the user pick which avatar to use when the package contains several.
    // Returning null cancels registration. choose is not called when there is only one avatar; a null choose takes the first
    Task<AvatarImportResult> ImportAsync(
        string path,
        Func<AvatarModelInfo, Task<bool>> confirm,
        CancellationToken cancellationToken,
        Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null);

    IReadOnlyObservable<AvatarAdjustments> Adjustments { get; }    // Includes the materials and meshes (Materials, Meshes)
    void SetMaterialLook(string key, MaterialLookOverride change); // Applied at once and saved; null goes back to the author's
    void SetMeshShown(string path, bool shown);
}

// Implemented by models whose look can change (Avatar)
public interface IAvatarAppearance
{
    IReadOnlyList<AvatarMaterialState> Materials { get; }
    void SetMaterial(string key, MaterialLookOverride change);
    IReadOnlyList<AvatarMeshState> Meshes { get; }
    void SetMeshShown(string path, bool shown);
}
```

- `AvatarCandidate` is one avatar in the package: name, prefab GUID, and the list of what can and cannot be read (`AvatarImportReport`, chapter 11).
- `AvatarMaterialState` holds, per material, the key (6.9), the name, and the user's override (`MaterialLookOverride`); `AvatarMeshState`, a mesh's path and whether it shows. VRM avatars have no `IAvatarAppearance`, so the lists are empty.
- The current `ImportAsync(path, confirm, ct)` stays, called without choose (with several candidates it does not pick the first one; it returns a `Problem` saying "choose an avatar").

### 5.2 Layers inside the loader (internal)

```csharp
// [4]
public sealed class UnityPackageReader : IDisposable
{
    public static UnityPackageReader Extract(string packagePath, string cacheFolder, UnityPackageLimits limits);
    public IReadOnlyDictionary<string, UnityAsset> Assets { get; }      // GUID → asset
}

public static class UnityYaml
{
    public static IReadOnlyList<UnityYamlDocument> Parse(string text, UnityYamlLimits limits);
}

public static class UnityFileId
{
    public static string GameObjectKey(IReadOnlyList<string> pathBelowRoot);       // 6.4; the text the number comes from
    public static string ComponentKey(IReadOnlyList<string> pathBelowRoot, string typeName);
    public static string MeshKey(string meshName);
    public static long FromKey(string key, int collision = 0);                     // The number, by XXH64
}

// [3]
public static class ShaderFamilies
{
    public static ShaderFamily Classify(UnityYamlDocument material, string shaderName);  // The shader's GUID, then property names (6.7)
}

public static class VrchatMaterialLooks
{
    public static MaterialLook Read(UnityYamlDocument material, ShaderFamily family);    // The look description, drawn with lilToon (6.9)
}
```

- The layers' types are `public`, but the `VirtualVessel.Avatar.UnityAssets` and `VirtualVessel.Avatar.Vrchat` assemblies are referenced only from inside the Avatar module, so other modules cannot see them (chapter 3). Tests use `internal` members through `InternalsVisibleTo`.
- The hand-offs between layers are not `internal`, because [1] `VrchatAvatarLoader` (another assembly) uses [2] to [4].

---

## 6. Data Model

### 6.1 Storing avatars (system design 7.11)

```text
DataRoot/Avatars/<AvatarId>/
├─ source.unitypackage    The copied original package (not changed)
├─ avatar-profile.json    Usage settings (6.11)
├─ thumbnail.png          Thumbnail (6.12)
└─ .cache/                Extracted assets, used only inside the application, rebuildable if deleted (not implemented; each load extracts to a temporary folder for now, 8.2)
   ├─ cache.json          Cache version and the original package's SHA-256
   └─ <GUID>/asset        The bodies of the package's assets (one extraction takes them all)
```

- A result converted to VRM is not stored (system design 7.11). `.cache/` holds the original assets as extracted, not a conversion result.
- `.cache/` is deleted and rebuilt when the version or SHA-256 in `cache.json` does not match. When the reading is fixed (the version is raised), everyone's cache is rebuilt.
- Removing an avatar removes the whole folder (as now).

### 6.2 Registration (additions to AvatarImporter)

1. The user chooses a file. The `.unitypackage` extension is accepted.
2. Check: size limit (default 2 GB) and the gzip signature (`1F 8B`) at the start.
3. Copy into a temporary folder and check duplicates by SHA-256 (as now).
4. Read the contents (`UnityPackageReader`, on another thread). Find prefabs with a VRChat avatar descriptor.
   - If none: look instead for prefabs that show a model set up as a Unity Humanoid without the descriptor (`ModelPrefab`; user's decision, 2026-12-20, so that Unity-chan and other humanoid models distributed as unitypackages can be avatars). The model is the one a prefab instance shows, or, for a prefab saved unpacked as older Unity versions did (Unity-chan's), the model its skinned renderers draw (`UnpackedPrefab.FindModel`, shared with outfits). A prefab that draws the model's meshes only rigidly (Unity-chan's `BoxUnityChan`) is no avatar. Only when the package has no descriptor, so the clothes and props in an avatar's package, often humanoid models too, are never offered. The fuller prefab (more renderers) comes first, then the one nearer the package's top.
   - If neither: stop with "This file contains no VRChat avatar".
   - If several: let the user choose (`choose`). Many works include both a PC version and a Quest substitute (`fallback` and so on). Names containing Quest, fallback, or mobile are listed last.
5. Assemble the chosen avatar to check it (8.2). The required bones (`avatar.md` 8.2) must be present. Create the list of what can and cannot be read (`AvatarImportReport`).
6. The confirmation dialog shows the name, what cannot be read, and the terms notice (6.13).
7. Write `avatar-profile.json` and the thumbnail, and move the temporary folder (as now).

### 6.3 Human bone mapping (HumanoidRig)

- The mapping to `AvatarBone` is built from `humanDescription.human` (`boneName` → `humanName`) in the FBX `.meta`. `humanName` uses Unity Humanoid names, in the same order as `AvatarBone`.
- `humanDescription.skeleton` (each bone's reference position and rotation) is the reference pose, as when Unity creates an `Avatar`.
- Normalization: `SetRotation` is received in a space where every bone's rotation is identity in the reference pose, and per-bone axis differences are absorbed inside the loader (`avatar.md` 5.2; for VRM, UniVRM's Control Rig does this).
- Older `.meta` files (Unity-chan's) leave the skeleton's `parentName` empty; the parents then come from the FBX's own tree (`VrchatReferencePose.Rotations`' `parentOf`), and the rotations still from the skeleton.
- The jaw (`Jaw`) is not used, because authors commonly assign a front-hair bone or similar by mistake (decision record).
- If required bones are missing or there is no `humanDescription` (a Generic model), the avatar is not registered (chapter 12).

### 6.4 The IDs settings use to point at bones (UnityFileId)

A prefab points at objects in an FBX by `{fileID: <ID>, guid: <FBX GUID>}`. Since Unity 2019.1 the ID is determined by the following rule (confirmed on five FBX files in the decision record).

```text
ID = (long) XXH64(UTF-8(key), seed = 0)

GameObject :  "Type:GameObject->//RootNode/root" + ("/" + name)... + collision number
Component  :  "Type:<type name>->//RootNode/root" + ("/" + name)... + "/<type name>" + collision number
Mesh       :  "Type:Mesh-><mesh name>" + collision number
```

- The names are the GameObject names below the prefab root (the top of the FBX), from the root downward. The root itself is `//RootNode/root`.
- Type names are `Transform`, `SkinnedMeshRenderer`, `MeshRenderer`, `MeshFilter`, and `Animator`.
- The collision number starts at `0` and grows by one only when IDs collide within the same FBX. As in Unity, the tree is walked parent first, siblings in order.
- If the `.meta` has `fileIDToRecycleName` (the Unity 2018 and earlier format), that table is used.
- An ID table can also be built from `humanDescription.skeleton` in the `.meta` (the bones of the reference pose), but it is not always refreshed when the author re-exports the FBX (one checked avatar kept a renamed mesh under its old name). That table is an approximation for step 1's report; loading (step 2) builds the table from the FBX nodes.
- On the seven FBX files of the five checked avatars, the IDs Unity gave (taken from `AssetDatabase`) and the IDs computed from the tree this loader builds (with the names of 6.5) matched for every GameObject, Transform, and renderer (2026-11-28, `VrchatFbxComparisonTests`). Every collision number was 0.
- For an FBX with a single top-level node, according to the external analysis that node is merged into the prefab root. This is supported after a way to confirm it exists (comparison with Unity, chapter 14; chapter 17).

### 6.5 FBX loading (FbxSceneLoader)

- The native DLL (`VirtualVessel.Model.Native.dll`) reads the FBX with ufbx and returns the node tree, meshes (vertices, normals, UVs, colors, submeshes, skin weights, BlendShapes), and material names in fixed-layout buffers. The C# side creates Unity objects from them.
- Axes and units follow ufbx conversion (`target_axes` set to Unity's left-handed Y-up, `target_unit_meters = 1`) and the `.meta` values `globalScale`, `useFileScale`, and `bakeAxisConversion`. The goal is the same bone positions and orientations as when Unity reads the same FBX (compared in chapter 14).
- The conversion as implemented (`native/model`, `vv_model.h`):
  - Axes: the file's X is mirrored and its front faces Unity's +Z, as Unity's importer does (the left side of the model, +X in the file, ends up at -X). ufbx's ready-made `ufbx_axes_left_handed_y_up` mirrors Z instead, so the target is given as right = -X, up = +Y, front = +Z. ufbx reverses the triangles of mirrored meshes, which gives Unity's clockwise front faces.
  - The axis rotation of a Z-up file goes on the top-level nodes (`UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY`), as Unity puts it there when `bakeAxisConversion` is off. Lengths are converted to meters in every position and vertex; node scales stay as written.
  - `globalScale`, and reading one file unit as one meter when `useFileScale` is off, are applied by the plugin on top of ufbx's conversion, to positions, vertices, blend shape offsets, and the translations of the bind poses.
  - `bakeAxisConversion` on is not handled yet. The five checked avatars (seven FBX files) all have it off.
  - Geometric transforms (which apply to a node's mesh only) are left out, as Unity's importer does (compared with Unity's import in `FbxSceneLoaderTests`).
  - Siblings with the same name are renamed as Unity does: the second `Hair` becomes `Hair 1`, the third `Hair 2`. The same name under different parents is kept. The prefabs refer to these names (6.4).
  - With `sortHierarchyByName` in the `.meta` (on by default), children are put in name order. The comparison is that of C's `strcasecmp` (character codes with ASCII letters lowered, so `_` comes before letters). Whether digits are compared as numbers cannot be told from the five checked avatars.
- Meshes: vertices are split where normals, UVs, or colors differ, as Unity does. One submesh per material slot that has triangles, in the order the faces first use the slots (the order of Autodesk's FBX SDK and Unity; one checked avatar has its slots in another order). A mesh is named after the node that uses it (as in Unity). Up to four bone weights per vertex, largest first, normalized (Unity's default). Blend shapes keep their in-between frames, with weights from 0 to 100. A mesh used by several nodes is made once.
- The node order is the tree from parents down, with siblings in file order: the order Unity numbers objects in (6.4).
- The native plugin copies everything into its own structures and frees the ufbx scene before returning. `vv_model_load` reads no animation, embedded content, or external files (13).
- Animation (API version 2, 2026-12-20; for motions from unitypackages, avatar detailed design 7.12): `vv_model_animation_load_memory` reads an FBX from memory with geometry skipped, with the same axes, units and scales, and keeps the ufbx scene in an opaque `vv_model_animation` until `vv_model_animation_free`. It gives the node tree (as `vv_model_load` does), the frame rate, and the takes (name, start and end in seconds); `vv_model_animation_sample` writes every node's local rotation and position at a time of a take (`ufbx_evaluate_transform`). The managed side is `FbxAnimation` (`IDisposable`; one thread at a time). The DLL's API version went to 2, so an older DLL is refused as missing and must be rebuilt with `tools/native/build-model.ps1`.
- Names are the FBX node names as they are, as in Unity (they are used to compute IDs).
- Reading a large FBX happens on another thread, and Unity objects are created on the main thread over several frames (as for VRM).

### 6.6 Secondary motion (VrchatMotionSetup, VrchatSpringBones)

- The PhysBones of the prefab and its sources are read (`VrchatMotionSetup`); the bones below `rootTransform` (or the GameObject the component is on) move, excluding `ignoreTransforms`.
- Chains: a SpringBone is a row of bones without branches, so the tree is split into chains (`VrchatSpringBones.Chains`). A bone with two or more children is the end (a tail that does not move) of the chain above it, and each child starts a chain. When the root has two or more children, it does not move if `multiChildType` is ignore (0); otherwise it joins its first child in one chain. A leaf with an `endpointPosition` moves toward a point made there as its tail; without one, the leaf is a tail and does not move. A chain of one bone moves nothing and is not made. When two PhysBones move the same bone, the first keeps it.
- Value mapping (pure function `VrchatSpringBones.ToJoint`, provisional; decision record 2026-11-29):
  - `stiffnessForce` = 4 × `pull` (+ 2 × `stiffness` with the advanced integration)
  - `dragForce` = 1 − `spring` (held within 0.05 to 0.95), moved toward 0.95 by `immobile` (up to half way)
  - `gravityPower` = 2 × `gravity` × max(1, `stiffnessForce`), pointing down
  - Radius = `radius` × the root's world scale
  - Angle limits: Angle → Cone, Hinge → Hinge, Polar → Spherical (degrees to radians). `limitRotation` turns the limit.
  - Curves (`pullCurve` and so on) are not used; only the values are.
- PhysBoneColliders: spheres and capsules are mapped to SpringBone colliders (`ToCollider`). A capsule's height includes its round ends, and its axis is Y turned by `rotation`. `insideBounds` gives the inside shapes. Planes are not mapped. When a collider is on a GameObject the prefab adds (such as a collider placed under a bone), that GameObject is made with the prefab's position, rotation, and scale.
- UniVRM's SpringBone runtime (`UniGLTF.SpringBoneJobs`, in com.vrmc.gltf) runs them without Vrm10Instance (`FastSpringBoneBufferCombiner`, `FastSpringBoneScheduler`), through `SpringBoneChains` (`VirtualVessel.Avatar.SpringBones`, shared with MMD models, `avatar-mmd-import.md` chapter 7). Each avatar has its own, advanced at the end of `Apply` (after the pose and the face) by the frame's time (at most 1/20 s) (`avatar.md` 8.3). When the model's root moves over 0.5 m or turns over 30 degrees in a frame, it was placed rather than moved, and the sway starts again from there (`Jumped`): a model turned to face the camera after loading threw the rabbit avatar's coat over its hips (`avatar-mmd-import.md` chapter 7).

### 6.7 Identifying shaders ([3])

| Family | Identified by | How it maps to the appearance description |
|---|---|---|
| lilToon | The lilToon shader GUIDs, or a `_lilToonVersion` property | Almost as is. Main values (color, texture, shadow color and strength, rim, outline, cull, transparency mode) are mapped and a lilToon material is created |
| VRChat standard | The GUIDs of VRChat SDK shaders (Toon Lit, Standard Lite, and so on) | Toon Lit → lilToon without shadow; Standard Lite → lilToon with weak shadow |
| Poiyomi | Locked shaders (a `.shader` in the package whose name starts with `Poiyomi`), or properties starting with `_Poi` | Color, texture, shadow color, rim, outline, and cull approximated in lilToon. Not identical |
| Unity standard | Built-in shaders (`0000000000000000f000000000000000`, fileId 46, and so on) | Color and texture only, lilToon with weak shadow |
| MToon | MToon GUIDs or properties | Stays MToon (as for VRM) |
| Unity-chan Toon Shader | A `_utsVersion` property, or both `_BaseColor_Step` and `_ShadeColor_Step` (UTS2 before 2.0.7) | Approximated in lilToon (`UnityChanToonLook`): main color and image, the first and second shades as lilToon's two shadows at the same steps and feathers (both step on the half-Lambert term), the shade over the main image where `_Use_BaseAs1st` says so, the outline (width in millimeters → lilToon's centimeters), cull and cutout. Rim light, high color, and the angel ring are left out. The shader itself is a separate distribution and not in Unity-chan's package; bundling a UTS-compatible shader is a later proposal (user's decision, 2026-12-20) |
| Unknown | None of the above | Use `_MainTex` and `_Color` if present, lilToon with weak shadow; otherwise gray. Listed among what cannot be read |

- Shader GUIDs are values determined by the `.meta` files in each shader's distribution, held as constants like `VrchatScripts`.
- The report groups families by how closely they are drawn (`ShaderFamilies.Reported`, shared by avatars and outfits): as made (lilToon, MToon), close (VRChat standard, Unity standard), approximated (Poiyomi, Unity-chan Toon Shader), unknown.

### 6.8 Mouth, blinks, gaze, and expressions

- Mouth: of the descriptor's `VisemeBlendShapes` (15, `v_sil` to `v_ou`), `v_aa`, `v_ih`, `v_ou`, `v_e`, and `v_oh` become `Aa`, `Ih`, `Ou`, `Ee`, and `Oh`. When `lipSync` is not a shape mapping (for example jaw-bone driven), the mouth is not moved and this is listed among what cannot be read.
- Blinks: when `eyelidType` is shapes (2), the first of `eyelidsBlendshapes` (closed) on `eyelidsSkinnedMesh` becomes `Blink`. The second and third are the eyelids for looking up and down, not separate left and right shapes (from the values of the five checked avatars), so `BlinkLeft` and `BlinkRight` are not made.
- Gaze: the left and right eye bones in `customEyeLookSettings` and their rotations for five directions (straight, up, down, left, right). Sideways, the rotation moves from straight toward left or right by `|yaw|`; vertically, the difference of up or down from straight is added by `|pitch|`. Without eye bones, or when all five directions are the same, Humanoid `LeftEye` and `RightEye` turn within Unity's default eye muscle range (20 degrees in and out, 15 up, 10 down). With neither, the eyes do not move.
- Expressions: expression `.anim` files (BlendShape curves of a SkinnedMeshRenderer) are listed as candidates. The values at the first key form one expression. Assignment to `Happy` and so on is guessed from names (smile, angry, upset, sad, cry, surprise, omg, relax, 笑, 怒, 悲, 泣, 驚, and so on; names ending in `_off` are left out). With several candidates for an expression, they are tried by the order of the matched word, then the shorter name, and the first that moves at least one shape of this model is used (so clips for another avatar of the same package are skipped). Letting the user change the assignment comes with the setup screen.
- Mixing: each shape's value moves from the value the prefab gives toward each expression's target by that expression's weight, within 0 to 100 (`VrchatAvatarExpressions.Mix`). Clips often write the prefab's value for shapes they do not change, so they are mixed as differences from the prefab's values. The mouth and blink targets are 100.
- Finding: the mouth and blink meshes and the eye bones are found in the built model by the model file IDs the descriptor refers to (6.4). A clip's `path` is from the avatar's root; when the model sits under it, the leading model name is dropped.
- Without the descriptor (6.2), the mouth and blink are guessed from the names of the model's BlendShapes (`FaceShapeGuess`; user's decision, 2026-12-20). Names are compared after the last dot (FBX exporters put the shape group before it, `blendShape1.MTH_A`), without case, and without the prefixes makers put before a vowel (`vrc.v_`, `MTH_`, `mouth_`, `口_`, and so on). The mouth is the mesh with the most vowel shapes (at least two: a/aa/あ, i/ih/い, u/ou/う, e/ee/え, o/oh/お). The blink is the best-ranked name (`blink`, `まばたき`, `目閉じ` first, then an eye shape named closed such as `eye_close` or Unity-chan's `EYE_DEF_C`; one-eye, wink, and half shapes never), and that same name closes every mesh that has it, so eyelashes kept as their own mesh close with the eyes. Eyes move by the Humanoid eye bones. Expression clips are found by name as above (Unity-chan's `smile1@unitychan`, `angry1@unitychan`). The user corrects the guess in the face settings.
- If the face shape names match the current per-part mapping (`FacePartProfile`, `avatar.md` 7.4), parts are moved individually as for VRM.

### 6.9 The appearance description (MaterialLook)

```csharp
public sealed class MaterialLook
{
    public ShaderKind Shader;          // LilToon, MToon
    public Color BaseColor;
    public TextureRef MainTexture;     // Asset GUID and scale/offset
    public Color ShadeColor;
    public float ShadowStrength;       // 0 to 1
    public float RimStrength;
    public Color RimColor;
    public float OutlineWidth;         // 0 for no outline
    public Color OutlineColor;
    public CullMode Cull;
    public AlphaMode Alpha;            // Opaque, Cutout, Transparent
    public float Cutoff;
    public Color Emission;
    public TextureRef EmissionTexture;
}
```

- The material key is the original material asset's GUID (stable within the package). For materials inside the FBX that have no asset in the package, it is "FBX GUID + material name".
- The user's override (`MaterialLookOverride`) holds only the changed fields. It survives re-importing a new version from the author while the key stays the same.

### 6.10 Creating materials (VrchatLook)

- `AvatarShaderCatalog` (ScriptableObject) references the shaders the application includes. Referenced shaders are included in builds (`Shader.Find` alone can lose them).
- Only the lilToon variants used with URP are included (opaque, cutout, transparent, with outline). Unused features such as glitter are turned off in lilToon's settings to keep builds small.
- lilToon's pre-build optimization (turning off the features no material in the build scenes uses) is stopped by `LILTOON_DISABLE_OPTIMIZATION` (the Standalone scripting define symbols). Avatars are loaded at runtime, so with the optimization outlines, MatCaps, and the rest would be gone from the player. Features are reduced, when needed, in `lilToonSetting.json`.
- Images are loaded according to their `.meta` settings (sRGB, wrap, filter, maximum size). PNG and JPEG are read by Unity; TGA (older packages such as Unity-chan's) by `TgaImage` on the loading thread: true color and grayscale, plain or run-length encoded, 8, 24, or 32 bits, at most 4096 pixels a side, every read checked against the file's length. PSD is listed among what cannot be read. `VrchatLook.IsReadableImage` is the one list the loader and the report share.
- Implementation (2026-11-29, `VrchatMaterialLooks`, `VrchatLook`, `AvatarShaderCatalog`):
  - A lilToon material's variant (plain, Cutout, transparent, each with or without an outline; Lite and the one- and two-pass transparent variants map to the nearest) comes from its shader GUID (lilToon 2.4.1's `.shader.meta` values, kept as constants), and every saved value (numbers, colors, images with their tiling) and its drawing order (`m_CustomRenderQueue`) are carried over as they are. Values the shader lacks are skipped. A lilToon material of an unknown GUID takes its saved `_TransparentMode`, without an outline (every material keeps outline values, so they do not tell).
  - Other shaders carry over only the main image and color, `_Cutoff`, `_Cull`, and emission (when it has an image and a color). The render mode (opaque, Cutout, transparent) comes from the material's `RenderType` tag, else its drawing order (Cutout from 2450, transparent from 3000), else Poiyomi's and Unity Standard's `_Mode`. The order alone misleads (avatar C's lashes are transparent, but the author put them at 2001). The author's order is kept. VRChat's Toon Lit has no shadow; Poiyomi gets a shadow strength of 0.6, Unity's Standard and unknown shaders 0.3.
  - Normal maps are read as they are (linear). On PC lilToon takes a normal from `a × r` and `g`, so a PNG with alpha 1 reads correctly.
  - `Resources/AvatarShaderCatalog.asset` references the shaders so builds include them. When one is missing, URP's Unlit draws the image and color only (the avatar still shows). Whether release builds include them is not checked yet.
  - In the five checked avatars, every material is drawn with lilToon (avatar A's two with outlines, avatar C's lashes transparent and shirt Cutout).

### 6.11 Avatar Profile (added fields)

```json
{
  "schemaVersion": 1,
  "format": "vrchat",
  "formatVersion": "1",
  "sourceFileName": "avatar-a_ver1.0.unitypackage",
  "vrchat": {
    "prefabGuid": "...",
    "prefabName": "AvatarA",
    "expressions": { "happy": "smile", "angry": "angry" },
    "hiddenRenderers": [ "Clothing/Scarf" ]
  },
  "appearance": {
    "<materialKey>": { "shadowStrength": 0.2 }
  }
}
```

- `schemaVersion` stays 1. Under the current rule of keeping unknown fields (`avatar.md` 6.3), older application versions do not break. An older version cannot read `format: vrchat` and shows it as an avatar that cannot be loaded (it is not deleted automatically).
- `appearance` is also used for VRM avatars.
- Implementation (2026-11-29): `vrchat.expressions` maps an expression's name in lower case (`happy` and so on) to a clip's name. An empty name is "none"; an expression not written keeps the guess from the names. A sway tuning `sway` (`softness` and `weight`, each -1 to 1, 0 keeping the author's values) was added, used by VRM avatars too. `AvatarService` keeps the profile of the avatar on the stream and writes each change after a one-second wait (`ConfigSaveScheduler`). What waits is written when the avatar changes and at shutdown, not when the avatar is unregistered. `prefabGuid`, `prefabName`, `hiddenRenderers`, and `appearance` are not used yet.
- The sway formula (pure function `SwayTuning.Apply`): softness uses the factor 2^(1.5 × softness), dividing the stiffness and multiplying the motion the drag keeps (1 − drag). Weight adds weight × max(stiffness, 0.5) to the gravity (never below 0). The drag is never below 0.05 (`SwayTuning.MinDrag`), with no tuning too: a joint with none keeps any swing it once got, and otoha-chan's coat, exported with none, swung on at up to 0.19 m/s while it stood still (the user's request, 2026-12-23). 0.05 is VRoid's, the least the other registered avatars give and the least a PhysBone is taken as (`VrchatSpringBones.ToJoint`). VRChat avatars write into their spring buffer, VRM avatars through UniVRM's `SetJointLevel`.
- Per-part tuning (user's decision, 2026-12-06; for example the ears as they are, the hair softer): `sway.parts` maps a part's name to its own `softness` and `weight`, added to the whole and held within -1 to 1 (`SwayTuning.For`). A chain's part is the name of its first bone without its numbers and its side (`SwayParts.KeyOf`: `髪1_L` and `髪2_R` are `髪`, `Hair_01_L` is `Hair`, `左耳` is `耳`), the same for every format; the names are the author's and are not translated. The breasts' chains, though (a name with `Bust`, `breast`, `胸`, `おっぱい`, and the like, and none of a thing worn such as a ribbon, a frill, or `胸元`), are not listed by their authors' names: they go into the app's own part `SwayParts.Other` (`_other`, shown as "Other"). How the breasts sway is a sensitive matter, so the screen never names them, and their tuning is a hidden feature for those who look for it (user's decision, 2026-12-23). `_other` begins with a separator, so no bone name gives it. A breasts' part written by its name before then moves into `_other` when read (`SwayTuning.Normalized`), as no model gives that name any more: of several, the first by name, and none over an `_other` already there. `IAvatarSway.SwayParts` lists a model's parts in its order, `_other` last. A part left out, or reset to 0, sways as the whole and is not written. Parts the model in use lacks are kept, as an outfit may bring them back. `schemaVersion` stays 1: profiles without `parts` read as before, and older versions keep the field as unknown.
- The softness of "Other" (the user's checks, 2026-12-24: no difference even at 100%; then, the swing stopping at once; then, the swing in a motion and the rebounds after it not joining): the own softness of `_other` above 0 does not soften its values; it draws the swing as a spring of its own, thrown by the body's movement, and widens it (`SwayTuning.SwingOf`: four times at 1, `SwayTuning.MaxSwing`; `SwayTuning.RingOf`: how far the swing drawn has gone over from the springs' to that spring, all of it from 0.25). A SpringBone only turns its joints, and on the MMD model tried, the breast mesh follows those joints with a weight of 0.6 at most per vertex, so softening moved it 0.5 mm standing and less than before in a motion.
  - After the springs have run, the first joint of each chain of the part (a joint whose parent is no joint of the part) is turned to the swing as drawn (`DrawnSway`); the joints below keep their turn under it as the springs left it (on the VRoid model tried, a second joint with a spring of its own rang with the first at the same pace and swung further each time). The swing is a turn from where the joint rests, where the stiffness, back toward its rest pose under its parent, and the gravity, down, balance (`SwayRest`): a rotation vector in the world.
  - Thrown by the body (`SwayWidening.Moved`, `SwayWidening.Thrown`): the end of a lever as long as the chain (along each tail), pointing where the joint rests, moves with the body. Its acceleration over the last frames (by the frame's real time) throws the swing back against it, as far as the spring holds: the acceleration over the spring's stiffness and the lever. So a breast lags as the body speeds up, rests while it moves on steadily, and swings on as it stops. Before, the swing drawn followed the springs' swing: on the MMD model tried, a drag of 0.6 a frame holds a tail back as long as the body moves, as water would, so the springs' swing followed the body's speed, and the ring drawn after it came a quarter of a swing (140 to 260 ms) after the body's movement, while it moved and as it stopped (the user found the two did not join). Thrown by the body, it comes with the physics of a weight on a spring, 0 ms after it in motions (correlation 0.97 to 1.00, from 0.66 to 0.79).
  - Ringing (`SwayWidening.Rung`): the spring rings 1.5 times a second (`SwayTuning.RingHertz`) and dies to a tenth in a second (`SwayTuning.RingSeconds`): it rings back two or three times and stops in about a second (user's decision, 2026-12-24). Each step is solved exactly for a target that holds over the frame, so it rings alike at any frame rate; a frame counts as 1/20 s at most, as for the springs. The swing stays within 90° (`SwayWidening.MaxSwingDegrees`). Nothing throws it in the first two frames after it starts, nor in a frame in which the end of the lever moved faster than 10 m/s (a model placed elsewhere or turned round at once); the ring goes on. Ringing the springs themselves (their stiffness and drag) made a swing two to fifteen times as wide, depending on the model, so the springs keep the author's values and only the swing as drawn rings.
  - Widening (`SwayWidening.Reach`, `SwayWidening.Envelope`, `SwayWidening.Widening`, `SwayWidening.ShownAngle`): by how far the swing reaches over its rings, not by its angle at each moment. The reach is the angle the spring would ring out to with all it moves by (from its energy), the same through one ring; it is followed soon as it grows (0.05 s) and slowly as it falls (0.5 s). A swing reaching little is widened by the gain, one reaching far gains no more than 20° (`SwayWidening.MaxExtraDegrees`), and the angle shown grows smoothly toward 50° (`SwayWidening.MaxDegrees`) and never past it. Widened by its angle at each moment (by the gain while small, toward a limit of 40°), a dance's swing sat at the limit 8 to 15% of the time and crossed over in a tenth of a second, faster than a spring ringing 1.5 times a second can move; widened by its reach, each ring keeps its round shape and pace (at the limit 0.6% of the time).
  - Between softness 0 and 0.25, the joint is drawn between where the springs left it and where its own spring swings it.
  - Measured at softness 1 on the first joint (2026-12-24; drawn before → now; the MMD model tried, then the VRoid model tried): widest in a dance 48 → 43° and 29 → 41°; walking 7.5 → 19° and 4.9 → 16.5°; standing and waiting 7.5 → 6.9° and 1.5 → 5.3°; tracking recordings, 95th percentile 3.1 to 3.3 → 3.0 to 4.7° and 1.2 to 1.7 → 4.5 to 8.2°. A ring left alone is a tenth as wide after 1.0 to 1.1 s.
  - Only the pose shown changes: before the springs run again, each joint goes back to where they left it (`DrawnSway.Restore`). UniVRM keeps each joint's state in its own tails, but writes back every bone it reads (a chain's end, a collider) as it read it, so a joint left widened turned the end below it further every frame (on the VRoid model tried, a chain's end turned 160° even while standing and waiting). `DrawnSway.Reset` starts the rings again, for when the springs start again (for example, a model placed elsewhere).
  - While playing, UniVRM moves every VRM model's springs in LateUpdate at execution order 11010, so a VRM model is drawn after that (execution order 11011, `VrmSwayWidener`); the others (unitypackage, MMD, and VRM when not playing) right after their springs move.
  - Below 0 (stiffer) it works as for any part, and the whole's softness neither widens nor rings.
- Expression clips: every clip that moves face shapes is read, and those moving at least one shape of this avatar are offered (`IAvatarExpressionChoices`). Choosing again rebuilds the shape table, and shapes no longer used go back to the prefab's values. The choosable expressions are the four tracking drives: joy, anger, sadness, and surprise.

### 6.12 Thumbnail

- If the package has an image close to the descriptor's name (a PNG named `thumbnail`, `icon`, and so on), it is used. Otherwise one is made by rendering the loaded avatar from the front (inside the application only).

### 6.13 Terms notice

- VRChat avatars have no fixed-form usage terms like VRM. The confirmation dialog says "Check whether this avatar's terms (on its BOOTH page or similar) allow use in apps other than VRChat and streaming."
- If the package contains files that look like terms (`.txt`, `.md`, or `.pdf` with `利用規約`, `terms`, or `license` in the name), their names are shown. Their contents are not opened (`.pdf` and others are not parsed).
- The judgment is left to the user, and registration is not blocked (as in `avatar.md` 6.4).

### 6.14 Constraints

- VRChat constraints (Position, Rotation, Parent, Aim) are read and applied every frame before secondary motion. The first version builds only Rotation and Parent; the others are listed among what cannot be read.
- Differences in the implementation (2026-11-29): none of the five checked avatars has a VRChat constraint. So how their sources are written could not be checked, and VRChat constraints of every kind are not applied yet and are listed among what cannot be read (`VrchatScripts.IsSupported`). They are built when a sample is available.
- Instead, Unity's own `RotationConstraint` (class ID 1818360609), which avatar C uses, is applied (`VrchatMotionSetup` reads it, `VrchatConstraints` applies it). The formula follows Unity: the sources' world rotations blended by their weights, in the parent's space, turned by `m_RotationOffset`; axes whose `m_AffectRotationX/Y/Z` is off take their `m_RotationAtRest` angle; and the whole moves from the rotation at rest by `m_Weight`. Angles are Unity's Euler angles. Disabled ones (`m_Enabled` or `m_Active` 0) are not applied. The reading report counts Unity's rotation constraints as constraints.

---

## 7. Appearance Settings

### 7.1 Screen

- An "Appearance" section is added to the avatar card on the setup screen (the UI design is written in `docs/en/ui/screens/setup.md`).
- The list of materials and, for the selected material, its main values (shader, color, shadow strength, shadow color, rim, outline). Changing a value applies it to the avatar at once (the avatar itself is the preview).
- "Back to automatic" removes that material's override.
- Mesh visibility: choose whether each renderer is shown (showing and hiding included outfits).

### 7.2 Saving

- Each change saves `appearance` and `vrchat.hiddenRenderers` in `avatar-profile.json` (as with the current expression tuning, writes are batched after a short wait).
- Implementation (2026-12-01, `VrchatAppearance`, `IAvatarAppearance`, `AvatarLookView`):
  - `appearance` maps a material key (the material's GUID in the package) to a `MaterialLookOverride` holding only what was changed (`shader` as a name: "toon", "lit", "simplelit", "unlit"; `shadowStrength`; `outlineWidth`; `rimStrength`). Mesh visibility is `vrchat.meshes` (a path under the avatar to whether it shows) rather than `vrchat.hiddenRenderers`, so that ones the prefab hides can be shown too.
  - Shaders: Toon is the author's lilToon material itself (going back is exact). Lit, Simple Lit, and Unlit get a URP material made once, carrying the main image, color, render mode (Cutout, transparent), and culling. Changing colors waits for a color picker.
  - lilToon values: shadow strength is `_UseShadow` and `_ShadowStrength`; outline width is `_OutlineWidth`, and above 0 the outline variant is used; rim light is `_UseRim` and `_RimColor`'s alpha. The author's values show as 0 where the shadow is off, the variant has no outline, or the rim is off.
  - Meshes: a GameObject the prefab left inactive is activated when shown, and set back when hidden.

---

## 8. State / Lifecycle

### 8.1 Registration

As in 6.2. Reading the contents and the check assembly are split between another thread and the main thread. Cancellation deletes the temporary folder.

### 8.2 Loading (VrchatAvatarLoader)

1. Check `.cache/`, and build it from `source.unitypackage` if missing (on another thread).
2. Open the prefab and resolve nesting ([4]). Read the VRChat avatar descriptor ([2]).
   - A reference to an object of a nested prefab instance uses the ID `(ID in the source ^ instance ID) & long.MaxValue`, as Unity writes it. As this loses the top bit and model IDs are hashes that may have it set, both candidates are tried (`UnityFileId.InSource`). A non-humanoid model's `.meta` lists no objects, so the IDs computed from the FBX (6.4) are given to the resolver (`PrefabResolver.KnowModelObjects`). Found with outfit prefab variants of Modular Avatar (2026-12-04).
3. Read the FBX ([5]; native on another thread, object creation on the main thread).
4. Apply the prefab overrides (position, rotation, name, visibility, materials) to the FBX tree. References are resolved by fileID (6.4). Overrides that cannot be resolved are ignored, as in Unity.
   - Implementation: `PrefabModifications` ([4]) collects the entries of `m_Modifications` in the prefab and the prefabs it comes from (variants, nesting) that point at the model's objects, innermost prefab first (an outer value wins). `VrchatModelOverrides` ([2]) applies names, visibility (`m_IsActive`), positions, rotations, scales, renderer enabling, blend shape weights, and material slots.
   - Properties it does not use, such as changes to the root's `Animator`, are counted and dropped. Changes to objects the current FBX does not have are left from before the author re-exported it; they are ignored as in Unity, and counted (38 for avatar C).
5. Build the Humanoid skeleton (6.3), expressions (6.8), secondary motion (6.6), and constraints (6.14).
6. Build the appearance ([3], 6.10) and apply the user's settings.
7. Return it hidden as `IAvatarModel` (as for VRM now; `AvatarService` places it).

Differences in the step 2 implementation (2026-11-28, `VrchatAvatarLoader`):

- The package is extracted into a temporary folder for every load and deleted afterwards; `.cache/` (6.1) is not made yet. The five checked avatars load in 0.2 to 1.1 seconds, extraction included (under the 5-second goal of chapter 15).
- The avatar is the package's first full version (in `VrchatPackageScanner`'s order). Keeping the user's choice (6.2) in the profile comes with the registration screen.
- The look is provisional: each material's `_MainTex` (or `_BaseMap`) image and `_Color` on URP's Unlit. Which material a slot shows follows Unity: the prefab's change to the slot, else the model's `externalObjects` remap.
- The skeleton is a `HumanoidRig`, put in the `.meta`'s T pose before returning. The mouth, blinks, expressions, and gaze were added in step 3 (6.8). Secondary motion and constraints were added in step 4. The body measurement (`BodyShape`) uses `AvatarBodyMeasure`, shared with VRM, in the T pose with only the meshes the prefab shows (2026-11-30; without it the height was the typical value, and the stream's frame did not fit a small avatar).

### 8.3 Every frame

Same order as VRM now (`avatar.md` 8.3): pose → expressions → constraints → secondary motion.

---

## 9. Threads / async

- Extracting the unitypackage, reading YAML, computing IDs, and reading with ufbx run on another thread. Unity objects (Mesh, Texture, Material, Transform) are created on the main thread, split with a time limit per frame (as in the VRM loader).
- A native ufbx scene is touched by only one thread. After reading, the buffers are copied to C# and the scene is freed.
- Cancellation (`CancellationToken`) is checked between steps. On cancellation, half-built objects are destroyed.

---

## 10. Configuration

| Value | Default | Reason |
|---|---|---|
| Package size limit | 2 GB | Large BOOTH avatars (with outfits) fit |
| Total extracted size limit | 4 GB | Stops compression bombs |
| Single asset limit | 512 MB | |
| Asset count limit | 100,000 | |
| Compression ratio limit | 1:200 | Stops compression bombs |
| YAML document size and nesting depth limits | 64 MB, 64 levels | |
| FBX memory limit (ufbx) | 2 GB | |
| Image size limit | 8192 px | |

The limits are revisited by measuring the five checked avatars and popular paid avatars (chapter 15).

---

## 11. Logging and Diagnostics

- Registration and loading create an `AvatarImportReport`: what was read (number of bones, mouth shapes, blinks, number of expression candidates, number of secondary motion chains, number of materials per family) and what was not (Modular Avatar components, unknown shaders, unreadable images, unresolved references, constraint kinds).
- Users see what was not read, briefly, in plain words (for example "Separately sold outfits (Modular Avatar) cannot be used yet").
- The developer log records the whole report, the package SHA-256, and the time of each step. Avatar file contents (images and so on) are not logged.

---

## 12. Error Handling and Recovery

| What happens | What the user sees | Behavior |
|---|---|---|
| Not a unitypackage, or corrupt | "The file could not be read. Check that it is a unitypackage." | Not registered |
| No VRChat avatar inside | "This file contains no VRChat avatar." | Not registered |
| No human bone mapping (Generic) | "This avatar cannot be used because it has no humanoid bone settings." | Not registered |
| Over a limit | "The file is too large." | Not registered |
| Some materials, images, or secondary motion unreadable | Shown as not readable in the registration confirmation | Used without those parts |
| Corrupt cache | Not shown | Deleted and rebuilt |

- On failure, streaming continues with the previous avatar (`avatar.md` 5.1).

---

## 13. Security and Privacy

- A unitypackage is treated as untrusted input (system design 7.3).
- Extraction: only regular tar entries are accepted, and the first part of each name must be a 32-digit hexadecimal GUID. `pathname` is used only for display and identification, never as a file path. Extraction writes only to `.cache/<GUID>/asset`, and names that point outside the folder (`..`, absolute paths, links) are refused.
- When a limit (chapter 10) is exceeded, extraction stops at once and the temporary folder is deleted.
- `.cs`, `.dll`, and `.shader` files inside are neither read, compiled, nor executed (shaders are only identified by name and GUID).
- YAML is read only within Unity's format, in a way that cannot explode through aliases (`&` is treated only as a fileId).
- ufbx is built with robustness against broken files as a priority. A memory limit is passed, and read failures are returned as results rather than exceptions. Tests with corrupted files confirm the native side does not crash (chapter 14).
- Files stay only on the user's PC and are not sent anywhere.

---

## 14. Testing Strategy

| Test | Kind | Content |
|---|---|---|
| `UnityFileIdTests` | EditMode | Matches published XXH64 values (`Xxh64_*`). Small self-made FBX files (added to the repository, Apache-2.0) are imported in the Editor, and every computed ID matches `AssetDatabase`. Includes one with a single top-level node and one with repeated bone names |
| `UnityPackageReaderTests` | EditMode | Self-made packages are indexed. Names pointing outside the folder, links, limit overruns, and compression bombs are refused |
| `UnityYamlTests` | EditMode | Document separators, `stripped`, references, nesting, limits |
| `PrefabResolverTests` | EditMode | Resolving nested prefabs and overrides |
| `VrchatSpringBonesTests`, `VrchatMaterialLookTests`, `VrchatConstraintsTests`, `VrchatFaceTests` | EditMode | Value mappings (pure functions) |
| `VrchatAvatarReaderTests`, `VrchatAvatarLoaderTests`, `VrchatReferencePoseTests`, `PrefabModificationsTests` | EditMode | Reading and assembling with the project's own assets |
| `HumanoidPackageAvatarTests` | EditMode | A package without the descriptor: an unpacked humanoid prefab of the test rig is offered and loads with its own materials and the blink found by name; a prefab of rigid boxes is no avatar; a package with a descriptor offers only that avatar. The name guess on Unity-chan's names and on common names |
| `TgaImageTests` | EditMode | True color, run-length encoded from the top, grayscale; truncated, color-mapped, and too large images refused |
| `FbxSceneLoaderTests`, `FbxReaderTests` | EditMode | Self-made FBX files (`tests/samples/fbx`) are read by this loader and by Unity's import (copied into a temporary folder and read with `AssetDatabase`), and the tree and its order, transforms, renderer kinds, mesh names, submeshes, materials, bones, bind poses, and BlendShapes match (within tolerances). The pure functions for renaming and sorting |
| `vv_model_tests` | Native | FBX files of the same scene in two coordinate systems come out the same in Unity's space, and so does their take sampled (the arm's turn, the hips' rise, the frame rate and the take's length). Corrupted FBX files (cut short, overwritten) do not crash and return failure |
| `FbxAnimationTests` | EditMode | The animation API from managed code: nodes as `FbxReader` names them, the take, sampling, refusals, and use after disposing |
| (not implemented) `VrchatAvatarFixtureTests` | PlayMode (Explicit) | With avatars on the developer's PC (outside the repository; the five in the decision record), registration through display works. The report of what was and was not read is recorded. For now the FBX comparison below and manual checks in the app stand in for it |
| `VrchatFbxComparisonTests` | EditMode (Explicit) | Every FBX in the developer's avatar packages (paths in `VV_VRC_PACKAGES`, separated by `;`) is imported by Unity with its `.meta` and compared with this loader on the items above. Matched on five avatars (seven FBX files) on 2026-11-28 (materials are not compared, as they are remapped to the package's materials) |

- Avatar files are not added to the repository. Only self-made assets are.

---

## 15. Performance

- Targets: registration of an avatar of about 100,000 polygons (no cache) within 10 seconds; later loads (with cache) within 5 seconds. Per-frame application is measured against the same target as VRM (0.3 ms, `avatar.md` chapter 15), with constraints and secondary motion added.
- Streaming video must not stall during loading (a per-frame time limit on object creation).
- Measured on the five checked avatars and recorded in the decision record.

---

## 16. Directory / Namespace and Dependencies

```text
Assets/VirtualVessel/Avatar/
├─ Runtime/Core/AvatarAppearance.cs  IAvatarAppearance, MaterialLookOverride, AvatarMaterialState, AvatarMeshState
├─ Runtime/Loading/Humanoid/    HumanoidRig (also for standalone FBX)
├─ Runtime/Core/                BlendShapeFaceShapes, RigBones (shared with VRM)
├─ UnityAssets/                 VirtualVessel.Avatar.UnityAssets ([4], noEngineReferences)
├─ Fbx/                         VirtualVessel.Avatar.Fbx ([5])
│  └─ Plugins/x86_64/VirtualVessel.Model.Native.dll
├─ SpringBones/                 VirtualVessel.Avatar.SpringBones (SpringBoneChains, shared with Mmd/)
└─ Vrchat/                      VirtualVessel.Avatar.Vrchat ([1][2][3]; also UnityPackageMotions, motions from unitypackages, avatar detailed design 7.12)

Packages/manifest.json          lilToon 2.4.1 (MIT; installed by UPM from Git tag 2.4.1; unmodified)
ProjectSettings/lilToonSetting.json  lilToon's feature settings

native/model/                   VirtualVessel.Model.Native (C, wraps ufbx)
├─ ufbx.json                    ufbx version (v0.23.1), commit, SHA-256 (fetched and verified like rnnoise)
├─ include/vv_model.h           the C API
├─ src/
└─ tests/                       vv_model_tests (reads tests/samples/fbx)

tests/samples/fbx/              test FBX files generated by make_test_fbx.py (Apache-2.0)
```

- Dependency direction: `Vrchat` → `Avatar`, `SpringBones`, `UnityAssets`, `Fbx`, UniVRM's `SpringBoneJobs` and `Unity.Mathematics` (secondary motion; `VRM10` is not used). `Fbx` and `UnityAssets` depend on nothing (`Fbx` turned out not to need Avatar's types).
- ufbx and lilToon are recorded in the SBOM in the change that adds them (CLAUDE.md 35). `tools/native/build-model.ps1` builds the native DLL.

---

## 17. Open Issues

- IDs for an FBX with a single top-level node (Unity folds that node into the root when `preserveHierarchy` in the `.meta` is off) and for repeated bone names (6.4). The renaming is checked (6.5); the IDs are checked when loading is assembled (8.2).
- FBX files with `bakeAxisConversion` on (6.5).
- The PhysBone to SpringBone mapping formulas (6.6). Implemented with provisional formulas, to be corrected by comparing with the motion in VRChat.
- UniVRM's SpringBone runtime worked without Vrm10Instance (2026-11-29).
- How VRChat constraints write their sources (6.14). Checked and built when a sample avatar is available.
- Secondary motion per frame: without Burst (this development PC's Editor setting), avatar C's 22 chains of 45 joints with 9 colliders took a median of 0.36 ms. Not measured with Burst (the target in chapter 15 is 0.3 ms).
- How detailed the Poiyomi approximation is (6.7).
- How expression candidates are guessed from names (6.8). The word list found the happy, angry, sad, and surprised clips of the five checked avatars (avatar C's Scared is not taken as surprised). The screen for the user's changes is not decided yet.
- The face animation VRChat always plays (the FX layer's default expression) is not reproduced; the prefab's values are the usual face.
- Changing into separately sold outfits (Modular Avatar).
- Extending to other unitypackage distributions such as ChilloutVR (adding [1] and [2]).

---

## 18. Implementation Order

Each step includes its tests and is committed (CLAUDE.md 29.2).

1. **Reading the contents:** [4] (`UnityPackageReader`, `UnityYaml`, `UnityFileId`, `PrefabResolver`) and reading only for [2]. The registration screen shows the avatars inside and what can and cannot be read (nothing drawn yet). Tests with self-made FBX files and packages.
   - Status (2026-11-28): reading in [4] and [2], the report (`AvatarImportReport`), and the candidate list are implemented. The ID computation was tested against real IDs taken from Unity rather than self-made FBX files (tests with self-made FBX files are added in step 2). The registration screen is not done yet (waiting for text proofreading).
   - Status (2026-12-02): the registration screen is built. `IAvatarVariantLoader` (`FindVariantsAsync`, and `LoadAsync` of the chosen avatar) lists the candidates; with two or more usable ones the user chooses, and the choice is kept in `vrchat.prefabGuid`. The report and the names of files that look like terms reach the confirmation through `AvatarModelInfo.Report` and `TermsFiles`. The problems `NotPackage`, `NoAvatar`, and `NotHumanoid` were added.
2. **FBX loading:** `native/model` (ufbx), [5], `HumanoidRig`. Displayed with a provisional look (`_MainTex` only) and moved by tracking. ufbx is added to the SBOM.
   - Status (2026-11-28): `native/model` (the C API, ufbx fetched with its hash, native tests, CI, SBOM, the shipped license) is implemented. [5] (`FbxReader`, `FbxSceneLoader`) is implemented too and matches Unity's import on the self-made FBX files and the five checked avatars. `HumanoidRig`, the prefab's changes (`PrefabModifications`, `VrchatModelOverrides`), and the assembly (`VrchatAvatarLoader`, the provisional look) are implemented too; the five checked avatars load and stand in the T pose. `AvatarService` chooses the loader by format with `AvatarLoaders`. Registering checks that a unitypackage starts with the gzip magic (up to 2 GB) and tries its first full version. The registration screen that shows what can and cannot be read comes after the text is proofread. Left: checking display and tracking in the application.
3. **Mouth, blinks, gaze, expressions.**
   - Status (2026-11-29): `VrchatFaceSetup` (reads the descriptor's face settings by file ID), `VrchatExpressionClips` (reads clips and guesses from names), and `VrchatAvatarExpressions` (mixing and gaze) are implemented. Moving face shapes by name moved to `BlendShapeFaceShapes`, shared with VRM. In the five checked avatars, the five mouth shapes, the blink, and three or four expressions each were found. For the eyes, avatar A and avatar C use the descriptor's rotations, avatar D and avatar E the Humanoid eyes, and avatar B has no eye bones, so its eyes do not move. Not yet seen in the application.
4. **Secondary motion and constraints.**
   - Status (2026-11-29): PhysBones are read (`VrchatMotionSetup`), split into chains, mapped to SpringBone values, and run by UniVRM's SpringBone runtime (`VrchatSpringBones`). Collider GameObjects the prefab adds are made too. Unity's rotation constraints are applied (`VrchatConstraints`). In the five checked avatars, 0 to 22 chains were made with none left out, and swaying kept every value finite. Avatar C's two rotation constraints are applied. Not yet seen in the application.
5. **Appearance:** add lilToon (SBOM), [3] for lilToon, building the materials (`VrchatLook`), the appearance settings screen, and choosing which meshes are shown.
   - Status (2026-11-29): lilToon is installed by UPM (decision record). Mapping and building the materials (the implementation of 6.10) is done; `VrchatLook` builds them, and the name `AppearanceBuilder` is not used. The appearance settings screen and choosing which meshes are shown were built on 2026-12-01 (`VrchatAppearance`, `AvatarLookView`; 7.1).
6. **Other shaders:** VRChat standard, Unity standard, the Poiyomi approximation, MToon.
7. **Help:** a VRM included with the work may be used instead, and how to check the terms.
