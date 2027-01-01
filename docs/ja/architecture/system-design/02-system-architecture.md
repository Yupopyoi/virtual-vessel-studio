# 2. システム全体方式

## 2.1 全体アーキテクチャ

本システムは、Unity Applicationを中心として構成する。

Unity内部に配信Runtimeの主要機能を配置し、Training、Generation、Analysis等については必要に応じてローカル外部Service / Processを利用する。

概念的な全体構成を以下に示す。

```mermaid
flowchart TB

    User["User"]

    subgraph Unity["Unity Application"]
        UI["UI"]

        Project["Project / Data Management"]

        Avatar["Avatar"]
        Tracking["Tracking"]
        Voice["Voice Runtime"]
        Audio["Audio"]
        Capture["Capture"]
        Stage["Stage"]
        Video["Camera / Video"]
        Streaming["Streaming"]

        VoiceLab["Voice Lab"]

        ExternalManager["External Service Manager"]
        Diagnostics["Logging / Diagnostics"]
    end

    subgraph External["On-Demand External Components"]
        Vox["VoxCPM2"]
        Analysis["Voice Analysis"]
        RVCTrain["RVC Training"]
        Future["Future External Service"]
    end

    User --> UI

    UI --> Project
    UI --> Avatar
    UI --> Tracking
    UI --> Voice
    UI --> Audio
    UI --> Capture
    UI --> Stage
    UI --> Video
    UI --> Streaming
    UI --> VoiceLab

    Tracking --> Avatar
    Voice --> Audio
    Capture --> Stage
    Audio --> Streaming
    Avatar --> Video
    Stage --> Video
    Video --> Streaming

    VoiceLab --> ExternalManager

    ExternalManager --> Vox
    ExternalManager --> Analysis
    ExternalManager --> RVCTrain
    ExternalManager --> Future

    Diagnostics -.observe.-> Avatar
    Diagnostics -.observe.-> Tracking
    Diagnostics -.observe.-> Voice
    Diagnostics -.observe.-> Audio
    Diagnostics -.observe.-> Capture
    Diagnostics -.observe.-> Video
    Diagnostics -.observe.-> Streaming
    Diagnostics -.observe.-> ExternalManager
```

図中の矢印は主に、

- 制御要求
- データの受け渡し
- 状態参照

を示すものであり、必ずしもクラス間の直接参照を意味しない。

### 採用理由

UnityをApplicationの中心へ置くことで、

- 3D Rendering
- Tracking
- Audio
- UI
- Streaming

等、配信中に連携する機能を同一Runtime上で扱える。

一方、Training等の重いSetup処理を外部Serviceへ分離することで、配信Runtimeへ不要なPython依存を持ち込まずに済む。

---

## 2.2 Unityと外部サービスの役割分担

UnityとExternal Serviceの責務を明確に分離する。

### Unity側

主に以下を担当する。

- Application Lifecycle
- UI
- Project管理
- Avatar
- Tracking
- Runtime Voice Conversion
- Audio Mixing
- GameCapture / SubScreenCapture等の映像入力
- Stage
- Camera
- Rendering
- Streaming
- Recording
- Diagnostics
- External Service Lifecycle管理

### External Service / Process側

主に以下を担当する。

- Voice Generation
- Voice Clone
- Voice Analysis
- RVC Training
- Dataset Processing
- Model Conversion
- その他Setup / Analysis系処理

### 基本原則

外部Serviceでしか実行できない処理を除き、配信中の主要Runtimeを外部Serviceへ依存させない。

### 採用理由

配信RuntimeとTraining環境を分離することで、

- Python環境障害
- External Service障害
- Dependency Error

等が発生しても、登録済みAssetによる通常配信への影響を抑えられる。

---

## 2.3 単一アプリUX・内部マルチサービス構成

利用者から見たシステムは単一Applicationとする。

内部的には、

- Unity Runtime
- VoxCPM2 Service
- Voice Analysis Service
- RVC Training Process

