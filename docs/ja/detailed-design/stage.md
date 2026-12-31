# Stage 詳細設計

## 1. 目的

本書は、Stage Moduleの詳細設計を定義する。Stage Moduleは、配信画面に何をどこへ出すかを決める（方式設計10.23）。

本書で作る範囲は以下とする。

- 舞台がないときの既定の背景
- Stream Screen：Capture映像（ゲーム画面、サブモニター）を、配置編集で決めた位置で配信画面へ平面に出す
- 配置編集との窓口（`IFrameSource`の実装、UI基盤詳細設計9.8）
- 配置の保存と読み込み（`stage-settings.json`）

次は本書の対象外とし、後続の設計で扱う。

- Stage Sceneの読み込みと切り替え（方式設計11.3、11.4）
- Camera Pointとカメラの切り替え（方式設計10.4、11.5）
- Avatar Spawn Point（方式設計11.6）
- 3Dの舞台の中に置くScreen Surface（方式設計11.14）。本書のStream Screenは、配信画面に平面で置くScreen Surfaceとして扱う
- 配置をProject / Profileへ移すこと（完了：Projectのフォルダー、Project Data詳細設計）

関連する方式設計：

- 10.23 Capture映像のStage連携方式
- 11.14 Capture Screen Surface方式
- 14.29 UI状態とRuntime状態の分離

### 全体像

```mermaid
flowchart LR
    Capture["Capture<br/>IVideoCaptureSource.Texture"] --> Screen["CaptureScreen<br/>（映像ごと）"]
    UI["UI：FrameCanvas"] -- "LayoutChanging / LayoutCommitted" --> Screen
    Screen -- "Layout（確定値）" --> UI
    Screen --> Quad["板（平面の映像の層）"]
    Quad --> Video["Video：Screen Camera"]
    Screen --> Store["stage-settings.json"]
```

---

## 2. 責務

| 責務 | 担当 |
|---|---|
| Capture映像ごとのStream Screenを作る | Stage |
| 配置（`FrameLayout`）を板の位置、大きさ、切り抜き、反転、重なりへ反映する | Stage |
| 編集中の配置を即座に反映し、確定した配置を保存する | Stage |
| 配置を編集する操作 | UI（`FrameCanvas`） |
| 映像の取得、反転（映像の向きの補正） | Capture |
| 描く層と配信映像の生成 | Video |

---

## 3. Module境界

- StageはCaptureの公開Contract（`ICaptureSources`、`IVideoCaptureSource`）、Videoの公開Contract（`IStreamScreenLayer`）を使う。UIとの窓口（`IFrameSource`、`IStageLighting`、`IStageView`）はStageが持ち、UIがStageを参照して使う（方式設計2.5）。
- 映像は`IVideoCaptureSource.Texture`をそのまま板に貼る。Captureの反転は映像そのものの向きの補正で、配置の左右反転（`FrameLayout.FlipHorizontal`）とは別に重なる。
- Stageは映像をCopyしない。板の材質へTextureを設定するだけである。

---

## 4. 主要ClassとInterface

| 名前 | 種類 | 概要 |
|---|---|---|
| `StageService` | Class（`IApplicationService`） | Stream Screenを作り、配置を読み込み、保存する |
| `CaptureScreen` | Class（UIの`IFrameSource`） | 1つのCapture Sourceの板と配置。編集を受け付ける |
| `StageSettings` | Class | 保存する内容（映像ごとの配置、ライト、環境光） |
| `ScreenPlacementMath` | Static Class | 配置から板の位置、大きさ、UVを求める（純粋関数） |
| `StageDefaults` | Static Class | 初めて使うときの配置、アバターの既定のSpawn Point、背景の位置と大きさ |
| `DefaultBackdrop`、`BackdropPalette` | Static Class、Struct | 仮の背景の画像をコードで描く。画像サンプルは同じ絵の色違い（純粋関数、7.1、7.5） |
| `IStageBackdrop`、`BackdropState` | Interface、Struct | 背景の窓口と、表示している種類、ファイル名、サンプル、問題（7.5） |
| `StageBackdrop` | Class（internal） | 背景の板。画像サンプル、動画サンプル、画像、動画を表示し、ファイルをProjectへ複製し、削除する（7.5） |
| `BackdropPictures` | Class（internal） | 背景の画像とサンプル。どのシーンのものも先に読み、使わなくなったものを放す（7.5） |
| `BackdropVideo` | Class（internal） | 背景の動画の再生（`VideoPlayer`と`RenderTexture`、7.5） |
| `BackdropRules`、`BackdropSettings` | Static Class、Class | 背景の規則（受け付けるファイル、複製の名前、表示する種類、切り取り。純粋関数）と保存する内容 |
| `IStageScenes`、`StageScene` | Interface、Struct | シーンの窓口と、1つのシーンのIdと名前（7.7） |
| `StageScenes`、`SceneRules` | Class（internal）、Static Class | シーンの操作と、シーンの規則（純粋関数、7.7） |
| `IStageTransitions`、`SavedTransition` | Interface、Class | 切り替えの演出の窓口と、1つの登録（7.8） |
| `StageTransitions`、`TransitionLibrary`、`TransitionPlayer`、`TransitionRules` | Class（internal）、Static Class | 演出の操作、登録の読み書き、1つの演出の進み方、演出の規則（純粋関数、7.8） |
| `ITransitionSounds` | Interface | 動画の音を鳴らす窓口。StageはAudioを知らないため、Applicationがつなぐ（7.8） |
| `IAvatarSpawnPoints` | Interface | アバターの立つ位置（7.1） |
| `AvatarFrame` | Class（UIの`IFrameSource`） | アバターの枠。配置からAvatar Cameraの写し方を決める（7.2） |
| `AvatarFramingMath` | Static Class | アバターの枠から、カメラの位置と投影を求める（純粋関数、7.2） |
| `IStageLighting` | Interface | ライトと環境光。設定画面が変え、Stageが実装する（7.3） |
| `StageLight`、`StageLighting` | Class（不変） | 1つのライトと、ライトの一覧と環境光。範囲と既定、範囲に収める関数（純粋関数） |
| `StageLightColors` | Static Class | ライトの色の一覧と、色温度から色を求める関数（純粋関数） |
| `StageLightPlacement` | Static Class | ライトの位置、向き、Unityに渡す強さを求める（純粋関数、7.3） |
| `StageLightRig` | Class（internal） | Unityのライトを作り、消し、値を合わせる。環境光を変え、終了時に戻す |
| `StageView` | Class | ステージビュー（7.4）。`IStageView`を実装する。カメラと描画先、視点、案内の線、ドラッグ |
| `StageViewMath` | Static Class | 視点の位置と向き、画面の点からの光線、点の画面上の位置、球の上の取っ手（純粋関数） |
| `IStageViewItem` | Interface（internal） | ステージビューで編集できる物。印の位置、案内の線、取っ手の種類 |
| `IStageView`、`StageViewMarker` | Interface、Struct | ステージビューの窓口と、印の位置 |

---

## 5. Public API

