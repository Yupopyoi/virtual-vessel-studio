# Video 詳細設計

## 1. 目的

本書は、Video Moduleの詳細設計を定義する。Video Moduleは、Main Cameraと、Stageが決めた画面の内容から、配信用の映像（Stream Render Target）を作る。

対象は以下とする。

- Main Camera（Persistent Sceneにあり、アプリ全体で1つ、方式設計10.3）
- Stream Render Target（配信、録画、プレビューで共通の映像源、方式設計10.5、10.6）
- 配信画面に平面で置く映像の層（Stream Screen Layer）。Stageが中身を置く
- アプリ内プレビューへの映像と数値（`IStreamPreviewSource`、UI基盤詳細設計9.9）
- 映像のフレームレートの目標と計測

次は本書の対象外とし、後続の設計で扱う。

- Video Encoding、録画、配信（方式設計10.7〜10.10）
- アバター用の層（アバターの設計時に追加する。7.2）
- Camera Pointへの移動と切り替え（Stage Sceneの設計と合わせて扱う。方式設計10.4、11.5）
- Diagnostic Camera（方式設計5.17）
- 解像度とフレームレートを利用者が変える画面（配信設定の設計時）

関連する方式設計：

- 10.3 カメラ管理方式
- 10.5 映像生成方式
- 10.6 プレビュー表示方式
- 10.23 Capture映像のStage連携方式
- 15.5 映像リアルタイム性能

### 全体像

```mermaid
flowchart LR
    subgraph Stage["Stage Module"]
        Env["舞台（背景）"]
        Screens["Stream Screen<br/>（Capture映像の平面配置）"]
    end

    subgraph Video["Video Module"]
        Main["Main Camera<br/>（Base）"]
        ScreenCam["Screen Camera<br/>（Overlay、正射影）"]
        RT["Stream Render Target"]
        Preview["StreamPreviewSource"]
    end

    Env --> Main
    Screens --> ScreenCam
    Main --> RT
    ScreenCam --> RT
    RT --> Preview
    Preview --> UI["UI：StreamPreview"]
    RT --> Encoder["読み出しとEncoder・録画（録画詳細設計）"]
```

---

## 2. 責務

| 責務 | 担当 |
|---|---|
| Main Cameraの設定（描画先、描く層、背景色） | Video |
| Stream Render Targetの作成、作り直し、解放 | Video |
| 層ごとのカメラの重ね順（舞台、平面の映像、アバター） | Video |
| 平面の映像の層の座標系（配信画面の0〜1）を提供する | Video |
| 層に何を置くか（どのCapture映像を、どこに、どの順で） | Stage |
| 配置の保存と編集の受け付け | Stage（`IFrameSource`） |
| プレビューの表示 | UI（`StreamPreview`） |
| 映像のフレームレートの計測と診断 | Video |

---

## 3. Module境界

- VideoはCaptureを参照しない。Capture映像は、Stageが平面の映像の層へ置いたものとして描く。
- UIとの窓口（`IStreamPreviewSource`、`IRecordingService`、`IDesktopMascot`）はVideoが持ち、UIがVideoを参照して使う（方式設計2.5）。VideoはUIを参照しない。
- StageはVideoの公開Contract（`IStreamOutput`、`IStreamScreenLayer`）を使う。VideoはStageを参照しない。
- Unityの`Camera`と`RenderTexture`はVideoの内部に閉じる。外へは`Texture`（読み取り用の映像）と、平面の映像の層の`Transform`だけを出す。

---

## 4. 主要ClassとInterface

| 名前 | 種類 | 概要 |
|---|---|---|
| `VideoService` | Class（`IApplicationService`） | Main CameraとStream Render Targetを用意し、毎Frameの計測を行う |
| `IStreamOutput` | Interface | 配信映像（`Video`）、大きさ、平面の映像の層 |
| `IStreamScreenLayer` | Interface | 平面の映像を置く場所。配信画面を0〜1で表す`Transform`と、描く層の番号 |
| `StreamPreviewSource` | Class（`IStreamPreviewSource`） | プレビューへの映像と数値 |
| `VideoSettings` | Class | 解像度と目標フレームレート |
| `StreamFrameMeter` | Struct | 実際のフレームレートを数える（純粋） |
| `ScreenLayerMath` | Static Class | 正射影カメラの大きさと、0〜1の座標の変換（純粋関数） |

---

## 5. Public API

