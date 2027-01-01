# Avatar 詳細設計

## 1. 目的

本書は、Avatar Moduleの詳細設計を定義する。Avatar Moduleは、3Dモデルを読み込み、Trackingの観測（`TrackingFrame`）をアバターの姿勢と表情へ適用する（方式設計7章）。

本書で作る範囲は以下とする（v0.1.0）。

- VRMの読み込み（UniVRM。VRM 0.xは読み込み時に1.0へ変換する、6.8）と、アバターの抽象（Avatar Runtime、Skeleton、Expression）
- アバターの登録：Data Rootへのコピー、Avatar Profile、サムネイル、モデルのライセンス情報の表示
- 使うアバターの選択と、起動時の読み込み、配信画面への配置
- 姿勢の適用（上半身、手指）と表情の適用（目、口、視線、眉）
- 見失ったときの扱い、鏡写し、観測の間の補間

次は本書の対象外とし、後続の設計で扱う。

- FBXの読み込み（方式設計7.3）。読み込みの部品（ufbx）と、VRChat向けアバター（unitypackage）の読み込み、見た目の設定（方式設計7.15）は`avatar-vrchat-import.md`で設計した
- MMDモデル（PMX）の読み込み（方式設計7.3）。`avatar-mmd-import.md`で設計した
- 拡張ボーンとExtension Motion（猫耳、尻尾等。方式設計7.8）。Expression Signalは出しておく（7.4）
- 全身（`BodyRange.FullBody`）の適用：トラッキングによる腰の移動、脚、足の接地。立っているときの小さな動き（7.9）は本書で扱う
- 複数アバターの同時表示（方式設計7.9。内部は1体専用にしない）
- 配信中のアバターの切り替えの演出（フェード等）
- Stage SceneのAvatar Spawn Point（方式設計11.6）。それまでは既定の位置を使う（6.5）

関連する方式設計：7章 3Dアバター制御方式、8章 トラッキング方式、6.9〜6.11 Data Root、11.6 Avatar Spawn Point、15.3 リアルタイム性

関連する詳細設計：Tracking詳細設計（`tracking.md`）、Video詳細設計（`video.md` 7.2 アバターの層）、Stage詳細設計（`stage.md`）

参照した試作（Repository外）：`E:\VirtualVessel\benchmarks\Voom`。VRM 1.0の読み込み（UniVRM 0.129.1の`Vrm10`）と、顔の動きの表情への変換の調整の知見を参考にする。体の適用（胸の傾き1か所、オイラー角の平均）は引き継がない（Tracking詳細設計1章）。

### 全体像

```mermaid
flowchart LR
    File[".vrm（利用者のファイル）"] --> Import["AvatarImporter<br/>確かめてData Rootへコピー"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/"]
    Store --> Loader["VrmAvatarLoader（UniVRM）"]

    subgraph Avatar["Avatar Module"]
        Loader --> Runtime["IAvatarModel<br/>Rig / Expressions"]
        Runtime --> Ctrl["AvatarController"]
        Ctrl --> Pose["PoseController<br/>（Retargeting）"]
        Ctrl --> Expr["ExpressionController"]
    end

    Tracking["Tracking：ITrackingSource.Current"] --> Ctrl
    Ctrl --> Signal["Expression Signal<br/>（モデルに依存しない。Extension Motionは後続）"]
    Runtime --> Layer["Video：アバターの層"]
```

---

## 2. 責務

| 責務 | 担当 |
|---|---|
| モデルファイルを確かめ、Data Rootへコピーし、登録する | Avatar（`AvatarImporter`） |
| ファイルを選ぶ画面（OSのダイアログ） | UI（`IFileDialog`、6.7） |
| モデル形式の読み込みと、形式に依存しない表現への変換 | Avatar（形式ごとのLoader） |
| 観測した姿勢をアバターの骨格へ合わせる（体格差、骨の向き） | Avatar（`PoseController`） |
| 顔の動きをアバターの表情へ変換する | Avatar（`ExpressionController`） |
| 鏡写し、観測の間の補間、見失ったときの扱い | Avatar |
| 観測、平滑化、入力の補正 | Tracking |
| アバターを置く位置（Spawn Point） | Stage（v0.1.0は既定の位置、6.5） |
| アバターを描くカメラと層 | Video |
| アバターの選択と設定の画面 | UI（セットアップ画面） |

---

## 3. Module境界

- Avatarは、Core、Diagnostics、ProjectData、Trackingの公開Contract（`ITrackingSource`、`TrackingFrame`）を参照する。Capture、UI、Video、Stageは参照しない（Trackingの参照は段階4で加えた）。
- 置く場所（Videoのアバターの層と、StageのSpawn Point）は、Composition Rootが`AvatarPlacement`（層の番号と位置・向き）として渡す。UIがAvatarを参照し、VideoとStageがUIを参照するため、AvatarがVideoやStageを参照するとAssemblyの参照が循環するためである（「UI → Avatar → Video → UI」）。
- UniVRMの型（`UniVRM10.*`、`UniGLTF.*`）は、VRMのLoader（別のAssembly、16章）の中だけで使う。Avatarの他の部分は、`IAvatarRig`、`IAvatarExpressions`（5.2）だけを使う（方式設計7.2）。
- 他のModuleは`IAvatarService`（5.1）だけを使う。TransformやBlendShapeを直接操作しない（方式設計7.2 Avatar Controller）。
- Trackingの`MediaPipe`の型には依存しない。入力は`TrackingFrame`だけである。

---

## 4. 主要ClassとInterface

| 名前 | 種別 | 概要 |
|---|---|---|
| `IAvatarService` | Interface | 登録済みのアバターの一覧、登録、選択、現在のアバターの状態（5.1） |
| `AvatarService` | Class（`IApplicationService`） | 上の実装。読み込み、配置、毎Frameの適用の呼び出し |
| `StreamedAvatarProfile` | internal Class | 配信に出ているアバターのProfile：出たときにModelへ当て、利用者の変更（揺れもの、表情、見た目、表示）を持ち、少し待ってから保存する。同じアバターを読み直すときは保存役を使い回し、同じファイルへ2つが書かないようにする |
| `AvatarPlacement` | Struct | 置く場所：Videoのアバターの層と、StageのSpawn Point（3章） |
| `AvatarEntry` | Class | 登録済みのアバター：Id、Profile（読めないときはnull）、サムネイルのPath |
| `AvatarStore` | Class | Data Rootのアバターのフォルダー：一覧、一時フォルダー、移動、削除（6.1） |
| `AvatarFileCheck` | Static Class | 解析の前の確認：拡張子、大きさ、glTFの印（純粋関数、6.2） |
| `AvatarImporter` | Class | ファイルを確かめ、Data Rootへコピーし、Profileを作る（6.2）。結果は`AvatarImportResult` |
| `IAvatarLoader` | Interface | 形式ごとの読み込み（方式設計7.3） |
| `AvatarLoaders` | Class | 形式ごとのLoaderの一覧。選んだファイルは拡張子で、登録したアバターはProfileの`format`でLoaderを選ぶ（VRChat向けの取り込み 詳細設計6.2） |
| `VrmAvatarLoader` | Class | UniVRMによるVRMの読み込み。Composition Rootが作る、UniVRM側の唯一のClass |
| `IAvatarModel` | Interface | 読み込んだ1体：Root、Rig、表情、モデルの情報（`AvatarModelInfo`）、表示、毎Frameの反映、破棄（方式設計7.2） |
| `AvatarLicense` | Class | 作者が決めた利用条件。形式に依存しない（6.4） |
| `AvatarRestPose` | Static Class | 何も動かしていないときの姿勢：腕を下ろした基準の姿勢（7.2） |
| `IAvatarRig` | Interface | 形式に依存しない骨格。標準の骨（`AvatarBone`）の回転を、基準の姿勢を単位とした空間で設定する（7.1） |
| `IAvatarExpressions` | Interface | 形式に依存しない表情。標準の表情（`AvatarExpression`）の重みと視線を設定する |
| `IAvatarFaceShapes` | Interface | モデルが持つ顔の形（BlendShape）を名前で扱い、重みを設定する（7.4） |
| `FacePart` | Enum | 部位ごとに動かすときの部位：目（閉じる、見開き、怒り目）、眉、口（あいうえお、閉じた笑顔、開いた笑顔、への字） |
| `FacePartProfile` | Class | 部位と、モデルの形の名前の対応（VRoid等）。モデルに合うかを決める（純粋関数） |
| `AvatarBone` | Enum | 標準の人体の骨（Unity Humanoidと同じ並び） |
| `AvatarExpression` | Enum | 標準の表情：`Blink`、`BlinkLeft`、`BlinkRight`、`Aa`、`Ih`、`Ou`、`Ee`、`Oh`、`Happy`、`Angry`、`Sad`、`Relaxed`、`Surprised`、`Neutral` |
| `AvatarController` | Class | 1体のアバターの制御の窓口。姿勢と表情へ振り分け、骨格へ設定する |
| `ArmMotion` | Class（internal） | 腕と手の時間の扱い：腕の上で手を回し、置き、触れ合う手の指先と親指を合わせ、腕を体から、手を顔から出す（7.5〜7.11） |
| `PoseRetargeting` | Static Class | 観測から上半身の骨の回転を求める（純粋関数、7.2） |
| `BodyMotion` | Class | 上半身の観測の間の補間と、胴と左右の腕ごとの見失ったときの扱い（7.2、7.3、8.4）。設計の当初の名前は`PoseController`だったが、顔の`FaceMotion`とそろえた |
| `BodyTarget` | Class | アバターの上半身に出すもの：骨ごとの回転と、観測が見た部位。毎Frame使い回す |
| `MotionTiming` | Static Class | 顔、体、手が共有する時間の扱い：観測への移り方と、見失ったときの表示の強さ（純粋関数、7.3、8.4） |
| `ObservationClock` | Class | 1つの部位の観測の時間：最新の観測を撮った時刻と届いた時刻、その観測へどこまで移ったか（7.3）。顔、体、左右の手がそれぞれ持つ。`FrameClock`は前のFrameからの秒数だけで、その後の段階が使う |
| `ExpressionMapping` | Class | 表情の値（`FaceShape`）から表情への変換の設定（7.4） |
| `FaceFeatures` | Struct（internal） | 顔の値を曲線に1度だけ通した結果。顔全体の表情、部位ごとの値、Expression Signalは、すべてこれから求める（7.4） |
| `ExpressionController` | Class | 表情と視線の適用：部位ごと、または顔全体の表情。モデルにないまばたきの置き換え |
| `FaceTarget` | Class | アバターの顔に出すもの：表情ごとの重み、部位ごとの重み、Expression Signal、視線、頭の向き。毎Frame使い回す |
| `ExpressionSignal` | Enum | Expression Signalの値：笑顔、怒り、悲しみ、驚き、左右の目の開き、口の開き（7.4、方式設計7.7） |
| `FaceMotion` | Class | 顔の観測の間の補間と、見失ったときの扱い（7.3、8.4、時間の扱いは`ObservationClock`） |
| `HeadPose` | Static Class | 頭の向き：鏡写し、上限、首への配分（純粋関数、7.1） |
| `AvatarBodyShape` | Class | 基準の姿勢でのモデルの体：骨の位置、頭の楕円体と顔の楕円体（揺れる髪を除く）、胴の部分、腕の太さ。読み込み時に測る（7.6） |
| `ArmClearance` | Static Class | 腕を頭と胴から奥行き方向に出し、腰と太ももから出し、腕どうしを避ける。手順の順番と上げた腕（純粋関数、7.6） |
| `PlacedBody`、`PlacedUpperBody` | Struct（internal） | 姿勢が置く頭と胴の部分、または腰の帯。腕を出すため（7.6） |
| `ArmLimb` | Struct（internal） | 姿勢の片腕：肩の関節と、上腕・前腕・手に沿ったベクトル。腕の基準姿勢のベクトル（7.6、7.10） |
| `ArmTurn` | Static Class（internal） | 肢が入るものから出る、支点の周りの最小の回転。奥行き方向か、ある側へ。入るかの判定は`ITurnHit`（`UpperArmHit`、`ForearmHit`、`RaisedArmHit`、`HipsHit`、`CrossHit`）（7.6） |
| `HipsClearance` | Static Class（internal） | 前腕と手を腰、太もも、スカートから、どの側からも出す（7.6） |
| `ArmCrossing` | Static Class（internal） | 前腕どうしが通り抜けないようにする。その判定に使う線分の幾何（7.6） |
| `ArmClearance.ClearanceSides` | Struct | 各肢を最後に回した側。Frameをまたいで保つ（7.6） |
| `ArmPlacement` | Static Class | 体や顔の近くの手を、アバターの体格に合わせて本人の手と同じ場所へ置く。置く順番、腕組みと腰の手、顔の近くに見えた手（純粋関数、7.10） |
| `PersonArm` | Static Class | 典型的な人の体格と、それでトラッキングした腕から分かること：人の手首、胴への近さ、曲がり、両手の近さ（純粋関数、7.10） |
| `ArmReach` | Static Class | 手首の行き先へ腕を曲げて届かせ（2本の骨のIK）、姿勢の手首を動かす（純粋関数、7.10） |
| `HandPair` | Static Class | 近くにある両手を離し、合わせる：アバターの手のひらで、カメラが見たとおりに、顔のそばで（純粋関数、7.10） |
| `ArmBuild` | Struct（internal） | 置く処理が写すアバターの体と、その手のひら（7.10） |
| `FacePlacement` | Static Class | `ArmPlacement`のために、顔の近くに見えた手をアバターの顔のそばへ置く。どれだけ置くか、鼻にいちばん近い部分の行き先と奥行き、手を回した後もそこに保つこと（純粋関数、7.10） |
| `AvatarFace` | Struct | 頭を回したときのアバターの顔：鼻、顔の部位、顔の幅。手を顔の近くへ置くのに使う（純粋、7.10） |
| `ArmContact` | Static Class | トラッキングした腕から腕組みと腰に当てた手を見分け、手にそこに置いた向きと形を与える（純粋関数、7.10） |
| `PoseChain` | Struct | 姿勢に対して腰から骨をたどり、各骨のRoot空間での位置を求める（純粋、7.6、7.10） |
| `HandRetargeting` | Static Class | 手のひらから、手の回転と前腕のねじれを求める（純粋関数、7.7） |
| `HandMotion` | Class | 手のひらと指の観測の間の補間と、見失ったときの扱い（7.5、7.7） |
| `FingerPose` | Class | 片手の指の角度：関節ごとの曲げと開き。毎Frame使い回す（7.5） |
| `FingerRetargeting` | Static Class | トラッキングの手から指の角度を求め、そこから指の骨の回転を求める（純粋関数、7.5）。`FingerRest`は基準の姿勢でのモデルの手を持つ |
| `SteadyMotion` | Class | 上半身の最後の段：腕の骨の回る速さの上限（7.8） |
| `ClearanceMotion` | Class | 腕を出す処理の時間の扱い：前後の側を覚え、足した回転を時間で追う（7.6、7.11） |
| `AddedTurnMotion` | Class | トラッキングした腕に足した分を臨界減衰のばねとして追う。トラッキングした動きはすぐに表示する（7.11） |
| `PlacedPart` | Struct | そのFrameの頭（楕円体）や胴の部分（楕円柱）と、腕のカプセルとの当たり（純粋関数、7.6） |
| `ArmSide` | Struct | アバターの左右の腕ごとの骨（`UpperBodyBone`、`AvatarBone`）と、同じ名前の観測の関節。左右で骨を選ぶ処理を1か所にまとめる |
| `ExpressionCurve` | Struct | 値から表情の重みへの応答の曲線（7.4） |
| `FaceTuning` | Class | 利用者の表情の調整：部位ごとの感度（7.4） |
| `AvatarProfile` | Class | 保存する利用の設定（6.3） |
| `AvatarSettings` | Class | 使うアバターと表情の調整（10章） |

### クラス図（顔と上半身、段階5時点）

トラッキングの観測から、アバターの上半身（胴、肩、腕）、頭、表情、視線を動かすまでのクラスの関係。手と指は段階6で加える。

- 抽象層は2種類あり、色と印で示す。**インターフェース**（`<<interface>>`、紫の実線の太枠）はモジュールの境目で具体的な実装を隠す。**データの契約**（`<<contract>>`、緑の破線の枠）は形式やライブラリに依存しない形で値を受け渡す。印のないクラスは、抽象の上で動く具体的な処理である。
- 依存はどれも「具体 → 抽象」の向きである。Avatarの計算はMediaPipeの型もUniVRMの型も知らず、UniVRMの型はAvatar.Vrmの中だけで使う（3章）。
- 関係の注記：`reads`は毎Frameの読み取り、`upper body, neck, head`は上半身、首、頭の回転の設定。毎Frameの順番は8.3。

```mermaid
classDiagram
    direction LR

    namespace Tracking {
        class ITrackingSource {
            <<interface>>
            +TrackingFrame Current
            +IReadOnlyObservable~TrackingOptions~ Options
        }
        class TrackingFrame {
            <<contract>>
            +double Time
            +FacePose Face
            +BodyPose Body
        }
        class BodyPose {
            <<contract>>
            +Vector3[20] Positions
            +float[20] JointConfidence
            +TrackingStatus Status
        }
        class FacePose {
            <<contract>>
            +float[52] Shapes
            +Quaternion HeadRotation
            +TrackingStatus Status
            +double Timestamp
        }
    }

    namespace Avatar {
        class IAvatarService {
            <<interface>>
            +IReadOnlyObservable~FaceTuning~ FaceTuning
            +FaceTarget Face
            +SetFaceTuning(FaceTuning tuning)
        }
        class AvatarService {
            -Tick()
            +Normalized(FaceTuning)$ FaceTuning
        }
        class AvatarController {
            +ExpressionMapping Mapping
            +Update(TrackingFrame frame, bool mirror, double now)
        }
        class FaceMotion {
            +FaceTarget Current
            +float Presence
            +Update(FacePose face, bool mirror, double now)
        }
        class MotionTiming {
            +Progress(now, arrivedAt, interval)$ float
            +NextPresence(presence, usable, lost, elapsed)$ float
            +Interval(fresh, observedAt, previous)$ double
        }
        class ObservationClock {
            +double ObservedAt
            +Tick(now) float
            +IsNew(timestamp) bool
            +Arrive(fresh, timestamp, now)
            +Progress(now) float
        }
        class BodyMotion {
            +BodyTarget Current
            +float TorsoPresence
            +Update(BodyPose body, bool mirror, double now)
        }
        class PoseRetargeting {
            +Retarget(BodyPose body, bool mirror, bool hasUpperChest, float armDown, BodyTarget into)$
            +Arm(left, shoulder, elbow, wrist, torso)$
            +WithoutWrist(left, upper, previousUpper, previousLower)$
        }
        class BodyTarget {
            <<contract>>
            +Quaternion[] Rotations
            +bool TorsoSeen
            +ArmView LeftArm, RightArm
        }
        class ExpressionMapping {
            +Evaluate(FacePose face, bool mirror, FaceTarget into)
            +For(FaceTuning tuning)$ ExpressionMapping
            ~Read(FacePose face, bool mirror) FaceFeatures
            ~WriteExpressions(FaceFeatures f, float ihFromSmile, FaceTarget into)$
            ~WriteParts(FaceFeatures f, float eyeAngryFromBrows, FaceTarget into)$
            ~WriteSignals(FaceFeatures f, FaceTarget into)$
        }
        class ExpressionCurve {
            +Evaluate(float value) float
            +Sensitive(float sensitivity) ExpressionCurve
        }
        class FaceTuning {
            +float Eyes, Wink, Brows, Mouth, Gaze, Smile
            +bool Winks
        }
        class FaceTarget {
            <<contract>>
            +float[] Weights
            +float[] Parts
            +float LookYaw
            +float LookPitch
            +Quaternion Head
            +float[] Signals
        }
        class HeadPose {
            +FromTracking(Quaternion tracked, bool mirror)$ Quaternion
            +Neck(Quaternion head)$ Quaternion
        }
        class ExpressionController {
            +FacePartProfile Profile
            +Apply(FaceTarget face)
        }
        class FacePartProfile {
            <<contract>>
            +VRoid$ FacePartProfile
            +Resolve(IReadOnlyList~string~ names) int[]
        }
        class IAvatarModel {
            <<interface>>
            +IAvatarRig Rig
            +IAvatarExpressions Expressions
            +IAvatarFaceShapes FaceShapes
            +AvatarBodyShape BodyShape
            +Apply()
        }
        class IAvatarRig {
            <<interface>>
            +SetRotation(AvatarBone bone, Quaternion rotation)
        }
        class IAvatarExpressions {
            <<interface>>
            +SetWeight(AvatarExpression expression, float weight)
            +SetLook(float yaw, float pitch)
        }
        class IAvatarFaceShapes {
            <<interface>>
            +IReadOnlyList~string~ Names
            +SetWeight(int index, float weight)
        }
    }

    namespace AvatarVrm {
        class VrmAvatarModel
        class VrmAvatarRig
        class VrmAvatarExpressions
    }

    namespace UI {
        class FaceTuningCard
    }

    classDef interfaceLayer fill:#7c6cf033,stroke:#7c6cf0,stroke-width:3px
    classDef contractLayer fill:#2aa58f26,stroke:#2aa58f,stroke-width:2px,stroke-dasharray:6 4
    cssClass "ITrackingSource,IAvatarService,IAvatarModel,IAvatarRig,IAvatarExpressions,IAvatarFaceShapes" interfaceLayer
    cssClass "TrackingFrame,FacePose,BodyPose,FaceTarget,BodyTarget,FacePartProfile" contractLayer

    TrackingFrame *-- FacePose
    ITrackingSource --> TrackingFrame
    AvatarService ..|> IAvatarService
    AvatarService --> ITrackingSource : reads
    AvatarService --> IAvatarModel : Apply()
    AvatarService *-- AvatarController
    AvatarService *-- StreamedAvatarProfile
    AvatarService ..> ExpressionMapping : For(tuning)
    AvatarController *-- FaceMotion
    AvatarController *-- BodyMotion
    TrackingFrame *-- BodyPose
    BodyMotion --> PoseRetargeting : Retarget
    BodyMotion *-- BodyTarget
    BodyMotion *-- ObservationClock
    FaceMotion *-- ObservationClock
    ObservationClock ..> MotionTiming
    AvatarController *-- ExpressionController
    AvatarController --> IAvatarRig : upper body, neck, head
    AvatarController ..> HeadPose
    FaceMotion --> ExpressionMapping : Evaluate
    FaceMotion *-- FaceTarget
    FaceMotion ..> HeadPose
    ExpressionMapping *-- ExpressionCurve
    ExpressionMapping ..> FaceTuning
    ExpressionController --> IAvatarExpressions
    ExpressionController --> IAvatarFaceShapes
    ExpressionController ..> FacePartProfile
    IAvatarModel *-- IAvatarRig
    IAvatarModel *-- IAvatarExpressions
    IAvatarModel *-- IAvatarFaceShapes
    VrmAvatarModel ..|> IAvatarModel
    VrmAvatarRig ..|> IAvatarRig
    VrmAvatarExpressions ..|> IAvatarExpressions
    BlendShapeFaceShapes ..|> IAvatarFaceShapes
    FaceTuningCard --> IAvatarService
```

---

## 5. Public API

### 5.1 IAvatarService