```csharp
public sealed class StageService : IApplicationService, IAvatarSpawnPoints, IStageLighting
{
    public IReadOnlyList<IFrameSource> Screens { get; }   // 配置編集へ渡す。重なり順ではなくSourceの順
    public IFrameSource AvatarFrameSource { get; }        // アバターの枠（配置編集でキャプチャーの画面と同じく動かす）
    public StageView View { get; }                        // ステージビュー（IStageView）
    public IAvatarSpawnPoints SpawnPoints { get; }        // アバターの立つ位置（7.1）
    public IReadOnlyObservable<StageLighting> Lighting { get; }  // ライトと環境光（7.3）
    public void SetLighting(StageLighting lighting);             // 範囲に収め、すぐに反映し、保存する。Main Threadから
    public IStageBackdrop Backdrop { get; }               // 背景（7.5）。起動前はnull
    public IStageScenes Scenes { get; }                   // シーン（7.7）。起動前はnull
    public IStageTransitions Transitions { get; }         // 切り替えの演出（7.8）。起動前はnull
}

// Stage（VirtualVessel.Stage）。UIがStageを参照して使う
public interface IStageLighting
{
    IReadOnlyObservable<StageLighting> Lighting { get; }
    void SetLighting(StageLighting lighting);
}

public interface IAvatarSpawnPoints
{
    Pose Default { get; }   // 基準の姿勢で+Zを向くアバターの、Worldの位置と向き
}

public interface IStageBackdrop   // Main Threadから
{
    IReadOnlyObservable<BackdropState> State { get; }
    Task<CrudResult> AddFileAsync(BackdropKind kind, string path);   // 画像か動画をProjectへ複製し、表示する
    CrudResult Use(BackdropKind kind);                               // 種類を選ぶ。ファイルのない画像と動画はNotFound
    CrudResult UseSample(BackdropKind kind, string id);              // 画像サンプルか動画サンプルを選ぶ
    CrudResult UseFile(BackdropKind kind, string copyName);          // 前に加えた画像か動画を選ぶ
    CrudResult RemoveFile(BackdropKind kind, string copyName);       // 加えた画像か動画の1つの複製を消す
}

public interface IStageScenes   // Main Threadから
{
    IReadOnlyObservable<IReadOnlyList<StageScene>> Scenes { get; }   // 利用者が決めた順。必ず1つ以上
    IReadOnlyObservable<string> Current { get; }                     // 配信に出ているシーンのId
    event Action Changing;                                           // 別のシーンへ移る直前
    CrudResult Use(string id);
    CrudResult<StageScene> Add(string name);                         // 今のシーンの写しを加え、そこへ移る
    CrudResult Rename(string id, string name);
    CrudResult Move(string id, int step);
    CrudResult Delete(string id);                                    // 最後の1つはInvalid
}
```

- Compositionは`Screens`をUIへ渡す。UIは`IFrameSource`だけを見る。
- Compositionは`SpawnPoints.Default`を、`AvatarPlacement`の一部としてAvatarへ渡す（Avatar詳細設計3章）。
- Compositionは`StageService`を`IStageLighting`としてUIへ渡す。設定画面のステージのページの照明のCardが変える（UI `setup.md` 15章）。
- Compositionは`Backdrop`をUIへ渡す。配信画面編集の背景のCardが変える（UI `setup.md` 20章）。
- Compositionは`Scenes`をUIへ渡す。配信画面編集とライブ画面が使う（UI `stream-screen.md` 6章）。

---

## 6. Data Model

### 6.1 Stream Screen

| 項目 | 値 |
|---|---|
| Id | Capture SourceのId（`game`、`subscreen`） |
| 名前 | 文字列表のKey（`stage.screen.game`、`stage.screen.subscreen`）。UIが利用者の言語で表示する（6.4） |
| 映像 | `IVideoCaptureSource.Texture` |
| 縦横比 | `IVideoCaptureSource.Info`の解像度。分からないときは16:9 |
| 配信に出ているか（`Visible`） | 映像（Texture）があり、利用者が隠していないとき（7.6） |
| 配置 | `FrameLayout`（Core）。編集中の値と確定値を分けて持つ |

### 6.2 板への反映

`ScreenPlacementMath`（純粋関数）が、配置と配信画面の座標（Video詳細設計7.3）から次を求める。

- 位置と大きさ：`FrameLayout.Placement`の矩形の中心と幅、高さ（配信画面の0〜1）。
- UV：`FrameLayout.Crop`の範囲。Unityのテクスチャは下が0のため、上下を入れ替える。左右反転（`FlipHorizontal`）では左右のUVを入れ替える。
- 重なり：`Order`が大きいほど手前（小さいz）にする。

### 6.3 保存（stage-settings.json）

```json
{
  "schemaVersion": 1,
  "screens": {
    "game": { "placement": [0, 0, 1, 1], "crop": [0, 0, 1, 1], "flipHorizontal": false, "locked": false, "allowOutside": false, "order": 0, "hidden": false },
    "subscreen": { "placement": [0.66, 0.04, 0.3, 0.3], "crop": [0, 0, 1, 1], "flipHorizontal": false, "locked": false, "allowOutside": false, "order": 1, "hidden": false }
  },
  "lightIntensity": null,
  "lights": [
    { "kind": "directional", "yaw": -15, "pitch": 35, "distance": 2, "intensity": 0.7, "color": "white", "temperature": 6500, "spotAngle": 50 },
    { "kind": "spot", "yaw": 45, "pitch": 15, "distance": 2, "intensity": 1, "color": "pink", "temperature": 6500, "spotAngle": 50 }
  ],
  "ambientLight": 1,
  "backdrop": { "kind": "image", "image": "image-3f2a….png", "imageName": "sky.png", "video": null, "videoName": null, "imageSample": null, "videoSample": null, "images": [ { "file": "image-3f2a….png", "name": "sky.png" } ], "videos": null }
}
```

- Projectのフォルダー（`Projects/<ProjectId>/`、Project Data詳細設計6章）に置き、`ConfigFileStore`（ProjectData）で読み書きする。壊れていたら退避して既定に戻す。段階7の後のリファクタリングまでは設定のFolderにあり、最初のProjectがその写しを取った。
- 知らないIdの配置は消さずに残す（CLAUDE.md 25章）。
- 確定（`LayoutCommitted`）のたびに、最後の確定から0.5秒後に保存する。終了時に未保存の分を保存する。
- `lights`はライトの一覧、`ambientLight`は環境光の倍率（7.3）。変えるまでは`null`で、既定を使う。既定を良くしたとき、変えていない利用者にも届くようにするため。範囲の外の値（手で書き換えたファイル等）は近い端として、数でない値、ない項目、知らない種類と色は既定のライトの値として読む。5つ目からのライトは読まない。Sliderで続けて変えている間は保存せず、最後の変更から0.5秒後に保存する。
- `lightIntensity`は、ライトが1つだった版（0.3まで）の強さである。`lights`がないときに、1つ目のライトの強さとして読む。ライトを保存するときは`null`にする。強さは`lights`に移っているため、値は失われない。
- `backdrop`は背景（7.5）。変えるまでは`null`で、画像サンプルの最初を出す。`kind`は`image-sample`、`video-sample`、`image`、`video`、`none`で、知らない種類は画像サンプルとして読む。`image`と`video`は`Backdrops/`の中の複製の名前、`imageName`と`videoName`は表示するファイル名、`imageSample`は画像サンプルのId（`night`、`sunset`、`pastel`）、`videoSample`は動画サンプルのId（`aurora`、`stars`、`bokeh`）。知らないIdは最初のもの。`images`と`videos`は、利用者が加えた画像と動画の一覧（古い順、`file`が複製の名前、`name`が表示するファイル名）で、`image`と`video`は表示するもの。一覧より前に書いた`image`（一覧にないもの）は、一覧の1つとして読む。最初のデモが書いた`default`と`animated`（種類）、`animated`（Id）は、サンプルとして読む。
- `scene`は今のシーンのId、`scenes`はシーンの一覧（7.7。利用者が決めた順）で、2つ目のシーンを作るまでは`null`。1つのシーンは`{ "id": "scene-…", "name": "雑談", "screens": { … }, "backdrop": { … } }`。**今のシーンの内容は、上の`screens`と`backdrop`にある。** 一覧の中の今のシーンの内容は、別のシーンへ移るときに新しくする。シーンを知らない古いファイルは、そのまま最初のシーン（`scene-first`、名前は空）になる。
- `scenes`の1つのシーンの`transition`は、そのシーンになるときの演出（7.8）。`none`、`fade`、または登録のIdで、選ぶまでは`null`（フェード）。
- `scenes`の1つのシーンの`shortcut`は、そのシーンへ移るキー（`Ctrl+Alt+1`の形、40文字まで）で、ないときは`null`（7.7）。
- 項目を足しただけで、古いファイルもそのまま読めるため、版（`schemaVersion`）は1のままとする。

