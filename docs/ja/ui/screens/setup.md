# セットアップ画面

## 1. 目的

配信の前に、使う機器や設定を整える画面。使っているソフトウェアのクレジットも、ここで見られる。

クイック設定のCard（16章）、映像の取り込み（Capture）のCard、音声のCard（11章）、声の変換のCard（13章、設計中）、トラッキングのCard、アバターのCard、アバター登録のCard（5.5）、デスクトップマスコットのCard（デスクトップマスコット詳細設計）、おまかせモーションのCard（17章）、表情の調整のCard（9章）、描画のCard（18章）、録画のCard（10章）、アプリの設定のCard（UI基盤詳細設計7.7）、クレジットのCard 2枚（8章）、Danger ZoneのCard（19章）を置く。ほかの設定は、それぞれの機能を作るときに加える。

- 画面の名前（ナビゲーションと見出し）は「設定」（英語 Settings）とする。機器の準備だけでなく、アプリの設定やクレジットも置くためである。
- 画面の識別子（`setup`）、文字列のKey（`nav.setup`、`setup.*`）、文書の中の呼び方（セットアップ画面）は変えない。識別子は`ui-settings.json`の`lastScreen`に保存されているため、変えると前回の画面に戻れなくなる。

## 2. 構成

Cardを主題ごとのページに分け、画面の上のTab（`components.md` 3.8）で切り替える。Cardが増えて主題が見つけにくくなったため、1列に並べるのをやめた（利用者の決定、2026-10-31）。

| ページ | Key | Card |
|---|---|---|
| クイック設定 | `setup.page.quick` | 配信を始める手順：アバター、動かし方、ゲーム画面、マイク、配信、動作の軽さと、すべての準備ができているか（16章。アバターもトラッキングも使えないときは、最初の2枚のCardの代わりに「アバターとトラッキングは使用できません。」の一文） |
| 映像 | `setup.page.video` | 映像の取り込み（ゲーム画面、サブモニター） |
| 音声 | `setup.page.audio` | 音声（11章。音声を使えないときは「音声は使えません。」の一文）、BGM、効果音（14章）、声の変換（13章） |
| アバター | `setup.page.avatar` | 自分の3つのTab（下） |
| ステージ | `setup.page.stage` | 照明（15章。Stageを使えないときは一文`setup.lighting.unavailable`「照明は使用できません。」/ "Lighting is not available."（下書き））。アバターのページから移した（利用者の要望、2026-12-29）。背景は配信画面編集で変える（20章） |
| 配信・録画 | `setup.page.output` | 描画（18章）、録画（10章。録画を使えないときは「録画は使えません。」の一文）、配信（12章） |
| アプリ | `setup.page.app` | アプリの設定、クレジットとライセンス（8章）、Danger Zone（19章） |

アバターのページは1つの主題に収まらなくなったため、画面のTabの下に自分のTabを持ち（利用者の要望、2026-12-26）、それぞれをほかのページと同じく1ページとする。

| Tab | Key | Card |
|---|---|---|
| アバター登録 | `setup.page.avatar.registration` | アバター登録（5.5） |
| アバター設定 | `setup.page.avatar.settings` | アバター（5章）、トラッキング（4章）、表情の調整（9章。アバターを使えるときだけ） |
| デスクトップマスコット | `setup.page.mascot` | デスクトップマスコット（デスクトップマスコット詳細設計。アバターのTabから移した。利用者の要望、2026-12-27）。出せないPCと、アバターを使えないときは、一文`setup.mascot.unavailable`「デスクトップマスコットは使用できません。」/ "The desktop mascot is not available."（下書き）。マスコットのCardには、トラッキングのCardと同じ「アバターの動かし方」（トラッキング／おまかせ、4章）の行も置く。マスコットはカメラなしで動かすことが多いため（利用者の要望、2026-12-30）。どちらで選んでも同じ設定が変わる。続けて、おまかせモーション（17章。使えないときは「おまかせモーションは使用できません。」の一文） |

Tabは、登録してから設定するため「アバター登録」を先頭に、続けて「アバター設定」（以前の「アバター」）を置く。おまかせモーションは自分のTabをやめ、デスクトップマスコットのTabに入れた（利用者の要望、2026-12-29）。

- 最後に開いたページを`ui-settings.json`の`lastSetupPage`に保存し、次はそのページを開く（UI基盤詳細設計8.1）。値は`quick`、`video`、`audio`、`stage`、`output`、`app`と、アバターのページではそのTabの`avatar-registration`、`avatar`（アバター設定）、`mascot`。知らない値のときと、何も保存していないときは、先頭のページを開く。先頭はクイック設定で、クイック設定ができる前に保存した値（`video`など）は、そのままそのページを開く（2026-12-26）。おまかせモーションがページやTabだったときに保存した`motions`は、デスクトップマスコットのTabを開く（2026-12-29）。アバターのページを、保存したTabなしで開くと、先頭の「アバター登録」を開く。
- 各ページの上に、そのページのCardへのリンク（Page Index、`components.md` 3.29）を置く（利用者の要望、2026-11-22）。アバターのページでは、それぞれのTabに置く。
- ページはすべて作っておき、開いているページだけを表示する。ページを切り替えても、Cardの状態は失われない。
- トラッキング用カメラは、取り込みのCardを持たない。トラッキングのCardで選ぶ。
- Cardは基本的に折りたたまない。ページに分けたことで、閉じて画面を短くする必要がなくなった。あまり使わない設定のCard（細かい設定など）は、どのページでも、折りたためるCard（`components.md` 3.10）にして閉じて始めてよい（利用者の決定、2026-11-03）。例外として、BGMと効果音のCard（14章）は、よく使うが一覧が長くなるため、開いて始まる折りたためるCardにする（利用者の決定、2026-11-20）。おまかせモーションの一覧（17章）は1つの折りたためるCardにして閉じて始め、アバターの利用条件（5章）は折りたためるCardにして開いて始める（利用者の決定、2026-12-26）。
- 状態（Status Indicator）は、Cardのタイトル部分の右端に置く。問題の説明は本文の先頭に置く。
- 設定の説明は、行の下に書かず、設定名の後のHelp Hint（`components.md` 3.28）に置く。初回の案内を作らないため、設定の説明はここで行う（決定記録`setup-guidance.md`）。行の下には、状況で出る注意（「rtmp:// は暗号化されません」「このPCのGPUはAV1に対応していない」など）だけを置く。表の列は、見出しの後に置く。文はstring table（`.help`で終わるキー）にあり、日本語は利用者が校正した（2026-11-22）。

## 3. 映像の取り込みのCard

Capture Sourceごとに1枚。`ICaptureDeviceSource`（Capture）を直接表示する。

| 行 | 部品 | 内容 |
|---|---|---|
| 状態 | Status Indicator（`components.md` 3.13） | 状態と、問題があればその説明（6章） |
| 映像 | 画像（256×144、16:9に収める） | 取り込んだ映像を小さく表示し、選んだ機器が合っているか確かめられるようにする。映像がないときは「映像なし」 |
| 取り込む | Toggle | オンで開始、オフで停止。開始していたかは保存し、次の起動で戻す |
| 入力元（ゲーム画面のみ） | Dropdown（キャプチャーボード、このPCのウィンドウ） | ゲーム画面を何から取り込むか（Capture詳細設計8.6）。「このPCのウィンドウ」では、「機器」にこのPCで開いているウィンドウを、プログラムごとに1つ（いちばん大きいもの）並べる。選んでいる機器があれば、その種類を示す。種類を変えると、ほかの種類の機器の選択を外す。 |
| 機器 | Dropdownと、その横にButton（Secondary）「探し直す」（`DeviceRow`） | 見つかった機器。ゲーム画面は先頭に「カメラを選択」（ウィンドウでは「ゲームのウィンドウを選択」）、サブモニターは先頭に「自動（メイン以外のモニター）」。ウィンドウは「タイトル (プログラム名)」と表示する。見つからないときは「機器が見つかりません」（ウィンドウでは「ウィンドウが見つかりません」）。「探し直す」で機器の一覧を取り直す。機器を選ぶ場所で探し直せるよう、行を分けない（利用者の要望、2026-12-29） |
| 音声（ゲーム画面のみ） | Dropdown | ゲームの音を取り込む音声の機器（`GameAudioRow`）。音声のCard（11章）の「ゲームの音声」のデバイスと同じ設定で、どちらから変えてもよい。映像の機器を選ぶと、名前が一致する音声の機器を自動で選ぶ。ウィンドウを選ぶと、それまでの音声の機器に関わらず、そのゲームの音だけ（「game.exe の音」、Audio詳細設計8.7）を選び、ウィンドウを選んでいる間は一覧にもそれを出す。モニターへは送らない。ゲームの音はPCから直接聞こえているので、送ると二重に聞こえる。キャプチャーボードに戻すと、モニターへ送る。音声がないときは行を置かない |
| 左右反転 | Toggle | 映像の向きを直す |
| 上下反転 | Toggle | 映像の向きを直す |
| マウスカーソルを表示（サブモニターのみ） | Toggle | 既定はオン |
| 実際の映像 | 説明文（等幅、Text 2） | 解像度とフレームレート（例：`1920×1080 · 59.9 fps`）。取り込んでいないときは「—」 |

- 設定の変更はすぐに反映し、保存する（Capture詳細設計10章）。
- 取り込むToggleは状態に合わせる。機器がなくて待っている間（`Unavailable`）もオンのまま。

## 4. トラッキングのCard

`ITrackingSource`（Tracking）とトラッキング用カメラ（Captureの`camera`）を直接表示する（Tracking詳細設計5.4、11章）。