等、複数Processが存在してもよい。

ただし、通常利用者がそれらを個別に起動・停止する必要はない。

```mermaid
flowchart LR

    User["User"]

    App["VTuber Application"]

    Vox["VoxCPM2"]
    Analysis["Voice Analysis"]
    RVC["RVC Training"]

    User --> App

    App -->|"必要時のみ"| Vox
    App -->|"必要時のみ"| Analysis
    App -->|"必要時のみ"| RVC
```

通常UIでは、

- Port
- PID
- venv
- Python Command

等を表示しない。

例えばVoice Generationを開始した場合、

```text
音声生成サービスを準備しています
        ↓
利用可能
        ↓
音声生成
```

という利用者向け状態として表示する。

### 採用理由

内部構成が複雑でも、Applicationとしての利用方法まで複雑にする必要はない。

単一Application UXを維持することで、利用者の環境構築・運用負担を抑える。

---

## 2.4 モジュール分割方針

システム内部を責務単位のModuleへ分割する。

主要Moduleとして以下を想定する。

```text
Application
Project / Data
Avatar
Tracking
Voice
Audio
Capture
Stage
Video
Streaming
VoiceLab
Updates
ExternalServices
Diagnostics
UI
```

各Moduleは、自身の責務に必要な内部実装を管理する。

例えばAvatar Moduleであれば、

- Avatar Loading
- Avatar Runtime
- Skeleton
- Pose
- Expression
- Extension Motion

等を内部に持つ。

Tracking Moduleであれば、

- Provider
- Normalization
- Filtering
- Calibration

等を管理する。

Capture Moduleであれば、

- Capture Source
- GameCapture Adapter
- SubScreenCapture Adapter
- Capture State
- Capture Textureの受け渡し

等を管理する。

### Module分割原則

以下を基本とする。

1. 1つのModuleが複数機能の内部実装を直接管理しない。
2. 他Moduleの内部Classへ自由に依存しない。
3. 外部へ公開するInterfaceを限定する。
4. Module内部変更を他Moduleへ波及させない。
5. 巨大なGlobal Managerを作らない。

### 採用理由

すべてを1つのApplication Manager等へ集約すると、

- 責務が不明確になる
- Unit Testしにくくなる
- 変更影響範囲が大きくなる
- Claude Codeによる変更時にも対象範囲を判断しにくくなる

ためである。

---

## 2.5 モジュール間連携方式

Module間連携では、用途に応じて以下を使い分ける。

- Interface
- Data Contract
- Command
- Runtime State（現在状態と、その変化の通知）

Module内部の具体Classを直接参照することを基本とはしない。具体Classを知るのは、組み立てを行うApplication Moduleだけとする（本節「組み立て」）。

---

### Interface

他Moduleから機能を利用するための安定した境界として使用する。

例：

```text
IAvatarService
ITrackingSource
ITrackingProvider
ICaptureSources
IVideoCaptureSource
IAudioService
IStreamOutput
IStreamingService
```

### Data Contract

Module間でデータを受け渡す際に使用する。

例：

```text
TrackingFrame
TrackingOptions
ExpressionSignal
CaptureSourceInfo
CrudResult
```

### Command

利用者操作をRuntimeへ渡す。

UIは操作を`IUiCommand`として包み、その中で各ModuleのInterfaceのメソッドを呼ぶ。実行と失敗の報告（利用者向けの文と開発者向けのLog）は、UIの`CommandRunner`がまとめて行う。Moduleの側には、操作ごとのCommand Classを作らない。

### Runtime State

現在状態と、その変化を、UI、Diagnostics、他Moduleへ公開する。

Coreの`IReadOnlyObservable<T>`で公開し、受け手は値を読むか、変化を購読する。状態変化を知らせるためだけのEvent Classは作らない。

UIがModule内部変数を直接参照しない構成とする。

---

### Interfaceの持ち主

