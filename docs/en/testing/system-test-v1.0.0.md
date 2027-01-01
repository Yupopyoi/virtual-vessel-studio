# System integration test v1.0.0

Checks whether v1.0.0 can be released, with the application in the form it is distributed in and real devices (system design 3.5, 15.40, 15.41). This document is both the test and its record. For the next version, copy it and clear the results.

Automated tests cover the details of each module, so this looks at flows across features, real devices and destinations, long runs, and recovery from failures.

---

# 1. Scope

In scope: the live screen, the stream screen editor, every settings page, recording, streaming, the desktop mascot, and moving from v0.4.1.

Out of scope:

| What | Why |
|---|---|
| Voice Lab and voice conversion | Still in development. Test with "Use Voice Lab and voice conversion (in development)" off |
| The diagnostics screen and the component gallery | For developers |
| A real update to a newer version | No version newer than v1.0.0 exists yet. Updates with test versions (good, one that does not start, tampered) were checked on 2027-01-01. Updating from GitHub is checked when the next version is published |
| Moving the data root | There is no screen for it |

---

# 2. Pass and fail

- Write `OK`, `NG`, or `N/A` (with the reason in the notes). Empty means not done.
- Write `OK` only when everything expected is met. If something still bothers you, write `OK` and note it.
- Add each `NG` to the defect table in chapter 19 and decide its severity.

| Severity | Meaning | Release |
|---|---|---|
| A | The application crashes, data or a recording is lost, the stream stops, a secret leaks, or a main feature does not work | Not until fixed |
| B | Part of a feature does not work, but there is a way around it | Decide to fix it or list it as a known limitation in the README |
| C | Looks, wording, and so on | May wait for a later version |

Ready to release when every item but RL has a result, no A is left, and every B has a decision. RL is checked while releasing.

After fixing a defect, repeat its item and the chapters the change affects. When the build changes, do the IN, QS, and RS chapters and the long run (PF-01) with the last build.

---

# 3. Preparation

## 3.1 The application to test

1. Raise the version to 1.0.0 on `develop` (step 1 of development workflow 21).
2. Run `pwsh tools/release/build-release.ps1 -Version 1.0.0` without `-Upload`. Nothing is published.
3. Extract the ZIP to a new folder and use that. Do not test by hand in the Editor.

## 3.2 Data

The application's data is in `%LOCALAPPDATA%\VirtualVesselStudio`. Both the application and the Unity Editor use it, so close both before swapping it.

| Data | Contents | Chapters |
|---|---|---|
| A | Starts empty and grows during the test | All the others |
| B | Made with v0.4.1 | MG |
| C | Your everyday data | PF |

1. Before starting, rename the folder to `VirtualVesselStudio.everyday`. This is data C; do not delete it.
2. Starting the application makes an empty folder. This becomes data A.
3. When changing to B, keep A by renaming it too.
4. To use C, copy `VirtualVesselStudio.everyday` and name the copy `VirtualVesselStudio`. Without enough free space, rename it back and use it directly; what the test changes then stays in your everyday data.

Stream keys are not in this folder but in Windows credentials, shared by A, B, and C.

## 3.3 Checking that the stream key is not in the logs

Run this in PowerShell 7 and paste the key. It stays neither on the screen nor in the history. OK if no file name is printed.

```powershell
$key = Read-Host 'Stream key' -MaskInput
if ($key) { Get-ChildItem "$env:LOCALAPPDATA\VirtualVesselStudio", "$env:USERPROFILE\AppData\LocalLow\Virtual Vessel Studio" -Recurse -File -Include *.log, *.json, *.txt | Select-String -SimpleMatch $key -List | Select-Object Path }
Remove-Variable key
```

## 3.4 What not to write

This repository is public. Do not write stream keys, stream URLs, real names, PC or account names, camera pictures, or avatar names. Check that pictures of defects do not show them either.

## 3.5 Automated items

Automated tests do all or part of 37 items. Run them first, and start the tests by hand once they pass.

| Items | Command | Needs |
|---|---|---|
| IN-01, IN-02 | `pwsh tools/system-test/check-package.ps1` | The ZIP made in 3.1 |
| The others | `pwsh tools/system-test/run-system-tests.ps1` | ffmpeg and ffprobe. The Editor may stay open |

Both run the application on separate data in a temporary folder. They do not use the data in 3.2, your stream keys, the camera, the microphone, or the speakers. Streams go to ffmpeg on this PC.