| 行 | 部品 | 内容 |
|---|---|---|
| 状態 | Status Indicator | 状態と、問題があればその説明（4.1） |
| 映像 | 画像（256×144、16:9に収める）と、その上の点と骨 | カメラの映像に、取れている体の点と骨、手の点と指を重ねる。点は`Primary`、骨は`Accent Line`、それぞれ`On Accent`の縁取りを付け、明るい映像の上でも暗い映像の上でも見えるようにする。約33msごとに描き直す。配信には出さない |
| 検出 | 説明文（Text 2） | 部位ごとに印と言葉：「顔 ✓　体 ✓　左手 –　右手 ✓」。✓は取れている、–は見失った、×は無効。色だけで伝えない。止まっているときは表示しない |
| 負荷 | 説明文（等幅、Text 2） | 1秒ごと：「アプリ 60 fps · トラッキング 30 回/秒 · CPU 12% · GPU 8% · アバターの揺れ 0.4 mm」。CPUはこのアプリが全コアのうち使った割合、GPUは1Frameのうちこのアプリの描画にGPUを使った時間の割合（UnityのFrameTimingManager。分からない環境では「—」）。システム全体のGPU使用率はUnityから読めないため出さない。揺れは直近1秒でアバターの最も揺れた部位（アバターがないときは「—」。アバター詳細設計11）で、利用者が止まっているときにアバターがどれだけ揺れるかを確かめるためのもの。部位ごとの値は診断画面に出す |
| アバターの動かし方 | Segmented（トラッキング、おまかせ） | アバターを何で動かすか（Avatar詳細設計7.12）。「おまかせ」では、取り込んだモーション（17章）でアバターが動き、カメラとトラッキングは止まる。「トラッキングする」をオンにすると「トラッキング」に戻る。アバターを使えるときだけ出す |
| トラッキングする | Toggle | オンで開始（カメラも開く）、オフで停止。開始していたかは保存し、次の起動で戻す |
| 鏡写しにする | Toggle | 既定はオン。カメラの映像と点を左右反転して、鏡のように見せる。アバターも同じ設定に従う（Tracking詳細設計10章） |
| 動かす範囲 | Segmented（顔と胴体、上半身、全身（準備中）） | 既定は上半身。「顔と胴体」では、腕と手は動かず下ろしたままになり、「使う部分」の「手」はオフの無効になる（選択は残る。利用者の要望、2026-12-31）。全身はまだ選べないが、今後対応することが分かるよう、無効の色で表示する（Tracking詳細設計6.5、`components.md` 3.18）。英語：Face and torso、Upper body、Full body (soon) |
| 使う部分 | Toggle「顔」「体」「手」を縦に並べる | 既定はすべてオン。切った部分は推論しないため負荷が下がり、その部分は動かない（Tracking詳細設計6.5）。「手」は両手と指をまとめて切り替える。どの言語でも行のControl（最大260px）に収まるよう、縦に並べる。変えるとすぐに反映し、保存する |
| 体の動き | Segmented（3D、2D） | 既定は3D。2Dでは、体の奥行きを使わず、正面から見た動きだけでアバターを動かす（Tracking詳細設計8.6）。変えるとすぐに反映し、保存する |
| 動きの速さ | Slider（1〜10、1刻み） | 平滑化の段階（Tracking詳細設計8.2）。既定は5（2026-10-24に段階を2つ、さらに4つずらし、遅れ300ms程度までの安定な段階を5とした）。変えるとすぐに反映し、保存する |
| 体の検出 | Segmented（軽量、標準） | Poseのモデル（Tracking詳細設計10章）。既定は標準。トラッキング中に変えると、新しいモデルで開始し直す。保存する。Heavy（「高精度」）は出さない。利用者のカメラでは標準より悪くなった（2026-10-26） |
| カメラ | Dropdownと、その横にButton（Secondary）「探し直す」（`DeviceRow`） | 見つかった機器。先頭に「カメラを選択」。選ぶまでカメラは開かない。「探し直す」で機器の一覧を取り直す。取り込みのCardと同じく、行を分けない |

### 4.1 トラッキングの状態の表示

| 状態 | Chip | 文字 |
|---|---|---|
| 停止中 | Idle | 停止中 |
| 準備中 | Idle | 準備中 |
| トラッキング中 | Success | トラッキング中 |
| 人が映っていない | Warning | 人が映っていません。説明：「カメラの前に座り、顔と上半身がカメラに映るようにしてください。」 |
| カメラを選ぶ必要がある | Warning | カメラを待っています。説明：「「カメラ」でトラッキングに使うWebカメラを選択してください。」 |
| カメラが見つからない | Warning | カメラを待っています。説明：「カメラが見つかりません。カメラをつなぐと自動で探し直します。」 |
| ゲーム画面と同じカメラ | Error | トラッキングできません。説明：「このカメラはゲーム画面の取り込みで使っています。別のカメラを選択してください。」 |
| 失敗 | Error | トラッキングできません。説明：「カメラを開けないか、トラッキングを始められませんでした。ほかのアプリがカメラを使っていないか確認してください。」 |

- MediaPipeのPluginがない等の開発者向けの問題は、利用者には「失敗」として表示する。
- ToggleはカメラやMediaPipeを待っている間もオンのまま。

## 5. アバターのCard

`IAvatarService`（Avatar）を直接表示する（Avatar詳細設計5.1、6.2、6.4）。登録と登録の解除は、使っているアバターと分けて、登録のTab（5.5）で行う（利用者の要望、2026-12-26）。

| 行 | 部品 | 内容 |
|---|---|---|
| 状態 | Status Indicator | 状態と、問題があればその説明（5.1） |
| 画像 | 画像（96×96、正方形に収める） | 使うアバターのモデルに入っている画像。なければ「画像なし」 |
| 使うアバター | Dropdown | 先頭に「なし」、続けて登録したアバターの名前。読み込めないアバターは「読み込めないアバター」。選ぶとすぐ読み込んで差し替える |
| 形式 | 説明文（Text 2） | 「VRM 1.0」。VRM 0.xは「VRM 0.x（読み込むときに1.0へ変換）」。unitypackageから登録したアバターは「unitypackage」。MMDのモデル（zip）は「PMX 2.0」等。なければ「—」 |
| 衣装 | 行「衣装」（Help Hint）とButton「衣装を追加」、衣装ごとの行 | unitypackageから登録したアバターだけに出す（5.3） |
| 体の動き | 見出し「体の動き」（Help Hint）、Slider「呼吸」「重心の移動」「腰の追従」（0〜200%、10ごと、既定100%。それぞれHelp Hint） | どのアバターにも出す。立っているときの小さな動き（Avatar詳細設計7.9）の大きさを、動きごとに変える（利用者の決定、2026-12-08）。0%でその動きが止まる。動かすとすぐ効き、アバターのavatar-profile.jsonに保存する。「詳細設定」の最初に置く |
| 揺れもの | 見出し「揺れもの」（Help Hint）、Slider「柔らかさ」「重さ」（-100〜+100、10ごと、真ん中が作者の設定のまま） | 使っているアバターに揺れものがあるときだけ出す（VRMとunitypackageの両方）。動かすとすぐ効き、アバターのavatar-profile.jsonに保存する（VRChat向けアバターの取り込み詳細設計6.11）。柔らかさは、右ほど揺れやすく長く続き、左ほど硬くすぐ戻る。重さは、右ほど下へ垂れる（利用者の決定、2026-11-29）。その下に、アバターに部位が2つ以上あるとき：Select「部位」（Help Hint。部位はボーンの名前で、翻訳しない。胸の部位だけは名前を出さず「その他」として最後に並べる隠し機能。「その他」の柔らかさは右ほど大きく揺れ、ばねのように揺れ返してから止まる。VRChat向けアバターの取り込み詳細設計6.11）、その部位のSlider「柔らかさ」「重さ」（全体に足す）、Button「部位ごとの変更を戻す」（その部位に変更があるときだけ押せる）。1部位ずつにして、部位の多いモデルでもカードを短くする（利用者の決定、2026-12-06） |
| 表情 | 見出し「表情」（Help Hint）、行ごとにDropdown「喜び」「怒り」「悲しみ」「驚き」 | unitypackageから登録したアバターで、顔の形を動かすアニメーションがあるときだけ出す。選択肢は先頭に「使わない」、続けてアニメーションの名前（作者が付けたまま。訳さない）。最初は名前から推したもの。選ぶとすぐ効き、アバターのavatar-profile.jsonに保存する |
| 見た目 | 見出し「見た目」（Help Hint）、Dropdown「マテリアル」「シェーダー」、Slider「影の強さ」「輪郭線の太さ」「リムライト」（0〜100%、5ごと）、Button「自動に戻す」 | unitypackageから登録したアバターだけに出す。マテリアルの名前は作者のまま（訳さない）。シェーダーは、トゥーン（lilToon）、写実的（Lit）、軽い陰影（Simple Lit）、影なし（Unlit）。画像と色はどれでも引き継ぐ。3つのSliderはトゥーンのときだけ出す。「自動に戻す」は、そのマテリアルを変えたときだけ押せる。変えるとすぐ効き、アバターのavatar-profile.jsonに保存する（VRChat向けアバターの取り込み詳細設計7）。色の変更は後の版 |
| 表示するもの | 見出し「表示するもの」（Help Hint）、メッシュごとに名前とSwitch | unitypackageから登録したアバターだけに出す。名前は作者のまま。最初はプレハブのとおりで、プレハブが隠しているものも出せる。変えるとすぐ効き、保存する |
| 利用条件（モデルの作者による） | 折りたためるCard（開いて始める。利用者の決定、2026-12-26）の中に、名前と値の行の並び（値はText 2） | モデル名、作者、アバターとして使える人、商用利用、過度な暴力表現、過度な性的表現、政治・宗教での利用、反社会的・憎悪表現、クレジット表記、再配布、改変、（VRM 0.xのみ）ライセンス名、ライセンスのURL、その他の条件のURL。ファイルに書かれていない条件は「記載なし」。`https`のURLだけ横に「開く」ボタンを置き、押したときだけブラウザで開く |

体の動き、揺れもの、表情、見た目、表示するものは、アバターのCardの中の折りたためるCard「詳細設定」に入れ、最初は閉じておく（利用者の決定、2026-12-01）。体の動きはどのアバターにもあるため、アバターを使っている間は「詳細設定」を必ず出し、使っていないときは出さない（2026-12-08）。

- アバターの選択、登録、登録の解除は、このCard、登録のCard（5.5）、クイック設定（16章）を通して1つずつ行い、その間は選択とボタンを無効にする。
- 登録の失敗（VRMではない、大きすぎる、骨が足りない、読み込めない、登録済み、保存できない）は、失敗の通知（`components.md`のNotice）で5.1の説明を出す。
- 作者の書いた文は、そのまま文字として表示する（Rich Textとして解釈しない）。

### 5.1 アバターの状態の表示

| 状態 | Chip | 文字 |
|---|---|---|
| 未選択 | Idle | 未選択 |
| 読み込み中 | Idle | 読み込み中 |
| 表示中 | Success | 表示中。差し替えに失敗したときは、その説明を添える |
| 読み込めない | Error | 読み込めません。説明は問題による：「人型のボーンが足りないため、このモデルは使えません。」「アバターを読み込めませんでした。ファイルが壊れていないか確かめてください。」「保存できませんでした。保存先の空き容量を確かめてください。」 |

登録のときの問題の説明：