### 6.4 名前の翻訳

`IFrameSource`に`NameKey`を加える（UI基盤詳細設計9.8を更新）。`NameKey`があれば、UIはそのKeyを利用者の言語で表示し、`DisplayName`は使わない。Stageは利用者の言語を知らずに済む。

### 6.5 既定の配置

| 映像 | 位置と大きさ | 重なり |
|---|---|---|
| ゲーム画面 | 配信画面全体（0, 0, 1, 1） | 0（奥） |
| サブモニター | 右上（0.66, 0.04, 0.3, 0.3） | 1 |
| アバター | 中央、高さいっぱい（7.2） | 一番手前（並べ替えられる） |

---

## 7. State / Lifecycle

- `StageService`はOptionalのApplication Serviceとし、Capture、Videoの後に起動する。どちらかがなければ登録しない（平面の映像を出す場所か、映像がないため）。
- 起動時に`stage-settings.json`を読み、Capture Sourceごとに`CaptureScreen`を作り、板を`IStreamScreenLayer.Root`の下に置く。種類が`Camera`のSource（トラッキング用カメラ）には作らない。利用者の顔や部屋を配信に出さないため（Tracking詳細設計5.4、`StageService.ShowsOnStream`）。
- 映像（`Texture`）の変化を購読し、板の材質へ設定する。映像がなければ板を隠す。
- 終了時に未保存の配置を保存し、板と材質と既定のライトを破棄する。

### 7.1 アバターのSpawn Pointとライト（Stage Sceneができるまで）

- Stage Sceneが自分のSpawn Pointを持つまでは（方式設計11.6）、Spawn Pointを1つだけ出す：原点で、-ZにあるMain Camera（Video詳細設計7.5）の方へ180°向ける。
- Persistent Sceneにはライトがなく、光を受けるアバターの材質（MToon）が暗くなる。そのため、Stageは起動時にライトを作る。既定は平行光の`StageDefaultLight`1つ：正面の高い所から（左右0°、上下75°。回転75°、0°、0°）、明るさ70%、影なし（試したあとの利用者の決定、2026-11-22。それまではカメラの上の少し左から、回転35°、15°、0°、100%）。利用者は、ライトを足し、向き、強さ、色を変えられる（7.3）。自分のライトを持つStage Sceneができたら、それに置き換える。
- 方式設計11.7では、照明はStageが管理する。ライトの設定もStageが持ち、`stage-settings.json`に保存する（6.3）。配信の映像も変わるため、表示を見るためだけの映像の高さや拡大（UI `setup.md` 9章）とは違い、保存する。
- Stage Sceneが自分の背景を持つまでは、Stageがアバターの後ろに仮の背景を置く（利用者の要望、2026-10-24）。画像は、紫から藍、紺への暗いグラデーションに、アバターの後ろのやわらかな明るさ、淡い水玉、アバターから離れた左右の帯のパステル色の星とハートを描く。最初にパステル調を試したが、利用者は暗いものを選んだ。`DefaultBackdrop`（純粋関数）がコードで1600×900に描くため、画像ファイルは同梱しない。描くのにEditorで起動時に1回、約0.37秒かかる。画像は、アバターの2m後ろ、カメラの高さに置いた板（`StageBackdrop`）に貼る。板は4.27×2.4mで、既定のカメラの視野（Video詳細設計7.5）に約15%の余裕を足した大きさとする。Main Cameraが、平面の映像とアバターの下に描く。光を受けず、Stream Screenと同じShaderを使う。既定のライトとともに破棄する。利用者は、背景をほかのサンプルや、画像、動画に変えられる（7.5）。

### 7.2 アバターの枠（配置編集）

利用者の要望（2026-11-18）：アバターを画面の右寄りに置き、ゲーム画面を左に置く。座っているようにも見せたい。設定は増やしたくない。

- 配置編集に、アバターの枠を1つ加える（`AvatarFrame`、`IFrameSource`）。ゲーム画面と同じ操作で、位置と大きさ（`Placement`）を変える。切り抜きはない（下記）。Idは`avatar`、名前は`stage.avatar.name`（アバター / Avatar）。保存は`stage-settings.json`の`screens.avatar`（6.3と同じ形）。
- 枠の「映像全体」は、アバターの前に立てた正方形とする。一辺はS = 1.1 × H（Hは基準の姿勢での足元から頭の上までの高さ。Avatarが測る）。足元から上へS、左右はアバターの中心から±S/2。`SourceAspect`は1。範囲（`Crop`）はこの正方形の中の部分で、上が0、下が1。
- 範囲の部分が枠に収まるよう、Avatar Camera（Video詳細設計7.6）の位置と投影を決める（`AvatarFramingMath`、純粋関数）。
  - カメラはアバターの正面、距離D = 2.0 mに置き、高さは範囲の上下の中央とする。アバターの方を向く。正面から見るので、枠を画面の端に寄せても、アバターは斜めにならない。
  - 投影の中心をずらした透視投影（off-center）で、範囲の中心を枠の中心へ、範囲の高さを枠の高さへ合わせる。幅は高さから決まり、伸び縮みしない。