`run-system-tests.ps1` starts the whole application in the Unity Editor, presses the buttons on its screens (some steps, such as choosing a file, call the function directly), and looks into the files it makes. The result of each item goes to `build/system-test/record.md`. For a 4-hour long run, add `-SoakMinutes 240 -Filter VirtualVessel.Application.SystemTests.LongRunTests` (2 minutes without it, which does not count as OK for the PF items).

- Items that need no check by hand (14): IN-01, IN-03, IN-05, QS-06, AV-05, AV-06, AV-07, SC-05, SC-08, RS-04, RS-07, RS-09, AP-06, AP-09. Copy the automated result to "Result", and write "automated" and the commit in the notes.
- Items automated in part (23): once the automated test passes, check the rest in this table by hand, then write the result.

| ID | Check by hand |
|---|---|
| IN-02 | Starting by the README's steps, and how the window looks |
| QS-01 | How the avatar looks |
| QS-05 | The connection test with YouTube |
| QS-07 | The video and sound of real devices arriving on YouTube |
| QS-08 | The end on YouTube's side |
| SC-02 | How readable it is, and changing colors and designs |
| SC-03 | Using Del and "Show", and the place it returns to |
| SC-04 | The seam where a video repeats |
| SC-06 | How it looks and sounds |
| AU-02 | Sounds other than BGM, and both screens agreeing |
| AU-06 | How they sound, and the order on the live screen |
| RS-01 | The default player, and video and sound in step |
| RS-03 | "Open folder" |
| RS-08 | App updates |
| AP-01 | Capture and tracking starting again |
| AP-08 | The logs after streaming with the real key (3.3) |
| AP-10 | The screen at the next start |
| ER-06 | Cutting the real network |
| ER-11 | A real USB drive, and the stream going on |
| PF-01 | 4 hours with real devices and YouTube |
| PF-02 | The same |
| PF-03 | The same, and GPU memory |
| PF-05 | Seeking |

---

# 4. Test environment

| Item | Main PC | Laptop (PF-07) |
|---|---|---|
| Build identifier | | |
| SHA-256 of the ZIP | | |
| Windows version | | |
| CPU | | |
| GPU and driver version | | |
| Memory | | |
| Monitors (number, resolution, scale) | | |
| Tracking camera | | |
| Microphone | | |
| Capture board and game console | | |
| Connection (measured upload) | | |
| Dates | | |

---

# 5. First start (IN)

Data A (empty), starting right after extracting the ZIP.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| IN-01 | Compare the ZIP's SHA-256 with `SHA256SUMS.txt`, then extract it | The values match and extraction gives no error | | |
| IN-02 | Start `VirtualVesselStudio.exe` | It starts by the steps in the README, with no error notice | | |
| IN-03 | From the first screen, open "Settings" | "Quick settings" opens with its steps in order. "Ready" shows "Not ready" and names the missing steps | | |
| IN-04 | In "Settings" → "App", look at the version and the credits | The version is 1.0.0. The application's list opens and the license texts can be read | | |
| IN-05 | Look at the Audio page and the navigation | No sample was added by itself. Voice Lab and voice conversion are not shown. No developer screen is shown | | |

---

# 6. From quick settings to the first stream (QS)

Data A. Act as a first-time user and do not open other pages. Write down where you got stuck, even if the result is OK.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| QS-01 | In the avatar step, press "Use the sample avatar" | After the terms of use are confirmed, it is registered and appears on the stream video | | |
| QS-02 | In the motion step, choose the camera, turn on "Track", and open "Check it works" | Points and bones overlay the camera's picture, and the avatar follows the person | | |
| QS-03 | In the game screen step, choose the input and device and capture | The state becomes "Capturing", and the game's sound is chosen too | | |
| QS-04 | In the microphone step, choose the device and talk | The microphone shows "Running" | | |
| QS-05 | In the streaming step, choose YouTube, register the stream key, and run the connection test | The key is never shown. The test says it connected | | |
| QS-06 | Look at "Ready" and press "Go to the stream screen" | It says "Ready", and the stream screen editor opens | | |
| QS-07 | Arrange the game and the avatar, then press "● Go live on YouTube" on the live screen | After the confirmation, "LIVE" and the elapsed time show. The game, avatar, microphone, and game sound arrive on YouTube | | |
| QS-08 | Go on for about 5 minutes, then press "■ End stream" | It ends after the confirmation, and on YouTube too | | |

---

# 7. Avatars (AV)

