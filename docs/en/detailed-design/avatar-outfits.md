# Separately Sold Outfits Detailed Design

Status: approved (2026-12-03) and reflected in system design 7.3 and 7.11. Keeping outfits per avatar (6.1) is the user's decision too. Implemented (2026-12-04); where the implementation differs from the first draft, this document says what was built and why (6.2, 6.4, 7).

## 1. Purpose

Put outfits sold separately on BOOTH and the like, distributed as unitypackages, on a registered avatar (one registered from a unitypackage). Users need not have Unity, the VRChat SDK, or Modular Avatar (MA below).

- In scope: outfits worn with MA (most outfits today), and outfits without MA whose bone names match the avatar.
- Out of scope (first version): MA menus and animations (Merge Animator, parameters, conditional reactions), Mesh Cutter, World Fixed Object, Visible Head Accessory, and outfits on VRM avatars. They are counted as unreadable and shown at registration (as the report of `avatar-vrchat-import.md` 11).

### Overview

```text
Outfit unitypackage
    ↓ [4] extraction, prefabs, YAML (existing)
    ↓ [2] OutfitScanner      … finds prefabs that can be worn, ranked by how well they match the avatar
    ↓ [2] ModularAvatarReader … reads MA components into an OutfitPlan (the system's own form)
    ↓ [5] FBX, [3] looks (existing)
OutfitPlan + the outfit's objects
    ↓ OutfitAssembler (Avatar Core; knows no format)
Outfit fitted to the avatar's bones → spring bones, constraints, and looks are built by the existing flow
```

## 2. Responsibilities

- Registering, storing, and removing outfits, wearing and taking them off, and showing their parts.
- Reading the meaning of MA components (only [2] knows it; MA's scripts are neither read nor run).
- Fitting the outfit's bones to the avatar's, changing body shapes (BlendShapes), and copying face shapes.

## 3. Module boundaries

- All inside the Avatar module. Other modules use only `IAvatarService`.
- Only `ModularAvatarReader` ([2], `VirtualVessel.Avatar.Vrchat`) knows MA's component names, GUIDs, and the meaning of their values. `OutfitAssembler` knows neither MA nor VRChat and takes only an `OutfitPlan`. Outfits without MA become the same `OutfitPlan` (6.4).

## 4. Main classes and interfaces

| Name | Layer | Kind | Role |
|---|---|---|---|
| `OutfitScanner` | [2] | static | Finds the prefabs in a package that can be worn (with an MA Merge Armature or Outfit Root, or bone names matching the avatar) and ranks them by the share of matching bones |
| `ModularAvatarReader` | [2] | static, pure | Reads MA components from a prefab's YAML into an `OutfitPlan` |
| `OutfitPlan` | Core | immutable data | How bones are matched, where objects attach, body shape changes, copied face shapes, mesh settings, initial visibility, unreadable items |
| `OutfitAssembler` | Core | static | Applies an `OutfitPlan` to the avatar's `Transform` tree (moving matched bones under the avatar's, attaching, BlendShapes, removing triangles); `OutfitAvatar` is the avatar it applies to |
| `OutfitInference` | Core | static, pure | Finds the bone root, prefix, and suffix of an outfit without MA (6.4) |
| `OutfitStore` | Core | class | Stores and deletes `Avatars/<AvatarId>/outfits/<OutfitId>/` |
| `OutfitImporter` | Core | internal class | Registration (8.1): scanning, choosing, confirming, storing |
| `StreamedOutfits` | Core | internal class | The outfit operations of the avatar on the stream (adding, removing, wearing, body shapes of 5) and the rows the card shows. `AvatarService` gives it the avatar on the stream, its profile, and reloading through a narrow interface (`StreamedOutfits.IHost`) |
| `AvatarOutfits` | Core | static, pure | The profile's outfit list: adding, removing, wearing, shape choices, and the rows shown (`AvatarOutfitView`) |
| `VrchatOutfitSource`, `VrchatOutfits` | [2] | internal | Reading an outfit's package and building it on the avatar while the avatar loads (8.2) |

## 5. Public API (added to IAvatarService)

```csharp
Task<OutfitImportResult> AddOutfitAsync(string avatarId, string path,
    Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
    Func<OutfitInfo, Task<bool>> confirm, CancellationToken cancellationToken);
Task<CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken);
Task<CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken);
Task<CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken);
IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits { get; }   // the avatar in use: status (Worn, Off, Failed, Missing, Loading) and body shapes
IReadOnlyObservable<bool> CanWearOutfits { get; }                       // true for avatars registered from a unitypackage
```

- Failures return a `CrudResult` (system design 6.31). Changes apply to the avatar on the stream only; another avatar, or one still loading, returns `Busy`.
- Wearing and taking off reload the avatar (as 7.11 says, the assembled result is not stored).