- 範囲は身長に対する割合なので、身長の違うモデルでも、同じ枠に同じ部分が収まる（Avatar詳細設計17章「身長の違うモデルの写り方」）。
- 枠はアバターを切り抜かない。枠の外へ出た手なども描く。URPのOverlayのカメラは、描く範囲を絞れないためである。腰から下を隠すには、枠の下端を配信画面の下端に合わせるか、はみ出しを許して下へ出す。
- アバターも、ほかの映像と同じ重なり順の中で並べ替えられる（利用者の報告、2026-12-30）。`Order`がアバターより大きい映像はアバターの前に出る。Stageは、映っている映像の`Order`からアバターの奥行きを求め（`ScreenPlacementMath.AvatarDepth`、純粋関数）、`IStreamScreenLayer.SetAvatarDepth`で渡す（Video詳細設計7.2）。確定した時と毎Frameに見直す。取り込みの開始や部品の削除は、配置の確定なしに起きるためである。
- 最初は一番手前に置く。前の版は常に一番手前で、保存した`Order`は1,000,000だった。その値は、ほかのどれより1つ大きい値に読み替える（`StageService.AvatarLayoutFor`）。
- 枠の幅は高さの半分とし、腕を下ろしたアバターの幅に近くする（`AvatarFramingMath.AroundAvatar`、`FrameWidthPerHeight`）。正方形のままだと、何もない両脇が隣の映像を選ぶクリックを受けてしまった（利用者の報告、2026-12-30）。写し方は枠の高さと中心だけで決まるので、写り方は変わらない。正方形で保存された枠も、読むときに直す。
- 左右反転はできない（`IFrameSource.CanFlip`がfalse）。ロックとはみ出しの許可は使える。
- 保存がないときの配置は、これまでの写り方に近い中央の上半身とする。範囲は(0.21, 0, 0.58, 0.58)、枠は配信画面の高さいっぱいで中央（16:9では(0.219, 0, 0.5625, 1)）。
- 切り抜きはしない（利用者の決定、2026-11-30）：アバターの枠は、常に正方形の全体を持つ（`Crop`は(0, 0, 1, 1)。`IFrameSource.CanCrop`がfalseで、配置編集に切り抜きのモードがない）。アバターは枠で切り抜かれないため、切り抜きは拡大とずらしをするだけで、枠の大きさと位置でも同じことができる。また、あるアバターで決めた範囲が、別のアバターでは違う部分を写した。切り抜きつきで保存された配置は、写していた部分のまわりの正方形全体の枠に直す（`AvatarFramingMath.WholeSquare`）。写り方は前と同じで、正方形が配信画面からはみ出すときは、はみ出しを許す。保存がないときの配置も、前の既定を同じように直したもの（上半身が配信画面の高さいっぱい、枠は下へはみ出す）。ほかの枠では切り抜きを拡大・縮小するMouse Wheelは、アバターの枠ではPointerを中心に枠の大きさを変える。これでアバターを大きくも小さくもできる（UI基盤詳細設計9.3）。
  - カメラの高さは、正方形全体の中央ではなく、枠のうち配信画面に写っている部分の中央とする（枠は画面の端からはみ出せる）。顔を大きく写しても、正面から見る。
- アバターがないとき（Avatarがない、選んでいない、読み込めない）は、枠を非表示にし（`Visible`がfalse）、Avatar Cameraの写し方を外す（Main Cameraに合わせる元の動き。Video詳細設計7.2）。
- アバターの高さは、Avatarが`IAvatarService.Height`で出し、CompositionがStageへ渡す（StageはAvatarを参照しない）。

### 7.3 ライトと環境光（利用者の要望、2026-11-22）

Stage Sceneができるまでの仮の照明を、利用者が組み立てられるようにする。強さだけを変えられた仮のSlider（2026-10-21）を置き換える。

- ライトは1〜4つ。URPは、1つの物体をメインのライトと追加のライト（物体ごとに4つまで）で照らすため、4つまでならすべてのライトがアバターに当たる。最後の1つは消せない。
- ライトの種類は「全体」（平行光）か「スポット」。スポットは常にアバターの顔（`StageLightPlacement.Target`、Spawn Pointの上1.3m）へ向ける。
- 位置は、顔を中心にした角度で決める。左右の向き（-180〜180°。0°がカメラの側、プラスが画面の右）、上下の向き（-30〜90°。0°が顔の高さ、90°が真上）、スポットは距離（0.5〜5m）も。真上と真下では、向きの基準をカメラの方向にする（Unityの`LookRotation`が決まらないため）。
- 強さは10〜200%。スポットは距離の2乗で暗くなるため、Unityへは強さ×距離²を渡す。同じ強さなら、平行光でもスポットでも、どの距離でも顔の明るさがそろう。スポットの届く範囲は距離の3倍とし、範囲の端の減り方が顔に出ないようにする。
- 色は、白と7つの舞台の色（ピンク、オレンジ、黄色、緑、水色、青、紫）。白は色温度（2700〜9000K、既定6500K）で決める。色温度からの色は、黒体の色の近似式（Tanner Helland）で求める（純粋関数）。舞台の色は、顔が見えなくならないよう淡くする。利用者の色は、カラーコード（`#RRGGBB`）かRGB（各0〜255）で決め、`color`にカラーコードのまま保存する（利用者の要望、2026-11-22）。読めないカラーコードは白として読む。
- スポットの光の広がりは10〜120°（既定50°）。内側の60%から外へなだらかに暗くし、光の縁を目立たせない。
- 環境光は、ライトが当たらない影の側の明るさ。Sceneの環境光（`RenderSettings.ambientProbe`）に掛ける倍率（0〜200%、既定100%）とする。既定では今までの見た目のまま変わらない。起動時のSceneの環境光を覚えておき、終了時に戻す。
- 影は付けない（7.1と同じ）。
- 値は`StageLighting.Normalized`（純粋関数）で範囲に収めてから反映する。UIから来た値も、保存から読んだ値も同じ規則で扱う。

### 7.4 ステージビュー（方式設計11.15）

Setupで舞台を見ながら組み立てる3Dの表示。UnityのScene Viewにあたる。最初はライトの配置に使い（利用者の要望、2026-11-22。数値だけでは、ライトがどこにあり、光がどちらへ向かうか分からなかった）、3Dの舞台を扱うときにCamera Point、Spawn Point、Screen Surface、小物にも使う。そのため、表示と操作の仕組みを、編集する物の種類から切り離して作る。

#### 7.4.1 構成

| 部分 | 持ち主 | 役割 |
|---|---|---|
| ステージビューのカメラ | Stage（`StageView`） | 舞台とアバターを、配信とは別の描画先へ描く |
| 視点 | Stage（`StageViewMath`、純粋関数） | 中心（Pivot）の周りを回る視点。回す、寄る・引く、中心を動かす、戻す |
| 編集できる物 | Stage（`IStageViewItem`、internal） | 種類ごとに、印の位置、案内の線（Guide）、取っ手（Handle）の種類を持つ。今はライト（`LightViewItem`）だけ |
| 案内の線 | Stage（`StageViewGuides`） | 光の向き、スポットの円錐、配信のカメラの形等を、ステージビューのカメラにだけ描く線 |
| 印 | UI（照明のCard） | 物の位置に置く番号の印。Stageが毎Frame出す画面上の位置に、UIの部品として置く |
| 操作 | UI | ポインターとキーボードを、視点の操作、選択、ドラッグの命令へ変える |

- 印をUIの部品にするのは、番号の文字を読みやすく描き、色だけに頼らない形（番号と枠）にし、Focusとツールチップを通常の部品と同じに扱うため。3Dの中に文字を描くより簡単で、トークンにも従える。
- 線と円錐は3Dの位置にあるため、Stageがステージビューのカメラに描く。

#### 7.4.2 窓口

```csharp
// Stage（VirtualVessel.Stage）。UIがStageを参照して使う
public interface IStageView
{
    IReadOnlyObservable<Texture> Image { get; }             // 開いている間の描画先。閉じているとnull
    IReadOnlyObservable<IReadOnlyList<StageViewMarker>> Markers { get; }  // 印の位置。開いている間、毎Frame
    IDisposable Open(int width, int height);                  // 描き始める。最後の1つを閉じると止めて解放する
    void Orbit(Vector2 degrees);                              // x：左右、y：上下
    void Zoom(float steps);                                   // プラスで寄る
    void Pan(Vector2 viewFraction);                           // 中心を画面の割合だけ動かす
    void ResetView();
    void Frame(string itemId);                                // その物を中心にする
    void Select(string itemId);                               // 選んでいる物（太く描く）。nullで選ばない
    bool BeginDrag(string itemId, Vector2 uv);                // 取っ手のない物はfalse
    void DragTo(Vector2 uv);
    void EndDrag();
}

public readonly struct StageViewMarker
{
    public string ItemId { get; }      // "light:0"など。種類:番号
    public string Label { get; }       // 印の文字（"1"）
    public Vector2 Uv { get; }         // 画面上の位置（左上0、右下1）
    public bool Visible { get; }       // カメラの後ろ等で見えない
    public Color Color { get; }        // ライトなら光の色
}
```

