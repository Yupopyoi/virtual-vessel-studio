# 配信画面編集

## 1. 目的

配信の映像に平面で置くもの（ゲーム画面、サブモニター、アバターの枠、配信用の部品）を、大きなプレビューの上で並べる（方式設計11.16）。ナビゲーションの、ライブとセットアップの間に置く。組み立てるものが多く、設定の1ページには収まらないためである（利用者の決定、2026-12-30）。

## 2. 構成

```text
┌ 配信画面編集 ───────────────────────────────┐
│ ┌ 配信プレビュー（16:9） ─────┐ ┌ シーン ───┐ │
│ │  └ 配置編集（Overlay）      │ │ [1] [2]    │ │
│ │                             │ │ [追加]     │ │
│ │                             │ └────────────┘ │
│ │                             │ ▸ シーンの設定 │
│ └─────────────────────────────┘ 「雑談」の中身 │
│ fps、形式   [元に戻す][やり直す] 背景、部品    │
│ 操作の説明                       重なり順      │
│                                  全シーン共通  │
│                                  切り替えの演出│
└────────────────────────────────────────────────┘
```

| 部分 | 部品 | 内容 |
|---|---|---|
| 配信プレビュー | Preview（`components.md` 3.17）とMedia Frame（3.19） | 左の列の幅いっぱいに16:9で置く。操作はライブ画面の配置編集と同じ（UI基盤詳細設計9章） |
| 元に戻す、やり直す | Button（3.1）2つ | プレビューの下、数値と同じ行の右端。戻せる変更がないときは押せない。`Ctrl+Z`と`Ctrl+Y`でもできることをTooltipに示す |
| 操作の説明 | 文 | 「映像はドラッグで移動、角のドラッグで大きさを変えられます。右クリックでメニューを開きます。」（`live.hint`）。ここだけに出し、ライブ画面には出さない（利用者の要望、2026-12-31） |
| シーン | Card。`ScenesPanel` | 右の列の一番上。シーンを選ぶ、足す（6章）。下の背景、部品、重なり順は今のシーンのものなので、先に置く（利用者の要望、2026-12-31） |
| シーンの設定 | 開閉できるCard。`ScenesPanel.Settings` | 右の列、シーンの下。普段は閉じておく。シーンが2つ以上あるときだけ出す（6章） |
| 「（シーンの名前）」の中身 | アイコンと文と線の区切り。`SectionDivider` | 右の列。ここから重なり順までが、今のシーンのものであることを示す。シーンが2つ以上あるときだけ出す |
| 背景 | Card。`BackdropCard`（`setup.md` 20章） | 右の列、区切りの下。奥にあるものから、背景、部品、重なり順と並べる（利用者の要望、2026-12-31）。配信を見ながら背景を変える（利用者の要望、2026-12-30） |
| 配信用の部品 | Card。`StreamPartsCard` | 右の列、背景の下。部品の追加と、選んだ部品の設定（4章） |
| 重なり順 | Layer List（3.20）をCardに入れる | 右の列、配信用の部品の下。目のButtonで表示と非表示を切り替える。行の右クリックで、プレビューと同じメニューを開く。ライブ画面には置かず、ここだけに置く |
| 全シーン共通の設定 | アイコンと文と線の区切り。`SectionDivider` | 右の列、重なり順の下。ここから下はどのシーンでも同じであることを示す（利用者の要望、2026-12-31） |
| 切り替えの演出 | Card。`TransitionsCard` | 右の列の最後、全シーン共通の区切りの下。登録したものはすべてのシーンで使える。どれを使うかは、シーンの設定で選ぶ（6章）。シーンが入れ替わるときに出す画像や動画を登録し、直す（7章） |