| 問題 | 説明 |
|---|---|
| 読めない種類 | 登録できないファイルです。拡張子が .vrm、.unitypackage、.zip のいずれかのファイルを選んでください。 |
| 大きすぎる | ファイルの大きさが上限を超えています。VRM は 1 GB まで、unitypackage と zip は 2 GB までのファイルを選択してください。 |
| 登録済み | このモデルはすでに登録されています。 |
| 読めないパッケージ | ファイルの読み込みに失敗しました。unitypackage または zip が壊れていないかを確認してください。 |
| アバターがない | このファイルには、使用可能なアバターが含まれていません。 |
| 人型でない | 人型のボーンの設定がないため、このアバターは使用できません。 |

### 5.2 登録の確認のダイアログ

- タイトル「このアバターを登録しますか？」、実行ボタン「登録する」（Primary）。
- 本文は「作者が決めた利用条件を確かめてから登録してください。」。アバターとして使える人が「誰でも」でないときは「このモデルは、誰でもアバターとして使ってよい設定ではありません。使ってよいか、利用条件を確かめてください。」とする。
- 本文の下に、5章の利用条件の行を表示する（見るだけ。「開く」ボタンは置かず、Tabはボタンの間だけを移る）。長いときは、その部分だけをScrollする（高さ280pxまで）。
- unitypackage（2026-12-02）：ファイルに利用条件がないため、本文は「このアバターには、利用条件がファイルに書かれていません。このアバターの利用規約を必ず確かめてください。」とする。本文の下には、利用条件の行の代わりに、「このアバターで使えるもの」の見出しと、「使えるもの」「現段階では使用できないもの」の行（数つき。VRChat向けアバターの取り込み詳細設計11の報告）を出す。利用規約らしいファイル（名前に利用規約、terms、readme等を含む文書）がパッケージにあれば、その名前を出して確かめるよう促す。高さ320pxまでScrollする。
- MMDのモデル（zip、2026-12-05）：PMXにも利用条件がないため、unitypackageと同じ本文、「このアバターで使えるもの」の行（MMDモデルの取り込みの詳細設計6.9の報告）、zipの中の利用規約らしいファイルの名前を出す。
- パッケージに使えるアバターが2体以上あるとき（PC用とQuest用等）は、その前に「どのアバターを登録しますか？」のダイアログを出す。本文「このパッケージには、アバターが {count} 体入っています。Quest 用などの軽い版は、下に並んでいます。」、Dropdownでアバターの名前（作者のまま）を選び、実行ボタンは「選ぶ」。最初は完全版の1体目を選んでおく。選んだアバターはProfileに残し、次から同じものを読み込む。

### 5.3 衣装の欄

別売り衣装の詳細設計（`avatar-outfits.md`）の画面。文章は利用者の校正済み（2026-12-04）。

- 「衣装を追加」は、unitypackageだけを選べるファイルの画面を開く。パッケージに衣装が2つ以上あるときは「どの衣装を追加しますか？」を出し、Dropdownで選ぶ。名前は作者のプレハブの名前に、置かれたFolderを括弧で添える（PC用とQuest用等、同じ名前が多いため）。本文は「このファイルには衣装が {count} 着あります。」。アバターに合うものを先に並べ、最初はその1つ目を選んでおく。
- その後の確認は、アバターの登録（5.2のunitypackage）と同じ：利用規約の注意と、「使えるもの」「現段階では使用できないもの」の行。実行ボタンは「追加」。
- パッケージを読む数秒の間は、見出しの行の下にChip（Idle「衣装を読み込んでいます」）を出す。何も出ないと、押せていないように見えたため（利用者の指摘、2026-12-04）。
- 衣装ごとの行：名前（作者のまま）、着られなかったときはChip（Error「着せられませんでした」）、ファイルがないときはChip（Warning「衣装のファイルが見つかりません」）、Switch「着る」、Button（Danger）「削除」。ファイルがない衣装は着られないので、Switchを出さない。着たばかりで、アバターの読み直しが終わっていない衣装は、Chip（Idle「読み込み中」）とする。失敗と見分けるため（利用者の指摘、2026-12-04）。
- 衣装は複数を同時に着られる。髪型やしっぽ等の小物も衣装として追加されるため、1着に絞ると組み合わせられない。服を2着着ると重なるので、そのことをヘルプに書く（利用者の決定、2026-12-04）。
- 衣装が体の形を変えるときは、衣装の行の下に、形ごとに「体を隠す（形の名前）」または「体の形を合わせる（形の名前）」とSwitchを1行ずつ出す。形の名前は作者のまま。
- 削除はDangerの確認（「「{name}」のアプリ内へのコピーを削除します。元のファイルは残ります」）を経てから行う。
- 着る、脱ぐ、体の形の切り替えはアバターを読み直すので、その間は欄の操作をすべて無効にする。失敗は失敗の通知で出す。

### 5.4 モーションの欄

おまかせモーションのCardへ移した（17章、2026-12-26。そのCardは今はデスクトップマスコットのTabにある）。モーションはアバターではなくアプリ全体のもので、一度に多く追加されるため。

### 5.5 アバター登録のCard

アバターのページのTab「アバター登録」（`setup.page.avatar.registration`）に、使っているアバターと分けて置く（利用者の要望、2026-12-26）。Cardは「アバター登録」。新しい文章は下書きで、利用者の校正を待っている。

| 行 | 部品 | 内容 |
|---|---|---|
| 登録 | Button（Primary）「アバターを登録…」、Button（Secondary）「サンプルのアバターを使う」 | 「アバターを登録…」は、ファイルを選ぶ画面（VRMのファイル、3Dアバターのunitypackage、MMDのモデルのzip。種類の名前は「VRM・3Dアバター（unitypackage）・MMD（zip）」。MMDは2026-12-05に追加。画面には、ほかのアプリの名前（VRChat）を出さない。利用者の決定、2026-11-29）を開き、確認のダイアログ（5.2）の後に登録する。「サンプルのアバターを使う」は、アプリに付属のサンプル（`Samples\otoha-chan.vrm`。Editorでは`tests/samples/`）を、ファイルを選ばずに同じ確認の後で登録する。サンプルがないときは出さない（利用者の決定、2026-11-22。決定記録`setup-guidance.md`）。2つのボタンは縦に並べる。横に並べると操作部品の260pxからはみ出したため（利用者の指摘、2026-11-22）。下に間（L）を空けて一覧と分ける（利用者の決定、2026-11-29） |
| 登録済みのアバター | 行「登録済みのアバター」（Help Hint）、続けて登録したアバターごとの行 | 各行に、名前（読み込めないアバターは「読み込めないアバター」）、使っているアバターにはChip（Success「使用中」）、形式（Text 2。アバターのCardと同じ。分からないときは出さない）、Button（Secondary）「利用条件」（モデルを読めたときだけ）、Button（Danger）「登録を解除」（ツールチップは以前の行の説明）。どれでも解除でき、使っているアバターも解除でき、そのときは画面から消える。1つもないときは「登録されているアバターはありません」 |

- 登録の解除の前に、Dangerの確認のダイアログ（「このアプリにコピーしたモデルを削除します。元のファイルは残ります。」）で確かめる。本文の下に、アバターのサムネイル（あれば）と名前を1行に並べる（利用者の指摘、2026-11-29）。
- 「利用条件」は、アバターを選ばずにその利用条件を見せる（利用者の要望、2026-12-27）。ダイアログで、タイトルは「利用条件（モデルの作者による）」、本文は「このアバターのモデルに書かれている利用条件です。」、アバターのCardと同じ行の並び、ボタンは「閉じる」1つ（お知らせの形、`components.md` 3.11）。ダイアログの中ではフォーカスがボタンに留まるため、URLは「開く」を付けず文字で出す（登録の前の確認と同じ）。
- 解除してもまだ一覧にあるときは、失敗の通知「保存できませんでした。保存先の空き容量を確かめてください。」を出す。
- 登録の失敗と確認は、これまでと同じ（5.1、5.2）。

新しい文字列（下書き）：

| Key | 日本語 | 英語 |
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

## 6. 取り込みの状態の表示

形・色・文字を必ず組み合わせる（`design-system.md` 3.4）。

| 状態 | Chip | 文字 |
|---|---|---|
| 停止中 | Idle | 停止中 |
| 機器を選ぶ必要がある | Warning | 停止中。説明：「機器でキャプチャーボードを選んでください。Webカメラで顔が映らないよう、カメラは自動では開きません。」 |
| ウィンドウを選ぶ必要がある | Warning | 停止中。説明：「「機器」でゲームのウィンドウを選択してください。」 |
| 開始中 | Idle | 開始中 |
| 映像を待っている | Idle | 映像を待っています |
| 信号がない | Warning | 映像を待っています。説明：「映像が届いていません。ゲーム機の電源とケーブル接続を確認してください。」 |
| 取り込み中 | Success | 取り込み中 |
| 機器が見つからない | Warning | 機器が見つかりません（探し続けています）。説明：「機器をつなぐと自動で探し直します。」 |
| ウィンドウが見つからない | Warning | 機器が見つかりません（探し続けています）。説明：「ゲームを起動すると自動で探し直します。最小化しているウィンドウは見つかりません。」ゲームを閉じたときもこれになり、ゲームを起動し直すと自動で取り込みを始める |
| トラッキングと同じカメラ | Error | 取り込めませんでした。説明：「同じカメラをトラッキングで使っています。別の機器を選んでください。」 |
| 失敗 | Error | 取り込めませんでした。説明：「ほかのアプリが機器を使っている可能性があります。」 |

- Pluginがない（`PluginMissing`）は、利用者には「失敗」として表示する（Capture詳細設計6.2）。

## 7. 文字列

Keyは、クイック設定にだけあるものが`setup.quick.*`（クイック設定のほかの行は、それぞれのCardのKeyを使う）、取り込みのCardが`setup.capture.*`、トラッキングのCardが`setup.tracking.*`、アバターのCardとアバター登録のCardが`setup.avatar.*`（自分のTabへ移ったモーションは`setup.avatar.motions.*`と`setup.motions.*`）、表情の調整のCardが`setup.face.*`、クレジットのCardが`setup.credits.*`とする。文言は3〜6章、8章、9章の表のとおり（英語は同じ意味で書く）。

## 8. クレジットとライセンスのCard

アプリに同梱したSBOM（`sbom/virtual-vessel-studio.cdx.json`）から、使っているソフトウェアと素材を並べる。ライセンスの全文は、アプリに同梱したファイルから読んで表示する（開発ワークフロー18.1.2）。

Cardは2枚に分け、アプリの設定のページの最後に、次の順で置く。Voice Labの学習の環境はPythonのPackageだけで数十あり、1枚にするとアプリ本体の部品が埋もれるためである。