Data A. Use only models you may use. Do not write their names in the record; write the kind, such as "a VRM 1.0 model".

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| AV-01 | Register and use one VRM 1.0 and one VRM 0.x model | The terms of use show, and both appear with the right direction and posture | | |
| AV-02 | Register a unitypackage avatar, add an outfit, put it on, and take it off | What can and cannot be used is listed. The outfit fits the body, and taking it off restores the avatar | | |
| AV-03 | Register and use an MMD model (zip) | It appears, and its hair and clothes sway | | |
| AV-04 | Change body movement, sway, and look in the details, switch to another avatar, and switch back | Changes show at once. The avatar's settings are still there after switching back | | |
| AV-05 | Switch avatars five times in a row while watching the stream video | Each switch works, no earlier avatar stays, and the application does not stay frozen | | |
| AV-06 | Try to register an unrelated file renamed to `.vrm`, and a model already registered | Both are refused with a reason. The current avatar stays usable | | |
| AV-07 | Unregister an avatar that is not in use | It leaves the list, and the original file stays | | |

---

# 8. Tracking (TR)

Data A. Use the seat, lighting, and camera of a normal stream. Recording the stream video makes it easier to judge.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| TR-01 | Face forward and talk normally for about 5 minutes | The face, mouth, blinks, and body follow. No visible shaking while still | | |
| TR-02 | Look left and right, look down, lean, and move the chair back | The avatar follows with no sudden jumps | | |
| TR-03 | Wave, show 1 to 5 with the fingers, spread and close them, and make a heart | Left and right do not swap, and each gesture can be recognized | | |
| TR-04 | Lower the hands, move them out of view, and bring them back | The arms come down naturally and follow again. "In view" on the live screen is right | | |
| TR-05 | Leave the seat and return after a minute | "No one in view" shows, the avatar waits in a natural posture, and it follows again by itself | | |
| TR-06 | Change "What moves", "Parts tracked", "Mirror", "Body movement", and "Body detection" one by one | Each takes effect, and the same items in quick settings agree | | |
| TR-07 | In "Face and finger tuning", change the eyes, mouth, and fingers, then set them back | The strength changes and returns to the default | | |

---

# 9. Capture (CP)

Data A. For devices you do not have, write "N/A" and the reason.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| CP-01 | Capture the game screen from a capture board | The video and sound arrive, with the actual resolution and fps | | |
| CP-02 | Set the input to "A window on this PC" and choose the game | Only that window shows. Only that game's sound goes in, not other applications' | | |
| CP-03 | Capture the sub monitor and toggle "Show the mouse cursor" | The sub monitor shows, and the cursor follows the setting | | |
| CP-04 | Toggle flipping left-right and top-bottom | The stream video follows | | |
| CP-05 | Run the game screen, sub monitor, and tracking together for 30 minutes | None of them stops, and no fps warning stays | | |
| CP-06 | Choose the tracking camera for the game screen | The reason is shown, and the one already using it goes on | | |

---

# 10. Stream screen, parts, and scenes (SC)

Data A.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| SC-01 | In the editor, move, resize, crop, and reorder the game and the avatar, then undo and redo | Each works, and the live screen and a recording show the same layout | | |
| SC-02 | Register a clock, elapsed time, text, and picture, and change colors and designs | They show on the stream at once. The text is readable both on several lines and flowing | | |
| SC-03 | Take a part off with Del, then press "Show" under "Registered parts" | It stays registered and returns to the same place | | |
| SC-04 | Change the backdrop: sample picture, sample video, own picture, own video, none | It changes at once, and videos loop without a break | | |
| SC-05 | Make three scenes with different layouts, parts, and backdrops, and switch between them | Each keeps its own and does not affect the others | | |
| SC-06 | Try the transitions: none, fade, picture, and a video with sound | The moment of change is covered, and the video's sound goes in | | |
| SC-07 | With another application in front, press a scene's shortcut | The scene changes | | |
| SC-08 | Switch scenes and change parts while streaming or recording | The stream and recording go on and show the changes | | |
| SC-09 | Press "Lock all" on the live screen and try to move things | Nothing moves, scenes can still be switched, and unlocking allows moving again | | |

---

# 11. Audio, BGM, and sound effects (AU)

