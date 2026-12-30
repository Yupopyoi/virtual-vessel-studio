# 11. ステージ管理方式

## 11.1 基本方針

ステージ管理機能では、VTuber配信時に使用する3D背景、照明、カメラ配置情報、アバター配置位置等を管理する。

本システムでは、アバター、トラッキング、音声処理、UI等のシステム本体と、配信時に使用するステージ環境を分離する。

ステージはUnity Sceneとして管理し、必要に応じてAdditive Load / Unloadする。

### 採用理由

アバターやトラッキング等とステージを同一Sceneへ配置すると、ステージ変更時にシステム本体まで再生成される可能性がある。

そのため、

**VTuberシステム本体**

と

**配信時の舞台**

をScene単位で分離する。

これにより、アバターやトラッキング状態を維持したままステージのみを変更可能とする。

---

## 11.2 Scene構成方式

Unity Sceneを大きく以下の2種類に分類する。

### Persistent Scene

アプリケーション実行中、原則として読み込み状態を維持するScene。

以下のようなシステム本体を配置する。

- Application管理
- Avatar Manager
- Tracking
- Voice Runtime
- Camera
- UI
- Streaming
- Audio管理

### Stage Scene

配信時の舞台として使用するScene。

以下のようなステージ固有要素を配置する。

- 背景オブジェクト
- 建物
- 家具
- 小物
- Lighting
- Environment
- Camera Point
- Avatar Spawn Point
- ステージ固有演出

```mermaid
flowchart TB

    subgraph Persistent["Persistent Scene"]
        App["Application"]
        Avatar["Avatar"]
        Tracking["Tracking"]
        Voice["Voice"]
        Camera["Main Camera"]
        UI["UI"]
    end

    subgraph Stage["Stage Scene"]
        Environment["Environment"]
        Lighting["Lighting"]
        CameraPoints["Camera Points"]
        SpawnPoints["Avatar Spawn Points"]
        Effects["Stage Effects"]
    end

    Persistent --- Stage
```

### 採用理由

Sceneの役割を明確に分けることで、

- ステージ変更
- アバター変更
- トラッキング再初期化
- UI状態
- 音声状態

等を互いに独立して扱いやすくする。

---

## 11.3 Stage Scene読み込み方式

Stage SceneはAdditive LoadによってPersistent Sceneへ追加する。

ステージ切り替え時には、原則として以下の処理を行う。

1. 新しいStage Sceneの読み込み
2. Stage情報の取得
3. Camera Point等の初期化
4. Avatar Spawn Pointの確認
5. 新しいStageの表示開始
6. 旧Stage SceneのUnload

必要に応じて、旧Stageを破棄する前に新Stageを読み込むことで、切り替え中の無表示時間を抑える。

### 採用理由

通常のScene切り替えによってPersistent Sceneまで破棄すると、アバターや音声等を再初期化する必要が生じる。

Additive Loadを使用することで、システム本体を維持したまま舞台だけを交換できる。

---

## 11.4 Stage定義方式

Stage Sceneには、そのSceneを本システム上でステージとして扱うための情報を持たせる。

概念的に以下の情報を管理する。

```text
Stage
├─ StageId
├─ DisplayName
├─ Version
├─ Camera Points
├─ Avatar Spawn Points
├─ Environment Settings
└─ Stage-specific Settings
```

ステージ管理機能はScene内部の任意GameObjectを直接探索するのではなく、Stage Root等の明示的な入口からステージ情報を取得する。

### 採用理由

Scene内を名前検索等によって探索すると、

- GameObject名変更
- 階層変更
- オブジェクト追加

によってステージ読み込み処理が壊れやすい。

Stageとして必要な情報を明示的に登録することで、Scene内部構造への依存を減らす。

---

## 11.5 Camera Point管理方式

Stage SceneにはMain Cameraの配置候補となるCamera Pointを配置する。

Camera Pointは少なくとも以下を保持可能とする。

- ID
- 表示名
- Position
- Rotation
- Field of View

必要に応じて追加のカメラ設定を保持可能とする。

Main Camera自体はPersistent Scene側に存在し、選択されたCamera Pointの情報を利用して配置する。

### 採用理由

Stage SceneごとにCameraを生成するのではなく、配置情報のみをStage側へ持たせることで、映像出力Pipelineは常に同一のMain Cameraを利用できる。

これにより、Camera切り替えとStreaming処理を分離できる。