どちらも折りたためるCard（`components.md` 3.10）にして、閉じて始める。読む人は少なく、開いたままだと長い一覧がページの大半を占めるためである（利用者の決定、2026-11-13）。SBOMを読めないときは、問題が見えるよう、折りたたまないCardにする。

| Card | タイトル | 並べる部品 |
|---|---|---|
| アプリ本体 | 「クレジットとライセンス：アプリ本体」 | 先頭にアプリ自身。続けて、配布物に含まれる部品（`required`）をSBOMの順に並べる |
| Voice LabのPython環境 | 「クレジットとライセンス：Voice Lab の Python 環境」 | 配布物には含めず、Voice Labの学習の環境を用意するときに利用者のPCへ入れる部品（`optional`）を、SBOMの順に並べる。SBOMでは、Python、RVC、その事前学習モデル、VoxCPM、そのモデル、PyTorch、uvのように主なものを先に置き、残りのPackageを名前の順に続ける（開発ワークフロー18.1.2）。SBOMに`optional`の部品がないときは、このCardを出さない |

| 行 | 部品 | 内容 |
|---|---|---|
| 説明 | 説明文（Text 2） | アプリ本体：「Virtual Vessel Studio は、次のソフトウェアと素材を使っています。ライセンスの全文があるものは「全文を見る」から確認可能です。」 Voice LabのPython環境：「Voice Lab で声を作るための学習の環境を用意するとき、次のソフトウェアとモデルをこのPCに入れます。アプリには含まれていないため、ライセンスの全文はそれぞれの提供元が公開しています。」 |
| 部品ごとの行 | Setting Rowと同じ見た目 | 左に名前、その下に「版 · 提供元 · ライセンス」（SBOMにあるものだけ、Caption、Text 3）。組み込まれた部品は親の下に余白L（24px）だけ字下げする。開発にだけ使う部品（`excluded`）は、どちらのCardにも出さない |
| 全文 | Button（Secondary）「全文を見る」／「全文を閉じる」 | SBOMがライセンスのファイルを挙げている部品だけに置く。押すと行の下に全文を開く。ファイルが複数あるときは、ファイル名（等幅）を見出しにして順に並べる |
| 全文の欄 | Scrollする欄（高さ320pxまで、背景Surface 3、Radius S） | 全文（Caption、Text 2）。長い通知文でも画面が伸びないよう、欄の中だけをScrollする |