```csharp
public interface IStreamOutput
{
    IReadOnlyObservable<Texture> Video { get; }   // Stream Render Target。解像度が変わると別のTextureになる
    VideoSize Size { get; }                       // 配信映像の大きさ（既定1920×1080）
    IStreamScreenLayer Screens { get; }
    int AvatarLayer { get; }                      // アバターに使うUnityの層（Avatar）。起動前は-1
    StreamCameraPose? Camera { get; }             // Main Cameraの位置、向き、縦の画角、縦横の比。起動前はnull
}

public interface IAvatarCamera
{
    void SetFraming(AvatarFraming? framing);      // アバターの写し方（7.6）。nullでMain Cameraに合わせる
    void SetShown(bool shown);                    // 配信の映像にアバターを描くか（Stage詳細設計7.6）。既定は描く
}

public interface IStreamScreenLayer
{
    // 子のlocalPositionで、x：左0〜右1、y：上0〜下1が配信画面になる。zが小さいほど手前に描く。
    Transform Root { get; }
    int Layer { get; }                            // 子のGameObjectに設定するUnityの層
    void SetAvatarDepth(float? z);                // アバターが立つ奥行き。zがこれより小さい子はアバターの前、ほかは後ろ。nullは全部後ろ（既定）
}

public readonly struct VideoSize
{
    public int Width { get; }
    public int Height { get; }
}
```

- `IStreamScreenLayer.Root`の子に置いた物は、2つのScreen Cameraだけが描く。置く物の`layer`は`Layer`にする。
- 平面の映像の層は、舞台の上に、アバターの後ろと前に分けて描く（7.2）。
- Avatarは、アバターの全部の部分に`AvatarLayer`を設定する。Avatar Cameraだけが描くようにするため。CompositionがAvatarへ渡す（Avatar詳細設計3章）。
- `Camera`は、ステージビューが配信のカメラの印を描くために読む（Stage詳細設計7.4.6）。読むだけで、Main Cameraを動かす窓口ではない。アバターの枠で写すときのAvatar Cameraの位置（7.6）は含まない。

---

## 6. Data Model

### 6.1 VideoSettings

```csharp
public sealed class VideoSettings
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int TargetFrameRate { get; set; } = 60;
    public string QualityLevel { get; set; }     // 描くUnityのQuality Level（6.3）。nullなら変えない（テスト）
    public Color BackgroundColor { get; set; }   // 舞台がないときの背景（既定は暗い紺）
    public Vector3? CameraPosition { get; set; } = (0, 1.25, -1.9);   // Main Cameraの初めの位置（7.5）。nullなら動かさない
    public float? CameraFieldOfView { get; set; } = 30;               // 縦の画角（度）。nullなら変えない
}
```

- 解像度は、ProjectのStreaming Profileの`width`と`height`から起動時に決める（録画詳細設計10章）。描画の品質が軽量なら、同じ縦横比で縦720に下げる（6.3）。ほかの値は保存しない。
- 解像度は16:9に限らない。プレビューと配置編集は、`Size`の縦横比に従う。

### 6.2 Stream Render Target

| 項目 | 値 | 理由 |
|---|---|---|
| 形式 | `ARGB32`、sRGB | 色空間がLinearのため。sRGBでないとプレビューが白っぽくなる（UI基盤の試作で確認） |
| 深度 | 24bit | 舞台とアバターの3D描画のため |
| MSAA | なし（初期） | 計測してから決める（17章） |
| 名前 | `StreamRenderTarget` | Frame Debugger等で見分けるため |

### 6.3 描画の品質

PCのGPUに合わせて、描画の重さを2段から選ぶ。内蔵GPU（Intel UHD Graphics、Core i5-10210U、メモリ8GB）のノートPCでは、標準の描画でGPUが1フレームに約95msかかり、10fpsも出なかった（利用者の報告、2026-12-28）。

| 段 | Unityの`Quality Level` | 描画設定 | 配信映像 |
|---|---|---|---|
| 標準（`Standard`） | `PC` | `PC_RPAsset`、`PC_Renderer`：SSAO、影2048・4段・ソフト、追加ライトの影 | Streaming Profileのまま |
| 軽量（`Light`） | `Light` | `Light_RPAsset`、`Light_Renderer`：SSAOなし、影1024・1段・ソフトなし、追加ライトの影なし | 縦720（同じ縦横比、幅は偶数）。それより小さければそのまま |

