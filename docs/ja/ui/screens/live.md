# ライブ画面

## 1. 目的

配信中に使う画面。配信される映像そのものを見ながら、映像の配置を直す。

配信プレビュー、録画の開始・停止、入っている音、配置編集を置く。配信の開始・停止、音声、カメラの切り替え等は、それぞれの機能を作るときに加える。

## 2. 構成

```text
┌ ライブ ─────────────────────────────────────┐
│ ┌ 配信プレビュー（16:9） ────┐ ┌─┐ [全部ロック] │
│ │  └ 配置編集（Overlay）     │ │＞│ 操作の説明   │
│ │                            │ │ │ ┌ シーン ──┐ │
│ │                            │ └─┘ ├ 音声 ────┤ │
│ └────────────────────────────┘     ├ BGM ─────┤ │
│ [● 配信を開始] [● 録画]            └ 映っている部分┘
│ fps、形式                                   │
└─────────────────────────────────────────────┘
```

| 部分 | 部品 | 内容 |
|---|---|---|
| 配信プレビュー | Preview（`components.md` 3.17） | `IStreamPreviewSource`（Video）。パネルを除いた幅いっぱいに16:9で置く |
| 配置編集 | Media Frame（3.19） | プレビューのOverlayに置く。映像は`IFrameSource`（Stage）。アバターの枠も含む：ゲーム画面と同じ操作で、アバターの位置と大きさを変える。Mouse WheelでPointerを中心に拡大・縮小する（Stage詳細設計7.2）。アバターも重なり順を変えられる。左右反転はできない |
| 配信 | Status Chip（3.13）とButton（3.1）。`StreamControl` | プレビューのすぐ下、1行目の最初。`IStreamingService`（Streaming）。状態ごとの表示、開始と終了の確認は配信詳細設計18.1。配信がないときは出さない |
| 録画 | Status Chip（3.13）とButton（3.1）。`RecordControl` | 配信の右。`IRecordingService`（Video）。状態ごとの表示、停止の確認、保存したファイルの表示は録画詳細設計18.1。録画がないときは出さない |
| 数値 | fpsのStatus Chip（3.13）と映像の形式。`Preview.Info` | 配信と録画のすぐ下の行。録画や配信を始めても動かないよう、いつもこの行に置く（利用者の要望、2026-12-31） |
| 全部ロック | Button（3.1）。`LiveScreen.LockButton` | パネルの一番上。1回押すと、この画面からは、配信画面に出ているものを1つも動かせなくなる（4章）。もう一度押すと外れる。ロック中は鍵の閉じたアイコンと「ロックを解除」、Primaryで示す（色だけで示さない）。配置編集を出さないときは置かない（利用者の要望、2026-12-31） |
| シーン | シーンごとのButton（3.1）。`SceneButtons` | パネルのCard。押すと、切り替えの演出を出して、配信の画面がそのシーンに変わる。印は押したときに移る。今のシーンにはチェックの印を付ける。シーンが2つ以上あるときだけ出す。シーンは配信画面編集で作る（`stream-screen.md` 6章） |
| 入っている音 | 音の元ごとのIconButton（3.2）と、名前の付いた音量のSlider（3.8）、その下にLevel Meter（3.5）。音量はミキサーの行と同じ値（利用者の要望、2026-12-31）。`AudioStrip` | パネルのCard「音声」。`IAudioService`（Audio）。マイク、ゲームの音声、BGM、効果音、モニターの順。ゲームの音声は、音を取り込んでいる間と、つないだ機器を開けない間だけ出す（`AudioStrip.Shows`。利用者の要望、2026-12-31）。モニターは利用者に聞こえる音で、ミュートしても配信と録画は変わらない。出力先がないときはどちらも動かせず、選ぶ場所をTooltipで示す（利用者の要望、2026-12-31）。ミュートのButtonは押すたびに切り替わり、ミュート中は斜線の入ったアイコン（形で示す。BGMは音符、効果音はスピーカー、モニターはヘッドホン、ほかはマイク）。メーターは-60〜0dB。音声がないときは出さない |
| BGM・効果音 | Card。BGMの行：曲のSelect（Dropdown 3.6）、「再生」／「停止」、再生中のStatus Chip（止まっているときも場所を残し、後ろの部品が動かないようにする）、経過と長さ（「0:12 / 0:47」、等幅）、BGMの音量のSlider（ミキサーのBGMの行と同じ値）。効果音の行：登録した効果音ごとのButton（押すたびに頭から鳴らし、重ねて鳴る。読み込みが済むまで無効）、効果音の音量のSlider（ミキサーの効果音の行と同じ値）、「効果音を停止」。`AudioPlayersPanel` | 入っている音の下。`IBgmPlayer`、`ISoundEffectPlayer`、`IAudioClipLibrary`（Audio。BGM・SE詳細設計）。登録は設定画面で行い（`setup.md` 14章）、ないときは一文で案内する。再生中も別の曲を選べ、選ぶとボタンが「切り替え」になり、押すと前の曲を下げながら次の曲を上げる（`bgm-se.md` 8.5。2026-11-23）。設定画面で始めた曲は、その曲を選んだ状態で出す。BGMの行の後ろに、Toggle「話している間に自動でBGMの音量を下げる」（設定画面14.1と同じ名前と値。名前は1つにそろえる。利用者の指示、2026-11-23）を置く。ボタンの名前は利用者が付けた文字で、そのまま表示する（Rich Textとして解釈しない）。ショートカットのキーがある効果音は、ツールチップにそのキーを添える。曲の選択とボタンは、設定画面で並べた順に並ぶ |
| 映っている部分 | 腕と手ごとのStatus Chip（3.13） | パネルのCard。トラッキングが動いている間、本人の腕と手のどれがカメラに映っているかを、本人の左右で、アバターが使うのと同じ判定で示す（`LimbStatusRow`、0.2秒ごとに更新）。腕は、肩、肘、手首が見えて画像の中にあれば「映っている」（チェック）、肘だけない場合も「映っている」、手首だけない場合は「手首が見えない」（警告）、それ以外は「映っていない」（輪郭）。手は、手のトラッキングが見つけていれば「映っている」。腕や手が休む理由が分かるようにしたいという利用者の要望（2026-10-25） |
| 操作の説明 | 説明文（Text 2） | 全部ロックの下。「映像はドラッグで移動、角のドラッグで大きさを変えられます。右クリックでメニューを開きます。」全部ロック中は出さない（利用者の要望、2026-12-31） |

