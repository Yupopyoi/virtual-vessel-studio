# MMD Model (PMX) Import Detailed Design

## 1. Purpose

This document defines the detailed design of loading models handed out for MMD (MikuMikuDance) (PMX) inside the application only, from the zip they are handed out in (system design 7.3, "Loading MMD Models (PMX)").

This document covers:

- Extracting the zip and telling the model (PMX) and the files that look like terms apart in it
- Reading and building the PMX (Unity MMD Tools)
- Humanoid bone mapping, the T-pose reference, mouth shapes, blinks, expressions, and gaze
- MMD's bone mechanisms (inherited rotation, IK) and rigid-body physics (Unity MMD Tools' runtime)
- Corrections to the materials so the model looks close to MMD
- The registration report (what can be read, what cannot, files that look like terms)

The following are out of scope and left for later designs:

- Playing motions (VMD)
- Defaults of a model's own morphs (such as hiding cheek lines) and a screen for users to choose morphs
- Material morphs, the add/multiply distinction of sphere maps, and a close reproduction of edges (outlines)
- PMD (the older format before PMX) and models in a folder rather than a zip

Related system design: 7.2–7.4, 7.6, 7.11, 6.9–6.11 Data Root

Related detailed design: Avatar detailed design (`avatar.md`). This document defines one of its per-format loaders (`avatar.md` chapter 4). It shares the form of the registration report with VRChat avatar import (`avatar-vrchat-import.md`).

History of decisions: decision record `docs/en/decisions/avatar-mmd-import.md` (choice of library, checks on three models, what was found about the eyes and the look)

Prototype referenced: none. The three models checked (Gene, Uka, Tsunomaki Watame) are outside the repository and are not put into it.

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
| Read the PMX, build Unity objects, run MMD's bone mechanisms and physics | Unity MMD Tools (`PMXImporter` and its runtime) |
| Humanoid bone mapping, and a stand-in when there is no waist bone | `MmdAvatarLoader` |
| The reference with the A-pose arms and fingers turned to a T pose | `MmdReferencePose` |
| Mouth shapes, blinks, expressions, gaze | `MmdExpressions` |
| Shade materials as their toons do (no shadow without a toon) | `MmdMaterials` |
| The registration report | `MmdReport` |
| Restore the frame rate Unity MMD Tools changes | `MmdFrameRateGuard` |
| Smooth the shake of the bones physics moves before they are shown | `MmdSwaySmoothing` |
| Hold one model's objects, apply its pose, destroy them | `MmdAvatarModel` |
| The registration confirmation screen | UI (the avatar Card; the same confirmation screen as for a unitypackage) |

---

## 3. Module Boundaries

- Unity MMD Tools types (`PMXImporter`, `PMXBone`, `PMXMaterial`, and so on) do not leave `VirtualVessel.Avatar.Mmd` (system design 3.5). Other modules and the rest of Avatar see only `IAvatarLoader` and `IAvatarModel`.
- `VirtualVessel.Avatar.Mmd` is added to `AvatarLoaders` in the application composition (`ApplicationComposition`), next to the VRM and unitypackage loaders.
- Unity MMD Tools is not modified apart from TGA reading (6.10), names (6.11), and the physics write-back (chapter 7). Behavior that does not fit (frame rate, shadows) is corrected on this module's side after loading.

---

## 4. Main Classes and Interfaces

| Class | Kind | Role |
|---|---|---|
| `MmdAvatarLoader` | public, `IAvatarLoader` | Format name `mmd`, extension `.zip`. Connects extraction, reading, and mapping |
| `MmdPackage`, `MmdPackageContents` | internal static / internal | Extracting the zip and telling its contents apart (with pure functions) |
| `MmdAvatarModel` | internal, `IAvatarModel` | One model: Rig, Expressions, FaceShapes, visibility, disposal |
| `MmdReferencePose` | internal static | Computes the T-pose reference from the A-pose arms and fingers (pure) |
| `MmdExpressions` | internal, `IAvatarExpressions` | Morphs and gaze |
| `MmdMaterials` | internal static | Material corrections |
| `MmdReport` | internal static | The registration report (pure) |
| `MmdFrameRateGuard` | internal, MonoBehaviour | Restores the frame rate and removes itself |
| `MmdSwaySmoothing` | internal, MonoBehaviour | Smooths the rotation of the bones physics moves |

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
- At the edge of the gaze range, `両目` turns 50 degrees left/right and 40 degrees up/down. On a model without `両目`, the eye bones are turned directly by 12 and 10 degrees.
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