Data A. Judge by listening to recorded files. When streaming, use only music you may stream.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| AU-01 | Record with the microphone, game, BGM, and sound effects at once | All are in the recording, without clipping or dropouts | | |
| AU-02 | Change each volume and mute on both the settings and the live screen | The recorded volume follows, and both screens agree | | |
| AU-03 | Choose the monitor output, and change "Hear" and the monitor volume | Only what you hear changes, not the recording | | |
| AU-04 | Record while typing with "Noise removal" on and off | With it on, noise between words drops and the voice stays natural | | |
| AU-05 | Record five claps in front of the camera and step through the frames. Adjust the audio delay if needed and repeat | The avatar's hands and the sound are within 100 ms (3 frames at 30 fps). Note the delay used | | |
| AU-06 | Press "Add samples" for BGM and sound effects, add a WAV and an MP3, and reorder | All play, and the live screen has the same order | | |
| AU-07 | While BGM plays, switch to another track, and talk with automatic lowering on | The tracks cross over, and the BGM drops only while you talk | | |
| AU-08 | With another application in front, press a sound effect's shortcut | It plays and is in the recording | | |

---

# 12. Lighting, desktop mascot, and automatic motions (LM)

Data A.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| LM-01 | Use four lights, and change direction, color, and brightness by dragging and with sliders | The avatar on the stream follows, and "Reset" restores the default | | |
| LM-02 | Press "Show on the desktop", move it, resize it, and toggle keeping it on top | Only the avatar is on the desktop, and it follows tracking | | |
| LM-03 | Choose "Back to the app" from the right-click menu | The application's window returns at its earlier size | | |
| LM-04 | Set the avatar motion to "Automatic", add a motion (VMD or VRMA), and run for 10 minutes | The camera stops and motions go on without a break. Tracking can be turned back on | | |

---

# 13. Recording and streaming (RS)

Data A. Stream to YouTube as unlisted. Twitch has no unlisted streams, so use its test stream (`?bandwidthtest=true` after the stream key) and check it in Twitch Inspector.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| RS-01 | Record 1 minute each with AV1 and H.264, standard and high quality | All four play in the default player with video and sound in step | | |
| RS-02 | Open a recording in a video editor | It loads, and its length matches the recording | | |
| RS-03 | Change the folder to one with Japanese characters and a space in its name, and record | It is saved there, and "Open folder" opens it | | |
| RS-04 | Set 2560×1440 at 60 fps, then 1280×720 at 30 fps, restarting and recording each time | The app says it applies from the next start, and the files match the settings after it | | |
| RS-05 | Stream to YouTube for 10 minutes each with AV1 and H.264 | Both arrive, and YouTube's dashboard shows no serious warning | | |
| RS-06 | Run a Twitch test stream for 10 minutes | Twitch Inspector shows it arriving steadily | | |
| RS-07 | Stream and record together, and end the stream first | The recording goes on, and its file is complete | | |
| RS-08 | While streaming or recording, open app updates and the danger zone | Neither can be used, and the reason is shown | | |
| RS-09 | Press "Quit" while streaming and recording, and confirm | The dialog says both are running. The recording plays afterwards | | |

---

# 14. App settings, saving, and resetting (AP)

Data A. Do the danger zone items last, and only with data A. Stream keys are in Windows credentials, so restoring the everyday data does not bring them back. Register them again after the test.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| AP-01 | Quit and start the application again | The avatar, layout, scenes, volumes, BGM, lights, and destination remain. Capture and tracking that were on start again | | |
| AP-02 | Set the language to English and look at the live screen, the stream screen, and every settings page | No Japanese is left, and no text is cut or overlaps. It can be set back | | |
| AP-03 | Look at the same screens in dark and light | All text can be read | | |
| AP-04 | Set the UI size to 100% and 200%, and make the window small | No button is out of reach, and no text is unreadable | | |
| AP-05 | Without the mouse, change a setting and start and stop a recording with Tab, arrows, and Enter | The focus is visible, and everything can be done | | |
| AP-06 | Set notices to "Errors only" and record | No notice for starting or saving. They return with "All" | | |
| AP-07 | Press "Check now" in app updates | Before v1.0.0 is published, it says this is the latest version | | |
| AP-08 | Search all logs for secrets (steps in 3.3) | The stream key is not found | | |
| AP-09 | In the danger zone, reset only "BGM" | The app quits, and only the BGM is gone at the next start | | |
| AP-10 | In the danger zone, select everything and reset | The next start is like the first one. Recorded files remain | | |

---

# 15. Moving from v0.4.1 (MG)

