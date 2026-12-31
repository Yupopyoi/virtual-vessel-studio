# MMD Model (PMX) Import Detailed Design

## 1. Purpose

This document defines the detailed design of loading models handed out for MMD (MikuMikuDance) (PMX) inside the application only, from the zip they are handed out in (system design 7.3, "Loading MMD Models (PMX)").

This document covers:

- Extracting the zip and telling the model (PMX) and the files that look like terms apart in it
- Reading and building the PMX (Unity MMD Tools)
- Humanoid bone mapping, the T-pose reference, mouth shapes, blinks, expressions, and gaze
- MMD's bone mechanisms (inherited rotation, IK; Unity MMD Tools' runtime) and swaying parts (rigid bodies run as SpringBones)
- Corrections to the materials so the model looks close to MMD
- The registration report (what can be read, what cannot, files that look like terms)

The following are out of scope and left for later designs:

- Playing motions (VMD)
- Defaults of a model's own morphs (such as hiding cheek lines) and a screen for users to choose morphs
- Material morphs, the add/multiply distinction of sphere maps, and a close reproduction of edges (outlines)
- PMD (the older format before PMX) and models in a folder rather than a zip

Related system design: 7.2–7.4, 7.6, 7.11, 6.9–6.11 Data Root

Related detailed design: Avatar detailed design (`avatar.md`). This document defines one of its per-format loaders (`avatar.md` chapter 4). It shares the form of the registration report with VRChat avatar import (`avatar-vrchat-import.md`).

History of decisions: decision record `docs/en/decisions/avatar-mmd-import.md` (choice of library, checks on three models, what was found about the eyes and the look, replacing physics with SpringBones)

Prototype referenced: none. The three models checked (Gene, Uka, the sheep avatar) are outside the repository and are not put into it.

### Overview

```mermaid
flowchart LR
    Zip[".zip (user's file)"] --> Import["AvatarImporter<br/>check and copy to Data Root"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/model.mmd"]
    Store --> Loader

    subgraph Mmd["VirtualVessel.Avatar.Mmd"]
        Loader["MmdAvatarLoader"] --> Pkg["MmdPackage<br/>extract and tell apart"]
        Loader --> UMT["Unity MMD Tools<br/>PMXImporter"]
        Loader --> Map["Mapping<br/>MmdReferencePose / MmdExpressions<br/>MmdMaterials / MmdReport"]
        Loader --> Sway["MmdSpringBones<br/>rigid bodies to SpringBones"]
    end

    Loader --> Model["MmdAvatarModel (IAvatarModel)"]
    Model --> Ctrl["AvatarController (unchanged)"]
```

---

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Check the zip, copy it to Data Root, and register it | Avatar (`AvatarImporter`, `AvatarFileCheck`; zip recognition added) |
| Extract the zip, decode names, tell the model to read and the terms files apart | `MmdPackage` |
| Read the PMX, build Unity objects, run MMD's bone mechanisms (inherited rotation, IK) | Unity MMD Tools (`PMXImporter` and its runtime) |
| Humanoid bone mapping, and a stand-in when there is no waist bone | `MmdAvatarLoader` |
| The reference with the A-pose arms and fingers turned to a T pose | `MmdReferencePose` |
| Mouth shapes, blinks, expressions, gaze | `MmdExpressions` |
| Shade materials as their toons do (no shadow without a toon) | `MmdMaterials` |
| The registration report | `MmdReport` |
| Turn the rigid bodies and joints into SpringBone chains and colliders | `MmdSpringBones` |
| Run the chains each frame after Unity MMD Tools, and apply the user's sway tuning | `MmdSpringBoneDriver`, `SpringBoneChains` (shared with unitypackage) |
| Hold one model's objects, apply its pose, destroy them | `MmdAvatarModel` |
| The registration confirmation screen | UI (the avatar Card; the same confirmation screen as for a unitypackage) |

---

## 3. Module Boundaries