---

## 11.6 Avatar Spawn Point管理方式

Stage Sceneには、アバターを配置する基準位置としてAvatar Spawn Pointを設定可能とする。

Spawn Pointは少なくとも以下を保持する。

- ID
- 表示名
- Position
- Rotation

将来的な複数人対応を考慮し、1つのStageに複数のSpawn Pointを配置可能とする。

例：

```text
Stage
├─ SpawnPoint_A
├─ SpawnPoint_B
└─ SpawnPoint_C
```

初期実装では1つのみ使用してもよい。

### 採用理由

アバター位置をStageごとの固定座標としてコードへ直接記述すると、ステージ追加のたびにプログラム修正が必要になる。

Spawn PointとしてStage側へ定義することで、ステージ制作者がUnity Editor上で配置を調整できる。

また、複数Spawn Pointを許容することで、将来的な複数アバター対応にも備える。

---

## 11.7 Lighting・Environment管理方式

照明や環境表現については、原則としてStage Scene側で管理する。

対象例：

- Directional Light
- Point Light
- Spot Light
- Environment Lighting
- Skybox
- Reflection Probe
- Fog
- Post Processing関連設定

ただし、アプリケーション全体で統一して管理すべき描画設定についてはPersistent側または共通Rendering設定で管理する。

### 採用理由

照明はステージの見た目そのものを構成する要素であり、ステージごとに異なる。

一方で、Render Pipeline設定等まで各Stageが自由に変更すると、Stage切り替え時に描画条件が大きく変化し、互換性問題が発生しやすい。

そのため、

**ステージ演出として変更すべきもの**

と

**システム全体で統一すべき描画設定**

を分離する。

---

## 11.8 ステージ固有演出

Stage Sceneには必要に応じてステージ固有演出を持たせることができる。

例：

- ライト点灯
- パーティクル
- 背景アニメーション
- オブジェクト移動
- 天候表現

ただし、ステージ固有スクリプトからAvatar Runtime、Tracking Runtime等を直接操作することは避ける。

必要な連携は、公開されたイベントや制御インターフェイスを介して行う。

### 採用理由

Stage固有スクリプトからシステム内部へ自由にアクセスできる構造にすると、Stage追加によってシステム本体が壊れる可能性がある。

特に将来的にユーザー作成Stage等を扱う場合、依存関係の制限が重要となる。

---

## 11.9 ステージ切り替え方式

配信中でもStageを切り替え可能とする。

Stage切り替え中も可能な限り以下を維持する。

- Avatar Runtime
- Tracking
- Voice Runtime
- Streaming
- Main Camera
- UI

必要に応じて画面フェード等の演出を利用可能とする。

### 採用理由

Stage切り替えを配信機能停止と結びつけると、背景変更だけのために音声やStreamingまで再初期化する必要が生じる。

Stageを独立した単位として扱うことで、配信を継続したまま舞台のみを変更できる。

---

## 11.10 ステージデータ管理方式

ユーザーが追加したStageについては、本システムが管理可能な単位で登録する。

概念的には以下のような情報を管理する。

```text
Stages/
└─ <StageId>/
    ├─ Stage Data
    ├─ stage-profile.json
    └─ thumbnail.png
```

具体的なUnity SceneやAssetBundle等の配布・読み込み方式については詳細設計で決定する。

### 採用理由

Stageを単なるUnity Sceneファイルとして扱うだけでは、

- 表示名
- バージョン
- サムネイル
- 対応アプリバージョン
- 作者情報

等の管理が難しい。

そのため、Stageを本システム上の管理対象として扱う。

---

## 11.11 SetupとRuntimeの分離

### Setup

主に以下を扱う。

- Stage登録
- Camera Point設定
- Spawn Point設定
- Lighting確認
- ステージ設定
- サムネイル設定
- 動作確認

### Runtime

主に以下を行う。

- Stage Scene読み込み
- Camera Point取得
- Spawn Point取得
- Stage切り替え
- Stage固有演出実行
- Stage Scene解放

### 採用理由

Stageの編集と、配信時のStage利用を分離することで、Runtimeでは登録済みStageを選択するだけで利用できる構成とする。

---

## 11.12 エラー処理・診断方式

通常利用者には以下のような理解しやすい情報を表示する。

- ステージを読み込めません
- ステージデータが壊れています
- Camera Pointが設定されていません
- 対応していないステージです