- 名前、版、ライセンス名、全文は、ファイルに書かれたとおりに文字として表示する（Rich Textとして解釈しない）。言語で変えない。
- Markdownのファイル（`.md`）は、記号をそのまま出さず、見出し、段落、項目、表の行に分けて表示する。リンクは文字とアドレスにする（利用者の確認、2026-11-15。`MarkdownText`）。それ以外のファイルは、行のとおりに表示する。
- SBOMは画面を作るときに読む。全文は、初めて開いたときに読む。
- SBOMを読めないときは、アプリ本体のCardだけを置き、行の代わりに「クレジットを読み込めませんでした。アプリの再起動を試してください。」を出す。ファイルがないときは、その欄に「ライセンスの全文が見つかりません。」を出す。開発者向けには、ファイルのパスと理由をLogに書く。
- ファイルを読む場所：ビルドしたアプリでは実行ファイルのフォルダー（`licenses/`等）。Editorでは、`tools/release/license-files.json`がそれぞれのファイルの元として挙げる、リポジトリの中のファイル。
- SBOMに書かれたパスは、そのフォルダーの中だけを読む（`..`、絶対パス、`\`を含むものは読まない）。SBOMはアプリと一緒に配布するファイルで、信頼の境界は越えないが、書き換えられても画面がほかのファイルを読まないようにする。

## 9. 表情と指の調整のCard

利用者の顔の動きが、アバターの表情へどれだけ強く出るかを、アバターを見ながら部位ごとに合わせる（Avatar詳細設計7.4）。調整は利用者のもので、アバターを替えても変わらない。

| 行 | 部品 | 内容 |
|---|---|---|
| 説明 | 説明文（Text 2） | 「トラッキングを動かし、アバターの動きを見ながら合わせます。値を大きくするほど、小さな動きで表情が出るようになります。各スライダーの下は、いまのアバターの動きです。」 |
| 映像 | 画像（384×216、16:9） | 配信の映像の中央を拡大して表示する。表情を見やすくするため。映像がないときは「映像なし」 |
| 映像の高さ | Slider（0〜100%、5%刻み）、映像の下 | アバターの枠（Stage詳細設計7.2）のどの高さを見せるか（0%が枠の下端、100%が上端）。アバターがいなければ映像全体のどの高さか。既定は85%（カメラの既定の位置で、平均的な身長のアバターの顔が入る所）。顔の位置はアバターの身長によるため、利用者が合わせる。保存はしない |
| 拡大 | Slider（100〜400%、10%刻み）、映像の高さの下 | どれだけ拡大するか。100%でアバターの枠の高さ全体（アバターがいなければ配信の映像全体）、既定は220%。左右は枠の中央を見せる。アバターを小さく置いても、端に置いても、枠を基準にするので顔を見失わない（利用者の指摘、2026-11-19）。見せる範囲は配信の映像と同じ形で、映像の外は見せない。顔の大きさはアバターによるため、利用者が合わせる（利用者の要望、2026-10-21）。保存はしない |
| ウインク | Toggle | 片目だけを閉じられるか。既定はオフ。オフの間、「ウインクのしやすさ」は無効にする |
| 部位ごと | Slider（50〜300%、視線だけは10%から。10%刻み）と、その下の帯 | 目の閉じやすさ、ウインクのしやすさ、眉の動き（驚き・怒り・悲しみ）、口の動き、視線の動き、笑顔の強さ。100%が既定。帯は、その部位のいまのアバターの動き（0〜100%）で、約50msごとに描き直す |
| 指の曲がり、親指の曲がり | Slider（50〜200%、10%刻み） | 指の曲がる強さ（Avatar詳細設計7.5）。100%が既定。2つのSliderに同じHelp Hintを付ける。手は「映像の高さ」と「拡大」で見る |
| すべて既定に戻す | Button（Secondary）「既定に戻す」 | すべての部位と指を100%へ戻し、ウインクをオフにする |

- 映像を左、スライダーを右に並べ、どのスライダーを動かしている間もアバターが見えるようにする。窓が狭いときは、スライダーを映像の下へ回す。
- 帯は進捗のBar（`components.md` 3.15）を使い、見出しは付けない（説明文で意味を伝える）。
- 変えるとすぐに配信中のアバターへ反映し、保存する（`avatar-settings.json`）。
- アバターを使えないとき（Avatarがない）は、このCardを置かない。アバターを選んでいないときは、帯は動かない。
- 切り抜きは、映像全体を枠の中で拡大して置き、位置をずらし、枠の外を隠して行う。UnityのImageの表示範囲（UV）を変える方法では、変えても描き直されなかったため（2026-10-21）。

## 10. 録画のCard

`IRecordingService`（Video）を直接表示する（`RecordingCard`）。詳細は録画詳細設計18.2。

| 行 | 内容 |
|---|---|
| 保存先 | 右に「変更…」（Windowsのフォルダーを選ぶ画面）と「開く」（エクスプローラー）。フォルダーのパスは説明の下に置き、そこで折り返す（`components.md` 3.9） |
| 画質 | Segmented：標準、高画質。ビットレート（6 Mbps、12 Mbps）はHelp Hintに書く |
| 形式 | Segmented：AV1、H.264。AV1がおすすめであることと、H.264を選ぶときはHelp Hintに書く。GPUにAV1のエンコーダーがないときは、AV1を選べず、行の下の説明がその理由を示す（録画詳細設計18.2） |
| 空き容量 | 保存先のドライブの空き。Cardを表示している間、10秒ごとに読み直す |
| 映像 | 大きさ、Frame Rate、容器（1920×1080・30 fps・MP4）。当面は変えられない |

- 変更は次の録画から使う。録画中の録画は、始めたときの設定のまま続く。
- 録画の開始と停止はライブ画面で行う（`live.md`）。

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

## 11. 音声のCard

`IAudioService`（Audio）をミキサーの形で表示する（`AudioCard`、`components.md` 3.25）。音の元（マイク、ゲームの音声、BGM、効果音）とモニターを1行ずつ、同じ列に並べる。BGMと効果音は機器を持たず、デバイスの列は空ける（14章）。音の元が増えても、1行ずつ増えるだけで済む。詳細はAudio詳細設計18章。

| 行 | 内容 |
|---|---|
| 音の元 | 名前と、状態のStatus Chip（オフ、開始中、動作中、ミュート中、未発見、使えません。形と文字で示す） |
| デバイス | Select。先頭に「なし」。抜かれている機器は「接続されていないデバイス」として残す。このPCのゲームの音は「game.exe の音」と表示する。ゲームの音声は、映像の取り込みのCardで選ぶ（3章）ので、ここでは無効にして機器の名前だけを見せる。モニターは出力先を選ぶ |
| 音量 | Slider、-60〜+12dB |
| 聞く | Toggle。モニターの行にはない |
| ノイズ除去 | Toggle。マイクの行だけ。既定はオン。声の変換を使わないときも効く（利用者の決定、2026-11-11。Audio詳細設計8.6）。ProjectのAudio Profileに保存する |
| ミュート | Toggle |
| レベル | Level Meter、-60〜0dB |

行の下に、問題があるときだけ、何が起きたかと対処を出す。マイクへのアクセスが許可されていないときは「マイクのプライバシー設定を開く」を置く。各列の説明は、列の見出しの後のHelp Hint（components.md 3.28）に置き、表の下に文を並べない（利用者の要望、2026-11-11）。モニターの行は、出力先の説明を行の名前の後のHelp Hintに置く。ゲームの音声の機器を「映像」のページで選ぶことは、無効にした機器の選択のツールチップで伝える。表の下に、配信・録画の音声の遅延（Slider、0〜1000ms、既定300ms。Audio詳細設計8.5）を置く。

- Cardの幅が870pxより狭いときは列の見出しを隠し、行を折り返して、操作部品ごとに名前を添える。
- Cardを表示している間、機器を5秒ごとに数え直す。
- マイクは、初めて使うときにWindowsの既定の入力の機器になる。ゲームの音声は「なし」から始まる（キャプチャーボードの音声を選ぶ。映像の機器を選ぶと自動で選ばれる。3章）。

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

## 12. 配信のCard

`IStreamingService`（Streaming）を直接表示する（`StreamingCard`）。行と動きは配信詳細設計18.2。ストリームキーの値は表示せず、登録するダイアログは伏せ字で入力する。登録済みのときは「登録…」を「変更…」にし、ダイアログも「ストリームキーの変更」として、今のキーと置き換わることを示す（もう一度登録すると、保存したキーが新しいキーに置き換わるため。利用者の質問、2026-12-29。「変更」の文は利用者が校正した）。配信中はどの行も変更できず、その理由を示す。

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

## 13. 声の変換のCard

`IVoiceConversion`（Voice）を表示する（`VoiceCard`）。音声のページで、音声のCardの下に置く。マイクに掛ける処理なので、マイクと同じページにする。画面案：https://claude.ai/artifact/4XQ54BFpSmHzcqtrfq6G4R（利用者の確認、2026-11-10）

普段は簡単な設定だけで使えるようにする（利用者の要望、2026-11-03）。窓を1秒に固定して細かい設定はノイズ除去だけになり、そのノイズ除去も音声のCardへ移した（11章）ので、Cardは1つにする（13.2）。

### 13.1 声の変換のCard

タイトルの右端に状態のStatus Chip（動作中 ✓、準備中 ○、オフ ○、使用不可 ×、停止 ×）。

| 行 | 部品 | 内容 |
|---|---|---|
| 声を変換する | Toggle | オフでは元の声のまま配信と録画に入る。オンにしてから声の準備ができるまでと、変換できないときは、マイクの音を入れない（Voice詳細設計12章）。その間もオンと表示し、声やGPUがなくても押せる。オフにすれば元の声に戻せるようにするためである。前回の状態を保存し、起動時に戻す。声を変えて配信する人には、起動時にオフで地声が乗るほうが重い失敗であるため（利用者の決定、2026-11-10） |
| 声 | Select | Voice Labで作った、使える声。試作の声は開発者用なので出さない（診断画面にだけ出す）。選ぶとVoice Profileに保存する（Voice詳細設計6.2） |
| 高さを自動で合わせる | Toggle、「測り直す」 | 名前の下に「自分の声 200 Hz → この声 285 Hz（+6）」。測る前は「測定前」 |
| 高さの調整 | Slider | -24〜+24半音。自動がオンなら自動の量に足す。Help Hintの文は自動のオンとオフで変わる。名前の下に「変換後の高さ 317 Hz（合計 +8）」（利用者の確認、2026-11-10） |
| 声の仕上げ | Slider 4つ、「仕上げを元に戻す」 | 選んだ声の厚み、こもり、明るさ、空気感（-6〜+6 dB）。動かすとその声に保存し、配信にすぐかかる。声がないときは無効（Voice詳細設計8.6。利用者の決定、2026-11-15） |

「声を変換する」のHelp Hintで、声の変換にGPUを使うことも伝える（利用者の要望、2026-11-11。画面の文字を増やさない）。

- 使えるGPUがないとき：Cardの先頭に「このPCでは声の変換を使用できません」とその理由を出し、すべての行を無効にする（13.3）。
- 声がないとき：Cardの先頭に「声がありません」と「Voice Labを開く」を出し、ほかの行を無効にする。Voice Labを使わない設定のときは、Buttonの代わりに、アプリの設定でオンにできることを文で伝える。
- 止まったとき、または声を読み込めないとき：Cardの先頭に、止まったことと、配信と録画にマイクの音を入れていないこと、やり直すにはオフにしてからオンにすること、オフのままなら元の声が入ることを出す（2026-11-15）。「声がありません」より先に出す。配信に入るものを伝えるためである。`onFailure`が`PassThrough`のときは、元の声が流れていることを出す。
- 「自分に聞こえる声」（13.4）、「変換できないとき」、「利用上の注意を見る」は、後の段階で加える。音声の処理の段の変更、変換できないときの扱い、規約（Voice Lab詳細設計8.2）がそれぞれ要るためである。

### 13.2 固定した値

窓（HuBERTと生成器が一度に見る長さ）は1秒に固定し、選べるようにしない（利用者の決定、2026-11-03）。窓の前に利用者の話し声を置いてからは、2.5秒と5.4秒を聞いても違いが分からず、1秒はGPUも一番軽い（Voice詳細設計17章）。何を優先するかで選ぶ簡単な設定（GPUを軽く、なめらかさ）も、選ぶ理由のある組み合わせがないので置かない。

つなぎ目の重ねは50 msだけとし、選べるようにしない（利用者の決定、2026-11-03）。選べるようにすると、声ごとに生成器とひな形が2組要る。

### 13.3 GPUが足りないPC

GPUが足りないPCでは、この機能を使うべきでない（利用者の指摘、2026-11-03）。ただ、どのGPUから使えるかは分からないので、使えるGPUがないときだけオンにできなくする（利用者の決定、2026-11-03）。GPUで計算できないとき（Compute Shaderが使えない、ソフトウェアで描画している）を「ない」とみなす。

「遅れの目安」の行は置かない。窓と重ねを固定したので、遅れは常に約0.38秒で、選ぶ助けにならない（利用者の判断、2026-11-03）。

### 13.4 自分に聞こえる声

変換した声は約0.38秒遅れて聞こえるので、歌うときはリズムを取りにくい（Voice詳細設計17章）。「元の声」では、モニターにはマイクの音をそのまま送り、配信と録画には変換した声を送る。Audioの処理の段の変更が要るので、別の段階で作る（Audio詳細設計8.3）。

### 13.5 文字列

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

## 14. BGMと効果音のCard

「音声」のページの、音声のCard（11章）の下に、BGMのCardと効果音のCardを置く（BGM・SE詳細設計。2026-11-17）。登録したファイルを1行ずつ、表（`components.md` 3.24）の形で並べる。どちらも折りたためるCard（`components.md` 3.10）で、開いて始まる。一覧が長くなるため、使わないほうを閉じられるようにする（画面全体の決まりの例外。利用者の決定、2026-11-20）。開閉は覚えない。

| 列 | 内容 |
|---|---|
| 並べ替え | 行の先頭の「≡」の印（`text-3`、ボタンではなくLayer Listのつまみと同じ印）。つかんで上下にドラッグすると、その行を動かす。ドラッグ中は行を薄くし、落ちる位置にAccent Lineの線を出す（Layer List、`components.md` 3.20と同じ）。印はフォーカスを取らない。キーボードでは、行のボタンにフォーカスがあるとき`Ctrl`+上下キーで1つずつ動き、フォーカスは動かした行の同じボタンに残る（押せない状態なら名前の変更ボタン）（名前の入力中は動かさない）。並べた順はライブ画面のBGMの選択と効果音のボタンにも使う |
| 再生 | Icon Button。BGMは押すと配信と録画で再生し、再生中は停止の形（■）に変わる。効果音は押すたびに頭から鳴らし、重ねて鳴る。読み込みが済むまでは無効で、ツールチップで読み込み中と伝える |
| 名前 | 同梱のものは、名前を変えるまで画面の言語の名前を出す（`bgm-se.md` 6.3）。残りの幅を使い、収まらなければ「…」で省略し、ツールチップで全体を出す。BGMは再生中に「再生中」、再生できないときに「再生できません」のStatus Chipを名前の後に出す（形と文字で示す） |
| 長さ | 分:秒、等幅、右寄せ。ファイルが長さを持たないときは空ける |
| ループ | BGMだけ。Toggle。既定はオン。変更は次の再生から。説明は見出しの後のHelp Hint |
| 音量 | Slider、-60〜+12 dB。そのファイルの音量で、ミキサーのBGMと効果音の行の音量とは別。再生中のBGMには、その場で反映する |
| ショートカット | 効果音だけ。押すと「キーを押してください」になり、Accent Lineの枠で待つ。`Ctrl`、`Alt`、`Shift`のどれかと一緒に押したキーを割り当てる（どのアプリを使っていても鳴る。`bgm-se.md` 8.3）。単独のキーでは割り当てず、ツールチップで修飾キーが要ると伝える。`Esc`で取り消し、`Delete`か`Backspace`で外す。待っている間は、ほかのキーを受け取らない（Tabで離れず、`Esc`で抜ける）。キーは「Ctrl+Alt+1」のように等幅で出し、ないときは「なし」。ほかの効果音と同じキーは割り当てず、Cardの下に理由を出す。ほかのアプリがそのキーを持っているときは、名前の後に「キーをほかのアプリが使用中」のStatus Chip（警告の形と文字）を出す。説明は見出しの後のHelp Hint |
| 操作 | 「名前を変更」（名前のあった場所で入力欄に替わり、「保存」になる。1〜60文字）、「削除」（確認のダイアログの後。元のファイルは残る）。再生中のBGMの「削除」は無効にし、ツールチップで理由を出す |

- Cardの下に「ファイルを追加…」を置く。ファイルの選択の画面ではWAVとMP3を選べる。選んだファイルを確かめ、登録できないときはCardの下にその理由を出す（形式が違う、読み込めない、効果音が30秒を超える、保存できない）。名前はファイルの名前で登録し、後から変更できる。
- その隣に、Button（Secondary）「サンプルを追加」を置く。そのCardの種類のサンプルが一覧にないときだけ出す。アプリに付いているBGMと効果音は、最初の起動では追加せず、利用者が求めたときだけ追加する（利用者の決定、2026-12-30。`bgm-se.md` 6.3）。足りないものだけを追加し、同じものを2つ追加することはない。そのため、消したサンプルをもう一度追加できる。追加している間は無効にし、追加できないものがあったときはCardにそう出す（「保存できない」）。クイック設定のBGMのステップも、このCardを出すため、同じボタンがある。
- 効果音のCardのタイトルの右端に「効果音を停止」を置き、鳴っている効果音をすべて止める。
- 登録がないときは、何を追加すればよいかの一文を出す。
- ミキサー（11章）には、BGMと効果音の行が加わる。機器を持たないので、デバイスの列は空ける。ノイズ除去の列も空ける。「聞く」は既定でオン。
- ライブ画面の音声の表示（`live.md`）にも、BGMと効果音が加わる。BGMは音符、効果音はスピーカーの形のアイコンで、ミュート中は斜線が入る。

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

### 14.1 BGMの混ぜ方

BGMのCardの一覧と「ファイルを追加…」の下に、区切りの線を引いて、BGMの混ぜ方の設定を置く（`bgm-se.md` 8.4、8.5。2026-11-23）。値は`IAudioService.BgmMix`で、ProjectのAudio Profileに保存する。

| 行 | 内容 |
|---|---|
| 話している間に自動でBGMの音量を下げる | Setting Row。Toggle。既定はオフ（利用者の決定、2026-11-23）。オンの間はToggleの前にStatus Chipを出し、声に合わせて下げている間は「下げています」（成功の形）、それ以外は「下げていません」（待機の形）とする。反応する声の大きさを合わせる目安にする |
| 下げる量 | Slider（名前を上に置く形）、-24〜-3 dB、1 dBごと、既定-12。オフの間は無効で、ツールチップで理由を出す |
| 反応する声の大きさ | Slider、-60〜-20 dB、1 dBごと、既定-40。オフの間は無効 |
| 曲の切り替え | Slider、0〜5 s、0.5秒ごと、既定1。再生中に別の曲を再生したとき、前の曲を下げながら次の曲を上げる長さ。0は前の曲を止めてから次の曲を始める。停止には効かない |

- ライブ画面のBGMの行にも、ダッキングのオン／オフを置く（`live.md` 2章）。同じ値を表示する。

文言は利用者が校正した（2026-11-23）。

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

## 15. 照明のCard

舞台のライトを組み立てる（Stage詳細設計7.3）。強さだけを変えられた仮のSlider（表情の調整のCardにあった。2026-10-21）を置き換える（利用者の要望、2026-11-22）。ステージのページに置く（利用者の要望、2026-12-29。以前はアバターのページの表情の調整の下）。照明はアバターではなくステージのもので、ステージの設定は後でこのページに加えるため。Stageがないときは、Cardの代わりに「照明は使用できません。」の一文を置く。

| 行 | 部品 | 内容 |
|---|---|---|
| 映像 | 「配置」と「配信の映像」のTabと画像（448×252、16:9）、左 | 「配置」はステージビュー（15.2）。「配信の映像」は配信の映像全体で、映像がないときは「映像なし」。ライトを動かす間も顔が見えるように |
| タイトル部分の右 | Button（Secondary）「ライトを追加」「このライトを削除」 | 追加したライトは、右からのスポット（左右45°、上下15°、距離2m）で、それを選んだ状態にする。4つのときは追加を、1つのときは削除を無効にし、ツールチップで理由を示す |
| ライト | Segmented（1〜4） | 下の行で変えるライト。まだないライトは無効 |
| 種類 | Segmented（全体、スポット） | 平行光か、顔へ向けたスポット |
| 左右の向き | Slider（-180〜180°、5°刻み） | 0°が正面（カメラの側）、プラスが画面の右 |
| 上下の向き | Slider（-30〜90°、5°刻み） | 0°が顔の高さ、90°が真上 |
| 距離 | Slider（0.5〜5m、0.1m刻み） | スポットだけ。全体のときは無効にし、ツールチップで理由を示す |
| 光の広がり | Slider（10〜120°、5°刻み） | スポットだけ。全体のときは無効 |
| 明るさ | Slider（10〜200%、5%刻み） | 既定は70% |
| 色 | 色の見本とDropdown（白、ピンク、オレンジ、黄色、緑、水色、青、紫、カスタム）。「カスタム」にすると、それまでの色から始める | 色は名前でも伝える（色だけに頼らない） |
| 色温度 | Slider（2700〜9000K、100K刻み） | 白だけ。ほかの色のときは無効 |
| カラーコード | 文字の入力（`#RRGGBB`） | 色の「カスタム」だけ。Enterか、入力を離れたときに反映する。読めないときは入力の下に理由を出す。ほかの色のときは無効で、その色のコードを表示する |
| 色の指定 | Dropdown（RGB、HSV） | 下の3つのSliderで、色をRGBとHSVのどちらで決めるか（利用者の要望、2026-11-22）。保存しない。色の「カスタム」だけ |
| R、G、B／H、S、V | Slider。RGBは各0〜255、HSVはHが0〜360°、SとVが0〜100% | 色の「カスタム」だけ。ほかの色のときは無効。3つに同じHelp Hintを付ける |
| 環境光 | Slider（0〜200%、5%刻み） | すべてのライトに共通 |
| 照明を既定に戻す | Button（Secondary）「既定に戻す」 | ライト1つの初めの状態と、環境光100%に戻す |