```csharp
public interface IAvatarService
{
    IReadOnlyObservable<IReadOnlyList<AvatarEntry>> Avatars { get; }   // 登録済みの一覧
    IReadOnlyObservable<string> CurrentAvatarId { get; }                // 使うアバター。なければnull
    IReadOnlyObservable<AvatarState> State { get; }                     // None、Loading、Ready、Error
    IReadOnlyObservable<AvatarProblem> Problem { get; }                 // 利用者へ伝える問題（11章）
    IReadOnlyObservable<float?> Height { get; }                         // 配信のアバターの身長（m、6.5）。Stageが画面に収めるのに使う

    IReadOnlyList<string> Extensions { get; }                           // 登録できる拡張子（ファイルを選ぶ画面用）

    // 登録（6.2）。confirmは登録の前にモデルの情報と利用条件を見せ、falseなら登録しない
    Task<AvatarImportResult> ImportAsync(string path, Func<AvatarModelInfo, Task<bool>> confirm, CancellationToken cancellationToken,
        Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null);   // 複数のアバターのファイルで、どれを登録するか尋ねる（IAvatarVariantLoader）
    Task SelectAsync(string avatarId, CancellationToken cancellationToken);   // 読み込んで差し替える。nullで外す
    Task RemoveAsync(string avatarId, CancellationToken cancellationToken);   // 登録を消す（確認はUI）

    IReadOnlyObservable<FaceTuning> FaceTuning { get; }                        // 表情の調整（7.4）
    void SetFaceTuning(FaceTuning tuning);                                     // すぐに反映して保存する
    IReadOnlyObservable<AvatarAdjustments> Adjustments { get; }              // 表示中のアバターの揺れもの（部位を含む）と表情のクリップ（なければnull）
    void SetSway(SwayTuning tuning);                                           // そのアバターのProfileに保存する
    void SetIdle(IdleTuning tuning);                                           // 立っているときの動きの大きさ（7.9）。同上
    void SetExpressionClip(AvatarExpression expression, string clip);          // 同上（VRChat向けアバター）
    void SetMaterialLook(string key, MaterialLookOverride change);            // マテリアルの見た目を直す。nullで作者のものに戻す（VRChat向けアバターの読み込み詳細設計6.11）
    void SetMeshShown(string path, bool shown);                               // メッシュを見せるか隠すか。そのアバターのProfileに保存する

    // 衣装（アバターの衣装詳細設計5章）
    IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits { get; }
    IReadOnlyObservable<bool> CanWearOutfits { get; }                         // VRMのアバターは着られない
    Task<OutfitImportResult> AddOutfitAsync(string avatarId, string path, Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
        Func<OutfitInfo, Task<bool>> confirm, CancellationToken cancellationToken);
    Task<CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken);
    Task<CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken);
    Task<CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken);

    IReadOnlyObservable<FingerTuning> FingerTuning { get; }                    // 指の曲がりの強さ（7.5）。利用者のもの
    void SetFingerTuning(FingerTuning tuning);
    IReadOnlyObservable<AvatarMotion> Motion { get; }                          // 動かし方（7.12）：トラッキングかおまかせ。アプリ全体で1つ
    void SetMotion(AvatarMotion motion);                                       // すぐに反映して保存する。カメラの開始と停止は呼ぶ側（AvatarMotionLink）
    IMotionLibrary Motions { get; }                                            // おまかせで流すモーション（6.9）。なければnull
    FaceTarget Face { get; }                                                   // このFrameの顔。アバターがなければnull
    BodyTarget Body { get; }                                                   // このFrameの上半身。診断画面の骨格の見比べ用。アバターがなければnull
}
```

- `AvatarImportResult`は、登録した（`Imported`）、利用者がやめた（`Declined`）、問題（`Problem`。`AlreadyImported`のときは登録済みのアバターを`Entry`に持つ）のどれかを表す。

- すべての操作と通知はMain Threadで行う。ファイルのコピーとHashの計算は別のThreadで行う。
- `SelectAsync`は、新しいアバターを読み込み終えてから、古いアバターと入れ替える。読み込みに失敗したら、古いアバターのままにする。

### 5.2 形式に依存しない骨格と表情

```csharp
public interface IAvatarRig
{
    bool Has(AvatarBone bone);
    float BoneLength(AvatarBone bone);                       // 子の骨までの長さ（メートル）
    void SetRotation(AvatarBone bone, Quaternion rotation);  // 基準の姿勢（7.1）からの回転。アバターのRoot空間
    bool TryGetRotation(AvatarBone bone, out Quaternion rotation); // 前のApplyから設定された回転。同じFrameの後の段のため（7.12）
    void SetRootPosition(Vector3 position);                  // 全身のとき（後続）
    void ResetPose();                                        // 基準の姿勢へ戻す
}

public interface IAvatarExpressions
{
    bool Has(AvatarExpression expression);
    void SetWeight(AvatarExpression expression, float weight);   // 0〜1
    void SetLook(float yaw, float pitch);                         // モデルの目の可動域に対する割合（-1〜1）
    IReadOnlyList<string> CustomNames { get; }                   // モデル独自の表情の名前（Perfect Sync等、後続）
}

public interface IAvatarFaceShapes
{
    IReadOnlyList<string> Names { get; }                         // モデルが持つ顔の形（BlendShape）の名前
    void SetWeight(int index, float weight);                     // 0〜1。Applyで表情の後に反映する
}
```

- VRMでは、`IAvatarRig`をUniVRMのControl Rig（基準の姿勢でどの骨の回転も単位になる正規化した骨格）で実装する。モデルごとの骨の軸の違い（ある骨はX軸が前、別の骨はZ軸が前等）を、UniVRMが吸収する。FBXのLoaderを作るときは、同じ正規化をLoaderの中で行う。
- `SetRotation`の値は`IAvatarModel.Apply`でまとめて反映する。親の骨から順に反映するため、呼ぶ順序は問わない。
- VRMでは、`IAvatarExpressions`をVRM 1.0のExpression（Preset）とLookAtで実装する。
- `IAvatarModel.FaceShapes`は、モデルが持つ顔の形を返す（なければnull）。VRMでは、すべてのSkinnedMeshRendererのBlendShapeを名前でまとめ、UniVRMの処理の後に書き込む。UniVRMの表情が同じ形を動かしても、部位ごとの値が優先される。
- 視線は角度ではなく、モデルの目の可動域に対する割合で渡す。モデルごとに、視線の角度を目の動きへ対応させる範囲が違うためである（7.4）。VRMでは、割合にモデルのLookAtの入力の範囲（左右、上、下）を掛けて角度にする。

```csharp
public interface IAvatarModel : IDisposable
{
    Transform Root { get; }            // 基準の姿勢で+Zを向く
    IAvatarRig Rig { get; }
    IAvatarExpressions Expressions { get; }
    IAvatarFaceShapes FaceShapes { get; } // モデル自身のブレンドシェイプを名前で動かす（7.4）
    AvatarBodyShape BodyShape { get; } // 読み込み時に測った体の形（7.6）。測れなければnull
    AvatarModelInfo Info { get; }      // 名前、形式、元の版、変換したか、利用条件、サムネイル
    void SetVisible(bool visible);
    void Apply();                      // そのFrameに設定した値を反映し、揺れもの（SpringBone）を動かす
}
```

---

## 6. Data Model

### 6.1 アバターの保存（方式設計7.11、6.10）

```text
DataRoot/Avatars/<AvatarId>/
├─ model.vrm               コピーしたモデル（元のファイルは変更しない）
├─ avatar-profile.json     利用の設定（6.3）
└─ thumbnail.png / .jpg    サムネイル（VRMのメタ情報の画像を、ファイルに入っている形式のまま保存する）
```

- `AvatarId`は登録時に作るGUID（`N`形式）。名前やファイル名を使わない（重複、使えない文字を避けるため）。
- 一覧は、起動時に`Avatars/`の下を読んで作る。`avatar-profile.json`が読めないもの（またはモデルのファイルがないもの）は一覧に「読み込めないアバター」として出し、消すかどうかは利用者が選ぶ（勝手に消さない、CLAUDE.md 25章）。
- AvatarIdの形をしたフォルダーだけを扱い、消す。利用者が置いた他のフォルダーには触れない。Profileの`format`と`thumbnail`は、小文字の英数字や決まった名前だけを受け付ける。Profileを書き換えて、フォルダーの外を指させないためである。
- 起動時に`Avatars/.importing/`を消す。中断した登録の残りである。

### 6.2 登録（AvatarImporter）

1. 利用者がファイルを選ぶ（UIの`IFileDialog`）。
2. 確かめる：拡張子`.vrm`、大きさの上限（既定1GB）、ファイルの先頭がglTFのBinary形式（`glTF`の印）であること。
3. 一時Folder（`Avatars/.importing/<AvatarId>/`）へコピーする（別のThread）。SHA-256を計算し、同じHashのアバターが登録済みなら、そのアバターを示して登録しない。
4. 一時Folderのコピーを、実際に読み込んで確かめる（`VrmAvatarLoader`、6.4）。必須の骨（8.2）がそろっていること、メタ情報を取り出す。確かめたら破棄する。
5. モデルの名前と利用条件（6.4）を確認のダイアログで見せる。利用者がやめたら登録しない。
6. `avatar-profile.json`とサムネイルを書き、一時Folderを`Avatars/<AvatarId>/`へ移す。途中で失敗したとき、取り消したときは一時Folderを消す。
7. 一覧に加える。使うアバターがまだなければ、使うアバターにする。

- 元のファイルのPathは、`avatar-profile.json`に参考として残すが、実行時には使わない（方式設計7.11）。

### 6.3 Avatar Profile

```json
{
  "schemaVersion": 1,
  "avatarId": "3f2c...",
  "displayName": "モデルの名前（メタ情報から。利用者が変えられる）",
  "format": "vrm",
  "formatVersion": "1.0",
  "converted": false,
  "sourceFileName": "original.vrm",
  "sha256": "...",
  "importedAt": "2026-10-20T12:00:00Z",
  "license": { "...": "VRMのメタ情報のライセンスの項目（6.4）" },
  "scale": 1.0,
  "pose": { "armDownAngle": 70 },
  "idle": { "breathing": 1.0, "shift": 1.0, "follow": 1.0 },
  "extensions": {}
}
```

- 知らない項目は消さずに残す（CLAUDE.md 25章）。`extensions`は、Extension Motion等の後続の設定を入れる場所とする。
- 既定値と同じ項目は書かない。既定を良くしたとき、変えていない利用者にも届くようにするため。
- `idle`は、立っているときの動き（7.9）の大きさ：呼吸、重心の移動、腰の追従。どれも0〜2（0〜200%）で既定は1。書いていない項目は既定になる（2026-12-08に追加。`schemaVersion`は1のまま）。
- 表情の調整は、アバターごとではなく利用者ごととし、`avatar-settings.json`に置く（7.4、10章。利用者の決定、2026-10-20）。

### 6.4 モデルのライセンス（VRMのメタ情報）

VRMには、作者がアバターの使い方の条件を書く（アバターとして使ってよい人、商用利用、暴力・性的表現、改変、再配布等）。

- 登録の確認のダイアログと、セットアップ画面のアバターのCardで、作者、条件、ライセンスのURLを利用者に表示する（`docs/ja/ui/screens/setup.md` 5章）。
- 条件を理由に登録や使用を止めることはしない（判断するのは利用者）。ただし、アバターとして使える人が「誰でも」でない場合（作者のみ、許可された人、記載なし）は、確認のダイアログに注意を表示する。
- ファイルに書かれていない条件は「記載なし」と表示する。表示しないと、許されていると読み違えるおそれがあるため。
- ライセンスのURLは、`https`のものだけを、利用者が押したときだけ外部のブラウザで開く。他の形式（`file:`等）は文字として見せるだけにする。
- `avatar-profile.json`の`license`には、形式に依存しない`AvatarLicense`を書く。

### 6.5 アバターの配置

- アバターは、アプリが持つPersistentな場所（Stage Sceneの外）に置く（方式設計7.10）。
- Stage SceneのSpawn Pointができるまでは、Stageが既定のSpawn Pointを1つ出す（`IAvatarSpawnPoints`、Stage詳細設計7.1）：原点、カメラの方（-Z）を向く。Main Cameraの既定の位置は、上半身が配信画面に収まるように合わせる（Video詳細設計7.5）。
- アバターの高さ（基準の姿勢での、足元から頭の上まで、m）を`IAvatarService.Height`で出す。読み込んだときに測った体の形（`AvatarBodyShape`、7.6）の、頭とそこから生えているもの（耳、帽子、跳ねた髪）の一番高い点から求める。頭の箱（腕を頭から離すためのもの）は外れた点を除くため、それを使うと長い耳や帽子が枠の外に出た（利用者の指摘、2026-11-30）。アバターがなければnull。Stageがアバターの枠（Stage詳細設計7.2）に使う。
- 置くときは、全部の部分の層を`Avatar`にし、Spawn Pointへ動かし、腕を下ろした姿勢（`AvatarRestPose`、既定70°）にしてから表示する。読み込みは非表示で行うため、原点や違う層に一瞬出ることはない。
- 描く層はUnityの層`Avatar`とし、VideoのAvatar Camera（Video詳細設計7.2、Main Cameraと同じ位置と画角、Overlay）が描く。平面の映像の重なり順の中に入り、最初は一番手前に出る（Stage詳細設計7.2）。

### 6.6 鏡写し

- 鏡写し（既定：オン）では、利用者が右手を上げると、アバターは左手を上げる。画面上では同じ側の手が上がり、鏡を見ているように動かせる。
- 設定は`ITrackingSource.Options`の`Mirror`を使う。セットアップ画面のカメラの映像の左右反転と同じ1つの設定で、Trackingが`tracking-settings.json`に保存する（Tracking詳細設計10章）。
- `TrackingFrame`は利用者自身の左右を持つ（Tracking詳細設計6.1）。鏡写しでは、左右を入れ替え、X軸を反転してから適用する（`PoseRetargeting`の入力の変換、純粋関数）。表情の左右（片目のまばたき等）も入れ替える。

### 6.7 ファイルを選ぶ画面

- UIに`IFileDialog`（`Task<string> OpenAsync(FileDialogOptions options)`。やめたらnull）を加える。Windowsでは`GetOpenFileNameW`（comdlg32）を専用のSTAのThreadで開く（`WindowsFileDialog`）。Main Threadで開くと、ダイアログを開いている間、描画と配信の映像が止まるためである。
- COMの`IFileOpenDialog`ではなく`GetOpenFileNameW`を使う。同じExplorer形式の画面が出て、MonoとIL2CPPで対応にばらつきのあるCOM Interopが要らないため。
- アプリのWindowを持ち主にするので、ダイアログは前に出たままになり、閉じるまでアプリのWindowは操作できない。同時に開けるのは1つだけ。
- 追加の依存（Libraryの導入）はしない。

### 6.8 VRM 0.x

- VRM 0.xのモデルも受け付ける（利用者の決定、2026-10-18。方式設計7.3）。UniVRMの読み込みで、VRM 0.xをVRM 1.0へ変換する（`Vrm10`の0.xの変換を有効にする）。
- 保存するのは元のファイル（`model.vrm`）のままとし、変換は読み込みのたびに行う。変換の結果をファイルとして保存しない。UniVRMの変換が良くなったとき、そのまま反映されるようにするため。
- Profileの`formatVersion`は元の版（`0.x`）とし、変換したことを`converted`で示す。
- ライセンス（6.4）は、変換する前の0.xのメタ情報から、0.xの項目を1.0の項目へ対応させて表示する（`VrmLicense`）。UniVRMの変換はライセンスのURLをVRM 1.0のライセンスに置き換えるため、その結果は使わない。0.xに項目のない条件（政治・宗教、再配布、改変等）は「記載なし」とし、0.xのライセンス名（`CC_BY`等）とその他の許可のURLは、元の値のまま表示する。商用利用の「可」は、UniVRMの変換と同じく「個人なら営利も可」とする。
- 0.xと1.0では、骨の基準の向きや表情の名前が違うが、変換の後は1.0として同じに扱う。違いが残る場合（視線の範囲等）は、Testで確かめる。

### 6.9 モーションの保存（MotionLibrary）

おまかせの動き（7.12）で流すモーションは、利用者が追加し、すべてのアバターで共通に使う。

```text
DataRoot/Motions/motion-<Id>/
├─ motion.vmd / .vrma      モーションのファイル（zipの中のものは、その1つを取り出したもの。unitypackageのものは、その1つのクリップをVRMアニメーションに直したもの）。拡張子は中身から決めた形式のもの
└─ motion-profile.json     名前、使うか、元のファイルの名前、zipの名前、規約らしいファイルの名前、追加した日時（版1）
```

- `IMotionLibrary`（`List`、`Get`、`AddAsync`、`Update`、`Delete`）は、方式設計6.31のとおり`CrudResult`で失敗を返し、扱いは呼ぶ側が決める。変更は`Changed`で知らせる（どのThreadからでも）。
- 追加：`.vmd`、`.vrma`、それらの入った`.zip`、または人型のアニメーションの入った`.unitypackage`を選ぶ（7.12。2026-12-20に追加）。`MotionFiles`がファイルを開き、形式（`IMotionFormat`。VMDは`VmdMotionFormat`、VRMアニメーションは`VrmaMotionFormat`）を、名前ではなく中身で見分けて、読めるモーションを選ぶ（2026-12-20にVRMAを追加。zipの読み込みはVMDの形式から`MotionFiles`へ移した）。カメラだけ、表情だけのVMDなど、標準のMMDの骨を1つも動かさないものは読めないものとして除く。読めるものがなければ`Invalid`。1つのファイルから登録するのは50個まで。
- 写す前に、追加するモーションの数、除いたファイルの数、zipの中の規約らしいファイル（readme等）の名前を、呼ぶ側の`confirm`で利用者に見せる。モーションのファイルには利用条件が書かれていないため、作者の規約を確認するよう伝える（PMX、unitypackageと同じ）。断ったら何も写さない（`MotionAdded.Declined`）。
- zipの中身は、ディスクに展開せず、モーションのファイルだけをメモリに読む。名前はMMDのモデルのzipと同じく、UTF-8かShift_JISとして読む（`VmdMotionFormat.DecodeZipName`をComposition Rootが渡す）。1つのVMD、VRMAは64MBまで、1つのzipから読むのは合わせて256MBまでで、宣言された大きさを信じずに読みながら数える。
- unitypackageは、`IMotionPackage`（`UnityPackageMotions`、`Avatar.Vrchat`）が開く。Composition Rootが`MotionFiles`に渡し、`MotionFiles`は拡張子が合えば先にこれへ任せる。unitypackageの上限（VRChat向けアバターの読み込み詳細設計10章）の中で、Data Rootの`Cache`の中の専用のフォルダーへ展開し、読み終えたら消す。クリップは、VRMアニメーションのファイルとして返り、追加した`.vrma`と同じ確認を通る。規約らしいファイルは、zipと同じくパッケージの中のパスから探す（ライセンスのPDFやreadme）。
- それぞれのモーションは、半分書いたものが一覧に出ないよう、隣の`.part`フォルダーへ書いてから名前を変える。IDの形をしたフォルダーだけを扱う。Profileの知らない項目は、書き換えても残す（CLAUDE.md 25章）。読めないProfileのモーションは一覧に出さない（消さない）。
- 一覧は追加した順。ライブラリは、名前の変更（60文字まで）、使う・使わない、削除を受け付ける（画面にあるのは、1つずつまたはすべてまとめての使う・使わないと、削除。setup.md 17）。削除はアプリ内のコピーを消し、元のファイルは残る。流しているモーションも消せる（流すときにファイル全体を読み込み済みのため）。

---

## 7. 姿勢と表情の計算

### 7.1 基準の姿勢と骨の回転

- UniVRMのControl Rigでは、基準の姿勢（T Pose）で、どの骨の回転も単位（回転なし）になる。`PoseRetargeting`は、各骨について「基準の姿勢での骨の向き（例：右の上腕は+X）」から「観測した向き」への回転を求める。
- 骨の向きだけでは、骨を軸にしたねじれが決まらない。ねじれは、もう1つの向きで決める：

| 骨 | 向き | ねじれを決める向き |
|---|---|---|
| 胴（Spine、Chest） | 腰から首へ | 左右の肩を結ぶ線 |
| 首、頭 | 顔の変換行列の回転（Tracking詳細設計6.3）を、首と頭へ配分する（既定：首40%、頭60%）。75°を超える回転は止める | 同じ |
| 上腕 | 肩から肘へ | 肘の曲がる面（上腕と前腕が作る面の法線） |
| 前腕 | 肘から手首へ | 手のひらの向き（Hand Landmarkerから）の半分（7.7）。手が見えないときは上腕から引き継ぐ |
| 手 | 手首から中指の付け根へ | 手のひらの法線 |
| 指 | 各関節の曲げの角度（7.5） | 手のひら |

- 首と頭（段階4、`HeadPose`）：本人の空間とアバターのRoot空間は向きが同じ（+Xが右、+Yが上、+Zが前）ため、回転をそのまま使う。鏡写しでは、X=0の面で写した回転にする（左右を向く向きと首をかしげる向きが逆になり、うなずきは同じ）。Root空間で、頭に全体の回転を、首にその40%を設定するため、頭は首に対して残りの60%だけ回る。75°を超える回転は、顔がカメラからほとんど外れて値が当てにならないため止める。
- 回転だけを適用し、位置は適用しない。そのため、アバターと利用者の体格（腕の長さ等）が違っても、骨の向きは同じになる（方式設計7.6の体格差の吸収）。例外は、肘を曲げて胴の近くにある手（腕組み、腰に当てた手等）で、アバターの体格に合わせて本人の手と同じ場所へIKで置く（7.10、利用者の決定、2026-12-08）。手を顔に当てる等、ほかの位置が合うことが必要な動きは、全身の対応と合わせて検討する（17章）。
- 計算は`PoseRetargeting`（純粋関数）で行う：入力は`TrackingFrame`の体と手、鏡写し、Profileの補正。出力は骨ごとの回転の配列（呼び出し元が渡す、毎Frameの確保を避けるため）。

### 7.2 上半身（BodyRange.UpperBody）

段階5で作った（`PoseRetargeting`、`BodyMotion`）。各骨の基準姿勢からの回転を、アバターのRoot空間で求め、骨ごとに設定する（`IAvatarRig.SetRotation`）。位置は使わず向きだけを使うため、体格の違う本人とアバターでも骨は同じ向きになる（方式設計7.6）。

- 腰はトラッキングでは動かさない（7.9の動きだけ）。胴の回転は、両肩を結ぶ線から右を、腰から首への線から上を取り、Spine、Chest、Upper Chestに分ける（30%、35%、35%）。Upper Chestのないモデルでは、Chestがすべてを受け持つ。
- 胴の回転には上限がある：左右の傾き±30°、前後±25°、ねじれ±40°。
- 首は、胴の上端から頭までの回転の40%を回す（7.1）。
- 上腕は肘を向く。ねじれは肘の曲がる面で決める。ほぼまっすぐな腕では曲がる面が分からないため、胴からの最短の振りのねじれを使い、その間はなめらかにつなぐ：上腕と前腕の間の正弦が0.25未満では胴から、0.50以上では曲がる面から。前腕は手首を向く。ねじれは7.7。
- 肩は、水平より上げた腕のときだけ、上げた分の25%（最大20°）上がる。
- 見えていない関節は使わない（`BodyPose.IsSeen`：Visibilityが0.5以上で、カメラの画像の中、Tracking詳細設計8.4）。両肩が見えれば胴を、肩と肘で上腕を動かす。手首が見えていれば、画像の外の肘はMediaPipeの推定を使う（`BodyPose.IsArmSeen`。上半身を映すカメラでは、手を上げている間に肘が切れやすいため。利用者の要望、2026-10-30）。手首は前腕の向きだけに使う。
- 手首が隠れている間（頭の後ろ等）は、上腕は肘を向いて前のねじれを保ち、前腕は最後に見えた曲がりを保つ（`PoseRetargeting.WithoutWrist`）。
- 肘が画像の中にあり、手首が画像の外にある間は、前腕は曲がりを0.5秒保ち、その後1秒かけて上腕に沿ってまっすぐに戻り（最後の形による別の時間は下記）、手首が画像に戻ると0.25秒で戻る（`BodyMotion.LeftArmPresence.Forearm`、`RightArmPresence.Forearm`、8.4）。
- 見失った腕（肩が見えない、または肘と手首の両方が見えない）は、最後に見えた形で扱いを決める（`BodyMotion.Lost`、利用者の決定、2026-12-09）。手首が画像の外にある前腕も同じとする。
  - 曲げていて（上腕と前腕の間が45°以上、7.10と同じくなめらかに効く）、手首が肩より下で胴の周りにあるとき（肩の中央から肩幅の割合で、左右1.5以内、下0.25〜1.8、前1.2以内、後ろ0.8以内）は、体がトラッキングされている間その形を保つ。腕組みや腰に手がこれに当たる。組んだ腕は組んだままカメラ画像の下に出る（2026-12-08の利用者の記録で、肘は42%、手首は63%のFrame）。下ろすと、1〜2秒ごとに下がっては戻った。トラッキングがなくなると休みの姿勢になる。
  - 下から45°以内に垂らしているとき、または画像の下に出たとき（肘か手首が画像より下）は、0.5秒保ち、1秒かけて下ろす。画像の外へ下ろした腕と同じである。
  - 横、上、前に出ているときは、2秒保ち、2秒かけて下ろす。
