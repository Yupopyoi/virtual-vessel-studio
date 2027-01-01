# Setup Screen

## 1. Purpose

The screen for preparing devices and settings before streaming. It also shows the credits of the software in use.

It has the quick settings Cards (chapter 16), the capture Cards, the audio Card (chapter 11), the voice conversion Cards (chapter 13, being designed), the tracking Card, the avatar Card, the avatar registration Card (5.5), the desktop mascot Card (desktop mascot detailed design), the automatic motions Card (chapter 17), the face tuning Card (chapter 9), the rendering Card (chapter 18), the recording Card (chapter 10), the app settings Card (UI foundation detailed design 7.7), the two credits Cards (chapter 8), and the danger zone Card (chapter 19). Other settings are added with their features.

- The screen is named "Settings" (Japanese 設定) in the navigation and its heading, since it holds the app settings and the credits as well as device setup.
- Its identifier (`setup`), its string keys (`nav.setup`, `setup.*`), and its name in the documents (the setup screen) stay. The identifier is saved as `lastScreen` in `ui-settings.json`, so changing it would lose the screen to return to.

## 2. Layout

The Cards are divided into pages by subject, switched by Tabs at the top of the screen (`components.md` 3.8). With more Cards, a subject had become hard to find, so they are no longer one column (user decision, 2026-10-31).

| Page | Key | Cards |
|---|---|---|
| Quick settings | `setup.page.quick` | The steps to start streaming: avatar, how it moves, game screen, microphone, streaming, lightness, then whether all is ready (chapter 16; without avatars and tracking, the line "Avatars and tracking are not available." in place of the first two) |
| Video | `setup.page.video` | Capture (game screen, sub monitor) |
| Audio | `setup.page.audio` | Audio (chapter 11; without audio, the line "Audio is not available."), BGM, sound effects (chapter 14), voice conversion (chapter 13) |
| Avatar | `setup.page.avatar` | Three tabs of its own (below) |
| Stage | `setup.page.stage` | Lighting (chapter 15; without Stage, the line `setup.lighting.unavailable` 「照明は使用できません。」 / "Lighting is not available." (draft)). Moved off the avatar page (user's request, 2026-12-29). The backdrop is changed on the stream screen editor (chapter 20) |
| Streaming and recording | `setup.page.output` | Rendering (chapter 18), recording (chapter 10; without recording, the line "Recording is not available."), streaming (chapter 12) |
| App | `setup.page.app` | App settings, credits and licenses (chapter 8), danger zone (chapter 19) |

The avatar page grew past one subject, so it has Tabs of its own under the screen's (user's request, 2026-12-26), each a page as the others are:

| Tab | Key | Cards |
|---|---|---|
| Registration | `setup.page.avatar.registration` | Avatar registration (5.5) |
| Avatar settings | `setup.page.avatar.settings` | Avatar (chapter 5), tracking (chapter 4), face tuning (chapter 9; only when avatars are available) |
| Desktop mascot | `setup.page.mascot` | Desktop mascot (desktop mascot detailed design; moved off the avatar tab, user's request, 2026-12-27). On a PC that cannot show it, or without avatars, the line `setup.mascot.unavailable` 「デスクトップマスコットは使用できません。」 / "The desktop mascot is not available." (draft). The mascot's Card also has the row "Avatar motion" (tracking or automatic, chapter 4), the same as the tracking Card's, as the mascot often moves without the camera (user's request, 2026-12-30); either changes the same setting. Then the automatic motions (chapter 17; without them, the line "Automatic motions are not available.") |

Registration is the first tab, as an avatar is registered before it is set up, then "Avatar settings" (the former "Avatar"). The automatic motions no longer have a tab of their own: they are on the desktop mascot's (user's request, 2026-12-29).

