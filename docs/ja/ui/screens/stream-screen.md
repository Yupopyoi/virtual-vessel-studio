# 配信画面編集

## 1. 目的

配信の映像に平面で置くもの（ゲーム画面、サブモニター、アバターの枠、配信用の部品）を、大きなプレビューの上で並べる（方式設計11.16）。ナビゲーションの、ライブとセットアップの間に置く。組み立てるものが多く、設定の1ページには収まらないためである（利用者の決定、2026-12-30）。

## 2. 構成

```text
┌ 配信画面編集 ───────────────────────────────┐
│ ┌ 配信プレビュー（16:9） ─────┐ ┌ 重なり順 ─┐ │
│ │  └ 配置編集（Overlay）      │ │ Layer List │ │
│ └─────────────────────────────┘ └────────────┘ │
│ [元に戻す] [やり直す]           ┌ 部品 ─────┐ │
│ 操作の説明                      │ 追加、設定 │ │
│                                 └────────────┘ │
└────────────────────────────────────────────────┘
```

| 部分 | 部品 | 内容 |
|---|---|---|
| 配信プレビュー | Preview（`components.md` 3.17）とMedia Frame（3.19） | 左の列の幅いっぱいに16:9で置く。操作はライブ画面の配置編集と同じ（UI基盤詳細設計9章） |
| 元に戻す、やり直す | Button（3.1）2つ | プレビューの下。戻せる変更がないときは押せない。`Ctrl+Z`と`Ctrl+Y`でもできることをTooltipに示す |
| 操作の説明 | 文 | ライブ画面と同じ（`live.hint`） |
| 重なり順 | Layer List（3.20）をCardに入れる | 右の列。ライブ画面と同じで、目のButtonで表示と非表示を切り替える |
| 配信用の部品 | Card。`StreamPartsCard` | 右の列、重なり順の下。部品の追加と、選んだ部品の設定（4章） |
| 背景 | Card。`BackdropCard`（`setup.md` 20章） | 右の列、配信用の部品の下。配信を見ながら背景を変える（利用者の要望、2026-12-30） |

- 中身の幅は最大1520px。右の列は幅320px。全体が880pxより狭いときは、右の列をプレビューの下へ回し、どちらも幅いっぱいに広げる。
- 画面全体はスクロールせず、右の列だけをスクロールする。配信画面を見ながら設定を変えられるようにするためである（利用者の要望、2026-12-30）。窓が低いときは、プレビューを縮めて収める。右の列を下へ回したときは、画面全体をスクロールする。
- 配信の映像がないとき、または置くものも配信用の部品の機能もないときは、一文`stream.editor.unavailable`だけを出す。

## 3. 動作

- ライブ画面と同じ配置を編集する。どちらで変えても、もう一方にすぐ現れる。
- 元に戻せるのは、この画面を開いている間の変更だけとする。ほかの画面へ移ると、記録を消す（UI基盤詳細設計9.3）。
- 配信中も操作できる（方式設計11.9）。

## 4. 配信用の部品

時計、経過時間、テロップ、画像を配信に重ねる（方式設計11.17、配信用の部品詳細設計）。