- 見つけ直した腕と前腕は、0.25秒かけてトラッキングの形へ戻る（`BodyMotion.ArmFadeInSeconds`）。動き出しと止まり際はゆっくりにする：見せる度合いを、下ろすときも戻すときも、なめらかに始まり終わる形にする（`BodyMotion.Eased`）。そのため、いちばん速いところは0.2秒でまっすぐ戻す場合とほぼ同じで、半分戻るのが25ms遅れる。
- 下ろす先は、Tポーズではなく、胴から下ろした姿勢（既定で水平から70°下）である。Profileの`pose.armDownAngle`はまだない（17章）。
- 鏡写しでは、計算の前に本人の左右を入れ替え、X = 0の面で反転する（`PoseRetargeting.Joint`）。見えているかは本人の側で読む。
- 下半身はトラッキングでは動かさず、腕を下ろした基準姿勢に、立っているときの小さな動き（呼吸、重心の移動、腰の追従。7.9）を足す。

理由と、その根拠の計測：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.2）。

### 7.3 観測の間の補間

- 描画するFrameごとに、表示する値を、最新の観測へ1観測間隔かけて動かす（回転は球面補間）。動かし始めるのは、観測が届く前のFrameで表示していた値からで、時間もそのFrameから数える。観測が届いたFrameも1Frame分動く（届いたFrameから数えると、そのFrameが前のFrameと同じ表示になり、30回/秒の観測を60 fpsで描くと1Frameおきにしか動かず、頭がカクカク動き、髪や服の物理がそれに小突かれて震えていた）。どのFrameも、前の表示と最新の観測の間にある。遅れは約1観測間隔分増える（30回/秒で約33ms。下の伸ばす分だけ少し多い）。
- 動かす時間は、最新の5つの観測の間（4間隔）の平均の1.3倍とし、1/120秒〜0.2秒に収める（`MotionTiming.Interval`）。利用者の2026-12-09の記録では、カメラは毎秒約18枚を出したが、その時刻は70msと25msの間隔で交互に来ることが多かった。直前の間隔だけで動かすと、腕は25msで観測へ急いで動き、次の観測まで止まり、速く振ると1Frameに最大9cm跳んだ。平均すればこのむらに従わず、伸ばせば次の観測が少し遅れても動き続ける。この記録の速く振る区間で、手首の1Frameの最大の動きは9.0から4.9cmに、止まったFrameは17と24から7と10になり、遅れは約8ms増えた（すべての動きに従うより安定を優先する、利用者の決定）。
- 次の観測が遅れたときは、最新の観測で止まる（先の予測はしない）。
- 顔（`FaceMotion`）、上半身（`BodyMotion`）、手のひらと指（`HandMotion`）に使う。時間の扱いは`MotionTiming`で共有し、各部位の観測の管理は`ObservationClock`で行う。毎Frameに従う腕の回避（7.6）と腕の回る速さの上限（7.8）は、`FrameClock`を使う。

### 7.4 表情（ExpressionMapping）

表情の値（`FaceShape`、0〜1）から、アバターの表情（`AvatarExpression`）と視線への変換。値ごとに応答曲線を持つ（`ExpressionCurve`：下端以下で0、上端以上で最大、その間はなめらかに上がる）。MediaPipeの値は1まで届くことが少ないため、上端は1より下とする。

- 毎回、顔の値を1度だけ曲線に通して`FaceFeatures`（アバター自身の左右）にする。顔全体の表情（`WriteExpressions`）、部位の値（`WriteParts`）、Expression Signal（`WriteSignals`）は、曲線を知らない純粋関数でそこから書く。

| 表情 | 元の値 | 方法 |
|---|---|---|
| `Blink`（両目）、`BlinkLeft`、`BlinkRight` | `EyeBlinkLeft/Right` | 両目を一緒に。ウインクを許すとき（表情の調整、既定はオフ）だけ、曲線の前の値で両目の差が0.15以上なら片目。曲線は早く上限に届くので、反対の目も細めるウインクが、曲線の後では両目とも閉じて見えた。利用者の記録（2026-12-30）では、閉じた目が0.65ほど、開けた目も0.4ほどで、差0.3ではウインクの0〜2%のFrameしか片目にならず、0.15で82%、まばたきは0%だった。曲線の後の差は使わない（少し開きの違うまばたきが、曲線の後で0.3違った）。一度片目になると、同じ目が半分の差（0.075）以上閉じている間は片目のまま（値がしきい値の前後で揺れ、1Frameだけ両目を閉じたため）。片目のとき、もう一方の目は、閉じた目の分だけ開く。視線を大きく下げたときは、まぶたの左右差で片目になることがある |
| `Aa` | `JawOpen` | 口の開き。`MouthFunnel`の分は`Oh`へ |
| `Oh` | `JawOpen`と`MouthFunnel` | 丸く開く |
| `Ou` | `MouthPucker`、`MouthFunnel` | すぼめた唇。口が開いている分だけ |
| `Ee` | `MouthStretchLeft/Right` | 横に引く。口が開いている分だけ |
| `Ih` | `MouthSmileLeft/Right` | 横に引いて少し開く（笑みの半分）。口が開いている分だけ |
| `Happy` | `MouthSmileLeft/Right`から`MouthStretchLeft/Right`を引いた値、`CheekSquintLeft/Right` | 大きい方。最大0.8 |
| `Surprised` | `BrowInnerUp`、`EyeWideLeft/Right` | 眉を上げるだけで半分、目を見開くと残り。最大0.8 |
| `Angry` | `BrowDownLeft/Right` | 最大0.8 |
| `Sad` | `BrowInnerUp`と`MouthFrownLeft/Right` | 両方が出たとき。最大0.8 |
| 視線 | `EyeLookIn/Out/Up/Down`（両目の平均） | ふだん見ている向き（中心）からの差の、モデルの目の範囲に対する割合（-1〜1）。差0.5で端に届く。上下は、まぶたが閉じている分だけ弱める。中心は、目を開けている間の視線から学ぶ（`ExpressionMapping.NextGazeCenter`、`FaceMemory`）。トラッキングの初めは、トラッカーのいつものずれ（下へ0.45）から始めるので、利用者は初めに画面を見なくてよい（利用者の指摘、2026-12-30）。一定の歩幅で近づくので、いちばん長く見ている向き（中央値）へ寄る。歩幅は初め1秒に0.15で、1/√(1+学んだ秒数)で小さくなり、1秒に0.02より小さくはしない。中心はトラッカーのずれだけを表すので、横へ0.25、下へ0.8、上へ0までに限る。利用者の記録では、初めに9秒横を見ても、その後のずれは0.12まで（限らないと0.23）。利用者のカメラでは、画面を見ているときの値が下へ0.5、横へ0.15ほどずれており、視線の調整がずれごと大きくしたため、正面を見ても黒目が動いた（利用者の指摘、2026-12-30）。おまかせの動きの視線は作ったものでずれがないため、そのまま使う |

- 口が開いているか（`JawOpen`の0.04〜0.12）で`Ou`、`Ee`、`Ih`を出すかを決める。閉じた口ではどれも出さない。
- 笑みは、口角の値から横に引く値を引いたものとし、「い」と言っても笑わない。頬が上がる（`CheekSquint`）ことでも笑みになる。
- 5つの口の形は、合計が1を超えないよう比で分ける。
- VRMには眉の表情がないため、眉は感情（驚き、怒り、悲しみ）で見せる。
- 感情とまばたき、口、視線の重なり（VRM 1.0の`overrideBlink`、`overrideMouth`、`overrideLookAt`）は、モデルの設定に従う。
- 視線は角度ではなく、モデルの範囲に対する割合で渡す（5.2）。
- 既定の値は、利用者のカメラでの確認から決めた（100%は利用者が調整した値）。
- Expression Signal（`FaceTarget.Signals`、`ExpressionSignal`ごとに0〜1）は、ほかの制御（猫耳、しっぽ等のExtension Motion）が反応する値で、モデルの形式と顔の動かし方によらない（方式設計7.7、7.8）。値は、感情の重み（笑み、怒り、悲しみ、驚き）、目それぞれの開き（アバター自身の左右）、口の開きで、モデルに合わせる前に計算する。ほかの値と同じく補間し、顔を見失うと中立に戻る。v0.1.0では使う側はまだない。
- 両目のまばたきしかないモデルには、目ごとの値のうち小さい方を渡す。目ごとのまばたきしかないモデルには、両目の値をそれぞれへ渡す。
- MMDのモデルの片目の表情は、ウィンク、ウインク、半角のｳｨﾝｸ・ｳｲﾝｸのどの書き方でも見つける（`MmdExpressions`）。PMXの読み込みが書き方ごとに別の名前（`wink`、`wink0`など）にするため、「ウインク」と書くモデルは片目の表情がないものとされ、ウインクで両目が閉じた（利用者の指摘、2026-12-30）。

#### 顔を部位ごとに動かす（FacePart）

部位ごとの形を持つモデルでは、目、眉、口を別々に動かす。モデルによっては、VRMの顔全体の表情が、笑みで目を閉じて口を開けるためである（VRoidの`Fcl_ALL_Joy`）。

- 部位ごとに動かすのは、モデルの形の名前が既知の規則に合うときだけとする（`FacePartProfile`。今はVRoidの`Fcl_EYE_*`、`Fcl_BRW_*`、`Fcl_MTH_*`）。両目を閉じる形と5つの母音の形がないモデルは、標準の表情のままとする。
- 部位ごとに動かす間は、標準の表情を0のままにする。視線はどちらでもLookAtで動かす。
- 合うかどうかは、読み込むたびに形の名前から決め、ログに記録する。Setupの画面で表情の対応を選べるようになったら、Avatar Profileに保存する（17章）。

| 部位 | VRoidの形 | 方法 |
|---|---|---|
| 目を閉じる（左、右） | `Fcl_EYE_Close_L/R` | 標準のまばたきと同じ（両目を一緒に、ウインク）。笑みでは閉じない |
| 見開いた目 | `Fcl_EYE_Spread` | `EyeWide` |
| 怒った目 | `Fcl_EYE_Angry` | 下げた眉の半分 |
| 上げた眉 | `Fcl_BRW_Surprised` | `BrowInnerUp`と`BrowOuterUp`の大きい方から、悲しい眉を引く |
| 下げた眉 | `Fcl_BRW_Angry` | `BrowDown` |
| 悲しい眉 | `Fcl_BRW_Sorrow` | `BrowInnerUp`と`MouthFrown`の小さい方 |
| あ、お、う | `Fcl_MTH_A/O/U` | 標準の表情と同じ。「あ」は、口角が上がる分だけ開いた笑みに譲る |
| い、え | `Fcl_MTH_I/E` | 横に引いた唇（`MouthStretch`）：少し開けば「い」、大きく開けば「え」 |
| 閉じた笑み | `Fcl_MTH_Fun` | 口角 × 口の閉じ具合 |
| 開いた笑み | `Fcl_MTH_Joy` | 口角 × 口の開き |
| への字 | `Fcl_MTH_Sorrow` | `MouthFrown` |

- 開いた口の形（あ、い、う、え、お、開いた笑み）は、合計が1を超えないよう比で分ける。
- 笑った目（`Fcl_EYE_Joy`）は使わない。目は自分のまぶたでだけ動く。部位の形のないモデルは、標準の`Happy`を使う。
- 6つの調整（下記）は、部位の値にも同じく効く。調整の画面のバーは、部位の値から出す。
- 52のARKitの形を持つモデル（Perfect Sync）は、同じ仕組みに規則を1つ足して、後で加えられる（17章）。

#### 表情の調整（FaceTuning）

顔の動きの大きさは人によって違うため、利用者が部位ごとに感度を変えられる。

| 部位 | 変わるもの |
|---|---|
| 目の閉じやすさ | まばたきの曲線 |
| ウインク | 片目だけ閉じてよいか（オンかオフ、既定はオフ） |
| ウインクのしやすさ | ウインクとみなす両目の差（ウインクがオンのときだけ） |
| 眉 | 眉、見開いた目、への字の曲線（驚き、怒り、悲しみ） |
| 口 | 口の開きと形の曲線 |
| 視線 | 目が範囲の端に届く、中心からの差。正面の黒目の位置は変わらない |
| 笑み | 笑みの曲線 |

- ウインクは見誤りやすいため、既定はオフで、両目はいつも一緒に閉じる。
- 値は感度（0.5〜3、50〜300%と表示。視線だけは0.1、10%から）で、曲線の両端を割る。範囲の外の値は近い端として読む。視線の下限が低いのは、MMDモデルなど、少し回すだけで目が大きく動くモデルがあるため（`FaceTuning.MinOf`）。
- 調整はモデルではなく利用者のもので、アバターを替えても残る。`avatar-settings.json`に保存する（10章）。
- 変えると、次の観測から使っているアバターに反映する。調整の画面はUIの`setup.md` 9章。
- `IAvatarExpressions.CustomNames`は、Perfect Syncのモデルに値をそのまま渡す方法を後で加えられるよう用意してある（17章）。

理由と、値の根拠になったカメラでの確認：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.4）。

### 7.5 指

段階6の2つ目で作った。

- `FingerRetargeting.TryMeasure`（純粋）は、トラッキングした手の21点から、手自身の向きで角度を読む：手のひらの回転から取る手の甲と、小指の付け根から人差し指の付け根への親指の側。角度だけなので、手の大きさにも鏡写しにもよらない。モデル自身の手が関わるのは、指の開きだけである。
- 4本の指：
  - 付け根は手のひらの側へ0〜90°曲げる：読んだ曲がりの10°（`OpenBend`）を超えた分を1.5倍（`BaseGain`）にする。MediaPipeは曲げた指を小さく読むためである。
  - 中の関節は0〜100°曲げる：指ごとに、開いた手の読みをまっすぐ、握った手の読みを100°とし、その間は比例させる（`ShownMiddle`。人差し指から小指へ、開いた手18、36、25、23°、握った手85、90、84、72°）。
  - 付け根と中の関節は、曲がりの合計をこぶしと同じ比率で分ける（47%と53%。`Arc`、`ArcShare`）。指全体が弧を描くようにするためである。合計は安定して読めるが、配分は読み取りでぶれる。ハートの片手は、左手で26°と48°、右手で46°と24°、合計は74°と70°だった（利用者の記録、2026-10-30）。付け根だけを曲げて先を伸ばした指は、丸めた形で表示する。触れ合っていて横から見えている両手では、代わりにカメラに見える配分で分ける（下記）。
  - 先の関節は、中の関節の3分の2曲げる（`EndShare`、最大80°）。中の関節を曲げて見せるときは、読み取りの方が大きければ読み取りのとおり曲げる。指ごとの開いた手の読み取り（40、25、22、42°。利用者の記録の90パーセンタイルほど）までは曲げず、その40°先で80°、その間は比例させる（`ShownEnd`）。中の関節を10°曲げて見せるところから使い始め、30°から完全に使う（`EndReadFrom`、`EndReadFully`）。両手のハートでは人差し指の先の関節が51〜68°と読まれ、握りこぶし（41〜48°）より大きかった。中の関節の割合で見せると指がまっすぐのままで、ハートがとがった屋根の形になった（2026-12-16）。開いた手の先の関節の読み取りは偶然に左右され（人差し指で12〜50°）、中の関節はまっすぐである。
  - 付け根では、人の指が手のひらの中で指す向きへ、それぞれの指を向ける。向きは4本とも同じ線、手首から中指の付け根への線から測る（`Fan`、`Fans`）。回す量は、この角度からモデル自身の指が基準姿勢で指す角度（`FingerRest.Fans`）を引いたもので、指が曲がるほど小さくする。指は自分の中手骨からどちらへも35°まで（`MaxSpread`）。角度は、手のひらか手の甲がカメラを向いている分だけ画像から読み（`FacesCamera`。法線のうちカメラの軸に沿う割合が0.55から、0.75で完全に）、それ以外はトラッキングの位置から読む。位置の奥行きは、平らな手の人差し指を小指の側へ10〜15°傾けて読んでいた（2027-01-01、[decisions/avatar-motion.md](../decisions/avatar-motion.md)）。
  - 手を真横から見ているとき、関節の多くが画像の上で手前の指に近い指は隠れていると判定し（`HiddenFingers`：手のひらの長さの20%以内、3関節のうち2つ、手のひらの法線がカメラの軸へ0.7以下）、近くの見えている指の曲がりへ寄せる（`FollowSeenFingers`：隣の指をそのまま、一つ離れるごとに4分の1の重みで）。隠れ具合は連続的にとり、境目で読まれた関節が指を隠したり隠さなかったりしないようにする：関節は届く範囲の半分以内で完全に、1.5倍から先では隠れない（`HiddenSoftness`）。3関節のうち2つ分で指は完全に隠れ、手を真横から見ているかは法線0.8から0.6にかけて判定する（`EdgeOnSoftness`）。MediaPipeの手には関節ごとの見え方がなく、奥の指は推定にすぎない。ハートの片手では小指が手前で、奥の3本は小指と違う読み取りになった（利用者の記録、2026-10-30。91〜98%のFrameで隠れていると判定）。指を隠すのは指だけなので、手のひらの裏に折った指は折ったままである。すべての指が隠れているときは、それぞれの読み取りを使う。
  - 両手が触れているとき（`HandPose.Touching`）は、触れている度合いに応じて、小指の中の関節を少なくともカメラに見えるだけ曲がっていると読み（`SeenBend`。画像は16:9とみなす）、ほかの指が見えている指に合わせた後に、小指をそこまで、ただし薬指より深くは曲げない。記録「1218」（2026-12-18）のハートでは、片手の小指が中の関節で奥行きでは19〜26°、画像では38〜59°と読まれ、薬指と中指が25〜30°のところ7〜20°で、ハートから立っていた。利用者は小指が十分に曲がらないとした。そこではほかの指は奥行きと画像で同じように読まれていた。ほかの指が合わせる前に上げると「1215」の人差し指と中指が30〜40°余計に曲がり、上限なしでは画像の読みが薬指を最大60°超えた。「1218」のハートで小指の曲がり（付け根と中）は片手で中央値56°から85°（薬指は104°）になり、ほかの指は「1218」「1215」「1216」で変わらなかった。
  - 最後に、両手が触れ合い、横から見えているときは、付け根と中の関節の合計を、カメラに見える配分で分ける。配分は片手の4本で1つとする（`SeenBaseShare`、`ShareBends`）。効かせる度合いは、両手が触れている度合いと、指の付け根の並びがカメラの軸に沿っている度合い（`SideOn`。0.55から効き始め、0.75で完全に効く）による。横から見えていれば、画像に曲がりがそのまま写るためである。合計と先の関節は変えない。記録「ハート２」（2027-01-01）のハートでは、人の指は手のひらからまっすぐ伸びて中の関節で77〜97°曲がっていたが、アバターは48°と45°で、ハートが平たくなり内側がほとんど閉じていた（利用者の報告）。
- 親指は利用者の親指と同じ向きを指す。親指の付け根から先端への向きへ、アバターのRootの空間で付け根の骨を回す（`ThumbDirection`）。手のひらの中の角度にしないのは、表示する手のひらが追跡した手のひらとずれることがあるためである（利用者の記録で30°、2026-10-30）。モデルの親指は固有の向きで休んでいるので、関節を曲げるだけでは、ハートの片手で顔の方を指した（利用者の報告）。親指を握り込むにつれてこの向きは効かなくなり、手が見えないときはモデルの向きのままである。両手が触れ合っている間（`HandPose.Touching`、Tracking詳細設計6.4。触れ合う手が自分の奥行きを保つのと同じ判定）は、親指は横と縦の向きだけを使う：両手のハートでは親指が指の奥にあると推定され、体の方へ向くと読まれて、手の陰に隠れていた。親指の先も近いとき（横と縦で手のひら1.6つ分以内、2.5つ分から使わない。`ThumbsMeet`）は、両方の親指を、置いたアバターの手での先の位置の中間へ向ける（`Meeting`。親指の付け根と長さは姿勢をとったモデルから`Thumb`で求める）。両方がトラッキングの向きに従っている分だけ。ハートで人の親指は触れていても、トラッキングの先は手のひら0.8〜1.6つ分離れ、置いた手では離れて見えた。両手が触れ合う間は、各親指の先を、人の人差し指の先から見た人の親指の先の位置（`ThumbFromIndex`。横と縦を手のひらの数で求め、モデルの手のひら`HandRetargeting.Palm`で換算する。触れている度合いに応じて画像から読む。利用者のハートでは、トラッキングの位置は2つの指先を画像より4分の1から3分の1ほど近く読んでいた）へ向ける。その線上で親指の先が来る所へ、人の距離より40%まで遠く、または10%まで近く動かし（`ThumbTarget`、`ThumbTargetStretch`、`ThumbTargetShrink`。先より手前の目標へ向けると、親指が目標を通り過ぎて左右が交差した）、親指が合わさる分だけ2つの目標の中間へ寄せ（`TargetsMeeting`）、ほかの指先も合わさっている分だけ、両方の親指が同時に届き、人の人差し指の先から見た親指の先と同じ高さの所へ移し（`ThumbsReach`。そこで余る長さは見る人の側へ、親指の長さの0.4倍まで傾ける、`ThumbsReachFront`。下へ向けるとハートが縦長になった。長さの決まった親指をほかの所へ向けると、通り過ぎて交差するか、届かずに離れる。親指の付け根どうしを結ぶ線の近くでは、人差し指の先と反対の側を選ぶ）、合わせて人の親指の位置から手のひら0.6つ分までにとどめ（`Near`、`MostThumbMove`）、関節の曲がりも含めた先がそこを指すよう親指を向ける（`ThumbToward`。求めた先を目標へ4回向け直す、`ThumbTowardSteps`）。トラッキングの向きに加わる分だけを、手から見た向きで時間をかけて追従させ（`ArmMotion.MeetFollowSeconds`、0.3秒）、トラッキングの動きはすぐに見せる。読んだまま加えると、両手が合わさるときや、トラッキングが手を一瞬見失うたびに親指が跳んだ（2027-01-01の利用者の報告、[decisions/avatar-motion.md](../decisions/avatar-motion.md)）。判定に必要な骨がない手では、上の中間へ向ける方法を使う。モデル自身の手からトラッキングの向きで向けると、利用者のハートの親指は、人差し指の先から見て人の親指と20〜50°違った（2026-12-17）。手も親指のために回す（7.10）。
- 親指は、先が人差し指の付け根から手のひらをどれだけ横切ったかで握り込む：手のひらの幅の-0.3（`TuckFrom`）から、0（`TuckFull`）で完全に。先の位置で、握り込んだ親指と、握った手から立てた親指を見分ける。先が曲げた指に触れているときだけ数える：4本の指の中ほどと先の関節のうち最も近いものまでの距離が、手のひらの長さの0.4以内で完全に、0.55からは数えない（`OnFingers`、`OffFingers`、`OnTheFingers`）。ハートの親指は同じくらい横切っていても、指から離れている。
  - 握り込むと、親指の関節はすべて手のひらを横切る向き（小指の方）に曲がる：付け根で30°（`MaxThumbFold`）、中と先の関節で少なくとも85°と60°（`ThumbTuckBend`、`ThumbTuckEndBend`）。途中はその割合だけ動かす。親指は手のひらの上で、握った指の下に収まり、じゃんけんのグーでは隠れる。
  - それ以外のとき、親指の中（0〜60°）と先（0〜80°）の関節は、角度の20°（`ThumbOpenBend`）を超えた分を1.5倍（`ThumbGain`）にして曲げる。両手が触れているとき（`HandPose.Touching`）は、触れている度合いに応じて、少なくともカメラに見えるだけ、つまり画像上の親指の骨どうしの角度だけ曲げる（`SeenThumbBends`。画像は16:9とみなす、`HandPose.ImageAspect`）。両手のハートでは親指がカメラの視野を横切っており、トラッキングは奥行きでほぼまっすぐ（6〜14°と12〜28°）に読んだが、画像では25〜40°と12〜42°曲がり、先がハートの先端へ下に向いていた。親指はまっすぐに見え、利用者はハートが見えにくいとした（記録「1218」、2026-12-18）。今は20〜38°と11〜43°になる。中と先の関節が曲がる向きも、触れている度合いに応じて、カメラに見える向きにする（`ThumbCurl`。画像での最初の骨から最後の骨への向きの変化。10°（`CurlFrom`）までは使わず、25°（`CurlFully`）から完全に使う）。モデルの手のひらを横切る向きに曲げると、曲がる向きが、親指を向けるときの付け根の回り方で決まってしまう。記録「ハート_親指」（2026-12-31）では、人の親指は付け根の水平より10°上から先の45°下へ曲がっていたが、アバターの親指は25°下から15°上へ反り、ハートの下がとがらず平らになった。今は人と同じく先が下を向く。付け根はひねらず、関節の曲がる向きだけを変える（付け根をひねると周りの肌がねじれる）。