- Unity MMD Tools types (`PMXImporter`, `PMXBone`, `PMXMaterial`, and so on) do not leave `VirtualVessel.Avatar.Mmd` (system design 3.5). Other modules and the rest of Avatar see only `IAvatarLoader` and `IAvatarModel`.
- `VirtualVessel.Avatar.Mmd` is added to `AvatarLoaders` in the application composition (`ApplicationComposition`), next to the VRM and unitypackage loaders.
- Unity MMD Tools is not modified apart from TGA reading (6.10), names (6.11), and the physics write-back (chapter 7; no longer used). Behavior that does not fit (physics, shadows) is corrected on this module's side after loading.
- The SpringBones run on UniVRM's job system through `SpringBoneChains` (`VirtualVessel.Avatar.SpringBones`), which unitypackage avatars use too (`avatar-vrchat-import.md` 6.6). UniVRM types stay inside the two loaders and that assembly.

---

## 4. Main Classes and Interfaces

| Class | Kind | Role |
|---|---|---|
| `MmdAvatarLoader` | public, `IAvatarLoader` | Format name `mmd`, extension `.zip`. Connects extraction, reading, and mapping |
| `MmdPackage`, `MmdPackageContents` | internal static / internal | Extracting the zip and telling its contents apart (with pure functions) |
| `MmdAvatarModel` | internal, `IAvatarModel`, `IAvatarSway` | One model: Rig, Expressions, FaceShapes, swaying parts, visibility, disposal |
| `MmdReferencePose` | internal static | Computes the T-pose reference from the A-pose arms and fingers (pure) |
| `MmdExpressions` | internal, `IAvatarExpressions` | Morphs and gaze |
| `MmdMaterials` | internal static | Material corrections |
| `MmdReport` | internal static | The registration report (pure) |
| `MmdSpringBones` | internal static | Builds the SpringBone chains from the rigid bodies and joints (mapping and chains are pure) |
| `MmdSpringBoneDriver` | internal, MonoBehaviour | Runs the chains once a frame after Unity MMD Tools (execution order 10001) |
| `SpringBoneChains` | internal (`VirtualVessel.Avatar.SpringBones`) | Runs SpringBone chains and the user's tuning; shared with unitypackage avatars |

The body pose uses `HumanoidRig`, as for FBX and unitypackage, and face tuning uses `BlendShapeFaceShapes`.

---

## 5. Public API

Only `MmdAvatarLoader` is exposed (`IAvatarLoader`). Nothing is added to `AvatarService`. Registration, listing, selection, and deletion use the same operations as the other formats (`avatar.md` chapter 5).

---

## 6. Data Model

### 6.1 Storing Avatars (System Design 7.11)

- The zip handed out is stored as it is as `DataRoot/Avatars/<AvatarId>/model.mmd` (`AvatarStore` uses the format name as the extension).
- The extracted files and the built result are not stored. Each load extracts into a temporary folder and removes it after reading.
- The Avatar Profile's format name is `mmd` and the format version is the PMX version (`2.0`, `2.1`). The screen shows the format as "PMX".

### 6.2 Registration

- `AvatarFileCheck` checks a `.zip` file by its leading `PK\3\4` (PKWARE APPNOTE 4.3.7). The size limit is 2 GB, as for a unitypackage (chapter 10).
- Registration loads the model once to check that the human bones are there and that it holds a PMX. On failure the model is not registered (chapter 12).

### 6.3 Contents of the Zip (MmdPackage)

- Name encoding: as it is when marked as UTF-8; otherwise as UTF-8 when it is valid UTF-8, and as Shift_JIS when it is not. Zips made by Japanese tools often have unmarked Shift_JIS names.
- The model to read: among files with the `.pmx` extension, the first that does not look like a light version (`light`, `lite`, `軽量`, `low`), then the shallowest, then by name.
- Files that look like terms: extension `.txt`, `.md`, `.pdf`, `.html`, `.htm`, or `.rtf`, with a name containing `readme`, `license`, `terms`, `利用規約`, `規約`, `はじめに`, `お読みください`, `ライセンス`, and so on. Their names are shown in the registration confirmation (6.9).

### 6.4 Humanoid Bone Mapping

- Unity MMD Tools' bone mapping (by MMD's standard bone names) is used.
- Many models have no waist bone (`腰`). Then the nearest parent carrying both the upper body and the legs (`グルーブ` or `センター`) is the hips (`CommonParent`).
- A model missing any of the 15 bones of the body, arms, and legs (hips, spine, head, three per arm, three per leg) cannot be used as a human body.

### 6.5 Reference Pose (MmdReferencePose)