- 映像を左、設定を右に並べ、設定は高さ480pxまでとしてその中でScrollする。どのライトを動かしている間もアバターが見えるようにするため（利用者の指摘、2026-11-22。設定を映像の下に並べると、映像が画面の外へ出た）。窓が狭いときは、設定を映像の下へ回す。
- Sliderは、行（Setting Row）にせず、表情の調整のCardと同じく名前を上に置き、名前の後にHelp Hintを付ける。行にすると1つが高く、一覧が長くなりすぎたため。
- 変えるとすぐに配信へ反映し、`stage-settings.json`へ保存する（Stage詳細設計6.3）。
- 無効の行も隠さずに見せる。スポットや白にすると何が増えるかが分かるように。
- 日本語の文は仮で、利用者が校正する（`ui-guidelines.md`）。

### 15.1 文字列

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

### 15.2 配置の表示（ステージビュー）

映像の場所を、「配置」と「配信の映像」のTab（`components.md` 3.8）で切り替える。既定は「配置」。「配置」は、ライトの位置と光の向きを3Dで見て、ドラッグで動かす表示（Stage詳細設計7.4、方式設計11.15）。「配信の映像」は今までのプレビュー。利用者の要望（2026-11-22）：数値だけでは、ライトがどこにあり、光がどちらへ向かうか分からなかった。

| 要素 | 内容 |
|---|---|
| 表示 | ステージビューの画像（16:9、幅448px）。舞台、背景の板、アバター、案内の線（光の向き、スポットの円錐）、配信のカメラの位置 |
| 印 | ライトの位置に、番号（1〜4）を書いた丸。地は`surface`、文字は`text`、枠は光の色の太い線。どの色のライトでも番号が読めるようにするため（濃い色で読めなかった、2026-11-23）。選んでいるライトは大きく、枠が太く、地は`surface-3`。カメラの後ろ等で見えないときは出さない |
| Tabの横のHelp Hint | 操作の説明（下の表を短く） |
| 表示の下 | Toggle「左右を反転」「上下を反転」とHelp Hint。何もない所をドラッグしたときに視点が回る向きを反転する。人によって自然に感じる向きが違うため選べる（利用者の要望、2026-11-22）。`ui-settings.json`に保存する（UI基盤詳細設計8.1）。「配置」のときだけ出す |

| 操作 | 結果 |
|---|---|
| 印をクリック | そのライトを選ぶ（「ライト」のSegmentedも変わる） |
| 印をドラッグ | ライトが顔を向いたまま球の上を動く。「左右の向き」「上下の向き」のSliderも動く |
| 何もない所をドラッグ | 視点を回す。左右は舞台がポインターについて回る（右へドラッグすると右へ回る。UnityのScene Viewと同じ）。上下は視点がポインターについて動く（下へドラッグすると視点が上がる。利用者の決定、2026-11-22）。どちらも反転できる |
| 中ボタンでドラッグ、またはShiftを押してドラッグ | 中心を動かす |
| ホイール | 寄る・引く |
| 何もない所をダブルクリック | 視点を既定に戻す |
| 表示にFocusして矢印キー | 選んでいるライトを5°ずつ動かす（左右、上下）。Shiftを押すと視点を回す |
| F | 選んでいるライトを中心にする |

- 「配置」を開いている間だけ、ステージビューを開く（`IStageView.Open`）。Tabを替えたとき、Cardが見えなくなったとき、別のページへ移ったとき、Setup画面を離れたときは閉じる。
- ドラッグ中も、変えるたびに配信へ反映する。保存は、最後の変更から0.5秒後（Stage詳細設計6.3）。
- Sliderは残す。細かい値と、キーボードだけの操作のため。
- ステージビューを使えないとき（描画先を作れない等）は、「配置」のTabを無効にし、ツールチップで理由を示して、「配信の映像」を出す。
- 文字は仮で、利用者が校正する。

## 16. クイック設定

設定画面の先頭のページ（`setup.page.quick`）に、配信を始めるのに要るものを番号付きの手順として集める。上から順に設定すれば配信できる（利用者の要望、2026-12-29。最初に集めたのは2026-12-26）。どの設定もそれぞれのページの設定と同じもので、同じサービスを表示するため、どちらで変えても両方に出る。サービスがない手順は出さず、後の手順が繰り上がる。理由はそれぞれのページで示す。ほかのページと同じく、ページの上にPage Indexを置く。文章は利用者が校正した（2026-12-29）。

### 16.1 手順

手順はそれぞれ1つのCard（`QuickStep`）。タイトル部分には左から、番号「STEP n」（components.mdの3.26 Step Indicatorと同じ：等幅、13px、Radius S、背景はSurface 3。`common.step`）、タイトル、なくても配信できる手順（任意と推奨）には「任意」（Text 2、13px。11pxでは小さかった。利用者の要望、2026-12-29）、右端に手順の状態（Status Indicator。形・色・文字を合わせ、色だけで示さない）を置く。番号は出している手順を数えるため、欠けない。

| 手順 | Card | 配信に要る | 示す状態 |
|---|---|---|---|
| 1 アバター | `QuickAvatarCard`（16.2） | 要る | アバターの状態。アバターのCard（5.1）と同じ |
| 2 動かし方 | `QuickMotionCard`（16.3） | 要る | おまかせ：Success「おまかせ」。トラッキング：トラッキングの状態。トラッキングのCard（4.1）と同じ |
| 3 映像の取り込み（ゲーム画面） | `QuickCaptureCard`（16.4） | 要らない（任意） | 取り込みの状態。取り込みのCard（6章）と同じ |
| 4 マイク | `QuickMicrophoneCard`（16.5） | なくても配信できる（推奨） | マイクの状態。音声のCard（11章）と同じ |
| 5 BGM | 音声のページのBGMのCard（`AudioClipCard`、14章。16.9） | 要らない（任意） | なし |
| 6 配信 | `QuickStreamingCard`（16.6） | 要る | キーを登録済みで、他のサーバーならURLがRTMPのURLのときSuccess「設定済み」。そうでなければWarning「キー未登録」か「URL未設定」 |
| 7 動作の軽さ | 描画のCard（18章）。ここではタイトルを「動作の軽さ」にする | 要らない（任意） | なし |

手順の要る度合い（`QuickStepNeed`）は3つ：要る（Required）、推奨（Recommended）、任意（Optional）。手順は、状態がSuccessのときに準備ができている（`QuickStep.IsReady`）：アバターを表示している、トラッキングが動いて人を見つけている（またはおまかせ）、マイクがオンでミュートしていない、配信先がある。要る手順ができていなければ「未完了」とする。推奨の手順は、できていなくても配信できるため、タイトル部分に「任意」と出すが、準備完了のCardで名前を挙げる（マイクなしでも警告にとどめて配信できるようにする。利用者の要望、2026-12-29）。任意の手順も「任意」と出し、足りないものとして挙げない。

### 16.2 手順「アバター」