- `FingerRest`は、読み込み時に測った骨の位置（`AvatarBodyShape`、7.6）から、指の骨ごとの向き、手の甲の向き、親指の側の向きを持つ。モデルにない骨では典型的な手を使う。`FingerRetargeting.Rotations`（純粋）は、各関節をモデル自身の軸で回し（4本の指は手のひらの側へ、親指は手のひらを横切る向きか、上の`ThumbCurl`の向きへ）、親の回転を引き継いで、手の最終の回転（7.6と7.8の後）に載せる。
- `HandMotion`は、手のひらと同じ観測の時計で指を動かす（7.3）。手を見失う間は保ち、その後1秒かけて軽く握った手（`FingerPose.Relaxed`：15°、20°、10°。親指は5°、10°、10°）へ戻す。手のトラッキングがないときも軽く握ったままにする。表示する角度は1秒に最大600°までしか変えない。
- 観測ごとの角度は、止まっているところでは落ち着かせ、動くところではすぐ通す（`FingerSmoothing`）。観測自身の時刻で行う：表示する角度は、測った値がその幅の内にある間はとどまって0.3Hz（`DriftCutoff`）でそちらへ寄り、幅を超えた分だけ測った値と一緒に動く。幅は、測った値の最近のノイズ（2階差分の半分を1Hzで追う。`NoiseCutoff`）の1.5倍（`NoiseBands`）で、3°（`MinBand`）から20°（`MaxBand`）まで。安定して読める指はよく追い、握りこぶしに隠れた親指のように読みが乱れる指はとどまる。同じ観測を次のFrameで読み直した値は、ノイズを変えない。親指の向きも、成分をラジアンとして重み付けて同じく行い、親指を向ける割合は測ったままとする。手を親指のために回し、親指を向ける先とする、人差し指の先から見た人の親指（7.10、上記）も、手のひらの数をラジアンとして重み付けて毎Frame同じく落ち着かせる。トラッキングは手の形が追いつくよう各手の関節を軽くしか平滑化せず（12Hzより強くはしない。トラッキング詳細設計8.2）、そこから求めた角度は揺れる。利用者が止めたハートで、腕は1Frameに0.2mm未満しか動かないのに、指の角度が0.1〜0.2秒ごとに3〜5°行き来していた（記録「1215」。止まっているときだけ落ち着かせることを利用者が選んだ）。変化に応じてCutoffを上げる低域通過（One Euroの考え方、2026-12-18）で落ち着いたが、トラッキングの2Hzと合わせて、指は利用者の10の記録で観測から約137ms遅れていた。幅とし12Hzにすると78msで、人が指を止めていたところでの0.5秒の平均の周りの動きは1.30°から0.97°になった（2026-12-24）。0.2秒で閉じる握りこぶしには幅の内で追いつき、観測ごとに75°の範囲のどこかに読まれる指は、読みの3分の1未満しか動かない（`FingerSmoothingTests`）。
- 3つのサンプルのモデルで確かめ（`VrmLoaderTests.Fingers_CloseTheModelsOwnHand`）、描画の道具（14.1）で描いて確かめる。
- 値は1人の本人と1つのモデルで調整した。曲がり方は人とカメラで変わるので、利用者が4本の指と親指の強さを合わせられる（`FingerTuning`、それぞれ50〜200%、既定は100%）。読み取った曲がりから開いた手の分を引いた後で掛けるので、開いた手はどの値でも開いたままである。親指を握り込む動きは指先の位置で決めるので、変わらない。調整はモデルではなく利用者のもので、`avatar-settings.json`に保存する（10章）。モデルごとの調整は、必要になったときに加える（#67）。

理由と、値の根拠になった読み：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.5）。

### 7.6 腕を頭と胴から避ける（ArmClearance）

向きだけを写す（7.1）ため、本人と体格の違うアバターでは、腕が頭や胴に埋まることがある（アニメ調のモデルの多くは、腕に対して頭が大きい）。腕が頭や胴に入るときだけ、外に出る最小の角度で回す（`ArmClearance`、純粋関数）。モデル固有の情報で体格の違いを吸収する方法の1つである（方式設計7.6）。

- 体の形（`AvatarBodyShape`）：読み込んだ直後、基準姿勢のときに1回測る（8.2）。上半身の骨の位置、頭の楕円体、胴の各部、上腕・前腕・手の太さ、手の長さを持つ。
  - Meshの各点は、それを最も動かす骨を、最初のHumanoidの骨までたどって分ける（袖は腕、髪と耳は頭）。
  - 頭は、頭の点を囲む楕円体とし、首より下へ垂れる髪は除く。
  - 顔（`AvatarBodyShape.Face`）は、手を顔の近くへ置くのに使い（7.10）、頭の点のうち揺れる骨が動かさない点を同じように囲む。そのような点がなければ頭とする。あるモデルでは三つ編みで頭が34cmの幅になり、同じ幅の顔では、頬に見えた手が顔の横へ置かれた。それらの点が顔の各所でどこまで前へ出ているかも測る（`AvatarBodyShape.FaceFront`、7.10）。
  - 胴は、Spine、Chest、Upper Chestそれぞれの点を囲む直立の楕円柱で、その骨とともに回る。点が20未満の骨は測らない。
  - 腰は、太ももとそこから下がる物（スカートは腰か太ももにSkinされる）とともに、隙間なく積んだ4つの直立の楕円柱とする。それぞれ高さの4分の1で、自分の点を囲むので、裾の広がるスカートも形を保つ（`AvatarBodyShape.Hips`、`HipsBands`）。腰の基準の位置に置いたままにする。立っている間の腰の回転と移動は1〜2°と1cmだけである（7.9）。
  - 揺れ物（VRMのSpringBone、MMDモデルの揺れる剛体、VRChatアバターのPhysBone）が動かす骨から下がる物は、胴と腰から除く（頭と腕からは除かない）。マントや揺れるスカートは揺れで動く布で、腕の外側に垂れるか、よけるもので、腕を出すべき体ではないからである。利用者のMMDモデルでは、胸の骨に付いたマントで胸が幅79cm、骨から61cm下まで、腰が幅44cmと測られ、下ろした腕が外へ開いた（利用者の画面の録画、2026-12-09）。除くと18cmと24cmになった。
  - 大きさは、各軸の両端それぞれ5%の点を除いて測る。
  - 腕の太さは、中ほどの点の骨からの距離の中央値とする。Meshのない腕は、上腕の長さの割合とする。
  - 測れないときは`null`とし、腕はトラッキングのままにする。
- 接触：腕は3つのCapsule（上腕、前腕、手）とし、それぞれを、その太さだけ大きくした頭か胴の各部と比べる。上腕は胴と比べない。
- 胴の各部は手足の太さの半分だけ大きくし（`TorsoContactShare`）、前（+Z）か中ほどを横切ったときだけ入ったとみなす。横や後ろに触れるだけでは数えない。
- 回すのは奥行きだけである：腕は、腕とカメラの軸を含む面の中で回り、カメラの画像の上での向きは保つ。トラッキングが最も不確かなのは奥行きだからである（Tracking詳細設計8.4）。横へ出すのは、頭の横に上げた腕（下記）と、腰の横の手（手順3）だけである。
  1. 上腕が頭に入るか、肘が胴に入るとき、上腕を肩の周りに回す。
  2. それでも前腕か手が頭か胴に入るとき、前腕を肘の周りに回す。手が半分以上顔で置かれているとき（7.10）は、頭については行わない。顔で置いた手はすでに顔の前にあり、頭の部位は髪まで含んで顎の下まで届くため、前腕と手をそこから出すと、口に当てた手が目まで上がるか、頬の外へ出た。手は最後に、見せる姿勢で顔そのものの前面より前に出す（`FacePlacement.InFront`、7.10）。
  3. 腰と太もも：前腕か手は、どの面から入っても入ったとみなす。スカートの横の手は埋まって見えるからである（胴の横に袖が触れるのは布と布で、自然に見える）。まず前腕を肘の周りに回し、それでも入るときは腕全体を肩の周りに回す。前か後ろを横切るときは前か後ろへ回す。横から入るときは横へ出す（そこから出る道はそれしかない）。ただし、前腕が下向きから45°以内（横へ出している間は60°以内）のときだけである。おなかの低い所で前を横切る前腕は、腰の前で振れるだけになるからである。出す向きは、別の面の方がはっきり近くなる（帯の大きさの0.2）まで保つ。
  4. 腕どうし：前腕どうしが互いの太さより近づくか、片方の手がもう片方の前腕に当たるとき、当たる所で前にある腕を、まず腕全体を肩の周りに前へ回し（前腕は回さずに運ぶ）、残りを前腕で肘の周りに回して、もう片方の前を通るようにする。人の組んだ腕の前側は、前腕を横に向けたまま肩から前へ出るからである。前腕を先に肘で回すと、カメラの画像では向きは同じでも短く見え、手首が自分の側へ戻った（2026-12-13の記録で肩幅の3分の2、組んだ腕が手を重ねた形に見えた）。前腕は長さの4分の3までを数え、手どうしは数えない。そのため、組んだ手は離さない。後ろ側の腕の手は、前の腕を押し出さない。組んだ腕では、その手はもう片方の腕の下に入って隠れるからである。2026-12-09には腕全体を先に回すと前の腕が6cm上がり8cm前へ出たが、いまは手を置く処理（7.10）が組んだ前腕を前後に離して置くため、残りは小さい（肘が2〜3cm上がる）。交差している間は1.5cmの隙間を保つ。前にある腕は、もう片方が5cmより前に出るまで保つ。
- 上げた腕は、この手順でも上の手順でも、揺れる髪を除いた頭（`AvatarBodyShape.Face`）から避ける。人の上げた腕は髪や耳に触れるからである。髪まで含む頭の部位から避けると、ウサギの耳のアバターは、左の上腕をカメラの画像で人より43°外へ上げた。その頭の部位は横に髪込みで17cm、髪を除くと8cmある（本人の腕を上げた録画、2026-12-27）。いまは3°。上げた腕とは、前腕が上向きから45°以内、上腕が60°以内（上げている間は60°と75°以内）の腕で、`ClearanceSides.LeftRaised`と`RightRaised`に保つ。その頭に入るときは、上の手順より先に、自分の側へ横に出す。肘が頭の中心より自分の側にあるとき、腕全体を肩の周りに、カメラの画像の上で自分の側へ回す。回す角度は、上腕、前腕、手が頭から出る最小の角度で、肘の曲がりは保ち、手も一緒に回る。人は腕を頭の横に上げ、頭の前や後ろには上げない。奥行きで回すと、腕に対して頭の大きいアバターで、頭の横に伸ばして上げた腕が前か後ろへ倒れ、短く見え、肘が曲がったように見えて頭に乗った（本人の手を上げた録画、2026-12-27：人の肘の曲がりは15〜25°で、アバターは50〜70°）。手が半分以上顔で置かれているとき（7.10）、両手を半分以上合わせているとき（7.10。下記のとおり一体として避ける。それぞれ自分の側へ出すと両手が離れる）、肘が頭の中心を越えているとき、肩が頭に入っているときは行わない。60°（真横の向きの5°手前まで）で出られないときも行わない。そのときは上の手順で、これまでどおり奥行きで回す。頬や顎に当てた手も前腕は上を向くが、上腕は下を向く。横へ出すと、頭に対して腕の短いアバターでは、手が顔の前ではなく顔の横の髪の中に来た（本人の2026-12-25と2026-12-26の録画）。人の上げた上腕は上向きから11〜36°だった。
- 触れ合っている両手（7.10）は一体として避ける。上の手順の後、触れていて腕が支えている（7.10）分だけ、各手首を、多く動いたほうにほぼそろえて動かし（それぞれの動きの長さの4乗で重み付けし、2つが同じ長さの所で跳ばないようにする）、避けた手がもう片方を連れていく。互いに逆へ動いた分、つまりそれぞれの側へ避けた分は、逆である分だけそのままにする（`ArmClearance.AsOne`。腕は`ArmReach.WristsMoved`と同じに届かせる）。それぞれ別に避けると、顔に対して腕の短い、頭の大きいアバターで、顔の横のハートへ反対側から伸ばした腕が5cm戻り、もう片方はそのままで、合っていた指先が手のひら2個分離れた（2026-12-26）。これで腕が頭か胴に触れるフレームは5.7%から5.8%になった。多くは顔で保つ手で、顔に触れてよい。
- 前か後ろか：手足の先が入った部分の中心より前なら前へ、後ろなら後ろへ回す。選んだ側は、先が反対側へ5cmより大きく動くまで保つ（`ArmClearance.ClearanceSides`）。反対側を試すのは、最初の側で外に出られないときだけである。最小の角度は二分（12回）で求める。
- 2D（Tracking詳細設計8.6）では、腕はいつも体の前へ出す（`frontOnly`）。
- 上限：60°まで、カメラの軸に5°より近づけない。肩が入っている頭、肘が入っている部分は除く。
- 時間（`ClearanceMotion`）：足した回転は時間で追い、0.16秒で約3分の2まで進む（7.11）。トラッキングした動きそのものは遅らせない。
- 頭と胴の各部は、胴の回転と頭の向き（`FaceTarget.Head`）とともに動く。`ArmMotion`が毎Frame`BodyMotion`の出力に適用する。`AvatarController.Body`は見せる姿勢で、これと、回る速さの制限（7.8）と、手を顔から出すこと（7.10）の後の姿勢である。
- 分かっている限界：奥行きだけでは外に出られない姿勢（頭の上を横切る前腕等）は中に残る。側が替わると、腕は0.1〜0.2秒かけて反対側へ動く。すねからは避けない。すねにSkinされた服は測らない。腰に付いた尻尾は、帯を後ろへ広げる。髪を除いても腕に対して頭の大きいアバターは、腕を人より外へ上げる（登録済みのそのような2体で約30°）。

理由と、記録で比べた方法：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.6）。

### 7.7 手と前腕のねじれ（HandRetargeting）

段階6の1つ目。

- 手のひら（`HandPose.PalmRotation`）を、アバターのRoot空間での手の回転にする。基準姿勢では、手のひらは下で、指は腕に沿う。鏡写しでは、本人の反対の手を使い、X = 0の面で反転する。
- 手は手のひらの回転をすべて受け持つ。手の奥行きは、Trackingで前腕のものから決める（Tracking詳細設計8.4）。
- ねじれは中立から測る：手の甲が肘の蝶番の軸に沿う向き。手のひらを横切る線（小指の側から親指の側へ）で読む。手首の上下の曲げは、この線を軸に手を回すだけなので、読みを変えない。回外（手のひらを上）を正とし、新しく読むときは、回内へ150°を超える読みは回外として読む。各Frameの読みは、前の読みから続けて読む（`ReadOn`）：折り返しを越えて回り続ける手のひらは、さらに120°まで同じ向きの回りとして読む（`FollowPastWrapDegrees`）。見つけ直した手は新しく読む。
- 前腕と手首は、中立から±90°まで回す。それを超えるねじれは除く（肩は回さない）。
- 手は前腕から最大100°まで曲げる（`MaxWristBendDegrees`、`WithinBend`）。それを超える分は前腕の方へ戻す。手を上げる途中で手を見つけ直したとき、前腕がまだ垂れたまま手が上を向き、0.25秒の間145°曲がった（2026-12-16）。100°を超える曲がりは、利用者の記録のフレームの0.1%だった。さらに曲がって読まれた手は、130°から前腕に付いていく向きへ寄せ、170°からは完全に前腕に付いていく（`FollowForearmFromDegrees`、`FollowForearmFullyDegrees`）。前腕に沿って反り返った手がどちらへ傾くかは向きからは分からず、100°に収めると、あるFrameでは一方へ、次のFrameでは反対へ傾いた。
- 手は、腕と前腕が垂らした姿勢から戻って見えている分までしか、前腕から回さない（`ArmMotion`。7.2のなめらかにした度合いによる）：腕をカメラ画像の中へ上げるときのように、手は腕より先に見つかることが多く、垂れたままの前腕の上で回すと前腕に沿って反り返り、腕が戻るにつれて大きく回った。
- 前腕の骨がねじれの半分（`ForearmTwistShare`）、手首が残りを受け持つ。
- 読みの折り返し（回外210°、回内150°）までは、届く範囲を超えたねじれをその端に保つ。折り返しを越えると、前腕の分を、その120°の間に、反対の向きの回りとして読んだときの値へなめらかに戻す（`Split`）。そのため、折り返しを越えて回り続ける手のひらも、反対の向きの回りとして読み直したときも、手は跳ばない。
- 手のひらを横切る線が前腕に沿うまで回った手（手首を横へ曲げられる範囲を大きく超えたとき）は、ねじれを読めない：両者の間の正弦が0.2未満では読まず、0.5からは完全に読む。一部だけ読めるねじれはその分だけ使い、残りは手のひらのままにする。
- 表示する手のひらは、1秒に720°より速くは回らない（`HandMotion.MaxDegreesPerSecond`）。
- 手は体とは別に推論されるため、`HandMotion`は顔と同じ時間の扱いをする（7.3、8.4）：補間し、見失うと0.5秒保ち、1秒かけて前腕に従う向きへ戻り、見つかると0.2秒で戻る。
- 見失って保つ手は、前腕に乗せて運ぶ（`HandMotion.FollowForearms`、`HandRetargeting.Carried`）。Rootの空間での向きではなく、手首での曲がりを保つ。Rootの空間で保つと、速く振る間に見失った手は最後に見えた向きを向いたまま前腕だけが振られ、手首が大きく折れ、前腕も古い手のひらへ向けてねじれた（利用者の2026-12-09の記録では、速く振る区間で手が見つかったのはFrameの18%と4%）。
- `ArmMotion`は、体の動きの後に手を回し、体の近くの手を置き（7.10）、その後で腕を頭と胴から避ける（7.6）。

理由と、その根拠の計測：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.7）。

### 7.8 腕の回る速さ（SteadyMotion）

上半身の最後の段で、腕の骨（上腕、前腕、手）は、向きを1秒に720°（60Frame/秒で1Frame 12°）、ねじれを1秒に360°（1Frame 6°）より速くは変えない。胴には上限を設けない。向きとねじれは別々に制限する（`SteadyMotion.Limit`、純粋）。ねじれの変化はほとんどがノイズなので、上限を低くする。すべての回転に追いつくことより、安定して自然な動きを優先する（利用者の決定）。

計測：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.8）。

### 7.9 立っているときの小さな動き（IdleMotion）

下半身は、脚のトラッキングなしで、腕を下ろした基準姿勢のまま止まっていたため、全身が映ると人形のように見えた。立っている人に自然に出る小さな動きを、アバターの側で作って足す（利用者の決定、2026-12-08。3Dステージの前に、全身が生きて見えるように）。

| 動き | 内容（大きさ100%のとき） | 骨 |
|---|---|---|
| 呼吸 | 約4秒に1回（3.4〜4.8秒の間でゆっくり変わる）、胸が1°後ろへ起き、肩が0.8°上がる。深さも30秒ほどの周期で70〜100%に変わる | Chest、Upper Chest（半分ずつ。Upper Chestのないモデルでは Chestが全部）、左右のShoulder |
| 重心の移動 | 9秒ごとの区切りの中の0〜3秒の所から、1.5秒かけて体重をかける足を替える（間隔は6〜12秒）。腰は立つ足の側へ1 cm（身長1.6 mのとき。身長に比例）動き、その側が1.5°上がり、1°そちらを向く。左右は交互で、寄り方は60〜100% | Hips（位置と回転） |
| 腰の追従 | 上半身（胴の上端）の回転の10%を、腰も回る | Hips |
| 足の接地 | 足首は基準姿勢の位置から動かない。2つの骨の脚の計算（余弦定理）で、膝を腰の向く前へ曲げ、太ももと脛はねじらない。腰が上がって脚が届かないときは、届くだけ腰を沈める。足は基準姿勢の向きのまま | 左右のUpper Leg、Lower Leg、Foot |

- 大きさは動きごとに0〜200%で、アバターごとに保存する（`avatar-profile.json`の`idle`、6.3。利用者の決定、2026-12-08）。0%の動きは止まり、すべて0%なら以前の止まった姿勢になる。最初は控えめな大きさにした（利用者の決定。デモで確かめた、2026-12-08）。
- どの動きも時刻だけの純粋関数（`IdlePose`、`LegReach`）とし、乱数の状態を持たない。間隔と大きさの揺らぎは、区切りの番号から作る値（ハッシュ）と、周期の合わない正弦で作る。同じ時刻なら同じ姿勢になり、Testで確かめられる。時刻はアプリの時計の秒（大きな値）なので、倍精度で計算する。
- 頭と腕はRoot空間の回転で置くため、腰が動いても向きは変わらない（7.1）。首は呼吸を含まない胴から求めるので、呼吸で頭は揺れない。腕の回避（7.6）は呼吸と腰の動きを知らないが、どちらも1〜2 cm、1〜2°以内で、当たりは変わらない。
- トラッキングがない間も、見失っている間も続く。
- Hips、両脚の骨がないモデルでは腰と脚を動かさず、呼吸だけにする。
- `AvatarController`が、上半身を置くときに呼吸を各骨の回転に掛け、その後に`IdleMotion.Apply`が腰と脚を置く。1Frameに数十の回転の計算で、メモリを確保しない。

### 7.10 体の近くの手を本人と同じ場所へ置く（ArmPlacement）

骨の向きだけを写すと（7.1）、本人と体格の違うアバターでは手が別の場所に来る。利用者の記録では、組んだ腕が胸ではなくおなかの前に来て、手が反対の袖を突き抜けた（2026-12-08）。そこで、体の近くの手は、アバターの体格に合わせて本人の手と同じ場所へ置く（利用者の決定、2026-12-08：「人間の動きと同じに」）。

- 本人の手首：トラッキングした上腕と前腕の向きと、標準的な人の体格から求める。肩の関節の間の距離に対する割合（上腕0.65、前腕0.68、肩から股関節まで1.4、胸の厚みの半分0.33）で、胴の向きを基準に肩の中央から表す（`PersonArm.PersonWrist`）。割合だけを写すので、本人の大きさは関係しない。
- アバターの手首は、自分の体の同じ割合の所へ置く。左右は上腕の骨の間の距離の割合、上下はそこから太ももの骨（ないときは腰の骨）までの長さの割合とする。前後は、胸の中では上胸の部分（7.6、ないときは胸）の厚みの半分の割合とする。胸の前の組んだ前腕の場所（本人の肩幅の0.3）では、胸の表面から前腕の太さまでとし、それより前ではアバターの肩幅に対して同じ距離とする。そのため、胸に当てた手はアバターの胸に当たり、本人の胸に組んだ前腕はアバターの胸に乗る。距離だけで写すと、上腕の骨が近い利用者のMMDモデルでは、胸から6〜9cm前に浮いた（2026-12-09）。
- 腕は2本の骨のIK（余弦定理、7.9の脚と同じ）で届かせる。肘は、トラッキングした上腕の向く側へ曲げ、骨の長さは保ち、届かない所へは真っすぐ伸ばす（`ArmReach.Reach`）。各骨は、トラッキングした向きから最小の振りで回してねじれを保ち、手は前腕とともに回す。
- 胴の近くで肘を曲げているときだけ、なめらかに効かせる。体から離れた腕（横へ伸ばす、上げる、手を振る）は、トラッキングの向きのままにする：

| 条件 | 効かない | 全部効く |
|---|---|---|
| 本人の手首の胴からの距離（`Nearness`。胴は、横は肩幅の0.6まで（横の上腕を含む）、上下は肩の線の0.15上から股関節まで、後ろは胸の厚み、前は胸の厚みに組んだ前腕の分0.3を足した所まで。距離は肩幅0.33mとしてメートルで測る） | 15cm | 5cm（利用者の決定） |
| 肘の曲がり（上腕と前腕の間の角度、`Bent`） | 30° | 60° |
| 腕と前腕がトラッキングされている度合い（`BodyMotion`の度合い、7.3） | 0 | 1 |