MMD models are made in an A pose (arms slanting down). The upper arms, lower arms, hands, and fingers turned to point out horizontally from the shoulders are the reference pose (the T pose of `avatar.md` 7.6). PMX bones have no rotation of their own, so the directions come from the bone positions. The body size measurement (`AvatarBodyMeasure`) is also done in this pose.

### 6.6 Mouth, Blinks, Expressions

Unity MMD Tools maps MMD's standard morph names to English names (`まばたき` → `blink`, `あ` → `aa`). Those names are searched.

| Expression | Names searched (earlier first) |
|---|---|
| Blink | `blink` |
| Left blink | `winkLeft`, `leftWink`, `blinkLeft`, `leftBlink`, `wink` (MMD's `ウィンク` closes the left eye) |
| Right blink | `winkRight`, `rightWink`, `blinkRight`, `rightBlink` |
| Mouth (a, i, u, e, o) | `aa`, `ih`, `ou`, `ee`, `oh` |
| Happy, angry, sad, relaxed, surprised | `happy`, `angry`, `sad`, `relaxed`, `surprised` |

Case is ignored. When the same morph is on several meshes, it is applied to all of them.

### 6.7 Gaze (MmdExpressions)

- MMD models' eye bones often sit near the middle of the face. Turning them directly by a large angle pushes one eye into the face.
- So the bone for both eyes (`両目`) is turned. Each eye takes the share of `両目`'s rotation the model sets (inherited rotation). This is how MMD motions move the eyes.
- `両目` is found by the model's structure, not by name: when both eye bones inherit rotation from the same bone with a share above 0, that bone is it (`BothEyesBone`).
- At the edge of the gaze range, `両目` turns 50 degrees left/right and 40 degrees up/down, but less when the share the eyes take (the mean of both eyes) would turn them past 12 and 10 degrees (`BothEyesTurn`, `EyesShare`): on a model whose share is 1, the eyes looked far to the side at 100% gaze (2026-12-30). On a model without `両目`, the eye bones are turned directly by 12 and 10 degrees.
- An eye's rotation is the head's rotation with the look on top (`EyeRotation`). `HumanoidRig` rotates in the root's space, so the eyes are set from the head after the body pose is applied (after `rig.Apply()`).
- Unity MMD Tools' runtime reads the bones' current rotations to compute inheritance. So that the previous frame's result does not accumulate, the eye bones are reset to their rest rotations every frame before being set.
- The gaze sensitivity (`FaceTuning` gaze, 10%–300%) works as for the other formats.

### 6.8 Look (MmdMaterials)

- Unity MMD Tools builds every material with lilToon and gives it a shadow in the ambient color. It does not read toons. Under the application's light (a directional light from above), much of a model turns grey.
- In MMD, the toon image sets the shadow color. A toon is a vertical ramp: the lit side at the top, the shadow side at the bottom.
- MMD draws materials without a toon with a white toon (no shadow side). To match, materials without a toon have lilToon's shadow turned off (`_UseShadow` set to 0 and the keyword `_REQUIRE_UV2` disabled; lilToon does not change what it draws from the value alone).
- A material has a toon when it points to a shared toon (`toon01`–`toon10`) or to one of the model's images that exists (`HasToon`).
- A material with the model's own toon gets lilToon's shadow color (`_ShadowColor`) and shadow border color (`_ShadowBorderColor`) set to the average of the toon's bottom row (`ToonShadowColor`). The border color changes too because Unity MMD Tools sets it halfway to the ambient color, which draws a grey line where the shadow starts. Each toon's color is read once.
- Shared toons ship with MMD, not with the model. Materials pointing to a shared toon keep Unity MMD Tools' shadow (chapter 17).
- As in chapter 3, the shaders and values Unity MMD Tools makes are not otherwise changed.

### 6.9 Registration Report (MmdReport)

A PMX file states no conditions of use. The registration confirmation shows the same report screen as for a unitypackage, with a reminder to check the author's terms.

| Group | Item | When |
|---|---|---|
| Readable | Number of human bones | Always |
| | Number of mouth shapes | One or more |
| | Blink | Both eyes, or left and right |
| | Eye bones | Both eye bones exist |
| | Number of expressions | One or more |
| | Swaying parts (rigid bodies moved by physics) | One or more |
| | Materials (made with a close look) | One or more |
| Unreadable | Mouth shapes | None |
| | Images (number that cannot be read or are missing from the zip) | One or more |

The names of the files that look like terms (6.3) are shown with it.

### 6.10 TGA Images

- The TGA reader Unity MMD Tools bundled (TGALoader) had no license. It cannot be distributed, so it is replaced with a reader written from the TGA 2.0 specification. It is `ThirdParty/ImageLoaders/TGALoader.cs` in a fork of Unity MMD Tools (`Yupopyoi/UnityMMDTools`, tag `0.5.1-vvs.3`), under MIT like the rest of Unity MMD Tools (decision record).
- The names and calls (`UMT.ThirdParty.TGALoader.LoadTGA`) stay as they were, and no other file of Unity MMD Tools changes.
- Read: true color (15, 16, 24, 32 bits), grayscale (8 bits, and 16 bits with alpha), and color-mapped (8 and 16-bit indices), each plain or run-length encoded, from any of the four corners.
- Differences from the old reader: 24-bit pixels get an alpha of 255 (the old one gave 1, nearly transparent). A file that cannot be read gives null rather than an exception. Unity MMD Tools treats a null image as no image (with a warning) or as white.
- A 32-bit image whose every alpha is 0 is read as opaque, because some tools leave the alpha empty.
- The size limit is Unity's texture limit (16384 per side).

### 6.11 Names

- Unity MMD Tools replaces bone, morph, material, and other names with English from a fixed list (`PMXRenameLists.json`; `まばたき` → `blink`, `あ` → `aa`). This module's expressions (6.6) and bone mapping (6.4) look for these English names.
- Upstream Unity MMD Tools turned names the list does not cover into romaji or pinyin with dictionaries (Kawazu, NMeCab, IPADIC, PinyinNet). The dictionaries sit under `Resources`, so they go into the build even unused (about 51 MB). This system does not use the romanized names, so the fork (from tag `0.5.1-vvs.2`) removes them with the dictionaries (decision record).
- Names the list does not cover keep the author's letters, Japanese included. Characters other than letters, digits, and `_` still become `_`. Only the list's words become English, so some names are mixed, such as `eye尻upげ` (originally `目尻上げ`).
- Names are not shown on screen for now. A screen that shows them, such as one for choosing a model's own expressions, uses the original names Unity MMD Tools keeps (`originalName`).

---

## 7. Physics and Bone Mechanisms

- Inherited rotation and movement and IK are computed by Unity MMD Tools' runtime after this module applies the pose (execution order 10000, LateUpdate).
- IK stays on. Some models move parts such as sleeves with arm IK bones (checked on Uka). IK that turns a bone the rig poses is turned off when the model is built (`MmdAvatarModel.TurningRig`, the model's `ikEnabled`): the rig already places those bones, the legs too (avatar detailed design 7.9), and a leg's IK solved again from them flipped between two solutions frame by frame. The runtime skips the solve when the foot is within about 0.35 mm of its IK bone and otherwise bends the knee from the pose it finds, so a still foot of avatar G's model went up and down by 1.5 mm every frame (the user's report, 2026-12-18; 0.63 mm by the shake measure, chapter 11 of the avatar detailed design, and 0 after).
- A bone set to inherit another bone's rotation or movement that takes nothing from it (no bone to inherit from, or a share of 0) is set not to inherit when the model is built (`MmdAvatarModel.IdleConstraints`, the bone's `rotationConstraint` and `translationConstraint`, then the runtime's `RebuildNativeCaches`, which copies them). The runtime counts such a bone as solved all the same, and it puts a solved bone back to its rest pose when the bone has not moved since the last solve, taking it for one that nothing drives: a bone the rig held still went between the pose and its rest every other frame. The sheep avatar's toes inherit the ankles' rotation by 0 and turned 29 degrees a frame while it stood in WAIT02 (2026-12-23). Taking nothing, the setting changes nothing else.
- The Animator is disabled. The pose comes from tracking.
- Unity MMD Tools' Bullet physics is not used (`livePhysics` off). It advanced in 120 Hz steps against the frame rate, and braids juddered however the steps were timed (decision record, 2026-12-06). Without live physics its runtime does not set `Application.targetFrameRate` to 60 either.
- Swaying parts run as VRM SpringBones instead (`MmdSpringBones`, as unitypackage PhysBones do), once a frame after Unity MMD Tools (`MmdSpringBoneDriver`, execution order 10001), so the chains hang from the bones as they are shown.
  - Chains: the bones of rigid bodies in the physics mode or the physics with bone position mode (`Sways`). A chain starts at such a bone whose parent is not one, follows the first such child, and the other such children start chains of their own (`Chains`). The last bone's tail is its first child bone, the tip the PMX gives (a bone or an offset), or else the bone's length on from its parent.
  - Values (provisional, `ToJoint`): MMD holds a part mostly by how far its joint lets it turn (the rabbit avatar's ears 5 degrees, braids 120 degrees). Stiffness = 0.3 + 0.8 × (1 − the widest allowed turn / 120 degrees) + 0.3 × the rotation spring on a log scale up to 500. Drag = 0.2 + 0.4 × the rigid body's angular damping. Gravity = 0.25 × stiffness, downward. The joint's radius is the rigid body's (`Radius`). The joint's limits are not mapped as SpringBone angle limits: they are per axis in the joint's own frame and often not around the rest pose.
  - Colliders: rigid bodies that follow their bones (kinetic), on the objects Unity MMD Tools made for them under their bones (`ColliderBodies`). A sphere stays a sphere, a capsule is a capsule along its Y, a box a capsule along its longest side with its middle half extent as the radius (`ToCollider`). A chain collides with those whose group the mask of any of its rigid bodies holds and whose mask holds that body's group (a coat's hem whose first body collides with nothing and the rest with the legs: taking the first body alone let the legs through the rabbit avatar's coat), as Bullet would (`Collide`). The forearms and hands push only the parts that hang from the head (`Build`, `Below`): the jobs push a joint out of a collider the shortest way, and the side of the sheep avatar's coat, beside the hand hanging into it while it idled, went over from behind the hand to in front of it and back as the hand moved a little, its hem at up to 1.3 m/s (2026-12-23). Left out, the coat stays behind the hand, and a hand goes into a skirt where a motion puts it there. VRoid sets its models up alike: the hair collides with the arms and hands, the skirt only with the thighs. Swaying parts do not collide with each other: a swaying part's collider would sit where the springs left its bone the frame before, and so the sheep avatar's cape and skirt pushed each other back and forth and shook while it stood still (the cape's tips at up to 5 m/s; the user's remark, 2026-12-23).
  - Wide panels: a swaying box at least twice as wide as its joint's sphere is a panel (`Panel`), as the rabbit avatar's lowest coat hem panels (2.1 times as wide), one of them across both thighs. The jobs collide only a sphere at each joint's tail, and that one's sat in the slit between the legs and touched nothing, so the thighs went through the hem's sides (the user's report with a screen recording, VRMA_07 at 44 s, 2026-12-23). Twelve points across the box (four across its width at its middle and at both ends of its height), each a sphere of the box's half thickness, are kept out of the chain's colliders as far as they were out at rest: after the jobs, each panel's joint is turned toward that, three passes at most, and the joints below move along with it (`SpringBoneChains`, `SpringPanels`). Points near the joint's head count only from half the tail's move (`SpringPanels.MinLever`), and each collider's ask is added, so a panel caught between two stays between them. Over the 29 registered motions on the rabbit avatar, frames with clothes inside a collider went from 4833 to 3584; in VRMA_07 from 330 to 171, the deepest from 48 mm to 27 mm (now a forearm, not a thigh). The sheep avatar's skirt panels, 1.6 times as wide, are left out: caught between a thigh and the hand hanging beside it they shook while it stood still, and its eight chains around the legs keep the legs out already.
  - The user's sway tuning (softness, weight; `avatar-vrchat-import.md` 6.11) applies as for the other formats (`IAvatarSway`), also per part (`avatar-vrchat-import.md` 6.11).

---

## 8. State / Lifecycle

### 8.1 Registration

`AvatarImporter` checks the file (6.2), copies it to Data Root, and loads it once with `MmdAvatarLoader`. The report (6.9) is shown, and registration finishes when the user confirms.

### 8.2 Loading (MmdAvatarLoader)

1. Extract the zip into a temporary folder (`%TEMP%/VirtualVesselStudio/mmd/<GUID>`) and tell its contents apart (on another thread).
2. Read the PMX and build Unity objects (main thread).
3. Correct the materials, turn off live physics, disable the Animator, map the bones, compute the reference pose, build expressions and gaze, and build the report.
4. Build the SpringBone chains (chapter 7), create `MmdAvatarModel`, add `MmdSpringBoneDriver`, and return the model hidden.
5. On success or failure, remove the temporary folder. If it cannot be removed, it is left to the system's temporary-file cleanup (nothing else reads it).

If loading fails midway, everything made so far (GameObjects, Meshes, Materials, Textures, Avatar) is destroyed.

### 8.3 Each Frame

`MmdAvatarModel.Apply` applies the body pose (`HumanoidRig.Apply`), gaze (6.7), expressions, and face shapes in that order. Then Unity MMD Tools' runtime computes inheritance and IK, and `MmdSpringBoneDriver` moves the SpringBone chains (chapter 7).

### 8.4 Disposal

`Dispose` stops the SpringBone chains first (their jobs read the bones), then destroys the root GameObject and every object made while loading.

---

## 9. Thread / async

- The zip is extracted on another thread. Cancellation (`CancellationToken`) is checked for each entry.
- Reading and building the PMX run on the main thread, because Unity MMD Tools builds Unity objects in one go. On the models tried, the main thread stops for about 3 to 4 seconds (chapter 17).

---

## 10. Configuration

| Value | Default | Reason |
|---|---|---|
| Zip size limit | 2 GB | Same as a unitypackage. Models with their images (a few hundred MB) fit easily |
| Total extracted limit | 4 GB | Far above real models, and stops zip bombs |
| `両目` angle | 50 degrees left/right, 40 up/down (as far as the eyes stay within 12 and 10) | With the shares on the models tried (0.15, 0.07), the eyes move naturally. Bundled motions go up to about 60 degrees. 12 and 10 on a model whose share is 1 |
| Angle for turning eye bones directly | 12 degrees left/right, 10 up/down | For models without `両目` |

---

## 11. Logging and Diagnostics

- The registration report (6.9) is shown to the user.
- Reasons for failure (the names of missing bones, Unity MMD Tools' warnings) go into the developer message of `AvatarLoadException`.
- Nothing is logged in the per-frame work or for each extracted file. The contents of model files are not logged.

---

## 12. Error Handling and Recovery

| What happens | Shown to the user | Behavior |
|---|---|---|
| Not a zip, or broken | The file cannot be read (`AvatarProblem.NotVrm`, `NotPackage`) | Not registered |
| No PMX inside | No avatar inside (`NoAvatar`) | Not registered |
| Human bones missing | No human-shaped bones (`NotHumanoid`) | Not registered |
| Over a limit | The file is too large (`TooLarge`) | Not registered |
| The PMX cannot be read | It cannot be loaded (`LoadFailed`) | Not registered |
| Some images cannot be read | Shown as unreadable in the registration confirmation | Used without them |

- On failure, streaming continues with the previous avatar (`avatar.md` 5.1).

---

## 13. Security and Privacy

- The zip is treated as untrusted input (system design 7.3).
- Extraction: names that are absolute paths, leave the folder with `..`, or contain characters not allowed in paths are skipped (`TargetPath`). Extraction stops when the total exceeds the limit (chapter 10). The only destination is a temporary folder created anew for each load.
- Executables and scripts inside are neither read nor run. Only the PMX and the images it names are read.
- Reading the PMX is left to Unity MMD Tools. Exceptions from broken files are treated as load failures.
- Files stay on the user's PC only and are sent nowhere.
- Terms: a PMX has no conditions of use. Each registration reminds the user to check the author's terms (6.9). Whether the model may be used is the user's judgment.

---

## 14. Testing

| Test | Kind | Content |
|---|---|---|
| `MmdTgaTests` | EditMode | TGA reading (6.10): pixel order, the four corners, run-length encoding, grayscale, 16 bits, color maps, a 32-bit image with every alpha at 0, broken files (null, no exception), reading streams |
| `MmdSpringBonesTests` | EditMode | Which rigid bodies sway; chains and branches; collision groups, of any of the chain's bodies, and no swaying parts as colliders; bodies left out of a chain's colliders, and the bones hanging from others (2026-12-23); colliders keep the rigid body's shape; boxes much wider than their sphere as panels, with points inside them; narrow turns hold harder than strong springs, damping drags |
| `SpringPanelsTests` | EditMode | A panel's side taken out of a collider its middle never touches; the overlap at rest left, the tail moved no farther than the point must go; a point near the head left out; a panel pressed from either side by two colliders kept between them; nothing without a length |
| `SpringBoneChainsTests` | EditMode | A model placed rather than moved starts its sway again (`Jumped`); a wide panel's sides kept out of a collider its sphere misses |
| `MmdAvatarTests` | EditMode | Choosing the full model over the light one, terms files, Shift_JIS names, names that leave the folder, A pose to T pose, morph names, eye rotation (head and look), finding `両目`, whether a material has a toon and its shadow color, the report's content, the hips stand-in, recognizing a zip, the IK turned off, inheritance that takes nothing (2026-12-23) |
| Manual check | Application | Register the three models (decision record) and check tracking, expressions, gaze, physics, and the look (user, 2026-12-05). Swaying parts as SpringBones on the rabbit avatar (user, 2026-12-06) |

Model files are not put into the repository. Tests that read models are manual checks on a developer's PC.

---

## 15. Performance

- Each frame: only the pose, gaze, and expressions are applied, with no allocation. Inheritance and IK are computed by Unity MMD Tools' runtime (native). The SpringBone chains run on UniVRM's job system (60 joints on the rabbit avatar; not measured).
- Loading: the main thread stops for about 3 to 4 seconds (chapter 9). It happens only at registration and when switching avatars.
- Distribution size: with the dictionaries removed in the fork, Unity MMD Tools is about 5.5 MB (about 57 MB upstream; 6.11). Removing them also made loading 1 to 2 seconds faster.

---

## 16. Directory / Namespace and Dependencies

```text
Assets/VirtualVessel/Avatar/
└─ Mmd/                         VirtualVessel.Avatar.Mmd
   MmdAvatarLoader, MmdAvatarModel, MmdPackage, MmdReferencePose,
   MmdExpressions, MmdMaterials, MmdReport, MmdSpringBones, MmdSpringBoneDriver
└─ SpringBones/                 VirtualVessel.Avatar.SpringBones
   SpringBoneChains (shared with Vrchat/)

Packages/manifest.json          Unity MMD Tools 0.5.1-vvs.3 (MIT; installed by UPM from tag 0.5.1-vvs.3 of the fork Yupopyoi/UnityMMDTools: upstream 0.5.1 with the TGA reader replaced, the dictionaries removed, and the write-back on frames without a physics step; 6.10, 6.11, chapter 7)
```

- Dependencies: `VirtualVessel.Avatar`, `VirtualVessel.Avatar.SpringBones`, Unity MMD Tools, UniVRM's SpringBone jobs (already installed). Unity MMD Tools uses lilToon (already installed).
- SBOM: recorded in `sbom/virtual-vessel-studio.cdx.json`. For the bundled parts (Bullet, BMPLoader), Unity MMD Tools' `Third Party Notices.md` goes into the distribution.

---

## 17. Open Issues

- Loading stops the main thread for about 3 to 4 seconds (chapter 9). Consider a loading display or a way to split the building.
- Defaults of a model's own morphs (for example Gene's morph that hides the cheek lines). A screen for users to choose them per model is undecided.
- The shadow color of materials pointing to a shared toon (`toon01`–`toon10`). Those images ship with MMD and cannot be distributed.
- Spheres are not drawn. Unity MMD Tools puts them in lilToon's MatCap but does not set the keyword lilToonMulti draws it with (`_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A`). When it is set, add and multiply (lilToon's `_MatCapBlendMode` 1 and 3) and sub-textures need handling too.
- Material morphs, edge reproduction.
- Expression candidates: expression morphs not under MMD's standard names (6.6) are not used. A screen for users to choose them is undecided.
- PMD, and models in a folder.
- The SpringBone values are provisional (chapter 7). MMD's joint limits and swaying parts colliding with each other are not reproduced.
- Unity MMD Tools still builds its native physics world when it is enabled, though it never steps it. The fork's physics write-back (tag `0.5.1-vvs.3`) is no longer needed.
