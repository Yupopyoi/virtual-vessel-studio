# Live Screen

## 1. Purpose

The screen used while streaming. The user adjusts where videos are placed while looking at the stream video itself.

It has the stream preview, starting and stopping a recording, the sound going in, and placement editing. Starting and stopping the stream, audio, camera switching, and so on are added with their features.

## 2. Layout

```text
┌ Live ────────────────────────────────────────┐
│ ┌ Stream preview (16:9) ─────┐ ┌─┐ [Lock all]  │
│ │  └ Placement editing       │ │>│ How to edit │
│ │                            │ │ │ ┌ Scene ───┐ │
│ │                            │ └─┘ ├ Audio ───┤ │
│ └────────────────────────────┘     ├ BGM ─────┤ │
│ [● Go live] [● Record]             └ In view ─┘ │
│ fps, format                                  │
└──────────────────────────────────────────────┘
```

| Part | Component | Content |
|---|---|---|
| Stream preview | Preview (`components.md` 3.17) | `IStreamPreviewSource` (Video), at 16:9 across the width the panel leaves |
| Placement editing | Media Frame (3.19) | On the preview's overlay; the videos are `IFrameSource` (Stage). It includes the avatar frame: with the same operations as the game screen, it changes the avatar's position and size; the mouse wheel enlarges and shrinks it around the pointer (Stage detailed design 7.2). The avatar can be stacked like the videos but not flipped |
| Streaming | Status Chip (3.13) and Buttons (3.1); `StreamControl` | Right under the preview, first on the first line; `IStreamingService` (Streaming). What each state shows and the confirmations to start and end: streaming detailed design 18.1. Left out without streaming |
| Recording | Status Chip (3.13) and Buttons (3.1); `RecordControl` | Right of the stream; `IRecordingService` (Video). What each state shows, the confirmation to stop, and the saved file: recording detailed design 18.1. Left out without recording |
| Numbers | The frame rate's Status Chip (3.13) and the video format; `Preview.Info` | On the line right under the stream and the recording, always, so that starting either does not move them (the user's request, 2026-12-31) |
| Lock all | A Button (3.1); `LiveScreen.LockButton` | At the top of the panel. One press stops everything on the stream from being moved from this screen (chapter 4), and another undoes it. Locked, it shows a closed padlock, "Unlock", and the Primary look (not by color alone). Left out without placement editing (the user's request, 2026-12-31) |
| Scenes | A Button (3.1) for each scene; `SceneButtons` | A Card in the panel. Pressing one changes the stream to that scene with its transition; the current one has a check mark, which moves at the press. Only with two or more scenes. They are made on the stream screen editor (`stream-screen.md` 6) |
| Sound going in | Per source an IconButton (3.2), a volume Slider with its name (3.8), and a Level Meter under it (3.5); the volume is the same value as the mixer's row (the user's request, 2026-12-31); `AudioStrip` | The Card "Audio" in the panel; `IAudioService` (Audio). The microphone, the game audio, BGM, sound effects, then the monitor. The game audio shows only while it goes in, or while its device is there but cannot be opened (`AudioStrip.Shows`; the user's request, 2026-12-31). The monitor is what the user hears; muting it changes neither the stream nor recordings. Without an output both are disabled, and the Button's Tooltip says where to choose one (the user's request, 2026-12-31). The mute button toggles, and muted shows its icon crossed out (by shape: a note for BGM, a speaker for sound effects, headphones for the monitor, a microphone for the others). The meter is -60 to 0 dB. Left out without audio |
| BGM and sound effects | Card. The BGM row: a Select of the tracks (Dropdown 3.6), Play or Stop, a Playing Status Chip (its place kept when nothing plays, so what follows does not move), the time and length ("0:12 / 0:47", monospaced), and a Slider for the BGM volume (the mixer's BGM row's value). The sound effects row: a Button per registered sound effect (each press plays it from its start, overlapping; disabled until loaded), a Slider for the sound effects volume (the mixer's sound effects row's value), and Stop sound effects. `AudioPlayersPanel` | Under the sound going in. `IBgmPlayer`, `ISoundEffectPlayer`, `IAudioClipLibrary` (Audio; BGM and SE detailed design). Files are registered on the setup screen (`setup.md` chapter 14); without any, a line says so. Another track can be chosen while one plays: the button then reads Switch, and pressing it brings the old track down while the new one comes up (`bgm-se.md` 8.5; 2026-11-23). A track started on the setup screen is shown chosen. At the end of the BGM row is the Toggle "Automatically lower the BGM volume while I talk" (the same name and value as setup screen 14.1; one name everywhere, the user's instruction, 2026-11-23). The buttons carry the user's own names, shown as they are (not read as rich text); a sound effect with shortcut keys has them in its tooltip. The track choice and the buttons are in the order set on the setup screen |
| In view | Status Chips (3.13), one per arm and hand | A Card in the panel, while tracking runs: which of the person's arms and hands the camera sees, by the person's own sides, as the avatar uses them (`LimbStatusRow`, refreshed every 0.2 s). An arm is seen with its shoulder, elbow, and wrist seen and in the image, or without only the elbow (check); partly without the wrist (warning, "wrist not seen"); otherwise not in view (outline). A hand is seen when the hand tracking finds it. The user asked to see why an arm or a hand rests (2026-10-25) |
| How to edit | Description (Text 2) | Under Lock all: "Drag a video to move it and drag its corners to resize it. Right-click for more." Not shown while everything is locked (the user's request, 2026-12-31) |

- The screen does not scroll. Under the preview are only a line with the stream and the recording and a line with the numbers; the rest is in the panel at the right (the user's decision, 2026-12-31).
- A tall tab (Button (3.1), `LiveScreen.PanelTab`) opens and closes the panel; the preview gets smaller by its width. On a screen narrower than 640px it lies over the preview. It is open at first, and kept as `livePanelOpen` in `ui-settings.json`.
- From its top the panel has Lock all, the scenes, the sound, BGM and sound effects, and what is in view. In a low window only the panel scrolls.
- The content is at most 1520px wide and the panel 320px. In a low window the preview shrinks to fit.
- Problems of the stream and the recording, the bitrate, and the saved file show right under the line with the numbers (`Notes`).
- There is no stacking order list. The stacking order and showing or hiding are changed on the stream screen editor (`stream-screen.md`; the user's decision, 2026-12-31).

## 3. States

| State | Display |
|---|---|
| No video (no Video module) | The Preview's "No video". No placement editing |
| No video being captured | The preview shows only the background |
| Videos being captured | Videos and frames are shown and can be edited |
| Tracking not running, no tracking, or "Face and torso" for what moves | The arms and hands in view are not shown |
| Everything locked | The "Unlock" Button, without how to edit |
| Streaming | "LIVE" with the elapsed time, the actual bitrate, and "■ End stream"; starting and ending come after a confirmation. While reconnecting, the warning shape and "Reconnecting" |
| Recording | "● REC" with the elapsed time (redrawn every 0.25 s) and "■ Stop recording"; stopping comes after a Danger confirmation |

- Capturing is started and stopped on the setup screen, not on the live screen (setup and live operations are kept apart, `ui-guidelines.md`).

## 4. Operation

Placement editing follows UI foundation detailed design 9.3 and 9.4. With the keyboard alone, Tab selects a frame and the arrow keys move it.

**Lock all** (`FrameCanvas.EditingLocked`; the user's request and decision, 2026-12-31)

- Takes no selecting, moving, resizing, cropping, right-click menu, shortcuts, restacking, or undo. Pressing it clears the selection.
- Going between scenes still works: it is used while live, and does not change where anything is.
- The lock of each video (`FrameLayout.Locked`) does not change, so unlocking returns to those locks.
- It works on the live screen only; the stream screen editor edits as always.
- Saved as `livePlacementLocked` in `ui-settings.json` and kept for the next start; one for the whole application.

Pressing Go live or Record while Voice Lab is making a voice shows, in place of the usual confirmation, a dialog asking whether to stop making it (`live.voice-lab-busy.*`; system design 14.26). "Cancel it and go live" (or record) stops the build and starts; Cancel does not start and the build goes on. Recording normally starts without asking and asks only then.

## 5. Strings

| Key | Japanese | English |
|---|---|---|
| `live.layers` | パネルの重なり順 | Panel stacking order |
| `live.hint` | 映像はドラッグで移動、角のドラッグで大きさを変えられます。右クリックでメニューを開きます。 | Drag a video to move it and drag its corners to resize it. Right-click for more. |
| `live.lock` (draft, waiting for proofreading) | 全部ロック | Lock all |
| `live.lock.tip` (draft, waiting for proofreading) | 配信画面に出ているものを、ライブ画面では動かせないようにします。配信画面編集では動かせます | Nothing on the stream can be moved from the live screen. The stream screen editor still moves it |
| `live.unlock` (draft, waiting for proofreading) | ロックを解除 | Unlock |
| `live.unlock.tip` (draft, waiting for proofreading) | ライブ画面で、配信画面に出ているものを動かせるようにします。1つずつのロックはそのまま残ります | Lets what is on the stream be moved from the live screen again. Locks set one by one stay |
| `live.panel.open`（下書き、校正待ち） | 操作パネルを開く | Open the control panel |
| `live.panel.close`（下書き、校正待ち） | 操作パネルを閉じる | Close the control panel |
| `live.limbs` | 映っている部分 | In view |
| `live.limbs.left-arm.seen` | 左腕 | Left arm |
| `live.limbs.left-arm.partly` | 左腕（手首が見えない） | Left arm (wrist not seen) |
| `live.limbs.left-arm.unseen` | 左腕（映っていない） | Left arm (not in view) |
| `live.limbs.right-arm.seen` | 右腕 | Right arm |
| `live.limbs.right-arm.partly` | 右腕（手首が見えない） | Right arm (wrist not seen) |
| `live.limbs.right-arm.unseen` | 右腕（映っていない） | Right arm (not in view) |
| `live.limbs.left-hand.seen` | 左手 | Left hand |
| `live.limbs.left-hand.unseen` | 左手（映っていない） | Left hand (not in view) |
| `live.limbs.right-hand.seen` | 右手 | Right hand |
| `live.limbs.right-hand.unseen` | 右手（映っていない） | Right hand (not in view) |
| `live.stream.start` | ● 配信を開始 | ● Go live |
| `live.stream.connecting` | 接続しています… | Connecting… |
| `live.stream.ending` | 配信を終了しています… | Ending the stream… |
| `live.stream.stop` | ■ 配信を終了 | ■ End stream |
| `live.stream.busy` | 配信開始または終了の途中です。処理が終了するまでお待ちください。 | The stream is starting or ending. Please wait until it finishes. |
| `live.stream.no-key` | セットアップ画面の「配信」で、ストリームキーを登録してください。 | Register the stream key under Streaming on the setup screen. |
| `live.stream.live` | LIVE | LIVE |
| `live.stream.reconnecting` | 再接続中 | Reconnecting |
| `live.stream.failed` | 配信の問題 | Stream problem |
| `live.stream.confirm-start.title` | 配信を開始しますか？ | Go live? |
| `live.stream.confirm-start.body` | YouTubeの設定によっては、即座に公開されます。 | Depending on your YouTube settings, it may go public immediately. |
| `live.stream.confirm-start.start` | 配信を開始 | Go live |
| `live.stream.confirm-stop.title` | 配信を終了しますか？ | End the stream? |
| `live.stream.confirm-stop.body` | 配信が停止します（録画は継続）。 | The stream stops (recording continues). |
| `live.stream.confirm-stop.stop` | 配信を終了 | End stream |
| `live.stream.bitrate` | 実際のビットレート：{rate} Mbps | Actual bitrate: {rate} Mbps |
| `live.stream.slow` | 回線速度が追いついていません。設定のビットレートを下げてください。 | The connection speed cannot keep up. Lower the bitrate in the settings. |
| `live.stream.problem.no-key` | ストリームキーが登録されていません。セットアップ画面の「配信」で登録してください。 | No stream key is registered. Register it under Streaming on the setup screen. |
| `live.stream.problem.unreachable` | サーバーに接続できません。インターネット接続とURLを確認してください。 | The server cannot be reached. Check the internet connection and the URL. |
| `live.stream.problem.rejected` | 配信が拒否されました。YouTube Studioでストリームキーを確認してください。 | The stream was refused. Check the stream key in YouTube Studio. |
| `live.stream.problem.lost` | 接続が切れました。自動で再接続しています。録画は続きます。 | The connection was lost. Reconnecting automatically. Recording goes on. |
| `live.stream.problem.encoder` | エンコーダーを使えません。もう一度試すか、診断画面のログを確認してください。 | The encoder cannot be used. Try again, or check the log on the Diagnostics screen. |
| `live.stream.problem.audio` | 音声なしで配信しています。 | Streaming without audio. |
| `live.record.start` | ● 録画 | ● Record |
| `live.record.starting` | 録画を開始しています… | Starting recording… |
| `live.record.finishing` | ファイルを保存しています… | Saving the file… |
| `live.record.stop` | ■ 録画を停止 | ■ Stop recording |
| `live.record.busy` | 録画開始または停止の途中です。処理が終了するまでお待ちください。 | Recording is starting or stopping. Please wait until it finishes. |
| `live.record.recording` | 録画中 | REC |
| `live.record.failed` | 録画の問題 | Recording problem |
| `live.record.confirm.title` | 録画を停止しますか？ | Stop recording? |
| `live.record.confirm.body` | これまでの録画内容は保存されます。 | What has been recorded so far is saved. |
| `live.record.confirm.stop` | 録画を停止 | Stop recording |
| `live.voice-lab-busy.title` | Voice Labで声を作成中です | Voice Lab is making a voice |
| `live.voice-lab-busy.stream-body` | 配信を開始すると、声の作成は中止されます。 | Going live now cancels making the voice. |
| `live.voice-lab-busy.stream-confirm` | 作成を中止して配信を開始 | Cancel it and go live |
| `live.voice-lab-busy.record-body` | 録画を開始すると、声の作成は中止されます。 | Recording now cancels making the voice. |
| `live.voice-lab-busy.record-confirm` | 作成を中止して録画を開始 | Cancel it and record |
| `live.record.saved` | 保存しました: {name} | Saved: {name} |
| `live.record.open-folder` | フォルダーを開く | Open folder |
| `live.record.problem.folder` | 録画フォルダーに書き込めません。設定画面の「録画」で別のフォルダーを選んでください。 | The recording folder cannot be written. Choose another folder under Recording on the setup screen. |
| `live.record.problem.disk` | 空き容量が足りないため録画できません（または途中で止めました）。不要なファイルを消すか、設定画面の「録画」で別のドライブのフォルダーを選んでください。 | There is not enough free space to record (or the recording was stopped). Delete files you do not need, or choose a folder on another drive under Recording on the setup screen. |
| `live.record.problem.encoder` | 動画を書き出せませんでした。もう一度録画してください。続く場合は診断画面のログを確認してください。 | The video could not be written. Record again; if it keeps happening, check the log on the Diagnostics screen. |
| `live.record.problem.audio` | 音声なしで録画しています。 | Recording without audio. |
| `live.audio.microphone` | マイク | Mic |
| `live.audio.game` | ゲーム | Game |
| `live.players.title` | BGM・効果音 | BGM and sound effects |
| `live.players.bgm` | BGM | BGM |
| `live.players.effects` | 効果音 | Sound effects |
| `live.players.play` | 再生 | Play |
| `live.players.stop` | 停止 | Stop |
| `live.players.switch` | 切り替え | Switch |
| `live.players.ducking` | 話している間に自動でBGMの音量を下げる | Automatically lower the BGM volume while I talk |
| `live.players.ducking.help` | 話している間だけBGMの音量を下げます。下げる音量などは、設定画面の「音声」で変更してください。 | Lowers the BGM volume only while you talk. Change how far on the Audio page of Settings. |
| `live.players.volume` | BGMの音量です。配信と録画、自分に聞こえる音のすべてに効きます。 | The BGM volume, for the stream, recordings, and what you hear. |
| `live.players.effects-volume` | 効果音の音量です。配信と録画、自分に聞こえる音のすべてに効きます。 | The sound effects volume, for the stream, recordings, and what you hear. |
| `live.players.stop-effects` | 効果音を停止 | Stop sound effects |
| `live.players.no-bgm` | BGMは、設定画面の「音声」で追加します。 | Add BGM on the Audio page of Settings. |
| `live.players.no-effects` | 効果音は、設定画面の「音声」で追加します。 | Add sound effects on the Audio page of Settings. |
| `live.audio.music` | BGM | BGM |
| `live.audio.sound-effect` | 効果音 | SE |
| `live.audio.mute` | ミュート | Mute |
| `live.audio.unmute` | ミュートを解除 | Unmute |
| `live.audio.volume` | この音の音量です。配信と録画の音量も変わります | The volume of this sound, on the stream and recordings too |
| `live.audio.monitor` | モニター | Monitor |
| `live.audio.monitor.mute` | 自分に聞こえる音をミュートします。配信と録画には影響しません | Mute what you hear. It does not change the stream or recordings |
| `live.audio.monitor.unmute` | 自分に聞こえる音のミュートを解除します | Unmute what you hear |
| `live.audio.monitor.volume` | 自分に聞こえる音の音量です。配信と録画には影響しません | How loud you hear everything. It does not change the stream or recordings |
| `live.audio.monitor.off` | 出力先がありません。設定の「音声」で「モニター」のデバイスを選んでください | No output. Choose a device for Monitor on the Audio page of Settings |
| `stage.screen.game` | ゲーム画面 | Game screen |
| `stage.screen.subscreen` | サブモニター | Sub monitor |