- 体の横に力を抜いて垂らした腕は真っすぐなので、トラッキングのままにする。本人の割合に合わせると、腕の長いアバターでは手が引き上げられて肘が曲がるからである。
- 奥行きのない体のトラッキング（2D、Tracking詳細設計8.6）でも置く。ただし、腕組みと腰に手は見分けない（`ArmInput.DepthTracked`）。この2つは手首が体からどれだけ前にあるかで見分けるが、平らにした手首はいつも肩幅の0.45前にあり、胸の前のハートも腰に手も腕組みと読まれたからである。合わせた両手は、合わせている分だけ、肩から少なくとも肩幅の0.7前に置く（`PersonArm.HeldDepth`。本人の3Dの記録で、ハートと組んだ両手の手首の真ん中の値。0.54〜1.0）。0.45のままでは、胸の前のハートの手が胸の深いアバターの胸に入り、それぞれを胸から避けると両手が離れた。2026-12-27までは2Dでは何も置かず、顔の前のハートが、片手は目に、もう片手はあごに崩れた（本人のトラッキングは2026-12-26から2Dだった）。
- 順番：`ArmMotion`は、手を回し（7.7）、腕の向きから腕組みと腰を見分けて（`ArmPlacement.Contacts`）置いた手の向きを決めてから前腕をねじり、手を置き（置いて足した分は時間で追う、7.11）、腕を体と互いから避け（7.6）、回る速さを抑え（7.8）、最後に見せる姿勢で手を顔から出す（`FacePlacement.InFront`、後述）。先に置くので、置いた手が体に入らないよう、当たりの回避が後で直す。
- 利用者の記録のように腰がカメラに映らないときは、腰の位置は標準の割合とする。手も映らないと、肘と手首はMediaPipeの推測になり、どう置いても正しくならない。READMEとカメラのヘルプで、腕を組んだり腰に手を当てたりするときは腰まで映すよう案内する。
- 腕組みと腰に当てた手（`ArmContact`、利用者の決定、2026-12-09）：どちらも、MediaPipeは見えない手首を推測する。利用者の2026-12-09の記録では、組んだ手首は反対の肘まで届かずお腹の中央で合わさり、腰に当てた手は体より15〜20cm後ろにあり、手はそのFrameの0〜70%でしか見つからなかった。そこで腕からこの姿勢を見分け（上の条件と同じくなめらかに効かせる）、手首を姿勢の置く場所へ置く。
  - 腕組み（両腕。2本の小さいほう）：曲がり、前腕が中央へ向き（向きの0.1から0.3）、手首が前にあり（肩幅の0.1から0.3）、肩より下で腰より上にあり、自分の側へ出ていない。手首は中央を肩幅の0.3以上越え、反対の肘へ向かう。前腕は胸のいちばん前の面の前に置く。後ろの腕の手首は前腕の太さと5mm、前の腕の手首はさらに前腕の太さ3本分と5mm前へ置き（前の前腕は後ろとほぼ同じ深さの肘から斜めに上がるため）、肘は横の少し前へ向ける。前にする腕は手首が前にある方とし、腕を組む途中は、もう片方が肩幅の0.1より前に出るまで保つ（`ArmPlacement.Front`。`FoldFront`として`ArmContacts.Front`に保つ）。組み終わる（0.95、`FrontHeldFolded`）と、腕をほどくまで保つ（`FoldFront.Held`）。腕をほどかずに逆に組み替えることはないが、カメラの奥行きは、もう片方の手首を何秒も前に置くことがあった。これで当たりの回避（7.6）が前腕を回して形を崩すことがない。
  - 腰に手（腕ごと。腰を測ったアバター、7.6）：45°から75°以上曲がり、上腕が横へ出て、手首が体の横にあり（横に0.25から1.8）、前になく、肩より0.5から1.7下にある。手首はアバターの腰の横へ、前腕の太さだけ外の、腰と同じ奥行きへ置き、肘は横へ少し後ろに出す。
  - 腕組みの見えない手（手の存在度、7.7）は、指を反対側へ向けて腕に回し、握るように曲げる。見えている手はトラッキングした向きと指を保つ。
  - 腰に当てた手は、見えていても見えていなくても、手のひらを腰の横に当て、指をほぼ伸ばす（利用者の決定、2026-12-13）。見えない手は指を前と下へ向ける（`HipsPalm`）。見えている手は、指の向きをトラッキングどおりに腰の横の面に沿わせ（上は向けない。体の内や外を向く指は、見えない手の向きへ寄せる。`OnHipsPalm`）、手のひらを体へ向ける。腰の手は大半が隠れるか画像の端にあり、読んだ手のひらはどこへでも向いていたからである。
  - 置いた手の向き（`ArmContact.RestingPalm`）は、トラッキングした手のひらと同じく前腕をねじる（7.7）ので、手首だけがねじれることはない。
- 両手が近いとき（両手のハートなど）は、体の前に限らず体のどこでも、手を置いた後で両手を合わせ直す（`PersonArm.Together`、`HandsApart`、`HandsForward`）。人の手首が人の手のひら（手首から中指の付け根、肩幅の0.29）の3つ分以内なら全部、6つ分から先は使わず、その間はなめらかに移る。また、腕が曲げて支えている分だけ合わせる（`PersonArm.Held`：曲がりの大きいほうの腕の`Bent`、30°から60°）。伸ばした腕を上げて頭の上で手を触れ合わせる人は、腕を向けるだけで両手が合う。腕に対して頭の大きいアバターではそうならず、両手を合わせると、手が交差して頭の上に下り、片方の肘が曲がった（本人の手を上げた録画、2026-12-27。ウサギの耳のアバターでは、伸ばした腕を真ん中で合わせると手首が頭のてっぺんに来た）。いまは人と同じ向きを向き、そのような頭の上では両手は離れる。本人のほかの録画では、両手が近いフレームの96〜100%で、曲がりの大きいほうの腕が60°より曲がっていた。この録画では20〜25°だった。同じ割合で、触れ合う両手を一体として扱い（下記と7.6）、2Dで合わせた両手を前に保つ。指のないモデルでは、幅に対する人の割合を手のひらとする。そうしないと、顔の近くの両手が顔の幅の分だけ離れたままになった（2026-12-25）。腕組みと腰の手では使わない。
  - 2つの手首は、真ん中を変えずに、人と同じ数のアバターの手のひらだけ離す。体に比べて手の大きいアバターは、体の割合で置くと手が重なり、指が交差していた。腕の向きのままでは、アバターの肩幅が狭く、体の横のハートで手が重なった。
  - 真ん中が肩から前へ、人と同じ数のアバターの前腕の長さだけ出るよう、前へだけ動かす。体の割合では大きな手が胸の近くに来て、あごに入った。
  - 手の向きは、手を置いて前腕と一緒に回る前の、トラッキングの向きに戻す。前腕と一緒に回すと、ハートの手が前へ傾いた。
  - 横と縦では、2つの手首をカメラで見た人の手首と同じだけ離す（`SeenGap`、`SeenApart`。体の手首を肩幅で測り、人の手のひらの数だけアバターの手のひらで離す）。奥行きの差はそのまま。腕の向きからの手首は大まかで、顔の横のハートでは、人は高さで0.4つ分のところ1.3つ分ずれた。
  - 人の両手が触れ合う間（`HandPose.Touching`）は、腕が支えている分だけ（`Held`）、指先（モデルの人差し指の先の関節まで。`HandRetargeting.FingerReach`）が、腕の置いた手首から奥行きで出会うよう、手をカメラへ傾ける（`FingertipsMeet`、傾きの正弦で最大0.9）。横と縦の向きは保つ。腕を置いた後、置くことで加わる分を追従させて体から離す前に行う。モデルの手首は腕から決まり、腕の割合は人と違う。斜めに向けたハートでは手首が奥行きで最大7cm離れ、1つは人と前後が逆で、トラッキングの傾きのままの手は出会わずに交差した（2026-12-16）。
  - 続けて、人の人差し指か中指の指先も合わさっている間（`FingerRetargeting.TipsMeet`：近いほうの組が横と縦で手のひら0.6つ分以内、1.0つ分まで緩やかに弱める。触れ合う指のトラッキングされた指先は手のひら0.2〜0.6つ分離れたままになるためである。または画像で0.3つ分以内、0.6つ分まで緩やかに弱める、`ImageTipsMeetPalms`。顔の横のハートでは、トラッキングの指先は手のひら1つ分より離れ、画像では0.1つ分だった）は、腕が支えている分だけ、モデルの人差し指と中指の指先の中間（`FingerRetargeting.Tips`、見せる手と指で求める）が合わさるよう腕を伸ばす。各手首は隙間の半分だけ動き（`HandRetargeting.TipsTogether`）、最大で指の届く長さの半分とする。腕は肘の曲がる向きを保ってそこへ伸び、手は向きを保つ（`ArmReach.WristsMoved`）。人の指先はフレームごとに合わさる範囲を出入りするので、合わせる重みは毎秒4で追従させる（`TipsMeetPerSecond`）。どちらも置いた腕に対して行い、置くことで加わる分の追従（7.11）より前に行う。指先は指の細かな揺れを含み、追従の後で合わせると手首が数フレームごとに行き来した。
  - 最後に、見せる姿勢の上で、人差し指から小指までの指先を1組ずつ、両方の中の関節を少し曲げ伸ばしして横に合わせる。最大で8°とし、親指の向きと同じように時間をかけて追従させる（`MeetBend`、`MostMeetBend`、`FollowedBend`、7.5）。モデルの指どうしの長さの比は人と違うので、中指が合わさっても、見る人に最も近い人差し指は手のひら0.1〜0.2つ分離れていた。
  - 親指も合わさる間（`ThumbsMeet`）は、続けて各手を人差し指の先を中心にカメラの軸の周りで回し、人差し指の先から見た親指の先を人と同じ向きにする（`HandRetargeting.ThumbTurn`。利用者が自然と感じる範囲として最大25°、`MaxThumbTurnDegrees`。人の親指の先が人差し指の先から手のひら0.2つ分以内なら回さない、`ThumbTurnFrom`）。腕は回した分だけ動く手首へ伸ばす。回す量は、求めた量が4°以内にある間は保ち（`HandRetargeting.Held`、`ThumbTurnHoldDegrees`）、変化を毎秒20°までとする（`HeldTurn`、`ThumbTurnPerSecond`）。触れ合う手の親指はトラッキングの精度が低く、人が止めたハートでも人差し指の先から見た両方の親指の向きが0.3秒で60°反対へ振れて戻り、手が動いた（利用者の報告、2026-12-17）。親指の付け根からまっすぐ伸ばしたときに届く所から回す量を求めると揺れは収まったが、手が最大25°ずれてハートの形が崩れた（2026-12-17）。モデルの人差し指は親指に比べて長く、人差し指の先を合わせると左の親指の付け根は親指が合わさる所から10cm離れ、親指の長さ7.7cmを超えたため、親指だけでは人に合わせられなかった（2026-12-17）。腕で置きトラッキングどおりに指を曲げると、モデルの指先は正面のハートで1.5〜4cm、斜めのハートで5〜11cm離れ、交差もしていた（2026-12-17）。
  - 手首を置き直す腕は、前腕がトラッキングの前腕にできるだけ近く向く位置に肘を置いて届かせる（`ElbowToward`、`Reach`）。手首の位置で肘は円の上までしか決まらず、置いた上腕のままでは、体や顔の横のハートで前腕が正面から見て人と10〜20°ずれ、手首の曲がりが人と違った。
- トラッキングで見えた手首は、カメラから見た左右と上下を、アバターの体の同じ割合の所へ置く（`ImageWrist`。両手首は`SeenGap`とともに`SeenWrists`にまとめる。`ArmPlacement.ImageTarget`、試行中）。左右は肩幅、肩より上は鼻の高さ、下は肩幅で測り、アバターでは下は胴の長さ（7.10の割合）で置く。奥行きは置いた腕のまま。人の位置は、なめらかにした人の空間の位置のXとYから読む（画像の位置はなめらかにされておらず、手の移動が40%増えた）。腕が伸びているとき（`Bent`）、鼻の高さの0.5から1.0より上（`BelowFace`。頭の大きいアバターでは、同じ割合の手首が頭に入った）、腕組みと腰の手では使わない。顔の近くでは、顔が手を置く（次）。目の骨があれば、鼻は目から頭の骨へ3分の1下とする。
- 顔の近くに見えた手は、鼻にいちばん近い部分が、アバターの鼻から、アバターの顔の幅で数えて、本人のその部分が本人の鼻から離れているのと同じだけ離れた所へ来るように置く（`NearFace`、`AvatarFace`、`FacePlacement.NearFaceShare`、`FacePalm`、`Hold`。利用者の決定、2026-12-24：体格が違うときは近いほうの関係を優先し、届かない所へは届く所まで近づけ、体や肩は動かさない）。アバターの頭は、肩幅に対して人の2〜5倍の幅がある（頭の部位が肩幅の0.8〜2.1、人の両耳の間は0.43）。そのため体の割合では、頬に当てた手が目の上に、顎の下の手が胸に来た。
  - 鼻にいちばん近い部分は、顔のパーツに当たる、またはその横にある部分である。口に手を当てると、指先が口にあり、手のひらの真ん中は顎の下にあった。アバターの手は顔に対して人の3分の1〜5分の4の大きさなので、本人の場所へ手のひらを置くと、指が口より下に残った（利用者の報告、2026-12-25）。
  - 本人のその部分は、手の関節の平均とし、各関節を鼻に近いほど重く数える（いちばん近い関節より顔の幅0.15遠いごとに重みが1/eになる）。そのため、別の関節がいちばん近くなっても、なめらかに動く。カメラの画像で、関節、鼻、耳が正確に見つかる左右と上下を、顔の幅で数えて読む。顔の幅は、両耳の間を3軸で測り（頭を回しても狭くならない）、画像の縮尺を掛けたものである。縮尺は、耳と肩が画像の上と人の空間の左右上下とでどれだけ離れているかから読む（`NearFace.ImagePerMeter`。横を向いた人では読まない）。人の空間では、手は体の手首にぶら下がり、その手首は手自身の手首から中央値で6〜8cmずれていて、口に当てた手が顎まで下がった。手自身の関節も、画像から顔の幅0.3ずれていた。
  - その部分が耳よりどれだけ前にあるかと、手のどこにあるか（中指の付け根から、本人の手のひらの数で、`NearFace.Reach`）は、人の空間の手の関節から読む。
  - 画像で手首が体の手首から顔の幅0.8より離れている手は、体の手首の上へ動かし、1.2で完全に動かす（`NearFace.OntoWrist`）。顔の近くに手があるFrameの95%で0.6以内、手のトラッキングがもう片方の手を取り違えた所では2.8離れていて、その数Frameの間、部分が顔の反対側に読まれた。手がないとき、または画像の縮尺が読めないときは、部分を手のひらとし、前腕に沿って顔の幅の0.65だけ先とする。
  - アバターのその部分は、中指の付け根から、アバターの手のひらの数で同じだけ動かした所とする。顔は顔の部位（`AvatarBodyShape.Face`、7.6）とし、顔の幅は、その幅の0.85（`AvatarFace.EarShare`）とし、幅より高さが小さいときは高さの0.85とする（揺れない髪でも広がるため）。鼻と顔の部位は、顔のトラッキングが回した頭とともに回し、その間の首はリグと同じに回す（`HeadPose.Neck`）。
  - 鼻から顔の幅1.2以内、鼻から0.5下（顎）までは完全に、2.0から先、または0.8より下（肩は0.7〜1.0下。1.0下までにすると、頭の大きいアバターでは首の手が胸へ行った）では置かず、その間はなめらかにつなぐ。体の割合で置く分もかかるときは、それぞれのかかる量で混ぜ、顔の分が完全にかかるときは顔が勝つ。肘が曲がっているかは問わない。腕組みと腰の手では使わない。腕組みは、どちらの手も顔の近くにない分だけとして読む（`ArmPlacement.Contacts`）。口に当てた両手は、前腕が内を向き手首が肩より下にあり、腕組みと読まれた。
  - 部位が顔より人の肩に近い分だけ、顔では置かない（`FacePlacement.ByShoulder`。部位に近い方の肩は、部位と同じく読む。`NearFace.Shoulder`。本人の判断、2026-12-27）。顔は、鼻の0.1下を中心とする顔の幅0.5の円（耳と顎に届く）、肩は関節のまわり0.25とし、肩の方が0.4近ければ完全に体の割合で置き、その間はなめらかにつなぐ。肩が見えないときは今までどおり。アバターの顔は肩に対して人の2〜5倍の幅があり、肩のすぐ上で作ったハート（鼻から顔の幅1.1〜1.7）は、顔で置くと肩を越えて、襟の高さで腕の外へ出た。顎、頬、耳の手は顔の方が近く、口の高さで顔の横に作るハートは顔で置いたままになる。
  - 手首は、腕が届くときに前腕とともに手が回った後に部分がそこへ来るように求める（1回だけ求め、テストでは5mm以内）。両手が近いときは、後でトラッキングした手の向きへ戻すので、その向きで求める。その後、近い両手は真ん中を保ち、本人の手のひらの数と同じだけアバターの手のひらの数で離す。両手とも顔で置くときは、顔で置いた真ん中を保ち、その数だけ離す（`PairedByFace`）。それより近づけないだけ（`NotNearer`）では、顔がそれより離して置いた手は離れたままで、ある録画では顔の前のハートのフレームの3%で指先が手のひら1個分より離れた（これで2%）。指がトラッキングされていない手は前腕に沿い、部分は手のひらの中心になるため、2つの部分を、横に並べてアバターの手のひら1.5個分以上離す（`PartsNotNearer`、`NearFace.HandSeen`）。口の前のハートでは前腕が内を向き、手のひらが1cmしか離れず、それぞれの手がもう片方の前腕に入り、腕どうしの回避（7.6）が片腕を前へ回して手を額まで上げた。手のひら1個分では、顔に対して手の小さいアバターで、まだ手が前腕に当たった。
  - 変えるのはカメラの軸に沿った奥行きだけとし、部分はカメラが見た所に残す。頭自身の前へ向けて動かすと、うつむいた頭の口に当てた手が目まで上がった。頭の向きでその線が顔の部位を通る所では（`Chord`）、部分を顔の前面（次項）へ、手のひらの長さの5分の1だけ離して置く。本人の手が顔に触れている分だけ行い（`Touching`：耳より顔の幅2.2前までは完全に、3.0から先では行わず、腕が曲がっているときだけ。口に当てた手は耳より1.1〜1.9前に読まれ、顔は0.75前、カメラへ伸ばした手は2.2〜2.5だった）、輪郭からなめらかに入れる（1から輪郭の割合の2乗を引いた値で0.3入ると完全）。また、本人のその部分が耳より前にある分だけ部位の前へ出す（顔の幅0.3で完全）。耳より後ろ（頭の後ろで組んだ手など）では腕の奥行きのままとする。それでも顔の部位の中に入る部分は、入る分だけ顔で置かず（部位の奥行きの0.3入ると置かない）、腕と体から避ける処理（7.6）が外へ出す。耳の奥行きで顔で置いた手は頭に入り、そのままになったため。
  - 顔の前面（`FaceFront`、体の部位とともに測る、7.6）：顔の部位と、その各方向へ半分の大きさの10分の1外までを16×16のマス目に分け、揺れる骨が動かさない頭の点のうち最も前のものを、基準姿勢で頭の骨から測る。空のマスは、周りの8マスのうち3つ以上が埋まっていれば、その平均で埋める。これを2回行い、メッシュの点の間の隙間はふさぐが、頭の輪郭より外へは広げない。マスの間は双一次で読む。頭が回ったときは、カメラの軸に沿った線が前面と交わる所を、前の位置で奥行きを読み直すことを4回繰り返して求める（`AvatarFace.FrontZ`）。線に沿って1mあたり頭自身の奥行きが0.2未満しか変わらないほど頭がカメラから回っているときと、マス目の外では求めない。そこでは手を部位の前面へ置き、次の処理でも動かさない。顔の部位は点の大部分を囲む箱に内接する楕円体で、顔はそれより平たい。登録済みのアバターでは、部位の前面は顔の中ほどで肌より5〜15mm、横で15〜30mm内側にあり、そこへ置いた手は顔にめり込んだ（本人の報告、2026-12-27）。
  - 指先を合わせ、手をトラッキングした向きへ戻すと、置いた所から部分が顔の幅の3分の1ずれたため、その後で、顔で置いた分だけ、部分がもう一度そこへ来るように手首を動かす（`FacePlacement.Hold`。腕は`ArmReach.WristsMoved`と同じに届かせる）。半分以上顔で置いた手の前腕と手は、頭から避けない（7.6）。触れ合っている両手（手どうしの触れ方と指先の合い方の大きいほう）は、触れている分だけ、顔で保つ手の動きの真ん中で同じに動かし（`FacePlacement.Together`）、両腕が届く所までにする（`ArmReach.BothReach`）。それぞれ別に動かすと、合わせた指先が中央値で手のひら半分また離れ、顔に対して腕の短い、頭の大きいアバターでは、顔の横のハートへ反対側から伸ばした腕がそれ以上届かず、もう片方だけが動いた。体からも一体として避ける（7.6）。利用者の3本の録画と11体のアバターで（2026-12-26）、本人の指先が顔の前で合っているフレームのうち、アバターの指先が手のひら1個分より離れたのは、録画ごとに、手を顔で置く前は0〜2%、置いた後は9〜12%、これで0〜2%（中央値は手のひら0.03〜0.08個分）。見えていなかった手から一瞬だけハートを作る4本目の録画では、前も後も3分の1。
  - 届かないときは、その方向へまっすぐ腕を伸ばす（`Reach`）。腕に対して頭の幅が大きいアバターでは、届く所まで近づける。
- 最後に、見せる姿勢で、腕を体から避け（7.6）回る速さを抑えた（7.8）後、手のどの点も顔の前面（前述）からその厚みより奥にないよう、手をカメラへ動かす（`FacePlacement.InFront`）。手首、手のひらの中心、指の付け根は手のひらの長さの5分の1（`ArmPlacement.HandThicknessShare`）、見せる指の形での指先は10分の1（`FingerThicknessShare`、`FingerRetargeting.Tip`）、前腕は肘から半分と4分の3の所でその太さだけ離す。前腕の点は、肘からの距離の割合だけ手首より少なく動く。鼻に最も近い部分は顔の上に置くが（前述）、トラッキングの向きのままの手の残りが顔に入った。顔の前のハートでも、それ以外でも起きた（本人の報告、2026-12-27）。
  - 変えるのはカメラの軸に沿った奥行きだけとし、手はカメラが見た所に残す。顔の前面を測った所では、顔で置いた手かどうかは問わない。
  - 点は、頭の中心より前にある分だけ前へ出す。頭の部位の奥行きの0.3前で完全に（`AheadShare`）、中心では出さない。そこにある手は頭の横か後ろにあり（耳に回した指など）、顔の前面へ出すと頭の奥行きの分だけ前へ運ばれるため。
  - 触れ合っている両手（`FacePlacement.Together`と同じ）は、触れている分だけ、大きいほうの動きで一体として動かし、両腕が届く所までにする（`ArmReach.BothReach`）。腕は`ArmReach.WristsMoved`と同じに届かせる。手首を動かすと肘がまた曲がり、前腕は手首より少なく動くため、2回行う（`InFrontSteps`）。
  - 手を置く所で、置いて足した分を時間で追い（7.11）速さを抑える前に行うと、時間で追った手が、動くうちに顔へ戻った。見せる姿勢では何も時間で追わず保たないので、遅延は増えない。この処理はそのFrameの姿勢だけを読む。
  - 届かないときは（腕に対して頭の大きいアバターなど）、腕の届く所まで近づけ、手は顔の中に残る。そのようなアバターでは、頭の中を通る手が、点が頭の中心や測った前面の端を通るたびに数Frameのうちに出されては放され、最大16cm跳ぶ。代わりに本人の手で決めたり、端でなめらかに弱めたりすると、他のアバターで顔に入る手が増え、跳びは多くても1割しか減らなかった（[decisions/avatar-motion.md](../decisions/avatar-motion.md)）。
- メモリを確保しない純粋関数で、1Frameに腕ごと数個のベクトルと回転の計算である。

測定：[decisions/avatar-motion.md](../decisions/avatar-motion.md)（7.6、7.10）。

### 7.11 トラッキングした腕に足した分を時間で追う（AddedTurnMotion）

腕を体から出すこと（7.6）と、手を体の近くへ置くこと（7.10）は、トラッキングした腕に回転を足す。足す回転は一度に変わる。腕組みは数Frameで認識され、体の部分から外れた腕は放され、腕を出す側も変わる。1Frameごとに残りの一定の割合だけ近づける方法では、変わるたびに最大の速さで動き出した。利用者の記録「1213」（2026-12-13）では、腕がトラッキングより1Frameに最大8cm多く動き、見えない手は腕組みから腰へ移るときに1Frameに最大68°回った。利用者は速い振りを「急に反映される」と感じていた（2026-12-11）。