- 軽量に入れるものは、そのノートPCで1つずつ切って測った結果で決めた（検証用ビルド、2026-12-28）。何も切らないと約10fps（GPU約95ms）、720pで約18fps（約50ms）、SSAOなしで約25fps（約38ms）、影を軽くして約12fps（約80ms）。3つを合わせ、後処理・HDR・深度と不透明のコピーも切ると60fps（約11ms）になった。後処理、HDR、コピー、目標30fpsは、どれも速くならなかったので、見た目を変えないよう軽量でも残す。
- 段は描画設定のAssetを書き換えず、`QualitySettings.SetQualityLevel`で切り替える。EditorのPlay中にAssetを書き換えると、Projectに保存されてしまうためである。`VideoService`が起動時に切り替え、止まるときにProjectの段へ戻す。
- 選択は「自動」「標準」「軽量」で、このPCの設定フォルダーの`video-quality-settings.json`の`quality`に保存する（`VideoQualitySettings`。GPUはPCごとに違うので、Projectには入れない）。自動は保存しない（`null`）。知らない値は自動として読む。
- 自動は、GPUの名前（`SystemInfo.graphicsDeviceName`）で内蔵GPUなら軽量にする（`VideoQuality.IsIntegratedGpu`）。Intelは、Arcの後に`A`か`B`と3桁の数字が続く単体GPU（A770、B580）以外を内蔵とする。AMDのRadeonは、RX、Pro、R5〜R9、HDと4桁の数字が続く単体GPU以外を内蔵とする。Windowsのソフトウェア描画（Microsoft Basic Render Driver）も軽量にする。ほかの名前（NVIDIAや知らない名前）は標準のまま。Unityが返すGPUのメモリは内蔵GPUの共有メモリを含む（メモリ8GBのPCで3961MB）ため、メモリでは見分けない。
- 品質は起動時に1度決める（`VideoQualityChoice.Active`）。配信映像の大きさを、起動時に録画と配信へ渡すためである。設定画面で選び直すと、すぐ保存し、次の起動から反映する（設定画面18章）。
- 決めた品質と、自動ならこのPCで何になるかを、起動時にログに書く。
- 決めた品質と、自動ならこのPCで何になるかを、起動時にログに書く。
- 軽量では、トラッキングの設定をまだ保存していないProjectは、手を使わずに始める（Tracking詳細設計10章）。上のノートPCでは、軽量でトラッキングなし42〜51fps、トラッキングあり31〜38fpsで、そのときメインスレッドは約26msかかった（2026-12-29）。

---

## 7. State / Lifecycle

### 7.1 VideoService

- Optional のApplication Serviceとし、Logging、性能計測の後に起動する。Persistent SceneのMain Cameraが必要なため、Compositionは`ApplicationBootstrap`が渡すMain Cameraがあるときだけ登録する。
- 起動時に、Stream Render Targetを作り、Main Cameraを設定し（既定の位置、7.5を含む）、Screen CameraとAvatar Cameraを作る。目標フレームレート（`Application.targetFrameRate`、VSyncはオフ）を設定する。
- 毎Frame、`IFrameLoop`で実際のフレームレートを数え、約1秒ごとにプレビューの数値を更新する。
- 終了時は、Main Cameraの描画先を外し、描く層、位置、画角を元に戻し、Screen Camera、Avatar Camera、Stream Render Targetを破棄する。Main Camera自体はSceneの物なので破棄しない。

### 7.2 カメラの重ね順

UniversalRenderPipelineのCamera Stackで、層ごとに描く。

| 順 | カメラ | 種類 | 描く物 | 消去 |
|---|---|---|---|---|
| 1 | Main Camera | Base、透視投影 | 舞台（下の2つの層以外） | 背景色 |
| 2 | Screen Camera | Overlay、正射影 | 平面の映像の層（`StreamScreens`）のうち、アバターより後ろ | なし |
| 3 | Avatar Camera | Overlay、Main Cameraと同じ位置と画角。アバターの枠があればその写し方（7.6） | アバターの層（`Avatar`） | 深度だけ |
| 4 | Front Screen Camera | Overlay、正射影。アバターの前に映像があるときだけ動かす | 平面の映像の層のうち、アバターより前 | 深度だけ |