1. Interfaceは、その機能を提供する（実装する）Moduleが持つ。使う側は、そのModuleを参照する。UIも使う側の1つとして扱う。
2. UIが持つInterfaceは、UI自身が実装するもの、または画面の仕組みに属するもの（文言、ダイアログ、通知、Command、ショートカット）に限る。UIが使うためだけに、機能のInterfaceをUIへ置かない。
3. Interfaceと一緒に受け渡す型（状態、問題、設定の値、例外）は、そのInterfaceと同じModuleに置く。
4. 利用者向けの文言Keyを持つ失敗（`UserFacingException`）は、どのModuleからも投げられるよう、Coreに置く。
5. 下の層のModuleが、上の層の機能を必要とする場合に限り、下の層がInterfaceを持ち、上の層が実装する。

### 依存の向き

Module間の参照はUnityのAssembly Definitionで制限し、循環を作らない。上の層が下の層を参照し、逆向きの参照はしない。

```text
Application        すべてのModuleを参照し、組み立てる
  ↓
UI                 機能Moduleを参照する
  ↓
機能Module         Capture、Audio、Tracking、Avatar、Voice、Video、Stage、Streaming、VoiceLab、Updates
  ↓
ExternalServices、ProjectData
  ↓
Diagnostics        Log、性能の計測
  ↓
Core
```

機能Module同士では、以下の参照だけを許す。

| 参照する側 | 参照される側 | 用途 |
|---|---|---|
| Tracking | Capture | カメラ映像 |
| Avatar | Tracking | 観測 |
| Voice | Audio | 変換した声の出力 |
| Stage | Capture、Video | 取り込んだ映像、配信画面の層 |
| Streaming | Video | 配信する映像 |
| VoiceLab | Voice | 作った声の登録 |

これ以外の参照を足すときは、先に本節を更新する。この向きは、リポジトリの検査（`tools/ci/repo_checks.py`）がAssembly Definitionを読んで確かめる。

### Module別の主なInterface

| Module | 持つ主なInterface | 主な使う側 |
|---|---|---|
| Core | `IApplicationService`、`IFrameLoop`、`IReadOnlyObservable<T>`、`IMonotonicClock`、`ISystemClock`、`IMainThreadDispatcher` | すべてのModule |
| Diagnostics | `ILog`、`ILogProvider`、`IPerformanceMetrics` | すべてのModule |
| ProjectData | `IDataRoot`、`ICredentialStore`、`CrudResult` | Application、Streaming、各Module |
| ExternalServices | `IExternalProcessRunner` | VoiceLab |
| Capture | `ICaptureSources`、`IVideoCaptureSource`、`ICaptureDeviceSource` | Tracking、Stage、UI |
| Audio | `IAudioService`、`IAudioStage`、`IBgmPlayer`、`ISoundEffectPlayer`、`IAudioClipLibrary`、`IAudioPreview` | Voice、UI |
| Tracking | `ITrackingSource`、`ITrackingProvider`、`ITrackingRecordings` | Avatar、UI |
| Avatar | `IAvatarService`、`IAvatarLoader` | UI、Application |
| Voice | `IVoiceConversion`、`IVoiceTrial`、`IVoiceModelRepository` | UI、VoiceLab |
| Video | `IStreamOutput`、`IStreamScreenLayer`、`IAvatarCamera`、`IFrameSink`、`IStreamFrameReader`、`IStreamPreviewSource`、`IRecordingService`、`IDesktopMascot` | Stage、Streaming、UI |
| Stage | `IFrameSource`、`IStageLighting`、`IStageView`、`IAvatarSpawnPoints` | UI |
| Streaming | `IStreamingService` | UI |
| VoiceLab | `IVoiceLab`、`IVoiceLabLibrary`、`IVoiceLabSetup` | UI |
| Updates | `IAppUpdates` | UI |
| UI | `ILocalizer`、`IUiCommand`、`IDialogService`、`IFileDialog`、`INotificationService`、`IGlobalShortcuts` | UIの内部、Application |