- 時間で追うのは足した分だけで、トラッキングした動きそのものはすぐに表示する。腕の骨ごとの足した回転（表示 = 足した回転 × トラッキング）は、臨界減衰のばねのように新しい回転へ向かう（`AddedTurnMotion.Follow`、純粋関数。厳密に解くので、どのFrame時間でも安定する）。動き出しと止まりがなめらかで、行き過ぎず、0.01°以内でほぼ止まったらその回転にちょうど合わせる。止まった腕は体のぎりぎり外で止まる。
- 速さ（約3分の2まで進む時間）：体から出す回転は0.16秒（`ClearanceMotion.FollowSeconds`）、手を置く回転は0.16秒（`ArmMotion.PlacementFollowSeconds`。腕組みの前後を離して置くようにしてから、組み始めの移動が長くなったため0.12秒から変えた）。最初のFrameはすぐに合わせる。
- 見えない手の指は、腕組みから腰へ移るとき、2つの形をそれぞれの割合で混ぜる。等しくなったところで切り替えない（`ArmContact.Fingers`）。
- 記録とサンプルのMMDモデルで計測した（7.10の計測用のプローブ。[decisions/avatar-motion.md](../decisions/avatar-motion.md)）。表示の手首がトラッキングより2cmを超えて多く動いたFrameは、「1213」で39 / 102（左 / 右）から0 / 3、「1209」で7 / 20から0 / 1、「1208」で18 / 19から12 / 9になった。見えない手の1Frameの最大の回転は68°から18°になった。腕を出すのが少し遅れるため、腕組みでは前腕どうしが近づく（「1208」で前腕の軸どうしが2cm以内のFrameが64から278。主に、もう一方の腕の下へ入れた手で、描画では前と同じに見えた）。
- 毎Frameの確保はない。1つの追従につき6つの回転と速度を持つ。

### 7.12 おまかせの動き（AutoMotion）

トラッキングを使わずに、利用者が追加したモーションでアバターを動かす（利用者の決定、2026-12-19。主にデスクトップマスコットのため）。動かし方は、アプリ全体の設定で「トラッキング」と「おまかせ」から選ぶ（`AvatarSettings.Motion`、10章）。

- 経緯：最初は、作った観測をトラッキングの代わりに渡して上半身を動かし、次に、全身のポーズを手で描いたクリップを流した。どちらも機械的に見え、この先の改善も見込めないと判断された（利用者の確認、2026-12-19）。手描きの動きと、立っている間の動きの足し込みはやめ、取り込んだモーションで動かす。その後、取り込める無料のモーションが少なく、何もないと止まったままになるので、アプリ自身の立ち待機（`StandingIdle`）を加えた（利用者の決定、2026-12-20）。トラッキングの立っている間の動き（7.9の重心移動）はうまくいっていたので、同じく時刻だけで決まる関数で作る。屈伸や手を振るような大きな動きは、人の動きのほうがよいので、診断の計測で撮った動きから作る（これから）。
- モーションは、形式によらない形（`HumanMotion`）に、読み込むときに1秒30Frameで焼き込む。1つのポーズ（`HumanPose`）は、全体の位置と向き（MMDの「全ての親」）、腰の位置のずれ、骨ごとの回転（基準の姿勢（T姿勢、7.1）から、モーションの根の空間で）、左右の足首の目標の位置と足の向き、脚をどれだけ目標へ届かせるか（1で届かせ、0で骨の回転のとおり）、顔の形（トラッキングの顔と同じ`FaceShape`）。流すときは、隣り合う2つのポーズを混ぜるだけである。
- VMDの読み込み（`VmdMotionReader`、`Avatar.Mmd`）：
  - ファイルの解析はUnity MMD Toolsの`VMDReader`で行い、その型はこのクラスの中に留める（CLAUDE.md 3.5）。読ませる前に、各部分の個数がファイルの大きさに収まるかを確かめる（`SafeLength`）。骨と表情のキーが収まらないファイルは断り、その後の任意の部分（カメラ、照明、影、表示とIK）が収まらなければ、そこから先を切って渡す。細工した個数で大きな配列を作らせないためである。
  - `VMDReader`はScriptableObjectを作るため、解析はMain Threadで行い、すぐに破棄する。焼き込みは純粋関数で、Worker Threadで行う（`IMotionFormat.Parse`）。
  - MMDの空間からUnityの空間へは、Unity MMD Toolsのモデルの読み込みと同じに変える：位置は(−x, y, −z)×0.08 m、回転は(−x, y, −z, w)。モデルは+Zを向き、MMDの「左」はアバターの左になる。
  - 骨の名前は、Unity MMD Toolsに入っている自前のShift_JISの変換で文字にし、全角の英数字を半角に直してから、決まった名前の表（`MmdBoneNames`）と比べる。「腕捩」「手捩」「肩P」「腰」「グルーブ」等の補助の骨も、親子をたどるために読む。知らない骨は使わない。
  - キーの間は、MMDと同じく、後ろのキーの補間曲線（3次のBezier。xについて16回の二分で解く）で、位置の軸ごとと回転とを補間する。表情は線形。焼き込みでは、骨ごとに前のFrameで見つけたキーの位置から探す。
  - 骨の回転は、MMDの標準の親子（センター→グルーブ→腰→上半身…、上半身3→肩P→肩→腕→腕捩→ひじ→手捩→手首→指、腰→下半身→足→ひざ→足首、足IK親→足IK）をたどって、根の空間の回転にする。標準のMMDのモデルは腕を斜めに下ろした姿勢（A姿勢）を基準にしているので、腕、手、指は、その角度（37°）だけ下ろした回転を後ろから掛けて、T姿勢からの回転に直す（描画の道具で、37°上げた腕が水平になることを確かめた）。
  - 腰の位置のずれは、センター、グルーブ、腰の位置を親の回転とともに足したもの。足首の目標は「足IK親」と「足ＩＫ」の位置で、足の向きは足ＩＫの回転。表示とIKのキーで足IKを切った区間は、脚を骨の回転のとおりにする。
  - 表情：まばたき、ウィンク（左目）、ウィンク右、笑い（目を閉じた笑顔）、なごみ、じと目、びっくり、あ・い・う・え・お、にやり、にっこり、口角上げ、にこり、怒り、困る、をトラッキングの顔の形へ対応させる（`MmdMorphNames`）。知らない名前は使わない。1つも対応しないモーションは「顔なし」とする。
  - 長さは20分まで。それより長いものは断る。
- VRMアニメーション（VRMA）の読み込み（`VrmaMotionReader`、`Avatar.Vrm`。2026-12-20、利用者の決定）：
  - VRMAは、VRMC_vrm_animation拡張を持つglTFのバイナリ。信頼できない入力なので、コンテナ（GLB）とアクセサーは自前で、範囲を確かめながらマネージドの配列から読む。UniVRMからはJSONの読み込み（`UniGLTF.GltfDeserializer`と拡張の型）だけを使い、その型は`Avatar.Vrm`の中に留める。浮動小数のアクセサーだけを読み、疎なアクセサー、節の木の輪、2つの親を持つ節は断る。節は4096まで。
  - glTFの空間からUnityの空間へは、UniVRMと同じにXを反転する：位置は(−x, y, z)、回転は(x, −y, −z, w)。VRMは+Zを向き、glTFの+Xがアバターの左である。
  - 骨の回転は、時刻ごとに節の木をたどった回転×休みの姿勢（T姿勢）の回転の逆。親指は、UniVRMと同じにVRMのMetacarpalをUnityのProximalにする。VRMAが名前を付けていない骨は、UniVRMで流したときと同じく、親の下で休みの姿勢を保つ（最も近い名前のある上の骨と同じ回転にする）。目と顎は顔のものなので除く。
  - 腰の位置のずれは、休みの姿勢の腰からの移動。脚は骨の回転のとおり（足首の目標は使わない）。腰の高さを持つので、位置はアバターの腰の高さとの比で伸び縮みさせる（`HumanMotion.HipsHeight`）。
  - キーの間は、glTFの補間（LINEAR、STEP、CUBICSPLINE）のとおり。回転のLINEARは球面の線形補間。
  - 表情は、プリセット（happy、angry、sad、relaxed、surprised、aa、ih、ou、ee、oh、blink、blinkLeft、blinkRight）の節のglTFでのX位置を重さとして、トラッキングの顔の形へ対応させる（`VrmaConversion.Shapes`）。カスタムの表情と視線は使わない。
  - 長さは20分まで。
- unitypackageの人型のアニメーションの読み込み（`UnityPackageMotions`、`Avatar.Vrchat`。2026-12-20、利用者の決定。Unityちゃんのものなど）：追加のときに一度だけ直し、VRMアニメーションとして持つ。再生ではFBXを読まない。
  - 読むのは、`.meta`がUnityのHumanoidとして設定したFBX（`animationType: 3`で骨の対応があるもの）だけで、1つ64MBまで。単体のFBXは受け付けない（利用者の決定）。アニメーションは、モデルのPluginのアニメーションのAPI（VRChat向けアバターの読み込み詳細設計6.5）で、Unityの取り込みと同じく`.meta`の大きさで読む。
  - クリップは、`.meta`の`clipAnimations`（名前、テイク、ファイルのフレームレートでの最初と最後のフレーム）。ないファイルは、テイクごとに1つのクリップとし、ファイルの名前を付ける。1秒未満のクリップは姿勢（2フレームの姿勢の集まりなど）なので除く（利用者の決定）。20分を超えるものは断る。1つのパッケージから50個まで。
  - 骨は、`.meta`のHumanoidの対応を、Unityが節に付ける名前で引く。目と顎は顔のものなので除く。基準の姿勢は、`.meta`のskeleton（UnityのAvatarを作ったT姿勢）の節ごとの値を、ファイルの節の木に沿って置いたもの。古いパッケージはskeletonの親の名前を空にしているため。skeletonにない節は、ファイルの休みの姿勢のまま。
  - フレームごと（クリップの最初のフレームから1秒に30回）に、節を取り出してモデルのRootの空間へ直す。骨の回転は、そこでの回転に基準の回転の逆を掛けたもの、腰の位置はそこでの位置。骨の基準の位置をVRMアニメーションの休みの姿勢（`MotionTracks`）とし、`VrmaMotionWriter`（`IMotionWriter`、`Avatar.Vrm`）がglTFとして書く。節ごとに親からの休みの位置と回転なし、親からの回転、腰の移動を書く。`VrmaMotionReader`で読み戻すと同じ回転になる。
  - Unityちゃんのパッケージ（v1.4.0）からは21個のモーション（待機、ジャンプ、歩き、勝ちポーズなど）ができる。2フレームの姿勢と0.83秒の走りのクリップは除かれる。描画の確認で、VRMの見本の上でパッケージのとおりに動いた（2026-12-20）。パッケージのライセンスのPDFを規約として見せる。Unityちゃんのライセンスの確認は利用者が行う。
- 再生（`MotionPlayer`）：
  - モーションの骨を、`AvatarController`が設定した上に設定する。骨の回転は、全体の向き×ポーズの回転。アバターにない骨は飛ばす。モーションが動かさない骨は、`AvatarController`が親から付けた回転（Rigから読み戻す、`IAvatarRig.TryGetRotation`）を保ち、モーションが動かす親に付いていく：立ち待機が回す手に指が、モーションにないUpper Chestが胸に付いていく。2026-12-22までは、こうした骨はRootの空間で`AvatarController`の回転のままで、モーションが回した手のひらとずれた。誰も設定しない骨（目、つま先）はモデルに任せる。親は、モデルにある一番近い骨（`AvatarBones.ParentCandidates`）。
  - 腕は、トラッキングのときと同じく、頭と胴から、前腕と手は腰とそこから下がるものから外に出す（`ArmClearance`、7.6）。腰の空間で行う：外に出す処理は腰を基準にした休みの姿勢の体を知っていて、モーションは体全体を曲げて回すため。足した回転は時間をかけて追う（`ClearanceMotion`）。回した腕の先の指などの骨も一緒に付いていく。モーションはほかの体で作られているので、胸が大きい、頭が大きい、袖がふくらんでいるモデルでは、腕が体を突き抜けた（羊のアバターのMMDモデルでの利用者の指摘、2026-12-22）。そのモデルで、描画の道具で前後を描いて確かめた：VRoidのセットの7番目のモーションで、6秒と8秒に胸に沈んでいた前腕が、胸の前に出る。
  - 位置は、アバターの身長とモーションの身長（標準のMMDのモデル、1.6 m）の比で伸び縮みさせる。モーションが腰の高さを持つとき（VRMA）は、腰の高さの比にする。体の割合が違うアバターでも足が床に着くためである。腰は「全体の位置＋全体の向き×（基準の腰＋ずれ）」。移動はそのまま動かす（利用者の決定、2026-12-19）。デスクトップマスコットの窓から出ることがある。
  - 脚が目標へ届かせる区間は、足首を目標へ置くよう、足の向きの前へ膝を曲げる（`LegReach`）。届かない目標へは、脚を伸ばしてその向きへ向ける。足の向きは足ＩＫの回転にする。各骨は、足の向きの前でなく、膝の曲がる軸に直角な向きを前にするので、腰が足首の方へ沈んで太ももが水平に上がっても、太ももがその軸の周りに裏返らない。Unityちゃんのモーションの2つ（DAMAGED01、SLIDE00）では、立ち待機から届かせる度合いが抜けていく間に、太ももが1フレームで180°回っていた（2026-12-23。骨では1フレームに96°と67°、直した後は21°と14°）。どちらの骨も足の向きの前を越えない所では、回転は前と同じ（20万通りのでたらめな脚で前の計算と比べ、0.0001°以内で同じ）。
  - 顔は、トラッキングした顔として書き（`MotionFace`）、`AvatarController`がトラッキングのときと同じにモデルの表情にするので、どの種類の顔のモデルでも出る。顔なしのモーションは、口を閉じた控えめな笑み（口角だけ）を保ち、6秒の区切りに1回、区切りごとに違う時刻と長さで、小さな表情の瞬間（`FaceBeat`）を見せる：頬を上げて口を少し開けたしっかりした笑顔（1.5〜2.5秒）、笑みとウインク（片目、0.7〜1.0秒）、眉を少し上げて小さく口を丸める「お？」（1.4〜2.2秒）、口をすぼめる（1.2〜1.8秒）、目を開けたまま口を開けて笑う「わぁ」（1.2〜2.0秒）、何もしない（控えめな笑みのまま）を、20%、15%、15%、10%、15%、25%の割合で選ぶ（`MotionFace.BeatAt`、`Choose`、`WriteBeat`）。それぞれ0.25秒（ウインクは0.12秒）でなめらかに出入りする。笑顔のプリセットにこだわらず、もっとかわいくできるはず、という利用者の指摘（2026-12-21）から。その前は、8秒の区切りに1回しっかり笑うだけだった。おまかせの動きの顔は作った顔なので、利用者の顔の調整を使わず、顔全体の笑顔（Happy）は頬を上げたときだけ最後まで効かせ、口角からは出さない（`ExpressionMapping.Motion`）。トラッキングは笑顔を8割で止めるが、顔全体の笑顔で目を閉じるモデルでは半目に見えた（利用者の指摘、2026-12-20）。多くのモデルは顔全体の笑顔で目を閉じるので、途中の笑顔はまぶたを半分下ろし、眠そうに見えた（利用者の指摘、2026-12-20）。部分ごとに動かす顔には笑う目がないので、しっかりした笑顔は口を少し開けて控えめな笑みと見分ける。3.6秒の区切りに1回、区切りごとに違う時刻にまばたきをする。まばたきは人と同じに、速く閉じ（0.07秒）、少し閉じたままで（0.03秒）、ゆっくり開く（0.15秒）。しっかりした笑顔とウインクの間はまばたきしない。見本のモデル（部分ごとに動かす顔）で、控えめな笑み、ウインク、「お？」、しっかりした笑顔、「わぁ」を描いて確かめた（2026-12-22）。目は、頭が向きを変えても見る人のほうへ戻る（頭の回転の逆へ、35°まで全部、60°で戻さなくなる）。
- 立ち待機（`StandingIdle`、純粋関数）：重心を片足に乗せて時々もう片方へ移し（腰を3.5cm横へ、乗った脚の側を4°上げ3°回し、1.2cm下げて浮いた膝を曲げる。移す時刻は7.9の`IdlePose.Weight`）、胴は腰の傾きと逆へ傾いて頭を足の上に保ち、ゆっくり揺れ、息をする。頭は約3.5秒ごとに見る先を変え（左右16°、上下6°、傾き6°まで、0.8秒で移る。3分の1は正面へ戻る）、腕は肩から少し前に下がって肘をゆるめ、体の揺れに少し遅れて揺れる。足は休みの位置に置いたまま、脚を届かせる。指は休みのまま。顔は顔なしのモーションと同じ。時刻だけで決まるので、続けて流す立ち待機は継ぎ目なくつながる。ポーズは焼き込まず、流しながら作る（`HumanMotion.Live`）。
- アプリの内蔵モーション（`BuiltInMotions`）：アプリに付くモーションを、`StreamingAssets/Motions/BuiltIn`の`built-in-motions.json`（Id、ファイル、言語ごとの名前）から、起動の後に1度だけライブラリに加える。内蔵のBGM・効果音（BGM・効果音詳細設計6.3）と同じで、加えたものは普通の登録として、利用者が名前を変え、使わないにし、消せる。消したものは戻らない（加えたIdをData Rootの`Motions/built-in-motions.json`に覚える）。名前はシステムの言語で付ける。開発者が自分の動きから作ったアプリのもので、規約の確認はしない。最初は「手を振る」（両手を胸の前に上げ、止めずに大きく振る、指はまっすぐ、約5.5秒）。
- 内蔵モーションの作り方：屈伸や手を振るような大きな動きは、手で描くと機械的になったので、開発者が診断の記録（Tracking詳細設計12章）で自分の動きを撮り、そこから作る（利用者の決定、2026-12-20）。`tools/unity/bake-motion.ps1`が、記録の指定の区間を、アプリと同じ処理で見本のモデルに再生し、アバターが取る回転を1秒30Frameで書き出し（ExplicitのPlayMode Test `RecordingMotionBake`）、`tools/motion/bake_vrma.py`がVRMアニメーションにする（JSONを標準入力から読み、標準出力へ書くので、渡されたパスでファイルを開かない）。上半身だけを使い、脚は腰の下に立ったままにする（カメラに映っていないため）。腰はおまかせの立ち待機の動きを焼き込まないよう、止めておく。`-ReturnSeconds`で、最後に最初のポーズへなめらかに戻す。`-ArmForward`で、上げた上腕をさらに前へ傾ける。前腕と手は自身のひねりを保つ（記録の腕は体に近かった）。`-Pieces`で、記録の区間を順につなぎ、指定の回数だけ繰り返してモーションにする。前の区間から続かないところでは、そこから続く動きを0.2秒で次の区間へなじませる（最後のポーズに留めてなじませると、手が一瞬止まった）。繰り返す区間はループに閉じる。区間の終わりから記録が続く先と区間の始まりとのずれを、区間全体に均等に配り、終わりがそのまま始まりへつながるようにして、つなぎ目をなじませずに済ませる（ずれを1か所でなじませると、そこで振りが曲がり、利用者には不自然に見えた）。速い動きの途中で手がほとんど動かないFrame（カメラのFrameが遅れて同じポーズを2度取ったもの）は、前後の中間に置く。`-Speed`で動きを速く再生する（戻りの長さは変えない）。`-StraightFingers`で各指を手と同じ向きにし、基準の姿勢どおりまっすぐにする（これらの手順は`tools/motion/test_bake_vrma.py`で試す）。「手を振る」は、記録20261220-054359（1.3秒から書き出し）の、手を上げるところ（1.3〜2.1秒）、3.73秒からの大きな振り、約3回の振り（4.07〜5.27秒）を4回つなぎ、腕を30°前へ出し、1.25倍の速さにし、指をまっすぐにして、0.8秒の戻りを足した。手を上げてから、止まらずに大きく振る（手首で約75〜85°）（利用者の確認、2026-12-20：腕をもっと前へ、止めて再開しない、もっと激しく長く、もう少し速く、指はまっすぐ、最初の何振りかをずっと続ける、一瞬止まらない、繰り返しの切り替わりを自然に）。2.1〜3.0秒は15〜20°の小さな揺れだけで、3.7秒までの振りは端で最大0.2秒止まり、後の振りは不揃いになっていた。繰り返す振りのずれは上半身で最大9.3°、配ると1Frame 0.23°である。繰り返しの切り替わりで、動きがFrameごとに曲がる量は振っている間を超えない（手はそこで11〜13°、振りの中では最大18〜20°）。手を上げた後は、手が1Frame 5°未満しか動かないFrameが2つ続くことはなく、遅いのは振りが折り返す1Frameだけである。
- 順番（`MotionShuffle`）：「おまかせ」に切り替えたら、まず立ち待機を流す。立ち待機の後に、使うモーションの中からランダムに選んだ1つを最後まで流し、その後にまた立ち待機（8〜16秒、`AutoMotion.IdleSeconds`）を流す。モーションを続けて流さない。使うモーションがない、まだ読めていないときは、立ち待機を続ける。ほかにあれば同じものを続けない。次のモーションは、流している間に読み込む（ファイルの読み込みと焼き込みはWorker Thread）。前のモーションの最後のポーズから、0.8秒（2026-12-20までは0.5秒）でなめらかに次へ混ぜる。各骨は親からの回転を混ぜ、親の混ぜた回転に載せるので、腕や脚はひとまとまりで動き、前のフレームに回っていた側の弧を続ける（`HumanPose.Blend`。最後に見せたポーズを渡す）。各骨の回転を根元の空間でばらばらに混ぜると、それぞれ近い側へ回るため、2つのモーションでほぼ半回転違う手（一方は腕を下ろし、他方は上げる）が1フレームで裏返った。羊のアバターとウサギのアバターで登録済みのモーションを流すと、1フレームに最大178°だった（利用者の指摘、2026-12-23）。親から混ぜても、「手を振る」では混ぜる途中で近い側が入れ替わり、手が1フレームに131°回ったが、同じ側を続けると18°になった。モーションは、体の立っている所から始める：前のポーズが立っていた所とモーションの始まりの所の床の上の差だけずらして流し、流している間はそのずれを保つ。立ち待機は、混ぜ終えてから3秒かけてずれをなくす（`MotionShuffle.ReturnSeconds`）。モーションは、どこに立って作られているかがまちまちで（Unityちゃんのものは休みの姿勢から横と前へ4〜6cmの所に立ち、20cm離れた所で終わるものもある）、混ぜる間にそこまで動くと、急に動いたように見えた（利用者の画面の録画での確認、2026-12-20）。前のポーズは、混ぜる前に次のモーションの大きさへ直すので、大きさの違うモーションもアバターのメートルで混ざる（`MotionPlayer.ScaleOf`）。Unityちゃんのクリップを見本の体つきで流すと、切り替えで体が動くのは1フレームに0.17cmまで、腕は1.8°までで、それより速い動きはモーション自身のもの。足首の目標へ届かせる脚（立ち待機、VMD）と、骨の回転のとおりの脚（VRMA、unitypackage）も混ぜる：届かせる度合いを0から1へ混ぜ、足首の目標は届かせる側のモーションだけから、脚の骨の回転は回す側のモーションだけから取り（`HumanPose.Share`）、脚はその度合いだけ骨の回転と届かせた形の間で回る（`MotionPlayer`）。届かせる度合いが下がる間は、届かせる側のモーションの足首から、回した骨が置く足首の所へ、その度合いだけ目標を移す（`MotionPlayer.ReachTarget`）。次のモーションが腰を離していくのに立ち待機の足首を目指し続けると、脚が反対へ曲がり、「SLIDE00」でアバターAのすねが1フレームに72°、モーションが回すより58°多く回ったが、目標を移すと5°多いだけになった（2026-12-23）。2026-12-21までは、混ぜる途中で1フレームのうちに一方から他方へ切り替えていたので、脚が急に動いた（利用者の画面の録画での確認）。2つのモーションの片方だけが動かす骨（立ち待機は`AvatarController`に任せ、unitypackageのモーションは回す指、片方にないUpper Chest）は、混ぜる両側でそのモーションのポーズに留め（`MotionShuffle.HoldOwnBones`）、そのポーズと、`AvatarController`と親が置く所の間を、混ぜる度合いだけ受け渡す（`MotionShuffle.Leaving`、`Share`、`MotionPlayer.MotionShare`）。2026-12-22までは、流すモーションが設定するかしないかで、切り替えのときにこうした骨が急に動いた（利用者の確認：腕や手のひら）。読めなかったモーションは、Logに書いて、その後は選ばない。1つしかなければ、読み込み済みのものをもう一度流す。一覧が変わったら（使わないにした、消した）、次に選ぶものから反映する。「おまかせ」に切り替えるたびに、選び直して始める。
- `AutoMotion`が、ライブラリ、形式、順番をまとめ、`AvatarService`の毎Frameで、ポーズを取り、顔で`AvatarController`を動かし、`MotionPlayer`で骨を設定する。一覧は`Changed`を受けてからMain Threadで読み直す。毎Frameのメモリの確保はない（モーションを読み込むときを除く）。
- 「おまかせ」の間は、カメラとトラッキングを止める（利用者の決定）。AvatarとTrackingは互いを知らず、アプリの組み立て（`AvatarMotionLink`）が、おまかせになったらトラッキングを止め、トラッキングに戻ったら始める。「トラッキングする」をオンにすると、トラッキングに戻る（操作の対称性）。