| 行 | 部品 | 内容 |
|---|---|---|
| アバターを追加 | Button（Secondary）「アバターを登録…」、Button（Secondary）「サンプルのアバターを使う」（`AvatarRegistering`） | 登録のタブ（5.5）の「登録」と同じボタンと確認で、その場で登録する。別のページへは移らない（利用者の要望、2026-12-29）。ファイルのボタンは、ページで唯一のPrimaryが「配信画面編集へ」のためSecondaryにする。登録したアバターは、登録のタブと同じく、使っているアバターがないときだけ使うアバターになる（利用者の決定、2026-12-29）。初めての利用者が最初にすることのため、先頭に置く |
| 使うアバター | Dropdown | アバターのCard（5章）の「使うアバター」と同じ |

アバターを使えるときだけ出す。アバターの表示先（デスクトップマスコット）は配信に関わらないため、ここには置かず、アバターのページのデスクトップマスコットのタブにだけ置く（利用者の要望、2026-12-29）。

### 16.3 手順「動かし方」

トラッキングのCardと同じく、トラッキングの問題の説明を本文の先頭に置く。アバターの動かし方（トラッキング、おまかせ）はここに置かず、トラッキングのCard（4章）で選ぶ（利用者の要望、2026-12-29）。おまかせを選んでいる間は、状態に「おまかせ」と出し、行は出さない（おまかせはトラッキングを使わない。アバター詳細設計7.12）。

| 行 | 部品 | 内容 |
|---|---|---|
| カメラ | Dropdownと、その横にButton（Secondary）「探し直す」 | トラッキングのカメラ。トラッキングのCardと同じ |
| トラッキングする | Switch | トラッキングのCardの「トラッキングする」と同じ |
| 動かす範囲 | Segmented（顔と胴体、上半身） | トラッキングのCardの「動かす範囲」と同じ。まだ選べない全身は出さない（利用者の要望、2026-12-31） |
| 手指も動作させる | Switch | 「顔と胴体」では無効。トラッキングのCardの「使う部分」の手。オフにすると手指は動かず、動作が軽くなる |
| 鏡写しにする | Switch | トラッキングのCardの「鏡写しにする」と同じ（利用者の要望、2026-12-29） |
| 動作の確認 | 折りたためるCard（Alternate）。最初は閉じている | 「カメラ」：カメラの映像と、取れている点と骨、部位ごとの検出（`TrackingPreview`。トラッキングのCardと同じ部品）。その横に「アバター（配信の映像）」：配信の映像（`StreamVideoPreview`）で、アバターが人に合わせて動くかを見る。狭いときは下に回る。カメラとトラッキング、アバターの動きを、開いて確かめる（利用者の要望、2026-12-29） |

トラッキングを使えるときだけ出す。カメラがないときは、カメラと動作の確認を出さない。

### 16.4 手順「映像の取り込み（ゲーム画面）」

取り込みのCard（3章）と同じく、問題の説明を本文の先頭に置く：

| 行 | 部品 | 内容 |
|---|---|---|
| 取り込む | Switch | 取り込みのCardと同じく、オンで開始、オフで停止 |
| 入力元 | Dropdown（キャプチャーボード、このPCのウィンドウ） | 取り込みのCardと同じ |
| 機器 | Dropdownと、その横にButton（Secondary）「探し直す」 | 入力元の機器。機器を選ぶとその音も選ぶのは、取り込みのCardと同じ。選択は両方の場所で1つ：止まっているSourceは機器を選んでも何も知らせないため、それぞれが`CaptureDeviceChoice`を通してもう一方の選択を表示し、機器を選んでいない間も同じ入力元を表示する。「探し直す」は取り込みのCardと同じ。ゲームのウィンドウは設定を開いた後に開くことが多いため |

プレビュー、反転、ゲームの音声は、取り込みのCardにある。

### 16.5 手順「マイク」

音声のCard（11章）と同じく、問題の説明を本文の先頭に置く。音声にマイクがあるときだけ出す：

| 行 | 部品 | 内容 |
|---|---|---|
| デバイス | Dropdown | 先頭に「なし」、続けて入力デバイス。選んでいて接続されていないデバイスも残す |
| ミュート | Switch | 音声のCardと同じ |

音量、聞く、ノイズ除去、レベルは、音声のCardにある。この手順は推奨（16.1）：マイクがなくても配信できるため「任意」と出し、準備完了のCardが名前を挙げる。

### 16.6 手順「配信」

配信のCard（12章）と同じく、配信中はどれも変えられず、Cardでその理由を示す：

| 行 | 部品 | 内容 |
|---|---|---|
| 配信先 | Segmented（YouTube、Twitch、他のサーバー） | 配信のCardと同じ |
| サーバーのURL | 文字の入力 | 他のサーバーのときだけ出す（YouTubeとTwitchは設定済み）。配信のCardと同じく、URLの誤りと、rtmp:// は暗号化されないことの注意を出す（`StreamUrlRow`） |
| ストリームキー | 「登録済み」か「未登録」、Button「登録…」（登録済みでは「変更…」）と「削除」 | 配信のCardと同じ伏せ字のダイアログ。キーの値は出さない。「削除」は登録済みのときだけ出し、配信のCardと同じ確認のダイアログの後に消す（利用者の要望、2026-12-29） |

接続テストは配信のCardと同じ行（`StreamTestRow`）で、結果を名前の下に出す（利用者の要望、2026-12-31）。配信先、URL、キーを変えると、前の結果は消える。形式とビットレートは、配信のCardにある。

### 16.7 準備完了

最後のCard「準備完了」（`QuickReadyCard`）で、配信に要る手順の準備ができているかを示す：

- すべてできている：タイトル部分の右端にSuccess「準備OK」、本文に「配信の準備ができました。配信画面編集で映すものを並べて、ライブ画面で配信を始めてください。」
- 要る手順ができていない：Warning「未完了」、本文に「まだ設定していない手順：STEP 1 アバター、STEP 6 配信」のように、できていない要る手順を順に挙げる（`QuickReadyCard.NotReady`）。
- 要る手順はできていて、推奨の手順ができていない：Success「準備OK」、本文に「配信の準備ができました。STEP 4 マイク は設定していませんが、そのまま配信できます。」のように、その手順を挙げる。
- Button（Primary）「配信画面編集へ」で、配信画面編集（`stream-screen`）を開く。すべてできていなくても開ける。ページで唯一のPrimaryのButton。映すものを並べてからライブ画面で配信を始めるため、次へ進むButtonはこれだけにし、「ライブ画面へ」は置かない（利用者の要望、2026-12-30、2026-12-31）。背景は配信画面編集で選ぶため、クイック設定の手順にはしない（同日）。

### 16.8 文字列

新しい文字列：

| Key | 日本語 | 英語 |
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
| `setup.quick.ready.separator` | 、 | ", "（カンマと空白） |
| `setup.quick.ready.go-editor` | 配信画面編集へ | Go to the stream screen |

### 16.9 手順「BGM」

音声のページのBGMのCard（14章、`AudioClipCard`）をそのまま置く。曲の取り込み（「ファイルを追加…」）と再生・停止、並べ替え、ループがここでできる。どちらで変えても両方に出る（同じ一覧と同じ再生）。配信を始めるときにBGMを用意して流すため（利用者の要望、2026-12-29）。BGMの混ぜ方（ダッキング、クロスフェード等、14.1）は音声のページにだけ置く。配信に要らないため任意（16.1）。音声とBGMの一覧があるときだけ出す。

## 17. おまかせモーションのCard

「おまかせ」（4章「アバターの動かし方」）で流すモーション（Avatar詳細設計6.9、7.12）を、アバターのページのデスクトップマスコットのTabに、デスクトップマスコットのCardの下に置く（利用者の要望、2026-12-29。2026-12-26からは自分のTab`setup.page.motions`にあった）。モーションはアバターではなくアプリ全体のもので、1つのzipから一度に多く追加される。デスクトップマスコットもおまかせで動くため、同じTabにまとめた。Cardは「おまかせモーション」。文章は下書きで、利用者の校正を待っている。

- 先頭の行「モーション」（Help Hint）にButton「モーションを追加」。VMD、VRMA、zip、unitypackageだけを選べるファイルの画面（「モーションのファイルを選択」、種類の名前は「モーション（VMD、VRMA、zip、unitypackage）」）を開く。
- 追加の前に確認のダイアログ（「モーションを追加しますか？」）を出す。本文は「モーションを {count} 個追加します。」と、モーションのファイルには利用条件が書かれていないので作者の利用規約を確認する注意。読み込めないファイルがあれば、その数（カメラや表情だけのモーション等）を添える。zipに利用規約らしいファイル（readme等）があれば、その名前を並べる。実行ボタンは「追加」。
- ファイルを読む間は、見出しの行の下にChip（Idle「モーションを読み込んでいます」）を出す（衣装の欄と同じ理由）。
- モーションがないときは「モーションはまだありません。追加するまで、「おまかせ」のアバターは待機の動きだけをします」と出し、一覧は出さない。
- 一覧は、折りたためるCard「モーション一覧」1つにまとめ、閉じて始める（利用者の決定、2026-12-26）。タイトル部分の右端に「{total}個中{on}個オン」（Text 2）を出し、閉じていても数が分かるようにする。
- 一覧の先頭の右に、Button「全選択」「全選択解除」（S間隔）を置き、すべてのモーションの「使用」をオン・オフにする（ツールチップ「すべてのモーションの「使用」をオンにします」「すべてのモーションの「使用」をオフにします」）。モーションごとに保存し、失敗したらそこで止めて失敗の通知を出す。
- モーションごとの行：名前、Switch「使用」（Help Hint）、Button（Danger）「削除」。使用がオンのモーションの中から、順不同で流す。名前の変更はライブラリにはあるが、画面には出さない。
- 削除はDangerの確認（「「{name}」のアプリ内へのコピーを削除します。元のファイルは残ります」）を経てから行う。
- 追加や削除の間は、Cardの操作をすべて無効にする。読み込めないファイルや保存の失敗は失敗の通知で出す。

新しい文字列（下書き）：

| Key | 日本語 | 英語 |
|---|---|---|
| `setup.motions.title` | おまかせモーション | Automatic motions |
| `setup.motions.unavailable` | おまかせモーションは使用できません。 | Automatic motions are not available. |
| `setup.avatar.motions.list` | モーション一覧 | Motion list |
| `setup.avatar.motions.count` | {total}個中{on}個オン | {on} of {total} on |
| `setup.avatar.motions.all` | 全選択 | Select all |
| `setup.avatar.motions.all.tip` | すべてのモーションの「使用」をオンにします | Turns Use on for every motion. |
| `setup.avatar.motions.none-selected` | 全選択解除 | Deselect all |
| `setup.avatar.motions.none-selected.tip` | すべてのモーションの「使用」をオフにします | Turns Use off for every motion. |

