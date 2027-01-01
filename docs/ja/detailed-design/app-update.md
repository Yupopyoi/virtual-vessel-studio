# アプリの更新 詳細設計

## 1. 目的

新しい正式版を知らせ、利用者が選んだら、ダウンロードから入れ替え、起動の確認までを自動で行う。方式、脅威と対策、残るリスクは方式設計15.43。

## 2. 責務と境界

| 部品 | 場所 | 役目 |
|---|---|---|
| `AppUpdateService`（`IAppUpdates`） | `Updates` | 確認、ダウンロード、待機、更新プログラムへの受け渡し |
| `AppReleases`、`ReleaseVersion`、`ReleaseHighlights` | 同上 | GitHubの一覧、版、主な変更を読む（純粋関数） |
| `UpdateManifest`、`UpdateSignature`、`UpdateKeys` | 同上 | `update.json`、署名、受け入れる公開鍵 |
| `UpdatePackage`、`UpdateFolder` | 同上 | ZIPの確認と展開、`.update`フォルダー |
| `IUpdateSource`（`HttpUpdateSource`） | 同上 | 通信。Testでは差し替える |
| 更新プログラム（`VirtualVesselStudio.Updater.exe`） | `native/updater` | アプリの終了を待ち、ファイルを入れ替え、起動を確かめ、だめなら戻す |
| `AppUpdateCard`、`AppUpdateDialog`、`AppNotices` | UI | Card、確認、お知らせ（`ui/screens/setup.md` 21章） |
| `update-key.ps1`、`sign-release.ps1` | `tools/release` | 鍵を作る、署名する（開発ワークフロー21.2） |

Assemblyは`VirtualVessel.Updates`（Core、Diagnostics、ProjectDataだけを参照し、Unityに依存しない）。配信中などの「閉じてはいけない」判断は、Composition Root（`ApplicationComposition.Updates.cs`）が`IsBusy`として渡す。配信・録画中は`IsLive`で、更新を始めること自体を断る。`IsBusy`は、始めた後に配信が始まったときと、声の作成のためにある。

## 3. 状態

```mermaid
stateDiagram-v2
    None --> Checking
    Checking --> UpToDate
    Checking --> Available
    Checking --> Failed
    Available --> Downloading: 利用者が選ぶ
    Downloading --> Waiting: 確認と展開が終わる
    Waiting --> Restarting: 使っていない
    Downloading --> Available: キャンセル
    Waiting --> Available: キャンセル
    Downloading --> Failed
    Failed --> Downloading: もう一度
```

- `AppUpdateStatus`は変わらない値で、通信とファイルの処理は裏のThread、画面は0.25秒ごとに読む。`IAppUpdates`の操作は主Threadから呼ぶ。
- 確認は、Buildしたアプリの起動時と24時間ごと。Editorでは手で確認したときだけ（Testが通信しないため）。Editorは入れ替えできず、ページの案内になる。
- 自動の確認の失敗（オフライン等）は、Logだけに書き、利用者には知らせない。手で確認したときは知らせる。
- 同じ版のお知らせは起動ごとに1回。「この版は知らせない」を選んだ版は、次の版が出るまで知らせない。

## 4. 一覧の読み方

`/releases`の一覧（新しい順に30件）から、`vX.Y.Z`のTagで、下書きでもPre-releaseでもなく、今より新しいもののうち、最も新しい版を選ぶ。`/releases/latest`は使わない（Voice Labの部品のReleaseを誤って正式版にしたとき、それを返すため）。このRepository以外のURLは捨てる。ZIP、`update.json`、`update.json.sig`がそろわない版は、ページの案内だけにする。

## 5. 確かめる順

1. `update.json`と署名を受け取り（上限64 KB）、`UpdateKeys.Accepted`のどれかの鍵で署名を確かめる。確かめる前に中身を読まない。
2. 版が選んだ版と同じで、ファイル名が版と合い、大きさとSHA-256の形が正しいことを確かめる。
3. `.update`を空で作り（書き込めるかが分かる）、空き容量がZIP＋展開後＋200 MBあることを確かめる。
4. ZIPを受け取る。`update.json`の大きさを超えたら中止する。大きさとSHA-256を確かめる。
5. 展開する。外へ出るパス、不正な文字、長すぎるパスを拒み、展開したファイルが`package-files.txt`と過不足なく一致することを確かめる。