- 中身の幅は最大1520px。右の列は幅320px。全体が880pxより狭いときは、右の列をプレビューの下へ回し、どちらも幅いっぱいに広げる。
- プレビューをできるだけ大きく出す（利用者の要望、2026-12-31）。上には何も置かず、下には1行の数値とButton、操作の説明だけを置き、ほかの設定は右の列に置く。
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
| 部品を新規登録 | 見出しと、Button（3.1）4つ | 時計、経過時間、テロップ、画像。押すと、その種類の名前（画像はファイル名）で登録し、すぐ配信の映像に出して、選んだ状態にする。32個出ているときは押せず、理由の一文を出す |
| 登録した部品 | 4.2 | 登録したものがあるときだけ出す。使い方の説明は、見出しの後のHelp Hint（3.28）に入れる（利用者の要望、2026-12-31） |
| 画像を登録できない、部品を出せないなどの理由 | Status Chip（3.13）のエラー | ボタンの下。次の操作がうまくいくまで出す |
| 名前 | Text Field（3.7） | 重なり順の一覧に出る。空なら種類の名前を出す |
| 表示する文字 | Text Field（3.7）、複数行 | テロップのみ。入力するそばから配信に映る。500文字まで |
| 文字の出し方 | Dropdown（3.6） | テロップのみ。「複数行ですべて表示」と「1行で流す」（配信用の部品詳細設計3.5） |
| 流れる速さ | Slider（3.8） | 1行で流すときだけ出す。20〜400 px/s、10刻み |
| デザイン | Dropdown（3.6） | その種類のデザインだけを並べる。画像にはない |
| 表示する時刻 | Dropdown（3.6） | 時計のみ。このPCの時刻（最初の設定）、日本標準時、世界標準時 |
| 曜日の書き方 | Dropdown（3.6） | 時計のみ。追加したときの値は、アプリの言語に合わせる |
| 色 | 4.1 | 画像にはない |
| 配信画面から外す | Button（3.1）、Delete | 確認せずに外す。登録は残り、一覧から同じ場所に戻せる。配置の「元に戻す」の記録は消える |

- Deleteキーは、文字を入力していなければ、この画面のどこにフォーカスがあっても効く（利用者の要望、2026-12-30）。ライブ画面では効かない。
- 名前から色までを変えると、登録した部品も変わる（4.2）。
- 名前から「配信画面から外す」までは、プレビューか重なり順の一覧で部品を選んでいるとき、または登録した部品の「設定」を押したときだけ出す。「設定」を押したときは、名前が列の一番上に来るまでスクロールする（利用者の要望、2026-12-31）。
- 置き場所、大きさ、重なり、表示と非表示は、ほかの映像と同じ操作で変える。部品は左右反転と切り抜きをしない。テロップは、左右の辺を引くと幅だけ、上下の辺を引くと高さと文字の大きさが変わる。角を引くと、形を保って全体の大きさが変わる。
- 部品はライブ画面の配置編集にも出る。追加と設定はこの画面だけで行う。

- 「画像」は、ファイルを選ぶ画面（PNG、JPEG）を開く。ファイルを複製している間は、次の画像を追加できない。

### 4.1 色

| 部分 | 部品 | 内容 |
|---|---|---|
| どの色か | Segmented（3.18）と、その横の色の見本（Color Picker、3.30） | 背景、文字、アクセント。下の操作は、選んだ色を変える。色の見本を押すと、色を選ぶパレットが開く（利用者の要望、2026-12-30） |
| 背景の濃さ | Slider（3.8） | 背景を選んでいるときだけ出す。0〜100% |
| カラーコード、色の指定、3つのSlider | `ColorInput`。照明のCard（`setup.md` 15章）と共通 | 決めていない色は、デザインの色を出す |
| デザインの色に戻す | Button（3.1） | ここで決めた色と濃さをすべて外す。何も決めていなければ無効 |

- 変えるとすぐに配信へ映る。

### 4.2 登録した部品

登録した部品は、どのプロジェクトでも配信画面に出して使える（配信用の部品詳細設計3.6。利用者の決定、2026-12-30）。登録した順に並べ、それぞれ名前の下にButtonを置く。

| 部分 | 部品 | 内容 |
|---|---|---|
| 名前 | 文 | 入りきらないときは末尾を省略し、Tooltipで全体を出す |
| 設定、閉じる | Button（3.1） | その部品を選んだ状態にし、設定（4章の表の名前から先）が見える所までスクロールする。もう一度押すと閉じる。目のButtonで隠している部品も開ける。配信画面に出していない部品では押せない。変えた結果を確かめられないためである（利用者の要望、2026-12-31） |
| 表示する、表示をやめる | Button（3.1） | 最後に置いた場所に出し、選んだ状態にする。32個出ているときは押せない。出ている間は「表示をやめる」になり、押すと配信画面から外す。登録は残る。同じ部品は1つだけ出せる（利用者の要望、2026-12-30） |
| 削除 | Button（3.1） | 確認してから登録を消す。配信画面からも消える |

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