- The page last opened is saved as `lastSetupPage` in `ui-settings.json` and opens next time (UI foundation detailed design 8.1): `quick`, `video`, `audio`, `stage`, `output`, `app`, and for the avatar page its tab, `avatar-registration`, `avatar` (avatar settings), or `mascot`. A value not known opens the first page, and so does nothing saved: the quick settings open first, and a page saved before they came (such as `video`) still opens that page (2026-12-26). `motions`, saved while the automatic motions were a page or a tab, opens the desktop mascot's tab (2026-12-29). The avatar page opened with no tab saved opens at its first, Registration.
- Each page starts with links to its Cards (Page Index, `components.md` 3.29) (user's request, 2026-11-22); the avatar page's are in each of its tabs.
- All pages are built, and only the open one shows. Switching pages loses no Card's state.
- The tracking camera has no capture Card; it is chosen in the tracking Card.
- Cards mostly do not collapse. With pages, closing them to keep the screen short is no longer needed. A Card of settings used seldom (such as detailed ones) may, on any page, be a collapsible Card (`components.md` 3.10) that starts closed (user decision, 2026-11-03). As an exception, the BGM and the sound effects Cards (section 14) are collapsible Cards that start open, as they are used often but their lists grow long (user decision, 2026-11-20). The list of automatic motions (chapter 17) is one collapsible Card that starts closed, and the avatar's terms of use (chapter 5) a collapsible Card that starts open (user decision, 2026-12-26).
- The state (Status Indicator) sits at the right end of the Card's title band. The explanation of a problem comes first in the body.
- Every setting is explained in a Help Hint after its name (`components.md` 3.28), not in lines under the row; with no first-run guide, these hints are where the settings are explained (decision record `setup-guidance.md`). Only a note for a situation goes under a row, such as "rtmp:// is not encrypted" or "this PC's GPU has no AV1". A table's columns have the hints after their headings. The texts are in the string tables (keys ending in `.help`); the Japanese is proofread by the user (2026-11-22).

## 3. Capture Card

One per capture source, showing `ICaptureDeviceSource` (Capture) directly.

| Row | Component | Content |
|---|---|---|
| State | Status Indicator (`components.md` 3.13) | The state, and an explanation when there is a problem (chapter 6) |
| Video | Image (256×144, fitted to 16:9) | The captured video, small, to check that the chosen device is the right one; "No video" when there is none |
| Capture | Toggle | On starts, off stops. Whether it was started is saved and restored at the next start |
| Input (game screen only) | Dropdown (Capture board, A window on this PC) | What the game screen is taken from (Capture detailed design 8.6). With "A window on this PC", Device lists the windows open on this PC, one per program (its largest). A chosen device shows its kind. Changing the kind lets go of a device of the other kind. |
| Device | Dropdown, with Button (Secondary) "Search again" beside it (`DeviceRow`) | The devices found. The game screen starts with "Choose a camera" ("Choose the game's window" for windows), the sub monitor with "Automatic (not the main monitor)". A window shows as "Title (program)". With none found, "No device found" ("No window found" for windows). "Search again" lists the devices again. Not a row of its own, so the devices are searched again where one is chosen (user's request, 2026-12-29) |
| Audio (game screen only) | Dropdown | The audio device the game's sound comes from (`GameAudioRow`). The same setting as the game audio's device on the Audio Card (section 11); either place changes it. Choosing a video device chooses the audio device whose name matches. Choosing a window chooses only that game's sound ("Sound of game.exe", Audio detailed design 8.7) whatever audio device was chosen before, and lists it among the choices while a window is chosen, and does not send it to the monitor: the PC plays the game's sound already, so it would be heard twice. Back on a capture board it is sent to the monitor again. Left out when audio is not available |
| Flip left and right | Toggle | Corrects the video's orientation |
| Flip top and bottom | Toggle | Corrects the video's orientation |
| Show the mouse cursor (sub monitor only) | Toggle | On by default |
| Actual video | Description (monospace, Text 2) | Resolution and frame rate (for example `1920×1080 · 59.9 fps`); "—" while not capturing |

- Changes apply at once and are saved (Capture detailed design chapter 10).
- The Capture toggle follows the state. It stays on while waiting for a missing device (`Unavailable`).

## 4. Tracking Card

Shows `ITrackingSource` (Tracking) and the tracking camera (Capture's `camera`) directly (Tracking detailed design 5.4, chapter 11).

| Row | Component | Content |
|---|---|---|
| State | Status Indicator | The state and, if there is a problem, its explanation (4.1) |
| Video | An image (256×144, fit to 16:9) with points and bones over it | The camera image with the tracked body points and bones and hand points and fingers drawn over it. Points in `Primary` and bones in `Accent Line`, each with an `On Accent` outline so they show on bright and dark images alike. Redrawn about every 33 ms. Never on the stream |
| Detected | Description (Text 2) | A mark and a word per part: "Face ✓   Body ✓   Left hand –   Right hand ✓". ✓ tracked, – lost, × disabled; never color alone. Hidden while stopped |
| Load | Description (monospace, Text 2) | Every second: "App 60 fps · Tracking 30/s · CPU 12% · GPU 8% · Avatar shake 0.4 mm". CPU is this application's share of all cores; GPU is the share of a frame the GPU spent on this application's work (Unity's FrameTimingManager; "—" where unknown). System-wide GPU usage cannot be read from Unity and is not shown. The shake is the avatar's most shaking part over the last second ("—" without an avatar; avatar detailed design 11), to check how much the avatar shakes while the user holds still; each part is on the diagnostics screen |
| Avatar motion | Segmented (Tracking, Automatic) | What moves the avatar (avatar detailed design 7.12). With Automatic, the avatar moves by the added motions (chapter 17), and the camera and tracking stop. Turning Track on goes back to Tracking. Only when avatars are available |
| Track | Toggle | On starts tracking (opening the camera), off stops it. Whether it was on is saved and restored at the next start |
| Mirror | Toggle | On by default. Flips the camera image and points left to right, like a mirror. The avatar follows the same setting (Tracking detailed design chapter 10) |
| What moves | Segmented (Face and torso, Upper body, Full body (soon)) | The upper body at first. With Face and torso, the arms and hands stay down, and the hands under "Parts to use" are off and disabled, their choice kept (user's request, 2026-12-31). Full body cannot be chosen yet; it is shown in the disabled color so users know it is coming (Tracking detailed design 6.5, `components.md` 3.18). Japanese: 顔と胴体, 上半身, 全身（準備中） |
| Parts tracked | Toggles "Face", "Body", "Hands", one under another | All on by default. A part turned off is not inferred, which lowers the load, and does not move (Tracking detailed design 6.5). "Hands" covers both hands and the fingers. One under another so they fit a row's control (at most 260px) in every language. A change applies at once and is saved |
| Body movement | Segmented (3D, 2D) | 3D by default. 2D moves the avatar only by the movement seen from the front, without the body's depth (Tracking detailed design 8.6). A change applies at once and is saved |
| Movement speed | Slider (1 to 10, steps of 1) | The smoothing level (Tracking detailed design 8.2). 5 by default (on 2026-10-24 the levels moved two steps and then four more, making a level steady within about 300 ms lag the new 5). A change applies at once and is saved |
| Body detection | Segmented (Light, Standard) | The Pose model (Tracking detailed design chapter 10), Standard by default. A change while tracking restarts it with the new model, and is saved. Heavy ("Precise") is not offered: on the user's camera it tracked worse than standard (2026-10-26) |
| Camera | Dropdown, with Button (Secondary) "Search again" beside it (`DeviceRow`) | The devices found, with "Choose a camera" first. The camera is not opened until one is chosen. "Search again" lists the devices again; not a row of its own, as on the capture Card |

### 4.1 Tracking State Display

| State | Chip | Text |
|---|---|---|
| Stopped | Idle | Stopped |
| Preparing | Idle | Preparing |
| Tracking | Success | Tracking |
| No one in view | Warning | No one in view. Explanation: "Sit in front of the camera so your face and upper body are in view." |
| A camera must be chosen | Warning | Waiting for the camera. Explanation: "Choose the webcam to track with in Camera." |
| Camera not found | Warning | Waiting for the camera. Explanation: "The camera is not found. Connect it and it is found again automatically." |
| The game screen's camera | Error | Cannot track. Explanation: "The game screen capture uses this camera. Choose another camera." |
| Failed | Error | Cannot track. Explanation: "The camera could not open or tracking could not start. Check that no other app is using the camera." |

- Developer problems such as a missing MediaPipe plugin are shown to users as a failure.
- The toggle stays on while waiting for the camera or MediaPipe.

## 5. Avatar Card

Shows `IAvatarService` (Avatar) directly (Avatar detailed design 5.1, 6.2, 6.4). Registering and unregistering are on the registration tab (5.5), apart from the avatar in use (user's request, 2026-12-26).

| Row | Part | Content |
|---|---|---|
| State | Status Indicator | The state, and an explanation when there is a problem (5.1) |
| Image | Image (96×96, fitted in a square) | The image in the model of the avatar in use; "No image" when there is none |
| Avatar to use | Dropdown | "None" first, then the registered avatars' names. One that cannot be loaded is "Avatar that cannot be loaded". Choosing loads and swaps at once |
| Format | Description (Text 2) | "VRM 1.0". VRM 0.x is "VRM 0.x (converted to 1.0 when loaded)". An avatar registered from a unitypackage is "unitypackage". An MMD model (zip) is "PMX 2.0" and so on. "—" when none |
| Outfits | Row "Outfits" (Help Hint) with Button "Add outfit", and a row per outfit | Only for avatars registered from a unitypackage (5.3) |
| Body motion | Heading "Body motion" (Help Hint), Sliders "Breathing", "Weight shift", and "Hips follow" (0% to 200% in steps of 10, 100% by default; each with a Help Hint) | Shown for every avatar. Sets the amount of each small movement of standing still (Avatar detailed design 7.9; user's decision, 2026-12-08). At 0% that movement stops. Takes effect at once and is saved in the avatar's avatar-profile.json. First in "Advanced settings" |
| Sway | Heading "Sway" (Help Hint), Sliders "Softness" and "Weight" (-100 to +100 in steps of 10; the middle keeps the author's values) | Shown only when the avatar in use has secondary motion (VRM and unitypackage alike). Takes effect at once and is saved in the avatar's avatar-profile.json (VRChat avatar import detailed design 6.11). Softness: further right sways more easily and longer, further left is stiffer and settles sooner. Weight: further right hangs down more (user's decision, 2026-11-29). Below them, when the avatar has two parts or more: Select "Part" (Help Hint; the parts by their bones' names, not translated, but for the breasts' parts, listed last as "Other" without their names: a hidden feature, whose softness further right swings wider and rings back like a spring before it stops, VRChat avatar import detailed design 6.11), Sliders "Softness" and "Weight" for that part (added to the whole), and Button "Reset part" (enabled only when the part has a change). One part at a time keeps the card short on models with many parts (user's decision, 2026-12-06) |
| Expressions | Heading "Expressions" (Help Hint), a Dropdown per row: "Joy", "Anger", "Sadness", "Surprise" | Shown only for an avatar registered from a unitypackage that has animations moving face shapes. The choices are "None" first, then the animations' names (as their authors wrote them; not translated). At first, the one guessed from the names. Takes effect at once and is saved in the avatar's avatar-profile.json |
| Look | Heading "Look" (Help Hint), Dropdowns "Material" and "Shader", Sliders "Shadow strength", "Outline width", and "Rim light" (0 to 100% in steps of 5), Button "Back to automatic" | Shown only for an avatar registered from a unitypackage. Material names are the author's (not translated). The shaders are Toon (lilToon), Realistic (Lit), Light shading (Simple Lit), and No shading (Unlit); the image and color carry over to each. The three sliders show only for Toon. "Back to automatic" works only when that material was changed. Takes effect at once and is saved in the avatar's avatar-profile.json (VRChat avatar import detailed design 7). Changing colors comes in a later version |
| Shown parts | Heading "Shown parts" (Help Hint), a name and a Switch per mesh | Shown only for an avatar registered from a unitypackage. Names are the author's. At first as the prefab shows them; ones the prefab hides can be shown too. Takes effect at once and is saved |
| Terms of use (set by the model's author) | A collapsible Card, open at first (user decision, 2026-12-26), with rows of name and value (values in Text 2) | Model name, authors, who may use it as an avatar, commercial use, excessive violence, excessive sexual content, political or religious use, antisocial or hateful content, credit, redistribution, modification, (VRM 0.x only) the license name, the license URL, and other terms' URLs. Conditions the file does not state say "Not stated". Only `https` URLs get an "Open" button beside them, which opens the browser only when pressed |

Body motion, Sway, Expressions, Look, and Shown parts sit in a collapsible Card "Advanced settings" inside the avatar Card, closed at first (user's decision, 2026-12-01). Every avatar has body motion, so "Advanced settings" always shows while an avatar is in use, and does not show without one (2026-12-08).

- Choosing, registering, and unregistering run one at a time across this Card, the registration Card (5.5), and the quick settings (chapter 16); meanwhile the choice and the buttons are disabled.
- A failed registration (not VRM, too large, missing bones, cannot load, already registered, cannot save) shows the explanation of 5.1 in a failure notice (`components.md` Notice).
- Text written by the author is shown as plain text (never read as rich text).

### 5.1 Avatar State Display

| State | Chip | Text |
|---|---|---|
| Not chosen | Idle | Not chosen |
| Loading | Idle | Loading |
| Shown | Success | Shown. When a swap failed, its explanation is added |
| Cannot load | Error | Cannot load. The explanation depends on the problem: "This model cannot be used because its humanoid bones are incomplete." "The avatar could not be loaded. Check that the file is not damaged." "Could not save. Check the free space at the save location." |

Explanations of registration problems:

| Problem | Explanation |
|---|---|
| Unreadable type | This file cannot be registered. Choose a file with the extension .vrm, .unitypackage, or .zip. |
| Too large | The file is larger than the limit. Choose a VRM file of up to 1 GB, or a unitypackage or zip of up to 2 GB. |
| Already registered | This model is already registered. |
| Unreadable package | The file could not be read. Check that the unitypackage or zip is not broken. |
| No avatar | This file contains no avatar that can be used. |
| Not humanoid | This avatar cannot be used: its bones are not set up as a humanoid. |

### 5.2 Registration Confirmation Dialog

- Title "Register this avatar?", action button "Register" (Primary).
- The body is "Check the terms of use set by the author before registering." When who may use it as an avatar is not "everyone", it is "This model is not set to be usable as an avatar by everyone. Check the terms of use to see whether you may use it."
- Under the body, the terms rows of chapter 5 are shown (read only: no "Open" buttons, and Tab moves only between the buttons). When long, only that part scrolls (up to 280px high).
- A unitypackage (2026-12-02): its file states no conditions, so the body is "This avatar's file does not state its conditions of use. Be sure to check this avatar's terms of use." Under the body, instead of the terms rows, the heading "What this avatar can use" and the "Usable" and "Not available at this stage" lines with their counts (the report of VRChat avatar import detailed design 11). When the package has files that look like terms (documents whose names include 利用規約, terms, readme, and so on), their names are shown with a reminder to check them. It scrolls up to 320px high.
- An MMD model (zip, 2026-12-05): a PMX states no conditions either, so the same body as for a unitypackage, the "What this avatar can use" lines (the report of MMD model import detailed design 6.9), and the names of files in the zip that look like terms are shown.
- When the package has two or more usable avatars (such as for PC and Quest), a dialog "Which avatar do you want to register?" comes first. Body "This package contains {count} avatars. Lighter versions, such as for Quest, are listed lower."; a Dropdown of the avatars' names (as the author wrote them); action button "Choose". The first full version is chosen at first. The choice is kept in the profile, and the same avatar loads from then on.

### 5.3 Outfit Section

The screen of the separately sold outfits detailed design (`avatar-outfits.md`). The text was proofread by the user (2026-12-04).

- "Add outfit" opens a file dialog offering unitypackages only. When the package has two or more outfits, "Which outfit do you want to add?" comes first, with a Dropdown. Each is named by the author's prefab name with its folder in parentheses (many share a name, such as for PC and Quest). The body is "This file has {count} outfits.". The best fitting come first, and the first of them is chosen at first.
- The confirmation then is the same as registering an avatar (5.2, unitypackage): the terms reminder and the "Usable" and "Not available at this stage" lines. The action button is "Add".
- For the seconds the package takes to read, a Chip (Idle "Reading the outfit") shows under the title row. Without it the button seemed not to have been pressed (user's remark, 2026-12-04).
- A row per outfit: its name (as the author wrote it), a Chip when it could not be put on (Error "Could not be put on") or its file is gone (Warning "Outfit file not found"), Switch "Wear", and Button (Danger) "Delete". An outfit without its file cannot be worn, so it has no Switch. An outfit just put on, before the avatar has loaded again, has a Chip (Idle "Loading"), to tell it from a failure (user's remark, 2026-12-04).
- Several outfits can be worn at once. Accessories such as hairstyles and tails are added as outfits too, so limiting it to one would rule out combining them. Two clothes overlap, and the help says so (user's decision, 2026-12-04).
- When an outfit changes body shapes, a line per shape follows its row: "Hide body (shape name)" or "Fit body shape (shape name)" with a Switch. Shape names are the author's.
- Deleting asks first with a Danger confirmation ("The copy of "{name}" in this app is deleted. Your original file is kept").
- Wearing, taking off, and switching shapes reload the avatar, so every control of the section is disabled meanwhile. Failures show as failure notices.

### 5.4 Motion Section

Moved to the automatic motions Card (chapter 17, 2026-12-26; that Card is on the desktop mascot's tab now): motions belong to the whole app rather than to an avatar, and come many at a time.

### 5.5 Avatar Registration Card

On the avatar page's tab "Registration" (`setup.page.avatar.registration`), apart from the avatar in use (user's request, 2026-12-26). The Card is "Avatar registration". The new text is a draft awaiting the user's proofreading.

| Row | Part | Content |
|---|---|---|
| Register | Button (Primary) "Register an avatar…", Button (Secondary) "Use the sample avatar" | "Register an avatar…" opens the file-picking screen (VRM files, 3D avatars' unitypackages, and MMD models' zips; the type is named "VRM, 3D avatars (unitypackage), and MMD (zip)"; MMD added 2026-12-05. The screens do not name the other application (VRChat): user's decision, 2026-11-29) and registers after the confirmation dialog (5.2). "Use the sample avatar" registers the sample shipped with the application (`Samples\otoha-chan.vrm`; `tests/samples/` in the Editor) without picking a file, after the same confirmation. Not shown when there is no sample (user's decision, 2026-11-22; decision record `setup-guidance.md`). The two buttons are one above the other: side by side they overflowed the 260px control (user's report, 2026-11-22). With an L space below it that sets it apart from the list (user's decision, 2026-11-29) |
| Registered avatars | Row "Registered avatars" (Help Hint), then a row per registered avatar | Each row: the name ("Avatar that cannot be loaded" for one that cannot), a Chip (Success "In use") on the avatar in use, its format (Text 2, as on the avatar Card; left out when not known), Button (Secondary) "Terms of use" (only when its model could be read), and Button (Danger) "Unregister" (tooltip as the old row's help). Any of them can be unregistered, the one in use too, which then goes from the screen. With none, "No avatars are registered." |

- Unregistering asks first with the Danger confirmation dialog ("The copy of the model in this app is deleted. Your original file is kept."), with the avatar's thumbnail (when it has one) and its name in one row under the body (user's report, 2026-11-29).
- "Terms of use" shows the avatar's terms without choosing it (user's request, 2026-12-27): a dialog with the title "Terms of use (set by the model's author)", the body "The terms of use written in this avatar's model.", the same rows as on the avatar Card, and one button, "Close" (the information style, `components.md` 3.11). The URLs show as text without "Open": focus in a dialog stays on its buttons, as in the confirmation before registering.
- An avatar still listed after unregistering shows the failure notice "Could not save. Check the free space at the save location.".
- Registration failures and the confirmation are as before (5.1, 5.2).

New strings (draft):

| Key | Japanese | English |
|---|---|---|
| `setup.page.avatar.registration` | アバター登録 | Registration |
| `setup.page.avatar.settings` | アバター設定 | Avatar settings |
| `setup.avatar.registration.title` | アバター登録 | Avatar registration |
| `setup.avatar.registered` | 登録済みのアバター | Registered avatars |
| `setup.avatar.registered.help` | このアプリに登録したアバターです。登録を解除すると、アプリに保存したモデルの複製を削除します。元のファイルは残ります。 | The avatars registered in this app. Unregistering one deletes the copy of its model saved in the app; the original file stays. |
| `setup.avatar.registered.none` | 登録されているアバターはありません | No avatars are registered. |
| `setup.avatar.registered.inuse` | 使用中 | In use |
| `setup.avatar.registered.terms` | 利用条件 | Terms of use |
| `setup.avatar.registered.terms.body` | このアバターのモデルに書かれている利用条件です。 | The terms of use written in this avatar's model. |

## 6. Capture State Display

Shape, color, and text are always combined (`design-system.md` 3.4).

| State | Chip | Text |
|---|---|---|
| Stopped | Idle | Stopped |
| A device must be chosen | Warning | Stopped. Explanation: "Choose the capture board under Device. A camera is never opened by itself, so a webcam does not show you by mistake." |
| A window must be chosen | Warning | Stopped. Explanation: "Choose the game's window under "Device"." |
| Starting | Idle | Starting |
| Waiting for video | Idle | Waiting for video |
| No signal | Warning | Waiting for video. Explanation: "No video is arriving. Check the game device's power and cable connection." |
| Capturing | Success | Capturing |
| Device not found | Warning | Device not found; still looking. Explanation: "Connect the device and it is found again automatically." |
| Window not found | Warning | Device not found; still looking. Explanation: "It looks again when the game starts. A minimized window cannot be found." Closing the game also shows this, and starting the game again starts capturing by itself |
| The tracking camera | Error | Could not capture. Explanation: "Tracking uses this camera. Choose another device." |
| Failed | Error | Could not capture. Explanation: "Another app may be using the device." |

- A missing plugin (`PluginMissing`) is shown to users as a failure (Capture detailed design 6.2).

## 7. Strings

Keys are `setup.quick.*` for what only the quick settings have (their other rows use their own Cards' keys), `setup.capture.*` for the capture Cards, `setup.tracking.*` for the tracking Card, `setup.avatar.*` for the avatar Card and the avatar registration Card (and the motions, now on their own tab: `setup.avatar.motions.*`, `setup.motions.*`), `setup.face.*` for the face tuning Card, and `setup.credits.*` for the credits Card. The texts are those in the tables of chapters 3–6, 8, and 9 (Japanese with the same meaning).

## 8. Credits and Licenses Card

Lists the software and assets in use from the SBOM shipped with the application (`sbom/virtual-vessel-studio.cdx.json`). The full license texts are read from the files shipped with the application (development workflow 18.1.2).

There are two Cards, placed at the end of the app settings page in this order. Voice Lab's training environment alone has dozens of Python packages, and in one Card they would bury the application's own components.

Both are collapsible Cards (`components.md` 3.10) that start closed. Few people read them, and open they would fill most of the page with long lists (user decision, 2026-11-13). When the SBOM cannot be read, the Card does not collapse, so its problem shows.

| Card | Title | Components listed |
|---|---|---|
| The app | "Credits and licenses: the app" | The application itself first, then the distributed components (`required`) in the SBOM's order |
| Voice Lab's Python environment | "Credits and licenses: Voice Lab's Python environment" | The components not distributed but installed on the user's PC when Voice Lab's training environment is set up (`optional`), in the SBOM's order. The SBOM puts the main ones first, such as Python, RVC, its pretrained models, VoxCPM, its model, PyTorch, and uv, followed by the other packages by name (development workflow 18.1.2). Not shown when the SBOM has no `optional` components |

| Row | Component | Content |
|---|---|---|
| Introduction | Description (Text 2) | The app: "Virtual Vessel Studio uses the following software and assets. Where the full license text is included, open it with "Show full text"." Voice Lab's Python environment: "When the training environment for making voices in Voice Lab is set up, the following software and models are installed on this PC. They are not part of the app, so each one's full license text is published by its provider." |
| A row per component | Looks like a Setting Row | The name on the left, and below it "version · supplier · license" (only what the SBOM gives; Caption, Text 3). The ones built into another are indented by spacing L (24px) under it. Development-only components (`excluded`) are in neither Card |
| Full text | Button (Secondary) "Show full text" / "Hide full text" | Only on components whose SBOM entry names license files. Opens the full text below the row. With several files, each starts with its file name (monospace) |
| Full text box | A scrolling box (up to 320px high, Surface 3 background, Radius S) | The full text (Caption, Text 2). It scrolls on its own so that a long notices file does not stretch the screen |

- Names, versions, license names, and full texts are shown as written in the files, as text (never parsed as Rich Text), and the same in every language.
- A Markdown file (`.md`) is shown without its marks, as headings, paragraphs, items, and table rows, with links as their text and address (the user's review, 2026-11-15; `MarkdownText`). Other files are shown line by line.
- The SBOM is read when the screen is built; a full text when it is first opened.
- When the SBOM cannot be read, only the app Card is shown, and it says "The credits could not be read. Try restarting the app." instead of the rows. A missing file shows "The full license text is missing." in its box. The developer log records the file's path and the reason.
- Where the files are read: in a built application, the executable's folder (`licenses/` and so on); in the Editor, the repository files that `tools/release/license-files.json` names as their sources.
- Paths written in the SBOM are read only inside that folder (paths with `..`, absolute paths, and `\` are not read). The SBOM ships with the application, so no trust boundary is crossed, but even an edited SBOM cannot make the screen read other files.

## 9. Face and Finger Tuning Card

Tunes, part by part and while watching the avatar, how strongly the user's face shows on the avatar's (Avatar detailed design 7.4). The tuning is the user's and stays when the avatar changes.

| Row | Component | Content |
|---|---|---|
| Introduction | Description (Text 2) | "With tracking running, watch the avatar's movement while you adjust. Higher values show an expression with less movement. Under each slider is how far the avatar moves now." |
| Video | Image (384×216, 16:9) | The middle of the stream, enlarged so the expression can be seen. "No video" when there is none |
| Picture height | Slider (0 to 100%, steps of 5%), under the video | Which height of the avatar frame (Stage detailed design 7.2) is shown (0% the frame's bottom, 100% its top); of the whole stream without an avatar. 85% at first (where the camera's default position puts the face of an avatar of average height). The face's height depends on the avatar's, so the user sets it. Not saved |
| Zoom | Slider (100 to 400%, steps of 10%), under the picture height | How much the picture is enlarged. 100% shows the avatar frame's whole height (the whole stream without an avatar); 220% at first. Across, it shows the frame's middle. Because both follow the frame, the face stays in view however small or far to the side the avatar is placed (user's report, 2026-11-19). The picture keeps the stream's shape and never shows past the stream's edges. The face's size depends on the avatar, so the user sets it (user's request, 2026-10-21). Not saved |
| Winks | Toggle | Whether one eye may close alone. Off by default. While off, "Winking" is disabled |
| Per part | Slider (50 to 300%, the gaze from 10%; steps of 10%) with a bar under it | Eye closing, winking, brows (surprise, anger, sadness), mouth, gaze, and smile. 100% is the default. The bar is how far the avatar moves that part now (0 to 100%), redrawn about every 50 ms |
| Finger bend, thumb bend | Slider (50–200%, in 10% steps) | How strongly the fingers bend (avatar detailed design 7.5). 100% is the default. Both sliders have the same Help Hint. The hands are seen with the picture's height and zoom |
| Reset everything | Button (Secondary) "Reset" | Puts every part and the fingers back to 100% and turns winks off |

- The video is on the left and the sliders on the right, so the avatar stays in view whichever slider moves. On a narrow window the sliders wrap below the video.
- The bars are progress bars (`components.md` 3.15) without a title; the introduction says what they show.
- A change applies to the avatar on the stream at once and is saved (`avatar-settings.json`).
- When avatars are unavailable (no Avatar), this Card is not placed. While no avatar is chosen, the bars stay still.
- The crop is made by placing the whole stream enlarged inside a frame, shifting it, and hiding what is outside the frame. Changing the shown part of Unity's Image (its UV rectangle) was not redrawn (2026-10-21).

## 10. Recording Card

Shows `IRecordingService` (Video) directly (`RecordingCard`); details in recording detailed design 18.2.

| Row | Content |
|---|---|
| Folder | On the right, "Change…" (Windows' folder screen) and "Open" (Explorer). The folder's path is under the description, where it wraps (`components.md` 3.9) |
| Quality | Segmented: Standard, High. The bitrates (6 Mbps, 12 Mbps) are in the Help Hint |
| Format | Segmented: AV1, H.264. The Help Hint says AV1 is recommended and when to choose H.264. Without an AV1 encoder on the GPU, AV1 cannot be chosen and the line under the row says why (recording detailed design 18.2) |
| Free space | Free space on the folder's drive, read again every 10 seconds while the Card is shown |
| Video | Size, frame rate, and container (1920×1080, 30 fps, MP4); fixed for now |

- Changes are used from the next recording; a recording in progress keeps the settings it started with.
- Recording is started and stopped on the live screen (`live.md`).

| Key | 日本語 | English |
|---|---|---|
| `setup.recording.title` | 録画 | Recording |
| `setup.recording.unavailable` | 録画は使えません。 | Recording is not available. |
| `setup.recording.folder` | 保存先 | Folder |
| `setup.recording.folder.help` | 録画したファイルを保存するフォルダーです。変更は次の録画から反映されます。 | Where recordings are saved. A change applies from the next recording. |
| `setup.recording.folder.pick` | 変更… | Change… |
| `setup.recording.folder.pick-title` | 録画の保存先を選んでください | Choose where to save recordings |
| `setup.recording.folder.open` | 開く | Open |
| `setup.recording.quality` | 画質 | Quality |
| `setup.recording.quality.help` | 標準は6 Mbps、高画質は12 Mbpsです。高画質ではきれいに映りますが、ファイルの大きさが約2倍になります。1時間の録画で、標準は約2.7 GB、高画質は約5.4 GBです。 | Standard is 6 Mbps and High 12 Mbps. High looks better, and its files are about twice as large. An hour of recording is about 2.7 GB in Standard and about 5.4 GB in High. |
| `setup.recording.quality.standard` | 標準 | Standard |
| `setup.recording.quality.high` | 高画質 | High |
| `setup.recording.codec` | 形式 | Format |
| `setup.recording.codec.help` | AV1を推奨します。同じ画質で、ファイルが小さくなります。古い編集ソフトを使用するなどで録画ファイルを開けない場合は、H.264を選択してください。 | AV1 is recommended: smaller files at the same quality. If the files cannot be opened, for example in an older editor, choose H.264. |
| `setup.recording.codec.no-av1` | このPCのGPUはAV1に対応していないため、H.264で録画します。 | This PC's GPU does not support AV1, so recordings use H.264. |
| `setup.recording.codec.av1` | AV1 | AV1 |
| `setup.recording.codec.h264` | H.264 | H.264 |
| `setup.recording.free` | 空き容量 | Free space |
| `setup.recording.free.help` | 保存先のドライブの空き容量です。10秒ごとに取得します。 | The free space on the folder's drive, read every 10 seconds. |
| `setup.recording.free.value` | {size} GB | {size} GB |
| `setup.recording.free.unknown` | わかりません | Unknown |
| `setup.recording.format` | 映像 | Video |
| `setup.recording.format.help` | 録画する映像の解像度とフレームレートです。 | The resolution and frame rate of the recorded video. |
| `setup.recording.format.value` | {width}×{height}・{rate} fps・MP4 | {width}×{height}, {rate} fps, MP4 |

## 11. Audio Card

Shows `IAudioService` (Audio) as a mixer (`AudioCard`, `components.md` 3.25): a row each for the sources (the microphone, the game audio, BGM, sound effects) and the monitor, in shared columns. BGM and sound effects have no device, so their Device column is blank (chapter 14). Another source adds only a row. Details in audio detailed design 18.

| Row | Content |
|---|---|
| Source | The name and a Status Chip of its state (Off, Starting, Running, Muted, Not found, Unavailable; a shape and text) |
| Device | Select, "None" first; an unplugged device stays as "A device not connected now". The sound of a game on this PC shows as "Sound of game.exe". The game audio's is chosen on the capture Card (chapter 3), so here it is disabled and only shows the device's name. The monitor chooses its output |
| Volume | Slider, -60 to +12 dB |
| Hear | Toggle; not on the monitor's row |
| Noise removal | Toggle, on the microphone's row only. On by default, and it works without voice conversion too (the user's decision, 2026-11-11; audio detailed design 8.6). Saved in the project's Audio Profile |
| Mute | Toggle |
| Level | Level Meter, -60 to 0 dB |

Under a row, only when there is a problem, what happened and what to do; when microphone access is denied, "Open microphone privacy settings". Each column is explained in a Help Hint after its heading (components.md 3.28), not in lines under the table (the user's request, 2026-11-11). The monitor's row explains its output in a Help Hint after the row's name. That the game audio's device is chosen on the Video page is the tooltip of its disabled device choice. Under the table, the stream and recording audio delay (Slider, 0 to 1000 ms, 300 ms by default; audio detailed design 8.5).

- When the Card is narrower than 870 px, the column headings hide, rows wrap, and each control carries its name.
- Devices are listed again every 5 seconds while the Card is shown.
- The microphone starts on Windows' default input device on first use; the game audio starts on "None" (choose the capture board's audio; choosing its video device does this, section 3).

| Key | 日本語 | English |
|---|---|---|
| `setup.audio.title` | 音声 | Audio |
| `setup.audio.unavailable` | 音声は使えません。 | Audio is not available. |
| `setup.audio.microphone` | マイク | Microphone |
| `setup.audio.game` | ゲームの音声 | Game audio |
| `setup.audio.music` | BGM | BGM |
| `setup.audio.sound-effect` | 効果音 | Sound effects |
| `setup.audio.source` | 音の元 | Source |
| `setup.audio.device` | デバイス | Device |
| `setup.audio.device.help` | 音声入力に使う機器です。なお、ゲームの音声の機器は「映像」ページで選択してください。 | The device the sound comes in from. The game audio's device is chosen on the Video page. |
| `setup.capture.audio` | 音声 | Audio |
| `setup.capture.audio.help` | ゲームの音を取り込む機器です。映像の機器を選択すると、同じ機器の音声が自動で選択されます。「音声」ページの「ゲームの音声」と同じ設定です。 | The device the game's sound comes from. Choosing a video device chooses its audio too. It is the same setting as Game audio on the Audio page. |
| `setup.audio.device.none` | なし | None |
| `setup.audio.device.missing` | 接続されていないデバイス | A device not connected now |
| `setup.audio.device.application` | {name} の音 | Sound of {name} |
| `setup.audio.gain` | 音量 | Volume |
| `setup.audio.gain.help` | 配信と録画に入れる音量です。0 dBが元の大きさです。 | The volume in the stream and recordings. 0 dB is the original level. |
| `setup.audio.mute` | ミュート | Mute |
| `setup.audio.mute.help` | オンの間、その音を配信と録画に入れないようにします。 | While on, the sound is kept out of the stream and recordings. |
| `setup.audio.level` | レベル | Level |
| `setup.audio.level.help` | 現在の音の大きさです。メーターが右端に届く場合は、音が割れる可能性があるため、音量を下げてください。 | How loud the sound is now. If the meter reaches the right end, the sound may distort, so lower the volume. |
| `setup.audio.state.off` | オフ | Off |
| `setup.audio.state.starting` | 開始中 | Starting |
| `setup.audio.state.running` | 動作中 | Running |
| `setup.audio.state.not-found` | 未発見 | Not found |
| `setup.audio.state.failed` | 使えません | Unavailable |
| `setup.audio.state.muted` | ミュート中 | Muted |
| `setup.audio.problem.not-found` | デバイスが接続されていません。接続すると自動で使い始めます。 | The device is not connected. It is used again as soon as it is connected. |
| `setup.audio.problem.in-use` | ほかのアプリがこのデバイスを専有しています。そのアプリを閉じるか、そのアプリの設定で専有を解除してください。 | Another application is using this device exclusively. Close it, or turn off exclusive use in its settings. |
| `setup.audio.problem.access-denied` | Windowsの設定で、マイクへのアクセスが許可されていません。「マイクのプライバシー設定を開く」から、デスクトップアプリのアクセスを許可してください。 | Windows does not allow access to the microphone. Open the microphone privacy settings and allow desktop apps to access it. |
| `setup.audio.problem.failed` | デバイスを開けませんでした。もう一度選び直してください。続く場合は診断画面のログを確認してください。 | The device could not be opened. Choose it again; if it keeps happening, check the log on the Diagnostics screen. |
| `setup.audio.open-privacy` | マイクのプライバシー設定を開く | Open microphone privacy settings |
| `setup.audio.monitored` | 聞く | Hear |
| `setup.audio.monitored.help` | 「モニター」の出力先から聞くことができます。配信と録画には影響しません。スピーカーではマイクに音が入るため、ヘッドホンの使用を推奨します。 | Lets you hear the source on the Monitor output. It does not change the stream or recordings. Headphones are recommended: speakers leak into the microphone. |
| `setup.audio.denoise` | ノイズ除去 | Noise removal |
| `setup.audio.denoise.help` | 話していない間の、キーボードやマウスなどの音を除去します。声の変換を使わない場合にも有効です。 | Removes keyboard, mouse, and other sounds while you are not speaking. It works without voice conversion too. |
| `setup.audio.game-device` | ゲームの音声の機器は、「映像」のページで選びます。 | The game audio's device is chosen on the Video page. |
| `setup.audio.monitor` | モニター | Monitor |
| `setup.audio.monitor.device` | 出力先 | Output |
| `setup.audio.monitor.help` | 自分で聞く音を出す機器です。ヘッドホンを選択することを推奨します。配信と録画には影響しません。 | The device that plays what you hear yourself. Headphones are recommended. It does not change the stream or recordings. |
| `setup.audio.delay` | 配信・録画の音声の遅延 | Stream and recording audio delay |
| `setup.audio.delay.help` | アバターの動きは、カメラの映像から読み取る分だけ、声より遅れます。配信と録画の音声をこの時間だけ遅らせて、動きに合わせます。自分に聞こえる音は遅れません。 | The avatar moves later than your voice, by the time it takes to read the motion from the camera. Streaming and recording get the sound this much later to match the motion. What you hear is not delayed. |

## 12. The Streaming Card

`IStreamingService` (Streaming) is shown directly (`StreamingCard`). The rows and their behavior are in the streaming detailed design 18.2. The stream key's value is never shown, and the dialog that registers it uses a masked field. Once a key is registered, "Register…" reads "Change…" and the dialog "Change the stream key", saying the key in use is replaced: registering again replaces the saved key with the new one (user's question, 2026-12-29; the user proofread the "Change" texts). While streaming no row can change, and the Card says why.

| Key | 日本語 | English |
|---|---|---|
| `setup.streaming.title` | 配信 | Streaming |
| `setup.streaming.unavailable` | 配信は使えません。 | Streaming is not available. |
| `setup.streaming.locked` | 配信中は変更できません。 | These cannot change while streaming. |
| `setup.streaming.destination` | 配信先 | Destination |
| `setup.streaming.destination.help` | YouTube、Twitch、ほかのRTMP(S)のサーバーから選択します。 | Choose YouTube, Twitch, or another RTMP(S) server. |
| `setup.streaming.destination.youtube` | YouTube | YouTube |
| `setup.streaming.destination.twitch` | Twitch | Twitch |
| `setup.streaming.destination.custom` | 他のサーバー | Other server |
| `setup.streaming.url` | サーバーのURL | Server URL |
| `setup.streaming.url.help` | YouTubeとTwitchは既定のままで使用できます。<br>ほかのサーバーでは、rtmp:// または rtmps:// で始まるURLを入力してください。 | YouTube and Twitch work with the default.<br>For another server, enter a URL that starts with rtmp:// or rtmps://. |
| `setup.streaming.url.placeholder` | rtmps://example.com/live | rtmps://example.com/live |
| `setup.streaming.url.invalid` | rtmp:// または rtmps:// で始まるURLを入力してください。 | Enter a URL that starts with rtmp:// or rtmps://. |
| `setup.streaming.url.unencrypted` | rtmp:// は暗号化されません。ストリームキーも暗号化されずに送られます。rtmps:// を使用することを推奨します。 | rtmp:// is not encrypted, and neither is the stream key sent over it. rtmps:// is recommended. |
| `setup.streaming.key` | ストリームキー | Stream key |
| `setup.streaming.key.help` | 配信先のサイトに表示されるキーです<br>YouTube Studioの場合：「ライブ配信」<br>Twitchの場合：クリエイターダッシュボードから「設定」→「配信」<br>キーを知っている人は、このチャンネルで配信できるため、ほかの人に見せないでください。アプリはWindowsの資格情報マネージャーに保存し、登録したあとは表示しません。 | The key shown by the destination<br>YouTube Studio: Go live<br>Twitch: Settings > Stream in the Creator Dashboard<br>Anyone who knows it can stream on your channel, so do not show it to others. The app saves it in Windows Credential Manager and does not show it after it is registered. |
| `setup.streaming.key.registered` | 登録済み | Registered |
| `setup.streaming.key.not-registered` | 未登録 | Not registered |
| `setup.streaming.key.register` | 登録… | Register… |
| `setup.streaming.key.remove` | 削除 | Remove |
| `setup.streaming.key.dialog.title` | ストリームキーの登録 | Register the stream key |
| `setup.streaming.key.dialog.body` | 配信先のストリームキーを入力してください。 | Enter the stream key from the destination. |
| `setup.streaming.key.dialog.field` | ストリームキー | Stream key |
| `setup.streaming.key.dialog.confirm` | 登録 | Register |
| `setup.streaming.key.change` | 変更… | Change… |
| `setup.streaming.key.change.title` | ストリームキーの変更 | Change the stream key |
| `setup.streaming.key.change.body` | 新しいストリームキーを入力してください。今登録しているキーを上書きします。 | Enter the new stream key. It overwrites the key registered now. |
| `setup.streaming.key.change.confirm` | 変更 | Change |
| `setup.streaming.key.failed` | 登録できませんでした。もう一度試してください。 | It could not be registered. Please try again. |
| `setup.streaming.key.remove.title` | ストリームキーを削除しますか？ | Remove the stream key? |
| `setup.streaming.key.remove.body` | 配信するには、もう一度登録が必要です。 | You will need to register it again to stream. |
| `setup.streaming.key.remove.confirm` | 削除 | Remove |
| `setup.streaming.codec` | 形式 | Format |
| `setup.streaming.codec.help` | AV1を推奨します。同じビットレートできれいに映ります。配信が正常に行えない場合は、H.264を選択してください。 | AV1 is recommended: it looks better at the same bitrate. If the stream does not work properly, choose H.264. |
| `setup.streaming.codec.no-av1` | このPCのGPU、または配信先がAV1に対応していないため、H.264で配信を行います。 | This PC's GPU or the destination does not support AV1, so the stream uses H.264. |
| `setup.streaming.codec.av1` | AV1 | AV1 |
| `setup.streaming.codec.h264` | H.264 | H.264 |
| `setup.streaming.bitrate` | 映像のビットレート | Video bitrate |
| `setup.streaming.bitrate.help` | 1920×1080・30 fpsの場合は6 Mbps、1280×720・30 fpsの場合は3 Mbpsを推奨します。60 fpsの場合は、その1.5倍が目安です。回線の上りの速度より低くしてください。高くするほどきれいに映りますが、回線に余裕がないと配信が途切れます。 | 6 Mbps is recommended for 1920×1080 at 30 fps, and 3 Mbps for 1280×720 at 30 fps. At 60 fps, about one and a half times that. Keep it below your connection's upload speed. Higher looks better, but without room on the connection the stream breaks up. |
| `setup.streaming.test` | 接続テスト | Connection test |
| `setup.streaming.test.help` | サーバーに接続できるかを確認します。配信は開始しません。 | Checks that the server can be reached. The stream does not start. |
| `setup.streaming.test.run` | テスト | Test |
| `setup.streaming.test.ok` | 接続できました。 | Connected. |

## 13. The Voice Conversion Card

Shows `IVoiceConversion` (Voice) (`VoiceCard`). It goes on the Audio page, under the Audio Card: it is processing on the microphone, so it sits on the microphone's page. Mock-up: https://claude.ai/artifact/4XQ54BFpSmHzcqtrfq6G4R (reviewed by the user, 2026-11-10)

It should be usable with simple settings alone (the user's request, 2026-11-03). With the window fixed at 1 s, noise removal was the only detailed setting left, and it moved to the Audio Card (chapter 11), so it is one Card (13.2).

### 13.1 The Voice Conversion Card

A status chip at the right end of the title (Running ✓, Loading ○, Off ○, Unavailable ×, Stopped ×).

| Row | Control | What it does |
|---|---|---|
| Convert my voice | Toggle | Off, your own voice goes to the stream and recordings as it is. On, the microphone is kept out until the voice is ready and whenever it cannot convert (Voice detailed design 12); it shows on meanwhile and can be pressed even without a voice or a GPU, so turning it off always brings your own voice back. Saved and restored at start: for someone streaming with a changed voice, starting off and sending their own voice is the worse failure (user's decision, 2026-11-10) |
| Voice | Select | The usable voices made in Voice Lab. The prototype's voice is for developers and not listed (only on the Diagnostics screen). Choosing saves it in the Voice Profile (Voice detailed design 6.2) |
| Match the pitch automatically | Toggle, Measure again | Under the name, "Your voice 200 Hz → this voice 285 Hz (+6)"; "not measured" before measuring |
| Pitch adjustment | Slider | -24 to +24 semitones, added to the automatic shift when that is on; the Help Hint's text changes with automatic on or off. Under the name, "Converted pitch 317 Hz (total +8)" (user's check, 2026-11-10) |
| Finish | Four sliders, Reset the finish | The chosen voice's body, clarity, brightness, and air (-6 to +6 dB). A change is kept with the voice and heard on the stream at once. Disabled without a voice (Voice detailed design 8.6; the user's decision, 2026-11-15) |

The Help Hint of "Convert my voice" also says that voice conversion uses the GPU (the user's request, 2026-11-11: keep the screen's text short).

- Without a usable GPU: the Card starts with "Voice conversion cannot be used on this PC" and why, and every row is disabled (13.3).
- Without a voice: the Card starts with "No voice" and "Open Voice Lab", and the other rows are disabled. While Voice Lab is off in the settings, a sentence says where to turn it on instead of the Button.
- Stopped, or the voice cannot load: the Card starts with what stopped, that the microphone is kept out of the stream and recordings, that turning it off and on tries again, and that left off your own voice goes out (2026-11-15). It comes before "No voice", as it says what the stream gets. With `onFailure` set to `PassThrough`, it says your own voice goes out.
- What you hear (13.4), If conversion stops, and Read the notes on use come later: they need a change to the audio stage, the failure behavior, and the terms (Voice Lab detailed design 8.2).

### 13.2 Fixed Values

The window (how much HuBERT and the generator see at once) is fixed at 1 s and is not a choice (user decision, 2026-11-03). With the user's speech before the window, the user heard no difference with 2.5 s or 5.4 s, and 1 s is the lightest on the GPU (Voice detailed design chapter 17). There is no simple choice by what comes first (Lighter GPU, Smoothness) either: no combination has a reason to be chosen.

The overlap at joins is 50 ms only, not a choice (user decision, 2026-11-03). A choice would need two generators and two templates for every voice.

### 13.3 PCs Without Enough GPU

A PC without enough GPU should not use this feature (the user's remark, 2026-11-03). Which GPUs are enough is not known, so voice conversion cannot be turned on only when there is no usable GPU (user decision, 2026-11-03): when the GPU cannot compute (no compute shaders, or software rendering).

There is no Expected delay row. With the window and the overlap fixed, the delay is always about 0.38 s, so it does not help choose (the user's judgment, 2026-11-03).

### 13.4 What You Hear

The converted voice is heard about 0.38 s late, which makes rhythm hard when singing (Voice detailed design chapter 17). With My own, the monitor gets the microphone as it is, and the stream and recordings get the converted voice. It needs a change to Audio's processing stage, so it comes in a separate step (audio detailed design 8.3).

### 13.5 Strings

| Key | 日本語 | English |
|---|---|---|
| `setup.voice.title` | 声の変換 | Voice conversion |
| `setup.voice.state.running` | 動作中 | Running |
| `setup.voice.state.loading` | 準備中 | Loading |
| `setup.voice.state.off` | オフ | Off |
| `setup.voice.state.unavailable` | 使用不可 | Unavailable |
| `setup.voice.state.stopped` | 停止 | Stopped |
| `setup.voice.no-voice` | 声がありません | No voice |
| `setup.voice.no-voice.body` | Voice Labで声を作成すると、変換先の声を選択できるようになります。 | Make a voice in Voice Lab to choose the voice to convert to. |
| `setup.voice.no-voice.body-lab-off` | 声は、開発中の機能「Voice Lab」で作成します。「アプリ」の設定で「Voice Labを使う」をオンにすると、画面が表示されます。 | Voices are made in Voice Lab, which is still in development. Turn on "Use Voice Lab" in the App settings to show it. |
| `setup.voice.open-lab` | Voice Labを開く | Open Voice Lab |
| `setup.voice.no-gpu` | このPCでは声の変換を使用できません | Voice conversion cannot be used on this PC |
| `setup.voice.no-gpu.body` | 声の変換にはGPUが必要です。使用できるGPUが見つかりませんでした。 | It needs a GPU, and no usable GPU was found. |
| `setup.voice.failed` | 声の変換が停止しました | Voice conversion stopped |
| `setup.voice.failed.body` | 元の声が流れないよう、配信と録画にマイクの音を入れていません。やり直すには、「声を変換する」をオフにしてからオンにしてください。オフのままにすると、元の声が入ります。解決しない場合は、診断画面のログを確認してください。 | Your microphone is kept out of the stream and recordings, so your own voice does not go out. To try again, turn Convert my voice off and on. Left off, your own voice goes out. If it keeps happening, check the log on the Diagnostics screen. |
| `setup.voice.failed.body-pass-through` | 配信と録画には元の声が流れています。もう一度オンにしてください。解決しない場合は、診断画面のログを確認してください。 | The stream and recordings get your own voice. Turn it on again; if it keeps happening, check the log on the Diagnostics screen. |
| `setup.voice.enabled` | 声を変換する | Convert my voice |
| `setup.voice.enabled.help` | オフの場合、元の声が配信と録画に入ります。オンの場合、声の準備を進めている間と、変換に失敗したときは、マイクの音を入れません。声の変換にはGPUを使用します。 | Off, your own voice goes to the stream and recordings. On, the microphone is kept out while the voice gets ready and whenever conversion fails. Voice conversion uses the GPU. |
| `setup.voice.voice` | 声 | Voice |
| `setup.voice.voice.help` | Voice Labで作成した声から選択します。 | Choose from the voices made in Voice Lab. |
| `setup.voice.auto-pitch` | 高さを自動で合わせる | Match the pitch automatically |
| `setup.voice.auto-pitch.help` | 自分の声の高さを測定し、選択した声の高さに合わせます。「測り直す」で測定をやり直せます。 | Measures your voice and moves it to the chosen voice's pitch. Measure again measures it once more. |
| `setup.voice.pitch-match` | 自分の声 {user} → この声 {voice}（{shift}） | Your voice {user} → this voice {voice} ({shift}) |
| `setup.voice.unmeasured` | 測定前 | not measured |
| `setup.voice.remeasure` | 測り直す | Measure again |
| `setup.voice.adjust` | 高さの調整 | Pitch adjustment |
| `setup.voice.adjust.help-auto` | 半音単位で調整します。自動で合わせた高さに加算されます。 | In semitones, added to the automatic match. |
| `setup.voice.adjust.help-manual` | 半音単位で調整します。男声を女声にする場合は、+12前後が目安です。 | In semitones. From a man's voice to a woman's, about +12. |
| `setup.voice.final` | 変換後の高さ {hz}（合計 {total}） | Converted pitch {hz} (total {total}) |

## 14. The BGM and Sound Effects Cards

Under the audio Card (chapter 11) on the Audio page are the BGM Card and the sound effects Card (BGM and SE detailed design; 2026-11-17). The registered files are listed a row each, as a table (`components.md` 3.24). Both are collapsible Cards (`components.md` 3.10) that start open. As their lists grow long, the one not in use can be closed (an exception to the screen-wide rule; user decision, 2026-11-20). Whether they are open is not remembered.

| Column | What it holds |
|---|---|
| Reorder | A "≡" mark at the row's start (`text-3`; not a button, the same mark as the Layer List's grip). Dragging it up or down moves its row; while dragging, the row is dimmed and an Accent Line marks where it lands (as the Layer List, `components.md` 3.20). The mark takes no focus. By keyboard, with the focus on one of the row's buttons, `Ctrl`+Up and Down move it by one, and the focus stays on the same control of the moved row (its Rename button if that one cannot take it) (not while typing a name). The live screen's BGM choice and sound effect buttons follow the same order |
| Play | Icon Button. For BGM it plays the file on the stream and in recordings, and turns into stop (■) while it plays. For a sound effect each press plays it from its start, overlapping. Disabled until it is loaded, with a tooltip saying it is loading |
| Name | A built-in file shows its name in the screen's language until renamed (`bgm-se.md` 6.3). Takes the rest of the width, cut with an ellipsis, its tooltip holding it whole. For BGM a Status Chip after the name says Playing, or Cannot play (by shape and text) |
| Length | Minutes and seconds, monospaced, right-aligned. Blank when the file does not say |
| Loop | BGM only. Toggle, on by default; a change applies from the next play. Explained by a Help Hint after its heading |
| Volume | Slider, -60 to +12 dB: the file's own, apart from the BGM and sound effects rows of the mixer. The BGM that plays takes it at once |
| Shortcut | Sound effects only. Pressed, it says "Press keys" and waits with an Accent Line border. Keys pressed with `Ctrl`, `Alt`, or `Shift` are assigned (they play it whichever app is in use; `bgm-se.md` 8.3). A key alone is not assigned, and the tooltip says a modifier is needed. `Esc` cancels; `Delete` or `Backspace` removes them. While it waits it takes every key (Tab does not leave it; `Esc` does). The keys are shown monospaced, as "Ctrl+Alt+1", or "None". Keys another sound effect has are not assigned, and the Card says why under the rows. When another app holds the keys, a Status Chip "Keys used by another app" (a warning shape and text) follows the name. Explained by a Help Hint after its heading |
| Actions | Rename (the name turns into a field where it is, and the button into Save; 1 to 60 characters), Delete (after a confirmation; the original file stays). Delete is disabled for the BGM that plays, with the reason in its tooltip |

- Add a file… is under the rows. The file dialog offers WAV and MP3. The chosen file is checked, and when it cannot be registered the Card says why (another format, unreadable, a sound effect over 30 seconds, cannot be saved). It is registered under its file name, which can be changed later.
- Button (Secondary) "Add samples" is next to it, only while a sample of the Card's kind is not in the list: the BGM and sound effects that come with the app are added only when the user asks, not at the first start (user's decision, 2026-12-30; `bgm-se.md` 6.3). It adds only the missing ones, never one twice, so a deleted sample can be added again. While adding, it is disabled; when some cannot be added, the Card says so ("cannot be saved"). The quick settings' BGM step has it too, as it shows this Card.
- The sound effects Card has Stop sound effects at the right of its title, stopping every sound effect that sounds.
- With nothing registered, a line says what to add.
- The mixer (chapter 11) gains BGM and sound effects rows. They have no device, so the Device column is blank, as is Noise removal. Hear is on by default.
- The live screen's audio (`live.md`) gains BGM and sound effects, with a note and a speaker as their icons, crossed out when muted.

| Key | 日本語 | English |
|---|---|---|
| `setup.bgm.title` | BGM | BGM |
| `setup.bgm.add.help` | WAVまたはMP3のファイルを追加します。アプリはファイルの複製をローカルに保存します。 | Adds a WAV or MP3 file. The app keeps a copy of the file on this PC. |
| `setup.bgm.gain.help` | このBGMの音量です。再生している間も変更できます。 | This BGM's volume. It can be changed while it plays. |
| `setup.se.title` | 効果音 | Sound effects |
| `setup.se.add.help` | 30秒までのWAVまたはMP3のファイルを追加します。アプリはファイルの複製をローカルに保存します。 | Adds a WAV or MP3 file of up to 30 seconds. The app keeps a copy of the file on this PC. |
| `setup.se.gain.help` | この効果音の音量です。鳴らしている間も変更できます。 | This sound effect's volume. It can be changed while it plays. |
| `setup.clips.name` | 名前 | Name |
| `setup.clips.length` | 長さ | Length |
| `setup.clips.loop` | ループ | Loop |
| `setup.clips.loop.help` | 曲の終わりで先頭に戻り、繰り返し再生します。変更は次の再生から反映されます。 | Plays again from the start at the end. A change applies from the next play. |
| `setup.clips.gain` | 音量 | Volume |
| `setup.clips.add` | ファイルを追加… | Add a file… |
| `setup.clips.samples` | サンプルを追加 | Add samples |
| `setup.bgm.samples.help` | アプリに付いているBGMを追加します。配信や動画で自由に使えます。 | Adds the BGM that comes with the app, free to use in streams and videos. |
| `setup.se.samples.help` | アプリに付いている効果音を追加します。配信や動画で自由に使えます。 | Adds the sound effects that come with the app, free to use in streams and videos. |
| `setup.clips.rename` | 名前を変更 | Rename |
| `setup.clips.save` | 保存 | Save |
| `setup.clips.delete` | 削除 | Delete |
| `setup.clips.move` | ドラッグで並べ替えます。行のボタンを選択したうえで、Ctrl+↑↓を押下しても移動可能です。 | Drag to reorder, or select one of the row's buttons and press Ctrl+Up or Ctrl+Down. |
| `setup.bgm.move` | ドラッグで並べ替えます。行のボタンを選択したうえで、Ctrl+↑↓を押下しても移動可能です。BGMの並び順は、ライブ画面の一覧にも反映されます。 | Drag to reorder, or select one of the row's buttons and press Ctrl+Up or Ctrl+Down. The Live screen's list follows the same order. |
| `setup.clips.name.required` | 名前を入力してください | Enter a name |
| `setup.clips.filter` | 音声ファイル | Audio files |
| `setup.bgm.play` | このBGMを配信と録画で再生します。 | Plays this BGM on the stream and in recordings. |
| `setup.bgm.stop` | このBGMを停止します。 | Stops this BGM. |
| `setup.bgm.playing` | 再生中 | Playing |
| `setup.bgm.failed` | 再生できません | Cannot play |
| `setup.bgm.empty` | BGMはまだ登録されていません。WAVかMP3のファイルを追加してください。 | No BGM yet. Add a WAV or MP3 file. |
| `setup.bgm.delete.title` | BGMの削除 | Delete the BGM |
| `setup.bgm.delete.body` | このBGMを削除します。追加した元のファイルは削除されません。 | This BGM is deleted. The file it was added from is not. |
| `setup.se.play` | この効果音を配信と録画で再生します。 | Plays this sound effect on the stream and in recordings. |
| `setup.se.stop-all` | 効果音を停止 | Stop sound effects |
| `setup.se.empty` | 効果音はまだ登録されていません。30秒までのWAVかMP3のファイルを追加してください。 | No sound effects yet. Add a WAV or MP3 file of up to 30 seconds. |
| `setup.se.loading` | 読み込み中です。 | Loading. |
| `setup.se.shortcut` | ショートカット | Shortcut |
| `setup.se.shortcut.help` | クリックしてから、割り当てるキーを押してください。<br>Ctrl、Alt、Shiftのいずれかとの組み合わせのみ登録可能です。<br>Deleteキーでショートカットキーを解除できます。<br>ほかのアプリを使用している間も鳴らせます。 | Click this, then press the keys to assign.<br>Only combinations with Ctrl, Alt, or Shift can be registered.<br>Press Delete to remove the shortcut keys.<br>It plays while you use other apps too. |
| `setup.se.shortcut.none` | なし | None |
| `setup.se.shortcut.press` | キーを押してください | Press keys |
| `setup.se.shortcut.need-modifier` | Ctrl、Alt、Shiftのどれかと一緒に押してください。 | Press it with Ctrl, Alt, or Shift. |
| `setup.se.shortcut.taken` | このキーはほかの効果音で使っています。別のキーを選んでください。 | Another sound effect uses these keys. Choose other keys. |
| `setup.se.shortcut.held-elsewhere` | キーをほかのアプリが使用中 | Keys used by another app |
| `setup.se.delete.title` | 効果音の削除 | Delete the sound effect |
| `setup.se.delete.body` | この効果音を削除します。追加した元のファイルは削除されません。 | This sound effect is deleted. The file it was added from is not. |
| `setup.clips.delete-in-use` | 再生中は削除できません。停止してから削除してください。 | It cannot be deleted while it plays. Stop it first. |
| `setup.clips.problem.unsupported` | WAVかMP3のファイルを選択してください。 | Choose a WAV or MP3 file. |
| `setup.clips.problem.unreadable` | 音声ファイルを読み込めませんでした。ファイルが壊れていないか確認してください。 | The audio file could not be read. Check that it is not damaged. |
| `setup.clips.problem.too-long` | 効果音は30秒までです。短いファイルを選択してください。 | Sound effects can be up to 30 seconds. Choose a shorter file. |
| `setup.clips.problem.storage` | ファイルを保存できませんでした。保存先の空き容量を確認してください。 | The file could not be saved. Check the free space where it is kept. |

### 14.1 How BGM Is Mixed

Under the BGM Card's list and "Add a file…", past a dividing rule, are the settings for how BGM is mixed (`bgm-se.md` 8.4, 8.5; 2026-11-23). The values are `IAudioService.BgmMix`, saved in the project's Audio Profile.

| Row | Content |
|---|---|
| Automatically lower the BGM volume while I talk | Setting Row. Toggle, off by default (the user's decision, 2026-11-23). While on, a Status Chip before the Toggle says "Lowering" (the success shape) while BGM is lowered under the voice, and "Not lowering" (the idle shape) otherwise, as a guide for setting the voice level |
| How far to lower | Slider (its name above it), -24 to -3 dB in 1 dB steps, -12 by default. Disabled while off, with the reason in its tooltip |
| Voice level to react to | Slider, -60 to -20 dB in 1 dB steps, -40 by default. Disabled while off |
| Switching tracks | Slider, 0 to 5 s in 0.5 s steps, 1 by default. How long the old track comes down while the new one comes up when another track is played during playback. 0 stops the old track before the new one starts. It does not apply to stopping |

- The live screen's BGM row has ducking's on and off too (`live.md` chapter 2), showing the same value.

The user proofread the Japanese text (2026-11-23).

| Key | 日本語 | English |
|---|---|---|
| `setup.bgm.ducking` | 話している間に自動でBGMの音量を下げる | Automatically lower the BGM volume while I talk |
| `setup.bgm.ducking.help` | マイクの声を検知している間だけ、BGMの音量を下げます。話し終えると、少し間を置いて元に戻ります。 | Lowers the BGM only while your microphone picks up your voice. It comes back shortly after you stop talking. |
| `setup.bgm.ducking.now` | 下げています | Lowering |
| `setup.bgm.ducking.not-now` | 下げていません | Not lowering |
| `setup.bgm.duck-depth` | 下げる量 | How far to lower |
| `setup.bgm.duck-depth.help` | 話している間に、下げるBGMの音量です。 | How much the BGM is lowered while you talk. |
| `setup.bgm.duck-threshold` | 反応する声の大きさ | Voice level to react to |
| `setup.bgm.duck-threshold.help` | この大きさより大きな声を検出すると、BGMの音量を下げます。話してもBGMの音量が下がらない場合は値を下げ、物音で下がる場合は値を上げてください。 | When a voice louder than this is detected, the BGM volume is lowered. If talking does not lower the BGM volume, lower this value; if noises lower it, raise this value. |
| `setup.bgm.ducking-only` | 「話している間に自動でBGMの音量を下げる」がオンのときに使います。 | Used when Automatically lower the BGM volume while I talk is on. |
| `setup.bgm.crossfade` | 曲の切り替え | Switching tracks |
| `setup.bgm.crossfade.help` | 再生中に別の曲を再生したとき、前の曲を下げながら次の曲を上げる長さです。0秒にすると、前の曲を止めてから次の曲を始めます。 | How long the previous track fades out while the next fades in when you play another track during playback. At 0 seconds, the previous track stops before the next starts. |

## 15. Lighting Card

Builds the stage's lights (Stage detailed design 7.3). It replaces the provisional brightness slider, which was in the face tuning Card (2026-10-21) (user's request, 2026-11-22). On the stage page (user's request, 2026-12-29; before, on the avatar page under the face tuning): the lighting belongs to the stage rather than to the avatar, and the stage's settings join it on this page later. Without Stage, the line "Lighting is not available." in place of the Card.

| Row | Component | Content |
|---|---|---|
| Video | "Placement" and "Stream" Tabs over an image (448×252, 16:9), on the left | "Placement" is the stage view (15.2). "Stream" is the whole stream, "No video" when there is none. So the face stays in view while a light moves |
| Right of the title band | Button (Secondary) "Add a light", "Remove this light" | An added light is a spot from the right (left and right 45°, up and down 15°, distance 2 m), and becomes the chosen one. With four lights adding is disabled, with one removing is, and their tooltips say why |
| Light | Segmented (1 to 4) | The light the rows below change. Lights not made yet are disabled |
| Kind | Segmented (Whole stage, Spot) | A directional light, or a spot aimed at the face |
| Left and right | Slider (-180 to 180°, steps of 5°) | 0° is the front (the camera's side), plus the screen's right |
| Up and down | Slider (-30 to 90°, steps of 5°) | 0° is the face's height, 90° straight above |
| Distance | Slider (0.5 to 5 m, steps of 0.1 m) | Spot only. Disabled for a whole-stage light, with the reason in its tooltip |
| Spread | Slider (10 to 120°, steps of 5°) | Spot only. Disabled for a whole-stage light |
| Brightness | Slider (10 to 200%, steps of 5%) | 70% by default |
| Color | A swatch and a Dropdown (White, Pink, Orange, Yellow, Green, Sky blue, Blue, Purple, Custom). Custom starts from the color the light had | The color is also told by its name (not by color alone) |
| Color temperature | Slider (2700 to 9000 K, steps of 100 K) | White only. Disabled for the other colors |
| Color code | Text input (`#RRGGBB`) | Custom color only. Applies on Enter or on leaving the field; a code that cannot be read says why under the field. For the other colors it is disabled and shows that color's code |
| Color by | Dropdown (RGB, HSV) | Whether the three sliders below set the color as RGB or HSV (user's request, 2026-11-22). Not saved. Custom color only |
| R, G, B / H, S, V | Sliders: RGB 0 to 255 each; HSV H 0 to 360°, S and V 0 to 100% | Custom color only. Disabled for the other colors. All three have the same Help Hint |
| Ambient light | Slider (0 to 200%, steps of 5%) | Shared by all lights |
| Reset the lighting | Button (Secondary) "Reset" | Back to one light as it started, and the ambient light at 100% |

- The video is on the left and the settings on the right, at most 480 px tall and scrolled inside, so the avatar stays in view whichever light moves (user's report, 2026-11-22: with the settings under the video, the video went off the screen). On a narrow window the settings wrap below the video.
- Sliders are not Setting Rows: as in the face tuning Card, the name is above with its Help Hint. As rows, each was tall and the list grew too long.
- A change reaches the stream at once and is saved in `stage-settings.json` (Stage detailed design 6.3).
- Disabled rows stay in view, so the user sees what a spot or white would add.
- The Japanese text is provisional, for the user to proofread (`ui-guidelines.md`).

### 15.1 Strings

| Key | 日本語 | English |
|---|---|---|
| `setup.lighting.title` | 照明 | Lighting |
| `setup.lighting.unavailable` | 照明は使用できません。 | Lighting is not available. |
| `setup.page.stage` | ステージ | Stage |
| `setup.lighting.light` | ライト | Light |
| `setup.lighting.light.help` | 下の設定を変えるライトを選択します。ライトは4つまで追加できます。 | Choose the light the settings below change. Up to four lights can be added. |
| `setup.lighting.light.1` | 1 | 1 |
| `setup.lighting.light.2` | 2 | 2 |
| `setup.lighting.light.3` | 3 | 3 |
| `setup.lighting.light.4` | 4 | 4 |
| `setup.lighting.add` | ライトを追加 | Add a light |
| `setup.lighting.add.full` | ライトは4つまでです。 | There can be up to four lights. |
| `setup.lighting.remove` | このライトを削除 | Remove this light |
| `setup.lighting.remove.last` | ライトは1つ以上必要です。 | At least one light is needed. |
| `setup.lighting.kind` | 種類 | Kind |
| `setup.lighting.kind.help` | 「全体」は、ステージ全体を同じ向きから照らします。「スポット」は、アバターの顔に向けた光で、当たる範囲を絞れます。 | Whole stage lights everything from one direction. Spot is aimed at the avatar's face, and its cone can be narrowed. |
| `setup.lighting.kind.directional` | 全体 | Whole stage |
| `setup.lighting.kind.spot` | スポット | Spot |
| `setup.lighting.yaw` | 左右の向き | Left and right |
| `setup.lighting.yaw.help` | アバターから見て、光が来る方向です。0°が正面（カメラの側）で、プラスにすると画面の右から照らします。 | Where the light comes from around the avatar. 0° is the front (the camera's side); a plus value lights from the screen's right. |
| `setup.lighting.pitch` | 上下の向き | Up and down |
| `setup.lighting.pitch.help` | 光が来る高さです。0°が顔と同じ高さで、90°が真上です。マイナスにすると下から照らします。 | How high the light comes from. 0° is the face's height and 90° straight above; a minus value lights from below. |
| `setup.lighting.distance` | 距離 | Distance |
| `setup.lighting.distance.help` | スポットライトから顔までの距離です。遠くするほど、光の当たる範囲が広がります。明るさは変わりません。 | How far the spot is from the face. Farther lights a wider area; the brightness stays the same. |
| `setup.lighting.spot-only` | スポットライトで使います。 | Used by a spot. |
| `setup.lighting.spot-angle` | 光の広がり | Spread |
| `setup.lighting.spot-angle.help` | スポットライトの光が広がる角度です。小さくするほど、狭い範囲だけを照らします。 | The angle of the spot's cone. Smaller lights a narrower area. |
| `setup.lighting.intensity` | 明るさ | Brightness |
| `setup.lighting.intensity.help` | このライトの明るさです。既定は70%です。顔が白くなりすぎる場合は下げてください。 | This light's brightness, 70% by default. Lower it if the face looks washed out. |
| `setup.lighting.color` | 色 | Color |
| `setup.lighting.color.help` | 光の色です。「白」では、下の色温度で暖かい色から冷たい色まで変えられます。 | The light's color. With White, the color temperature below makes it warmer or cooler. |
| `setup.lighting.color.white` | 白 | White |
| `setup.lighting.color.pink` | ピンク | Pink |
| `setup.lighting.color.orange` | オレンジ | Orange |
| `setup.lighting.color.yellow` | 黄色 | Yellow |
| `setup.lighting.color.green` | 緑 | Green |
| `setup.lighting.color.sky` | 水色 | Sky blue |
| `setup.lighting.color.blue` | 青 | Blue |
| `setup.lighting.color.purple` | 紫 | Purple |
| `setup.lighting.color.custom` | カスタム | Custom |
| `setup.lighting.temperature` | 色温度 | Color temperature |
| `setup.lighting.temperature.help` | 白い光の色合いです。小さくするほど暖かい色（電球の色）に、大きくするほど冷たい色になります。6500 Kが昼の光です。 | The shade of the white light. Lower is warmer, like a light bulb; higher is cooler. 6500 K is daylight. |
| `setup.lighting.white-only` | 色が「白」のときに使います。 | Used when the color is White. |
| `color.pick.tip` | 色の一覧と、鮮やかさ、明るさ、色合いから選びます | Choose from a set of colors, or by how vivid and bright it is and its hue |
| `color.code` | カラーコード | Color code |
| `color.code.help` | 色を「#FF88CC」のような形（カラーコード）で入力します。 | Enter the color as a color code like "#FF88CC". |
| `color.code.invalid` | 「#」と6桁の英数字（0〜9、A〜F）で入力してください。 | Enter # and six characters from 0–9 and A–F. |
| `color.channels` | 色の指定 | Color by |
| `color.channels.help` | RGBとHSVのどちらで指定するかを選択します。 | Choose whether to set the color as RGB or HSV. |
| `color.channels.rgb` | RGB | RGB |
| `color.channels.hsv` | HSV | HSV |
| `color.hsv.h` | H | H |
| `color.hsv.s` | S | S |
| `color.hsv.v` | V | V |
| `color.hsv.help` | 色を、色相（H、0〜360°）、彩度（S、0〜100%）、明度（V、0〜100%）で指定します。 | Sets the color by hue (H, 0–360°), saturation (S, 0–100%), and value (V, 0–100%). |
| `color.rgb.help` | 色を、赤（R）、緑（G）、青（B）の強さ（0〜255）で指定します。 | Sets the color by how much red (R), green (G), and blue (B) it has, from 0 to 255. |
| `color.rgb.r` | R | R |
| `color.rgb.g` | G | G |
| `color.rgb.b` | B | B |
| `setup.lighting.custom-only` | 色が「カスタム」のときに使います。 | Used when the color is Custom. |
| `setup.lighting.ambient` | 環境光 | Ambient light |
| `setup.lighting.ambient.help` | ライトが当たらない影の側の明るさです。下げると影が濃くなり、スポットライトが目立ちます。すべてのライトに共通です。 | How bright the shade is where no light reaches. Lower makes the shadows deeper and a spot stand out. It is shared by all lights. |
| `setup.lighting.reset` | 照明を既定に戻す | Reset the lighting |
| `setup.lighting.reset.help` | ライトを1つにし、向き、明るさ、色と環境光を初めの状態に戻します。 | Goes back to one light, with its direction, brightness, and color, and the ambient light, as they started. |
| `setup.lighting.reset.button` | 既定に戻す | Reset |
| `setup.lighting.tab.placement` | 配置 | Placement |
| `setup.lighting.tab.stream` | 配信の映像 | Stream |
| `setup.lighting.view.help` | 番号の印をドラッグすると、ライトが顔を向いたまま動きます。何もない所をドラッグすると視点が回り、ホイール操作で寄ったり引いたりできます。Shiftを押しながらドラッグすると、見る中心が動きます。ダブルクリックで視点が戻ります。 | Drag a numbered marker to move its light; it keeps facing the face. Drag elsewhere to turn the view, and use the wheel to zoom. Drag with Shift to move the center of the view. Double-click to reset the view. |
| `setup.lighting.invert-x` | 左右を反転 | Reverse left and right |
| `setup.lighting.invert-y` | 上下を反転 | Reverse up and down |
| `setup.lighting.invert.help` | 何もない所をドラッグしたときに、視点が回る向きを反転します。 | Reverses which way the view turns when you drag on empty space. |

### 15.2 The Placement View (Stage View)

The picture's place switches between "Placement" and "Stream" Tabs (`components.md` 3.8), "Placement" by default. "Placement" shows the lights' positions and directions in 3D and moves them by dragging (Stage detailed design 7.4, system design 11.15); "Stream" is the preview as before. User's request (2026-11-22): from numbers alone it was unclear where a light is and which way its light goes.

| Element | Content |
|---|---|
| View | The stage view's image (16:9, 448 px wide): the stage, the backdrop quad, the avatar, guides (light directions, spot cones), and the stream camera's position |
| Markers | A circle with the light's number (1 to 4) at each light. On `surface` with `text`, and a thick ring in the light's color, so the number can be read whatever the light's color (dark colors could not be, 2026-11-23). The chosen light's is larger, with a thicker ring, on `surface-3`. Hidden when not in view (behind the camera and the like) |
| Help Hint beside the Tabs | How to operate it (the table below, shortened) |
| Under the view | Toggles "Reverse left and right" and "Reverse up and down" with a Help Hint. They reverse which way the view turns when dragging on empty space; people find different directions natural (user's request, 2026-11-22). Saved in `ui-settings.json` (UI foundation detailed design 8.1). Shown only with "Placement" |

| Input | Result |
|---|---|
| Click a marker | Chooses that light (the Light segmented control follows) |
| Drag a marker | The light moves on a sphere, still facing the face. The left-right and up-down sliders follow |
| Drag on empty space | Orbits the view. Left and right, the stage turns with the pointer (dragging right turns it right, as in Unity's Scene View). Up and down, the viewpoint follows the pointer (dragging down raises it; user decision, 2026-11-22). Both can be reversed |
| Middle-button drag, or drag with Shift | Moves the pivot |
| Wheel | Zooms in and out |
| Double-click on empty space | Resets the view |
| Arrow keys with the view focused | Move the chosen light by 5° (left-right, up-down); with Shift they orbit the view |
| F | Puts the chosen light at the pivot |

- The stage view is open (`IStageView.Open`) only while "Placement" is shown. It closes when the Tab changes, the Card is out of view, another page opens, or the Setup screen is left.
- While dragging, each change reaches the stream; it is saved 0.5 s after the last change (Stage detailed design 6.3).
- The sliders stay, for exact values and keyboard-only use.
- When the stage view cannot be used (no render target, for example), the "Placement" Tab is disabled with the reason in its tooltip, and "Stream" is shown.
- The text is provisional, for the user to proofread.

## 16. Quick Settings

The first page of the settings screen (`setup.page.quick`) gathers what is needed to start streaming, as numbered steps: setting them from the top is enough to stream (user's request, 2026-12-29; first gathered 2026-12-26). Each setting is the same as on its own page, shown from the same service, so a change on either shows on both. A step whose service is not there is left out, the following steps move up, and its own page says why. The page starts with a Page Index, as the others do. The user proofread the text (2026-12-29).

### 16.1 Steps

Each step is a Card (`QuickStep`). Its title band has, from the left, the number "STEP n" (as on the Step Indicator, 3.26 of components.md: monospace, 13px, Radius S, Surface 3 behind it; `common.step`), the title, "Optional" (Text 2, 13px: 11px was too small; user's request, 2026-12-29) for steps streaming goes on without (optional and recommended), and at the right the step's state (a Status Indicator: shape, color, and text together, never color alone). The numbers count the steps shown, so they have no gaps.

| Step | Card | Needed to stream | State shown |
|---|---|---|---|
| 1 Avatar | `QuickAvatarCard` (16.2) | Yes | The avatar's state, as on the avatar Card (5.1) |
| 2 How it moves | `QuickMotionCard` (16.3) | Yes | Automatic: Success, "Automatic". Tracking: the tracking state, as on the tracking Card (4.1) |
| 3 Capture (game screen) | `QuickCaptureCard` (16.4) | No (optional) | The capture state, as on the capture Card (chapter 6) |
| 4 Microphone | `QuickMicrophoneCard` (16.5) | Streaming goes on without it (recommended) | The microphone's state, as on the audio Card (chapter 11) |
| 5 BGM | The audio page's BGM Card (`AudioClipCard`, chapter 14; 16.9) | No (optional) | None |
| 6 Streaming | `QuickStreamingCard` (16.6) | Yes | Success "Set" when the key is registered and, for another server, its URL is an RTMP URL; otherwise Warning "No stream key" or "No server URL" |
| 7 Lightness | The rendering Card (chapter 18), titled "Lightness" here | No (optional) | None |

How much a step is needed (`QuickStepNeed`) is one of three: required, recommended, or optional. A step is ready when its state is Success (`QuickStep.IsReady`): an avatar shown, tracking running and finding the person (or the automatic motion), the microphone on and not muted, and somewhere to stream. A required step not ready makes it "Not ready". A recommended step not ready does not stop streaming, so it says "Optional" in its title band, but the ready Card names it (streaming without a microphone is only warned about; user's request, 2026-12-29). An optional step says "Optional" too and is never listed as missing.

### 16.2 Step "Avatar"

| Row | Part | Content |
|---|---|---|
| Add an avatar | Button (Secondary) "Register an avatar…", Button (Secondary) "Use the sample avatar" (`AvatarRegistering`) | Registers here, with the same buttons and confirmation as "Register" on the registration tab (5.5), without moving to another page (user's request, 2026-12-29). The file button is Secondary, as the page's one Primary is "Go to the stream screen". As on the registration tab, the avatar registered becomes the one in use only when none is (user's decision, 2026-12-29). First, as it is what a new user does first |
| Avatar to use | Dropdown | As "Avatar to use" on the avatar Card (chapter 5) |

Only when avatars are available. Where the avatar is shown (the desktop mascot) does not change the stream, so it is not here, only on the avatar page's desktop mascot tab (user's request, 2026-12-29).

### 16.3 Step "How it moves"

The tracking problem's explanation comes first, as on the tracking Card. What moves the avatar (tracking or automatic) is not chosen here but on the tracking Card (chapter 4) (user's request, 2026-12-29). While the automatic motion is chosen, the state says "Automatic" and no rows are shown, as it runs without tracking (avatar detailed design 7.12).

| Row | Part | Content |
|---|---|---|
| Camera | Dropdown, with Button (Secondary) "Search again" beside it | The tracking camera, as on the tracking Card |
| Track | Switch | As "Track" on the tracking Card |
| What moves | Segmented (Face and torso, Upper body) | As "What moves" on the tracking Card, without the full body, which cannot be chosen yet (user's request, 2026-12-31) |
| Move the hands and fingers | Switch | Disabled with Face and torso. The hands part of "Parts to use" on the tracking Card. Off leaves the hands and fingers still and makes the app lighter |
| Mirror | Switch | As "Mirror" on the tracking Card (user's request, 2026-12-29) |
| Check it works | Folding Card (Alternate), folded at first | "Camera": the camera's picture with the points and bones found, and what each part tracks (`TrackingPreview`, the tracking Card's own part). Beside it "Avatar (the stream)": the stream's video (`StreamVideoPreview`), to see the avatar move with the person; it goes below when narrow. Opened to see that the camera, tracking, and the avatar's movement work (user's request, 2026-12-29) |

Only when tracking is available. Without the camera, neither the camera nor the check.

### 16.4 Step "Capture (game screen)"

As on its capture Card (chapter 3), with the problem's explanation first:

| Row | Part | Content |
|---|---|---|
| Capture | Switch | On starts, off stops, as on the capture Card |
| Input | Dropdown (Capture board, A window on this PC) | As on the capture Card |
| Device | Dropdown, with Button (Secondary) "Search again" beside it | The devices of the input. A device chosen brings its sound, as on the capture Card. The choice is one for both places: a source stopped tells nothing when a device is chosen, so each shows the other's choice through it (`CaptureDeviceChoice`), and both show the same input while no device is chosen. "Search again" as on the capture Card: a game's window is often opened after the settings are |

The preview, the flips, and the game's sound are on the capture Card.

### 16.5 Step "Microphone"

As on the audio Card (chapter 11), with the problem's explanation first. Only when audio has a microphone:

| Row | Part | Content |
|---|---|---|
| Device | Dropdown | "None" first, then the input devices; one chosen but not connected stays listed |
| Mute | Switch | As on the audio Card |

The volume, hearing it, noise removal, and the level are on the audio Card. The step is recommended (16.1): streaming goes on without a microphone, so it says "Optional", and the ready Card names it.

### 16.6 Step "Streaming"

As on the streaming Card (chapter 12). While streaming none can change, and the Card says why:

| Row | Part | Content |
|---|---|---|
| Destination | Segmented (YouTube, Twitch, Other server) | As on the streaming Card |
| Server URL | Text input | Only for another server: YouTube's and Twitch's are already set. As on the streaming Card, with what is wrong with the URL and the warning that rtmp:// is not encrypted (`StreamUrlRow`) |
| Stream key | "Registered" or "Not registered", Buttons "Register…" ("Change…" once registered) and "Remove" | The same masked dialog as on the streaming Card; the key's value is never shown. "Remove" shows only while a key is registered, and removes it after the streaming Card's confirmation dialog (user's request, 2026-12-29) |

The connection test is the same row as on the streaming Card (`StreamTestRow`), with the result under the name (user's request, 2026-12-31). The result goes away when the destination, the URL, or the key changes. The format and the bitrate are on the streaming Card.

### 16.7 Ready

The last Card, "Ready" (`QuickReadyCard`), says whether the steps needed to stream are ready:

- All ready: Success "Ready" at the right of the title band, and "You are ready to stream. Arrange what it shows on the stream screen, then start it on the live screen."
- A required step not ready: Warning "Not ready", and "Not set yet: STEP 1 Avatar, STEP 6 Streaming" naming each required step not ready, in order (`QuickReadyCard.NotReady`).
- The required steps ready and a recommended one not: Success "Ready", and "You are ready to stream. STEP 4 Microphone is not set, but you can stream without it." naming it.
- Button (Primary) "Go to the stream screen" opens the stream screen editor (`stream-screen`), whether or not all are ready. It is the page's only Primary button. What the stream shows is arranged before it starts on the live screen, so this is the only way on, without a button to the live screen (user's requests, 2026-12-30 and 2026-12-31). The backdrop is chosen there, so it is no step of the quick settings (same day).

### 16.8 Strings

New strings:

| Key | Japanese | English |
|---|---|---|
| `setup.page.quick` | クイック設定 | Quick settings |
| `setup.quick.title` | アバター | Avatar |
| `setup.quick.unavailable` | アバターとトラッキングは使用できません。 | Avatars and tracking are not available. |
| `setup.quick.optional` | 任意 | Optional |
| `setup.quick.add` | アバターを追加 | Add an avatar |
| `setup.quick.motion.title` | 動かし方 | How it moves |
| `setup.quick.motion.auto` | おまかせ | Automatic |
| `setup.quick.hands` | 手指も動作させる | Move the hands and fingers |
| `setup.quick.check` | 動作の確認 | Check it works |
| `setup.quick.check.camera` | カメラ | Camera |
| `setup.quick.check.avatar` | アバター（配信の映像） | Avatar (the stream) |
| `setup.quick.hands.help` | 「オフ」にすると、手指は動きませんが、動作が軽くなります。 | Off leaves the hands and fingers still, but makes the app lighter. |
| `setup.quick.streaming.set` | 設定済み | Set |
| `setup.quick.streaming.no-key` | キー未登録 | No stream key |
| `setup.quick.streaming.no-url` | URL未設定 | No server URL |
| `setup.quick.rendering.title` | 動作の軽さ | Lightness |
| `setup.quick.ready.title` | 準備完了 | Ready |
| `setup.quick.ready.ready` | 準備OK | Ready |
| `setup.quick.ready.not-ready` | 未完了 | Not ready |
| `setup.quick.ready.ready.text` | 配信の準備ができました。配信画面編集で映すものを並べて、ライブ画面で配信を始めてください。 | You are ready to stream. Arrange what it shows on the stream screen, then start it on the live screen. |
| `setup.quick.ready.missing` | まだ設定していない手順：{steps} | Not set yet: {steps} |
| `setup.quick.ready.without` | 配信の準備ができました。{steps} は設定していませんが、そのまま配信できます。 | You are ready to stream. {steps} is not set, but you can stream without it. |
| `setup.quick.ready.separator` | 、 | ", " (a comma and a space) |
| `setup.quick.ready.go-editor` | 配信画面編集へ | Go to the stream screen |

### 16.9 Step "BGM"

The audio page's BGM Card (chapter 14, `AudioClipCard`) as it is: adding tracks ("Add a file…"), playing and stopping them, reordering, and looping are done here, and a change on either shows on both (the same list, the same player), as BGM is readied and played when streaming starts (user's request, 2026-12-29). How BGM is mixed (ducking, crossfades, 14.1) stays on the audio page. Optional (16.1), as streaming does not need it. Only when audio and the BGM list are available.

## 17. Automatic Motions Card

The motions Automatic plays (chapter 4, "Avatar motion"; Avatar detailed design 6.9, 7.12), on the avatar page's desktop mascot tab, under the desktop mascot Card (user's request, 2026-12-29; from 2026-12-26 on a tab of their own, `setup.page.motions`). They belong to the whole app rather than to an avatar, and come many at a time from one zip; the desktop mascot moves by Automatic too, so they share its tab. The Card is "Automatic motions". The text is a draft awaiting the user's proofreading.

- The first row, "Motions" (Help Hint), has Button "Add motion". It opens a file dialog offering VMD, VRMA, zip, and unitypackage only ("Choose a motion file", file type "Motions (VMD, VRMA, zip, unitypackage)").
- A confirmation ("Add the motions?") comes before adding. The body is "Adds {count} motions." with a reminder to check the author's terms of use, because motion files do not state their conditions of use. When some files cannot be read, their count follows (such as camera-only or face-only motions). When the zip has files that look like terms of use (such as a readme), their names are listed. The action button is "Add".
- While the file is read, a Chip (Idle "Reading the motions") shows under the title row (for the same reason as the outfits).
- With no motions, "No motions yet. With Automatic, the avatar only idles until one is added." shows, and no list.
- The list is one collapsible Card, "Motion list", closed at first (user decision, 2026-12-26). The right end of its title band says "{on} of {total} on" (Text 2), so the count shows while it is closed.
- At the top of the list, at the right, Buttons "Select all" and "Deselect all" (S apart) turn "Use" on or off for every motion (tooltips "Turns Use on for every motion.", "Turns Use off for every motion."). Each motion is saved on its own; the first that fails stops the rest and shows a failure notice.
- A row per motion: its name, Switch "Use" (Help Hint), and Button (Danger) "Remove". The motions in use play in random order. The library can rename a motion, but the screen does not offer it.
- Removing asks first with a Danger confirmation ("Removes the app's copy of "{name}". The original file stays.").
- While adding or removing, every control of the Card is disabled. Unreadable files and storage failures show as failure notices.

New strings (draft):

| Key | Japanese | English |
|---|---|---|
| `setup.motions.title` | おまかせモーション | Automatic motions |
| `setup.motions.unavailable` | おまかせモーションは使用できません。 | Automatic motions are not available. |
| `setup.avatar.motions.list` | モーション一覧 | Motion list |
| `setup.avatar.motions.count` | {total}個中{on}個オン | {on} of {total} on |
| `setup.avatar.motions.all` | 全選択 | Select all |
| `setup.avatar.motions.all.tip` | すべてのモーションの「使用」をオンにします | Turns Use on for every motion. |
| `setup.avatar.motions.none-selected` | 全選択解除 | Deselect all |
| `setup.avatar.motions.none-selected.tip` | すべてのモーションの「使用」をオフにします | Turns Use off for every motion. |

## 18. Rendering Card

The picture quality on this PC (video detailed design 6.3), first on the streaming and recording page, since it sets the size of what the Cards below record and stream. On a laptop with an integrated GPU (Intel UHD Graphics) the app ran under 10 fps (the user's report, 2026-12-28). The user proofread the text (2026-12-29).

- One row, "Rendering quality" (Help Hint), with a Select: "Automatic (standard on this PC)" or "Automatic (light on this PC)", "Standard", and "Light". The automatic choice names what it gives on this PC. It did not fit a control's 260px and its last character went to a second line, so this row's control takes up to 300px (`RenderingCard.QualityClass`, 2026-12-29).
- A choice is saved at once and applies from the next start: the stream size is handed to recording and streaming at startup. While the choice gives another quality than this run's, the row says "This changes from the next start of the app." under it.
- A second row, "Resolution" (Help Hint), with a Select: 1280×720, 1600×900, 1920×1080, and 2560×1440; a third, "Frame rate" (Help Hint), with a Segmented: 30 fps and 60 fps. They are chosen from a list rather than typed, so a size a destination refuses cannot be entered (user's decision, 2026-12-30). The values are saved in the streaming profile's `width`, `height`, and `frameRate` and, like the quality, apply from the next start; while they differ from this run's, the row says "This changes from the next start of the app." under it. A size edited in the file to one not in the list is offered too. The light quality brings the chosen size down to 720 lines. Without the recording service these two rows are left out.
- The Card is left out when there is no stream video.

New strings:

| Key | Japanese | English |
|---|---|---|
| `setup.rendering.title` | 描画 | Rendering |
| `setup.rendering.quality` | 描画の品質 | Rendering quality |
| `setup.rendering.quality.help` | 「軽量」とすると、配信と録画の映像が1280×720になり、シェーダの描画が簡易になります。<br>内蔵GPUのノートPCなどを使用しているなど、動きが遅いときに選択してください。<br>なお、「自動」とすると使用PCに応じて自動で選択します。 | Light makes the streamed and recorded video 1280×720 and draws with simpler shaders.<br>Choose it when the app runs slowly, such as on a laptop with an integrated GPU.<br>Automatic chooses for the PC in use. |
| `setup.rendering.auto.standard` | 自動（このPCでは標準となります） | Automatic (standard on this PC) |
| `setup.rendering.auto.light` | 自動（このPCでは軽量となります） | Automatic (light on this PC) |
| `setup.rendering.standard` | 標準 | Standard |
| `setup.rendering.light` | 軽量 | Light |
| `setup.rendering.next-start` | 次にアプリを起動したときから設定が適用されます。 | The setting applies from the next start of the app. |
| `setup.rendering.size` | 解像度 | Resolution |
| `setup.rendering.size.help` | 配信と録画の映像の大きさです。大きくするほどきれいに映りますが、PCの負荷と、必要なビットレートが増えます。描画の品質が軽量のときは、縦720の大きさになります。 | The size of the stream and recording video. Larger looks sharper, but needs more of the PC and a higher bitrate. With the light picture quality, it is 720 lines high. |
| `setup.rendering.frame-rate` | フレームレート | Frame rate |
| `setup.rendering.frame-rate.help` | 1秒あたりのコマ数です。60 fpsにすると動きがなめらかになりますが、PCの負荷と、必要なビットレートが増えます。 | Pictures per second. 60 fps moves more smoothly, but needs more of the PC and a higher bitrate. |
| `setup.rendering.frame-rate.30` | 30 fps | 30 fps |
| `setup.rendering.frame-rate.60` | 60 fps | 60 fps |

## 19. Danger Zone Card

The last Card of the app page, below the licenses (user's request, 2026-12-30; also for resetting in tests). What it deletes is split into parts, each chosen on its own with the space it uses, so a test can reset only the avatars, the BGM, or the sound effects (user's decision, 2026-12-30). It comes last to keep it apart from the everyday settings; every button that deletes is Danger and runs after a confirmation dialog (`components.md` 3.11, Danger). Shown to every user (user's decision). How it works is in the project data detailed design 6.1. The Card is collapsible and closed at first, so nothing in it is pressed by chance (user's request, 2026-12-30). The text is a draft awaiting the user's proofreading.

| Row | Part | Content |
|---|---|---|
| Logs | Row "Logs" (Help Hint), the size (Text 2), Button (Danger) "Delete logs…" | Deletes the Data Root's Logs at once. The log being written stays, which is not a failure. Disabled when there are no logs |
| Voice-making environment (Python) | The same row as on the Voice Lab screen (Voice Lab detailed design 11) | The size of the environment the app built, and "Delete". Not shown without an environment; left out without Voice Lab |
| What to reset | Row "What to reset" (Help Hint), Button (Secondary) "Select all" and "Deselect all" | Turns every part's Switch on or off |
| One row per part | The part's name (Help Hint), the size (Text 2), Switch "Reset" | In this order: avatars (with their outfits), automatic motions, BGM, sound effects (with their shortcuts), registered parts, voices, voice-making records, settings, stream keys, cache, logs. Every Switch is off at first, so what is deleted is always chosen. The stream keys have no size, as they are not files |
| Reset the app | Row "Reset the app" (Help Hint), "{count} chosen ({size})" (Text 2), Button (Danger) "Reset…" | Deletes the parts chosen. After the confirmation the app ends, and the next start deletes them before reading anything. Disabled with nothing chosen, with the tooltip "Choose what to reset"; the count line is then empty |

- **What always stays:** the voice-making environment (it has its own row), the shared voice models it placed, the developer's prototype voice models, recorded files (in the Videos folder), and where the Data Root is (`bootstrap.json`).
- **What comes back:** the motions that come with the app are added again at the next start; the BGM and sound effects that come with it, with "Add samples" on their Card (14).
- The sizes are measured when the Card comes into view, not when the screen is built: some parts have many files, and measuring several gigabytes takes time. While measuring, "Calculating" shows. A reset can be done even when a size could not be measured.
- The confirmation lists the names of the parts chosen under the body "The app ends, and when it next starts, the following are deleted. This cannot be undone."; the action button is "Reset and quit". For the logs the body is "Deletes the logs so far. The log being written stays." and the button "Delete".
- When deleting or asking for the reset fails, a failure Chip (Error "Saving or deleting failed. …") shows at the bottom of the Card, and the app does not end.
- **Not while streaming or recording** (user's request, 2026-12-30): a reset ends the app, and with it the stream or the recording, without the usual question when quitting. While a stream (connecting, live, reconnecting) or a recording (starting, recording, stopping) runs, every row is disabled and a Chip (Warning "Not available while streaming or recording. …") shows at the top of the Card, as Voice Lab does (`VoiceLabView.IsLive`). The rows stay in sight. A stream started while a confirmation is open stops the deletion too.

Strings (draft):

| Key | Japanese | English |
|---|---|---|
| `setup.danger.title` | Danger Zone（データの削除） | Danger zone (deleting data) |
| `setup.danger.live` | 配信中・録画中は操作できません。配信・録画の終了後に操作できるようになります。 | Not available while streaming or recording. It can be used once they end. |
| `setup.danger.logs` | ログ | Logs |
| `setup.danger.logs.help` | 問題が起きたときに原因を調べるための記録です。削除しても、設定やデータには影響しません。 | Records for finding the cause when something goes wrong. Deleting them does not change any settings or data. |
| `setup.danger.logs.delete` | ログを削除… | Delete logs… |
| `setup.danger.logs.confirm` | ログを削除しますか？ | Delete the logs? |
| `setup.danger.logs.confirm.body` | これまでのログを削除します。書き込み中のログは残ります。 | Deletes the logs so far. The log being written stays. |
| `setup.danger.delete` | 削除 | Delete |
| `setup.danger.parts` | 初期化するもの | What to reset |
| `setup.danger.parts.help` | 初期化するものをオンにして、下の「初期化…」を押します。声の作成の環境と、録画したファイルは、どれを選んでも残ります。 | Turn on what to reset, then press Reset… below. The voice-making environment and recorded files stay, whatever is chosen. |
| `setup.danger.parts.all` | すべて選択 | Select all |
| `setup.danger.parts.none` | 選択を解除 | Deselect all |
| `setup.danger.parts.include` | 初期化する | Reset |
| `setup.danger.reset` | アプリの初期化 | Reset the app |
| `setup.danger.reset.help` | 選んだものを削除して、インストールした直後の状態に戻します。アプリを終了し、次に起動したときに削除します。 | Deletes what is chosen, back to the state right after installing. The app ends, and they are deleted when it next starts. |
| `setup.danger.reset.chosen` | {count}個を選択中（{size}） | {count} chosen ({size}) |
| `setup.danger.reset.button` | 初期化… | Reset… |
| `setup.danger.reset.none` | 初期化するものを選んでください | Choose what to reset |
| `setup.danger.reset.confirm` | 選んだものを初期化しますか？ | Reset what is chosen? |
| `setup.danger.reset.confirm.body` | アプリを終了し、次に起動したときに、次のものを削除します。元に戻すことはできません。 | The app ends, and when it next starts, the following are deleted. This cannot be undone. |
| `setup.danger.reset.confirm.button` | 初期化して終了 | Reset and quit |
| `setup.danger.part.avatars` | アバター | Avatars |
| `setup.danger.part.avatars.help` | 登録したアバターと、その衣装です。 | The registered avatars and their outfits. |
| `setup.danger.part.motions` | おまかせモーション | Automatic motions |
| `setup.danger.part.motions.help` | 追加したモーションです。アプリに付いているモーションは、次の起動でもう一度追加されます。 | The motions added. Those that come with the app are added again at the next start. |
| `setup.danger.part.bgm` | BGM | BGM |
| `setup.danger.part.bgm.help` | 登録したBGMです。アプリに付いているBGMは、「音声」のページの「サンプルを追加」で追加できます。 | The registered BGM. The BGM that comes with the app can be added with Add samples on the Audio page. |
| `setup.danger.part.sound-effects` | 効果音 | Sound effects |
| `setup.danger.part.sound-effects.help` | 登録した効果音とショートカットです。アプリに付いている効果音は、「音声」のページの「サンプルを追加」で追加できます。 | The registered sound effects and their shortcuts. Those that come with the app can be added with Add samples on the Audio page. |
| `setup.danger.part.stream-parts` | 登録した部品と演出 | Registered parts and transitions |
| `setup.danger.part.stream-parts.help` | 「配信画面編集」で登録した部品と、切り替えの演出です。配信画面に出ている部品は残ります。 | The parts and transitions registered on the Stream screen. The parts shown on it stay. |
| `setup.danger.part.voices` | 声 | Voices |
| `setup.danger.part.voices.help` | Voice Labで作成して登録した声です。 | The voices made and registered in Voice Lab. |
| `setup.danger.part.voice-lab-records` | 声の作成の記録 | Voice-making records |
| `setup.danger.part.voice-lab-records.help` | Voice Labでの作成の記録、声の候補、サンプルです。 | Voice Lab's making records, voice candidates, and samples. |
| `setup.danger.part.settings` | 設定 | Settings |
| `setup.danger.part.settings.help` | 画面、機器、トラッキング、配信などの設定です。 | The settings of the screens, devices, tracking, streaming, and so on. |
| `setup.danger.part.stream-keys` | ストリームキー | Stream keys |
| `setup.danger.part.stream-keys.help` | 登録したストリームキーです。Windowsの資格情報から削除します。 | The registered stream keys, deleted from Windows' credentials. |
| `setup.danger.part.cache` | キャッシュ | Cache |
| `setup.danger.part.cache.help` | 作り直せる一時的なデータです。開発者向けのトラッキングの録画も含みます。 | Temporary data that can be made again, including the developer tracking recordings. |
| `setup.danger.part.logs` | ログ | Logs |
| `setup.danger.part.logs.help` | 問題が起きたときに原因を調べるための記録です。 | Records for finding the cause when something goes wrong. |

## 20. Backdrop Card

Chooses the backdrop behind the avatar (Stage detailed design 7.5; the user's request, 2026-12-30). In the right column of the stream screen editor, so that it can be changed while looking at the stream (`stream-screen.md` 2; the user's request, 2026-12-30; at first it was on the stage page). Not shown without Stage. The texts are drafts awaiting the user's proofreading.

| Row | Part | Content |
|---|---|---|
| Backdrop | Select: Sample picture, Sample video, Picture, Video, None (help hint) | The stream's backdrop changes at once. Choosing a picture or video with no file chosen yet opens the file-picking screen; cancelling goes back to the earlier kind |
| Sample (picture) | Select: Night (default), Sunset, Pastel (help hint) | Only when the kind is Sample picture |
| Sample (video) | Select: Aurora, Starry sky, Floating lights (help hint) | Only when the kind is Sample video |
| Picture file | A select of the added pictures and buttons (Secondary) "Add" and "Remove" (help hint) | Only when the kind is Picture. The select lists the added pictures by their file names as the user chose them (a name used twice gets "(1)", "(2)") and shows the one chosen at once; "None chosen" when there are none. "Add" opens the file-picking screen and adds the file picked to the list, showing it. "Remove" deletes the chosen picture's copy and goes back to the newest of the rest, or the picture sample. The original file stays (the user's request, 2026-12-30) |
| Video file | As above | Only when the kind is Video |
| Problem | Status Chip (Error: a shape icon and a sentence) | Only when it cannot be shown (unreadable, too large, cannot be saved). Never by color alone |

- The select and the buttons share one line. This row's control may use up to 480px, and a long file name ends in an ellipsis rather than wrapping a few characters onto a second line. The right column of the stream screen editor is too narrow for one line, so the buttons go under the select (`BackdropCard.FileRowClass`; the user's remark, 2026-12-30).
- While a file is copied (a video can take a few seconds), the kind, the samples, the select of added files, "Add", and "Remove" cannot be changed.
- Without a file-picking screen (in tests, for example), "Add" is disabled.
- The first demo's Default and Moving read as Sample picture and Sample video (Stage detailed design 6.3).

New strings:

| Key | Japanese | English |
|---|---|---|
| `setup.backdrop.title` | 背景 | Backdrop |
| `setup.backdrop.kind` | 背景の種類 | Backdrop |
| `setup.backdrop.kind.help` | アバターの後ろに表示するものです。サンプルはアプリに入っている背景です。「なし」では、暗い1色になります。画像と動画は、選んだファイルのコピーをプロジェクトに保存するので、元のファイルを移動しても表示されます。 | What is shown behind the avatar. Samples come with the app. With None it is one plain dark color. For a picture or a video, a copy of the chosen file is kept in the project, so it still shows after the original file is moved. |
| `setup.backdrop.kind.image-sample` | 画像サンプル | Sample picture |
| `setup.backdrop.kind.video-sample` | 動画サンプル | Sample video |
| `setup.backdrop.kind.image` | 画像 | Picture |
| `setup.backdrop.kind.video` | 動画 | Video |
| `setup.backdrop.kind.none` | なし | None |
| `setup.backdrop.image-sample` | サンプル | Sample |
| `setup.backdrop.image-sample.help` | アプリに入っている背景の画像です。 | Backdrop pictures that come with the app. |
| `setup.backdrop.image-sample.night` | 夜（標準） | Night (default) |
| `setup.backdrop.image-sample.sunset` | 夕焼け | Sunset |
| `setup.backdrop.image-sample.pastel` | パステル | Pastel |
| `setup.backdrop.video-sample` | サンプル | Sample |
| `setup.backdrop.video-sample.help` | PCの負荷が少ない、ゆっくり動く背景です。 | Slowly moving backdrops that put little load on the PC. |
| `setup.backdrop.video-sample.aurora` | オーロラ | Aurora |
| `setup.backdrop.video-sample.stars` | 星空 | Starry sky |
| `setup.backdrop.video-sample.bokeh` | 光の粒 | Floating lights |
| `setup.backdrop.image` | 画像ファイル | Picture file |
| `setup.backdrop.image.help` | PNGまたはJPEGの画像です（64 MBまで）。画面からはみ出す部分は切り取られます。追加した画像は一覧に残るので、あとから選び直せます。「削除」で消えるのは選んでいる画像のプロジェクト内のコピーだけで、元のファイルは残ります。 | A PNG or JPEG picture, up to 64 MB. What does not fit the screen is cut off. Added pictures stay in the list to choose again. Remove deletes only the chosen picture's copy in the project; the original file stays. |
| `setup.backdrop.video` | 動画ファイル | Video file |
| `setup.backdrop.video.help` | MP4、WebM、MOVの動画です（2 GBまで）。音は出さずに繰り返し再生します。画面からはみ出す部分は切り取られます。追加した動画は一覧に残るので、あとから選び直せます。「削除」で消えるのは選んでいる動画のプロジェクト内のコピーだけで、元のファイルは残ります。 | An MP4, WebM, or MOV video, up to 2 GB. It plays over and over without sound. What does not fit the screen is cut off. Added videos stay in the list to choose again. Remove deletes only the chosen video's copy in the project; the original file stays. |
| `setup.backdrop.choose` | 追加 | Add |
| `setup.backdrop.remove` | 削除 | Remove |
| `setup.backdrop.no-file` | 未選択 | None chosen |
| `setup.backdrop.filter.image` | 画像 | Pictures |
| `setup.backdrop.filter.video` | 動画 | Videos |
| `setup.backdrop.problem.unreadable` | このファイルは表示できません。別のファイルを選んでください。 | This file cannot be shown. Choose another file. |
| `setup.backdrop.problem.too-large` | ファイルが大きすぎます。画像は64 MB、動画は2 GBまでです。 | The file is too large. Pictures can be up to 64 MB, and videos up to 2 GB. |
| `setup.backdrop.problem.storage` | ファイルを保存または読み込みできませんでした。もう一度選んでください。 | The file could not be saved or read. Choose it again. |

## 21. The app updates Card

On the app page, below the app settings Card (system design 15.43, detailed design `app-update.md`). The texts for during a stream or a recording (`setup.update.state.live`, `notice.update.live`, `notice.update.live.body`) are drafts waiting for the user's proofreading.

| Row | Parts | Content |
|---|---|---|
| Version | The state in a sentence (Text 2), a Chip (Error) only after a failure, a Button | The current version and how far the update is, in one sentence. The Button shows the one thing that can be done now: "Check now" (Secondary), "Update" (Primary) when there is a new version, "Cancel" while downloading or waiting. Disabled while checking and just before the restart. During a stream or a recording "Update" is disabled too, and the state says why |
| (same row) | Button (Secondary) "Skip this version" (tooltip) | Only when there is a new version and it was not skipped yet. It only stops the notice at startup; the update stays possible from this Card |
| Look for new versions automatically | Switch (Help Hint) | On at first |

- "Update" and the notice's "See what's new" open the same confirmation dialog. Under the body, it lists the main changes in the language shown, from the release notes (up to 8). They are not signed, so they are shown as plain text.
- When the application cannot update by itself (the folder cannot be written to, no updater, no signature files), the dialog has another body and its Button is "Open the page".
- No update can be begun during a stream or a recording (the user's decision, 2027-01-01). The notice of a new version comes after it ends. Pressing "See what's new" on a notice that was there before brings a notice saying that it cannot be begun.
- When a stream or a recording starts after the download began, and while a voice is made, the replacement waits until it ends. The state and the notice say so.

| Key | Japanese | English |
|---|---|---|
| `setup.update.title` | アプリの更新 | App updates |
| `setup.update.version` | バージョン | Version |
| `setup.update.automatic` | 新しい版を自動で確認する | Look for new versions automatically |
| `setup.update.automatic.help` | 起動したときと、その後1日ごとに、GitHubで新しい版を確認してお知らせします。更新は、選ぶまで始まりません。使用状況などの情報は送信しません。 | Looks for a new version on GitHub when the app starts and once a day after that, and tells you. Nothing is updated until you choose to. No usage information is sent. |
| `setup.update.check` | 確認する | Check now |
| `setup.update.update` | 更新する | Update |
| `setup.update.skip` | この版は知らせない | Skip this version |
| `setup.update.skip.tip` | 次の版が出るまで、起動時のお知らせを表示しません。更新はここからいつでもできます。 | No notice at startup until the next version. You can still update here at any time. |
| `setup.update.state.none` | {current} | {current} |
| `setup.update.state.checking` | {current}（新しい版を確認しています） | {current} – looking for a new version |
| `setup.update.state.latest` | {current}（最新の版です） | {current} – the latest version |
| `setup.update.state.available` | {current}（新しい版 {version} があります） | {current} – version {version} is available |
| `setup.update.state.live` | {current}（新しい版 {version} があります。配信・録画が終わると更新できます） | {current} – version {version} is available. You can update after the stream or recording ends |
| `setup.update.state.downloading` | {version} をダウンロードしています（{percent}%） | Downloading {version} ({percent}%) |
| `setup.update.state.waiting` | {version} の準備ができました。配信・録画・声の作成が終わると、自動で更新します。 | {version} is ready. The app updates once streaming, recording, and making a voice have ended. |
| `setup.update.state.restarting` | {version} に更新するため、アプリを開き直します | The app reopens to update to {version} |
| `setup.update.problem.connection` | GitHubに接続できませんでした。回線を確認して、もう一度お試しください。 | GitHub could not be reached. Check the connection and try again. |
| `setup.update.problem.not-trusted` | ダウンロードした内容が正規のものであると確認できなかったため、処理を中止しました。時間をおいて、もう一度お試しください。 | The download could not be confirmed as genuine, so the update was stopped. Try again later. |
| `setup.update.problem.folder` | アプリのフォルダーに書き込めませんでした。ダウンロードページから手動で更新してください。 | The app's folder could not be written to. Update by hand from the download page. |
| `setup.update.problem.disk-space` | 空き容量が不足しています。アプリのあるドライブの空きを増やして、もう一度お試しください。 | There is not enough free space. Free some on the app's drive and try again. |
| `setup.update.problem.unexpected` | 更新中に問題が起きました。もう一度お試しください。 | Something went wrong during the update. Try again. |
| `setup.update.confirm` | 新しい版に更新しますか？ | Update to the new version? |
| `setup.update.confirm.body` | {current} から {version} に更新します。ダウンロードが終わると、アプリが自動で閉じて、新しい版が開きます。設定やアバターはそのまま残ります。 | This updates {current} to {version}. After the download, the app closes by itself and the new version opens. Your settings and avatars stay as they are. |
| `setup.update.confirm.page.body` | {version} が公開されています。自動では更新できないため、ダウンロードページから手動で更新してください。 | {version} is available. This copy cannot update itself, so update by hand from the download page. |
| `setup.update.confirm.page.button` | ページを開く | Open the page |
