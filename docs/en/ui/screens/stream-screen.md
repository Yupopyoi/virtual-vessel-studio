# Stream Screen

## 1. Purpose

Arranges everything placed flat on the stream video (the game screen, the sub monitor, the avatar's frame, the stream parts) on a large preview (system design 11.16). It is between Live and Setup in the navigation: there is too much to build here for one page of the settings (user's decision, 2026-12-30).

## 2. Layout

```text
┌ Stream screen ─────────────────────────────────┐
│ ┌ Stream preview (16:9) ──────┐ ┌ Scene ─────┐ │
│ │  └ placement editing        │ │ [1] [2]    │ │
│ │                             │ │ [Add]      │ │
│ │                             │ └────────────┘ │
│ │                             │ ▸ Scene settings
│ └─────────────────────────────┘ What is on "…" │
│ fps, format        [Undo] [Redo] Backdrop, parts
│ How to operate it                Stacking      │
│                                  For all scenes│
│                                  Transitions   │
└────────────────────────────────────────────────┘
```

| Part | Component | Content |
|---|---|---|
| Stream preview | Preview (`components.md` 3.17) and Media Frame (3.19) | 16:9, as wide as the left column. Operated like the live screen's placement editing (UI foundation detailed design 9) |
| Undo, Redo | Two Buttons (3.1) | Under the preview, at the right end of the line with its numbers. Disabled when there is nothing to take back. The Tooltip shows that `Ctrl+Z` and `Ctrl+Y` do the same |
| How to operate it | Text | "Drag a video to move it and drag its corners to resize it. Right-click for more." (`live.hint`). Only here, not on the live screen (the user's request, 2026-12-31) |
| Scene | Card. `ScenesPanel` | At the top of the right column. Chooses and adds scenes (chapter 6). It comes first because the backdrop, parts, and stacking order under it are the current scene's (the user's request, 2026-12-31) |
| Scene settings | Collapsible Card. `ScenesPanel.Settings` | In the right column, under the scenes. Normally closed. Only with two or more scenes (chapter 6) |
| What is on "(scene name)" | A divider: an icon, the text, and a line. `SectionDivider` | In the right column. Says that everything from here to the stacking order is the current scene's. Only with two or more scenes |
| Backdrop | Card. `BackdropCard` (`setup.md` chapter 20) | In the right column, under the divider. What follows goes from the back to the front: backdrop, parts, stacking order (the user's request, 2026-12-31). Changes the backdrop while looking at the stream (the user's request, 2026-12-30) |
| Stream parts | Card. `StreamPartsCard` | In the right column, under the backdrop. Adds parts and sets the selected one (chapter 4) |
| Stacking order | Layer List (3.20) in a Card | In the right column, under the stream parts. The eye Button shows or hides. Right-clicking a row opens the same menu as on the preview. Only here, not on the live screen |
| For all scenes | A divider: an icon, the text, and a line. `SectionDivider` | In the right column, under the stacking order. Says that what follows is the same for every scene (the user's request, 2026-12-31) |
| Transitions | Card. `TransitionsCard` | Last in the right column, under the divider for all scenes. What is registered can be used by every scene; which one is used is chosen in the scene settings (chapter 6). Registers and adjusts the pictures and videos shown while scenes change (chapter 7) |

- The content is at most 1520px wide. The right column is 320px wide. When the whole is narrower than 880px, the right column goes under the preview and both take the whole width.
- The preview is as large as it can be (the user's request, 2026-12-31): nothing is over it, and under it are only one line of numbers and Buttons and how to operate it. All other settings are in the right column.
- The screen as a whole does not scroll; only the right column does, so that settings can be changed while looking at the stream (the user's request, 2026-12-30). In a low window the preview shrinks to fit. With the column under the preview, the whole screen scrolls.
- Without the stream video, or with neither anything to place nor the stream parts, only the line `stream.editor.unavailable` shows.

## 3. Behavior

- It edits the same placements as the live screen. A change on either shows on the other at once.
- Only changes made while this screen is open can be undone. Going to another screen clears the history (UI foundation detailed design 9.3).
- It works while streaming too (system design 11.9).

## 4. Stream Parts

A clock, the elapsed time, telops, and pictures laid over the stream (system design 11.17, stream parts detailed design).

| Part | Component | Content |
|---|---|---|
| Register a new part | A heading and four Buttons (3.1) | Clock, elapsed time, telop, picture. Registers the part under its kind's name (a picture under its file's), shows it on the stream video at once, and selects it. With 32 parts shown they are disabled and a line says why |
| Registered parts | Chapter 4.2 | Only when there are any. How to use them is in a Help Hint (3.28) after the heading (the user's request, 2026-12-31) |
| Why a picture was not registered, a part not shown, and so on | Status Chip (3.13), error | Under the buttons, until something is done without a failure |
| Name | Text Field (3.7) | Shown in the stacking order list. Empty shows the kind's name |
| Text to show | Text Field (3.7), multiline | Telop only. On the stream as it is typed. Up to 500 characters |
| How the text shows | Dropdown (3.6) | Telops only: "All of it, on several lines" or "Flowing on one line" (stream parts detailed design 3.5) |
| Flow speed | Slider (3.8) | Only while the text flows. 20–400 px/s in steps of 10 |
| Design | Dropdown (3.6) | Only the designs of the part's kind. Not for pictures |
| Time shown | Dropdown (3.6) | Clock only. This PC's time (the first setting), Japan's, or universal time |
| Day of the week | Dropdown (3.6) | Clock only. A new clock follows the application's language |
| Color | Chapter 4.1 | Not for pictures |
| Take off the stream screen | Button (3.1), Delete | Without asking: the part stays registered and comes back from the list to the same place. The placement's undo steps are cleared |

- The Delete key works wherever the focus is on this screen, except while text is typed (the user's request, 2026-12-30). It does not on the live screen.
- Changing anything from the name to the colors changes the registered part too (4.2).
- From the name to "Take off the stream screen", they show only while a part is selected on the preview or in the stacking order list, or was opened with Settings in the registered parts. Settings scrolls until the name is at the top of the column (the user's request, 2026-12-31).
- Position, size, stacking, and showing or hiding work as for the other videos. Parts are not flipped or cropped. Dragging a telop's left or right side changes only its width, and its top or bottom side its height and text size; a corner changes the whole size in its shape.
- Parts are in the live screen's placement editing too. They are added and set only here.

- Picture opens the file-picking screen (PNG, JPEG). While the file is copied, another cannot be added.

### 4.1 Colors

| Part | Component | Content |
|---|---|---|
| Which color | Segmented (3.18) with a swatch of the color beside it | Background, text, accent. The controls below change the chosen one. Pressing the swatch opens a palette to choose the color from (Color Picker, 3.30; the user's request, 2026-12-30) |
| Background opacity | Slider (3.8) | Only while the background is chosen. 0 to 100% |
| Color code, color by, three Sliders | `ColorInput`, the same as the lighting Card's (`setup.md` 15) | A color not set shows the design's |
| Use the design's colors | Button (3.1) | Takes away all the colors and the opacity set here. Disabled when none is |

- A change is on the stream at once.

### 4.2 Registered Parts

Registered parts can be shown on the stream screen in any project (stream parts detailed design 3.6; the user's decision, 2026-12-30). In the order they were registered, each a name with its Buttons under it.

| Part | Component | Content |
|---|---|---|
| Name | Text | Cut at the end when it does not fit, with the whole name in a tooltip |
| Settings, Close | Button (3.1) | Selects the part and scrolls to where its settings (from the name on in the table of chapter 4) are in view. Pressed again, it closes them. It also opens a part hidden with the eye Button. Disabled for a part not on the stream screen, whose changes could not be seen (the user's request, 2026-12-31) |
| Show, Hide | Button (3.1) | Puts it where it was last, and selects it. Disabled with 32 parts shown. While it is shown the button is Hide, which takes it off the stream screen and leaves it registered. The same part can be shown only once (the user's request, 2026-12-30) |
| Delete | Button (3.1) | Deletes the registration after a confirmation. It disappears from the stream screen too |

## 5. Strings

| Key | Japanese | English |
|---|---|---|
| `nav.stream-screen` | 配信画面編集 | Stream screen |
| `tip.nav.stream-screen` (draft, waiting for proofreading) | 配信の映像に出すものの位置や大きさ、重なりを決めます | Arrange what is on the stream video: position, size, and stacking |
| `stream.editor.unavailable` | 配信画面の編集は使用できません。 | Editing the stream screen is not available. |
| `stream.editor.undo` | 元に戻す | Undo |
| `stream.editor.undo.tip` | 配置の変更を1つ前に戻します | Take back the last change to the layout |
| `stream.editor.redo` | やり直す | Redo |
| `stream.editor.redo.tip` | 元に戻した変更をやり直します | Make the change that was undone again |
| `frame.no-video` | 映像なし | No video |
| `frame.hide.tip` | 配信の映像から隠します。取り込みやトラッキングは続きます | Hide it from the stream video. Capture and tracking go on |
| `frame.show.tip` | 配信の映像に表示します | Show it on the stream video |

Stream parts (drafts, waiting for proofreading):

| Key | Japanese | English |
|---|---|---|
| `stage.part.clock` | 時計 | Clock |
| `stage.part.elapsed` | 経過時間 | Elapsed time |
| `stage.part.telop` | テロップ | Telop |
| `stage.part.picture` | 画像 | Picture |
| `stream.parts.title` | 配信用の部品 | Stream parts |
| `stream.parts.new` | 部品を新規登録 | Register a new part |
| `stream.parts.add-picture.tip` | PNGまたはJPEGの画像を選択してください（64 MBまで）。PNGの透過も有効です | Choose a PNG or JPEG picture (up to 64 MB). Transparent PNGs work too |
| `stream.parts.picture.filter` | 画像 | Pictures |
| `stream.parts.picture.invalid` | この画像は使えません。64 MBまでのPNGまたはJPEGの画像を選択してください。 | This picture cannot be used. Choose a PNG or JPEG picture up to 64 MB. |
| `stream.parts.picture.storage` | 画像を保存または読み込みできませんでした。もう一度選択してください。 | The picture could not be saved or read. Choose it again. |
| `stream.parts.full` | 配信画面に出せる部品は32個までです。ほかの部品を出すには、使用しない部品を外してください。 | There can be up to 32 parts on the stream screen. To show another, take off a part you do not use. |
| `stream.parts.name` | 名前 | Name |
| `stream.parts.name.tip` | 重なり順の一覧に出る名前です。配信には映りません | Shown in the stacking order list. It is not on the stream |
| `stream.parts.design` | デザイン | Design |
| `stream.parts.design.builtin-clock-dark` | ダーク（横並び） | Dark, side by side |
| `stream.parts.design.builtin-clock-light` | ライト（横並び） | Light, side by side |
| `stream.parts.design.builtin-clock-time-above-dark` | ダーク（時刻が上） | Dark, time above |
| `stream.parts.design.builtin-clock-time-above-light` | ライト（時刻が上） | Light, time above |
| `stream.parts.design.builtin-clock-date-above-dark` | ダーク（日付が上） | Dark, date above |
| `stream.parts.design.builtin-clock-date-above-light` | ライト（日付が上） | Light, date above |
| `stream.parts.design.builtin-elapsed-dark` | ダーク | Dark |
| `stream.parts.design.builtin-elapsed-light` | ライト | Light |
| `stream.parts.design.builtin-telop-dark` | ダーク | Dark |
| `stream.parts.design.builtin-telop-light` | ライト | Light |
| `stream.parts.text` | 表示する文字 | Text to show |
| `stream.parts.text.tip` | 入力した文字は、すぐに配信へ映ります。長い文字は、枠に収まるように小さくなります | What you type is on the stream at once. Long text gets smaller to fit its box |
| `stream.parts.text.sample` | ここに文字を入力 | Type your text here |
| `stream.parts.text-mode` | 文字の出し方 | How the text shows |
| `stream.parts.text-mode.lines` | 複数行ですべて表示 | All of it, on several lines |
| `stream.parts.text-mode.flow` | 1行で流す | Flowing on one line |
| `stream.parts.flow-speed` | 流れる速さ | Flow speed |
| `stream.parts.zone` | 表示する時刻 | Time shown |
| `stream.parts.zone.pc` | このPCの時刻 | This PC's time |
| `stream.parts.zone.jst` | 日本標準時（JST） | Japan (JST) |
| `stream.parts.zone.utc` | 世界標準時（UTC） | Universal time (UTC) |
| `stream.parts.weekday` | 曜日の書き方 | Day of the week |
| `stream.parts.weekday.ja` | 日本語（木） | Japanese (木) |
| `stream.parts.weekday.en` | 英語（Thu） | English (Thu) |
| `stream.parts.color` | 色 | Color |
| `stream.parts.color.help` | 「アクセント」は、LIVEの表示やテロップの線の色です。 | Accent is the color of the LIVE sign and of a telop's line. |
| `stream.parts.color.background` | 背景 | Background |
| `stream.parts.color.text` | 文字 | Text |
| `stream.parts.color.accent` | アクセント | Accent |
| `stream.parts.opacity` | 背景の濃さ | Background opacity |
| `stream.parts.opacity.help` | 0%にすると背景が消え、文字のみが表示されます。 | At 0% the background is gone and only the text shows. |
| `stream.parts.color.reset` | デザインの色に戻す | Use the design's colors |
| `stream.parts.color.reset.tip` | 背景、文字、アクセントの色と背景の濃さを、選んでいるデザインのものに戻します | Set the background, text, and accent colors and the background opacity back to the chosen design's |
| `stream.parts.saved` | 登録した部品 | Registered parts |
| `stream.parts.saved.help` | 「設定」を押すか、プレビューで部品を選ぶと、名前やデザインを変えられます。変えた内容は、登録した部品にも保存されます。表示していない部品は、先に「表示する」を押してください。 | Press Settings, or select a part on the preview, to change its name or design. The changes are saved in the registered part too. Show a part first if it is not on the stream screen. |
| `stream.parts.saved.settings` | 設定 | Settings |
| `stream.parts.saved.settings.tip` | 名前やデザインなどを変えます | Changes its name, design, and so on |
| `stream.parts.saved.settings.close` | 閉じる | Close |
| `stream.parts.saved.settings.close.tip` | この部品の設定を閉じます | Closes the settings of this part |
| `stream.parts.saved.add` | 表示する | Show |
| `stream.parts.saved.add.tip` | 配信画面に表示します | Shows it on the stream screen |
| `stream.parts.saved.hide` | 表示をやめる | Hide |
| `stream.parts.saved.add-failed` | 登録した部品の表示に失敗しました。もう一度お試しください。 | The registered part could not be shown. Try again. |
| `stream.parts.saved.delete` | 削除 | Delete |
| `stream.parts.saved.delete.title` | 登録した部品を削除しますか？ | Delete this registered part? |
| `stream.parts.saved.delete.body` | 「{name}」の登録を削除します。配信画面に出ているものも消え、元に戻せません。 | "{name}" is deleted from the registered parts and from the stream screen. This cannot be undone. |
| `stream.parts.saved.delete-failed` | 登録した部品の削除に失敗しました。もう一度お試しください。 | The registered part could not be deleted. Try again. |
| `stream.parts.remove` | 配信画面から外す | Take off the stream screen |
| `stream.parts.remove.tip` | 登録は残ります。「登録した部品」から、もう一度表示できます | It stays registered. You can show it again from Registered parts |

Scenes:

| Key | Japanese | English |
|---|---|---|
| `scenes.title` | シーン | Scene |
| `scenes.first` | シーン 1 | Scene 1 |
| `scenes.use.tip` | 押すと、配信の画面がこのシーンに変わります | Changes the stream to this scene |
| `scenes.add` | シーンを追加 | Add a scene |
| `scenes.add.tip` | 今のシーンをコピーして、新しいシーンを作ります。置き場所、出す部品、背景をシーンごとに変えられます | Makes a new scene as a copy of this one. Each scene has its own layout, parts, and backdrop |
| `scenes.settings` | シーンの設定 | Scene settings |
| `scenes.name` | シーンの名前 | Scene name |
| `scenes.shortcut.help` | クリックしてから、割り当てるキーを押してください。<br>Ctrl、Alt、Shiftのいずれかとの組み合わせのみ登録可能です。<br>Deleteキーでショートカットキーを解除できます。<br>ほかのアプリを使用している間も、このシーンに切り替えられます。 | Click this, then press the keys to assign.<br>Only combinations with Ctrl, Alt, or Shift can be registered.<br>Press Delete to remove the shortcut keys.<br>They change to this scene while you use other apps too. |
| `scenes.shortcut.taken` | このキーはほかのシーンで使っています。別のキーを選んでください。 | Another scene uses these keys. Choose other keys. |
| `scenes.earlier` | 前へ | Move earlier |
| `scenes.later` | 後ろへ | Move later |
| `scenes.delete` | シーンを削除 | Delete scene |
| `scenes.delete.title` | シーンを削除しますか？ | Delete this scene? |
| `scenes.delete.body` | 「{name}」の置き場所と背景の設定を削除します。登録した部品は残ります。 | The layout and the backdrop of "{name}" are deleted. Registered parts are kept. |

## 6. Scenes

Arrangements of the stream screen to switch between (system design 11.18, Stage detailed design 7.7). The scene Buttons and "Add a scene" are in the Card "Scene" at the top of the right column (`ScenesPanel`). The rest is in the Card "Scene settings" under it, for the current scene.

| Part | Component | Content |
|---|---|---|
| Scene Buttons | A Button (3.1) for each scene (`SceneButtons`) | Changes the stream to that scene with its transition (chapter 7). The mark moves at the press, without waiting for the transition. The current one is Primary with a check mark, so it is not told by color alone. They wrap when they do not fit |
| Add a scene | Button (3.1) | Makes a copy of the current scene and goes to it, named with a number not taken, such as "Scene 2". Disabled with 20 scenes |
| Scene name | Text Field (3.7) | The current scene's name, up to 50 characters. Empty shows "Scene 1" |
| Shortcut | Button (3.1); `ShortcutButton` (`setup.md` 14) | The keys that go to this scene. As wide as the Card, while waiting and with any keys. Press it, then the keys; Delete removes them and Esc cancels. Keys another scene has are not taken, and a Status Chip below says why. It also tells when another app has them |
| Order of the scenes: Move earlier, Move later | A small heading and two Buttons (3.1) | Change the current scene's place in the order. Disabled at the ends |
| The transition for coming to this scene | Dropdown (3.6) | None, the fade (the first setting), or a registered one (chapter 7). A new scene starts with that of the scene it copies |
| Use for all scenes | Button (3.1) | Gives every scene the transition of the current one. Disabled when they already have it |
| Delete scene | Button (3.1), Danger | Deletes the current scene after a confirmation and goes to the one next to it |

- "Scene settings" shows only with two or more scenes. It is normally closed; pressing "Add a scene" opens it, so that the scene can be named.
- Changes to the placement, the parts shown, and the backdrop go into the current scene only. A part's name, colors, and so on are its registration's, so they change in every scene.
- Going to another scene clears the placement's undo steps.
- The live screen has the scene Buttons too, only with two or more scenes (`live.md` 2).

## 7. Transitions

Registers and adjusts the pictures and videos that cover the stream while scenes change (system design 11.18, Stage detailed design 7.8). Which one is used is chosen for each scene (chapter 6). A usual transition for all scenes, with exceptions for single ones, was hard to follow and was dropped (user's remark, 2026-12-31).

| Part | Component | Content |
|---|---|---|
| Register a picture or video | Button (3.1) | Registers a chosen file. Disabled while registering, with a sentence saying it takes time |
| What came of it | Status Chip (3.13) | Why the file cannot be used, or that its sound cannot. Stays until the next operation |
| Registered transition | Dropdown (3.6) | This and what is below show only when something is registered. The one chosen is changed below |
| Name | Text Field (3.7) | Up to 50 characters. Empty shows "Picture" or "Video" |
| How long it stays | Slider (3.8) | Pictures only: 0.5 to 5 seconds |
| When the scenes change places | Slider (3.8) | Videos only: from 0 seconds to the video's length |
| Volume | Slider (3.8) | Videos with sound only, in dB |
| Try | Button (3.1) | Plays only the transition, without changing the scene. It is on the stream and in recordings too |
| Delete | Button (3.1) | Deletes it after a confirmation |

| Key | 日本語 | English |
|---|---|---|
| `stream.editor.shared` | 全シーン共通の設定 | For all scenes |
| `transitions.title` | 切り替えの演出 | Transitions |
| `transitions.none` | なし（すぐ切り替え） | None (change at once) |
| `transitions.fade` | フェード | Fade |
| `transitions.register` | 画像・動画を登録 | Register a picture or video |
| `transitions.register.tip` | シーンを切り替えるときに出す画像や動画を登録します。PNG、JPEG、MP4、WebMが使えます。登録した演出は、シーンの「このシーンになるときの演出」で選びます | Registers a picture or video to show while the scene changes: PNG, JPEG, MP4, or WebM. Then choose it as a scene's "Transition to this scene" |
| `transitions.registering` | 登録しています。動画は、再生するのと同じくらい時間がかかります。 | Registering. A video takes about as long as playing it. |
| `transitions.filter` | 画像・動画 | Pictures and videos |
| `transitions.item` | 登録した演出 | Registered transition |
| `transitions.name` | 名前 | Name |
| `transitions.unnamed.picture` | 画像 | Picture |
| `transitions.unnamed.video` | 動画 | Video |
| `transitions.length` | 出しておく長さ | How long it stays |
| `transitions.swap-at` | シーンが入れ替わる時刻 | When the scenes change places |
| `transitions.swap-at.tip` | 動画が画面全体をおおう時刻に合わせます。この時刻に、動画の裏でシーンが入れ替わります | Set it to when the video covers the whole screen. The scenes change places behind it then |
| `transitions.volume` | 音量 | Volume |
| `transitions.volume.tip` | 動画の音は、効果音として出ます。設定の「音声」の効果音の音量にも従います | The sound of the video plays as a sound effect, and also follows the sound effect volume in the Audio settings |
| `transitions.try` | 試す | Try it |
| `transitions.try.tip` | シーンを変えずに、演出だけを出します。配信中や録画中は、配信や録画にも映ります | Plays only the transition, without changing the scene. While streaming or recording, it shows there too |
| `transitions.delete` | 登録を削除 | Delete |
| `transitions.delete.title` | 登録した演出を削除しますか？ | Delete this transition? |
| `transitions.delete.body` | 「{name}」の登録を削除します。使っているシーンは、フェードに変わります。元に戻せません。 | \"{name}\" is deleted. Scenes that use it change to the fade. This cannot be undone. |
| `transitions.delete-failed` | 登録した演出の削除に失敗しました。もう一度お試しください。 | The transition could not be deleted. Try again. |
| `transitions.sound-lost` | 登録しましたが、この動画の音は使えません。音も出すには、MP4か、音がVorbisのWebMにしてください。 | Registered, but the sound of this video cannot be used. For sound, make it an MP4, or a WebM with Vorbis sound. |
| `transitions.problem.unreadable` | このファイルは使えません。画像はPNGかJPEG、動画はMP4かWebM（VP8）にしてください。WebMのVP9は使えません。 | This file cannot be used. Choose a PNG or JPEG picture, or an MP4 or WebM (VP8) video. WebM in VP9 cannot be used. |
| `transitions.problem.too-large` | ファイルが大きすぎます。画像は64 MB、動画は2 GBまでです。 | The file is too large. Pictures can be up to 64 MB, and videos up to 2 GB. |
| `transitions.problem.too-long` | 動画が長すぎます。30秒までの動画を選んでください。 | The video is too long. Choose one of up to 30 seconds. |
| `transitions.problem.storage` | ファイルを保存できませんでした。もう一度お試しください。 | The file could not be saved. Try again. |
| `transitions.of-scene` | このシーンになるときの演出 | Transition to this scene |
| `transitions.of-scene.tip` | 別のシーンから、このシーンに切り替えるときの演出です | Used when changing from another scene to this one |
| `transitions.of-all` | 全部のシーンに使う | Use for all scenes |
| `transitions.of-all.tip` | 選んだ演出を、すべてのシーンで使います | Makes every scene use the transition chosen here |