各Interfaceの細かい約束（引数の意味、呼んでよいThread、返した値を持ち続けてよいか）は、各Moduleの詳細設計と、Source Code上のInterfaceの説明に書く。

### 組み立て

具体Classを生成し、Interfaceとして各Moduleへ渡すのは、Application Moduleの`ApplicationComposition`だけとする。生成の順番と依存を1か所で確認できるよう、自動探索（Reflection）は使わない。

各Serviceは`IApplicationService`を実装する。Hostが起動順に初期化し、逆の順番で終了する。

---

### 直接依存の抑制

例えばUIから、

```text
Button
  ↓
VrmAvatarLoader
```

のように具体実装を直接呼び出さない。

代わりに、

```text
Button
  ↓
Command
  ↓
Avatar ModuleのInterface
  ↓
内部実装
```

とする。

### 採用理由

UI、External Device、Automation等、異なる入力手段から同じ処理を再利用可能にするためである。

また、具体Classへの依存を減らすことで、内部実装変更の影響を限定する。

Interfaceを機能の持ち主に置き、依存の向きを揃えることで、機能Moduleは画面なしで使える（ショートカット、デスクトップマスコット、自動化、テスト）。新しいInterfaceの置き場所にも迷わない。

---

## 2.6 共通データ形式・抽象化方針

Module間で使用するデータは、特定のLibraryや外部OSS固有形式を可能な限り直接使用しない。

システム共通のData Contractへ変換してから利用する。

### Tracking

例えばMediaPipe固有のLandmark情報をAvatar Moduleへ直接渡さない。

```text
MediaPipe Data
      ↓
Tracking Provider
      ↓
TrackingFrame
      ↓
Avatar Module
```

### Avatar

VRMやFBX固有のBone構造をTracking Moduleへ公開しない。

```text
VRM / FBX
   ↓
Skeleton Mapping
   ↓
Common Avatar Bone
```

### Expression

VRM ExpressionやFBX BlendShapeをFace Tracking側で直接扱わない。

```text
Face Tracking
      ↓
Expression Signal
      ↓
Expression Mapping
      ↓
VRM / FBX
```

### Voice

RVC固有処理をAudio Mixer等へ露出させない。

```text
Audio Input
    ↓
IVoiceConverter
    ↓
Converted Audio
    ↓
Audio Processing
```

### Capture

GameCaptureUnityPluginやDXGI Desktop Duplication等の具体的なCapture実装を、StageやVideo Moduleへ直接露出させない。

```text
Capture Board / DXGI Desktop Duplication
      ↓
Capture Adapter
      ↓
IVideoCaptureSource
      ↓
Capture Texture
      ↓
Stage Module
```

Capture Sourceは映像だけを提供する。ゲームの音（Capture Boardの音声入力、このPCのゲームの音）はCaptureを通さず、Audio Moduleが機器やプログラムから直接取る（12.16）。どの映像とどの音が同じゲームかは、Setup画面が対応づける。

Capture Sourceは映像取得のみを担当し、取得映像をStage上のどこへ表示するかはStage Module、最終映像をどのように配信・録画するかはVideo / Streaming Moduleの責務とする。

### Streaming

配信Service固有処理をRenderingへ露出させない。

```text
Render / Audio
      ↓
Encoder
      ↓
Encoded Stream
      ↓
IStreamPublisher
```

---

### 共通データ形式の原則

共通Data Contractは、

- Model Format
- Tracking Library
- Voice Engine
- Capture Backend
- Streaming Service

等の具体技術から可能な限り独立させる。

また、必要に応じて、

- Timestamp
- Confidence
- State
- Version

等を含める。

### 採用理由

外部Libraryの型をそのままModule境界で利用すると、そのLibraryを変更した際に多数のModuleを変更する必要がある。

具体技術から共通表現へ一度変換することで、変更範囲を限定する。