`update.json`：

```json
{
  "schemaVersion": 1,
  "version": "1.0.1",
  "package": "VirtualVesselStudio-v1.0.1-win-x64.zip",
  "size": 148897792,
  "sha256": "（小文字の16進、64文字）",
  "unpackedSize": 524288000
}
```

知らない項目は無視する。`schemaVersion`が1でなければ使わない。形を変えるときは、古い版が読める形を残す。

## 6. 入れ替え

アプリのフォルダーの中の`.update`で行う。同じDriveなので、ファイルの移動だけで済む。

| 名前 | 中身 |
|---|---|
| `next/` | 展開した新しい版 |
| `previous/` | 取り除いた前の版 |
| `updater.exe` | 更新プログラムの複製。自分自身も置き換えられるように、複製を動かす |
| `target.txt` | 入れ替える先の版。次の起動が、成功したかを知るため |
| `started.txt` | 新しい版が起動を終えたら書く |
| `updater.log` | 更新プログラムの記録。次の起動がアプリのLogへ写す |

1. アプリは、主Threadで`IsBusy`を確かめ、続けて更新プログラムを起動し、通常の終了処理に入る。1つの処理の中で行うので、間に配信は始まらない。更新プログラムはShell経由で起動し、アプリのHandleを引き継がせない。
2. 更新プログラムは、アプリの終了を最大2分待つ。終わらなければ何も変えない。
3. 今の`package-files.txt`にあるファイルを`previous`へ、`next`のファイルをアプリのフォルダーへ移す。使用中のファイルは10秒まで試し直す。一覧にないファイルが新しいファイルの場所にあれば、利用者のものとみなして中止する。途中で失敗したら、逆の順に戻す。
4. 新しい版を起動し、`started.txt`を最大3分待つ。その前にアプリが終了したら、前の版へ戻して起動する。まだ動いているなら、遅いだけかもしれないので、そのままにする。壊れたプログラムでWindowsの警告画面が出て止まらないよう、起動の間はその画面を抑える。
5. アプリは、すべてのServiceの起動が終わったら`started.txt`を書く（`ApplicationBootstrap.ConfirmUpdate`）。データの場所が見つからない画面が出たときも、新しい版のせいではないので書く。
6. アプリは5秒ごとに`.update`の削除を試みる。更新プログラムが動いている間は`updater.exe`を消せないので、前の版もそのまま残る。

## 7. 設定と保存

`update-settings.json`（アプリの設定のフォルダー）：`checkAutomatically`（最初はtrue）、`skippedVersion`。「設定」の初期化で消える。

## 8. エラー

| `AppUpdateProblem` | 原因 |
|---|---|
| `Connection` | GitHubにつながらない、ダウンロードが途切れた、30秒データが来ない |
| `NotTrusted` | 署名、版、大きさ、SHA-256、中身のどれかが合わない |
| `Folder` | アプリのフォルダーに書き込めない、パスが長い。次はページを案内する |
| `DiskSpace` | 空きが足りない |
| `Unexpected` | それ以外 |

どの失敗でも、今の版は変わらず、`.update`を消し、もう一度試せる。

## 9. Test

- `native/updater/tests`：入れ替え、戻し、使用中、利用者のファイルとの衝突、起動しない版、壊れたプログラム、遅い起動、日本語と空白を含むパス。実際のプログラムも動かす。
- `Updates/Tests`：一覧、版、署名、細工したZIP、差し替えたZIP、古いManifest、待機、キャンセル、起動後の結果。
- `UI/Tests/PlayMode/AppUpdateCardTests`：Card、お知らせ、確認。
- 署名と公開は、Releaseのたびに人が確かめる（開発ワークフロー21章）。