- アバターは、平面の映像の重なり順の中に1つとして入る（利用者の報告、2026-12-30：重なり順の一覧でアバターだけ動かせなかった）。それまでは、平面の映像は全部アバターの後ろに出していた（利用者の決定、2026-10-17）。
- 2つのScreen Cameraは同じ層を見て、描く距離の範囲だけを分ける：1つはアバターの奥行きから奥、もう1つはそこから手前（`ScreenLayerMath.Split`、純粋関数）。映像は奥行き（z）を変えるだけで前後が入れ替わり、Unityの層は1つで足りる。
- アバターの前に映像がないとき、Front Screen Cameraは止める。URPは止めたOverlayのカメラをStackから外すので、描く量は前と同じである。
- 2つのScreen CameraはMain Cameraの子にしない。正射影で原点に置き、配信画面の範囲だけを描く。Main Cameraが動いても平面の映像は動かない。
- Unityの層`StreamScreens`と`Avatar`をProject設定に追加する。Main Cameraはどちらも描かない。
- Avatar CameraはMain Cameraの子とし、舞台のカメラと同じ所からアバターを見る。画角と描く距離の範囲は毎FrameMain Cameraに合わせる。URPのOverlayのカメラは既定で深度を消去する（この設定はCodeからは読み取り専用）。そのため、舞台の深度がアバターを隠すことはない。
- Main CameraがStream Render Targetへ描くため、アプリのウィンドウへ描くカメラがなくなる。ウィンドウに描くカメラがないと、その上に描くUIが表示されない。そのため、何も描かずに消去だけするWindow Camera（描く層なし、黒で消去）を置く。

### 7.3 平面の映像の層の座標

- Screen Cameraは原点から+Zを向き、正射影の高さを1とする。幅は縦横比（例：16:9なら1.78）。
- Screen CameraとAvatar Cameraの縦横比は、配信の大きさ（`Size.Aspect`）に固定する。Overlayのカメラは、描画先ではなくウィンドウの縦横比を使うためである。ウィンドウをタスクバーの残る大きさにしてからは16:9でなくなり、平面の映像が枠より細く描かれた（利用者の報告、2026-11-15）。
- `Root`は、左上が(0, 0)、右下が(1, 1)になるよう、位置と拡大率（xは縦横比、yは-1）を設定する（`ScreenLayerMath`、純粋関数）。
- 置く物は、`localPosition.z`で重なりを決める。Stageは重なり順の大きい映像ほど小さいzにする。

### 7.4 解像度の変更

- `VideoSettings`の解像度が変わったら、新しいStream Render Targetを作ってMain Cameraへ設定し、`Video`を新しいTextureにしてから古いものを解放する。プレビューは`Video`の変化で差し替える。
- 現在は起動時の値だけを使う（変更する画面は後続）。

### 7.5 カメラの既定の位置

- Camera Pointができるまでは、Main Cameraを(0, 1.25, -1.9)に置き、+Zを向け、縦の画角を30°とする。既定のSpawn Point（原点、Stage詳細設計7.1）に立つアバターの前で、上半身が収まる。画角を狭くするのは、顔に寄ったときの広角のゆがみを避けるため。
- 値は`VideoSettings`に持つ。nullならSceneのとおりにする。元の値は終了時に戻す。

### 7.6 アバターの写し方（Avatar Camera）

- Stageが、アバターの枠（Stage詳細設計7.2）から求めた写し方を`IAvatarCamera.SetFraming(AvatarFraming? framing)`で渡す。nullなら、Main Cameraと同じ位置と画角で写す（7.2）。
- `AvatarFraming`は、カメラのWorldの位置と向きと、距離1での投影の左右上下（中心をずらした透視投影）を持つ。
- 写し方があるときは、Videoが毎Frame、Avatar CameraのWorldの位置と向きと、`projectionMatrix`（`Matrix4x4.Frustum`。near 0.05 m、far 20 m）を設定する。Avatar CameraはMain Cameraの子のままにする。Main Cameraが動いても、毎Frame設定し直すので写し方は変わらない。
- 写し方を外すときは、`ResetProjectionMatrix`で投影を元に戻し、Main Cameraに合わせる動きに戻る。
- 舞台、背景、平面の映像はMain CameraとScreen Cameraが写すので、変わらない。

---

## 8. 主要Sequence

### 8.1 起動からプレビューまで

1. `ApplicationBootstrap`がPersistent SceneのMain CameraをCompositionへ渡す。
2. `VideoService.InitializeAsync`：Stream Render Targetを作り、Main Cameraの`targetTexture`に設定する。描く層から`StreamScreens`を外し、背景色で消去する。
3. 2つのScreen CameraとAvatar Cameraを作り、Main CameraのCamera Stackへ加える。
4. `StageService`（Stage詳細設計）が`IStreamScreenLayer.Root`の下へ平面の映像を置く。
5. UIの`StreamPreview`が`StreamPreviewSource.Video`を表示する。配信と同じTextureなので、見えている物がそのまま配信される。

---

## 9. Thread / async

- カメラ、Render Target、数値の更新は、すべてMain Threadで行う。
- 描画はUnityの描画Loopに任せ、Videoは毎Frameの描画を呼ばない。

---

## 10. 設定