- 画面はスクロールさせない。プレビューの下には、配信と録画の行と、数値の行だけを置き、ほかは右のパネルに置く（利用者の決定、2026-12-31）。
- 右のパネルは、縦長の開閉タブ（Button（3.1）、`LiveScreen.PanelTab`）で開閉する。開くと、その幅だけプレビューが小さくなる。画面の幅が640pxより狭いときは、プレビューの上に重ねる。初めは開いておき、開閉は`ui-settings.json`の`livePanelOpen`に保存する。
- パネルは上から、全部ロック、シーン、音声、BGM・効果音、映っている部分の順。窓が低くて入りきらないときは、パネルの中だけをスクロールする。
- 中身の幅は最大1520px、パネルは幅320px。窓が低いときは、プレビューを縮めて収める。
- 配信と録画の問題、ビットレート、保存したファイルは、数値の行のすぐ下に出す（`Notes`）。
- 重なり順の一覧は置かない。重なり順、表示と非表示は、配信画面編集（`stream-screen.md`）で変える（利用者の決定、2026-12-31）。

## 3. 状態

| 状態 | 表示 |
|---|---|
| 映像がない（Videoがない） | Previewの「映像がありません」。配置編集は出さない |
| 取り込んでいる映像がない | プレビューは背景だけ |
| 映像を取り込み中 | 映像と枠を表示し、操作できる |
| トラッキングが止まっている、またはない。動かす範囲が「顔と胴体」 | 映っている部分は出さない |
| 全部ロック中 | 「ロックを解除」のButton。操作の説明は出さない |
| 配信中 | 「LIVE」と経過時間と実際のビットレートと「■ 配信を終了」。開始と終了は確認の後。再接続中は警告の形と「再接続中」 |
| 録画中 | 「● 録画中」と経過時間（0.25秒ごとに更新）と「■ 録画を停止」。停止はDangerの確認の後 |

- 取り込みの開始・停止はセットアップ画面で行う。ライブ画面には置かない（Setupと配信中の操作を分ける、`ui-guidelines.md`）。

## 4. 操作

配置編集の操作は、UI基盤詳細設計9.3、9.4に従う。キーボードだけでも、Tabで枠を選び、矢印キーで動かせる。

**全部ロック**（`FrameCanvas.EditingLocked`。利用者の要望と決定、2026-12-31）

- 選択、移動、拡大縮小、切り抜き、右クリックMenu、ショートカット、重なり順の変更、元に戻すを受け付けない。押したときに選択を外す。
- シーンの切り替えは使える。配信中に使う操作であり、置き場所は変わらないためである。
- 1つずつのロック（`FrameLayout.Locked`）は変えない。外すと、元のロックの状態に戻る。
- 効くのはライブ画面だけで、配信画面編集ではいつもどおり動かせる。
- `ui-settings.json`の`livePlacementLocked`に保存し、次の起動でも続ける。アプリ全体で1つとする。

Voice Labで声を作っている間に「配信を開始」か「録画を開始」を押すと、ふだんの確認の代わりに、作成を止めるかを尋ねる確認Dialogを出す（`live.voice-lab-busy.*`。方式設計14.26）。「作成を中止して配信を開始」（または録画）で作成を止めてから始め、「キャンセル」では始めずに作成を続ける。録画はふだんは確認なしで始まり、このときだけ尋ねる。

## 5. 文字列

| Key | 日本語 | English |
|---|---|---|
| `live.layers` | パネルの重なり順 | Panel stacking order |
| `live.hint` | 映像はドラッグで移動、角のドラッグで大きさを変えられます。右クリックでメニューを開きます。 | Drag a video to move it and drag its corners to resize it. Right-click for more. |
| `live.lock`（下書き、校正待ち） | 全部ロック | Lock all |
| `live.lock.tip`（下書き、校正待ち） | 配信画面に出ているものを、ライブ画面では動かせないようにします。配信画面編集では動かせます | Nothing on the stream can be moved from the live screen. The stream screen editor still moves it |
| `live.unlock`（下書き、校正待ち） | ロックを解除 | Unlock |
| `live.unlock.tip`（下書き、校正待ち） | ライブ画面で、配信画面に出ているものを動かせるようにします。1つずつのロックはそのまま残ります | Lets what is on the stream be moved from the live screen again. Locks set one by one stay |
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
