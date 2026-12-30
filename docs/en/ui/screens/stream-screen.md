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
| Add | Four Buttons (3.1) | Clock, elapsed time, telop, picture. The part is on the stream video at once, and selected. With 16 parts they are disabled and a line says why |
| Registered parts | Chapter 4.2 | Only when there are any |
| Explanation | Text | Only when there are parts and none is selected |
| Why a picture was not added, a part not registered, and so on | Status Chip (3.13), error | Under the buttons, until something is done without a failure |
| Name | Text Field (3.7) | Shown in the stacking order list. Empty shows the kind's name |
| Text to show | Text Field (3.7), multiline | Telop only. On the stream as it is typed. Up to 500 characters |
| How the text shows | Dropdown (3.6) | Telops only: "All of it, on several lines" or "Flowing on one line" (stream parts detailed design 3.5) |
| Flow speed | Slider (3.8) | Only while the text flows. 20–400 px/s in steps of 10 |
| Design | Dropdown (3.6) | Only the designs of the part's kind. Not for pictures |
| Day of the week | Dropdown (3.6) | Clock only. A new clock follows the application's language |
| Color | Chapter 4.1 | Not for pictures |
| Register as a part | Button (3.1) | Registers how the part looks and where it is, under the name in the Name field (4.2). An empty name uses the kind's. A notice says when it is registered |
| Delete | Danger Button (3.1) | After a confirmation. It cannot be undone, so the placement's undo steps are cleared too |

- From the name to Delete, they show only while a part is selected, on the preview or in the stacking order list.
- Position, size, stacking, and showing or hiding work as for the other videos. Parts are not flipped or cropped.
- Parts are in the live screen's placement editing too. They are added and set only here.

- Add picture opens the file-picking screen (PNG, JPEG). While the file is copied, another cannot be added.

### 4.1 Colors

| Part | Component | Content |
|---|---|---|
| Which color | Segmented (3.18) with a swatch of the color beside it | Background, text, accent. The controls below change the chosen one. Pressing the swatch opens a palette to choose the color from (Color Picker, 3.30; the user's request, 2026-12-30) |
| Background opacity | Slider (3.8) | Only while the background is chosen. 0 to 100% |
| Color code, color by, three Sliders | `ColorInput`, the same as the lighting Card's (`setup.md` 15) | A color not set shows the design's |
| Use the design's colors | Button (3.1) | Takes away all the colors and the opacity set here. Disabled when none is |

- A change is on the stream at once.

### 4.2 Registered Parts

Registered parts can be added in any project (stream parts detailed design 3.6; the user's request, 2026-12-30). One row each, in the order they were registered.

| Part | Component | Content |
|---|---|---|
| Name | Text | Cut at the end when it does not fit, with the whole name in a tooltip |
| Add | Button (3.1) | Adds it with the look and place it was registered with, and selects it. Disabled with 16 parts |
| Delete | Button (3.1) | Deletes the registration after a confirmation. Parts on the stream screen stay |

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
| `stream.parts.add-clock` | 時計を追加 | Add clock |
| `stream.parts.add-elapsed` | 経過時間を追加 | Add elapsed time |
| `stream.parts.add-telop` | テロップを追加 | Add telop |
| `stream.parts.add-picture` | 画像を追加 | Add picture |
| `stream.parts.add-picture.tip` | PNGまたはJPEGの画像を選びます（64 MBまで）。透明な部分には、後ろの映像が見えます | Choose a PNG or JPEG picture, up to 64 MB. What is behind shows through its clear parts |
| `stream.parts.picture.filter` | 画像 | Pictures |
| `stream.parts.picture.invalid` | この画像は使えません。64 MBまでのPNGまたはJPEGの画像を選んでください。 | This picture cannot be used. Choose a PNG or JPEG picture up to 64 MB. |
| `stream.parts.picture.storage` | 画像を保存または読み込みできませんでした。もう一度選んでください。 | The picture could not be saved or read. Choose it again. |
| `stream.parts.hint` | 部品を選ぶと、ここで名前やデザインを変えられます。隠している部品は、目のボタンで表示してから選んでください。 | Select a part to change its name or design here. Show a hidden part with the eye button before selecting it. |
| `stream.parts.full` | 部品は16個まで置けます。追加するには、使わない部品を削除してください。 | There can be up to 16 parts. To add one, delete a part you do not use. |
| `stream.parts.name` | 名前 | Name |
| `stream.parts.name.tip` | 重なり順の一覧に出る名前です。配信には映りません | Shown in the stacking order list. It is not on the stream |
| `stream.parts.design` | デザイン | Design |
| `stream.parts.design.builtin-clock-dark` | ダーク | Dark |
| `stream.parts.design.builtin-clock-light` | ライト | Light |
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
| `stream.parts.opacity.help` | 0%にすると背景が消え、文字だけになります。画像の上に文字をのせるときに使えます。 | At 0% the background is gone and only the text is left, such as to put text on a picture. |
| `stream.parts.color.reset` | デザインの色に戻す | Use the design's colors |
| `stream.parts.color.reset.tip` | 背景、文字、アクセントの色と背景の濃さを、選んでいるデザインのものに戻します | Set the background, text, and accent colors and the background opacity back to the chosen design's |
| `stream.parts.register` | 部品として登録 | Register as a part |
| `stream.parts.register.tip` | 今の見た目と置き場所を登録します。ほかのプロジェクトでも、「登録した部品」から追加できます | Registers how it looks now and where it is. You can add it from "Registered parts" in other projects too |
| `stream.parts.registered` | 「{name}」を登録しました | Registered "{name}" |
| `stream.parts.register.failed` | 部品を登録できませんでした。空き容量を確かめて、もう一度お試しください。 | The part could not be registered. Check the free space and try again. |
| `stream.parts.saved` | 登録した部品 | Registered parts |
| `stream.parts.saved.add` | 追加 | Add |
| `stream.parts.saved.add-failed` | 登録した部品を追加できませんでした。もう一度お試しください。 | The registered part could not be added. Try again. |
| `stream.parts.saved.delete` | 削除 | Delete |
| `stream.parts.saved.delete.title` | 登録した部品を削除しますか？ | Delete this registered part? |
| `stream.parts.saved.delete.body` | 「{name}」を一覧から削除します。元に戻せません。すでに配信画面に置いた部品は残ります。 | "{name}" is deleted from the list. This cannot be undone. Parts already on the stream screen stay. |
| `stream.parts.saved.delete-failed` | 登録した部品を削除できませんでした。もう一度お試しください。 | The registered part could not be deleted. Try again. |
| `stream.parts.remove` | この部品を削除 | Delete this part |
| `stream.parts.remove.title` | 部品を削除しますか？ | Delete this part? |
| `stream.parts.remove.body` | 部品が配信画面から消えます。名前や文字の設定も消え、元に戻せません。 | The part disappears from the stream screen. Its name and text are deleted too, and this cannot be undone. |
| `stream.parts.remove.confirm` | 削除 | Delete |
