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
- One more physics mechanism next to SpringBone. Rigid bodies are not replaced with SpringBone, because that moves away from MMD-like swaying. (Replaced on 2026-12-06: swaying parts now run as SpringBones; see the last section.)

**Bundled parts (Unity MMD Tools' `Third Party Notices.md`):** UMTNativePlugin (MIT) with Bullet Physics 2.75 (zlib), Kawazu (MIT) with LibNMeCab and the IPADIC dictionary (NAIST license), PinyinNet (MIT), BMPLoader (MIT), and TGALoader (only the author's attribution, no formal license; to be checked before release). Recorded in the SBOM.

## 2026-12-05: Models Tried

Model files are not put into the repository.

| Model | Source | Terms | What was checked |
|---|---|---|---|
| Gene | Nagoya Institute of Technology | CC BY 4.0. Personal non-commercial use of the design is allowed; commercial use needs contact | Bones, expressions, gaze, physics. No toons |
| Uka | Same | Same | Sleeves move with arm IK bones |
| The sheep avatar | Obtained by the user from its distributor | The distributor's terms (checked by the user) | Look of materials without a toon |
| The rabbit avatar | Same | Same | Look of materials with the model's own toon. The hair image is TGA |

## 2026-12-05: What the Prototype Found

- **Waist bone:** many models have no `腰`, and Unity MMD Tools' bone mapping leaves the hips empty. The nearest parent carrying both the upper body and the legs (`グルーブ` or `センター`) became the hips.
- **Frame rate:** Unity MMD Tools' runtime sets `Application.targetFrameRate` to 60 when it starts. A part that restores it afterwards was added.
- **IK:** Uka's sleeves move with arm IK bones. Turning IK off leaves the sleeves behind, so it stays on.
- **Eyes (1), root space:** `HumanoidRig` rotates in the root's space. Turning the eyes through the rig left out the head's rotation, and the irises slid when the head moved. The eyes are computed from the head's rotation after the body pose is applied.
- **Eyes (2), bone position:** the eye bones sit near the middle of the face (Gene ±0.26 left/right, Uka ±0.1). Turning them directly by a large angle pushes one eye into the face, and a small angle makes the movement hard to see. MMD models' eyes turn by taking a share of the `両目` bone (Gene 0.15, Uka 0.07), and the bundled motions turn only `両目`, up to about 60 degrees. So `両目` is turned, as MMD does.
- **Eyes (3), accumulation:** Unity MMD Tools reads the bones' current rotations to compute inheritance. The eyes are reset to their rest rotations every frame before being set.
- **Look:** Unity MMD Tools gives every material a shadow in the ambient color (0.5). The application's light is a directional light from above, so the front of materials without a toon turned grey (the sheep avatar). MMD draws materials without a toon with a white toon (no shadow). With the shadow of those materials dropped, the model looked the same as the distributor's reference.
- **Cheek lines:** Gene's cheek lines are the author's design (the model's readme has a morph to hide them, 頬全消し). Defaults of a model's own morphs are not read (open issue).
- **Load time:** building the PMX stops the main thread for about 5 seconds.

## 2026-12-05: The User's Decisions

- After the user said the eyes moved too much and looked unnatural, the eyes were changed to turn through `両目`. The user tried it and said it got better.
- The lower limit of the gaze sensitivity went from 50% to 10% (the user's request; common to all formats; `avatar-motion.md`).
- **Decision (user, 2026-12-05):** after trying the prototype, the user decided to support MMD models (system design 7.3), and asked for the import procedure of each format to be written down thoroughly.

## 2026-12-05: Using a Fork That Replaces the TGA Reader

**Found:** the TGALoader bundled with Unity MMD Tools has no license.

- The file carries only its author's attribution ("made by aaro4130 on the Unity forums"). The gist it comes from (mikezila/10557162, 2014) has no license either, and none of its six comments grants one. The original forum post was not found. Unity MMD Tools itself lists it as "no formal license" in `Third Party Notices.md` (0.5.1, checked 2026-12-05).
- Two places in Unity MMD Tools call it directly (texture loading, and the alpha check when building materials). Unity MMD Tools' hook for replacing texture loading (`loadTextures`) would neither remove the file from the distribution nor the call from the material side.
- It also had quality problems. 24-bit pixels get an alpha of 1, which is nearly transparent (also reported in the gist's comments). It does not read run-length encoding, color maps, or pixel order.

**Decision (user, 2026-12-05):** keep it out of the distribution. Write a TGA reader from the TGA 2.0 specification, and replace the old one in a fork of Unity MMD Tools.

**Form:**

- Fork: `https://github.com/Yupopyoi/UnityMMDTools` (public). Upstream 0.5.1 (commit `db35d9cb80ad57a8b2cbd40ad737a3c7bbe2d6c4`) plus one commit (`b10a92e4d329953e00aebdaa79ec4b2384e298f8`, branch `vvs/tga-reader`, tag `0.5.1-vvs.1`).
- Changed: `ThirdParty/ImageLoaders/TGALoader.cs` (our implementation; class and calls as before; MIT), `Third Party Notices.md` (the TGALoader entry removed), `package.json` (version `0.5.1-vvs.1`), and `CHANGELOG.md`.
- No other file changed.
- Why a fork: putting the package in the repository would add 57 MB, including the 47 MB dictionary. A fork keeps the current form of installing a pinned version with UPM (the user's choice).

**Checked:**

- Tests with hand-built TGA files (`MmdTgaTests`, 8 tests): pixel order, the four corners, run-length encoding, grayscale, 16 bits, color maps, broken files.
- Comparison with real images (a temporary test, not in the repository): three of Gene's images, scaled to 1024×768, written by Pillow 11.1.0 as true color, true color with alpha, grayscale, grayscale with alpha, and palette, each plain and run-length encoded, from the bottom and from the top: 60 files. All matched the PNG of the same image to the pixel. On the 9 files the old reader can read (plain, from the bottom, 8, 24, and 32 bits), the colors were the same and only the 24-bit alpha differed (1 in the old reader). Each file took 15–110 ms in the Editor.
- MMD tests pass with Unity MMD Tools installed from the fork.
- Not tried: loading a model that uses TGA images in the application. All three models tried use PNG.

**Updating:** put the same commit on the new upstream version and tag it `<version>-vvs.<number>`. Do not bring the old `TGALoader.cs` back.

**Going back to upstream:** when upstream Unity MMD Tools replaces the reader with a licensed one. No proposal is sent to the author for now (user, 2026-12-05). The fork's diff can be used as a proposal as it is.

## 2026-12-05: Removing the Romanization of Names (the Dictionaries)

**Found:** Unity MMD Tools changes names in two steps. Common names become English from a fixed list (`まばたき` → `blink`), and names the list does not cover become romaji or pinyin with dictionaries (Kawazu, LibNMeCab, IPADIC, PinyinNet). The dictionaries sit under `Resources`, so they go into the build even unused (about 51 MB). This system uses only the list's English names, not the romanized ones.

**Decision (user, 2026-12-05):** remove the dictionaries. They are not added later either.

**Form:** one more commit on the same fork (`350baef1e573d9c9fcd35608b00e3721358fb61e`, tag `0.5.1-vvs.2`).

- The romaji and pinyin conversion, the dictionaries, and what reads them (the `UMTResources` fields, the Editor menu) are removed, and the removed components' entries leave `Third Party Notices.md`.
- Names the list does not cover keep the author's letters, Japanese included. After the conversion, Unity MMD Tools turned everything but ASCII letters, digits, and `_` into `_`. Left as it was, Japanese names would become `____`, so letters and digits of any script now stay. Symbols still become `_`.
- Unity MMD Tools went from about 57 MB to about 5.5 MB.

**Checked (three models; a temporary test, not in the repository):**

- The humanoid bone mapping, the expressions found, and the registration report are the same as with `0.5.1-vvs.1`. The number of Transforms is the same, and no siblings share a name.
- Names changed, for example `kamitomenashi` to `髪留なし` and `komarimayu` to `困り眉`. Only the list's words become English, so some names are mixed, such as `eye尻upげ` (originally `目尻上げ`). Names are not shown on screen for now.
- Loading got faster (Editor): Gene 5.2 s → 4.1 s, Uka 4.5 s → 3.6 s, the sheep avatar 5.0 s → 3.1 s.
- MMD tests (19) pass with the version installed from the fork.

**Updating:** reapply this commit together with the TGA reader commit.

## 2026-12-05: Shadows of Materials with a Toon

**Found:** when the user loaded the rabbit avatar, the shade on the hair and clothes turned dark grey and looked metallic.

- Every material of this model has an ambient color of 0.4, and the hair, clothes, and skin have the model's own toons. The bottom row of the toons (the shadow side) is nearly white: (241, 231, 242) for the hair, (222, 218, 255) for the clothes, (255, 248, 246) for the skin. In MMD, almost no shadow shows.
- Unity MMD Tools does not read toons and uses the ambient color (0.4) as the shadow color. The shadow of materials without a toon had already been dropped, but materials with a toon kept the ambient shadow.
- Spheres (such as the hair's add sphere) are not the cause. Unity MMD Tools puts them in lilToon's MatCap but does not set the keyword lilToonMulti draws it with, so they are not drawn (open issue).

**Decided:** materials with the model's own toon get the shadow color and the shadow border color from the average of the toon's bottom row (detailed design 6.8). Unity MMD Tools is not changed; this module corrects it. Shared toons (`toon01`–`toon10`) ship with MMD and cannot be distributed, so they stay as they are (open issue).

**Checked:** `MmdAvatarTests` (the toon's shadow color, how it is applied to materials). The hair image (TGA, 4096×4096, 32 bits) is itself white and light blue (opened with Pillow).

## 2026-12-05: The Coat Shaking

**Found:** when the user moved the rabbit avatar, the coat's hem and the thigh ornament shook. A temporary test (not in the repository) placed the model without tracking and measured how far the bones physics moves travel each frame.

- **Cause 1 (a Unity MMD Tools bug):** physics advances in 120 Hz steps. On a frame where no step runs, the bones return to the pose without physics and the rigid bodies are not written back. When the screen is faster than 120 fps, the poses with and without physics alternate (at 240 fps the coat moved about 17 mm every frame).
- **Cause 2 (this model's coat):** even at rest, the coat keeps shaking by a few millimeters every physics step. It did not stop with 60 Hz steps, 10 or 20 iterations, all collisions off, or the joint corrections removed. The coat holds its angles between forward and reverse joints, with allowed ranges that do not include 0 degrees. Small tracking movements at the hips make it shake more.

**Decided (user, 2026-12-05, fix both):** cause 2 is handled in this module by smoothing the rotation of the bones physics moves before they are shown (detailed design chapter 7, `MmdSwaySmoothing`).

**Checked (the average change of the coat bones' movement from frame to frame; the top 5% in parentheses):**

| Condition | No smoothing | 20 ms | 35 ms |
|---|---|---|---|
| At rest, 60 fps | 0.77 mm (3.9) | — | 0.21 mm (1.1) |
| Body sway and noise (±0.3°), 60 fps | 2.6 mm (5.6) | 1.6 mm (3.2) | 1.5 mm (2.9) |

The shake at the hair tips was about halved too. The time constant is 35 ms, which was also measured at rest.

## 2026-12-05: Writing Back on Frames Without a Physics Step (the Fork's Third Change)

Cause 1 of the coat shaking (previous section) is fixed in the Unity MMD Tools fork.

- **Decision (user, 2026-12-05, fix both):** one more commit on the fork (`5577e77ca193ca5032d75b22320f3448c9dbcd98`, tag `0.5.1-vvs.3`).
- **Changed:** `Runtime/MMDRuntime/MMDPhysicsManager.cs` writes the rigid bodies back to the bones on frames without a physics step too (the last step's result). `CHANGELOG.md`, `package.json` (version).
- **Checked (a temporary test):** at rest at 240 fps, the average frame-to-frame change of the coat bones' movement went from 16.9 mm to 1.0 mm (about the same as at 60 fps). At 60 fps it does not change (0.87 mm and 0.77 mm).
- **Updating:** reapply this commit together with the TGA reader and dictionary commits. It can be dropped when upstream fixes the same bug.

## 2026-12-06: The Coat's Right Back Jumping, and Which Rotation Is Smoothed

**Found:** the tracking the user recorded (`mmd`) was played on the rabbit avatar in a temporary test (not in the repository) and measured bone by bone. The coat bones' average looked small, but the tip of the right back hem (`coat_4_3_R`) alone dropped about 9 mm and came back every 11 frames (its mirror on the left stays still).

- Turning off its collisions with the wrists and elbows, the hair, or the rear ribbons does not change it. Making the one reverse joint whose angle range differs between right and left (`コート_ヘム_2-3_R-`) match the left does not change it.
- Turning off collisions between coat pieces stops the jumping, but then the front hem sinks into the legs and flails. Collisions between coat pieces are how the model is made, so they are left as they are.
- The smoothed rotations went into the next frame's physics: Unity MMD Tools reads every bone at the start of its update. "Only the shown pose changes" in the previous section was wrong.
- Because the rotation against the parent was smoothed, the longer the time constant, the more the hair swung after the head (hair tip shake from 1.86 mm to 2.39 mm at 35 ms).

**Decided:** smooth the rotation seen from the model's root, and put back the rotations physics solved at the start of the next frame (detailed design chapter 7). The time constant is 70 ms (stability has been preferred over lag before).

**Checked (the recorded tracking, 60 fps, average frame-to-frame change of movement; top 5% in parentheses):**

| Bone | No smoothing | 35 ms | 70 ms | 120 ms |
|---|---|---|---|---|
| Coat, right back tip (`coat_4_3_R`) | 3.84 mm (18.5) | 1.03 mm (4.6) | 0.53 mm (2.3) | 0.31 mm (1.3) |
| Coat, right front tip (`coat_2_3_R`) | 1.02 mm (6.3) | 0.29 mm (2.4) | 0.15 mm (1.3) | 0.09 mm (0.8) |
| Hair tip (`hair_tail_5_L`) | 1.83 mm (6.1) | 1.45 mm (5.5) | 1.66 mm (6.4) | 1.76 mm (6.8) |
| Side hair (`hair_side_2_L`) | 1.08 mm (3.6) | 1.05 mm (3.6) | 1.20 mm (4.0) | 1.27 mm (4.2) |

Both `MmdSwaySmoothingTests` fail on the previous implementation and pass on this one.

## 2026-12-06: The Braids Moving Unnaturally

**Found:** after the change in the previous section, the user said the braided hair moved unnaturally. Measured on the same recorded tracking as the offset from the position without smoothing: with the rotation seen from the model's root smoothed (70 ms), the braid's end was 10.5 mm off on average (28 mm in the top 5%). When the head turns, the braid attached to it is left behind.

- Smoothing the rotation seen from the head the braid hangs from keeps the braid on the head. The offset is 9.3 mm on average (25 mm in the top 5%), and what remains is the delay of the braid's swing relative to the head.
- Smoothing only back-and-forth movement was tried too, but the braid goes back and forth with the head's small movements, so the two could not be told apart, and the offset only went down to 8.2 mm on average. The gain is small for the added mechanism, so it was not taken.

**Decided:** smooth the rotation seen from the part of the body the bone's chain hangs from (the first parent physics does not move; detailed design chapter 7). The time constant stays 70 ms. For the coat that part is the hips, and the result is the same seen from the hips or the root (the right back tip from 3.89 mm to 0.51 mm, top 5% from 18.4 mm to 2.2 mm).

**Checked:** all three `MmdSwaySmoothingTests` pass on this implementation. On the implementation seen from the model's root, "a braid turns with the head without delay" fails; on the first one, seen from the parent, "physics reads the rotations it solved" fails. The user checks the look.

## 2026-12-06: Swaying Parts as SpringBones Instead of Bullet Physics

**Found:** after the smoothing above, the user still saw the rabbit avatar's braids move jerkily and swing along with the head, and the coat keep a slight tremble. Three changes improved what was measured but not what the user saw:

- Playing tracking back on the clock its images were taken on, so the head moves evenly every frame (a separate branch; the frame-to-frame change of the head's speed fell to about a third).
- Stepping Unity MMD Tools' bodies that follow bones by time rather than by the number of steps, and showing the simulated bones one step behind (a trial on the fork, not used; the link between the braid's movement and the number of steps per frame fell from 0.21–0.35 to 0.04).
- Letting physics see the head and hips the chains hang from move slowly (0.15 s), while the model shows them as tracked.

A temporary switch (not in the repository) then froze the sway, so the braids and coat moved rigidly with the head and hips. With it the judder was gone (user). So the cause is Bullet's swaying itself, stepped at 120 Hz against the frame rate, not the head's movement or rendering.

**Options:**

| Option | Assessment |
|---|---|
| Keep tuning Bullet in the fork | Three tries changed nothing visible. The native part has no source in the package |
| Our own physics | Large: joints, limits, collisions |
| VRM SpringBones (as unitypackage PhysBones, `avatar-vrchat-import.md` 6.6) | Runs once a frame on the job system already in use, with the user's sway tuning. Not MMD's exact swaying |

**Decided (user, 2026-12-06):** run swaying parts as SpringBones and turn Bullet off (detailed design chapter 7). This replaces "rigid bodies are not replaced with SpringBone, because that moves away from MMD-like swaying" at the top of this record. `MmdSwaySmoothing` (with the low-pass of the head and hips) and `MmdFrameRateGuard` are removed. The fork's write-back (tag `0.5.1-vvs.3`) is no longer needed; the fork is not changed again for now.

**Values:** the first mapping took the stiffness from the joints' rotation springs. The user found the hair too stiff and the ears right. In MMD a part is held mostly by how far its joint lets it turn: the rabbit avatar's ears turn 5 degrees on springs of 60, its braids 120 degrees on springs of 500 at the head. The stiffness now comes mostly from the widest allowed turn (detailed design chapter 7). The user: "すごくいい感じ" (very good).

**Checked:** `MmdSpringBonesTests`, `MmdAvatarTests`, `VrchatSpringBonesTests`, and `VrchatAvatarLoaderTests` pass (EditMode). On the rabbit avatar, 60 swaying rigid bodies became 28 chains of 60 joints. The user checked the look in the application: no judder, swaying as expected.

**Left:** per-part tuning (the user wants it), MMD's joint limits, and swaying parts colliding with each other (detailed design chapter 17).

## 2026-12-18: A Still Foot Going Up and Down

**Found:** the user saw only avatar G's model shaking at the feet. By the shake measure its left foot shook 0.63 mm and the right 0.15 mm, the sheep avatar's model's 0, and the left foot went up and down by 1.5 mm every frame. The bones as the rig set them were the same every frame; after Unity MMD Tools' runtime, the leg either stayed or had its knee bent. The runtime skips a leg's IK when the foot is within about 0.35 mm of its IK bone (`math.EPSILON` on the squared distance) and otherwise solves from the pose it finds, and the rig's foot was on that border. Setting the IK links back to the model's own pose before each solve changed nothing, as the runtime already starts from the pose the rig sets.

**Decided:** IK that turns a bone the rig poses is turned off when the model is built (detailed design chapter 7). The rig places those bones, the legs too, as it does on models with no IK; IK that turns only other bones, such as sleeves, stays.

**Checked:** on "1215" with avatar G's model (runtime running), the feet's shake went from 0.63 / 0.15 mm to 0 / 0, the other parts the same, and the pose at 24 s looked the same. `MmdAvatarTests` pass (EditMode).

**Left:** the user's check in the application.