- 選ぶこと自体はUIの状態とする（照明のCardの「ライト」の選択と同じもの）。Stageは、`Markers`と案内の線を描くために、選んでいる物を`Select(string itemId)`で受け取る。
- ドラッグの結果は、物の通常の窓口へ渡す。ライトは`StageService.SetLighting`を通り、範囲に収められ、保存される（7.3、6.3）。ステージビューは保存を持たない。

#### 7.4.3 カメラと描画先

- `Open`の最初の呼び出しで、カメラと描画先（`RenderTexture`、UIの表示の大きさ、最大960×540、MSAA 4×）を作る。最後の`Dispose`で破棄する。StageのDisposeでも破棄する。
- カメラはBaseのカメラとし、Main CameraのStack（Video詳細設計7.2）に入れない。`MainCamera`のTagも付けない。描く層は、平面の映像の層（`StreamScreens`）以外すべて（舞台、背景の板、アバターの層）。平面の映像は配信の画面に重ねる2Dのため、3Dの表示には出さない。
- 縦の画角は40°。背景は舞台の暗い色で消去する。
- 開いている間だけ`enabled`にする。配信だけしているときは描かない。開いている間は、舞台とアバターを2回描く（配信とステージビュー）ため、その分GPUを使う。

#### 7.4.4 視点

- 視点は中心の周りの球の上にあり、左右の角度、上下の角度（-10〜80°）、距離（1.5〜10m）で決める（`StageViewMath.Pose`、純粋関数）。既定は中心が顔（`StageLightPlacement.Target`）、左右-35°、上下22°、距離5.2m。
- 回す向きは、舞台がポインターについて回る向きとする（UnityのScene Viewと同じ）。右へドラッグすると舞台が右へ回る（視点は左へ回り込む）。上下は、視点がポインターについて動く（下へドラッグすると視点が上がる。試したあとの利用者の決定、2026-11-22）。見本で逆にしたとき、利用者の想像と逆だった（2026-11-22）。人によって自然に感じる向きが違うため、左右と上下をそれぞれ反転できる（UI `setup.md` 15.2。UIの設定で、Stageは知らない）。
- ホイール1段で距離を10%変える。中心の移動は、画面に平行な面の上で、ポインターと同じだけ動く。

#### 7.4.5 取っ手

| 取っ手 | 動き | 使う物 |
|---|---|---|
| 球の上（Orbit） | 中心からの距離を保ち、向きを中心へ向けたまま、球の上を動く。ポインターからの光線と球の交点で決め、当たらないときは光線の最も近い点を球へ写す（純粋関数） | ライト（今） |
| 移動（Move） | 3本の軸か、床の面の上を動く | Spawn Point、Camera Point、Screen Surface、小物（将来） |
| 回転（Rotate） | 軸の周りの輪で回す | Camera Point、Screen Surface、小物（将来） |
| 大きさ（Scale） | 枠の角で大きさを変える | Screen Surface、小物（将来） |

- 取っ手は`IStageViewItem`が種類を返し、`StageView`が共通に扱う。新しい物を足すときは、その物の`IStageViewItem`を足す。
- ライトのドラッグは、左右と上下の向きを1°単位で変える。距離はSliderで変える（球の大きさが変わると、ドラッグの手応えが変わるため）。

#### 7.4.6 案内の線

- 線のMeshを持つ物を置き、ステージビューのカメラが描く間だけ有効にする（`RenderPipelineManager.beginCameraRendering`で有効、`endCameraRendering`で無効）。そのカメラにだけ描かれ、Main Camera、Avatar Camera、Screen Cameraには描かれない。新しい層を足さずに済む。カメラを指定して描く方法（`Graphics.RenderMesh`の`RenderParams.camera`、`Graphics.DrawMesh`）は、URPのこのカメラでは描かれなかったため使わない（2026-11-22）。
- ライト：スポットは顔への線と、光の円錐（顔の位置の輪と、ライトから輪への4本の線）。全体のライトは、半径2.4mの位置から顔の方向へ5本の平行な矢印。色は光の色。選んでいるライトは太く、ほかは薄く描く。
- 配信のカメラの位置に、カメラの形の印を描く。見る方向の目安にするため。位置と画角はVideoの`IStreamOutput.Camera`から毎フレーム読む（Video詳細設計5章）。カメラから0.6 m先に、配信の映像と同じ縦横の比の枠を描き、カメラから枠の四隅へ線を引く。枠の上辺には、上の向きがわかるよう三角を描く。色はライトの色と紛れない淡い灰色で、奥行きに従う。動かせる物ではないため、番号の印は付けない。Videoが起動する前は描かない。
- 線は光を受けないShader（`StageGuide.shader`、Resources）で、奥行きの前後に従う。選んでいる物の線だけは、前に物があっても見えるよう、奥行きを比べずに描く。

#### 7.4.7 3Dの舞台を扱うとき

- Stage Sceneを読み込むと、ステージビューのカメラは同じSceneを写すため、その舞台がそのまま見える。
- Stage SceneのCamera Point、Spawn Point、Screen Surfaceは、それぞれの`IStageViewItem`として登録する。Camera Pointは視野の四角錐、Spawn Pointは足元の輪と向きの矢印、Screen Surfaceは枠で示す。
- Camera Pointを選ぶと、その視点から写した見え方を確かめられるようにする（配信のカメラを動かすのではなく、ステージビューのカメラをその位置へ移す）。
- 利用者が動かした位置の保存先（Projectの舞台の設定か、Stageの定義か）は、Stage Sceneの設計時に決める（17章）。

#### 7.4.8 配信に出ないことの確かめ

- PlayModeのテストで、案内の線をはっきりした色で描いた状態の配信の描画先（Stream Render Target）を読み戻し、線の位置の画素が線の色でないことを確かめる。
- EditModeのテストで、ステージビューのカメラの描画先がStream Render Targetでないこと、Main CameraのStackに入っていないこと、閉じると破棄されることを確かめる。

### 7.5 背景（利用者の要望、2026-12-30）

アバターの後ろの背景（7.1の板）を、利用者が変えられるようにする。3Dの舞台（Stage Scene）ができるまでの背景で、3Dの舞台はこの上に別に設計する（17章）。