## 6. Data model

### 6.1 Storage (system design 7.11)

```text
Avatars/<AvatarId>/
    model.vrchat
    avatar-profile.json
    outfits/<OutfitId>/source.unitypackage
```

- Outfits belong to an avatar. An outfit worn by two avatars is stored twice (no reference counting; outfits are up to tens of MB). Removing an avatar removes its outfits.
- Stored as distributed and assembled on every load.

### 6.2 Avatar Profile (added items)

```json
"outfits": [
  {
    "outfitId": "…", "displayName": "…", "sourceFileName": "….unitypackage",
    "sha256": "…", "importedAt": "…", "prefabGuid": "…",
    "worn": true,
    "shapes": { "<body shape name>": 0.0 }
  }
]
```

- Additive only; an older profile without it means "no outfits". `schemaVersion` stays. Unknown items are kept, not dropped (CLAUDE.md 25).
- `shapes` holds only the body shapes the user turned off (0 = off; a missing key means as the outfit's author set it).
- The visibility of an outfit's parts needs no field of its own: the parts are meshes of the assembled avatar, kept in the existing `vrchat.meshes` by their path (the first draft had a `parts` field).
- Unknown items at the top of the profile are kept; unknown items inside an outfit entry are not yet (17).

### 6.3 OutfitPlan

| Item | Contents | MA source |
|---|---|---|
| Bone matching | The path of the outfit's bone root, the path of the avatar's bone, the name's prefix and suffix | Merge Armature (`mergeTarget`, `prefix`, `suffix`) |
| Attachments | An object's path, a human bone (`HumanBodyBones`) and a path below it, how it attaches (keeping its position, and so on) | Bone Proxy (`boneReference`, `subPath`, `attachmentMode`) |
| Body shapes | The avatar renderer's path, the shape name, `Set` (a weight) or `Delete` (remove), a threshold | Shape Changer (`m_shapes`, `m_threshold`); only those active at first |
| Copied face shapes | The outfit's renderer, the avatar's renderer and shape name, the target name, the remap curve | Blendshape Sync (`Bindings`) |
| Mesh settings | The light probe anchor, the bounds' root bone and size | Mesh Settings |
| Initial visibility | An object's path and whether it shows | Object Toggle, Menu Item's `isDefault` |
| Size adjustment | A bone and a scale | Scale Adjuster (`m_Scale`) |
| Unreadable | A count per kind | Merge Animator, Mesh Cutter, menus, and so on |

### 6.4 Outfits without MA

When a prefab has no Merge Armature, an object with the avatar's `Hips` name (apart from a prefix and suffix), at most 6 levels deep, is taken as the outfit's hips, and its parent as the bone root; they are matched the same way. The prefix and suffix come from how the `Hips` names differ, following MA's `InferPrefixSuffix`.

When several objects qualify, the one with the most bones matching the avatar's hierarchy wins (each name, without the prefix and suffix, must exist at the same place under the avatar's hips), then the shallower, then the shorter path. An outfit that adds a short stub chain (such as `Armature/Hips/Spine/Chest/Neck` for an accessory) beside its real armature found the stub by depth alone; this rule was added after a real outfit did so.

## 7. Matching bones (OutfitAssembler)

The result is the same as MA's Merge Armature (per MA's documentation and source; MIT).