Data B. Empty the folder, then with the published v0.4.1 ZIP set an avatar, camera, layout, BGM, sound effects, lights, and destination, write the values down, and quit. Start 1.0.0 on that data. Never open the everyday data with v0.4.1.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| MG-01 | Start 1.0.0 | No error notice, and every setting written down remains | | |
| MG-02 | Look at the live screen and the editor | The layout looks the same. The v0.4.1 layout is "Scene 1" | | |
| MG-03 | Record with the avatar, BGM, and sound effects | What v0.4.1 registered works without registering again | | |
| MG-04 | Quit and start 1.0.0 again | The settings remain | | |

---

# 16. Failures and recovery (ER)

Data A. Unless stated, do these while streaming (unlisted) and recording. Look for three things: the other features go on, the user can tell what happened, and it recovers.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| ER-01 | Unplug the tracking camera and plug it in after 30 seconds | The stream and recording go on, it waits for the camera, and it returns by itself | | |
| ER-02 | Unplug the capture board and plug it in after 30 seconds | The same, and both video and sound return | | |
| ER-03 | Unplug the microphone and plug it in after 30 seconds | It shows "Not found" and other sounds go on. It returns by itself | | |
| ER-04 | Disconnect the sub monitor and connect it after 30 seconds | Other video goes on, and it returns when connected | | |
| ER-05 | Close the game being captured and start it again | The application goes on, and finds and captures it again | | |
| ER-06 | Cut the network for 1 minute and restore it | "Reconnecting" shows and the recording goes on. The stream resumes within 1 minute of restoring | | |
| ER-07 | (Not streaming) Start a stream with a wrong stream key, then put the right one back | The message says it was refused and what to do | | |
| ER-08 | (Not streaming) Start the application without a network and record | It starts, and recording works | | |
| ER-09 | While recording, end the application in Task Manager and start it again | The notice about the last recording shows, and the file plays up to just before the end | | |
| ER-10 | Record to a USB drive with less than 5 GB free | The low-space notice shows, and the recording is not damaged | | |
| ER-11 | (Not recording) Remove the USB drive used for recordings and start recording | The reason and the remedy show, and the stream goes on | | |
| ER-12 | (Not streaming or recording) Put the PC to sleep and wake it | The application runs, and the camera, sound, and capture return | | |

---

# 17. Long runs and performance (PF)

Data C, set up like a normal stream (avatar, tracking, game screen, microphone, BGM), with Voice Lab and voice conversion off. The limits were set for this test and are not from the system design.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| PF-01 | Stream (unlisted) and record for 4 hours | Nothing stops, and no problem needs action | | |
| PF-02 | During PF-01, note the fps every 30 minutes | It stays at 95% or more of the set frame rate (57 or more for 60 fps) | | |
| PF-03 | During PF-01, note memory and GPU memory in Task Manager after 1 hour and after 4 hours | Both grow by 10% or less | | |
| PF-04 | Clap at the start and end of PF-01, and compare the offset in the recording | The offset changes by 50 ms or less | | |
| PF-05 | Play PF-01's recording and seek to the start, middle, and end | It plays to the end with the right length | | |
| PF-06 | After PF-01, look at the size and contents of the log folder | No endless repeats, and no unknown errors | | |
| PF-07 | On a laptop with an integrated GPU and no development tools: extract, start, show an avatar, track, and record 30 minutes | It starts, rendering is automatically light, and the recording plays. Note the actual fps | | |
| PF-08 | Do one complete run with the content of a real stream (unlisted is fine) | On review, the user judges the picture, sound, and motion good enough to publish | | |

---

# 18. Checks while releasing (RL)

After the v1.0.0 tag, with the ZIP to be published. Do RL-04 after publishing.

| ID | Steps | Expected | Result | Notes (date, measured values) |
|---|---|---|---|---|
| RL-01 | Sign the draft Release with `sign-release.ps1` | `update.json` and `update.json.sig` are on the draft | | |
| RL-02 | Download the ZIP from the draft and repeat IN-01 to IN-04 and QS-01 to QS-02 | All OK, and the build identifier starts with `v1.0.0+` | | |
| RL-03 | Read the release notes and the README | The version, features, and limitations match 1.0.0 | | |
| RL-04 | After publishing, press "Check now" in 1.0.0 | It says this is the latest version | | |

---

# 19. Defects

| No. | Item | What happened | Severity | Action (PR and so on) | Retest result and date |
|---|---|---|---|---|---|
| | | | | | |

---

# 20. Decision

| Item | Result |
|---|---|
| Number of OK / NG / N/A / not done | |
| Defects left | |
| Ready to release? | |
| Date of the decision | |