- 種類は5つ：「画像サンプル」「動画サンプル」「画像」「動画」「なし」（利用者の指示、2026-12-30）。「なし」は板を描かず、配信の映像の背景の色（`VideoSettings.BackgroundColor`）だけにする。加えたファイルとサンプルの選択は残る。`StageBackdrop`（internal、`IStageBackdrop`を実装）が7.1の板を持ち、選んだものを板に表示する。
- 画像サンプルは、7.1の絵を3つの色で描いたもの：夜（7.1のもの、既定）、夕焼け（紫からばら色、低いところに暖かい明るさ。星とハートは暖色。ミントや藤色はばら色の上で灰色に見えたため）、パステル（上からピンク、ラベンダー、水色。アバターの後ろの明るさもピンクにする。白い明るさでは全体が白っぽかったため。星とハートは濃いめのキャンディの色と白。淡い色では背景に溶けて見えなかったため）。`DefaultBackdrop.Palettes`が色（`BackdropPalette`）を返す。夜は起動時に描いて持ち続け、表示できないときにも使う。ほかは選んだときに描き、1つだけ持つ。
- 画像はPNGとJPEG（64 MBまで）。メモリーに全部読んでからUnityの`ImageConversion`で読むため、大きさを抑える。ミップマップを作り、縮めて描いても粗くしない。
- 動画はMP4、WebM、MOV（2 GBまで）。Unityの`VideoPlayer`（URLから、`RenderTexture`へ）で、音を出さずに繰り返し再生する。音は配信の音（Audio）に混ぜない。準備ができるまでは夜の画像を出す。再生は`BackdropVideo`が受け持つ。
- どのシーンの背景も先に用意しておき、シーンの切り替えで待たせない（利用者の要望、2026-12-31）。`StageBackdrop.KeepReady`を、背景かシーンが変わるたびに呼ぶ。画像はファイルをMain Threadの外で読み、サンプルはMain Threadの外で描いて、テクスチャにするところだけをMain Threadで1枚ずつ行う（`BackdropPictures`）。動画は最初のFrameで止めて待たせ、映したときに続きから再生する。どのシーンも使わなくなったものは放す。読み終わる前に切り替えたときは、その場で読む。
- 画像と動画は、板（16:9に近い4.27×2.4）を覆うように中央で切り取る（CSSの`cover`。`BackdropRules.Cover`、純粋関数）。伸び縮みさせない。
- 動画サンプルは、Resources/BackdropsのShader（オーロラ、星空、光の粒）で描く。時間（`_Time`）だけで動き、Textureを使わないため、PCの負荷が少ない。板の縦横比を`_Aspect`で渡す。
- 選んだファイルは、Projectのフォルダーの`Backdrops/`へ複製する（`<種類>-<GUID>.<拡張子>`）。元のファイルを移したり消したりしても背景が変わらないようにするため（方式設計11.10の、利用者の舞台を管理する単位として持つ考え方）。複製は別のThreadで行い、画面を止めない。利用者の元のファイルには触れない。
- 加えた画像と動画は、種類ごとの一覧に残し、あとから選び直せる（`UseFile`、利用者の指示、2026-12-30）。新しく加えたものを表示する。種類を変えても残り、サンプルに戻してから「画像」に戻すと、選び直さずに前の画像が出る。
- 画像と動画は1つずつ削除できる（`RemoveFile`）。Projectの複製を消し、表示中だったときは、残りのいちばん新しいものを出す。残りがなければ画像サンプルの最初を出す。利用者の元のファイルには触れない。再生中の動画はファイルを開いているため、先に止めてから消す。それでも消せなかった複製は、次の起動で、設定が指していない複製（アプリが付けた名前のものだけ）として消す（`StageBackdrop.PruneAsync`、`BackdropRules.Orphans`）。一覧は起動時にMain Threadで作るため、その後に加えたファイルを消すことはない。
- `stage-settings.json`の`backdrop`（6.3）に、種類、複製の名前、利用者が選んだときのファイル名（表示用）、サンプルのIdを保存する。複製の名前は`Backdrops/`の中の名前だけを受け付ける（`BackdropRules.IsCopyName`）。手で書き換えたファイルで、ほかの場所のファイルを読ませないため。
- 表示できないとき（複製がない、読めない、再生できない）は、夜の画像を出し、状態（`BackdropState.Problem`）に理由を持つ。選んだ種類は保存したまま残す。ファイルが戻れば次の起動で出る。
- 配信中も変えられる（方式設計11.9）。板の材質を替えるだけで、配信の映像の流れは止めない。

### 7.6 表示と非表示（方式設計11.16）

- 映像とアバターの枠は、利用者が配信の映像から隠せる（`FrameLayout.Hidden`）。`stage-settings.json`の`hidden`に保存し、次の起動でも隠したままにする。この項目がないファイルは、これまでどおり表示する。
- 映像を隠すと板を描かない。取り込みは続くため、表示に戻すとすぐに映る。取り込みを始め直しても、隠したままである。
- アバターを隠すと、VideoのAvatar Cameraを止める（`IAvatarCamera.SetShown`）。トラッキングとアバターの動きは続く。デスクトップマスコットは自分のカメラで描くため、隠れない。
- 終了時にはAvatar Cameraを表示に戻す。
- 配置編集は、ライブ画面と、配信画面編集（UI `stream-screen.md`）の2か所にある。どちらも同じ`Screens`を使い、確定した配置は`Layout`で両方に届く。

### 7.7 シーン（方式設計11.18）

`IStageScenes`が窓口、`SceneRules`が設定をどう変えるかを決める純粋関数、`StageScenes`が操作である。上限は20、名前は50文字まで。

切り替え（`Use`）の順：

1. `Changing`を知らせる。配置編集は、途中の編集を今のシーンで確定し、元に戻す記録を消す。
2. 今の配置と背景の選択を今のシーンへしまい、次のシーンのものを取り出す（`SceneRules.Switched`）。
3. 映像、アバターの枠、背景、部品に、次のシーンの配置を渡す。同じFrameの中で終えるため、混ざった映像は配信に出ない。
4. 0.5秒後に保存する（6.3）。

- 追加（`Add`）は、今のシーンの写しを最後に加えて、そこへ移る。削除（`Delete`）は、今のシーンなら隣（次、なければ前）へ移ってから消す。最後の1つは消せない（`Invalid`）。
- 背景は、選択だけをシーンごとに持つ。加えたファイルの一覧は共通なので、別のシーンで削除したファイルを選んでいたシーンは、画像サンプルになる。
- 一度も動かしていない映像の既定の位置も、切り替えるときに書く。`ConfigFileStore`は、なくなった項目を前のファイルから書き戻すため、書かないと前のシーンの位置が残る。
- 部品は`stream-parts.json`にシーンごとに持つ（配信用の部品詳細設計4章）。2つのシーンにある同じ部品（写しから始めたもの）は、位置だけを変え、描き直さない。
- 2つのファイルは別々に保存する。片方だけが保存されて終わったときは、次の起動で`stage-settings.json`のシーンに合わせる。

演出があるときは、1〜3を演出の裏で行う（7.8）。`Target`は最後に押したシーンで、押したときに変わる。`Current`は、入れ替わったときに変わる。追加と削除は、演出を出さずにすぐ行う。

ショートカット（方式設計14.27）：UIの`SceneShortcuts`が、シーンのキーをWindowsに登録し、押されたらメインスレッドで`Use`を呼ぶ。キーの登録と制限は、SEのショートカットと同じ（BGM/SE詳細設計8.3）。シーンが1つのときは登録しない（切り替え先がなく、ほかのアプリのキーを奪うだけになるため）。追加したシーンは、写し元のキーを引き継がない。

### 7.8 切り替えの演出（方式設計11.18）

`IStageTransitions`が窓口、`TransitionRules`が時間の計算と受け付けるファイルを決める純粋関数、`TransitionPlayer`が1つの演出を進める。