---

## 8. State / Lifecycle

### 8.1 AvatarService

- OptionalのApplication Serviceとし、Logging、Video、Stageの後に起動する（VideoとStageがないときは作らない）。Trackingがなくても、アバターは基準の姿勢で表示する。
- 起動時に一覧を作り、`avatar-settings.json`の使うアバターの読み込みを始める。読み込みの完了は待たずに起動を続ける（Main Threadを長く止めない、9章）。使うアバターが登録されていなければ、使うアバターをなしにする。
- 終了時に、アバターのGameObject、Texture、Mesh、Materialを破棄する（UniVRMの`RuntimeGltfInstance`の破棄を使う）。

### 8.2 読み込み

1. `Loading`。`VrmAvatarLoader`がファイルを読み、UniVRMで組み立てる。
2. Rigと表情を確かめる。必須の骨（Hips、Spine、Head、左右の上腕・前腕・手）がなければ`Error`（`MissingBones`）。VRM 1.0が必須とする上半身の骨に合わせた。Chest、Upper Chest、NeckはVRM 1.0では任意のため、ない場合はその回転を近い骨へ配る。基準の姿勢のうちに体の形（`AvatarBodyShape`、7.6）を測る。
3. 層を`Avatar`にし、Spawn Pointに置く（6.5）。
4. `Ready`。古いアバターがあれば破棄する。

- 読み込み中に別のアバターが選ばれたら、前の読み込みを取り消す。差し替えに失敗したら、`Problem`を出したまま、古いアバターで`Ready`を保つ。

### 8.3 毎Frameの適用

- Avatar CameraがRenderingする前に、次の順で行う（`LateUpdate`相当、`IFrameLoop`の後段）：
  1. `ITrackingSource.Current`を読む。Trackingは、Avatarより先に毎Frameの処理（`IFrameLoop`）へ登録されるため、同じFrameに更新した観測を読める。
  2. `AvatarController`：顔（`FaceMotion`：観測の間の補間、見失ったときの扱い、`ExpressionMapping`）と、首と頭の向き。上半身（`BodyMotion`：補間、見失った部位の戻し、`PoseRetargeting`）を骨へ設定し、首は胴の上端から頭へ回す（段階5）。骨へ設定する前に、腕と手を置き、時間をかけて頭と胴から出す（`ArmMotion`、7.5〜7.11。`ArmClearance`、7.6とともに）。`AvatarController`は体と手の後にこれを更新し、`ArmMotion`の見せる姿勢を設定する。
  3. `ExpressionController`：表情と視線。
  4. UniVRMの処理（Control Rigの反映、Expression、LookAt、SpringBone）を明示的に1回呼ぶ。UniVRMの自動の更新は止め、順序をこちらで決める（SpringBoneが姿勢の後に動くようにするため）。
- 毎Frame確保しない。骨の回転の配列、表情の値の配列は使い回す。

### 8.4 見失ったとき

| 状態 | 扱い |
|---|---|
| `Tracked` | 観測を適用する |
| `LowConfidence` | 前の値と観測の間を、信頼度に応じて混ぜる |
| `Lost`（0.5秒以内） | 最後の値を保つ |
| `Lost`（0.5秒を超えた） | 1秒かけて、基準の姿勢（腕は下ろす、手は軽く握る、表情はなし）へ戻す |
| 戻ったとき | 0.2秒かけて観測へ寄せる |
| `Disabled`、`NotSupported` | 基準の姿勢 |

- 顔では次のように作った（段階4、`FaceMotion`）：見失ってからの時間は、最後に使えた観測の時刻から数える。表示の強さ（0〜1）を持ち、見つかっている間は0.2秒で1へ、見失って0.5秒を過ぎたら1秒で0へ動かし、その強さで、何もない顔（表情なし、目は正面、頭はまっすぐ）と混ぜる。`LowConfidence`では、新しい観測を、信頼度の分だけ前の観測から寄せる。Trackingがない、止まっているときは、何もない顔になる。

---

## 9. Thread / async

- アバターの組み立て（GameObject、Mesh、Texture）はUnityのAPIのためMain Threadで行う。ファイルの読み込みとglTFの解析は、UniVRMの非同期の読み込み（`Vrm10.LoadBytesAsync`等、`IAwaitCaller`で処理を複数Frameへ分ける）を使い、1Frameを長く止めない。読み込みにかかった時間と、最も長かったFrameを記録する。
- コピー、Hash、サムネイルの書き込みは別のThreadで行う。
- 姿勢と表情の適用はMain Threadで、毎Frame1回行う。

---

## 10. 設定

```csharp
public sealed class AvatarSettings
{
    public string CurrentAvatarId { get; set; }   // なければ、アバターを出さない
    public FaceTuning Face { get; set; }          // 表情の調整（7.4）：部位ごとの感度とウインクを許すか。利用者のもの
    public FingerTuning Fingers { get; set; }     // 指の曲がりの強さ（7.5）。同じく利用者のもの。ない古いファイルは既定の値
    public AvatarMotion Motion { get; set; }      // 動かし方（7.12）：トラッキングかおまかせ。ない古いファイルはトラッキング
}
```

- Projectのフォルダー（`Projects/<ProjectId>/`）の`avatar-settings.json`に保存する（`ConfigFileStore`、Project Data詳細設計6章）。段階7の後のリファクタリングまでは設定のFolderにあり、最初のProjectがその写しを取った（Project Data詳細設計8章）。
- アバターごとの設定は`avatar-profile.json`（6.3）。
- `Face`がない古いファイルは、既定の調整として読む（項目を足しただけのため、版は変えない）。
- 鏡写しはTrackingの設定（6.6）。

---

## 11. ログ・診断

- 登録、読み込み、差し替え、失敗を、AvatarId、形式、版、読み込み時間とともにInformationで記録する。モデルにない指の骨や表情は、モデルの特徴であって不具合ではないため、Informationで記録する（方式設計7.13）。ファイルのフルパスはLogに書かない（利用者名を含むため）。ファイル名だけを書く。
- 性能計測：

| 計測 | 種類 | 内容 |
|---|---|---|
| `Avatar/Load` | Timer | 読み込みの時間 |
| `Avatar/LoadLongestFrame` | Timer | 読み込み中に最も長かったFrame |
| `Avatar/Apply` | Timer | 毎Frameの姿勢と表情の適用の時間 |
| `Avatar/ShakeFingers`、`ShakeWrists`、`ShakeElbows`、`ShakeFeet`、`ShakeHead` | Gauge（mm） | 直近1秒にアバターの各部位が揺れた量。約1秒ごとに設定する（下記） |

- アバターの揺れ（`ShakeMeter`、`AvatarShake`、`IAvatarService.Shake`、2026-12-18）：利用者から、人が止まっているのにアバターが揺れるとの報告と、その量を測る指標の要望があった。毎Frameモデルを適用した後、親指・人差し指・中指の先、手首、肘、足、頭の位置を、見せている骨から（`IAvatarBoneTransforms`。VRMは制御用の骨）ルートの空間で記録する。揺れ物やモデル自身の拘束などモデルが自ら加える動きも含めるためである。約1秒ごとに、各点の揺れを、前後0.125秒（`HalfSpan`）でその点を通る最小二乗の2次式（`Smooth`）からの距離の二乗平均平方根として直近1秒（`Span`）で求める。その4分の1秒で点が秒速0.1m未満しか動かなかったサンプルだけを数える（`StillSpeed`）。部位はその点の最大とし、単位はmm、測れないとき（骨がない、そのようなサンプルが8未満）はNaNとする。滑らかに動く・速くなる・遅くなる動きは2次式に乗るため、行き来する動きを数える。止めたハートの指は0.1〜0.2秒ごとに行き来していた。2次式の代わりに平均を使うと、ハートでゆっくり流れる手を揺れとして数えた（アバターGのモデルで、滑らかに動いた親指が0.5mm）。大きな動きは少し残るため、速いサンプルは除く。「1215」では指先が、全Frameを数えると記録全体で3.2〜4.4mm、秒速0.1m未満だけでは0.35〜0.68mm、止めたハートでは0.28〜0.50mmで、止めたハートのFrameはすべて数えられた（指を落ち着かせる前、7.5）。この値は、人が止まっているときにアバターがどれだけ揺れるかを表し、動き方は表さない。部位ごとの値はそれぞれのGauge（上記）へ、その最大はセットアップ画面のトラッキングの負荷の行へ出す（UI `setup.md` 4）。事前に確保したバッファ上の純粋な計算で、1Frameに13点の位置を写す。

- 利用者へ伝える問題（`AvatarProblem`）：`NotVrm`（VRMのファイルではありません）、`TooLarge`、`MissingBones`（このモデルは人の形の骨がそろっていないため使えません）、`LoadFailed`（アバターを読み込めませんでした）、`AlreadyImported`、`StorageFailed`（保存できませんでした。保存先の空きを確認）。

---

## 12. エラー処理・復旧

| 事象 | 扱い |
|---|---|
| 登録の途中の失敗 | 一時Folderを消し、一覧は変えない |
| 使うアバターが読み込めない（起動時） | `Error`。アバターなしで続ける。他のアバターを選べる |
| 差し替えの読み込みの失敗 | 古いアバターのまま |
| 骨の欠け | 必須の骨（8.2）がなければ使えない。指等の任意の骨は、その骨の適用だけを止める |
| 表情の欠け | その表情の適用だけを止める |
| Trackingがない、止まっている | 基準の姿勢で表示する |
| UniVRMの例外 | Loaderの中で受け止め、`LoadFailed`にする。アプリは止めない |

---

## 13. セキュリティとプライバシー

- モデルのファイルは、外から持ち込まれた信頼できない入力である。拡張子、大きさの上限、形式の印を確かめてから解析する。解析はUniVRMで行い、モデルに含まれるScript等を実行する仕組みはない。
- 解析の例外はLoaderで受け止め、途中で作ったObjectを破棄する。
- 登録したモデルは、利用者のData Rootの中だけに置き、外へ送らない。
- モデルのライセンス（6.4）を利用者に見せる。条件の判断は利用者が行う。
- ライセンスのURLは、`https`のURLだけを、利用者の操作で開く。
- モーションのファイル（VMD、VRMA、zip）も信頼できない入力である（6.9、7.12）。大きさ、個数、長さに上限を持ち、個数はファイルの大きさと照らしてから解析させる。VRMAのバイナリ部分は範囲を確かめながら自前で読む。zipは展開せず、モーションのファイルだけを、読みながら大きさを数えて読む。unitypackageは、アバターと同じく展開し（VRChat向けアバターの読み込み詳細設計13章）、読み終えたらフォルダーを消す。中身は人型のFBXとその`.meta`だけを、メモリーの上限を付けたPluginで読み、何も実行しない。モーションは利用者のData Rootの中だけに置き、外へ送らない。

---

## 14. テスト方針

| 種類 | 対象 |
|---|---|
| EditMode | `PoseRetargeting`：既知の姿勢（腕を横へ、下へ、前へ、肘を前や上へ曲げる、胴を傾ける）の合成の観測から、期待する骨の回転になること。鏡写し。胴の上限、肩の上げ方、見えない腕。`BodyMotion`：見失った腕を保ってから下ろす、戻る、手首が隠れても前腕の曲がりを保つ。手のひらを返す動きは段階6 |
| EditMode（Explicit） | `AvatarRecordingTests`：開発者の記録（Repository外）で、回転に数でない値がないこと。腕が動いた割合、骨の長さの揺れ、跳びをLogへ出す |
| EditMode | 補間（7.3）、見失ったときの戻し（8.4）、`LowConfidence`の混ぜ方 |
| EditMode | `ExpressionMapping`：応答の曲線、左右をそろえる、口の形の配分、感情の表情との重なり |
| EditMode | `AvatarImporter`：拡張子・大きさ・形式の印の確認、一時Folderの後始末、同じHashの検出、Profileの読み書き（知らない項目を残す） |
| EditMode | 偽の`IAvatarRig`、`IAvatarExpressions`で`AvatarController`を動かす |
| PlayMode | 実際のVRMを読み込み、骨と表情がそろうこと、破棄で漏れがないこと。Repositoryに入れられる小さなTest用のモデルがあれば使い、なければ利用者から渡されたサンプル（Repository外）で`[Explicit]` |
| 実機 | カメラ、MediaPipe、アバターをつないで目視で確かめる（デモブランチ） |
| 性能 | 読み込みの時間と最も長いFrame、毎Frameの適用の時間 |

腕に足した分を時間で追うTest（2026-12-13）：`AddedTurnMotionTests`（EditMode。新しい回転はゆっくり動き出す、Frameの刻みによらず決めた時間で約3分の2まで進む、行き過ぎずにちょうどその回転で止まる、途中で逆向きになっても跳ね戻らずに減速する、トラッキングした動きはすぐに表示する）、`ArmContactTests.AnUnseenHand_GoingFromAFoldToTheHips_BlendsItsFingers_WithoutSwitching`。

腕の回る速さの上限のTest（2026-10-24）：`SteadyMotionTests`（EditMode。上限内の回転はそのまま、向きとねじれをそれぞれの上限で止める、胴は止めない）、`VrmRecordingTests.Body_OnTheRecordings_MovesSteadily`（Explicit。開発者の記録で、骨ごとの1Frameの最大の回転、15°を超えた回数、揺れ、最悪の瞬間とトラッキングだけの回転）。

指のTest（2026-10-24）：`FingerTests`（EditMode。開いた手はまっすぐ、握りこぶしは関節ごとに上限内で曲がり親指を倒す、開きは手のひらの線から測って左右の手とも親指の側で上限内にあり、モデルの指の基準の向きによらず人と同じ向きを指し、手のひらがカメラを向いている分だけ画像から読む、見えない手は測らない、指は左右の手とも手のひらの側へ・親指は手のひらを横切って曲がり、握り込んだ親指は手のひらの前へ出ず手首の方へも折れずに手のひらの上に収まり、関節は親の回転を引き継ぎ手とともに回る、見失った手は指を保ってから軽く握る、指先は回した骨の上で最後の関節の先にある、人差し指と中指の近いほうの組の指先が近いときに合わせる、人の人差し指の先から見た親指の先は横と縦の手のひらの数で鏡写しでは反転し、トラッキングの位置からも画像からも読める、親指の目標はその線上で親指の先が来る所にあり、人の距離から大きく離れず、跳ばない、合わさる所には両方の親指が届き、人差し指の先と反対の側にあり、跳ばない、画像だけで近い指先も合わせる、合わせるための曲げは上限内で少しずつ加わる、親指は人の位置から上限内で合わせる、曲がりのうち付け根の割合は左右どちらの向きでも画像から読み、まっすぐなときは読まず、合計と先の関節を保ち、横から見えている触れ合った手だけに効く、向けた親指は関節が曲がっていても先が目標を指す、親指の曲がる向きは画像で見えるとおりで、鏡写しでは反転し、まっすぐなときと手が触れていないときは使わず、手がどう回っていても関節はその向きへ曲がる）、`VrmLoaderTests.Fingers_CloseTheModelsOwnHand`（PlayMode、Explicit。握りこぶしでモデル自身の人差し指が手のひらへ向く）、`VrmRecordingTests.Body_OnTheRecordings_MovesSteadily`（指も測る）。

手と前腕のねじれのTest（2026-10-24）：`HandRetargetingTests`（EditMode。手のひらが下なら基準の姿勢、上へ返すと手は前腕の届く4分の1まで・前腕の骨はその半分で肩は回らない、曲げた腕で届く範囲を超えたねじれは除く、ほぼ真上の手のひらは回外の側に読む、折り返しを越えて回り続ける手のひらは同じ向きの回りとして読み、前腕の分は跳ばずに戻り、手はFrameごとに少しずつ回る、手首を上下に曲げてもねじれの読みは変わらない、見えている度合いで前腕に付いていく向きと混ぜる、鏡写しでは反対の手を写す、見失った手を保ってから前腕に付いていかせ戻す、前腕から100°を超えて曲がる手はその限りで止め、前腕に沿って反り返った手は前腕に付いていく、触れ合う手は指先が奥行きで出会うよう傾く、合わさる指先は各手首が半分ずつ限度まで動いて合わさる、手は親指のため人と同じ向きへ限度まで回り、回す量は幅の内で保たれ変化の速さが限られる、`AvatarController`が手と前腕を設定する）。`ArmClearanceTests`で、前腕を肘で回すと手も回ること。`VrmLoaderTests.Body_PointsTheModelsOwnArms_AndAppliesWithinItsBudget`で、手のひらを上へ向けるとモデルの手の甲が下を向くこと。`AvatarRecordingTests.TheElbow_OnEachRecording_BendsWhereAnArmCan`（Explicit）で、肘の曲がる面と手のひらのねじれを記録で測る。

腕と頭・胴の当たりのTest（2026-10-24）：`ArmClearanceTests`（EditMode。顔を横切る前腕を肘で奥行き方向に回し、前にあれば前へ、後ろにあれば後ろへ出す、頭へ向いた上腕を肩で後ろへ回す、組んだ腕を前へ出す、胸に入った肘を肩で前へ出す、いずれもカメラから見た向きを保つ、前腕がはっきり反対側へ移るまで側を保つ、回した分をなめらかに出し入れする、当たらない腕と形がないときはそのまま、肩が頭に入るときは回さない、頭の向きで楕円体が動く、`AvatarController`が出した姿勢を骨へ設定する、メッシュの点から頭と胴の形を測り首より下の髪を除く）、`VrmLoaderTests.Body_KeepsTheArmsOutOfTheHeadAndTorso`（実際のモデル3体で形を測り、顔を横切る前腕がモデルの骨で頭から出ること、腕を下ろした姿勢は動かさないこと、組んだ腕が胸から出ること）、`VrmRecordingTests.Body_OnTheRecordings_ClearanceMovesTheArmsSmoothly`（開発者の記録で、腕を回した頻度と角度、映像の上でのずれ、残るめり込み、加わった跳び）。

腕どうしと腰の当たり、手の置き場所のTest（2026-12-08）：`ArmClearanceTests`（EditMode。交差した前腕は片方がもう片方の前を通り、カメラからは同じに見える、前側の腕は肩から前へ出て前腕は横を向いたまま、後ろの手は前の腕の下に入る、組んだ手は離さない、広いスカートへ垂れる手は肘で横へ出し奥行きでは回さない、スカートの前に入る手は前へ出す、出す向きは別の面がはっきり近くなるまで保つ、腰と太ももは隙間なく積んだ帯で測りスカートとともに広がる）、`ArmPlacementTests`（EditMode。組んだ腕の手をアバターの体の同じ割合の所へ置く、組んだ前腕は胸の前に置き、前の腕はさらに前で、前の腕は組む途中は少しの差では入れ替わらず、組み終わると腕をほどくまで入れ替わらない、近い両手はアバターの手のひらで人と同じ数だけ離れ、前腕で同じ数だけ前に出て、前へは戻らない、体から離れた腕・トラッキングされていない腕・真っすぐ垂らした腕はそのまま、近さは15cmから5cmへなめらかに効く、届かせる計算は骨の長さを保ちヒントの側へ曲げる、手首を動かすと腕は肘の曲がる向きを保ってそこへ伸び手は向きを保つ、手のひらは手から中指の付け根まで）、`ArmContactTests`（EditMode。胸の前を横切る前腕は腕組み、肘を横に出し手首が腰にあれば腰に手、垂らした腕と前へ伸ばした腕はどちらでもない、見えない手は腕組みで腕を握り、腰に当てた手は見えていても手のひらを体へ向けて指を伸ばす。指の向きはトラッキングを保つが上は向けない。腕組みの見えている手はトラッキングした向きと指を保つ）、`VrmLoaderTests.Body_KeepsTheArmsOutOfTheHeadAndTorso`（3体のモデルの腰の帯を記録に出す）。

触れ合っている両手のTest（2026-12-26）：`FacePlacementTests`（EditMode。触れ合っている両手は、触れている分だけ顔で一体として保つ）、`ArmPlacementTests`（EditMode。触れ合っている両手は同じに動き、両腕が届く所までにする、動きは腕の届く範囲を出る所までを使う、顔で置いた近い両手は真ん中を保ち近い両手の数だけ離す、離しておく点はその間隔より近づかない）、`ArmClearanceTests`（EditMode。触れ合っている両手は体から一体として避け、避けた手がもう片方を連れていき、跳ばない、頭から避けるときも一体で動く）。録画での指先の間隔は、リポジトリの外のプローブで、登録したアバターに録画を再生して測った。

手を顔から出すTest（2026-12-27）：`FaceFrontTests`（EditMode。前面は顔の各所で最も前の点で、それより前の点はない、メッシュの点の間の隙間は周りから埋めるが、マス目は頭の外へ広げない、前面は外側の点を除く顔の部位より前まで届く、頭が回ってもカメラの軸に沿った線が前面と交わる、顔に当てた手は内側の部位ではなく測った前面の上に来る、顔に入った手はカメラの軸に沿ってだけ外へ出す、合わせた両手は一体として出し、頭の後ろの手は腕に任せる）。録画で手が顔にどれだけ入ったかは、リポジトリの外のプローブで、登録した各アバターの頭に付いた肌と髪の三角形に対して測った。

上げた腕のTest（2026-12-27）：`ArmPlacementTests`（EditMode。合わせた両手は、曲がりの大きいほうの腕が曲がっている分だけ支える、伸ばして頭の上に上げた腕では腕の向きのままにする）、`ArmClearanceTests`（EditMode。頭に入る上げた腕は、腕全体を肩で、伸ばしたまま、最小の回転で、奥行きを保って自分の側へ出し、手も一緒に回り、もう片方の腕は動かさない、上げた腕は揺れる髪に触れてよく、髪を除いた頭から避ける、もう片方の手と合わせているときは、一体として奥行きで避ける、前腕が上向きから45°より傾いた腕は奥行きで回し、一度出したら60°まで横へ出し、肘の曲がりを保つ、前腕は上向きで上腕は下向きの顎の手は奥行きで回す、前腕を上げていない上腕が頭に入るときはこれまでどおり奥行きで回す）。手を上げた録画で、アバターの肘が人にどれだけ合ったか、腕が頭と胴にどれだけ触れたかは、リポジトリの外のプローブで測った。