## 18. 描画のCard

このPCの描画の品質（Video詳細設計6.3）。配信・録画のページの先頭に置く。下のCardで録画し配信する映像の大きさが、これで決まるためである。内蔵GPU（Intel UHD Graphics）のノートPCでは10fpsも出なかった（利用者の報告、2026-12-28）。文言は利用者が校正した（2026-12-29）。

- 1行「描画の品質」（Help Hint）に、Selectで「自動（このPCでは標準）」または「自動（このPCでは軽量）」、「標準」、「軽量」。自動の選択肢には、このPCで何になるかを書く。自動の選択肢が操作部品の260pxに収まらず、最後の1文字だけが次の行に回っていたため、この行の操作部品は300pxまで使う（`RenderingCard.QualityClass`、2026-12-29）。
- 選んだ値はすぐ保存し、次の起動から反映する。映像の大きさは、起動時に録画と配信へ渡すためである。選んだ値が今の起動と違う品質になるあいだは、行の下に「次にアプリを起動したときから変わります。」と出す。
- 2行目「解像度」（Help Hint）に、Selectで1280×720、1600×900、1920×1080、2560×1440。3行目「フレームレート」（Help Hint）に、Segmentedで30 fpsと60 fps。数字の入力でなく一覧から選ぶ。配信先が受け付けない大きさを入れられないため（利用者の決定、2026-12-30）。値は配信プロファイルの`width`、`height`、`frameRate`に保存し、品質と同じく次の起動から反映する。今の起動と違うあいだは、その行の下に「次にアプリを起動したときから変わります。」と出す。ファイルを直して一覧にない大きさになっているときは、その大きさも選択肢に出す。軽量の品質では、選んだ大きさを縦720に縮める。録画のサービスがないときは、この2行を置かない。
- 配信映像がないときは、Cardを置かない。

新しい文字列：

| Key | 日本語 | 英語 |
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

## 19. Danger ZoneのCard

アプリのページの最後、ライセンスの下に置く（利用者の要望、2026-12-30。テストでの初期化にも使う）。消すものを部分に分け、それぞれを使っている容量とともに個別に選べるようにする。テストで、アバターだけ、BGMだけ、効果音だけを初期化できるようにするため（利用者の決定、2026-12-30）。普段の設定から離すため最後に置き、削除するボタンはどれもDangerで、確認のダイアログ（`components.md` 3.11、Danger）を経てから実行する。すべての利用者に出す（利用者の決定）。中身はProjectData詳細設計6.1。折りたためるCardで、最初は閉じている。安全のため、たまたま押すことがないように（利用者の要望、2026-12-30）。文章は下書きで、利用者の校正を待っている。

| 行 | 部品 | 内容 |
|---|---|---|
| ログ | 行「ログ」（Help Hint）、容量（Text 2）、Button（Danger）「ログを削除…」 | Data RootのLogsをすぐに削除する。書き込み中のログは残り、失敗にはしない。ログがないときはボタンを無効にする |
| 声の作成の環境（Python） | Voice Labの画面と同じ行（Voice Lab詳細設計11章） | アプリが構築した環境の容量と「消す」。環境がないときは出さない。Voice Labがないときは置かない |
| 初期化するもの | 行「初期化するもの」（Help Hint）、Button（Secondary）「すべて選択」「選択を解除」 | すべての部分のSwitchをオンまたはオフにする |
| 部分ごとの行 | 部分の名前（Help Hint）、容量（Text 2）、Switch「初期化する」 | 順に、アバター（衣装を含む）、おまかせモーション、BGM、効果音（ショートカットを含む）、登録した部品、声、声の作成の記録、設定、ストリームキー、キャッシュ、ログ。Switchは最初はすべてオフで、消すものは必ず利用者が選ぶ。ストリームキーはファイルではないため容量を出さない |
| アプリの初期化 | 行「アプリの初期化」（Help Hint）、「{count}個を選択中（{size}）」（Text 2）、Button（Danger）「初期化…」 | 選んだ部分を削除する。確認のあとアプリを終了し、次の起動で、何かを読む前に削除する。何も選んでいないときはボタンを無効にし、ツールチップ「初期化するものを選んでください」を出す。そのとき個数の行は空にする |

- **いつも残るもの：** 声の作成の環境（専用の行がある）、それが置いた共有の声のモデル、開発者用の試作の声のモデル、録画したファイル（ビデオのフォルダー）、Data Rootの場所（`bootstrap.json`）。
- **戻ってくるもの：** アプリに付いているモーションは、次の起動でもう一度追加される。アプリに付いているBGMと効果音は、それぞれのCardの「サンプルを追加」で追加できる（14章）。
- 容量は、Cardが見えたときに測る（画面を作ったときではない）。ファイルの多い部分があり、数GBあると測るのに時間がかかるため。測っている間は「計算中」と出す。初期化は、容量を測れなかったときも行える。
- 確認では、本文「アプリを終了し、次に起動したときに、次のものを削除します。元に戻すことはできません。」の下に、選んだ部分の名前を並べる。実行ボタンは「初期化して終了」。ログの確認は本文「これまでのログを削除します。書き込み中のログは残ります。」、ボタン「削除」。
- 削除や初期化の依頼に失敗したときは、Cardの下に失敗のChip（Error「保存または削除に失敗しました。…」）を出し、アプリは終了しない。
- **配信中・録画中は操作できない**（利用者の要望、2026-12-30）。初期化はアプリを終了し、終了のときのいつもの確認なしに配信や録画も終わるため。配信（接続中、配信中、再接続中）か録画（開始中、録画中、停止中）の間は、すべての行を無効にし、Cardの上にChip（Warning「配信中・録画中は操作できません。…」）を出す。Voice Labと同じ判定（`VoiceLabView.IsLive`）を使う。行は見えたままにする。確認のダイアログを開いている間に配信が始まったときも、削除しない。

文字列（下書き）：

| Key | 日本語 | 英語 |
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

## 20. 背景のCard

アバターの後ろの背景を選ぶ（Stage詳細設計7.5、利用者の要望、2026-12-30）。配信を見ながら変えられるよう、配信画面編集の右の列に置く（`stream-screen.md` 2章。利用者の要望、2026-12-30。最初はステージのページに置いた）。Stageがないときは出さない。文言は下書きで、利用者の校正を待つ。

| 行 | 部品 | 内容 |
|---|---|---|
| 背景の種類 | Select「画像サンプル」「動画サンプル」「画像」「動画」「なし」（Help Hint） | 選ぶとすぐに配信の背景が変わる。まだファイルを選んでいない画像か動画を選ぶと、ファイルを選ぶ画面を開く。取り消すと、前の種類に戻る |
| サンプル（画像） | Select「夜（標準）」「夕焼け」「パステル」（Help Hint） | 種類が画像サンプルのときだけ出す |
| サンプル（動画） | Select「オーロラ」「星空」「光の粒」（Help Hint） | 種類が動画サンプルのときだけ出す |
| 画像ファイル | 加えた画像のSelectと、Button（Secondary）「追加」「削除」（Help Hint） | 種類が画像のときだけ出す。Selectは加えた画像を、利用者が選んだときのファイル名で並べ（同じ名前は「(1)」「(2)」を付ける）、選ぶとすぐに表示する。1つもなければ「未選択」。「追加」はファイルを選ぶ画面を開き、選んだものを一覧に加えて表示する。「削除」は選んでいる画像の複製を消し、残りのいちばん新しいもの、なければ画像サンプルに戻す。元のファイルは残す（利用者の指示、2026-12-30） |
| 動画ファイル | 同上 | 種類が動画のときだけ出す |
| 問題 | Status Chip（Error：形のIconと文） | 表示できないとき（読めない、大きすぎる、保存できない）だけ出す。色だけで伝えない |

- SelectとButtonは1行に置く。この行の操作部品は480pxまで使い、長いファイル名は数文字だけを次の行に回さず、末尾を「…」で省略する。配信画面編集の右の列では幅が足りないので、Selectの下にButtonを並べる（`BackdropCard.FileRowClass`、利用者の指摘、2026-12-30）。
- ファイルの複製の間（動画は数秒かかることがある）は、種類、サンプル、加えたファイルのSelect、「追加」、「削除」を操作できなくする。
- ファイルを選ぶ画面がないとき（テスト等）は、「追加」を無効にする。
- 最初のデモの「標準」「動く背景」は、それぞれ画像サンプル、動画サンプルとして読む（Stage詳細設計6.3）。

新しい文字列：

| Key | 日本語 | 英語 |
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

## 21. アプリの更新のCard

アプリのページの、アプリの設定のCardの下に置く（方式設計15.43、詳細設計`app-update.md`）。配信・録画中の文（`setup.update.state.live`、`notice.update.live`、`notice.update.live.body`）は下書きで、利用者の校正を待っている。

| 行 | 部品 | 内容 |
|---|---|---|
| バージョン | 今の状態の文（Text 2）、失敗したときだけChip（Error）、Button | 今の版と、更新がどこまで進んだかを1文で出す。Buttonは、今できること1つだけを示す：「確認する」（Secondary）、新しい版があるとき「更新する」（Primary）、ダウンロード中と待っている間は「キャンセル」。確認中と再起動の直前は無効。配信・録画中は「更新する」も無効にし、理由を状態の文で示す |
| （同じ行） | Button（Secondary）「この版は知らせない」（ツールチップ） | 新しい版があり、まだ選んでいないときだけ出す。起動時のお知らせを止めるだけで、更新はこのCardからできる |
| 新しい版を自動で確認する | Switch（Help Hint） | 最初はオン |

- 「更新する」と、お知らせの「内容を見る」は、同じ確認のダイアログを出す。本文の下に、Releaseの説明から、表示中の言語の主な変更を箇条書きで出す（8件まで）。署名の対象外なので、ただの文字として表示する。
- 自動で更新できないとき（フォルダーに書き込めない、更新プログラムがない、署名のファイルがない等）は、ダイアログの本文を替え、Buttonは「ページを開く」とする。
- 配信中・録画中は更新を始められない（利用者の決定、2027-01-01）。新しい版のお知らせは終わってから出す。前から出ているお知らせの「内容を見る」を押したときは、始められないことをお知らせで示す。
- ダウンロードを始めた後に配信・録画を始めたときと、声の作成中は、終わるまで入れ替えを待つ。待っていることを、状態の文とお知らせで示す。

| Key | 日本語 | 英語 |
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
