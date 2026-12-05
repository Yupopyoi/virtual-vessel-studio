# MMD Model (PMX) Import: Decisions and History

History of loading models handed out for MMD (PMX) inside the application only, from the zip they are handed out in (system design 7.3, "Loading MMD Models (PMX)"). The detailed design is `docs/en/detailed-design/avatar-mmd-import.md`.

## 2026-12-05: Comparing Parts That Read PMX

**Trigger:** the user asked for a prototype that makes MMD models usable, and for models to try.

**Compared (licenses checked against GitHub's registered information and the LICENSE files, 2026-12-05):**

| Candidate | Content | License | Last updated | Reads at runtime |
|---|---|---|---|---|
| Unity MMD Tools | For Unity. PMX reading, bones and IK, morphs, physics with Bullet, humanoid bone mapping | MIT (the native physics part UMTNativePlugin is MIT too; the Bullet inside is zlib) | 2026-09 | Yes. Its runtime code has `PMXImporter.Import(path)` and uses no Editor features (checked in the source) |
| unity-mmd-loader | For Unity 6 and URP. Imports PMX as Unity assets | MIT (motion playback is mmd-anim in Rust, MIT) | 2026-11 | Importing is mainly in the Editor. Whether its runtime loading part is usable was not checked |
| Saba | MMD reading and playback in C++ | MIT | 2023-09 | Yes, but the connection to Unity would have to be written |
| MMD for Unity, libmmd-for-unity | For old Unity versions | BSD-3-Clause | 2018 | Stopped |
| MMD4Mecanim | Converts to FBX in the Editor | Its own terms (the original text could not be checked) | — | No (an Editor converter, source not published) |
| Writing our own | The PMX format is published in unofficial documents | — | — | A few hundred lines to read the file. Large once IK, inheritance, and physics are included |

**Chosen:** Unity MMD Tools 0.5.1 (UPM from Git tag 0.5.1, commit `db35d9cb80ad57a8b2cbd40ad737a3c7bbe2d6c4`).

**Reasons:**

- MIT and zlib, distributable with the Apache-2.0 application.
- Reads PMX at runtime and moves rigid bodies and joints with the same Bullet version as MMD (2.75). It includes the native part for Windows 64-bit.
- Builds materials with lilToon, which is already installed for unitypackage avatars.
- Like UniVRM, its version can be pinned and it can be used only inside a dedicated assembly (`VirtualVessel.Avatar.Mmd`).

**Concerns (known when choosing):**

- One author, a young project. The version is pinned, and we can fix it ourselves if it stops (possible under MIT).
- PMD (the older format) and bone morphs are not supported.
- One more physics mechanism next to SpringBone. Rigid bodies are not replaced with SpringBone, because that moves away from MMD-like swaying.

**Bundled parts (Unity MMD Tools' `Third Party Notices.md`):** UMTNativePlugin (MIT) with Bullet Physics 2.75 (zlib), Kawazu (MIT) with LibNMeCab and the IPADIC dictionary (NAIST license), PinyinNet (MIT), BMPLoader (MIT), and TGALoader (only the author's attribution, no formal license; to be checked before release). Recorded in the SBOM.

## 2026-12-05: Models Tried

Model files are not put into the repository.

| Model | Source | Terms | What was checked |
|---|---|---|---|
| Gene | Nagoya Institute of Technology | CC BY 4.0. Personal non-commercial use of the design is allowed; commercial use needs contact | Bones, expressions, gaze, physics. Has toons |
| Uka | Same | Same | Sleeves move with arm IK bones |
| Tsunomaki Watame | Obtained by the user from its distributor | The distributor's terms (checked by the user) | Look of materials without a toon |

## 2026-12-05: What the Prototype Found

- **Waist bone:** many models have no `腰`, and Unity MMD Tools' bone mapping leaves the hips empty. The nearest parent carrying both the upper body and the legs (`グルーブ` or `センター`) became the hips.
- **Frame rate:** Unity MMD Tools' runtime sets `Application.targetFrameRate` to 60 when it starts. A part that restores it afterwards was added.
- **IK:** Uka's sleeves move with arm IK bones. Turning IK off leaves the sleeves behind, so it stays on.
- **Eyes (1), root space:** `HumanoidRig` rotates in the root's space. Turning the eyes through the rig left out the head's rotation, and the irises slid when the head moved. The eyes are computed from the head's rotation after the body pose is applied.
- **Eyes (2), bone position:** the eye bones sit near the middle of the face (Gene ±0.26 left/right, Uka ±0.1). Turning them directly by a large angle pushes one eye into the face, and a small angle makes the movement hard to see. MMD models' eyes turn by taking a share of the `両目` bone (Gene 0.15, Uka 0.07), and the bundled motions turn only `両目`, up to about 60 degrees. So `両目` is turned, as MMD does.
- **Eyes (3), accumulation:** Unity MMD Tools reads the bones' current rotations to compute inheritance. The eyes are reset to their rest rotations every frame before being set.
- **Look:** Unity MMD Tools gives every material a shadow in the ambient color (0.5). The application's light is a directional light from above, so the front of materials without a toon turned grey (Tsunomaki Watame). MMD draws materials without a toon with a white toon (no shadow). With the shadow of those materials dropped, the model looked the same as the distributor's reference.
- **Cheek lines:** Gene's cheek lines are the author's design (the model's readme has a morph to hide them, 頬全消し). Defaults of a model's own morphs are not read (open issue).
- **Load time:** building the PMX stops the main thread for about 5 seconds.

## 2026-12-05: The User's Decisions

- After the user said the eyes moved too much and looked unnatural, the eyes were changed to turn through `両目`. The user tried it and said it got better.
- The lower limit of the gaze sensitivity went from 50% to 10% (the user's request; common to all formats; `avatar-motion.md`).
- **Decision (user, 2026-12-05):** after trying the prototype, the user decided to support MMD models (system design 7.3), and asked for the import procedure of each format to be written down thoroughly.