シーン：

| Key | 日本語 | 英語 |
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

## 6. シーン

配信画面の組み立てを、シーンとして切り替える（方式設計11.18、Stage詳細設計7.7）。右の列の一番上のCard「シーン」に、シーンのButtonと「シーンを追加」を置く（`ScenesPanel`）。ほかは、その下のCard「シーンの設定」に置き、今のシーンのものを出す。

| 部分 | 部品 | 内容 |
|---|---|---|
| シーンのButton | Button（3.1）をシーンの数だけ（`SceneButtons`） | 押すと、演出（7章）を出して、配信の画面がそのシーンに変わる。印は、演出を待たずに、押したときに移る。今のシーンはPrimaryとし、チェックの印を付ける（色だけで示さない）。入りきらなければ折り返す |
| シーンを追加 | Button（3.1） | 今のシーンの写しを作り、そこへ移る。名前は「シーン 2」のように、使っていない番号を付ける。20個あるときは押せない |
| シーンの名前 | Text Field（3.7） | 今のシーンの名前。50文字まで。空なら「シーン 1」と出す |
| ショートカット | Button（3.1）。`ShortcutButton`（`setup.md` 14章） | このシーンに移るキー。幅はCardいっぱいとし、待っている間もキーを決めた後も変えない。押してからキーを押すと決まり、Deleteで外れ、Escでやめる。ほかのシーンが使っているキーは受け付けず、理由を下にStatus Chipで出す。ほかのアプリが使っているキーも、同じ場所で伝える |
| シーンの並び順：前へ、後ろへ | 小さい見出しとButton（3.1）2つ | 今のシーンの並び順を変える。端では押せない |
| このシーンになるときの演出 | Dropdown（3.6） | なし、フェード（最初の設定）、登録した演出から選ぶ（7章）。新しいシーンは、写したシーンの演出のまま始まる |
| 全部のシーンに使う | Button（3.1） | 今のシーンの演出を、すべてのシーンの演出にする。すでに同じなら押せない |
| シーンを削除 | Button（3.1）のDanger | 確認してから今のシーンを消し、隣のシーンに移る |

- 「シーンの設定」は、シーンが2つ以上あるときだけ出す。普段は閉じておき、「シーンを追加」を押すと、名前を付けられるように開く。
- 配置、部品、背景の変更は、今のシーンだけに入る。部品の名前や色などは、登録した部品のものなので、すべてのシーンで変わる。
- シーンを移ると、配置の「元に戻す」の記録は消える。
- ライブ画面にも、シーンが2つ以上あるときだけ、シーンのButtonを出す（`live.md` 2章）。

## 7. 切り替えの演出

シーンが入れ替わるときに画面をおおう画像や動画を登録し、直す（方式設計11.18、Stage詳細設計7.8）。どの演出を使うかは、シーンごとに選ぶ（6章）。全体の「いつもの演出」を決めてシーンごとに変える形は、分かりにくいためやめた（利用者の指摘、2026-12-31）。

| 部分 | 部品 | 内容 |
|---|---|---|
| 画像・動画を登録 | Button（3.1） | ファイルを選んで登録する。登録中は押せず、時間がかかることを一文で出す |
| 登録の結果 | Status Chip（3.13） | 使えなかった理由か、音を使えないこと。次の操作まで出す |
| 登録した演出 | Dropdown（3.6） | 登録したものがあるときだけ、ここから下を出す。選んだものを下で直す |
| 名前 | Text Field（3.7） | 50文字まで。空なら「画像」「動画」と出す |
| 出しておく長さ | Slider（3.8） | 画像だけ。0.5〜5秒 |
| シーンが入れ替わる時刻 | Slider（3.8） | 動画だけ。0秒から動画の長さまで |
| 音量 | Slider（3.8） | 音のある動画だけ。dBで示す |
| 試す | Button（3.1） | シーンを変えずに演出だけを出す。配信と録画にも映る |
| 登録を削除 | Button（3.1） | 確認してから消す |

| キー | 日本語 | English |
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
