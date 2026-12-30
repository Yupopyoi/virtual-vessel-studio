# Stream Screen

## 1. Purpose

Arranges everything placed flat on the stream video (the game screen, the sub monitor, the avatar's frame, the stream parts) on a large preview (system design 11.16). It is between Live and Setup in the navigation: there is too much to build here for one page of the settings (user's decision, 2026-12-30).

## 2. Layout

```text
┌ Stream screen ─────────────────────────────────┐
│ ┌ Stream preview (16:9) ──────┐ ┌ Stacking ──┐ │
│ │  └ placement editing        │ │ Layer List │ │
│ └─────────────────────────────┘ └────────────┘ │
│ [Undo] [Redo]                   ┌ Parts ────┐ │
│ How to operate it               │ add, set   │ │
│                                 └────────────┘ │
└────────────────────────────────────────────────┘
```

| Part | Component | Content |
|---|---|---|
| Stream preview | Preview (`components.md` 3.17) and Media Frame (3.19) | 16:9, as wide as the left column. Operated like the live screen's placement editing (UI foundation detailed design 9) |
| Undo, Redo | Two Buttons (3.1) | Under the preview. Disabled when there is nothing to take back. The Tooltip shows that `Ctrl+Z` and `Ctrl+Y` do the same |
| How to operate it | Text | The same as on the live screen (`live.hint`) |
| Stacking order | Layer List (3.20) in a Card | In the right column. The same as on the live screen; the eye Button shows or hides |
| Stream parts | Card. `StreamPartsCard` | In the right column, under the stacking order. Adds parts and sets the selected one (chapter 4) |
| Backdrop | Card. `BackdropCard` (`setup.md` chapter 20) | In the right column, under the stream parts. Changes the backdrop while looking at the stream (the user's request, 2026-12-30) |

- The content is at most 1520px wide. The right column is 320px wide. When the whole is narrower than 880px, the right column goes under the preview and both take the whole width.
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
| Registered parts | Chapter 4.2 | Only when there are any |
| Explanation | Text | Only when there are parts and none is selected |
| Why a picture was not registered, a part not shown, and so on | Status Chip (3.13), error | Under the buttons, until something is done without a failure |
| Name | Text Field (3.7) | Shown in the stacking order list. Empty shows the kind's name |
| Text to show | Text Field (3.7), multiline | Telop only. On the stream as it is typed. Up to 500 characters |
| How the text shows | Dropdown (3.6) | Telops only: "All of it, on several lines" or "Flowing on one line" (stream parts detailed design 3.5) |
| Flow speed | Slider (3.8) | Only while the text flows. 20–400 px/s in steps of 10 |
| Design | Dropdown (3.6) | Only the designs of the part's kind. Not for pictures |
| Day of the week | Dropdown (3.6) | Clock only. A new clock follows the application's language |
| Color | Chapter 4.1 | Not for pictures |
| Take off the stream screen | Button (3.1), Delete | Without asking: the part stays registered and comes back from the list to the same place. The placement's undo steps are cleared |

- The Delete key works wherever the focus is on this screen, except while text is typed (the user's request, 2026-12-30). It does not on the live screen.
- Changing anything from the name to the colors changes the registered part too (4.2).
- From the name to "Take off the stream screen", they show only while a part is selected, on the preview or in the stacking order list.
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

Registered parts can be shown on the stream screen in any project (stream parts detailed design 3.6; the user's decision, 2026-12-30). One row each, in the order they were registered. To change one, show it and select it.

| Part | Component | Content |
|---|---|---|
| Name | Text | Cut at the end when it does not fit, with the whole name in a tooltip |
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
| `stream.parts.hint` | 部品を選ぶと、ここで名前やデザインを変えられます。変えた内容は、登録した部品にも保存されます。隠している部品は、目のボタンで表示してから選んでください。 | Select a part to change its name or design here. The changes are saved in the registered part too. Show a hidden part with the eye button before selecting it. |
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

Scenes (drafts, waiting for proofreading):

| Key | Japanese | English |
|---|---|---|
| `scenes.title` | 場面 | Scene |
| `scenes.first` | 場面 1 | Scene 1 |
| `scenes.use.tip` | 押すと、配信の画面がこの場面に変わります | Changes the stream to this scene |
| `scenes.add` | 場面を追加 | Add a scene |
| `scenes.add.tip` | 今の場面をコピーして、新しい場面を作ります。置き場所、出す部品、背景を場面ごとに変えられます | Makes a new scene as a copy of this one. Each scene has its own layout, parts, and backdrop |
| `scenes.name` | 場面の名前 | Scene name |
| `scenes.earlier` | 前へ | Move earlier |
| `scenes.later` | 後ろへ | Move later |
| `scenes.delete` | 場面を削除 | Delete scene |
| `scenes.delete.title` | 場面を削除しますか？ | Delete this scene? |
| `scenes.delete.body` | 「{name}」の置き場所と背景の設定を削除します。登録した部品は残ります。 | The layout and the backdrop of "{name}" are deleted. Registered parts are kept. |

## 6. Scenes

Arrangements of the stream screen to switch between (system design 11.18, Stage detailed design 7.7), over the preview (`ScenesPanel`).

| Part | Component | Content |
|---|---|---|
| Scene Buttons | A Button (3.1) for each scene (`SceneButtons`) | Changes the stream to that scene at once. The current one is Primary with a check mark, so it is not told by color alone. They wrap when they do not fit |
| Add a scene | Button (3.1) | Makes a copy of the current scene and goes to it, named with a number not taken, such as "Scene 2". Disabled with 20 scenes |
| Scene name | Text Field (3.7) | The current scene's name, up to 50 characters. Empty shows "Scene 1" |
| Move earlier, Move later | Two Buttons (3.1) | Change the current scene's place in the order. Disabled at the ends |
| Delete scene | Button (3.1) | Deletes the current scene after a confirmation and goes to the one next to it |

- From the name to "Delete scene", they show only with two or more scenes.
- Changes to the placement, the parts shown, and the backdrop go into the current scene only. A part's name, colors, and so on are its registration's, so they change in every scene.
- Going to another scene clears the placement's undo steps.
- The live screen has the scene Buttons too, only with two or more scenes (`live.md` 2).