- Rigid bodies and joints (PMX physics), inherited rotation and movement, and IK are computed by Unity MMD Tools' runtime after this module applies the pose (native, Bullet).
- IK stays on. Some models move parts such as sleeves with arm IK bones (checked on Uka). Leg IK keeps the feet where the model stands.
- Unity MMD Tools' runtime sets `Application.targetFrameRate` to 60 when it starts. `MmdFrameRateGuard` runs after it (execution order 10001), restores the application's value, and removes itself.
- The Animator is disabled. The pose comes from tracking.
- Unity MMD Tools advances physics in 120 Hz steps. Upstream did not write the rigid bodies back to the bones on frames without a step, so on screens faster than 120 fps swaying parts shook between the poses with and without physics. The fork (tag `0.5.1-vvs.3`) writes them back on every frame (decision record).
- `MmdSwaySmoothing` smooths the rotation of the bones physics moves (bones of rigid bodies in the physics mode or the physics with bone position mode; `SwayingBones`) after Unity MMD Tools writes them (execution order 10001), with an exponential average of time constant 70 ms (`Weight`; the same time constant at any frame rate). Some models' coats never settle and keep shaking by a few millimeters, or pieces of a coat touch and part again several times a second (decision record).
  - What is smoothed is the rotation seen from the part of the body the bone's chain hangs from (the first parent physics does not move: the head for hair, the hips for a coat). Smoothing the rotation against the bone's own parent delays the turn physics makes to keep a bone hanging, and the delays add up toward the chain's end, which swings. Smoothing the rotation seen from the model's root leaves a braid behind when the head turns. Bones are processed parents first.
  - Only the shown pose changes. Unity MMD Tools reads every bone at the start of its update, so the next frame's `Update` puts back the rotations physics solved. Otherwise the smoothed pose would go into the next physics step.
  - After a frame longer than 0.1 seconds the bones are shown as they are.

---

## 8. State / Lifecycle

### 8.1 Registration

`AvatarImporter` checks the file (6.2), copies it to Data Root, and loads it once with `MmdAvatarLoader`. The report (6.9) is shown, and registration finishes when the user confirms.

### 8.2 Loading (MmdAvatarLoader)

1. Extract the zip into a temporary folder (`%TEMP%/VirtualVesselStudio/mmd/<GUID>`) and tell its contents apart (on another thread).
2. Read the PMX and build Unity objects (main thread).
3. Set up the frame-rate guard, correct the materials, disable the Animator, map the bones, compute the reference pose, build expressions and gaze, and build the report.
4. Create `MmdAvatarModel` and return it hidden.
5. On success or failure, remove the temporary folder. If it cannot be removed, it is left to the system's temporary-file cleanup (nothing else reads it).

If loading fails midway, everything made so far (GameObjects, Meshes, Materials, Textures, Avatar) is destroyed.

### 8.3 Each Frame

`MmdAvatarModel.Apply` applies the body pose (`HumanoidRig.Apply`), gaze (6.7), expressions, and face shapes in that order. Then Unity MMD Tools' runtime computes inheritance, IK, and physics.

### 8.4 Disposal

`Dispose` destroys the root GameObject and every object made while loading.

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
| `両目` angle | 50 degrees left/right, 40 up/down | With the shares on the models tried (0.15, 0.07), the eyes move naturally. Bundled motions go up to about 60 degrees |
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
| `MmdSwaySmoothingTests` | PlayMode | Physics reads the rotations it solved; a braid turns with the head without delay; a braid's end physics keeps still does not swing when the bone above it does |
| `MmdAvatarTests` | EditMode | Choosing the full model over the light one, terms files, Shift_JIS names, names that leave the folder, A pose to T pose, morph names, eye rotation (head and look), finding `両目`, whether a material has a toon and its shadow color, the smoothed bones and weight, the report's content, the hips stand-in, recognizing a zip |
| Manual check | Application | Register the three models (decision record) and check tracking, expressions, gaze, physics, and the look (user, 2026-12-05) |

Model files are not put into the repository. Tests that read models are manual checks on a developer's PC.

---

## 15. Performance

- Each frame: only the pose, gaze, and expressions are applied, with no allocation. Inheritance, IK, and physics are computed by Unity MMD Tools' runtime (native).
- Loading: the main thread stops for about 3 to 4 seconds (chapter 9). It happens only at registration and when switching avatars.
- Distribution size: with the dictionaries removed in the fork, Unity MMD Tools is about 5.5 MB (about 57 MB upstream; 6.11). Removing them also made loading 1 to 2 seconds faster.

---

## 16. Directory / Namespace and Dependencies

```text
Assets/VirtualVessel/Avatar/
└─ Mmd/                         VirtualVessel.Avatar.Mmd
   MmdAvatarLoader, MmdAvatarModel, MmdPackage, MmdReferencePose,
   MmdExpressions, MmdMaterials, MmdReport, MmdFrameRateGuard, MmdSwaySmoothing

Packages/manifest.json          Unity MMD Tools 0.5.1-vvs.3 (MIT; installed by UPM from tag 0.5.1-vvs.3 of the fork Yupopyoi/UnityMMDTools: upstream 0.5.1 with the TGA reader replaced, the dictionaries removed, and the write-back on frames without a physics step; 6.10, 6.11, chapter 7)
```

- Dependencies: `VirtualVessel.Avatar`, Unity MMD Tools. Unity MMD Tools uses lilToon (already installed).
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