1. Walk the outfit's bone tree from the top. With the prefix and suffix removed from a name, a child of the corresponding avatar bone with the same name is its match.
2. Matched bones: each is moved under its avatar bone, keeping its world pose, and the outfit's meshes keep their bone references and bindposes. The skin follows the avatar's bone through it. For an outfit made for the avatar the two bones sit at the same place, so the result equals MA's rebinding; an offset the author left (a hair piece a few centimeters off) stays, as MA keeps it too. The first draft rebound the meshes to the avatar's bones; moving the bones was chosen because spring bones, constraints, and Bone Proxy targets of the outfit keep pointing at the same objects.
3. Unmatched bones (such as the outfit's own spring bones): stay under their parent, which has moved with it, keeping their position within the outfit.
4. Objects under bones that are not bones (accessories and the like) move under the corresponding bone the same way.
5. Spring bones (PhysBone) and constraints are built by the existing flow on the moved `Transform`s.
6. Only the avatar's own objects are matched, never another outfit's: two outfits with the same bone names both go onto the avatar's bones.

Body shapes: `Set` applies the weight. `Delete` removes, from a copy of the avatar's mesh, the triangles with a vertex the shape moves (by more than the threshold), so skin does not poke through clothes. The user can change each shape (`shapes`).

## 8. Flow

### 8.1 Registration

1. "Add outfit" on the avatar's card picks a file (`.unitypackage`).
2. On another thread, the package is extracted and `OutfitScanner` finds the candidates. Without any: "No outfit in this file fits this avatar."
3. With two or more candidates, they are listed by the share of matching bones for the user to choose (the same dialog as choosing an avatar at registration).
4. Confirmation: what can be read, what cannot, and the terms reminder (as for avatars; with `TermsFiles`, their names).
5. Stored in `outfits/<OutfitId>/`, added to the profile, and the avatar reloads.

### 8.2 Loading (added to VrchatAvatarLoader's 8.2)

After the avatar's step 4 (prefab overrides), for each outfit worn: extraction → prefab and FBX → overrides → `OutfitPlan` → `OutfitAssembler`. Then step 5 (rig, face, spring bones, constraints) and step 6 (looks) run with the outfits included.

## 9. Threads / async

Extraction, YAML, and native FBX reading run on another thread. Creating objects and `OutfitAssembler` run on the main thread. Canceling deletes the temporary folder.

## 10. Configuration

None (the package limits are `UnityPackageLimits`).

## 11. Logging and diagnostics

One line per outfit: the counts of matched and unmatched bones, the count of unreadable items, and the load time.

## 12. Error handling and recovery

- When an outfit cannot be read, the avatar shows without it, and the card says "This outfit could not be loaded" (streaming does not stop; CLAUDE.md 21).
- When an outfit's file is gone, its row says so and suggests removing it.

## 13. Security and privacy

- As for avatars, unitypackages are untrusted input (extraction limits, path checks). Scripts and DLLs are neither read nor run.
- Outfits' terms differ per work too. Registration tells the user to check them. Outfit files never go in the repository.

## 14. Testing

- `ModularAvatarReader`, `OutfitScanner`'s ranking, 6.4's prefix and suffix, and triangle removal are pure functions, checked with YAML and meshes made for the tests (`TestPackages`).
- `OutfitAssembler` is checked on a small bone tree: rebinding, reparenting, and keeping bindposes.
- A real outfit: `VrchatOutfitPackageTests` (explicit; the packages stay outside the repository and are named by `VV_OUTFIT_AVATAR`, `VV_OUTFIT_AVATAR_NAME`, and `VV_OUTFIT_PACKAGES`) puts every outfit of the packages on the avatar and checks that each merged bone sits on its avatar bone. In place of a comparison with Unity, a merged bone's distance from the avatar's bone is the measure: 0 for an outfit made for the avatar.
- Results (2026-12-04, a free avatar and 7 free packages, 19 outfits with and without MA): all loaded; merged bones at 0.00 cm except two hair and tail pieces at 3.6 and 4.6 cm, offsets their authors left. A dress without MA merged 63 bones. Loading took about 2.2 s for the avatar alone and 2.3 to 4.8 s with one outfit.
- `AvatarService` and the avatar Card (UI PlayMode) are checked with fakes: adding, wearing, shape switches, removing, and reloads.

## 15. Performance

An outfit is expected to add 0.2 to 1 second to loading (from the avatars' results). With three outfits worn, an avatar stays within the 5-second loading target. Per frame, only copying face shapes (Blendshape Sync) is added.

## 16. Directory / namespace

```text
Avatar/Runtime/Outfits/   OutfitPlan, OutfitAssembler, OutfitInference, OutfitStore, OutfitImporter, StreamedOutfits (VirtualVessel.Avatar.Outfits);
                          OutfitContracts, AvatarOutfitViews (VirtualVessel.Avatar)
Avatar/Vrchat/Outfits/    OutfitScanner, ModularAvatarReader, VrchatOutfitSource, VrchatOutfits (VirtualVessel.Avatar.Vrchat)
UI/Runtime/Screens/       AvatarOutfitsView (the outfit section of the avatar Card)
```

## 17. Open issues

- An outfit folder may be left behind if the app ends between storing it and saving the profile.
- The avatar used to rank candidates at registration includes the outfits already worn.
- Unknown items inside an outfit entry of the profile are not kept yet.
- Outfit parts switched by MA menus (at first, replaced by the initial visibility and the user's visibility switches).
- Mesh Cutter, conditional reactions (Reactive Components), Merge Animator.
- Outfits on VRM avatars.

## 18. Implementation order

1. Reading: `OutfitScanner`, `ModularAvatarReader`, `OutfitPlan`, and the report (tests with made YAML).
2. Wearing: `OutfitAssembler`'s bone matching, storage, loading (with spring bones and looks).
3. Body: Shape Changer (Set, Delete), Blendshape Sync, Mesh Settings, Scale Adjuster.
4. Screens: the outfit section of the avatar card, registration, wearing and taking off, parts visibility (text goes to proofreading).
5. Outfits without MA (6.4).