| 種類 | 進み方 | シーンが入れ替わる時 |
|---|---|---|
| なし（`none`） | すぐ切り替える | すぐ |
| フェード（`fade`） | 切り替える前の配信の画面の写しを、0.5秒で消していく | 始まり |
| 画像 | 0.3秒で現れ、とどまり、0.3秒で消える。全体は0.5〜5秒（既定1.5秒） | 真ん中 |
| 動画 | 1回再生する。30秒まで | 動画の中の時刻（既定は真ん中） |

- **置く場所**：毎Frame、一番手前の重なりより1つ前に置く。画面をすき間なくおおうように、縦横比を保って切り取る。
- **登録**：Data Rootの`Transitions/transition-<GUID>/`に、ファイルの写し、`transition.json`、動画の音の`sound.wav`を置く。画像はPNGとJPEG（64 MBまで）、動画はMP4とWebM（2 GBまで）。登録に失敗したときと削除したときは、Folderごと消す。使われている間で消せないときは、もう一度試す。
- **先に読み込む**：プロジェクトのシーンが使う演出は、読み込んだままにする。読み込めていないものは待たずに、シーンをすぐ切り替え、警告を記録する。動画の最初の絵が1秒来ないときも、おおわずに切り替える。
- **演出の途中で別のシーンを押したとき**：入れ替わる前なら、同じ演出のまま、最後に押したシーンになる。入れ替わった後なら、今の見た目からフェードで次へ移る。
- **長いFrame**：フェードと画像は、1 Frameで進める時間を0.1秒までとする。背景の画像の読み込みなどで1 Frameが長くなっても、フェードが飛ばない。
- **動画の音**：登録するときに、聞こえないように1回再生して読み取り、WAVにする。始まりと終わりは、1秒と全体の4分の1の短い方で、なめらかに上げ下げする。音量は登録ごとに−60〜+12 dB。再生は`ITransitionSounds`に頼み、ApplicationがAudioの`SoundCuePlayer`へつなぐ（BGM/SE詳細設計8.6）。
- **試す**（`Try`）：シーンを変えずに演出だけを出す。配信と録画にも映る。
- **削除**：選んでいたシーンは、フェードになる。

動画の形式は、試作で測って決めた（2026-12-31、1080p60、開発用のPC）。

| 形式 | 結果 |
|---|---|
| WebM（VP8、透過あり） | 使える。準備は約50 ms、最初の絵まで32 ms。Frameの時間は16.7 msのまま。透過は掛けられていない値（straight alpha）で来る |
| MP4（H.264） | 使える。準備は約230 ms（2回目は約100 ms）、最初の絵まで17 ms。Frameの時間は16.7 msのまま。透過はない |
| WebM（VP9） | Unityの`VideoPlayer`で開けない。登録を断る |
| MOV（ProRes、qtrle） | 開けない。受け付けない |
| WebMのOpusの音 | 絵は出るが、音は読めない。音なしで登録し、画面で伝える |
| Vorbis、AACの音 | 読める。速さは再生と同じで、再生の速さを上げても変わらない。そのため、登録に動画の長さと同じくらいかかる |

---

## 8. 主要Sequence

### 8.1 配置の編集（UI基盤詳細設計9.5）

1. ドラッグ中、UIは`PreviewLayout`を呼ぶ。`CaptureScreen`は板へ即座に反映する。保存しない。
2. ドラッグを終えると、UIは`CommitLayoutAsync`を呼ぶ。`CaptureScreen`は値を確かめて確定値とし、板へ反映し、保存を予約する。
3. 確定値は`Layout`で通知する。UIの枠はその値を表示する。
4. 確定を取り消す（元に戻す）とき、UIは以前の配置を確定として送る。Stageから見ると通常の確定と同じである。

### 8.2 値の確認

- 大きさが0以下、または数値でない配置は拒否し、`UserFacingException`（「この配置は使えません」）を返す。UIは元の配置へ戻す。
- `Order`は値のまま使う（大きいほど手前）。振り直さないため、UIが送った値と保存する値が一致する。

---

## 9. Thread / async

- すべてMain Threadで行う。`CommitLayoutAsync`は保存の予約だけを行い、すぐに完了する。保存の書き込みは`ConfigFileStore`が行う。

---

## 10. 設定

6.3の`stage-settings.json`。Capture Sourceの設定（選んだ機器、反転、開始していたか）は`capture-settings.json`へ保存する（Capture詳細設計10章）。

---

## 11. ログ・診断

- 起動時に、読み込んだ配置の件数と、既定に戻したかどうかをInformationで記録する。
- 保存の失敗はWarningで記録する（UIの設定と同じ扱い）。
- 配置の値は個人の情報を含まないため、Debugで記録してよい。
- 背景：ファイルを加えたときの大きさ（KB）、動画の大きさと長さ、表示できない理由をInformationかWarningで記録する。ファイル名は記録しない。

---

## 12. エラー処理・復旧

| 事象 | 扱い |
|---|---|
| `stage-settings.json`が壊れている | 退避して既定に戻し、Warningで記録する |
| 保存できない | Warningで記録する。配置は動作中は保たれる |
| 不正な配置の確定 | 拒否し、UIは元に戻す（8.2） |
| Capture SourceやVideoがない | StageServiceを登録しない。配置編集には何も出ない |
| 背景のファイルが読めない、大きすぎる、複製できない | `CrudResult`で失敗を返し、状態に理由を持つ。前の背景のまま。読めない複製は消す |
| 背景の複製がない、動画を再生できない | 夜の画像を出し、状態に理由を持つ（7.5） |
| 背景の複製を消せない | 警告を記録し、次の起動で消す（7.5） |

---

## 13. セキュリティとプライバシー

- 保存するのは配置の数値だけで、映像の内容は保存しない。
- 映像を出すかどうかはCapture Sourceの開始・停止に従う。Stageが勝手に映像を出すことはない。
- 背景の画像と動画は、利用者が選んだものだけをProjectのフォルダーへ複製する。保存のファイルの名前は`Backdrops/`の中だけを指せる（7.5）。動画の音は出さない。

---

## 14. テスト方針