開発者向けログには必要に応じて以下を記録する。

- StageId
- Stage Version
- Scene
- Load Time
- Camera Point数
- Spawn Point数
- Missing Object
- Exception
- Stack Trace

### 採用理由

Stage追加やStage制作を将来的に外部へ開放した場合、環境依存やデータ不備による問題が発生しやすくなる。

利用者向けメッセージと開発者向け診断情報を分離することで、通常利用時の分かりやすさとOSS開発時の調査性を両立する。

---

## 11.13 内部責務分割

責務は次の単位で分ける：

- 取り込んだ映像を配信の画面に置くScreen（Stream Screen、配置の保存）
- アバターの枠と立つ位置
- ライトと環境光
- ステージビュー（舞台を見回す確認用の表示。配信には出さない）
- Stage Scene（3Dの舞台）の読み込み、Camera Point。未実装（3Dの舞台の設計で決める）

実際のClassとFolderは、[Stage詳細設計](../../detailed-design/stage.md)16章を参照する。名前と構成はそちらに置き、ここでは責務の分け方だけを決める。

### 採用理由

Stage読み込み、Camera設定、Avatar配置等を単一クラスへ集約せず、責務単位で分離することで、Stage機能追加時の変更範囲を限定する。

---


## 11.14 Capture Screen Surface方式

Stage Sceneには、GameCaptureやSubScreenCapture等から取得したCapture Textureを表示するためのScreen Surfaceを配置可能とする。

Screen SurfaceはStage固有の表示要素であり、Capture処理そのものは行わない。

概念的には以下とする。

```text
Capture Module
    ↓
Capture Texture
    ↓
Stage Screen Surface
    ↓
Main Camera
```

Screen Surfaceは必要に応じて、表示対象となる`CaptureSourceId`等を指定可能とする。

これにより、Stageごとに、

- Game画面を背景全面へ表示する
- 大型Monitorへ表示する
- SubScreenを小型Screenへ表示する

等の構成を変更可能とする。

### 採用理由

Capture側へStage上の位置やMaterial構成を持たせると、映像入力とStage表現が密結合になる。

Capture Moduleは映像取得、Stage Moduleは映像配置という責務分離を維持する。

---

## 11.15 ステージビュー（Setup）

Setupで舞台を見ながら組み立てるための3Dの表示を、Stage Moduleに置く。UnityのScene Viewにあたる。最初の用途はライトの配置（2026-11-22）だが、3Dの舞台（Stage Scene）を扱うときに、Camera Point、Avatar Spawn Point、Screen Surface、舞台の小物の配置にも同じ表示を使う（11.11のSetup）。

概念的には以下とする。

```text
Stage Module（Setup）
    ステージビューのカメラ（配信とは別の描画先）
    ＋ 編集できる物の印（Gizmo）と、動かすための取っ手（Handle）
        ↓ 画像
UI（設定画面）
    ↑ 視点の操作、選択、ドラッグ
```

- ステージビューのカメラは、Main Cameraとは別の、自分専用の描画先へ描く。Video ModuleのカメラのStack（10章）に入らず、配信の映像には決して出ない。
- 印と取っ手は、ステージビューのカメラにだけ描く。配信のカメラには映らない。
- 表示を開いている間だけ描く。配信中にSetupを開いていなければ、負荷はない。
- 編集できる物（ライト、将来のCamera Point等）は、Stage Moduleの中で、印、当たり判定、取っ手の種類を持つ「編集できる物」として登録する。表示と操作の仕組みは、物の種類によらず共通とする。
- UIは、画像を表示し、ポインターとキーボードの操作を、視点の操作、選択、ドラッグの命令へ変えて渡すだけにする。3Dの計算（当たり判定、取っ手の動き）はStageが行う。
- 編集の結果は、それぞれの物の通常の窓口（ライトなら照明の設定）を通して反映し、保存する。表示の側に別の保存を持たない。

### 採用理由

3Dの物の位置と向きは、数値だけでは分かりにくい（利用者の指摘、2026-11-22）。Stage Sceneを扱うようになると、配置する物の種類が増える。物ごとに専用の画面を作るより、Scene Viewのような共通の表示と操作を先に用意しておけば、種類を足すときは「編集できる物」を足すだけで済む。

配信とは別のカメラと描画先にすることで、Setupの表示や印が配信に混ざる事故を構造的に防ぐ（CLAUDE.md 7章：診断のカメラが配信の出力になってはならない）。