6.1の`VideoSettings`を`VideoService`の生成時に渡す。解像度はStreaming Profileから取る（録画詳細設計10章）。設定画面の描画のCardで、一覧から解像度（1280×720、1600×900、1920×1080、2560×1440）とフレームレート（30、60 fps）を選ぶ（`VideoFormats`、利用者の決定、2026-12-30）。Profileを書くのは録画のサービスなので、`RecordingService`が`IVideoFormat`として保存し、次の起動から反映する。今の起動の録画と配信は、起動時の値のまま。描画の品質（6.3）は、`VideoService`の前に設定フォルダーから読み、解像度と`QualityLevel`を決める。

---

## 11. ログ・診断

- 起動時に、解像度、目標フレームレート、色空間、Stream Render Targetの形式をInformationで記録する。
- 性能計測：

| Metric | 種類 | 内容 |
|---|---|---|
| `Video/FrameInterval` | Timer | Frameの間隔（実際のフレームレートの元） |
| `Video/Frames` | Counter | 描いたFrame数 |

- プレビューの数値（`PreviewStats`）：実際のフレームレート（約1秒ごと）、目標フレームレート、解像度。ビットレートはEncoderができるまで`null`。

---

## 12. エラー処理・復旧

| 事象 | 扱い |
|---|---|
| Main Cameraが渡されない | VideoServiceを登録しない。プレビューは「映像がありません」と表示する |
| Stream Render Targetを作れない | 起動に失敗したOptional Serviceとして記録する。他の機能は止めない |
| Main Cameraが破棄された | 次のFrameで検出し、Errorを記録してプレビューの映像を外す |

---

## 13. セキュリティとプライバシー

- 配信映像はProcessの外へ出さない（Encoderができるまで）。プレビューはアプリ内だけで表示する。
- Diagnostic Camera等の開発用の映像を、Stream Render Targetへ描かない（方式設計5.18）。

---

## 14. テスト方針

| 種類 | 対象 |
|---|---|
| EditMode | `ScreenLayerMath`（0〜1の座標、縦横比）、`StreamFrameMeter`（純粋関数） |
| PlayMode | 平面の映像の層に置いた色付きの板が、Stream Render Targetの正しい位置に描かれること（画素を読み戻す）。Main Cameraが背景色で消去すること |
| PlayMode | 終了時に描画先が外れ、作った物が破棄されること |
| PlayMode | 写し方を渡すと、アバターの層に置いた物が、枠の位置に描かれること（画素を読み戻す）。外すとMain Cameraに合わせて描かれること |

---

## 15. 性能（方式設計15.5）

- Overlayカメラ1台分の描画が増える。平面の映像は板が数枚のため軽い。
- Stream Render Targetは1920×1080で約8MB（色）＋深度。
- 内蔵GPUでは、SSAOと解像度がいちばん重い（6.3の計測）。軽量の段では、そのノートPCで42〜51fps（トラッキングなし）になった（6.3）。
- フレームレートは`Video/FrameInterval`で計測する。目標を下回る状態はプレビューの表示（警告）で分かる。

---

## 16. Directory / Namespace

```text
Assets/VirtualVessel/Video/
├─ Runtime/                         VirtualVessel.Video
│  ├─ IStreamOutput.cs              IStreamOutput, IStreamScreenLayer, VideoSize
│  ├─ VideoSettings.cs
│  ├─ VideoFormat.cs                VideoFormat, VideoFormats, IVideoFormat
│  ├─ VideoQuality.cs               VideoQualityLevel, VideoQualitySettings, VideoQuality, IVideoQuality, VideoQualityChoice
│  ├─ VideoService.cs
│  ├─ Recording/                    録画（録画詳細設計16章）
│  ├─ IStreamPreviewSource.cs        IStreamPreviewSource, PreviewStats
│  ├─ StreamPreviewSource.cs
│  ├─ StreamFrameMeter.cs
│  └─ ScreenLayerMath.cs
└─ Tests/
   ├─ EditMode/
   └─ PlayMode/
```

参照：Core、Diagnostics、ProjectData（Streaming Profileの保存）、URP。

---

## 17. 未決事項

| 項目 | 対応予定 |
|---|---|
| 配信 | 完了：[Streaming詳細設計](streaming.md)（Encoderと録画は録画詳細設計） |
| 解像度とフレームレートの変更画面 | 配信設定の設計時 |
| アバター用の層 | 完了：Avatar Cameraとアバターの層（`AvatarLayer`、7.2） |
| MSAA、HDR | 計測してから。HDRは、内蔵GPUのノートPCで切っても速くならなかった（6.3） |
| 映像ごとにアバターの前後を選ぶ | 要望が出た時点で（7.2） |

---

## 18. 実装の順序

Stageの詳細設計の18章にまとめる。