| 種類 | 対象 |
|---|---|
| EditMode | `ScreenPlacementMath`（位置、大きさ、UV、上下の入れ替え、左右反転、重なり）、`StageSettings`の読み書きと既定（純粋関数と偽のStore） |
| EditMode | `CaptureScreen`：映像の変化で表示が切り替わる、確定で保存が予約される、不正な配置を拒否する |
| EditMode | ライト：既定、範囲に収める、0.3の強さの読み込み、保存したライトの読み込み（純粋関数）。位置と向き（既定のライトの向きと明るさ、顔へ向くこと、真上）、スポットの強さ。変えるとすぐにライトを作り直し、遅れて保存し、次の起動で読み戻す。環境光を掛け、終了時に戻す |
| EditMode | `AvatarFramingMath`：範囲の中心が枠の中心に、範囲の高さが枠の高さに写ること、身長によらないこと、既定の配置。`AvatarFrame`：アバターの有無で表示とカメラの写し方が切り替わる、確定で保存する、重なり順を固定する |
| PlayMode | 置いた映像が、Stream Render Targetの決めた位置に描かれること（画素を読み戻す） |
| EditMode | `StageViewMath`：視点の位置、回す向き、光線、画面上の位置、球の上の取っ手（当たる、外れる）。`StageView`：開くとカメラと描画先を作り、配信の描画先と別でStackに入らない、閉じると破棄する、ライトのドラッグが照明の設定を変える |
| PlayMode | ステージビューの案内の線が、配信の描画先に描かれないこと（画素を読み戻す、7.4.8） |
| EditMode | `BackdropRules`：切り取り、受け付けるファイル、複製の名前（ほかの場所を指さない）、表示する種類、最初のデモの種類の読み方、種類を変えてもファイルを残すこと、加えたファイルの一覧と選び直し、一覧より前の設定の読み方、削除で残りか画像サンプルに戻ること、消し残しの判定、画像サンプルの色。`StageBackdrop`：画像を複製して表示し、次の起動で読み戻す、前の画像を残して選び直せる、読めないファイルを拒んで複製を残さない、画像サンプルと動画サンプル（Shader）、削除、消し残しを次の起動で消す、複製がないときの夜の画像 |
| EditMode | `SceneRules`：切り替えで両方のシーンの内容が残る、引数を変えない、並べ替え、隣のシーン、手で書き換えたファイル、背景のファイルの共有。`StageScenes`：配置、部品、背景がシーンごとに残り次の起動でも戻る、途中の編集が元のシーンに入る、削除と上限、画像の複製はどのシーンも使わなくなるまで残る |
| EditMode | 演出：時間の計算、選択の決め方、受け付けるファイル、切り取り、音の上げ下げとWAV、登録の読み書き、進み方（入れ替わる時、途中で別のシーン、長いFrame、遅い動画） |
| PlayMode | 演出が配信の描画先で一番手前に出ること、フェードが前の画面から始まること、透過のWebMの再生、VP9を断ること（画素を読み戻す） |

---

## 15. 性能

- 板1枚に材質1つ。映像の更新はTextureの差し替えだけで、毎Frameの処理はない。
- 編集中の反映は板の`Transform`と材質の値の変更だけである。
- 背景の画像は選んだときと起動時に1回読む。動画は`VideoPlayer`が別に復号し、毎Frameの処理はない。動画サンプルはShaderだけで、CPUの処理はない。画像サンプルは選んだときに1回描く（夜と同じく約0.4秒）。ほかのシーンの背景は、起動時とシーンを変えたときに先に用意し、切り替えでは読まない（7.5）。その分、シーンごとの背景のテクスチャがメモリに残る（1920×1080の画像で約11 MB、待っている動画はそのFrame1枚と復号器）。

---

## 16. Directory / Namespace

```text
Assets/VirtualVessel/Stage/
├─ Runtime/                          VirtualVessel.Stage
│  ├─ StageService.cs
│  ├─ CaptureScreen.cs
│  ├─ StreamQuad.cs                  板と材質（CaptureScreenと部品が使う）
│  ├─ Parts/                         配信用の部品（配信用の部品詳細設計）
│  ├─ Resources/StreamParts/         部品のデザイン、書体とPanelの参照
│  ├─ StageSettings.cs               StageSettings, ScreenSettings, LightSettings
│  ├─ StageLightRig.cs               StageLightPlacement, StageLightRig（7.3）
│  ├─ StageView.cs                   StageView, StageViewMath, IStageViewItem, LightViewItem（7.4）
│  ├─ StageViewGuides.cs             案内の線のMesh
│  ├─ Resources/StageGuide.shader    案内の線のShader（光を受けない）
│  ├─ ScreenPlacementMath.cs        ScreenPlacementMath, StageDefaults
│  ├─ DefaultBackdrop.cs             仮の背景の画像と色（BackdropPalette）
│  ├─ Backdrop/                      IStageBackdrop, BackdropState, BackdropRules, BackdropSettings, StageBackdrop, BackdropPictures, BackdropVideo（7.5）
│  ├─ Scenes/                        IStageScenes, StageScene, SceneRules, SceneSettings, StageScenes（7.7）
│  ├─ Transitions/                   IStageTransitions, ITransitionSounds, TransitionRules, TransitionSettings, TransitionLibrary, TransitionPlayer, TransitionMedia, TransitionScreen, TransitionSound, VideoSoundReader, StageTransitions（7.8）
│  ├─ Resources/StreamTransition.shader 演出の板のShader（透明度あり、光を受けない）
│  ├─ Resources/Backdrops/          動画サンプルのShader（Aurora, Stars, Bokeh）
│  ├─ IAvatarSpawnPoints.cs
│  ├─ IFrameSource.cs                配置編集の窓口（UI基盤詳細設計9.8）
│  ├─ IStageLighting.cs              IStageLighting, StageLight, StageLighting, StageLightColors（7.3）
│  ├─ IStageView.cs                  IStageView, StageViewMarker, StageViewItems（7.4）
│  └─ Resources/StreamScreen.shader 光を受けない板のShader。切り抜きと反転を材質の値（_MainTex_ST）だけで表す。Buildに含めるためResourcesに置く
└─ Tests/
   ├─ EditMode/
   └─ PlayMode/
```

参照：Core、Diagnostics、ProjectData、Capture、Video。UIは参照しない。

---

## 17. 未決事項

| 項目 | 対応予定 |
|---|---|
| VP9のWebM、MOVの演出 | 要望が出た時点で。`VideoPlayer`とは別の読み取りが必要になる（7.8） |
| Stage Scene、Camera Point、Avatar Spawn Point | Stage Sceneの設計時。アバターが舞台の中に立つときに、アバターの枠（7.2）とどう合わせるかも決める |
| アバターを枠で切り抜く | 要望が出た時点で。Avatar Cameraを別のRender Targetに描いて重ねる必要がある（7.2） |
| 3Dの舞台の中のScreen Surface | Stage Sceneの設計時 |
| 3Dの舞台を背景にする | 3Dの舞台（glTF）の設計（レビュー待ち）で決める。7.5の板は、3Dの舞台がないときの背景として残す |
| 背景の動画の音を配信に出す | 要望が出た時点で。Audioの音源として扱う（CLAUDE.md 6章と同じ考え方） |
| 映像を配信に出さずに取り込みだけ続ける切り替え | 完了（2026-12-30）：配置の非表示（7.6） |
| 配置をProject / Profileへ移す | 完了（2026-10-27）：配置はProjectのものなので、`stage-settings.json`はProjectのフォルダーにある（Project Data詳細設計6章） |
| Stage Sceneの照明と利用者のライト | Stage Sceneの設計時。利用者のライト（7.3）を、Stage Sceneのライトに足すか、置き換えるかを決める |
| ステージビューで動かした位置の保存先 | Stage Sceneの設計時。Projectの舞台の設定か、Stageの定義か（7.4.7） |
| 移動、回転、大きさの取っ手 | Camera Point、Spawn Point、Screen Surfaceを編集するとき（7.4.5） |
| ステージビューに配信のカメラの印を描く | 完了（2026-11-23）：Videoの`IStreamOutput.Camera`から描く（7.4.6） |

---

## 18. 実装の順序

Capture → Stage → Video の流れの後半として、次の順に進める。各段階に、テストと、試すためのデモブランチを付ける。

1. Video：Main Camera、Stream Render Target、平面の映像の層、`IStreamPreviewSource`
2. Stage：Stream Screen、`IFrameSource`、`stage-settings.json`
3. Capture：`capture-settings.json`（選んだ機器、反転、開始していたか）
4. UI：ライブ画面（配信プレビューと配置編集）、セットアップ画面（Captureの設定）（`docs/<lang>/ui/screens/`）