おまかせの動きのTest（2026-12-19）：`VmdMotionTests`（EditMode。Testの中で書いた小さなVMDを読み、MMDの空間からUnityの空間とメートルへ、A姿勢の腕がT姿勢へ、足ＩＫ、表情の線形の補間、IKを切ったキー。VMDでないファイル、個数を偽った骨のキーを断り、任意の部分の偽りはそこから先を除く。全角の名前、補間曲線、後ろのキーの曲線、親の回転が子に伝わる、知らない表情だけなら顔なし、長すぎるものを断る、標準の骨を動かさないファイルを除く、zipからVMDと規約らしいファイルの名前）、`MotionPlayerTests`（EditMode。根の向きで骨が回る、腰が根とともに動き身長で伸び縮みする、届かせる脚は足首を目標に置き膝が前へ曲がる、届かせない脚は骨の回転、届かない目標へ伸ばす、届かせる脚から回す脚へ混ぜるときに各部分をそれぞれの側から取り1フレームごとに少しずつ動く（2026-12-21）、モーションが動かさない骨が親に付いていく、片方のモーションだけが動かす骨をどちら向きにも1フレームごとに少しずつ受け渡す、親がモデルにある一番近い骨で子の候補と合う、片側だけの骨をそのモーションのポーズに留める（2026-12-22）、体が回っても頭を突き抜ける腕を外に出し指も付いていく（2026-12-22）、顔の形、顔なしでどの表情の瞬間も時々出て多くは控えめな笑みのままでまばたきする、顔が1フレームごとに少しずつ変わる、表情の瞬間がそれぞれ意図どおりになる、顔全体の笑顔は頬から最後まで出る（2026-12-22）、頭が向きを変えても目が見る人へ戻る）、`MotionLibraryTests`（EditMode。zipの読めるものを登録し除いた数と規約のファイルを返す、写す前に尋ね断れば何も残らない、読めないファイルとほかの形式を断る、名前・使うか・削除、知らない項目を残す。順番：使うものを順に流し前の最後のポーズから混ぜる、何も使わなければ流さず一覧を毎Frame読まない、読めないものを除く、同じものを続けない、立ち待機を最初とモーションの間と何も使わない間に流す、モーションは体の立つ所から始まり立ち待機は跳ばずに床の上を戻る、大きさの違うモーションはアバターのメートルで混ざる（2026-12-20））、`BuiltInMotionsTests`（EditMode。付けたモーションがシステムの言語の名前で加わり流せる、1度だけ加え消したものは戻らない、一覧から加えたものとフォルダーの外のファイルを除く、ライブラリがなければ何もしない）、`StandingIdleTests`（EditMode。なめらかに動き続けて立ち待機どうしが継ぎ目なくつながる、重心が左右の足へ移り足は動かず腕は体の前に下がる、頭は時々見回し正面を向く時間も多い、間の長さ）、`AvatarCardPanelTests`（UIのPlayMode。アバターのページの自分のTabに出し、ライブラリがなければ出さない、一覧とスイッチ、閉じて始まる折りたたみと数、まとめてオン・オフ、追加の前に規約とreadmeの名前を見せる）、`RenderProbeOptionsTests`（VMDを渡すとおまかせの動きとして描く、`idle`で立ち待機を描く）。2026-12-20に`VrmaMotionTests`（EditMode。Testの中で書いた小さなVRMAを読み、glTFで左腕を上げると、アバターの左腕が上を向く、親の回転が子へ伝わり、名前のない骨が親に従う、腰の移動を休みの姿勢から測り腰の高さを持つ、表情の重さ、STEPの補間、VRMAでないファイル、範囲を越えるアクセサー、途中で切れたファイルを断る、`MotionFiles`がVMDとVRMAを中身で見分ける、腰の高さによる伸び縮み、人型の親子）を加えた。同じく2026-12-20に、`VrmaMotionWriterTests`（EditMode。書いた回転が同じに読み戻せる、腰の移動と高さを保つ、除いた骨がファイルで一番近い祖先から下がる、骨のVRMでの名前）、`UnityPackageMotionsTests`（EditMode。Testの中で、テスト用の骨格のFBXと、skeletonに親の名前のないHumanoidの`.meta`でパッケージを書き、テイクが`.meta`のT姿勢からの回転、腰の上がり、休みの位置になる、1秒未満のクリップを除く、後から始まるクリップ、Humanoidでないモデルからは何もできない、規約のためのパスと、展開したファイルを消すこと、パッケージでないファイルを断る、VRMアニメーションとして読み戻せる、骨の対応とクリップの純粋関数）、`MotionLibraryTests`（パッケージを読み役が開き、zipと同じく持つ）、`FbxAnimationTests`（EditMode。節、フレームレート、テイク、腕と腰の取り出し、FBXでないバイトを断る、破棄の後の取り出し）を加えた。2026-12-23に、`HumanPoseTests`（EditMode。各骨だけなら反対へ回る所でも腕がひとまとまりで混ざる、モーションが半回転を越えて回り続けても同じ側を続ける、脚の骨は回す側のモーションだけから取る、両端のポーズで終わり、両方が同じに持つ骨は留まる）と、`IdleMotionTests`に、太ももが足の向きの前と水平に並ぶ所でも、腰の小さな動きごとに脚が少しずつ回ること、`MotionPlayerTests`に、届かせる脚から腰を離していくモーションへ混ぜても1フレームごとに少しずつ回ること、届かせる目標が届かせる足首から回した骨が置く所へ移ることを加えた。

段階5で作ったTest：`AvatarBodyTests`（EditMode。腕を横、下、前へ、肘を前や上へ曲げる、鏡写し、胴の傾きと上限、肩の上がり方、見えない腕、見失った腕を保ってから下ろす（2026-12-09から最後の形による：下に垂らした腕、横に出た腕、組んだ腕）、見つけ直した腕がなめらかに動き出し止まって戻る、手首が隠れても前腕の曲がりを保つ、Trackingがないときの基準の姿勢、`AvatarController`と首）、`AvatarRecordingTests`（EditMode、Explicit。開発者の記録で）、`VrmLoaderTests.Body_PointsTheModelsOwnArms_AndAppliesWithinItsBudget`（実際のモデルで、腕と前腕の骨が観測の向きを向くこと、適用の時間）。

段階4で作ったTest：`AvatarFaceTests`（EditMode。応答の曲線、部位ごとの決まりの適用と部位ごとの値（閉じた笑顔で目は閉じない、いとえ、眉）、Expression Signal（感情、目、口、左右、中立、部位ごとと顔全体で同じ値）、両目とウインク、口の配分と閉じた口、感情、視線、調整、頭の鏡写しと上限、補間と見失ったとき、まばたきの置き換え、`AvatarController`）、`AvatarServiceTests`（Trackingからの頭の向き、鏡写しの設定、調整の反映と保存）、`VrmLookTests`（視線の割合から角度）、`VrmLoaderTests.Face_TurnsTheHead_MovesTheFace_AndAppliesWithinItsBudget`（実際のモデルで頭、表情、視線、適用の時間）。UIは`AvatarCardPanelTests`（表情の調整のCard）、`LiveSetupPanelTests`（動きの速さ）。

段階3で作ったTest：`AvatarCoreTests`、`AvatarImportTests`、`AvatarServiceTests`（EditMode、偽のLoader）、`VrmLoaderTests`（PlayMode、`[Explicit]`。サンプルは環境変数`VV_SAMPLES_DIR`、なければRepositoryの隣の`samples`、それもなければRepositoryの`tests/samples`から読む。サンプルを使うTestが共有する`VrmSamples`が読む）。開発者の記録をサンプルで測るTestは`VrmRecordingTests`（PlayMode、`[Explicit]`）にあり、アプリと同じく、補正、指定があれば2Dの平らにする処理、平滑化を通して、60Frame/秒で記録を再生する。セットアップ画面のCardは`AvatarCardPanelTests`（UIのPlayMode）。

### 14.1 描画の道具（Render Probe）

動きの良し悪しはアバターの見た目で決まる。変更のたびに利用者が画面を録画するのは時間がかかった（握りこぶしの親指は何度も往復した）。そこで、描画の道具で代わりに描く（2026-10-27）。

```text
pwsh tools/unity/render-probe.ps1 -Recording 20261025-122051.vvtrack -Times "8,16.5,19.5"
```

- 開発者のトラッキングの記録（Tracking詳細設計12章）を、アプリと同じく、補正、指定があれば2D（`-TwoD`）、指定の段階の平滑化（`-Level`、既定は標準）を通して、1秒60Frameでサンプルのモデルに再生する（`RecordingReplay`、`VrmRecordingTests`と共有）。
- 指定の時刻ごとに、次を書き出す。
  - `<秒>-stream.png`：配信カメラから見たアバター
  - `<秒>-<side>-front.png`：アバターのそれぞれの手を正面から近くで
  - `<秒>-<side>-palm.png`：同じ手を手のひらの側から
  - `fingers.csv`：表示した指の角度
- ExplicitのPlayMode Test `AvatarRenderProbe`として、写したProjectで動く。そのためEditorは開いたままでよい。出力は`build/render-probe/`（Gitに入れない）。画像に写るのはアバターだけで、本人は写らない。
- 角度によっては袖で手が隠れる。握りこぶしの指は、手のひらの側から最もよく見える。
- 1回の実行で最初に描く1枚は、髪や服の揺れものと材質が乱れて描かれることがある（2026-12-19）。確かめたい時刻の前に、捨てる時刻を1つ足す。
- `-Recording`にモーションのファイル（`.vmd`か`.vrma`のフルパス）を渡すと、記録の代わりにそのモーションを、おまかせの動き（7.12）と同じに時刻0から流し、配信カメラ（`-stream`）に加えて、全身を正面（`-full`）と横（`-side`）から描く。モーションのファイルは利用者のもので、Gitに入れない。
- モーションは1フレームずつ流すので、揺れものもアプリと同じに体について動く（2026-12-22）。`-Sample`には、開発者自身のMMDのzipなど、リポジトリの外にあるモデルのフルパスも渡せる。zipはMMDのLoaderで、`.unitypackage`はパッケージのLoaderで読む。こうしたモデルはリポジトリに入れない。
- オプションの読み方は`RenderProbeOptionsTests`で確かめる。
- 記録から内蔵モーションを焼き込む道具（`bake-motion.ps1`）は7.12に書く。

---

## 15. 性能

- 毎Frameの適用（`Avatar/Apply`）は0.3ms以下を目標とする（開発用PCで計測し、本書に記録する）。
- 読み込み中の1Frameは50ms以下を目標とする。配信中にアバターを切り替えても、映像が目立って止まらないようにするため。
- SpringBoneの負荷はモデルに依存する。計測して記録する。
- 計測（2026-10-20、開発用PC、`VrmLoaderTests`）：サンプルのVRM 1.0の2体（14MB、17MB）で、読み込みは0.33〜0.37秒。VRM 0.xの1体（15MB）は、1.0への変換を含めて0.58秒。読み込み中の最も長いFrameは、どれも46〜47ms。毎Frameの適用（`Avatar/Apply`）は段階4で計測した。
- 計測（2026-10-20、開発用PC、`VrmLoaderTests`）：顔の計算とUniVRMの処理（SpringBoneを含む）を合わせた毎Frameの適用は、サンプルの3体で、中央値0.031〜0.033ms、95パーセンタイル0.035〜0.038ms、最大0.044〜0.146msだった。部位ごとに動かすようにした後（2026-10-21）は、中央値0.034〜0.035ms、95パーセンタイル0.038〜0.040ms、最大0.057〜0.130ms。目標の0.3msに収まる。
- 計測（2026-10-22、段階5）：上半身を加えた後、顔だけの観測では中央値0.038〜0.039ms。体も動かした観測（腕を上げて振る合成の動き）では、中央値0.041ms、95パーセンタイル0.044〜0.049ms、最大0.062〜2.808ms（2.8msは1体の最初のFrameだけ）。目標に収まる。
- 計測（2026-10-24、腕の回る速さの上限まで）：体も動かした観測で毎Frameの適用は中央値0.065ms、95パーセンタイル0.075ms。
- 計測（2026-10-24、手と前腕のねじれ）：体も動かした観測で毎Frameの適用は中央値0.080〜0.093ms、95パーセンタイル0.114〜0.124ms。目標に収まる。
- 計測（2026-10-24、腕と頭・胴の当たり）：体の形を測るのは読み込み時の1回で、サンプルの3体で13.4〜30.8ms。読み込み中の最も長いFrameは47〜48msで、目標の50msに収まる。腕を頭と胴から出す計算を加えた毎Frameの適用は、体も動かした観測（腕を上げて振る合成の動き。腕が頭の近くを通る）で中央値0.084〜0.092ms、95パーセンタイル0.113〜0.121ms（加える前は中央値0.041ms）。5つの向きを同じ精度で探すと中央値0.146ms、95パーセンタイル0.24msだったため、それまでの最小の角度で抜けられない向きを1回の確かめで外した。
- 測った形（同日）：頭の楕円体の半径は、左右7.4〜10.2cm、上下9.0〜13.0cm、前後9.3〜10.7cm。胴の部分の半径は、左右6.8〜13.5cm、前後7.3〜10.6cm。上腕の太さ（半径）は3.7〜5.3cm。腕を下ろした姿勢（70°）は、3体とも胴に当たらず動かない。組んだ腕は、腕全体を23〜41°前へ回して胸から出た。

---

## 16. Directory / Namespace と依存

```text
Assets/VirtualVessel/Avatar/
├─ Runtime/                                   VirtualVessel.Avatar
│  ├─ IAvatarService.cs     IAvatarService, AvatarState, AvatarPlacement
│  ├─ AvatarService.cs      AvatarService
│  ├─ StreamedAvatarProfile.cs
│  ├─ Core/                 IAvatarModel, IAvatarRig, IAvatarExpressions, AvatarBone, AvatarExpression,
│  │                        AvatarProfile, AvatarSettings, AvatarEntry, AvatarLicense, AvatarModelInfo,
│  │                        BlendShapeFaceShapes, RigBones, AvatarBodyMeasure（VRMとVRChatで共通。AvatarBodyMeasureは読み込み直後に体の形を測る、7.6）,
│  │                        AvatarAppearance, SwayTuning, SwayParts（見た目と揺れものの利用者の変更）
│  ├─ Loading/              IAvatarLoader, AvatarProblem, AvatarFileCheck, AvatarImporter, AvatarImportReport, AvatarLoaders, AvatarStore,
│  │                        Humanoid/HumanoidRig（VRM以外の形式が共有するHumanoidの骨格）
│  ├─ Outfits/              衣装（アバターの衣装詳細設計）
│  ├─ Pose/                 AvatarRestPose, HeadPose, PoseRetargeting, BodyTarget, ArmSide, AvatarBodyShape, ArmClearance, ArmPlacement, FacePlacement, AvatarFace, ImageWrist, ArmContact, PoseChain, PlacedPart, HandRetargeting,
│  │                        PersonArm, ArmReach, HandPair, ArmBuild, ArmLimb, PlacedBody, ArmTurn, ArmHits, ArmCrossing, HipsClearance, ClearanceSides,
│  │                        FingerPose, FingerRetargeting, FingerTuning, FingerSmoothing
│  ├─ Motion/               HumanPose, HumanMotion, MotionPlayer, MotionFace, IMotionFormat, IMotionPackage, MotionFiles, MotionLibrary, MotionShuffle, AutoMotion（おまかせの動き、6.9、7.12）、
│  │                        MotionTracks, IMotionWriter（追加のときに直すモーション）
│  ├─ Expression/           ExpressionCurve, ExpressionMapping, FaceFeatures, ExpressionController, ExpressionSignal, FaceTarget, FaceTuning, FacePart, FacePartProfile
│  └─ Runtime/              AvatarController, ArmMotion, FaceMotion, BodyMotion, HandMotion, ClearanceMotion, AddedTurnMotion, SteadyMotion, MotionTiming,
│                           ObservationClock, FrameClock, ShakeMeter
├─ Vrm/                                       VirtualVessel.Avatar.Vrm（UniVRMのVRMの読み込みを参照する唯一のAssembly。SpringBones/、Vrchat/、Mmd/はSpringBoneのJobだけを使う）
│  ├─ VrmAvatarLoader.cs
│  ├─ VrmAvatarModel.cs     IAvatarModel。UniVRMの自動の更新を止め、Applyで処理する
│  ├─ VrmAvatarRig.cs       Control RigによるIAvatarRig
│  ├─ VrmAvatarExpressions.cs
│  ├─ VrmLicense.cs         VRMのメタ情報からAvatarLicenseへ（純粋関数）
│  └─ VrmaMotion.cs, VrmaMotionFormat.cs, VrmaMotionWriter.cs  VRMアニメーションの読み書き（7.12）
├─ SpringBones/, Vrchat/, UnityAssets/, Fbx/   VRChat向けアバターの読み込み詳細設計16章
├─ Mmd/                                       MMDのアバターの読み込み詳細設計。VmdMotionReader、VmdMotionFormat（VMDの読み込み、7.12）もここ
└─ Tests/
   ├─ EditMode/
   └─ PlayMode/
```

- 参照：Core、Diagnostics、ProjectData、Tracking（段階4から）。VRMのAssemblyは、Avatarと、UniVRM（`UniGLTF`、`UniGLTF.Utils`、`UniHumanoid`、`VRM10`、`VrmLib`）を参照する。Composition Root（Application）が`VrmAvatarLoader`、`VrchatAvatarLoader`（`avatar-vrchat-import.md`）、`MmdAvatarLoader`（`avatar-mmd-import.md`）を作り、`AvatarLoaders`にまとめて`AvatarService`へ渡す。同じく、`VmdMotionFormat`と`VrmaMotionFormat`、unitypackageのための`UnityPackageMotions`（`VrmaMotionWriter`を持つ）をまとめた`MotionFiles`と`MotionLibrary`（`DataRoot/Motions`）から`AutoMotion`を作って渡す。VRMのAssemblyは、表情の形のためにTrackingも参照する（2026-12-20）。
- UniVRMは、UPMのGitのURLで、版のTagを固定して導入した（v0.131.4。`https://github.com/vrm-c/UniVRM.git?path=/Packages/UniGLTF#v0.131.4`と`...?path=/Packages/VRM10#v0.131.4`）。`packages-lock.json`がCommit（`efd20f6`）を固定する。Unity 6.6で動くことを確かめた。ライセンスはMIT。SBOMに`com.vrmc.gltf`、`com.vrmc.vrm`と、依存する`com.unity.mathematics`を記録した。リポジトリのCheckは、GitのPackageの版をTagから読み、Tagのないものを誤りとする。
- 実行時に読み込むモデルのMaterialは、UniVRMがShaderを名前で探す。そのため、MToon 1.0（URP）、UniUnlit、URP Litを、Graphics Settingsの常に含めるShaderに入れた。配布物のライセンスには、UniVRMの`LICENSE.txt`（`tools/release/licenses`）とUniGLTFの`LICENSE.md`を入れる。

---

## 17. 未決事項

| 項目 | 対応予定 |
|---|---|
| VRM 0.xのモデルを受け付けるか | 決定：読み込み時に1.0へ変換して受け付ける（6.8、方式設計7.3。利用者の決定、2026-10-18） |
| Test用のVRMモデル | 利用者から受け取ったサンプル（Repository外の`E:\VirtualVessel\samples\`、VRM 1.0の2体と0.xの1体）で確かめた。0.xも、変換の後に骨、Root空間での回転、表情、破棄がTestを通った。決定（2026-10-25）：利用者自身のモデル`otoha-chan.vrm`を、再配布と改変を許すライセンスで書き出し直し、Git LFSでRepositoryの`tests/samples/`に入れた（`tests/samples/README.md`）。開発者自身のサンプルがないときは、VRMのTestがこれを使う。CIでUnityを動かせるまで、TestはExplicitのままとする |
| サムネイルのないモデル | 今は「画像なし」を表示する。読み込み時に撮るかは、要望に応じて検討する |
| 身長の違うモデルの写り方 | 決定：アバターの枠（Stage詳細設計7.2）が、身長に対する割合で写す範囲を決める。モデルの身長は`IAvatarService.Height`（6.5） |
| 手を顔に当てる等の位置合わせ（IK） | 胴の近くの手は置く（7.10、2026-12-08）。顔に触れる動きは全身の対応と合わせて検討する |
| 腕を下ろす角度をProfileで変える（`pose.armDownAngle`、6.3） | 未実装。今は既定の70°。モデルによって腕が体にめり込む等の要望が出たら、Profileの読み込みとアバターのCardに加える |
| 奥行きの推定（Tracking詳細設計8.4） | 決定：記録で4つの方法を比べ、カメラの方を向いた腕を伸ばす補正を入れた（Tracking詳細設計8.4）。「腕を前へ伸ばす」のアバターの肘の曲がりは中央値40°から6°になった。カメラでの確認を待つ。以前の**現状の問題**（利用者のカメラでの確認、2026-10-22）：腕を前へ突き出してもまっすぐにならない。記録「腕を前へ伸ばす」では、肘の曲がりが中央値33〜40°、手首は肩の36〜39cm前にしかなく（腕の長さは約43〜45cm）、MediaPipeが奥行きを少なく見積もっている。骨の長さから奥行きを求め直す方法（8.4）で直す |
| 前腕のねじれ（手のひらの向き） | 対応：手のひらから手と前腕を回す（7.7、段階6の1つ目、2026-10-24）。カメラでの確認を待つ。以前：段階6で手と合わせて加える。上腕のねじれを引き継いでいた。**現状の問題**（同上）：肘の曲がる向きがおかしく見える。前腕は手首へ向いているため、主に前腕と手のねじれ（手のひらの向き）が原因と見ている。ほぼまっすぐな腕では、奥行きの誤差による曲がりで上腕のねじれが不安定になることも重なるため、奥行きの推定でも減るはず。順序は、奥行きの推定、次に段階6（利用者の決定、2026-10-22） |
| 上半身の確認（2026-10-22、利用者のカメラ） | 鏡写しの左右は合っている。手を頭の後ろへ回したときの腕は及第点。腕の向きと曲がり方は上の2つの問題がある |
| 腕の頭へのめり込み（2026-10-24、利用者のカメラ） | 対応：腕を頭から出す（7.6）。利用者がカメラで確かめ、了承した（同日） |
| 腕の胴へのめり込み（胸の前で腕を組む等） | 対応：腕を胴からも出す（7.6、利用者の要望、2026-10-24）。腕どうし、腰と太ももからも避け、組んだ手を本人の高さに置く（7.6、7.10、利用者の要望、2026-12-08）。カメラでの確認を待つ |
| Perfect Sync（ARKitの52個の表情を持つモデル） | v0.1.0の後 |
| 部位ごとの決まりをAvatar Profileへ保存する（方式設計7.12） | 今は読み込むたびに形の名前で決める（7.4）。利用者が表情の対応を選べるSetupの画面を作るときに、登録時に決めて保存する |
| 頬を膨らませる | MediaPipeの`CheekPuff`はほとんど反応せず、VRMの標準の表情にもない。サンプルの3体（VRoid）も、その表情や形（BlendShape）を持たない。Perfect Syncの対応と合わせて検討する（利用者の要望、2026-10-21） |
| 表情の調整の映像の切り抜き | 決定：利用者が上下の位置を変えられる（UI `setup.md` 9章。顔の位置はアバターの身長による）。保存はしない。頭の位置から自動で決める方式は、Camera Pointと合わせて検討する |
| 表情の既定値 | 決定：利用者がカメラで調整した値を既定とした（7.4、2026-10-21）。ほかの人の顔で合わない場合は、調整の画面で変える |
| FBX | ufbxを使う（利用者の決定、2026-11-25）。読み込みの部品は`avatar-vrchat-import.md`で設計した。FBX単体のアバターの骨の対応の推定は後続 |
| MMDモデル（PMX） | 対応（利用者の決定、2026-12-05）。Unity MMD Toolsを使い、`avatar-mmd-import.md`で設計した |
| Spawn Point、カメラの位置の調整の画面 | 平面の構成では、配置編集のアバターの枠で調整する（Stage詳細設計7.2、2026-11-18）。Stage Scene、Camera Pointでの調整は、その設計時 |
| 設定をProject / Profileへ移す | 完了（2026-10-27）：`avatar-settings.json`はProjectのフォルダーにある（Project Data詳細設計） |

---

## 18. 実装の順序

TrackingとAvatarを合わせて、次の順で進める。各段階を1つのBranchとし、それぞれにTestと、試すためのデモブランチを付ける（CLAUDE.md 29.2）。段階7の後にv0.1.0をリリースする予定だったが、段階1〜6でリリースし（利用者の決定、2026-10-25）、その後に段階7を行った。

1. Trackingの土台（Tracking詳細設計18章の1）
2. MediaPipeとカメラ（Tracking詳細設計18章の2）
3. アバターの読み込み：UniVRMの導入（SBOM）、登録、Data Root、`IFileDialog`、Videoのアバターの層とAvatar Camera、既定のSpawn Point、セットアップ画面のアバターのCard
4. 顔：表情、視線、頭の向き。表情の調整の画面と、動きの速さの10段階（Tracking詳細設計8.2）を含む
5. 上半身：胴、肩、腕。奥行きの推定の比較（Tracking詳細設計8.4）
6. 手指：1つ目は手と前腕のねじれ（7.7）、2つ目は指（7.5）
7. トラッキングの設定画面（範囲の選択と「全身：近日対応」、平滑化の段階、鏡写し、基準の姿勢）、診断の仕上げ。完了（2026-10-26）：トラッキングのCardに、動かす範囲、使う部分、Poseのモデル（軽量か標準）を加え、Diagnostics画面に外れ値を出した。平滑化の段階と鏡写しは、すでにあった。基準の姿勢は、本人の正面として試したが採用しない（Tracking詳細設計8.5）