---

## 11.16 配信画面の編集

配信の映像の上に平面で置くもの（ゲーム画面、サブモニター、アバターの枠、配信用の部品）を、1つの画面で並べる。ライブとセットアップの間の独立した画面（配信画面編集）とし、配信と同じ映像を大きく見ながら編集する（利用者の決定、2026-12-30）。

```text
配信画面編集                   Live：プレビューの上の配置編集
（じっくり組み立てる）          （配信中の手早い直し）
          └──── 同じ配置編集の部品 ────┘
                      ↓ 配置（位置、大きさ、重なり、表示／非表示）
Stage ── 平面の映像の層 ──→ 配信の映像（プレビュー、配信、録画）
```

- 配置を持ち、保存するのはStageだけとする。2つの画面は同じ配置を同じ部品で編集し、画面の側に別の保存を持たない。
- 重なり順は、置くものの種類によらず1つの並びとする。アバターもその中に入り、最初は一番手前に置く（Stage詳細設計7.2）。
- 置くものごとに、表示と非表示を切り替えられる。非表示は配信の映像に出さないことで、取り込みや、アバターの動きは止めない。配置と同じくプロジェクトに保存する。
- 編集は配信中もできる。配信の映像の流れは止めない（11.9）。

### 採用理由

置くものの種類が増えると、ライブ画面の操作（配信、録画、音）の間で組み立てるのは窮屈になる。組み立ては専用の画面で広く行い、ライブ画面の配置編集は、配信中にすぐ直すために残す。操作を1種類にすれば、利用者は一度覚えるだけで済む。

---

## 11.17 配信用の部品

配信の映像に重ねる、文字を中心とした小さな表示を、配信用の部品とする。最初の種類は、時計・日付（LIVEの表示つき）、配信の経過時間、テロップ（好きな文字）の3つとする（利用者の決定、2026-12-30）。利用者が選んだ画像も、部品の1つとして置ける。画像はデザインを持たない（利用者の要望、2026-12-30）。

```text
部品 ＝ 種類 ＋ デザイン ＋ 置き場所（11.16）

デザイン（データ） ─┐
                   ├→ Stage：部品ごとに画像へ描く → 平面の映像の層
中身 ──────────────┘
 （時刻・日付：PCの時計、配信中かと経過時間：Streaming、文：利用者）
```

- **デザインはデータだけ**とする。箱、文字、線を入れ子に並べたもので、プログラムを含まない。将来、人のデザインを読み込めるようにしても、読み込むだけで危険なことが起きないようにするためである。大きさと要素の数に上限を持つ。
- デザインの色は、利用者が部品ごとに変えられる。デザインのデータは変えない。
- アプリに入れる既定のデザインも、利用者のデザインと同じ形のデータとする。既定のデザインは変えず、編集するときは写しを作る。
- デザインは、アプリの中のデザイン編集画面で変える。
- **描くのはStage**とする。UI Toolkitで、部品ごとに自分の描画先（Render Target）へ描く。アプリの画面とは別に描くため、アプリの画面とその配色は配信に出ない。中身かデザインが変わったときだけ描き直す。
- 「LIVE」は、配信中だけ出す。録画だけのときは出さない。
- Stageは配信の仕組み（Streaming）を参照しない。配信中かと経過時間は、Applicationが値として渡す。
- 部品の文字は利用者が作る内容で、アプリの画面の文言（言語ファイル、14.6）とは分ける。書体は、アプリに同梱し、ライセンスを確かめたものから選ぶ。
- 部品は登録して使う（利用者の決定、2026-12-30）。登録はData Rootに置き、すべてのプロジェクトで共通に使う。配信画面で部品を変えると、登録した部品が変わる。配信画面から外しても、登録は残る。
- どの部品をどこに出しているかと、利用者のデザインは、プロジェクトのフォルダーに保存する。どちらも形式の版をつける。

データの形、描き方、編集画面の構成は、配信用の部品の詳細設計（`detailed-design/stream-parts.md`）で決める。

### 採用理由

- Web（HTML）のデザインを読み込む方式は、自由度は高いが、ブラウザーを組み込む必要があり、読み込んだものの安全も確かめにくい。
- 部品をStageの映像の1つとして扱えば、配置、重なり、配信、録画の仕組みをそのまま使える。