| 部分 | 部品 | 内容 |
|---|---|---|
| 追加 | Button（3.1）4つ | 時計、経過時間、テロップ、画像。追加するとすぐ配信の映像に出て、選んだ状態になる。16個あるときは押せず、理由の一文を出す |
| 登録した部品 | 4.2 | 登録したものがあるときだけ出す |
| 説明 | 文 | 部品があり、どれも選んでいないときだけ出す |
| 画像を追加できない、登録できないなどの理由 | Status Chip（3.13）のエラー | ボタンの下。次の操作がうまくいくまで出す |
| 名前 | Text Field（3.7） | 重なり順の一覧に出る。空なら種類の名前を出す |
| 表示する文字 | Text Field（3.7）、複数行 | テロップのみ。入力するそばから配信に映る。500文字まで |
| 文字の出し方 | Dropdown（3.6） | テロップのみ。「複数行ですべて表示」と「1行で流す」（配信用の部品詳細設計3.5） |
| 流れる速さ | Slider（3.8） | 1行で流すときだけ出す。20〜400 px/s、10刻み |
| デザイン | Dropdown（3.6） | その種類のデザインだけを並べる。画像にはない |
| 曜日の書き方 | Dropdown（3.6） | 時計のみ。追加したときの値は、アプリの言語に合わせる |
| 色 | 4.1 | 画像にはない |
| 部品として登録 | Button（3.1） | 今の見た目と置き場所を、名前の欄の名前で登録する（4.2）。名前が空なら種類の名前を使う。登録できたら通知を出す |
| 削除 | Button（3.1）の危険 | 確認してから消す。元に戻せないため、配置の「元に戻す」の記録も消す |

- 名前から削除までは、プレビューか重なり順の一覧で部品を選んでいるときだけ出す。
- 置き場所、大きさ、重なり、表示と非表示は、ほかの映像と同じ操作で変える。部品は左右反転と切り抜きをしない。
- 部品はライブ画面の配置編集にも出る。追加と設定はこの画面だけで行う。

- 「画像を追加」は、ファイルを選ぶ画面（PNG、JPEG）を開く。ファイルを複製している間は、次の画像を追加できない。

### 4.1 色

| 部分 | 部品 | 内容 |
|---|---|---|
| どの色か | Segmented（3.18）と、その横の色の見本（Color Picker、3.30） | 背景、文字、アクセント。下の操作は、選んだ色を変える。色の見本を押すと、色を選ぶパレットが開く（利用者の要望、2026-12-30） |
| 背景の濃さ | Slider（3.8） | 背景を選んでいるときだけ出す。0〜100% |
| カラーコード、色の指定、3つのSlider | `ColorInput`。照明のCard（`setup.md` 15章）と共通 | 決めていない色は、デザインの色を出す |
| デザインの色に戻す | Button（3.1） | ここで決めた色と濃さをすべて外す。何も決めていなければ無効 |

- 変えるとすぐに配信へ映る。

### 4.2 登録した部品

登録した部品を、どのプロジェクトでも追加できる（配信用の部品詳細設計3.6。利用者の要望、2026-12-30）。1つにつき1行で、登録した順に並べる。

| 部分 | 部品 | 内容 |
|---|---|---|
| 名前 | 文 | 入りきらないときは末尾を省略し、Tooltipで全体を出す |
| 追加 | Button（3.1） | 登録したときの見た目と場所で追加し、選んだ状態にする。部品が16個あるときは押せない |
| 削除 | Button（3.1） | 確認してから登録を消す。配信画面に置いた部品は残る |

## 5. 文字列

| Key | 日本語 | 英語 |
|---|---|---|
| `nav.stream-screen` | 配信画面編集 | Stream screen |
| `tip.nav.stream-screen`（下書き、校正待ち） | 配信の映像に出すものの位置や大きさ、重なりを決めます | Arrange what is on the stream video: position, size, and stacking |
| `stream.editor.unavailable` | 配信画面の編集は使用できません。 | Editing the stream screen is not available. |
| `stream.editor.undo` | 元に戻す | Undo |
| `stream.editor.undo.tip` | 配置の変更を1つ前に戻します | Take back the last change to the layout |
| `stream.editor.redo` | やり直す | Redo |
| `stream.editor.redo.tip` | 元に戻した変更をやり直します | Make the change that was undone again |
| `frame.no-video` | 映像なし | No video |
| `frame.hide.tip` | 配信の映像から隠します。取り込みやトラッキングは続きます | Hide it from the stream video. Capture and tracking go on |
| `frame.show.tip` | 配信の映像に表示します | Show it on the stream video |

配信用の部品（下書き、校正待ち）：

| Key | 日本語 | 英語 |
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
