# Avatar Detailed Design

## 1. Purpose

This document defines the detailed design of the Avatar module. The Avatar module loads 3D models and applies Tracking observations (`TrackingFrame`) to the avatar's pose and expressions (system design chapter 7).

The scope built here (v0.1.0):

- Loading VRM (UniVRM; VRM 0.x is converted to 1.0 at load, 6.8) and the avatar abstraction (Avatar Runtime, skeleton, expressions)
- Registering avatars: copying into the Data Root, Avatar Profile, thumbnail, showing the model's license information
- Choosing the avatar to use, loading it at startup, and placing it on the stream
- Applying the pose (upper body, fingers) and expressions (eyes, mouth, gaze, brows)
- Handling lost tracking, mirroring, and interpolating between observations

Out of scope, handled by later designs:

- Loading FBX (system design 7.3). The loading part (ufbx), loading VRChat avatars (unitypackage), and appearance settings (system design 7.15) are designed in `avatar-vrchat-import.md`
- Loading MMD models (PMX) (system design 7.3). Designed in `avatar-mmd-import.md`
- Extension bones and Extension Motion (cat ears, tails, and so on; system design 7.8). The Expression Signal is output already (7.4)
- Applying full body (`BodyRange.FullBody`): hip movement, legs, and foot contact from tracking. The small movements of standing still (7.9) are in this document
- Showing several avatars at once (system design 7.9; internally not limited to one)
- Transitions when switching avatars during a stream (fades and so on)
- Avatar Spawn Points in Stage Scenes (system design 11.6). Until then a default position is used (6.5)

Related system design sections: chapter 7 3D avatar control, chapter 8 tracking, 6.9–6.11 Data Root, 11.6 Avatar Spawn Point, 15.3 real-time behavior

Related detailed designs: Tracking (`tracking.md`), Video (`video.md` 7.2 the avatar layer), Stage (`stage.md`)

Prototype referenced (outside the repository): `E:\VirtualVessel\benchmarks\Voom`. Its VRM 1.0 loading (`Vrm10` of UniVRM 0.129.1) and its tuning knowledge for converting face movement to expressions are used as reference. Its body application (only the chest tilt, averaging Euler angles) is not kept (Tracking detailed design chapter 1).

### Overview

```mermaid
flowchart LR
    File[".vrm (the user's file)"] --> Import["AvatarImporter<br/>check and copy into the Data Root"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/"]
    Store --> Loader["VrmAvatarLoader (UniVRM)"]

    subgraph Avatar["Avatar Module"]
        Loader --> Runtime["IAvatarModel<br/>Rig / Expressions"]
        Runtime --> Ctrl["AvatarController"]
        Ctrl --> Pose["PoseController<br/>(retargeting)"]
        Ctrl --> Expr["ExpressionController"]
    end

    Tracking["Tracking: ITrackingSource.Current"] --> Ctrl
    Ctrl --> Signal["Expression Signal<br/>(model-independent; Extension Motion comes later)"]
    Runtime --> Layer["Video: avatar layer"]
```

---

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Checking a model file, copying it into the Data Root, and registering it | Avatar (`AvatarImporter`) |
| The file-picking screen (the OS dialog) | UI (`IFileDialog`, 6.7) |
| Loading a model format and converting it to a format-independent representation | Avatar (per-format loaders) |
| Fitting the observed pose to the avatar skeleton (body size, bone orientation) | Avatar (`PoseController`) |
| Converting face movement to the avatar's expressions | Avatar (`ExpressionController`) |
| Mirroring, interpolating between observations, handling lost tracking | Avatar |
| Observation, smoothing, input correction | Tracking |
| Where the avatar is placed (spawn point) | Stage (a default position in v0.1.0, 6.5) |
| The camera and layer that draw the avatar | Video |
| Screens for choosing and setting up avatars | UI (setup screen) |

---

## 3. Module Boundaries

- Avatar references Core, Diagnostics, ProjectData, and the public contracts of Tracking (`ITrackingSource`, `TrackingFrame`). It does not reference Capture, UI, Video, or Stage (the Tracking reference was added in step 4).
- Where the avatar goes (Video's avatar layer and Stage's spawn point) is passed by the composition root as `AvatarPlacement` (the layer number and a position and rotation). UI references Avatar, and Video and Stage reference UI, so Avatar referencing Video or Stage would make the assembly references circular ("UI → Avatar → Video → UI").
- UniVRM types (`UniVRM10.*`, `UniGLTF.*`) are used only inside the VRM loader (a separate assembly, chapter 16). The rest of Avatar uses only `IAvatarRig` and `IAvatarExpressions` (5.2) (system design 7.2).
- Other modules use only `IAvatarService` (5.1). They do not operate transforms or blendshapes directly (system design 7.2 Avatar Controller).
- It does not depend on Tracking's MediaPipe types. Its only input is `TrackingFrame`.

---

## 4. Main Classes and Interfaces

| Name | Kind | Summary |
|---|---|---|
| `IAvatarService` | Interface | The list of registered avatars, registering, choosing, the state of the current avatar (5.1) |
| `AvatarService` | Class (`IApplicationService`) | Implements the above. Loads, places, and calls the per-frame application |
| `StreamedAvatarProfile` | internal class | The profile of the avatar on the stream: applies it to the model when the avatar comes on, keeps the user's changes (sway, expressions, looks, shown meshes), and saves them a moment later. Loading the same avatar again keeps its saver, so two never write the same file |
| `AvatarPlacement` | Struct | Where the avatar goes: Video's avatar layer and Stage's spawn point (chapter 3) |
| `AvatarEntry` | Class | A registered avatar: id, profile (null when unreadable), thumbnail path |
| `AvatarStore` | Class | The avatar folders in the Data Root: listing, the temporary folder, moving in, deleting (6.1) |
| `AvatarFileCheck` | Static class | Checks before parsing: extension, size, glTF magic (pure functions, 6.2) |
| `AvatarImporter` | Class | Checks the file, copies it into the Data Root, and creates the profile (6.2). Returns an `AvatarImportResult` |
| `IAvatarLoader` | Interface | Per-format loading (system design 7.3) |
| `AvatarLoaders` | Class | The loaders, one per format. A picked file goes to the loader of its extension, a registered avatar to the loader of its profile's `format` (VRChat avatar import detailed design 6.2) |
| `VrmAvatarLoader` | Class | Loads VRM with UniVRM. The only UniVRM-side class, created by the composition root |
| `IAvatarModel` | Interface | One loaded avatar: root, rig, expressions, model information (`AvatarModelInfo`), visibility, per-frame application, disposal (system design 7.2) |
| `AvatarLicense` | Class | The terms of use the author set, independent of the format (6.4) |
| `AvatarRestPose` | Static class | The pose when nothing moves the avatar: the reference pose with the arms lowered (7.2) |
| `IAvatarRig` | Interface | A format-independent skeleton. Sets standard bone (`AvatarBone`) rotations in a space where the reference pose is identity (7.1) |
| `IAvatarExpressions` | Interface | Format-independent expressions. Sets the weights of standard expressions (`AvatarExpression`) and the gaze |
| `IAvatarFaceShapes` | Interface | The model's own face shapes (blend shapes) by name, and their weights (7.4) |
| `FacePart` | Enum | The parts moved one by one: eyes (closing, wide, angry), brows, and mouth (a, i, u, e, o, closed smile, open smile, frown) |
| `FacePartProfile` | Class | Which of a model's shape names is which part (VRoid and so on); decides whether a model fits (pure functions) |
| `AvatarBone` | Enum | Standard human bones (same order as Unity Humanoid) |
| `AvatarExpression` | Enum | Standard expressions: `Blink`, `BlinkLeft`, `BlinkRight`, `Aa`, `Ih`, `Ou`, `Ee`, `Oh`, `Happy`, `Angry`, `Sad`, `Relaxed`, `Surprised`, `Neutral` |
| `AvatarController` | Class | The control entry point for one avatar; dispatches to pose and expressions, and sets them on the rig |
| `ArmMotion` | Class (internal) | The arms and hands over time: turns the hands on the arms, places them, meets touching hands' fingertips and thumbs, keeps the arms out of the body and the hands out of the face (7.5–7.11) |
| `PoseRetargeting` | Static class | Computes the upper body's bone rotations from observations (pure functions, 7.2) |
| `BodyMotion` | Class | Interpolation between upper body observations, and handling a lost torso or arm, each on its own (7.2, 7.3, 8.4). First designed as `PoseController`; named after the face's `FaceMotion` |
| `BodyTarget` | Class | What the avatar's upper body shows: each bone's rotation, and which parts the observation saw. Reused every frame |
| `MotionTiming` | Static class | The timing the face, the body, and the hands share: moving toward observations, and how much is shown when lost (pure functions, 7.3, 8.4) |
| `ObservationClock` | Class | One part's observations over time: when the newest was taken and arrived, and how far along the move toward it is (7.3). The face, the body, and each hand hold one. `FrameClock` is the seconds since the last frame alone, for the steps after them |
| `ExpressionMapping` | Class | Settings for converting expression values (`FaceShape`) to expressions (7.4) |
| `FaceFeatures` | Struct (internal) | The face values put through the curves once. The whole-face expressions, the part values, and the Expression Signal are all made from it (7.4) |
| `ExpressionController` | Class | Applies expressions and gaze: part by part or as whole-face expressions, substituting blinks the model lacks |
| `FaceTarget` | Class | What the avatar's face shows: a weight per expression, a weight per part, the Expression Signal, the gaze, and the head's turn. Reused every frame |
| `ExpressionSignal` | Enum | The values of the Expression Signal: smile, anger, sadness, surprise, each eye's opening, and the mouth's opening (7.4, system design 7.7) |
| `FaceMotion` | Class | Interpolation between face observations and handling a lost face (7.3, 8.4; timing in `ObservationClock`) |
| `HeadPose` | Static class | The head's turn: mirroring, the limit, and the neck's share (pure functions, 7.1) |
| `AvatarBodyShape` | Class | The model's body in the reference pose: bone positions, the head's ellipsoid and the face's (without the hair that sways), the torso's parts, the arms' thickness. Measured at load (7.6) |
| `ArmClearance` | Static class | Keeps the arms out of the head and torso by turning them in depth, out of the hips and thighs, and out of each other: the order of the steps and the raised arm (pure functions, 7.6) |
| `PlacedBody`, `PlacedUpperBody` | Struct (internal) | The head and the torso's parts, or the bands of the hips, where a pose puts them, for keeping the arms out (7.6) |
| `ArmLimb` | Struct (internal) | One arm of a pose: the shoulder joint and the vectors along the upper arm, forearm, and hand; the arm's rest vectors (7.6, 7.10) |
| `ArmTurn` | Static class (internal) | The least turn of a limb about a pivot that takes it out of what it reaches into, in depth or toward a side; the tests of what it reaches are `ITurnHit` (`UpperArmHit`, `ForearmHit`, `RaisedArmHit`, `HipsHit`, `CrossHit`) (7.6) |
| `HipsClearance` | Static class (internal) | Keeps the forearm and hand out of the hips, thighs, and skirt, from every side (7.6) |
| `ArmCrossing` | Static class (internal) | Keeps the forearms from passing through each other, and the segment geometry it is told by (7.6) |
| `ArmClearance.ClearanceSides` | Struct | The side each limb was last turned to, kept from frame to frame (7.6) |
| `ArmPlacement` | Static class | Puts a hand near the body or the face where the person's is, for the avatar's build: the order of the placing, folded arms and hands on the hips, and hands seen by the face (pure functions, 7.10) |
| `PersonArm` | Static class | A typical person's build and what the tracked arms tell by it: the person's wrist, how near the torso, how bent, how near the hands are to each other (pure functions, 7.10) |
| `ArmReach` | Static class | Bends an arm to reach a place for its wrist (two-bone IK) and moves the wrists of a pose (pure functions, 7.10) |
| `HandPair` | Static class | Keeps two hands near each other apart and together: by the avatar's palms, as the camera saw them, and by the face (pure functions, 7.10) |
| `ArmBuild` | Struct (internal) | The avatar's body as the placing maps onto it, and its palm (7.10) |
| `FacePlacement` | Static class | For `ArmPlacement`, puts a hand seen by the face by the avatar's face: how much, where its part nearest the nose goes and how deep, and keeping it there after the hands turn (pure functions, 7.10) |
| `AvatarFace` | Struct | The avatar's face where its head is turned: the nose, the face's part, and the face's width, for putting a hand by it (pure, 7.10) |
| `ArmContact` | Static class | Tells folded arms and hands on the hips from the tracked arms, and gives the hands the turn and shape of resting there (pure functions, 7.10) |
| `PoseChain` | Struct | Walks the bones from the hips for a pose: where each bone is in the root's space (pure, 7.6, 7.10) |
| `HandRetargeting` | Static class | The hand's turn and the forearm's twist from the palm (pure functions, 7.7) |
| `HandMotion` | Class | Interpolating between palm and finger observations, and handling a lost hand (7.5, 7.7) |
| `FingerPose` | Class | One hand's finger angles: the bend at each joint and the spread. Reused every frame (7.5) |
| `FingerRetargeting` | Static class | Finger angles from the tracked hand, and the finger bones' rotations from them (pure functions, 7.5). `FingerRest` holds the model's hand in the reference pose |
| `SteadyMotion` | Class | The upper body's last step: how fast the arm bones may turn (7.8) |
| `ClearanceMotion` | Class | Keeping the arms out over time: remembers each limb's side and follows the added turn (7.6, 7.11) |
| `AddedTurnMotion` | Class | Follows what is added to the tracked arms as a critically damped spring, the tracked motion shown at once (7.11) |
| `PlacedPart` | Struct | The head (an ellipsoid) or a part of the torso (an elliptic cylinder) this frame, and whether an arm's capsule reaches into it (pure functions, 7.6) |
| `ArmSide` | Struct | Each of the avatar's arms: its bones (`UpperBodyBone`, `AvatarBone`) and the tracked joints of the same name. Keeps choosing bones by side in one place |
| `ExpressionCurve` | Struct | The response curve from a value to an expression weight (7.4) |
| `FaceTuning` | Class | The user's face tuning: a sensitivity per part (7.4) |
| `AvatarProfile` | Class | Saved usage settings (6.3) |
| `AvatarSettings` | Class | The avatar in use and the face tuning (chapter 10) |

### Class Diagram (the face and the upper body, as of step 5)

The classes from a tracking observation to the avatar's upper body (torso, shoulders, arms), head, expressions, and gaze. Hands and fingers come in step 6.

- There are two kinds of abstraction, shown by color and by a stereotype. **Interfaces** (`<<interface>>`, a thick solid purple border) hide the concrete implementations at module boundaries. **Data contracts** (`<<contract>>`, a dashed green border) carry values in a form independent of formats and libraries. Classes without a stereotype are concrete processing on top of the abstractions.
- Every dependency points from the concrete to the abstract. Avatar's computation knows neither MediaPipe's types nor UniVRM's, and UniVRM's types are used only inside Avatar.Vrm (chapter 3).
- Relation notes: `reads` is the read every frame, and `upper body, neck, head` sets the upper body's, neck's, and head's rotations. The per-frame order is in 8.3.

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
    IReadOnlyObservable<IReadOnlyList<AvatarEntry>> Avatars { get; }   // Registered avatars
    IReadOnlyObservable<string> CurrentAvatarId { get; }                // The avatar in use, or null
    IReadOnlyObservable<AvatarState> State { get; }                     // None, Loading, Ready, Error
    IReadOnlyObservable<AvatarProblem> Problem { get; }                 // Problem shown to the user (chapter 11)
    IReadOnlyObservable<float?> Height { get; }                         // The stream avatar's height (m, 6.5), which Stage frames it with

    IReadOnlyList<string> Extensions { get; }                           // Extensions that can be registered (for the file-picking screen)

    // Registers (6.2). confirm shows the model's information and terms before registering; false declines
    Task<AvatarImportResult> ImportAsync(string path, Func<AvatarModelInfo, Task<bool>> confirm, CancellationToken cancellationToken,
        Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null);   // asks which avatar to register from a file of several (IAvatarVariantLoader)
    Task SelectAsync(string avatarId, CancellationToken cancellationToken);   // Loads and swaps; null takes the avatar away
    Task RemoveAsync(string avatarId, CancellationToken cancellationToken);   // Unregisters (UI confirms)

    IReadOnlyObservable<FaceTuning> FaceTuning { get; }                        // Face tuning (7.4)
    void SetFaceTuning(FaceTuning tuning);                                     // Applies at once and saves
    IReadOnlyObservable<AvatarAdjustments> Adjustments { get; }              // The sway (with its parts) and expression clips of the avatar on the stream (null without one)
    void SetSway(SwayTuning tuning);                                           // Saved in that avatar's profile
    void SetIdle(IdleTuning tuning);                                           // The amounts of standing still (7.9); likewise
    void SetExpressionClip(AvatarExpression expression, string clip);          // The same (VRChat avatars)
    void SetMaterialLook(string key, MaterialLookOverride change);            // Changes a material's look; null for the author's (VRChat avatar import detailed design 6.11)
    void SetMeshShown(string path, bool shown);                               // Shows or hides a mesh, saved in that avatar's profile

    // Outfits (avatar outfits detailed design 5)
    IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits { get; }
    IReadOnlyObservable<bool> CanWearOutfits { get; }                         // VRM avatars cannot
    Task<OutfitImportResult> AddOutfitAsync(string avatarId, string path, Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
        Func<OutfitInfo, Task<bool>> confirm, CancellationToken cancellationToken);
    Task<CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken);
    Task<CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken);
    Task<CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken);

    IReadOnlyObservable<FingerTuning> FingerTuning { get; }                    // How strongly the fingers bend (7.5); the user's
    void SetFingerTuning(FingerTuning tuning);
    IReadOnlyObservable<AvatarMotion> Motion { get; }                          // What moves the avatar (7.12): tracking or the automatic motion; one for the whole app
    void SetMotion(AvatarMotion motion);                                       // Applies at once and is saved; starting and stopping the camera is the caller's (AvatarMotionLink)
    IMotionLibrary Motions { get; }                                            // The motions the automatic motion plays (6.9); null when there are none
    FaceTarget Face { get; }                                                   // The face this frame; null without an avatar
    BodyTarget Body { get; }                                                   // The upper body this frame, for the skeleton comparison on the Diagnostics screen; null without an avatar
}
```

- `AvatarImportResult` is one of: registered (`Imported`), declined by the user (`Declined`), or a problem (`Problem`; for `AlreadyImported`, `Entry` is the avatar already registered).

- All operations and notifications happen on the main thread. Copying files and computing hashes happen on another thread.
- `SelectAsync` swaps out the old avatar only after the new one has loaded. If loading fails, the old avatar stays.

### 5.2 Format-independent Skeleton and Expressions

```csharp
public interface IAvatarRig
{
    bool Has(AvatarBone bone);
    float BoneLength(AvatarBone bone);                       // Length to the child bone (meters)
    void SetRotation(AvatarBone bone, Quaternion rotation);  // Rotation from the reference pose (7.1), in the avatar root space
    bool TryGetRotation(AvatarBone bone, out Quaternion rotation); // The rotation set since the last Apply, for a later step of the frame (7.12)
    void SetRootPosition(Vector3 position);                  // For full body (later)
    void ResetPose();                                        // Back to the reference pose
}

public interface IAvatarExpressions
{
    bool Has(AvatarExpression expression);
    void SetWeight(AvatarExpression expression, float weight);   // 0–1
    void SetLook(float yaw, float pitch);                         // A share of the model's eye range (-1 to 1)
    IReadOnlyList<string> CustomNames { get; }                   // The model's own expression names (Perfect Sync and so on, later)
}

public interface IAvatarFaceShapes
{
    IReadOnlyList<string> Names { get; }                         // The model's face shape (blend shape) names
    void SetWeight(int index, float weight);                     // 0–1; Apply puts it on after the expressions
}
```

- For VRM, `IAvatarRig` is implemented with UniVRM's control rig (a normalized skeleton where every bone's rotation is identity in the reference pose). UniVRM absorbs per-model differences in bone axes (one bone's X axis points forward, another's Z axis, and so on). An FBX loader will do the same normalization inside the loader.
- Values given to `SetRotation` are applied together by `IAvatarModel.Apply`, parents first, so the order of calls does not matter.
- For VRM, `IAvatarExpressions` is implemented with VRM 1.0 expressions (presets) and LookAt.
- `IAvatarModel.FaceShapes` gives the model's face shapes (null when it has none). For VRM, the blend shapes of every SkinnedMeshRenderer are gathered by name and written after UniVRM's processing, so the part values win even where UniVRM's expressions move the same shapes.
- The gaze is given as a share of the model's eye range, not as an angle, because each model maps look angles onto its eyes over a different range (7.4). For VRM, the share is multiplied by the model's LookAt input range (sideways, up, and down) to make an angle.

```csharp
public interface IAvatarModel : IDisposable
{
    Transform Root { get; }            // Faces +Z in the reference pose
    IAvatarRig Rig { get; }
    IAvatarExpressions Expressions { get; }
    IAvatarFaceShapes FaceShapes { get; } // The model's own blend shapes, by name (7.4)
    AvatarBodyShape BodyShape { get; } // The body measured at load (7.6); null when it could not be measured
    AvatarModelInfo Info { get; }      // Name, format, original version, whether converted, terms, thumbnail
    void SetVisible(bool visible);
    void Apply();                      // Applies the values set this frame and moves secondary motion (SpringBone)
}
```

---

## 6. Data Model

### 6.1 Storing Avatars (System Design 7.11, 6.10)

```text
DataRoot/Avatars/<AvatarId>/
├─ model.vrm               The copied model (the original file is not changed)
├─ avatar-profile.json     Usage settings (6.3)
└─ thumbnail.png / .jpg    Thumbnail (the image in the VRM meta, saved in the format stored in the file)
```

- `AvatarId` is a GUID (`N` format) created at registration. Names and file names are not used (to avoid duplicates and invalid characters).
- The list is built at startup by reading under `Avatars/`. An entry whose `avatar-profile.json` cannot be read (or whose model file is missing) is listed as "an avatar that cannot be loaded", and the user decides whether to remove it (never removed silently, CLAUDE.md chapter 25).
- Only folders named like an AvatarId are handled and deleted; other folders the user put there are left alone. The profile's `format` and `thumbnail` accept only lower-case letters and digits or the fixed name, so editing a profile cannot point outside the folder.
- `Avatars/.importing/` is deleted at startup; it holds what an interrupted registration left behind.

### 6.2 Registering (AvatarImporter)

1. The user picks a file (UI `IFileDialog`).
2. Check: the `.vrm` extension, a size limit (default 1 GB), and that the file starts as glTF binary (the `glTF` magic).
3. Copy into a temporary folder (`Avatars/.importing/<AvatarId>/`) on another thread. Compute SHA-256; if an avatar with the same hash is registered, point to it and do not register.
4. Check the copy in the temporary folder by actually loading it (`VrmAvatarLoader`, 6.4): the required bones (8.2) are present; extract the meta information. Then destroy it.
5. Show the model's name and terms of use (6.4) in a confirmation dialog. If the user declines, nothing is registered.
6. Write `avatar-profile.json` and the thumbnail, then move the temporary folder to `Avatars/<AvatarId>/`. If anything fails on the way, or it is canceled, delete the temporary folder.
7. Add it to the list. If no avatar is in use yet, make it the one in use.

- The original file path is kept in `avatar-profile.json` for reference but is not used at run time (system design 7.11).

### 6.3 Avatar Profile

```json
{
  "schemaVersion": 1,
  "avatarId": "3f2c...",
  "displayName": "The model's name (from the meta; the user can change it)",
  "format": "vrm",
  "formatVersion": "1.0",
  "converted": false,
  "sourceFileName": "original.vrm",
  "sha256": "...",
  "importedAt": "2026-10-20T12:00:00Z",
  "license": { "...": "The license fields of the VRM meta (6.4)" },
  "scale": 1.0,
  "pose": { "armDownAngle": 70 },
  "idle": { "breathing": 1.0, "shift": 1.0, "follow": 1.0 },
  "extensions": {}
}
```

- Unknown fields are kept (CLAUDE.md chapter 25). `extensions` is where later settings such as Extension Motion go.
- Fields equal to the defaults are not written, so improved defaults reach users who did not change them.
- `idle` holds the amounts of the movements of standing still (7.9): breathing, weight shift, and hips follow, each 0 to 2 (0% to 200%), 1 by default. A field left out takes its default (added 2026-12-08; `schemaVersion` stays 1).
- Face tuning belongs to the user, not to an avatar, and is kept in `avatar-settings.json` (7.4, chapter 10; user's decision, 2026-10-20).

### 6.4 Model License (VRM Meta)

In VRM, the author writes the conditions for using the avatar (who may use it as an avatar, commercial use, violent or sexual expression, modification, redistribution, and so on).

- The author, conditions, and license URL are shown in the registration confirmation dialog and on the setup screen's avatar Card (`docs/en/ui/screens/setup.md` chapter 5).
- Registration or use is not blocked because of the conditions (the user judges). However, when who may use the model as an avatar is not "everyone" (the author only, people the author allows, or not stated), the confirmation dialog shows a notice.
- Conditions the file does not state are shown as "not stated". Leaving them out could be read as allowed.
- Only `https` license URLs are opened, in the external browser, and only when the user presses them. Other kinds (`file:` and so on) are shown as text only.
- `license` in `avatar-profile.json` holds the format-independent `AvatarLicense`.

### 6.5 Placing the Avatar

- The avatar is placed in the persistent area owned by the application (outside Stage Scenes) (system design 7.10).
- Until Stage Scene spawn points exist, Stage provides one default spawn point (`IAvatarSpawnPoints`, Stage detailed design 7.1): at the origin, facing the camera (-Z). The default Main Camera position is set so the upper body fits the stream (Video detailed design 7.5).
- The avatar's height (from the feet to the top of the head in the reference pose, in m) is given as `IAvatarService.Height`, from the highest point of the head and what grows from it (ears, a hat, hair tufts) in the body shape measured on loading (`AvatarBodyShape`, 7.6). The head's box (for keeping the arms off the head) leaves outlying points out, and with it tall ears and hats fell outside the frame (user's report, 2026-11-30); null without an avatar. Stage uses it for the avatar frame (Stage detailed design 7.2).
- Placing puts every part on the `Avatar` layer, moves it to the spawn point, and lowers the arms (`AvatarRestPose`, 70° by default) before showing it. Loading happens hidden, so it never shows for a moment at the origin or on the wrong layer.
- It is drawn on the Unity layer `Avatar`, by Video's Avatar Camera (Video detailed design 7.2: same position and field of view as the Main Camera, overlay). It takes its place in the stacking order of the flat videos, in front at first (Stage detailed design 7.2).

### 6.6 Mirroring

- With mirroring (default: on), when the user raises the right hand, the avatar raises its left hand. On screen the hand on the same side goes up, so the user can move as if looking in a mirror.
- The setting is `Mirror` in `ITrackingSource.Options`: one setting with the left-right flip of the camera image on the setup screen, saved by Tracking in `tracking-settings.json` (Tracking detailed design chapter 10).
- `TrackingFrame` holds the user's own left and right (Tracking detailed design 6.1). Mirroring swaps left and right and flips the X axis before application (input conversion of `PoseRetargeting`, a pure function). Left and right of expressions (a one-eye blink and so on) are swapped as well.

### 6.7 The File-picking Screen

- UI gets `IFileDialog` (`Task<string> OpenAsync(FileDialogOptions options)`; null when canceled). On Windows, `GetOpenFileNameW` (comdlg32) is opened on a dedicated STA thread (`WindowsFileDialog`). Opening it on the main thread would stop rendering and the stream image while the dialog is open.
- `GetOpenFileNameW` is used instead of the COM `IFileOpenDialog`: it shows the same Explorer-style screen and needs no COM interop, which Mono and IL2CPP support unevenly.
- The application window owns the dialog, so it stays in front and the window takes no input until it closes. Only one can be open at a time.
- No additional dependency (library) is added.

### 6.8 VRM 0.x

- VRM 0.x models are accepted too (user's decision, 2026-10-18; system design 7.3). UniVRM's loading converts VRM 0.x to VRM 1.0 (enabling the 0.x conversion of `Vrm10`).
- The original file (`model.vrm`) is stored as it is, and the conversion runs at every load. The converted result is not saved as a file, so improvements to UniVRM's conversion take effect without re-importing.
- The profile's `formatVersion` is the original version (`0.x`), and `converted` shows that it was converted.
- The license (6.4) is shown from the 0.x meta before conversion, mapping the 0.x fields to the 1.0 fields (`VrmLicense`). UniVRM's conversion replaces the license URL with the VRM 1.0 license, so its result is not used. Conditions 0.x has no field for (political or religious use, redistribution, modification, and so on) are "not stated"; the 0.x license name (such as `CC_BY`) and the other-permission URL are shown with their original values. Commercial use "allowed" maps to "personal profit allowed", as UniVRM's conversion does.
- Bone reference orientations and expression names differ between 0.x and 1.0, but after conversion the model is handled as 1.0. Remaining differences (such as the gaze range) are checked by tests.

### 6.9 Storing Motions (MotionLibrary)

The motions the automatic motion (7.12) plays are added by the user and shared by every avatar.

```text
DataRoot/Motions/motion-<Id>/
├─ motion.vmd / .vrma      the motion file (one taken out of a zip, for a zip; a clip of a unitypackage converted to a VRM animation, for a unitypackage), with the extension of the format its contents show
└─ motion-profile.json     name, whether it is used, the original file name, the zip's name, the names of terms-like files, when it was added (version 1)
```

- `IMotionLibrary` (`List`, `Get`, `AddAsync`, `Update`, `Delete`) returns failures as `CrudResult`, as system design 6.31 says, and leaves handling them to the caller. Changes are told through `Changed` (on any thread).
- Adding: the user chooses a `.vmd`, a `.vrma`, a `.zip` with them, or a `.unitypackage` with humanoid animations (7.12; added on 2026-12-20). `MotionFiles` opens the file, tells the format (`IMotionFormat`: `VmdMotionFormat` for VMD, `VrmaMotionFormat` for VRM animations) by contents rather than name, and picks the motions that can be read (VRMA added on 2026-12-20; zip reading moved from the VMD format into `MotionFiles`). A VMD that moves none of MMD's usual bones, such as a camera-only or face-only one, is left out as unreadable. With none readable, `Invalid`. One file registers at most 50 motions.
- Before copying, the caller's `confirm` shows the user how many motions would be added, how many files are left out, and the names of terms-like files (readme and so on) in the zip. Motion files do not state their conditions of use, so the user is told to check the author's terms (as for PMX and unitypackage files). Declining copies nothing (`MotionAdded.Declined`).
- A zip is not extracted to disk; only its motion files are read into memory. Names are read as UTF-8 or Shift_JIS, as for MMD model zips (`VmdMotionFormat.DecodeZipName`, passed in by the composition root). One VMD or VRMA is read up to 64 MB and one zip up to 256 MB in all, counted while reading rather than trusting the stated sizes.
- A unitypackage is opened by `IMotionPackage` (`UnityPackageMotions`, `Avatar.Vrchat`), which `MotionFiles` is given by the composition root and asks first for its extension. It is extracted within the unitypackage limits (VRChat avatar import detailed design 10) into a folder of its own in the Data Root's `Cache`, deleted when reading ends, and its clips come back as VRM animation files that go through the same checks as an added `.vrma`. The terms-like files are found among the package's paths, as for a zip (the license PDFs and readmes).
- Each motion is written into a `.part` folder beside its own and then renamed, so a half-written one is never listed. Only folders shaped like IDs are handled. Unknown profile fields survive a change (CLAUDE.md 25). A motion whose profile cannot be read is not listed (and not deleted).
- The list is in the order added. The library takes renaming (up to 60 characters), using or not, and deleting (the screen offers using or not, one by one or for all at once, and deleting; setup.md 17). Deleting removes the app's copy; the original file stays. A playing motion can be deleted, as its file was read whole before it played.

---

## 7. Computing Pose and Expressions

### 7.1 Reference Pose and Bone Rotations

- In UniVRM's control rig, every bone's rotation is identity (no rotation) in the reference pose (T pose). For each bone, `PoseRetargeting` computes the rotation from "the bone direction in the reference pose (for example +X for the right upper arm)" to "the observed direction".
- A direction alone does not decide the twist around the bone. The twist is decided by a second direction:

| Bone | Direction | Direction that decides the twist |
|---|---|---|
| Torso (Spine, Chest) | Hips to neck | The line between the shoulders |
| Neck, head | The rotation of the facial transformation matrix (Tracking detailed design 6.3), split between neck and head (default: neck 40%, head 60%). Turns beyond 75° are stopped | Same |
| Upper arm | Shoulder to elbow | The plane the elbow bends in (normal of the plane of upper arm and forearm) |
| Forearm | Elbow to wrist | Half of the palm's orientation (from the Hand Landmarker) (7.7); carried over from the upper arm when the hand is not seen |
| Hand | Wrist to the base of the middle finger | The palm normal |
| Fingers | The flexion angle of each joint (7.5) | The palm |

- Neck and head (step 4, `HeadPose`): person space and the avatar's root space have the same axes (+X right, +Y up, +Z front), so the rotation is used as it is. Mirrored, it is reflected through the plane X = 0 (turning sideways and tilting go the other way; nodding stays the same). In root space the head gets the whole turn and the neck 40% of it, so the head turns the remaining 60% relative to the neck. Turns beyond 75° are stopped, because the face is then mostly out of the camera's view and the values are unreliable.
- Only rotations are applied, not positions. So even if the avatar's and the user's bodies differ (arm length and so on), the bone directions are the same (absorbing body-size differences, system design 7.6). The exception is a hand near the torso with the elbow bent, as in folded arms or a hand on the hips: it goes to where the person's is for the avatar's build, with IK (7.10; the user's decision, 2026-12-08). Other movements that need matching positions, such as touching the face with a hand, are considered together with full body (chapter 17).
- The computation is done by `PoseRetargeting` (pure functions): the input is the body and hands of `TrackingFrame`, mirroring, and profile corrections; the output is an array of rotations per bone (passed in by the caller, to avoid per-frame allocations).

### 7.2 Upper Body (BodyRange.UpperBody)

Built in step 5 (`PoseRetargeting`, `BodyMotion`). Every bone's rotation from the reference pose is worked out in the avatar root's space and set bone by bone (`IAvatarRig.SetRotation`). Only directions are used, never positions, so a person and an avatar of different builds point their bones alike (system design 7.6).

- Tracking does not move the hips (only the movements of 7.9 do). The torso's rotation takes its right from the line between the shoulders and its up from the line from the hips to the neck, and is shared over Spine, Chest, and Upper Chest (30%, 35%, 35%). On a model without an Upper Chest, Chest takes all of it.
- Torso rotation has limits: side tilt ±30°, forward/back ±25°, twist ±40°.
- The neck turns 40% of the way from the top of the torso to the head (7.1).
- The upper arm points at the elbow. Its twist is set by the plane the elbow bends in. A nearly straight arm's bend plane is unknown, so the twist of the shortest swing from the torso is used, blended in between: from the torso below a sine of 0.25 between upper arm and forearm, from the bend plane at 0.50 and above. The forearm points at the wrist; its twist is in 7.7.
- A shoulder rises only for an arm raised above level, by 25% of how far it is raised (at most 20°).
- A joint not seen is not used (`BodyPose.IsSeen`: visibility at least 0.5 and inside the camera image, tracking detailed design 8.4). Both shoulders seen move the torso; a shoulder and an elbow move the upper arm, and with the wrist seen an elbow out of the image is taken from MediaPipe's guess (`BodyPose.IsArmSeen`: a camera that frames the upper body often cuts the elbow off while the hand is up; the user's request, 2026-10-30); the wrist points the forearm.
- While the wrist is hidden (behind the head, for example), the upper arm points at the elbow and keeps its previous twist, and the forearm keeps its last seen bend (`PoseRetargeting.WithoutWrist`).
- While the wrist is out of the camera image with the elbow in it, the forearm keeps its bend for 0.5 s, then goes back over 1 s to straight along the upper arm (other times by its last shape, below), and comes back over 0.25 s when the wrist is in the image again (`BodyMotion.LeftArmPresence.Forearm`, `RightArmPresence.Forearm`, 8.4).
- A lost arm (shoulder unseen, or both elbow and wrist) goes by the shape it was last seen in (`BodyMotion.Lost`, the user's decision, 2026-12-09), and so does a forearm whose wrist is out of the image:
  - Bent (at least 45° between upper arm and forearm, eased as in 7.10) with the wrist below the shoulders and around the torso (as shares of the shoulder width from the shoulders' middle: within 1.5 across, 0.25 to 1.8 below, 1.2 in front, 0.8 behind), as folded arms or hands on the hips: it keeps that shape while the body is tracked. Folded arms dip out of the camera image at its bottom while still folded (on the user's recording of 2026-12-08, elbows on 42% of the frames and wrists on 63%), and lowering them dropped them and brought them back every second or two. Without tracking it rests.
  - Hanging within 45° of down, or gone below the image (its elbow or wrist below it): it holds 0.5 s and goes down over 1 s, as an arm lowered out of the image does.
  - Out to the side, up, or forward: it holds 2 s and goes down over 2 s.
- An arm or forearm found again comes back to the tracked one over 0.25 s (`BodyMotion.ArmFadeInSeconds`), starting and stopping gently: it is shown by its presence eased in and out (`BodyMotion.Eased`), going and coming back, so its fastest is about that of coming back straight over 0.2 s, and it is half way back 25 ms later.
- It goes down to hanging from the torso (70° below level by default), never to the T pose. The profile's `pose.armDownAngle` is not built yet (chapter 17).
- In a mirror, the person's sides are swapped and reflected through X = 0 before anything is worked out (`PoseRetargeting.Joint`). Visibility is read on the person's side.
- Tracking does not move the lower body; the arms-down reference pose gets the small movements of standing still (breathing, weight shift, hips follow; 7.9).

Why it is so, and the measurements behind it: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.2).

### 7.3 Interpolating Between Observations

- For each rendered frame, the shown values move toward the newest observation over one observation interval (rotations with spherical interpolation), starting from what the frame before its arrival showed, and timed from that frame. The frame an observation arrives on moves a frame's share too (timed from the arrival frame, that frame showed the last one again: 30 observations a second at 60 fps moved only every other frame, so the head moved in steps and the physics of hair and clothes, knocked by them, shook). A frame always lies between the previous display and the newest observation. This adds about one observation interval of lag (about 33 ms at 30 per second; a little more with the stretch below).
- The move takes the average time between the latest five observations (four intervals), 1.3 times that, kept within 1/120 s to 0.2 s (`MotionTiming.Interval`). On the user's recording of 2026-12-09 the camera gave about 18 images a second, but their times often came 70 and 25 ms apart in turn: timed by the last interval alone, the arm dashed to an observation in 25 ms, stood still until the next, and jumped up to 9 cm a frame in fast swings. Averaged, the move no longer follows that unevenness; stretched, it is still going when the next observation arrives a little late. On that recording the largest jump of a wrist in fast swings went from 9.0 to 4.9 cm a frame, the frames standing still from 17 and 24 to 7 and 10, at about 8 ms more lag (stability before following every turn, the user's decision).
- When the next observation is late, it stops at the newest one (no prediction ahead).
- Used for the face (`FaceMotion`), the upper body (`BodyMotion`), and the palms and fingers (`HandMotion`). The timing is shared in `MotionTiming`, and each part's bookkeeping in `ObservationClock`. The clearance (7.6) and the arms' turning limit (7.8), which follow every frame, use `FrameClock`.

### 7.4 Expressions (ExpressionMapping)

Conversion from expression values (`FaceShape`, 0–1) to the avatar's expressions (`AvatarExpression`) and gaze. Each value has a response curve (`ExpressionCurve`: 0 at or below the lower end, the most at or above the upper end, rising smoothly between). MediaPipe's values rarely reach 1, so the upper ends are below 1.

- Each time, the face values are put through the curves once into `FaceFeatures` (the avatar's own sides). The whole-face expressions (`WriteExpressions`), the part values (`WriteParts`), and the Expression Signal (`WriteSignals`) are written from it by pure functions that know no curves.

| Expression | Source values | How |
|---|---|---|
| `Blink` (both), `BlinkLeft`, `BlinkRight` | `EyeBlinkLeft/Right` | Both eyes together. Only when winks are allowed (face tuning, off by default), one eye when the tracked values, before the curve, differ by 0.15 or more: the curve tops out early, so a wink, which squints the other eye too, showed both eyes closed after it. On the user's recording (2026-12-30) a closed eye read about 0.65 and the open one about 0.4: a difference of 0.3 told 0–2% of a wink's frames, 0.15 told 82% and none of the blinks. The difference after the curve is not used (a blink with the eyes a little apart differed by 0.3 after it). Once a wink is told, it holds while the same eye stays closed by half the difference (0.075) or more (the values swing around the threshold, which closed both eyes for a frame). In a wink the other eye opens as far as the winking one closes. Looking far down, the lids' difference can show one eye |
| `Aa` | `JawOpen` | Mouth opening; the `MouthFunnel` share goes to `Oh` |
| `Oh` | `JawOpen` and `MouthFunnel` | Rounded and open |
| `Ou` | `MouthPucker`, `MouthFunnel` | Pursed lips, as far as the mouth is open |
| `Ee` | `MouthStretchLeft/Right` | Stretched sideways, as far as the mouth is open |
| `Ih` | `MouthSmileLeft/Right` | Pulled sideways and slightly open (half the smile), as far as the mouth is open |
| `Happy` | `MouthSmileLeft/Right` less `MouthStretchLeft/Right`, `CheekSquintLeft/Right` | The larger; at most 0.8 |
| `Surprised` | `BrowInnerUp`, `EyeWideLeft/Right` | Raised brows alone give half, wide eyes the rest; at most 0.8 |
| `Angry` | `BrowDownLeft/Right` | At most 0.8 |
| `Sad` | `BrowInnerUp` and `MouthFrownLeft/Right` | When both show; at most 0.8 |
| Gaze | `EyeLookIn/Out/Up/Down` (mean of both eyes) | The difference from where the person usually looks (the center), as a share of the model's eye range (-1 to 1), reaching the end at a difference of 0.5. Up and down are weakened as far as the lids are closed. The center is learned from the gaze while the eyes are open (`ExpressionMapping.NextGazeCenter`, `FaceMemory`). When tracking starts it begins at the tracker's usual offset (0.45 down), so the user does not have to look at the screen first (user's remark, 2026-12-30). A fixed step tends to where the person looks longest (the median). The step starts at 0.15 a second, shrinks as 1/sqrt(1 + seconds learned), and is never below 0.02 a second. The center stands only for the tracker's offset, so it stays within 0.25 aside, 0.8 down, and 0 up; on the user's recording, 9 s looking aside first left it 0.12 off at most afterward (0.23 without the limit). On the user's camera the values read about 0.5 down and 0.15 aside looking at the screen, which the gaze setting made larger with the gaze, so the irises moved at rest (user's remark, 2026-12-30). The automatic motion's gaze is made up and has no offset, so it is taken as it is |

- Whether the mouth is open (`JawOpen` from 0.04 to 0.12) gates `Ou`, `Ee`, and `Ih`: a closed mouth shows none of them.
- The smile is the corner value less the sideways pull, so saying "i" does not smile. Raised cheeks (`CheekSquint`) still make a smile on their own.
- The five mouth shapes are distributed by ratio so their sum does not exceed 1.
- VRM has no brow expressions, so the brows show through the feelings (surprise, anger, sadness).
- How feelings overlap blinks, the mouth, and the gaze (VRM 1.0 `overrideBlink`, `overrideMouth`, `overrideLookAt`) follows the model's settings.
- The gaze is given as a share of the model's range, not an angle (5.2).
- The defaults come from the user's camera checks (100% is what the user tuned).
- The Expression Signal (`FaceTarget.Signals`, 0 to 1 per `ExpressionSignal`) is what other control (Extension Motion for cat ears, tails, and so on) reacts to, independent of the model's format and of how its face is moved (system design 7.7, 7.8). Its values are the feelings' weights (smile, anger, sadness, surprise), each eye's opening (the avatar's own sides), and the mouth's opening, computed before anything is fitted to the model. They are interpolated like the other values and go back to neutral when the face is lost. v0.1.0 has no consumer yet.
- For a model with only a blink of both eyes, the per-eye values go to it, using the smaller; for one with only per-eye blinks, the both-eye value goes to each eye.
- An MMD model's one-eye expressions are found however it spells its wink: ウィンク, ウインク, or the half-width ｳｨﾝｸ and ｳｲﾝｸ (`MmdExpressions`). The PMX reader gives each spelling its own name (`wink`, `wink0`, and so on), so a model spelling ウインク seemed to have no eye of its own to close, and a wink closed both (the user's report, 2026-12-30).

#### Moving the Face Part by Part (FacePart)

On a model with a shape per part, the eyes, brows, and mouth are moved separately, because VRM's whole-face expressions on some models close the eyes and open the mouth for a smile (VRoid's `Fcl_ALL_Joy`).

- The face is moved part by part only when the model's shape names fit a known convention (`FacePartProfile`; for now VRoid's `Fcl_EYE_*`, `Fcl_BRW_*`, `Fcl_MTH_*`). A model without both eyes' closing and the five vowel shapes keeps the standard expressions.
- While moving part by part, the standard expressions stay at 0. The gaze moves by LookAt either way.
- Whether a model fits is decided from its shape names each time it loads, and logged. It is saved to the Avatar Profile when a Setup screen lets the user choose the expression mapping (chapter 17).

| Part | VRoid shape | How |
|---|---|---|
| Eye closing (left, right) | `Fcl_EYE_Close_L/R` | As the standard blink (both eyes together, winks). A smile does not close them |
| Wide eyes | `Fcl_EYE_Spread` | `EyeWide` |
| Angry eyes | `Fcl_EYE_Angry` | Half the lowered brows |
| Raised brows | `Fcl_BRW_Surprised` | The larger of `BrowInnerUp` and `BrowOuterUp`, less the sad brows |
| Lowered brows | `Fcl_BRW_Angry` | `BrowDown` |
| Sad brows | `Fcl_BRW_Sorrow` | The smaller of `BrowInnerUp` and `MouthFrown` |
| a, o, u | `Fcl_MTH_A/O/U` | As the standard expressions; "a" gives way to the open smile as far as the corners rise |
| i, e | `Fcl_MTH_I/E` | Lips pulled sideways (`MouthStretch`): a little apart is "i", more open is "e" |
| Closed smile | `Fcl_MTH_Fun` | Raised corners × how closed the mouth is |
| Open smile | `Fcl_MTH_Joy` | Raised corners × the opening |
| Frown | `Fcl_MTH_Sorrow` | `MouthFrown` |

- The open mouth shapes (a, i, u, e, o, open smile) are distributed by ratio so their sum does not exceed 1.
- The smiling eyes (`Fcl_EYE_Joy`) are not used; the eyes move only with their own lids. A model without part shapes uses the standard `Happy` expression.
- The six tuning parts (below) work on the part values alike. The bars of the tuning screen come from the part values.
- Models with the 52 ARKit shapes (Perfect Sync) can be added later with one more convention (chapter 17).

#### Face Tuning (FaceTuning)

How much a face moves differs from person to person, so the user can change the sensitivity of each part.

| Part | What changes |
|---|---|
| Eye closing | The blink curve |
| Winks | Whether one eye may close alone (on or off, off by default) |
| Winking | The difference between the eyes that counts as a wink (only with winks on) |
| Brows | The curves of the brows, wide eyes, and the frown (surprise, anger, sadness) |
| Mouth | The curves of the mouth opening and shapes |
| Gaze | The difference from the center at which the eyes reach the end of their range; the irises at rest stay where they are |
| Smile | The smile curve |

- Winks are off by default: both eyes always close together, as winks are easily misread.
- Each value is a sensitivity (0.5 to 3, shown as 50 to 300%; the gaze from 0.1, 10%) that divides both ends of the curves. A value outside the range is read as the nearest end. The gaze goes lower because on some models, such as MMD models, the eyes move far for a small turn (`FaceTuning.MinOf`).
- The tuning belongs to the user, not to a model, and stays when the avatar changes. It is saved in `avatar-settings.json` (chapter 10).
- A change applies to the avatar in use from the next observation. The tuning screen is UI `setup.md` chapter 9.
- `IAvatarExpressions.CustomNames` exists so a method passing values straight through can be added later for Perfect Sync models (chapter 17).

Why it is so, and the camera checks behind the values: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.4).

### 7.5 Fingers

Built in step 6, part 2.

- `FingerRetargeting.TryMeasure` (pure) reads the angles from the tracked hand's 21 points in the hand's own frame: the back of the hand as the palm's rotation takes it, and across toward the thumb from the little finger's base to the index finger's. They are angles only, so neither the hand's size nor the mirror changes them. The model's own hand counts only for the spread.
- Four fingers:
  - the base bends 0–90° toward the palm: the bend read past 10° (`OpenBend`), scaled by 1.5 (`BaseGain`), because MediaPipe reads curled fingers small;
  - the middle joint bends 0–100°: each finger's reading of an open hand shows straight and its reading of a fist shows 100°, in proportion between (`ShownMiddle`; open 18, 36, 25, 23°, fist 85, 90, 84, 72°, index to little finger);
  - the base and middle joints share their total bend as in a fist (47% and 53%; `Arc`, `ArcShare`), so a finger curves as a whole. The total reads steadily and the split does not: half of a heart read 26° and 48° on the left hand and 46° and 24° on the right, 74° and 70° in all (the user's recordings, 2026-10-30). A finger bent only at its base, straight beyond, shows curved. Touching hands seen from their side share it as the camera sees it instead (below);
  - the end joint bends two thirds as far as the middle one (`EndShare`, at most 80°), or as read if more, once the middle joint is shown bent: none up to each finger's reading of an open hand (40, 25, 22, 42°, about the 90th percentile on the user's recordings), 80° 40° past it, in proportion between (`ShownEnd`), counting from a middle joint shown bent 10° and fully from 30° (`EndReadFrom`, `EndReadFully`). In a two-handed heart the index fingers read 51–68° at the end joint, more than in a fist (41–48°), and shown as a share of the middle joint they stayed straight, the heart a peaked roof (2026-12-16); an open hand's end joint reads by chance (12–50° on the index finger) and its middle joint is straight;
  - the base turns each finger to where the person's points in the palm, measured for all four from one line, the wrist to the middle finger's knuckle (`Fan`, `Fans`). The turn is that angle less the one at which the model's own finger rests (`FingerRest.Fans`), fading as the finger bends. A finger goes at most 35° either way from its own metacarpal (`MaxSpread`). The angle is read in the camera's image as far as the palm or the back of the hand faces it (`FacesCamera`: from 0.55 of its normal along the camera's axis, fully from 0.75), and in the tracked positions otherwise, whose depth turned a flat hand's index finger 10–15° toward the little finger (2027-01-01, [decisions/avatar-motion.md](../decisions/avatar-motion.md));
  - in a hand seen edge-on, a finger with most of its joints close to a nearer finger in the image is hidden (`HiddenFingers`: 20% of the palm's length, two of three joints, the palm's normal at most 0.7 along the camera's axis), and moves toward the bends of the fingers seen near it (`FollowSeenFingers`: neighbors fully, each further step a quarter as much). It goes gradually, so a joint read right at the reach does not switch its finger in and out: a joint counts as covered fully within half the reach and not from one and a half (`HiddenSoftness`), two of three joints hide the finger fully, and a hand counts as edge-on from 0.8 to 0.6 (`EdgeOnSoftness`). MediaPipe gives no visibility for hand joints and only guesses those behind: in half of a heart the little finger is in front, and the other three read unlike it (the user's recordings, 2026-10-30, seen as hidden on 91-98% of frames). Only fingers hide a finger, so one folded behind the palm stays folded. With every finger hidden, each keeps its own;
  - While the two hands touch each other (`HandPose.Touching`), the little finger's middle joint reads at least as bent as the camera sees it (`SeenBend`, the image taken as 16:9), as far as the hands touch, and after the others follow the fingers seen the little finger bends that far, but no further than the ring finger. In the hearts of recording "1218" (2026-12-18) one hand's little finger read 19–26° at its middle joint in depth and 38–59° in the image, showed 7–20° where the ring and middle fingers showed 25–30°, and stood out of the heart; the user found the little finger not bending enough. The other fingers read alike in depth and in the image there. Raised before the others followed, it curled the index and middle fingers of "1215" 30–40° more, and uncapped the image read it up to 60° past the ring finger. The little finger's bend (base and middle) in the hearts of "1218" went from a median 56° to 85° on one hand (the ring finger 104°), and the other fingers stayed the same on "1218", "1215", and "1216".
  - Last, while the two hands touch each other and are seen from their side, the base and middle joints share their total as the camera sees it, one share for the four fingers of a hand (`SeenBaseShare`, `ShareBends`), as far as the hands touch and as the line across the knuckles runs along the camera's axis (`SideOn`: from 0.55 of it, fully from 0.75), where the image shows the bends truly. The total and the end joints stay. In the hearts of recording "ハート２" (2027-01-01) the person's fingers went on straight from the palm and bent 77–97° at the middle joint, while the avatar's bent 48° and 45°, which made the heart flat and nearly closed its inside (the user's report).
- The thumb points where the user's does: its base bone turns toward the direction from the thumb's base to its tip, in the avatar root's space (`ThumbDirection`). Not in the palm, because the shown palm can differ from the tracked one (30° on the user's recordings, 2026-10-30). A model's thumb rests in its own direction, so bending its joints alone pointed it at the face in half of a heart (the user's report). As the thumb tucks in, this lets go, and a hand not seen keeps the model's direction. While the two hands touch each other (`HandPose.Touching`, tracking detailed design 6.4, the same measure by which Tracking lets touching hands keep their own depth), the thumb keeps only its direction across and up: in a two-handed heart the thumbs are guessed behind the fingers and read pointing back into the body, which hid them behind the hands. When the thumb tips are also near (within 1.6 palms across and up, not from 2.5; `ThumbsMeet`), both thumbs turn toward the middle of where their tips would be on the avatar's placed hands (`Meeting`, from `Thumb`, the thumb's base and reach on the posed model), as far as both follow their tracked direction: the tracked tips stayed 0.8–1.6 palms apart in hearts where the person's touched, and the placed hands showed them apart. While the hands touch, each thumb's tip goes where the person's is from their index fingertip (`ThumbFromIndex`, across and up in palms, scaled by the model's palm, `HandRetargeting.Palm`; read in the camera's image as far as the hands touch, as the tracked positions read the two tips a quarter to a third nearer each other than the image did in the user's hearts), moved along that line to where the thumb ends, at most 40% further or 10% nearer than the person's (`ThumbTarget`, `ThumbTargetStretch`, `ThumbTargetShrink`; sent nearer than its end, a thumb ran past the target and the two crossed), drawn to the two targets' middle as far as the thumbs meet (`TargetsMeeting`), from there, as far as the other fingertips meet too, to a place that both thumbs reach at once, as high as the person's thumb tips are from their index fingertips (`ThumbsReach`: length left over there goes toward the viewer, at most 0.4 thumb lengths, `ThumbsReachFront`, as turned down it drew the heart out long; thumbs of a fixed length aimed at any other place ran past it and crossed, or stayed apart; near the line between the thumbs' bases the side away from the index fingertips is taken), in all at most 0.6 palms from where the person's is (`Near`, `MostThumbMove`), and the thumb is aimed so its tip, joints bent and all, points there (`ThumbToward`, the tip found turned onto the target 4 times, `ThumbTowardSteps`). What all this adds to the tracked direction is followed over time in the hand's own space (`ArmMotion.MeetFollowSeconds`, 0.3 s), and the tracked motion is shown at once: added as read, the thumbs jumped when the hands came together or tracking lost one for a moment (the user's report of 2027-01-01, [decisions/avatar-motion.md](../decisions/avatar-motion.md)). The plain meeting above is kept for a hand without the bones to tell. Pointed as tracked from the model's own hands, the thumbs of the user's hearts came out 20–50° off where the person's were from the index fingertips (2026-12-17); the hands turn for them too (7.10).
- The thumb is tucked in by how far its tip reaches across the palm from the index finger's base: from -0.3 of the palm's width (`TuckFrom`) to fully at 0 (`TuckFull`). The tip tells a tucked thumb from one raised out of a fist. Only a tip against the curled fingers counts: its distance to the nearest middle or end joint of the four fingers, fully within 0.4 of the palm's length (`OnFingers`), not at all from 0.55 (`OffFingers`; `OnTheFingers`). A heart's thumb reaches as far across but is held away from the fingers.
  - Tucked in, every thumb joint bends across the palm, toward the little finger: 30° at its base (`MaxThumbFold`), and at least 85° and 60° at the middle and end joints (`ThumbTuckBend`, `ThumbTuckEndBend`), partly on the way. It lies on the palm under the curled fingers, hidden in a rock-paper-scissors fist.
  - The thumb's middle (0–60°) and end (0–80°) joints otherwise bend by their angles past 20° (`ThumbOpenBend`), scaled by 1.5 (`ThumbGain`). While the two hands touch each other (`HandPose.Touching`), they bend at least as far as the camera sees them, the angles between the thumb's bones in the image (`SeenThumbBends`, the image taken as 16:9, `HandPose.ImageAspect`), as far as the hands touch: in a two-handed heart the thumbs lie across the camera's view and tracking read them nearly straight in depth (6–14° and 12–28°), while in the image they bent 25–40° and 12–42°, their tips turning down to the heart's point; the thumbs showed straight, and the user found the hearts hard to see (recording "1218", 2026-12-18). They now show 20–38° and 11–43°. As far as the hands touch, these two joints also bend the way the camera sees them bend (`ThumbCurl`: how the direction turns from the thumb's first bone to its last in the image, unused up to 10° (`CurlFrom`) and used fully from 25° (`CurlFully`)). Bent across the model's palm, the way they bent depended on how the base had turned to point the thumb: in recording "ハート_親指" (2026-12-31) the person's thumbs went from 10° above level at the base to 45° below at the tip, while the avatar's curved from 25° below to 15° above, and the heart's bottom was flat instead of pointed. The tips now turn down as the person's do. Only the way the joints bend changes; rolling the base instead would twist the skin around it.
- `FingerRest` holds each finger bone's direction, the back of the hand, and the direction toward the thumb, from the bone positions measured at load (`AvatarBodyShape`, 7.6); a typical hand where the model lacks a bone. `FingerRetargeting.Rotations` (pure) turns each joint about the model's own axes, into the palm for the four fingers and across it, or the way of `ThumbCurl` above, for the thumb, carrying the parent's turn on the hand's final rotation (after 7.6 and 7.8).
- `HandMotion` moves the fingers with the palm on the same observation clock (7.3). It holds them while the hand is lost, then goes over 1 s to the loosely closed hand (`FingerPose.Relaxed`: 15°, 20°, and 10°; the thumb 5°, 10°, and 10°). Without hand tracking the fingers stay loosely closed. A shown angle changes at most 600° a second.
- Each observation's angles are steadied where they hold still and let through at once where they move (`FingerSmoothing`), over the observations' own times: a shown angle stays put while its measurement keeps within a band of it, drifting toward it at 0.3 Hz (`DriftCutoff`), and moves with the measurement as far as it goes past the band. The band is 1.5 times the measurement's recent noise (`NoiseBands`; half its second difference, followed at 1 Hz, `NoiseCutoff`), from 3° (`MinBand`) to 20° (`MaxBand`), so a finger read steadily follows closely and one read erratically, such as a thumb hidden in a fist, holds still. A measurement read again (the same observation on the next frame) leaves the noise as it was. The thumb's direction is steadied too, its components weighed as radians; the thumb's follow share is taken as measured. The person's thumb from their index fingertip, which the hands turn for and the thumbs aim at (7.10, above), is steadied the same way each frame, in palms weighed as radians. Tracking smooths each hand's joints only lightly (no steadier than 12 Hz) so a hand's shape keeps up (tracking detailed design 8.2), and the angles from them shake: in a heart the user held still, a finger angle went back and forth by 3–5° every 0.1–0.2 s while the arms moved under 0.2 mm a frame (recording "1215"; the user chose to steady them only while still). A low-pass whose cutoff rose with the change (the One Euro idea, 2026-12-18) steadied that, but with Tracking's 2 Hz the fingers lagged their observations by about 137 ms on the user's 10 recordings; with the band and 12 Hz, 78 ms, and where the person held them still they moved about their 0.5 s mean by 0.97° instead of 1.30° (2026-12-24). A fist closing in 0.2 s is followed within the band, and a finger read anywhere in 75° from one observation to the next moves under a third as far as its readings (`FingerSmoothingTests`).
- Checked on the three sample models (`VrmLoaderTests.Fingers_CloseTheModelsOwnHand`) and drawn with the render probe (14.1).
- The values were tuned on one person and one model. How a hand bends depends on the person and the camera, so the user can set the strength of the four fingers and of the thumb (`FingerTuning`, 50–200% each, 100% by default). It scales the bend after an open hand's reading is taken off, so an open hand stays open at any value. Tucking the thumb goes by where its tip is, and does not change. The tuning belongs to the user, not to a model, and is saved in `avatar-settings.json` (chapter 10). Tuning per model is added if it proves necessary (#67).

Why it is so, and the readings behind the values: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.5).

### 7.6 Keeping the Arms Out of the Head and Torso (ArmClearance)

Only directions are carried over (7.1), so on an avatar built differently from the user, the arms can sink into the head or torso (most anime-style models have big heads for their arms). Only when an arm would enter the head or torso is it turned, by the least angle that keeps it out (`ArmClearance`, pure functions). This absorbs body differences with model-specific information (system design 7.6).

- The body's shape (`AvatarBodyShape`), measured once right after loading in the reference pose (8.2): the upper-body bones' positions, the head's ellipsoid, the torso's parts, the thickness of the upper arm, forearm, and hand, and the hand's length.
  - Each mesh point is grouped by following the bone that moves it most up to the first humanoid bone (sleeves with the arms, hair and ears with the head).
  - The head is an ellipsoid around the head's points, leaving out hair hanging below the neck.
  - The face (`AvatarBodyShape.Face`), by which hands are put by the face (7.10), is the same around the head's points that no swaying bone moves; without such points, the head. One model's braids made its head 34 cm across, and a face as wide put a hand seen on the cheek beside the face. How far forward those points reach across the face is measured too (`AvatarBodyShape.FaceFront`, 7.10).
  - The torso is an upright elliptic cylinder around the points of each of Spine, Chest, and Upper Chest, turning with its bone; a bone with fewer than 20 points is not measured.
  - The hips, with the thighs and what hangs from them (a skirt is skinned to the hips or to the thighs), are four upright elliptic cylinders stacked without gaps, each a quarter of their height around its own points, so a flaring skirt keeps its shape (`AvatarBodyShape.Hips`, `HipsBands`). They stay where they rest on the hips: the hips turn and shift only 1 to 2° and 1 cm while standing (7.9).
  - What hangs from a bone the sway moves (spring bones: VRM SpringBones, an MMD model's swaying rigid bodies, a VRChat avatar's PhysBones) is left out of the torso and the hips, though not the head or arms: a cape or a swaying skirt is cloth the sway moves, hanging outside the arms or giving way, not a body the arms must keep out of. On the user's MMD model a cape skinned to the chest made the chest 79 cm wide, reaching 61 cm below its bone, and the hips 44 cm, so hanging arms were swung out (the user's screen recording, 2026-12-09); without it, 18 cm and 24 cm.
  - For sizes, the outermost 5% of points at each end of each axis are left out.
  - An arm's thickness is the median distance from the bone along its middle; an arm without a mesh takes a share of the upper arm's length.
  - When it cannot be measured, it is `null` and the arms stay as tracked.
- Contact: the arm is three capsules (upper arm, forearm, hand), each checked against the head or a part of the torso grown by its thickness. The upper arm is not checked against the torso.
- A part of the torso is grown by half a limb's thickness (`TorsoContactShare`), and counts as entered only across its front (+Z) or near its middle; touching its sides or back does not count.
- Turning changes only the depth: an arm turns within the plane containing it and the camera's axis, keeping its direction on the camera's image, because tracking is least sure of depth (tracking detailed design 8.4). Only a raised arm beside the head (below) and a hand at a side of the hips (step 3) go out sideways.
  1. The upper arm turns about the shoulder when it enters the head, or when the elbow enters the torso.
  2. The forearm turns about the elbow when the forearm or hand still enters the head or torso. Not for the head when the hand is held by the face at least half (7.10): placed by the face it is already in front of it, and the head's part spans the hair and reaches below the chin, so keeping the forearm and hand out of it turned a hand off the mouth up to the eyes or out past the cheek. The hands are kept in front of the face's own front last, on the pose shown (`FacePlacement.InFront`, 7.10).
  3. The hips and thighs: the forearm or hand counts as entering from any side, as a hand beside a skirt shows sunk in it (a sleeve against the torso's side is cloth on cloth, which looks right). The forearm turns about the elbow first, then, if still needed, the whole arm about the shoulder. Across the front or back it turns forward or back; at a side it goes out sideways, the only way out there, but only for a forearm within 45° of pointing down (60° once going sideways): a forearm across the front low on the belly would only swing about in front of the hips. The way is kept until another side is clearly nearer (by 0.2 of the band's size).
  4. Each other: when the forearms come within each other's thickness, or one hand meets the other forearm, the arm in front where they meet comes further forward, first the whole arm about its shoulder (the forearm carried unturned), then its forearm about its elbow for what is left, until it passes in front of the other: a person's folded arm in front comes forward from the shoulder with its forearm still across. Turned first at the elbow, the forearm points the same way on the camera's image but looks shorter, drawing its wrist back to its own side (two thirds of the shoulder width on the recording of 2026-12-13, the folded arms looking like hands laid over each other). Each forearm counts only to three quarters of its length, and hands do not count against each other, so clasped hands are not pushed apart. The hand of the arm behind does not push the arm in front: in folded arms it is tucked under the other arm, hidden there. On 2026-12-09 turning the whole arm first lifted the arm in front 6 cm and brought it 8 cm forward; now the placement (7.10) lays folded forearms apart in depth, so little is left (the elbow rises 2–3 cm). Once crossing, a 1.5 cm gap is kept. The arm in front is kept until the other is more than 5 cm ahead.
- A raised arm is kept out of the head without the hair that sways (`AvatarBodyShape.Face`), in this step and the steps above, as a person's raised arm lies against the hair and the ears: kept out of the head's part, which spans the hair, the avatar with rabbit ears raised its left upper arm 43° further out than the person's on the camera's image, its head's part being 17 cm to the side with the hair and 8 cm without it (the user's recording with the arms raised, 2026-12-27); now 3°. Raised means its forearm within 45° of pointing up and its upper arm within 60° (60° and 75° while raised), kept in `ClearanceSides.LeftRaised` and `RightRaised`. Going into that head, it goes out to its own side first, before the steps above: with its elbow on its own side of the head's middle, the whole arm turns about the shoulder toward its own side, across the camera's image, by the least angle that takes its upper arm, forearm, and hand out of the head, keeping its bend; the hand turns with it. A person raises an arm beside the head, not in front of or behind it: turned in depth, a straight arm raised beside a head large for the arms tipped forward or back, looked shorter, and lay on the head with the elbow seemingly bent (the user's recording with the hands raised, 2026-12-27: the avatar's elbows bent 50–70° where the person's were bent 15–25°). Not for a hand held by the face at least half (7.10), hands held together at least half (7.10; kept out as one, below, each going out its own way would part them), an elbow across the head's middle, or a shoulder in the head, nor when 60° (and 5° short of pointing straight out to the side) does not clear; the steps above then turn it in depth as before. A hand at the cheek or the chin has its forearm up too, but its upper arm down: gone out sideways, the short arms of an avatar with a large head for them put the hand beside the face, in its hair, rather than in front of it (the user's recordings of 2026-12-25 and 2026-12-26). The person's raised upper arms were 11–36° from up.
- Hands that touch each other (7.10) are kept out as one: after the steps above, each wrist moves, as far as they touch and the arms hold them (7.10), nearly as the one moved more (each weighed by its move's length to the fourth, so nothing jumps where the two are as long), so a hand kept out carries the other; moves the other way, each hand kept out on its own side, are left as far as they oppose (`ArmClearance.AsOne`, with the arms reaching as `ArmReach.WristsMoved`). Kept out each on its own, the arm reaching across to a heart beside the face of an avatar with a large head for its arms went back 5 cm while the other stayed, and the fingertips that had met were two palms apart (2026-12-26). The arms then touch the head or torso on 5.8% of the frames rather than 5.7%, mostly hands held by the face, which may lie on it.
- Front or back: the limb turns forward when its end is in front of the center of the part entered, else back. The side is kept until the end moves more than 5 cm to the other side (`ArmClearance.ClearanceSides`); the other side is tried only when the first cannot clear. The least angle is found by halving (12 times).
- 2D (tracking detailed design 8.6): the arms always go in front of the body (`frontOnly`).
- Limits: up to 60°, and no closer than 5° to the camera's axis. A head the shoulder is in, or a part the elbow is in, is left out.
- Timing (`ClearanceMotion`): the turn added is followed over time, coming about two thirds of the way in 0.16 s (7.11); the tracked motion itself is followed without delay.
- The head and the torso's parts move with the torso's rotation and the head's turn (`FaceTarget.Head`). `ArmMotion` applies it to `BodyMotion`'s output every frame; `AvatarController.Body` is the pose shown, after it, the speed limit (7.8), and keeping the hands out of the face (7.10).
- Known limits: poses depth alone cannot clear (a forearm crossing over the head) stay inside; when the side changes, the arm moves over 0.1–0.2 s; the arms are not kept out of the lower legs; clothes skinned to the lower legs are not measured; a tail on the hips widens the bands behind them; an avatar whose head is large for its arms without its hair too raises its arms further out than the person's (the two such registered avatars about 30°).

Why it is so, and the methods compared on recordings: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.6).

### 7.7 The Hands and the Forearms' Twist (HandRetargeting)

Step 6, part 1.

- The palm (`HandPose.PalmRotation`) becomes the hand's rotation in the avatar root's space. In the reference pose the palm is down and the fingers point along the arm. In a mirror the person's other hand is used, reflected through X = 0.
- The hand takes the palm's whole turn; its depth is set from the forearm's in Tracking (tracking detailed design 8.4).
- The twist is measured from neutral: the back of the hand along the elbow's hinge axis. It is read by the line across the palm (from the little finger's side to the thumb's): bending the wrist up and down turns the hand about that line, so it leaves the reading where it is. Supination (palm up) is positive; read afresh, a reading more than 150° toward pronation is read as supination. Each frame's reading is taken on from the last one (`ReadOn`): a palm turning on past the wrap keeps its way round for up to 120° more (`FollowPastWrapDegrees`); a hand found again is read afresh.
- The forearm and wrist turn up to ±90° from neutral; a twist past that is left out (the shoulder is not turned).
- The hand bends at most 100° from its forearm (`MaxWristBendDegrees`, `WithinBend`); past that it turns toward the forearm. A hand found again as the person raised their hands pointed up while the forearm still hung, bent 145° for a quarter of a second (2026-12-16). Bends past 100° were 0.1% of the frames on the user's recordings. Read bent further, from 130° the hand follows its forearm instead, fully from 170° (`FollowForearmFromDegrees`, `FollowForearmFullyDegrees`): which way a hand bent back along its forearm leans cannot be told from its direction, and held to 100° it leaned one way in one frame and the other in the next.
- A hand turns from its forearm only as far as its arm, with the forearm, is shown back from hanging (`ArmMotion`, by their eased presences, 7.2): a hand is often found before its arm, as when an arm is raised into the camera image, and turned on the hanging forearm it bent back along it and swept round as the arm came back.
- The forearm's bone takes half of the twist (`ForearmTwistShare`), the wrist the rest.
- Up to the reading's wrap (210° of supination, 150° of pronation) a twist past the reach is held at its end. Past the wrap the forearm's part folds back over those 120° to that of the reading taken the other way round (`Split`), so neither a palm turning on past the wrap nor its reading taken the other way round jumps the hand.
- A hand turned until the line across its palm lies along the forearm (far past how far a wrist bends sideways) has no twist to read: below a sine of 0.2 between them the twist is not read, from 0.5 fully. A twist read only partly is taken that far, and the hand left as the palm is for the rest.
- The shown palm turns no faster than 720° a second (`HandMotion.MaxDegreesPerSecond`).
- The hands are inferred apart from the body, so `HandMotion` has the face's timing (7.3, 8.4): interpolated, held 0.5 s when lost, back to following the forearm over 1 s, in again over 0.2 s.
- A hand held while lost is carried by its forearm (`HandMotion.FollowForearms`, `HandRetargeting.Carried`): it keeps its bend at the wrist, not its direction in the root's space. Held in the root's space, a hand lost in a fast swing stayed pointing where it was last seen while the forearm swung on, bending the wrist over and twisting the forearm toward the stale palm (on the user's recording of 2026-12-09 the hands were found on 18% and 4% of the frames of fast swings).
- `ArmMotion` turns the hands after the body's motion, places a hand near the body (7.10), then keeps the arms out of the head and torso (7.6).

Why it is so, and the measurements behind it: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.7).

### 7.8 How Fast the Arms Turn (SteadyMotion)

At the last step of the upper body, an arm bone (upper arm, forearm, hand) turns where it points no faster than 720° a second (12° a frame at 60), and twists no faster than 360° a second (6° a frame). The torso has no limit. Where the bone points and its twist are limited apart (`SteadyMotion.Limit`, pure); the twist changes mostly from noise, so its limit is lower. Steadiness and natural motion come before following every turn (the user's decision).

Measurements: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.8).

### 7.9 Small Movements of Standing Still (IdleMotion)

Without leg tracking, the lower body stood still in the arms-down reference pose, so a full-body view looked like a doll. The avatar now makes the small movements a person standing still makes (the user's decision, 2026-12-08; so the full body looks alive before a 3D stage).

| Movement | What it does (at 100%) | Bones |
|---|---|---|
| Breathing | About once every 4 seconds (drifting slowly between 3.4 and 4.8 s), the chest leans 1° back and the shoulders rise 0.8°. The depth also varies between 70% and 100% over about 30 seconds | Chest and Upper Chest (half each; Chest takes it all on a model without an Upper Chest), both Shoulders |
| Weight shift | In each 9-second slot, starting 0 to 3 seconds in, the weight moves to the other foot over 1.5 seconds (6 to 12 seconds apart). The hips move 1 cm toward the standing foot (for a 1.6 m avatar; in proportion to height), rise 1.5° on that side, and turn 1° toward it. The sides take turns, each 60% to 100% of the way out | Hips (position and rotation) |
| Hips follow | The hips turn with 10% of the upper body's rotation (the top of the torso) | Hips |
| Feet on the floor | The ankles stay at their reference-pose places. A two-bone leg solve (law of cosines) bends the knee toward where the hips face, without twisting the thigh or shin. When a raised hip leaves a leg short, the hips sink just enough. The feet keep their reference-pose direction | Both Upper Legs, Lower Legs, and Feet |

- Each movement's amount is 0% to 200% and saved per avatar (`idle` in `avatar-profile.json`, 6.3; the user's decision, 2026-12-08). A movement at 0% stops; all at 0% give the old still pose. The amounts start subtle (the user's decision; checked in a demo, 2026-12-08).
- Every movement is a pure function of the time alone (`IdlePose`, `LegReach`), with no random state. The variation of intervals and sizes comes from values hashed from the slot number and from sines whose periods do not line up. The same time gives the same pose, which tests can check. The time is the app clock's seconds, a large value, so the computation is in double precision.
- The head and arms are set by rotations in the root's space, so moving hips do not change where they point (7.1). The neck comes from the torso without the breathing, so breathing does not move the head. The arm clearance (7.6) does not know about breathing or the hips, but both stay within 1 to 2 cm and 1 to 2°, which does not change what touches.
- The movements continue without tracking and while it is lost.
- On a model without the hips or both legs' bones, the hips and legs stay still and only the breathing moves.
- `AvatarController` multiplies the breathing into each bone's rotation as it sets the upper body, then `IdleMotion.Apply` sets the hips and legs. It is a few dozen rotations a frame, with no allocation.

### 7.10 Putting a Hand Near the Body Where the Person's Is (ArmPlacement)

Pointing the bones alone (7.1) puts the hand of an avatar built differently from the person somewhere else: on the user's recording, folded arms sat in front of the belly instead of the chest, and the hands went through the other sleeve (2026-12-08). A hand near the body now goes where the person's is, for the avatar's build (the user's decision, 2026-12-08: "the same as a person moves").

- The person's wrist: from the tracked directions of the upper arm and forearm and a typical person's build, as shares of the distance between the shoulder joints (upper arm 0.65, forearm 0.68, shoulders to hip joints 1.4, half the chest's depth 0.33), from the middle of the shoulders in the torso's frame (`PersonArm.PersonWrist`). Only shares are mapped, so the person's size drops out.
- The avatar's wrist goes to the same shares of its own body: across, of the distance between its upper arms' bones; up and down, of the length from them to its thighs' bones (the hips' without them); front to back, of half the depth of the upper chest's part (7.6; else the chest's) within the chest; in the room for folded forearms in front of it (0.3 of the person's shoulder width), out to the forearm's thickness from its surface; and past that the same distance for the avatar's width. So a hand on the chest is on the avatar's, and forearms folded on the person's chest lie on the avatar's: mapped by the distance alone, they floated 6 to 9 cm in front of it on the user's MMD model, whose upper arms' bones are close together (2026-12-09).
- The arm reaches it by two-bone IK (law of cosines, as the legs in 7.9): the elbow bends toward the side the tracked upper arm points, the bones keep their lengths, and a target out of reach is reached for straight (`ArmReach.Reach`). Each bone turns by the least swing from its tracked direction, keeping its twist, and the hand turns with the forearm.
- Only near the torso with the elbow bent, eased in, so arms away from the body (sideways, raised, waving) point as tracked:

| Condition | None | Full |
|---|---|---|
| Distance of the person's wrist from the torso (`Nearness`; out to the upper arms beside it, 0.6 of the shoulder width to each side, from 0.15 above the shoulder line down to the hips, the chest's depth behind, and in front of it 0.3 more for folded forearms; in meters for 0.33 m shoulders) | 15 cm | 5 cm (the user's decision) |
| Elbow bend, between upper arm and forearm (`Bent`) | 30° | 60° |
| How much of the arm and forearm is tracked (`BodyMotion` presences, 7.3) | 0 | 1 |

- An arm hanging relaxed beside the body is straight, so it stays as tracked: with the person's share, the hand of an avatar with longer arms would be pulled up and the elbow bent.
- A body tracked without depth (2D, tracking detailed design 8.6) is placed too, but folded arms and hands on the hips are not told (`ArmInput.DepthTracked`): they are told by how far the wrists are in front of the body, and flattened, the wrists are always 0.45 of the shoulder width in front, so a heart before the chest and hands on the hips were read as folded arms. Hands together are held at least 0.7 of the shoulder width in front of the shoulders, as far as they are together (`PersonArm.HeldDepth`; the middle of the hearts and clasped hands on the user's recordings in 3D, 0.54–1.0): at 0.45 the hands of a heart before the chest ran into an avatar's deep chest, and keeping each out of it pushed them apart. Until 2026-12-27 nothing was placed in 2D, and a heart before the face broke into one hand at the eye and the other at the chin (the user's tracking had been in 2D since 2026-12-26).
- Order: `ArmMotion` turns the hands (7.7), tells folded arms and hands on the hips from where the arms point (`ArmPlacement.Contacts`) and sets the resting hands' turn before twisting the forearms, places the hands (what placing adds followed over time, 7.11), keeps the arms out of the body and each other (7.6), limits how fast they turn (7.8), and last keeps the hands out of the face on the pose shown (`FacePlacement.InFront`, below). Placing first lets the clearance keep a placed hand from sinking in.
- When the hips are out of the camera image, as on the user's recording, their place is the typical share; with the hands out of it too, the elbows and wrists are MediaPipe's guess, which no placement can make right. The README and the camera's help ask for the waist in view to fold the arms or put the hands on the hips.
- Folded arms and hands on the hips (`ArmContact`; the user's decision, 2026-12-09): in both, MediaPipe guesses the wrists it cannot see. On the user's recording of 2026-12-09 folded wrists met in the middle of the belly instead of reaching the other elbow, hands on the hips were 15 to 20 cm behind the body, and the hands were found on 0 to 70% of those frames. So these poses are told from the arms, eased like the conditions above, and the wrists go where the pose puts them:
  - Folded (both arms, the lesser of the two): bent, the forearm pointing in toward the middle (from 0.1 to 0.3 of its direction), the wrist in front (0.1 to 0.3 of the shoulder width), below the shoulders and above the hips, and not out on its own side. The wrist reaches at least 0.3 of the shoulder width past the middle, toward the other elbow. The forearms lie in front of the chest's most forward part: the wrist of the arm behind a forearm's thickness and 5 mm out, the wrist of the arm in front three forearms' thickness and 5 mm further (its forearm rises from an elbow nearly as far back), the elbows to the side and a little forward. The arm in front is the one whose wrist is further forward, kept until the other's is more than 0.1 of the shoulder width ahead (`ArmPlacement.Front`, kept in `ArmContacts.Front` as a `FoldFront`), while the arms fold; once they are folded fully (0.95, `FrontHeldFolded`), it stays until they unfold (`FoldFront.Held`): arms are not crossed the other way round without unfolding them, but the camera's depth put the other wrist ahead for seconds. So the clearance (7.6) does not turn the forearms out of the fold's shape.
  - On the hips (each arm, for an avatar whose hips were measured, 7.6): bent at least 45° to 75°, the upper arm out to the side, the wrist beside the body (0.25 to 1.8 across), not in front, from 0.5 to 1.7 below the shoulders. The wrist goes to the side of the avatar's hips, a forearm's thickness out, at their depth, and the elbow out to the side and a little back.
  - A folded hand not seen (the hand's presence, 7.7) has its fingers across toward the other side and around the arm, curled to hold it. A folded hand seen keeps its tracking and fingers.
  - A hand on the hips, seen or not, lies with its palm against the side of the hips, the fingers nearly straight (the user's decision, 2026-12-13). One not seen points its fingers forward and down (`HipsPalm`). One seen keeps its fingers' direction as tracked, laid along the side of the hips (not up; fingers pointing into or out of the body go toward the unseen hand's), with the palm toward the body (`OnHipsPalm`): the hand at the hip is mostly hidden or at the edge of the image, and the palm read there faced anywhere.
  - A resting hand's turn (`ArmContact.RestingPalm`) twists the forearm as a tracked palm does (7.7), so the wrist alone is not wrung.
- When both hands are close (a two-handed heart, say), anywhere around the body, not only in front, they are put together again after the hands are placed (`PersonArm.Together`, `HandsApart`, `HandsForward`): fully with the person's wrists within three of a person's palms (wrist to the middle finger's base, 0.29 of the shoulder width), not from six, eased between, and as far as the arms hold them bent (`PersonArm.Held`: the more bent arm's `Bent`, from 30° to 60°). Straight arms raised with the hands touching above the head reach the hands together by pointing as the person's do, which an avatar whose head is large for its arms cannot: brought together, its hands crossed and came down onto the head with an elbow bent (the user's recording with the hands raised, 2026-12-27; on the avatar with rabbit ears, straight arms meeting in the middle put the wrists at the top of its head). They now point as the person's, the hands apart above such a head. On the user's other recordings the more bent arm was bent past 60° on 96–100% of the frames with the hands together; on that one 20–25°. The same share holds touching hands as one (below, and 7.6), and holds hands together in front in 2D. A model without fingers takes a person's share of its width as its palm: without it, its hands by the face stayed as far apart as its face is wide (2026-12-25). Not for folded arms or hands on the hips.
  - The wrists move apart about their middle to as many of the avatar's palms as the person's. An avatar with large hands for its build had its hands overlapping, the fingers crossed, when placed by the build; as the arms pointed, its narrower shoulders overlapped them in a heart beside the body.
  - Their middle only moves forward, to as many of the avatar's forearms in front of the shoulders as the person's. By the build, the large hands came near the chest and into the chin.
  - The hands take back the tracked turn they had before placing turned them with the forearms, which tipped a heart's hands forward.
  - Across and up, the wrists are as far apart as the camera saw the person's (`SeenGap`, `SeenApart`; the body's wrists in shoulder widths, as many of the avatar's palms as of the person's), keeping the depth between them. The arms' directions gave the wrists only roughly: in hearts beside the face, 1.3 palms apart in height where the person's were 0.4.
  - While the person's hands touch (`HandPose.Touching`), as far as the arms hold them (`Held`), the hands lean toward or away from the camera so their fingertips, as far out as the model's index finger's end joint (`HandRetargeting.FingerReach`), meet in depth where the arms put the wrists (`FingertipsMeet`, at most 0.9, the sine of the lean), keeping their directions across and up; after the arms are placed, before what placing adds is followed and the arms are kept out of the body. The model's wrists come from its arms, whose proportions differ from the person's: in hearts held turned they were up to 7 cm apart in depth, in one the other way round from the person's, and the hands leaned as tracked crossed instead of meeting (2026-12-16).
  - Then, while the person's index or middle fingertips also meet (`FingerRetargeting.TipsMeet`: the nearer pair within 0.6 of a palm across and up, eased out to 1.0, as the tracked tips of touching fingers stay 0.2–0.6 palms apart; or within 0.3 in the camera's image, eased out to 0.6, `ImageTipsMeetPalms`, as in hearts beside the face the tracked tips were over a palm apart and the image had them 0.1 apart), as far as the arms hold them, the arms reach so the middles of the model's index and middle fingertips (`FingerRetargeting.Tips`, on the hand and the fingers as shown) meet: each wrist moves half the gap (`HandRetargeting.TipsTogether`), at most half the finger reach, and the arm reaches there with the elbow bent as it was and the hand keeping its turn (`ArmReach.WristsMoved`). The meeting's weight is followed at 4 a second (`TipsMeetPerSecond`), as the person's tips go in and out of reach of it from frame to frame. Both steps are done on the placed arms, before what placing adds is followed (7.11): the fingertips carry the fingers' small shakes, and met after the following they moved the wrists back and forth every few frames.
  - Last, on the pose shown, each pair of fingertips from the index to the little finger is met across by bending both middle joints a little, at most 8° and followed over time as the thumbs' aim is (`MeetBend`, `MostMeetBend`, `FollowedBend`; 7.5): the model's fingers are not as long for each other as the person's, so the middle fingers met while the index fingers, nearest the viewer, stayed 0.1–0.2 palms apart.
  - While the thumbs meet as well (`ThumbsMeet`), each hand then turns about its index fingertip, about the camera's axis, so its thumb tip lies the way from the index fingertip the person's does (`HandRetargeting.ThumbTurn`; at most 25°, `MaxThumbTurnDegrees`, as far as the user found natural; not when the person's thumb is within 0.2 palms of the index tip, `ThumbTurnFrom`), and the arm reaches the wrist where the turn takes it. The turn is held while what it should be stays within 4° of it (`HandRetargeting.Held`, `ThumbTurnHoldDegrees`) and changes at most 20° a second (`HeldTurn`, `ThumbTurnPerSecond`): the thumbs of touching hands are tracked poorly, and in a heart the person held still both thumbs' directions from the index tips went 60° the other way within 0.3 s and back, which moved the hands (the user's report, 2026-12-17). Measuring the turn from where the thumb would reach straight from its base steadied it but left the hands up to 25° off, and the hearts lost their shape (2026-12-17). The model's index fingers are long for its thumbs: with the index tips met, the left thumb's base was 10 cm from where the thumbs meet, past the thumb's 7.7 cm, so the thumb alone could not follow the person's (2026-12-17). Placed by the arms and with the fingers bent as tracked, the model's fingertips were 1.5–4 cm apart in front hearts and 5–11 cm, crossing, in turned ones (2026-12-17).
  - The arms reach the moved wrists with the elbow where the forearm points as near the tracked forearm as the arm allows (`ElbowToward`, `Reach`): the wrist fixes the elbow only to a circle, and keeping the placed upper arm there left the forearms 10–20° off the person's as seen from the front in hearts beside the body or the face, so the wrists bent unlike the person's.
- A tracked wrist seen goes, across and up as the camera sees it, to the same shares of the avatar's body (`ImageWrist`, both wrists with `SeenGap` in `SeenWrists`; `ArmPlacement.ImageTarget`; on trial): across by the shoulder width, above the shoulders by the nose's height, below by the shoulder width, the avatar's below by its torso (the shares of 7.10). The depth stays as placed. The person's place is read from the smoothed positions in person space, X and Y (the image positions are not smoothed, and moved the hands 40% more). Not for a straight arm (`Bent`), above 0.5 to 1.0 of the nose's height (`BelowFace`: an avatar with a large head took wrists at the same shares into it), or folded arms and hands on the hips; by the face, the face places the hand (next). With eye bones, the nose is a third of the way from the eyes down to the head's bone.
- A hand seen by the face is put so its part nearest the nose is as far from the avatar's nose, in the avatar's face widths, as the person's is from theirs (`NearFace`, `AvatarFace`, `FacePlacement.NearFaceShare`, `FacePalm`, `Hold`; the user's decision, 2026-12-24: with builds that differ, the nearer part decides, and a place out of reach is reached for as far as the arm goes, never moving the body or the shoulders). An avatar's head is two to five times as wide for its shoulders as a person's (its head's part 0.8 to 2.1 shoulder widths, the person's ears 0.43 apart), so the body's shares put a hand on the cheek over the eye and one under the chin at the chest.
  - The part nearest the nose is the part on or next to the face's features. With hands over the mouth, the fingertips were on it and the palm's middle below the chin, and an avatar's hand is a third to four fifths of a person's for its face, so a palm put at the person's place left the fingers below the mouth (the user's report, 2026-12-25).
  - The person's part is the mean of the hand's joints, each weighted by how near it is to the nose (the weight falls by e for every 0.15 face widths further than the nearest joint), so it moves smoothly as another joint becomes the nearest. It is read across and up in the camera's image, where the joints, the nose, and the ears are found precisely, in face widths: the ears' distance in all three axes (so turning the head does not narrow it) times the image's scale, read from how far apart the ears and the shoulders are in the image and across and up in person space (`NearFace.ImagePerMeter`; not for a person side on). In person space the hand hangs on the body's wrist, 6–8 cm off the hand's own at the median, which moved a hand on the mouth down to the chin; the hand's own joints were 0.3 face widths off the image's.
  - How far the part is in front of the ears, and where it is on the hand (from the middle finger's base, in the person's palms, `NearFace.Reach`), come from the hand's joints in person space.
  - A hand whose wrist is more than 0.8 face widths from the body's in the image is moved onto the body's wrist, fully from 1.2 (`NearFace.OntoWrist`): within 0.6 on 95% of the frames with a hand by the face, and 2.8 apart where the hand tracker took the other hand for it, which read the part across the face for a few frames. Without the hand, or when the image's scale cannot be read, the part is the palm, along the forearm by 0.65 face widths.
  - The avatar's part is its middle finger's base moved as far, in its palms. Its face is the face's part (`AvatarBodyShape.Face`, 7.6), 0.85 (`AvatarFace.EarShare`) of its width, or of its height where that is less (hair that does not sway still widens it). The nose and the face's part turn with the head as the face's tracking turns it, the neck between as the rig turns it (`HeadPose.Neck`).
  - Fully within 1.2 face widths of the nose and down to 0.5 below it (the chin), not from 2.0 or from 0.8 below (the shoulders are 0.7 to 1.0 below; down to 1.0, hands at the neck of avatars with large heads went to the chest), eased; where the body's place also applies, the two are mixed by how much each applies, the face's winning when it applies fully. Whether the elbow is bent does not matter. Not with folded arms or hands on the hips; arms are read as folded only as far as neither hand is by the face (`ArmPlacement.Contacts`): hands over the mouth, the forearms pointing in and the wrists below the shoulders, were read as folded.
  - Nor as far as the part is nearer the person's shoulder than their face (`FacePlacement.ByShoulder`, with the shoulder nearer the part read as the part is, `NearFace.Shoulder`; the user's decision, 2026-12-27): the face is taken as a circle 0.5 face widths round a point 0.1 below the nose, reaching the ears and the chin, and the shoulder as 0.25 round its joint; fully by the body from 0.4 nearer the shoulder, eased; without the shoulders seen, as before. An avatar's face is two to five times as wide for its shoulders as a person's, so a heart held just above the shoulder, 1.1 to 1.7 face widths from the nose, put by the face went out past the avatar's shoulder, beside its arm at the collar. Hands at the jaw, the cheek, or the ear are nearer the face, and a heart beside the face at the mouth's height stays put by it.
  - The wrist is found so the part lands there after the reach turns the hand with the forearm (once, to 5 mm on the tests), or as tracked for hands together, which take their tracked turn back afterwards. Hands together then keep their middle and are as many of the avatar's palms apart as the person's are of theirs; both put by the face, their middle stays where the face put them, that far apart (`PairedByFace`): kept only no nearer than that (`NotNearer`), hands the face put farther apart stayed so, and in one recording 3% of the frames of a heart before the face had the fingertips over a palm apart (2% so). While a hand's fingers are not tracked, it follows its forearm and its part is the palm's middle, so the two parts are also kept at least 1.5 of the avatar's palms apart side by side (`PartsNotNearer`, `NearFace.HandSeen`): in a heart before the mouth the forearms point in, the palms were a centimeter apart, each hand ran into the other forearm, and the clearance (7.6) turned one arm forward until its hand was at the forehead; at one palm the hands still met the forearms on an avatar whose hands are small for its face.
  - Only the depth changes, along the camera's axis, so the part stays where the camera saw it: moved along the head's own front, a hand on the mouth of a head bent down went up to the eyes. Where that line passes through the face's part as the head faces (`Chord`), the part goes onto the face's front (next), a fifth of the palm's length off it, as far as the person's hand touches the face (`Touching`: fully up to 2.2 face widths in front of the ears, not from 3.0, and on a bent arm; hands on the mouth read 1.1–1.9 in front of the ears, the face being 0.75, and a hand reached toward the camera 2.2–2.5), eased in from the outline (fully 0.3 in, as 1 less the outline's squared share there). It is also pushed in front of the part as far as the person's part is in front of their ears (fully from 0.3 face widths); behind them, as hands held behind the head, it keeps the arms' depth. A part that would still be in the face's part is not put by the face as far as it is in (none from 0.3 of the part's depth in), and the arms and the clearance (7.6) take it out: one put by the face at the ears' depth went into the head and stayed there.
  - The face's front (`FaceFront`, measured with the body's parts, 7.6): on a grid of 16 by 16 cells across the face's part and a tenth of its half size past it each way, the front-most of the head's points that no swaying bone moves, from the head bone in the reference pose. An empty cell takes the mean of the filled cells around it where at least 3 of the 8 are filled, twice, so gaps between a mesh's points are closed but the grid does not grow past the head's outline; between cells it is read bilinearly. As the head is turned, the line along the camera's axis meets it after 4 steps, each reading the depth again where the last put it (`AvatarFace.FrontZ`); not with the head turned so far that its own depth changes less than 0.2 a meter along the line, nor outside the grid; there a hand is put on the part's front, and not moved by the step below. The face's part is an ellipsoid inside the box of most of the points, and the face is flatter: on the registered avatars its front lay 5–15 mm inside the skin across the middle of the face and 15–30 mm at its sides, so hands put on it sank into the face (the user's report, 2026-12-27).
  - After the fingertips meet and the hands take their tracked turn back, which took the part a third of the face's width off where it was put, each wrist is moved so the part is there again, as far as the hand is put by the face (`FacePlacement.Hold`, with the arms reaching as `ArmReach.WristsMoved`). The forearm and hand of a hand put there at least half are not kept out of the head (7.6). Hands that touch each other (as far as the hands touch or their fingertips meet, whichever is more) move alike, as far as they touch, by the middle of the held hands' moves (`FacePlacement.Together`), and no farther than both arms reach (`ArmReach.BothReach`): moved each on its own, the fingertips met before were half a palm apart again at the median, and the arm reaching across for a heart beside the face of an avatar with a large head for its arms went no farther while the other went on. They are kept out of the body as one too (7.6). On three of the user's recordings and eleven avatars (2026-12-26), of the frames where the person's fingertips meet before the face, 0–2% per recording had the avatar's over a palm apart before hands were put by the face, 9–12% after, and 0–2% with this (the median 0.03–0.08 palms); on the fourth, whose hearts form for a moment from hands not seen, a third both before and after.
  - Out of reach, the arm reaches straight toward it (`Reach`): an avatar whose head is wide for its arms puts the hand as near as it gets.
- Last, on the pose shown, after the arms are kept out of the body (7.6) and their speed is limited (7.8), each hand is moved toward the camera until none of its points is behind the face's front (above) by less than its thickness (`FacePlacement.InFront`): the wrist, the palm's middle, and the fingers' bases a fifth of the palm's length (`ArmPlacement.HandThicknessShare`), the fingertips as the fingers are shown a tenth (`FingerThicknessShare`, `FingerRetargeting.Tip`), and the forearm at half and three quarters of the way from the elbow its thickness, a point of the forearm moving less than the wrist as far as it is from the elbow. The part nearest the nose is put on the face (above), and the rest of a hand turned as tracked went into it, in hearts before the face and elsewhere (the user's report, 2026-12-27).
  - Only the depth changes, along the camera's axis, so the hand stays where the camera saw it. Any hand counts, put by the face or not, wherever the face's front is measured.
  - A point is brought out as far as it is in front of the head's middle, fully from 0.3 of the head's part's depth (`AheadShare`), not at the middle: a hand there is beside the head or behind it, as fingers round the ear, and bringing it out to the face's front would carry it off to the front by the head's depth.
  - Hands that touch each other (as for `FacePlacement.Together`) move as one, as far as they touch, by the larger move, within both arms' reach (`ArmReach.BothReach`); the arms reach as `ArmReach.WristsMoved`. Twice (`InFrontSteps`), as the elbow bends again as a wrist moves and the forearm moves less than the wrist.
  - Done where the hands are placed, before what placing adds is followed (7.11) and their speed limited, the hands followed over time trailed back into the face as they moved. On the pose shown nothing is followed or held, so no lag is added: the step reads only the frame's pose.
  - Out of reach, as on avatars with a large head for their arms, the hand stays as near as the arm reaches, inside the face. On those avatars a hand moving through the head is brought out and let go within a few frames, as its points pass the head's middle or the edge of the measured front, and jumps by up to 16 cm; telling it by the person's hand instead, or easing it out at the edge, left more hands in the faces of the other avatars and took away at most a tenth of those jumps ([decisions/avatar-motion.md](../decisions/avatar-motion.md)).
- Pure functions with no allocation; a few vectors and rotations per arm a frame.

Measurements: [decisions/avatar-motion.md](../decisions/avatar-motion.md) (7.6, 7.10).

### 7.11 Following What Is Added to the Tracked Arms (AddedTurnMotion)

Keeping the arms out of the body (7.6) and placing a hand near it (7.10) add a turn to the tracked arms, and what they add changes at once: a fold is recognised within a few frames, an arm sliding off a part is let go, the side an arm is moved to changes. Eased by a share of the way each frame, the added turn set off at full speed each time, and on the user's recording "1213" (2026-12-13) an arm moved up to 8 cm a frame more than it was tracked, and an unseen hand turned up to 68° a frame going from a fold to the hips. The user felt fast swings as motion "snapping in" (2026-12-11).

- Only what is added is followed over time; the tracked motion itself is shown at once. Each arm bone's added turn (shown = added × tracked) moves like a critically damped spring toward the new one (`AddedTurnMotion.Follow`, pure, solved exactly so any frame time is stable): it starts and stops moving smoothly, never overshoots, and ends exactly on the turn once within 0.01° and nearly still, so a still arm ends just clear.
- Speed, as the time to come about two thirds of the way: keeping out of the body 0.16 s (`ClearanceMotion.FollowSeconds`), placing the hands 0.16 s (`ArmMotion.PlacementFollowSeconds`; from 0.12 s once folded forearms were laid apart in depth, which lengthened the move into a fold). On the first frame, at once.
- An unseen hand's fingers going from a fold to the hips blend the two shapes by their shares instead of switching where they are equal (`ArmContact.Fingers`).
- Measured on the recordings with the sample MMD model (the probe of 7.10; [decisions/avatar-motion.md](../decisions/avatar-motion.md)): frames where the shown wrist moved more than 2 cm beyond the tracked one went from 39 / 102 (left / right) to 0 / 3 on "1213", from 7 / 20 to 0 / 1 on "1209", and from 18 / 19 to 12 / 9 on "1208"; the largest turn of an unseen hand in a frame from 68° to 18°. The arms take a little longer to be pushed out, so in folds the forearms come closer (forearms within 2 cm of each other's axis on "1208": 64 → 278 frames, mostly a hand tucked under the other arm, which looked as before in renders).
- Nothing is allocated per frame: six turns and velocities per follower.

### 7.12 The Automatic Motion (AutoMotion)

Without tracking, the avatar moves by motions the user added (user's decision, 2026-12-19; mainly for the desktop mascot). What moves the avatar is an app-wide setting: "Tracking" or "Automatic" (`AvatarSettings.Motion`, chapter 10).

- History: first a made-up observation was passed in place of tracking to move the upper body, then full-body clips drawn pose by pose were played. Both looked mechanical, with little prospect of improving (user's check, 2026-12-19). The hand-drawn motion and the standing movement added on top were dropped; imported motions move the avatar. Later, as few free motions can be imported and with none the avatar stood still, the app's own standing idle (`StandingIdle`) was added (user's decision, 2026-12-20). The standing movement of tracking (7.9's weight shift) had worked well, so it is made the same way, as a function of the time alone. Larger movements such as squats and waves look better from a person's movement, so they are to be made from movements recorded with the diagnostics recorder (to come).
- A motion is baked once, when it is read, into a format-independent form (`HumanMotion`) at 30 frames a second. A pose (`HumanPose`) holds the whole body's place and facing (MMD's "全ての親"), the hips' offset, each bone's rotation (from the reference pose (T pose, 7.1), in the motion root's space), each ankle's target and foot rotation, how much each leg reaches for its target (1 reaches, 0 takes its bones' rotations), and the face's shapes (the same `FaceShape`s as a tracked face). Playing only blends two neighboring poses.
- Reading VMD (`VmdMotionReader`, `Avatar.Mmd`):
  - The file is parsed by Unity MMD Tools' `VMDReader`, whose types stay in this class (CLAUDE.md 3.5). Before that, every section's count is checked against the file's length (`SafeLength`): a file whose bone or morph keys do not fit is refused, and an optional section after them (camera, light, shadow, show/IK) that does not fit is cut off with all after it, so a forged count cannot make it allocate a large array.
  - `VMDReader` makes a ScriptableObject, so parsing runs on the main thread and the object is destroyed at once. Baking is a pure function and runs on a worker thread (`IMotionFormat.Parse`).
  - MMD's space becomes Unity's as Unity MMD Tools reads models: places (−x, y, −z) × 0.08 m, rotations (−x, y, −z, w). The model faces +Z, and MMD's "left" is the avatar's left.
  - Bone names are decoded by the Shift_JIS decoder inside Unity MMD Tools, full-width letters and digits made half-width, and compared with a table of exact names (`MmdBoneNames`). Helper bones such as "腕捩", "手捩", "肩P", "腰", and "グルーブ" are read to follow the hierarchy. Unknown bones are not used.
  - Between keys, places per axis and rotations follow the later key's curve, as in MMD (a cubic Bezier, solved for x by 16 halvings). Morphs are linear. Baking looks for each bone's next key from where the previous frame found it.
  - Rotations are turned into the root's space down MMD's usual hierarchy (センター → グルーブ → 腰 → 上半身 …, 上半身3 → 肩P → 肩 → 腕 → 腕捩 → ひじ → 手捩 → 手首 → fingers, 腰 → 下半身 → 足 → ひざ → 足首, 足IK親 → 足IK). MMD's usual models stand with their arms down at an angle (an A pose), so the arms, hands, and fingers get that angle (37°) of lowering applied after their rotation, giving rotations from the T pose (the render probe showed an arm raised by 37° level).
  - The hips' offset adds the places of センター, グルーブ, and 腰 with their parents' rotations. An ankle's target is the place of "足IK親" and "足ＩＫ"; the foot takes 足ＩＫ's rotation. Where a show/IK key turns a leg IK off, that leg takes its bones' rotations.
  - Face: まばたき, ウィンク (left eye), ウィンク右, 笑い (a smile with the eyes closed), なごみ, じと目, びっくり, あ・い・う・え・お, にやり, にっこり, 口角上げ, にこり, 怒り, and 困る map to tracked face shapes (`MmdMorphNames`). Unknown names are not used. A motion with none of them has no face.
  - Motions up to 20 minutes are read; longer ones are refused.
- Reading VRM animations (VRMA; `VrmaMotionReader`, `Avatar.Vrm`; 2026-12-20, user's decision):
  - A VRMA is a glTF binary with the VRMC_vrm_animation extension. It is untrusted input, so the container (GLB) and the accessors are read here, from managed arrays with their bounds checked. Only UniVRM's JSON reading (`UniGLTF.GltfDeserializer` and the extension's types) is used, and its types stay in `Avatar.Vrm`. Only float accessors are read; sparse accessors, loops in the node tree, and nodes with two parents are refused. Up to 4096 nodes.
  - glTF's space becomes Unity's by turning X around, as UniVRM does: places (−x, y, z), rotations (x, −y, −z, w). VRM faces +Z, and glTF's +X is the avatar's left.
  - A bone's rotation at each time is its rotation down the node tree times the inverse of its rest (T pose) rotation. The thumb's VRM metacarpal is Unity's proximal, as UniVRM maps it. A bone the VRMA does not name keeps its rest pose under its parent, as when UniVRM plays it (it takes the rotation of the nearest named bone above it); the eyes and jaw are the face's and are left out.
  - The hips' offset is their movement from their rest. The legs take their bones' rotations (no ankle targets). The motion knows its hips' height, so places scale by the avatar's hips over it (`HumanMotion.HipsHeight`).
  - Between keys, glTF's interpolation (LINEAR, STEP, CUBICSPLINE); LINEAR rotations are spherical.
  - Face: the preset expressions (happy, angry, sad, relaxed, surprised, aa, ih, ou, ee, oh, blink, blinkLeft, blinkRight) take their node's X place in glTF as the weight and map to tracked face shapes (`VrmaConversion.Shapes`). Custom expressions and the gaze are not used.
  - Motions up to 20 minutes.
- Reading a unitypackage's humanoid animations (`UnityPackageMotions`, `Avatar.Vrchat`; 2026-12-20, user's decision, as for Unity-chan's): motions are converted once, when added, and kept as VRM animations, so playing them needs no FBX reading.
  - Only FBX files whose `.meta` sets them up as a Unity Humanoid (`animationType: 3` with a bone mapping) are read, up to 64 MB each; loose FBX files are not taken (user's decision). The animation is read by the model plugin's animation API (VRChat avatar import detailed design 6.5), with the `.meta`'s scale, as Unity's importer reads it.
  - The clips are the `.meta`'s `clipAnimations` (name, take, first and last frame at the file's frame rate); a file with none gives a clip per take, named after the file. Clips shorter than 1 s are poses (such as a pack of two-frame poses) and are left out (user's decision); longer than 20 minutes are refused. At most 50 motions from one package.
  - The bones are the `.meta`'s Humanoid mapping, by the names Unity gives the nodes; the eyes and jaw are the face's and are left out. The reference pose is the `.meta`'s skeleton (the T pose Unity's Avatar was made from), node by node, placed along the file's node tree: older packages leave the skeleton's parent names empty. A node the skeleton does not name keeps the file's rest.
  - Each frame (30 a second from the clip's first frame), the nodes are sampled and turned into the model root's space; a bone's rotation is its rotation there times the inverse of its reference rotation, and the hips' place is theirs. The reference places of the bones are the rest of the VRM animation (`MotionTracks`), which `VrmaMotionWriter` (`IMotionWriter`, `Avatar.Vrm`) writes as glTF: each node's rest place relative to its parent and no rest turn, its rotation from the parent's, and the hips' translation. Reading it back with `VrmaMotionReader` gives the same rotations.
  - Unity-chan's package (v1.4.0) gives 21 motions (waiting, jumping, walking, winning, and others); its two-frame poses and its 0.83 s running clips are left out. The render probe showed them on a VRM sample as in the package (2026-12-20). The package's license PDFs are shown as its terms; Unity-chan's license is the user's to check.
- Playing (`MotionPlayer`):
  - The motion's bones are set over what `AvatarController` set: the whole body's facing times the pose's rotation. Bones the avatar lacks are skipped. A bone the motion does not move keeps the turn the controller gave it from its parent (read back from the rig, `IAvatarRig.TryGetRotation`), so it goes along with the parent the motion moves: the fingers with the hands the idle turns, an upper chest a motion lacks with its chest. Until 2026-12-22 such bones kept the controller's rotation in the root's space, off the palm the motion turned. Bones nobody sets (the eyes, the toes) are left to the model. Parents are the nearest bones the model has (`AvatarBones.ParentCandidates`).
  - The arms are kept out of the head and torso, and the forearms and hands out of the hips and what hangs from them, as tracked arms are (`ArmClearance`, 7.6), in the hips' space: the clearance knows the body at rest about the hips, while a motion bends and turns the whole body. The added turn is followed over time (`ClearanceMotion`). The fingers and other bones below a turned limb go along with it. Motions are made on other bodies, so on a model with a fuller chest, a big head, or puffy sleeves their arms went through it (the user's remark on the sheep avatar's MMD model, 2026-12-22). Drawn with the render probe on that model before and after: in the VRoid set's seventh motion, forearms sunk into the chest at 6 s and 8 s come in front of it.
  - Places are scaled by the avatar's height over the motion's (MMD's usual model, 1.6 m). When the motion knows its hips' height (VRMA), by the hips' heights instead, so the feet stay on the floor for an avatar of other proportions. The hips go to "the body's place + its facing × (the rest hips + the offset)". Movement plays as it is (user's decision, 2026-12-19) and may leave the desktop mascot's window.
  - Where a leg reaches, the ankle is put on its target with the knee bent toward the foot's front (`LegReach`); a target out of reach is reached toward with the leg straight. The foot takes 足ＩＫ's rotation. Each bone faces square to the knee's hinge rather than toward the foot's front, so a thigh raised level, as the hips sink toward the ankles, does not flip over about itself: in two of Unity-chan's motions (DAMAGED01, SLIDE00) the thigh turned 180° in a frame while the idle's reach blended out (2026-12-23; 96° and 67° a frame at the bone, 21° and 14° after). Where neither bone points past the foot's front the turn is as before (compared with the earlier solve on 200,000 random legs: the same to within 0.0001°).
  - The face is written as a tracked face (`MotionFace`), which `AvatarController` turns into the model's expressions as for tracking, so every kind of face model shows it. A motion without a face keeps a soft smile with the mouth closed (the corners only) and, once in each span of 6 s, at a time and for a length of its own in each span, shows a little moment (`FaceBeat`): a full smile with raised cheeks and the mouth a little open (1.5 to 2.5 s), a wink with a smile (one eye, 0.7 to 1.0 s), brows raised a little with a small round mouth, as in "oh?" (1.4 to 2.2 s), pursed lips (1.2 to 1.8 s), an open smile with the eyes open, as in "wow" (1.2 to 2.0 s), or nothing beyond the soft smile, chosen 20%, 15%, 15%, 10%, 15%, and 25% of the time (`MotionFace.BeatAt`, `Choose`, `WriteBeat`). Each comes and goes smoothly over 0.25 s (a wink 0.12 s). From the user's remark that the face could be cuter without holding to the smile preset (2026-12-21); before, it only smiled fully once in each span of 8 s. The automatic motion's face is made up, so it does not use the user's face tuning, and its whole-face smile (Happy) comes all the way, from raised cheeks only, never from the mouth's corners (`ExpressionMapping.Motion`). Tracking stops a smile at 80%, which on models whose whole-face smile closes the eyes looked half-lidded (user's remark, 2026-12-20); many models close their eyes in a whole-face smile, so one held part way left the lids half down and looked sleepy (user's remark, 2026-12-20). A face moved part by part has no smiling eyes, so the full smile opens the mouth a little to tell it from the soft one. It blinks once in each span of 3.6 s, at a time of its own in each span. A blink closes quickly (0.07 s), stays shut a moment (0.03 s), and opens more slowly (0.15 s), as a person's does, and does not come during a full smile or a wink. The soft smile, the wink, "oh?", the full smile, and "wow" were drawn on the sample model (a face moved part by part) to check them (2026-12-22). The eyes look back toward the viewer as the head turns (against the head's turn, fully up to 35°, no longer at 60°).
- Standing idle (`StandingIdle`, pure functions): the weight rests on one foot and moves to the other now and then (the hips move 3.5 cm sideways, rise 4° and turn 3° on the standing side, and drop 1.2 cm so the free knee bends; the times of the moves are 7.9's `IdlePose.Weight`), the torso leans against the hips' tilt so the head stays over the feet, drifts slowly, and breathes. The head looks somewhere new about every 3.5 s (up to 16° sideways, 6° up or down, 6° tilt, turning over 0.8 s; a third of the time back to the front), and the arms hang a little in front from the shoulders with soft elbows, swaying a little behind the body's drift. The feet stay where they rest and the legs reach for them; the fingers keep their rest; the face is as for a motion without one. As it depends on the time alone, idles played one after another join without a seam. Its poses are made as it plays rather than baked (`HumanMotion.Live`).
- The app's built-in motions (`BuiltInMotions`): the motions that come with the app are added to the library once after startup, from `built-in-motions.json` in `StreamingAssets/Motions/BuiltIn` (ID, file, and name per language). As with the built-in BGM and sound effects (BGM and SE detailed design 6.3), each becomes an ordinary registration the user can rename, turn off, and delete; one deleted does not come back (the IDs added are kept in the Data Root's `Motions/built-in-motions.json`). It is named in the system's language. They are the app's own, made by its developer from their own movements, so no terms are checked. The first is "Wave" (both hands raised in front of the chest, waving widely without a pause, fingers straight, about 5.5 s).
- How the built-in motions are made: larger movements such as squats and waves looked mechanical when drawn by hand, so the developer records their own movement with the diagnostics recorder (tracking detailed design 12) and makes them from it (user's decision, 2026-12-20). `tools/unity/bake-motion.ps1` replays a stretch of a recording through the app's processing on the sample model and writes the rotations the avatar takes, 30 a second (the explicit PlayMode test `RecordingMotionBake`), and `tools/motion/bake_vrma.py` turns them into a VRM animation (reading the JSON on standard input and writing on standard output, so it opens no files by the paths it is given). Only the upper body is kept; the legs stand still under the hips, as the camera did not see them. The hips are held still so the standing idle's movement is not baked in. `-ReturnSeconds` eases back to the first pose at the end. `-ArmForward` leans the raised upper arms further toward the front, the forearms and hands keeping their own turn (the recorded arms stayed close to the body). `-Pieces` makes the motion of stretches of the recording one after another, each repeated as many times as asked; where one does not go on from the one before, the movement going on from there fades into it over 0.2 s (holding the last pose there made the hands stop a moment). A repeated stretch is closed into a loop: the gap between where the recording goes on from its end and where it began is spread evenly over the stretch, so its end leads straight back into its start with no join to blend (blending the gap at one place bent the swing there, which the user found unnatural). A frame where the hands barely move amid a fast movement, a pose taken twice where a camera frame came late, is put halfway between its neighbours. `-Speed` plays the movement faster, the return keeping its length. `-StraightFingers` turns every finger as its hand, so each stays straight as in the reference pose (the steps are tested in `tools/motion/test_bake_vrma.py`). "Wave" is made from recording 20261220-054359 (baked from 1.3 s): the hands rising (1.3–2.1 s), the wide swings from 3.73 s, then about three swings (4.07–5.27 s) four times, with the arms 30° further forward, 1.25 times as fast, fingers straight, and 0.8 s of return. The hands rise, then wave widely (about 75–85° at the wrists) without stopping (user's checks, 2026-12-20: arms further forward, no stop and restart, waving harder and longer, a little faster, fingers straight, the first few swings kept going, no moment's stop, natural where the repeats meet). The stretch from 2.1 to 3.0 s only wiggled 15–20°, the swings until 3.7 s held still at their ends for up to 0.2 s, and the later swings grew uneven. The swings repeated have a gap of 9.3° at most across the upper body, 0.23° a frame when spread; where the repeats meet, the movement bends no more sharply from one frame to the next than while waving (the hands 11–13° there, up to 18–20° within a swing). After the hands rise, the hands never move under 5° a frame for two frames running; only the single frame where a swing turns back is slower.
- Order (`MotionShuffle`): switching to Automatic starts with the standing idle. After the idle, a random motion among those in use plays to its end, then the idle again (8 to 16 s, `AutoMotion.IdleSeconds`); motions never play back to back. With no motion in use, or none read yet, the idle goes on. Not the same motion twice in a row when there are others. The next one is read while one plays (reading the file and baking on worker threads). It blends from the last pose of the previous one over 0.8 s (0.5 s until 2026-12-20). Each bone blends its turn from its parent, carried by its parent's blended turn, so a limb moves as a whole, and keeps going the way round it went the frame before (`HumanPose.Blend`, given the pose shown last). Blending each bone's turn in the root's space on its own took the shorter way round for each, and a hand that the two motions held about half a turn apart (the arms down in one and raised in the other) flipped over in a frame: up to 178° in a frame in the registered motions on the sheep avatar and the rabbit avatar (the user's remark, 2026-12-23). Blended from the parent, "Wave" still turned its hand 131° in a frame where the shorter way changed sides during the blend; going on the same way round, 18°. A motion starts where the body stands: it is played shifted across the floor by the difference between where the last pose stood and where the motion begins, and keeps that shift while it plays; the idle eases the shift away over 3 s after its blend (`MotionShuffle.ReturnSeconds`). Motions are made standing anywhere (Unity-chan's stand 4 to 6 cm to the side and forward of their rest, and some end 20 cm away), and moving there within the blend looked like a lurch (user's check with a screen recording, 2026-12-20). The last pose is put in the next motion's scale before blending, so motions of other scales blend in the avatar's meters (`MotionPlayer.ScaleOf`). With Unity-chan's clips on a sample's proportions, the switches move the body at most 0.17 cm and the arm 1.8° a frame; faster movement is the motions' own. Legs that reach for their ankles (the idle, VMD) and legs that take their bones' rotations (VRMA, unitypackages) blend too: the reach blends from 0 to 1, the ankle targets come only from the motion that reaches and the leg bones only from the one that turns them (`HumanPose.Share`), and the leg turns between its bones' rotations and the reach by that much (`MotionPlayer`). As the reach blends out, the leg reaches over from the reaching motion's ankle to where the turned bones put it, by the reach (`MotionPlayer.ReachTarget`): a leg reaching on for the idle's ankle while the next motion took the hips away bent the other way, and in "SLIDE00" avatar A's lower leg turned 72° in a frame, 58° more than the motion turns it, and 5° more reaching over (2026-12-23). Until 2026-12-21 the leg switched from one to the other half way through the blend, in one frame, and the legs jumped (user's check with a screen recording). A bone only one of the two motions moves (the fingers, which the idle leaves to the controller and a unitypackage motion turns; an upper chest one motion lacks) is held at that motion's pose on both sides of the blend (`MotionShuffle.HoldOwnBones`) and handed over between that pose and where the controller and its parent put it by the blend's share (`MotionShuffle.Leaving`, `Share`, `MotionPlayer.MotionShare`). Until 2026-12-22 such a bone jumped at the switch, as the motion that played set it or not (the user's check: the arms and palms). A motion that cannot be read is logged and not chosen again. With only one, the motion already read plays again. A change to the list (a motion turned off or deleted) applies from the next choice. Switching to Automatic starts over with a new choice.
- `AutoMotion` puts the library, the format, and the order together; each frame of `AvatarService` it takes the pose, drives `AvatarController` with the face, and sets the bones through `MotionPlayer`. The list is read again on the main thread after `Changed`. Nothing is allocated per frame, apart from reading a motion.
- While Automatic, the camera and tracking stop (user's decision). Avatar and Tracking do not know each other; the app's composition (`AvatarMotionLink`) stops tracking when Automatic is chosen and starts it when Tracking comes back. Turning "Track" on goes back to tracking (operation symmetry).

---

## 8. State / Lifecycle

### 8.1 AvatarService

- An optional application service, started after Logging, Video, and Stage (not created without Video and Stage). Without Tracking, the avatar is shown in the reference pose.
- At startup it builds the list and starts loading the avatar in use from `avatar-settings.json`. Startup goes on without waiting for the load (not blocking the main thread for long, chapter 9). If the avatar in use is no longer registered, no avatar is in use.
- At shutdown it destroys the avatar's GameObjects, textures, meshes, and materials (using the disposal of UniVRM's `RuntimeGltfInstance`).

### 8.2 Loading

1. `Loading`. `VrmAvatarLoader` reads the file and builds it with UniVRM.
2. Check the rig and expressions. If a required bone (Hips, Spine, Head, left and right upper arms, forearms, hands) is missing, `Error` (`MissingBones`). These are the upper-body bones VRM 1.0 requires. Chest, Upper Chest, and Neck are optional in VRM 1.0, so when one is missing its rotation goes to the nearest bone. While the model is in the reference pose, its body shape (`AvatarBodyShape`, 7.6) is measured.
3. Set the layer to `Avatar` and place it at the spawn point (6.5).
4. `Ready`. Destroy the old avatar, if any.

- If another avatar is chosen while one is loading, the earlier load is canceled. When a swap fails, the old avatar stays `Ready` and `Problem` says what failed.

### 8.3 Per-frame Application

- Before the Avatar Camera renders, in this order (equivalent of `LateUpdate`, after `IFrameLoop`):
  1. Read `ITrackingSource.Current`. Tracking registers with the per-frame work (`IFrameLoop`) before Avatar, so it reads the observation updated in the same frame.
  2. `AvatarController`: the face (`FaceMotion`: interpolation between observations, handling a lost face, `ExpressionMapping`) and the neck and head turn. The upper body (`BodyMotion`: interpolation, returning lost parts, `PoseRetargeting`) is set on the bones, and the neck turns from the top of the torso toward the head (step 5). Before they are set on the bones, the arms and hands are placed and kept out of the head and torso over time (`ArmMotion`, 7.5–7.11, with `ArmClearance`, 7.6), which `AvatarController` updates after the body and the hands; it then sets what `ArmMotion` shows.
  3. `ExpressionController`: expressions and gaze.
  4. Call UniVRM's processing (applying the control rig, expressions, LookAt, SpringBone) explicitly once. UniVRM's automatic update is turned off and the order is decided here (so SpringBone runs after the pose).
- Nothing is allocated per frame. The bone rotation and expression value arrays are reused.

### 8.4 When Tracking Is Lost

| Status | Handling |
|---|---|
| `Tracked` | Apply the observation |
| `LowConfidence` | Blend between the previous value and the observation by confidence |
| `Lost` (within 0.5 s) | Keep the last value |
| `Lost` (over 0.5 s) | Return over 1 s to the reference pose (arms down, hands lightly closed, no expression) |
| On return | Move toward the observation over 0.2 s |
| `Disabled`, `NotSupported` | Reference pose |

- For the face it was built as follows (step 4, `FaceMotion`): the time since the face was lost counts from the last usable observation. A presence (0 to 1) moves to 1 over 0.2 s while the face is found, and to 0 over 1 s once it has been lost for 0.5 s; the face is blended with a neutral face (no expression, eyes ahead, head straight) by it. For `LowConfidence`, a new observation is moved toward from the previous one only as far as its confidence. Without tracking, or while it is stopped, the face is neutral.

---

## 9. Threading / async

- Building the avatar (GameObjects, meshes, textures) uses Unity APIs and happens on the main thread. Reading the file and parsing glTF use UniVRM's asynchronous loading (`Vrm10.LoadBytesAsync` and so on, splitting the work over several frames with `IAwaitCaller`), so no single frame is blocked for long. The loading time and the longest frame are recorded.
- Copying, hashing, and writing the thumbnail happen on another thread.
- Pose and expression application happens on the main thread once per frame.

---

## 10. Settings

```csharp
public sealed class AvatarSettings
{
    public string CurrentAvatarId { get; set; }   // No avatar is shown when null
    public FaceTuning Face { get; set; }          // Face tuning (7.4): sensitivity per part and whether winks are allowed; the user's
    public FingerTuning Fingers { get; set; }     // How strongly the fingers bend (7.5); the user's too; older files read the defaults
    public AvatarMotion Motion { get; set; }      // What moves the avatar (7.12): tracking or the automatic motion; older files read tracking
}
```

- Saved to `avatar-settings.json` in the project's folder (`Projects/<ProjectId>/`, `ConfigFileStore`; project data detailed design 6). Until the refactoring after step 7 it was in the settings folder; the first project took a copy of it (project data detailed design 8).
- Per-avatar settings are in `avatar-profile.json` (6.3).
- An older file without `Face` reads as the default tuning (a field was only added, so the version stays).
- Mirroring is a Tracking setting (6.6).

---

## 11. Logging and Diagnostics

- Registration, loading, swapping, and failures are logged at Information with the avatar id, format, version, and loading time. Finger bones and expressions the model lacks are logged at Information, since they describe the model and are not a fault (system design 7.13). Full file paths are not logged (they contain the user name); only file names are.
- Performance metrics:

| Metric | Kind | Content |
|---|---|---|
| `Avatar/Load` | Timer | Loading time |
| `Avatar/LoadLongestFrame` | Timer | The longest frame while loading |
| `Avatar/Apply` | Timer | Per-frame pose and expression application time |
| `Avatar/ShakeFingers`, `ShakeWrists`, `ShakeElbows`, `ShakeFeet`, `ShakeHead` | Gauge (mm) | How much each part of the avatar shook over the last second, set about once a second (below) |

- How much the avatar shakes (`ShakeMeter`, `AvatarShake`, `IAvatarService.Shake`, 2026-12-18): the user found the avatar shaking where the person held still and asked for a measure of it. After the model is applied each frame, the positions of the ends of the thumbs, index, and middle fingers, the wrists, the elbows, the feet, and the head are recorded in the root's space, from the bones as shown (`IAvatarBoneTransforms`; on VRM the control rig's), so what the model adds by itself, such as secondary motion and its own constraints, counts too. About once a second each point's shake is the RMS of its distance from the least-squares quadratic through it over 0.125 s either side (`HalfSpan`, `Smooth`), over the last second (`Span`), counting only the samples where the point moved under 0.1 m a second over that quarter of a second (`StillSpeed`); a part is the most of its points, in millimeters, NaN when not measured (no such bone, under 8 such samples). Moving, speeding up, and slowing down smoothly fit the quadratic, so the back and forth is what is counted: a finger in a still heart went back and forth every 0.1–0.2 s. An average in place of the quadratic counted a hand drifting slowly in a heart as shake (a thumb 0.5 mm on avatar G's model where it moved smoothly). Faster samples are left out, as large movements still leave some: on "1215" the fingertips read 3.2–4.4 mm over the whole recording counting every frame, 0.35–0.68 mm counting only under 0.1 m a second, and 0.28–0.50 mm in a heart held still, every frame of which counted (before the fingers were steadied, 7.5). The value says how much the avatar shakes while the person holds still, not how it moves. Each part goes to its gauge (above); the most of them is on the setup screen's tracking load line (UI `setup.md` 4). Pure computation over preallocated buffers; a frame copies 13 positions.

- Problems shown to the user (`AvatarProblem`): `NotVrm` (this is not a VRM file), `TooLarge`, `MissingBones` (this model cannot be used because its humanoid bones are incomplete), `LoadFailed` (the avatar could not be loaded), `AlreadyImported`, `StorageFailed` (could not save; check free space at the save location).

---

## 12. Error Handling and Recovery

| Event | Handling |
|---|---|
| Registration fails midway | Delete the temporary folder; the list does not change |
| The avatar in use cannot be loaded (at startup) | `Error`. Continue without an avatar; another avatar can be chosen |
| Loading for a swap fails | Keep the old avatar |
| Missing bones | Unusable if a required bone (8.2) is missing. For optional bones such as fingers, only that bone's application stops |
| Missing expressions | Only that expression's application stops |
| No Tracking, or it is stopped | Show the reference pose |
| UniVRM exceptions | Caught in the loader and turned into `LoadFailed`. The application keeps running |

---

## 13. Security and Privacy

- Model files are untrusted input brought in from outside. The extension, size limit, and format magic are checked before parsing. Parsing is done by UniVRM; there is no mechanism to run scripts contained in a model.
- Parsing exceptions are caught in the loader, and objects created midway are destroyed.
- Registered models stay only in the user's Data Root and are not sent anywhere.
- The model license (6.4) is shown to the user. The user judges the conditions.
- Only `https` license URLs are opened, and only by the user's action.
- Motion files (VMD, VRMA, zip) are untrusted input too (6.9, 7.12). Sizes, counts, and lengths have limits, and counts are checked against the file's length before parsing. A VRMA's binary part is read here with its bounds checked. A zip is not extracted; only its motion files are read, counting their sizes while reading. A unitypackage is extracted as for avatars (VRChat avatar import detailed design 13) into a folder deleted after reading; of its contents only humanoid FBX files and their `.meta` are read, by the plugin with a memory limit, and nothing in it is executed. Motions stay only in the user's Data Root and are not sent anywhere.

---

## 14. Testing Strategy

| Kind | Target |
|---|---|
| EditMode | `PoseRetargeting`: from synthetic observations of known poses (arms sideways, down, forward, the elbow bent forward or up, a tilted torso), the bone rotations are as expected. Mirroring, the torso's limits, how shoulders rise, unseen arms. `BodyMotion`: a lost arm holds, then hangs, and comes back; a hidden wrist keeps the forearm's bend. Turning the palm comes in step 6 |
| EditMode (Explicit) | `AvatarRecordingTests`: on the developer's recordings (outside the repository), no rotation is not a number; how often the arms move, how bone lengths vary, and jumps go to the log |
| EditMode | Interpolation (7.3), returning when lost (8.4), blending for `LowConfidence` |
| EditMode | `ExpressionMapping`: response curves, keeping eyes together, distributing mouth shapes, overlap with emotion expressions |
| EditMode | `AvatarImporter`: checking extension, size, and magic; cleaning up the temporary folder; detecting the same hash; reading and writing the profile (keeping unknown fields) |
| EditMode | `AvatarController` driven by fake `IAvatarRig` and `IAvatarExpressions` |
| PlayMode | Loading a real VRM: bones and expressions are present, and destroying leaves nothing behind. Uses a small test model that can be committed, if one exists; otherwise the sample from the user (outside the repository) with `[Explicit]` |
| Hardware | Camera, MediaPipe, and avatar connected and checked visually (demo branch) |
| Performance | Loading time and the longest frame; per-frame application time |

Tests for following what is added to the arms (2026-12-13): `AddedTurnMotionTests` (EditMode: a new turn starts slowly, two thirds of the way after its time however the frames fall, no overshoot and ending exactly on the turn, a turn reversed midway slows instead of leaping back, the tracked motion shown at once), `ArmContactTests.AnUnseenHand_GoingFromAFoldToTheHips_BlendsItsFingers_WithoutSwitching`.

Tests for how fast the arms turn (2026-10-24): `SteadyMotionTests` (EditMode: a turn within the limits is taken whole; where a bone points and its twist are each held to their limits; the torso is not held), `VrmRecordingTests.Body_OnTheRecordings_MovesSteadily` (Explicit: on the developer's recordings, each bone's largest turn in a frame, how often past 15°, the shake, and the worst moments with tracking's turn alone).

Tests for the fingers (2026-10-24): `FingerTests` (EditMode: an open hand is straight; a fist bends each joint within its limit and folds the thumb; the spread is from the palm's line toward the thumb on either hand and within its limit, points the model's fingers where the person's do however they rest, and is read in the image as far as the palm faces the camera; a hand not seen is not measured; the fingers bend into the palm and the thumb across it on either hand, a tucked thumb lying on the palm without going out in front of it or back toward the wrist, joints carrying their parent's turn and turning with the hand; a lost hand holds its fingers, then closes them loosely; a finger's tip is past its last joint on the bones as turned; fingertips meet when the nearer of the index and middle pairs is near; the person's thumb from their index tip is across and up in palms, reflected in a mirror, in the tracked positions or in the image; a thumb's target is along that line where the thumb ends, not much nearer or further than the person's, and never jumps; both thumbs reach the place they meet at, away from the index fingertips, and it never jumps; the fingertips meet where only the image has them together; a finger bends to meet within its limit, and gradually; a thumb meets within its limit of the person's place; the base's share of the bends is read in the image on either side and not while straight, keeps the total and the end joints, and counts only for touching hands seen from their side; an aimed thumb's tip, its joints bent, points at the target; a thumb's curl is as seen in the image, reflected in a mirror, unused while it is straight or the hands are apart, and its joints bend that way however the hand is turned), `VrmLoaderTests.Fingers_CloseTheModelsOwnHand` (PlayMode, Explicit: a fist turns the model's own index finger into its palm), and `VrmRecordingTests.Body_OnTheRecordings_MovesSteadily`, which also measures the fingers.

Tests for the hands and the forearms' twist (2026-10-24): `HandRetargetingTests` (EditMode: a palm down is the reference pose; a palm turned up turns the hand as far as the forearm's reach, a quarter, the forearm's bone half of that, and not the shoulder; on a bent arm a twist past the reach is left out; a palm nearly over is read on the supination side; a palm turning on past the wrap keeps its way round, the forearm's part folding back without a jump, and turns the hand a little each frame; bending the wrist up or down leaves the reading of the twist; how much is seen blends with following the forearm; in a mirror the other hand is used, reflected; a lost hand holds, then follows the forearm, and comes back; a hand bent past 100° from its forearm is held at the limit, and one bent back along it follows the forearm; touching hands lean so their fingertips meet in depth; touching fingertips are brought together, each wrist half the way, at most so far; a hand turns for its thumb the way the person's is, at most so far; the turn is held within a band and changes at a limited rate; `AvatarController` sets the hand and forearm). `ArmClearanceTests`: turning the forearm at the elbow turns the hand too. `VrmLoaderTests.Body_PointsTheModelsOwnArms_AndAppliesWithinItsBudget`: a palm turned up turns the back of the model's hand down. `AvatarRecordingTests.TheElbow_OnEachRecording_BendsWhereAnArmCan` (Explicit) measures the elbow's bend plane and the palm's twist on the recordings.

Tests for keeping the arms out of the head and torso (2026-10-24): `ArmClearanceTests` (EditMode: a forearm across the face turns in depth at the elbow, forward when in front and back when behind; an upper arm toward the head turns back at the shoulder; folded arms come forward; an elbow in the chest comes forward at the shoulder; each keeping the direction seen from the camera; the side kept until the forearm is clearly on the other; the added turn easing in and out; arms clear of the body, or no shape, stay as they are; a shoulder inside the head is not turned; the ellipsoid moves with the head; `AvatarController` sets the pose it shows on the bones; the head's and torso's shapes are measured from mesh points, leaving out hair below the neck), `VrmLoaderTests.Body_KeepsTheArmsOutOfTheHeadAndTorso` (the shape measured on three real models; a forearm across the face kept out of the head on the model's own bones; resting arms not moved; folded arms kept out of the chest), `VrmRecordingTests.Body_OnTheRecordings_ClearanceMovesTheArmsSmoothly` (on the developer's recordings: how often and how far the arms are turned, how much shows on the image, what stays inside, and the jumps added).

Tests for the arms against each other and the hips, and placing the hands (2026-12-08): `ArmClearanceTests` (EditMode: crossed forearms pass one in front of the other, looking the same from the camera; the arm in front comes forward at the shoulder with its forearm still across; the hand behind tucks under the arm in front; clasped hands are not pushed apart; a hand hanging into a wide skirt goes out sideways at the elbow, not in depth; a hand sinking into the front of the skirt comes forward; the way out is kept until another side is clearly nearer; the hips and thighs are measured in bands that stack, widening with the skirt), `ArmPlacementTests` (EditMode: folded arms put the hand at the same shares of the avatar's body; folded forearms lie in front of the chest, the one in front further, and it stays in front over a small difference while folding and, folded fully, until the arms unfold; hands close together are as many of the avatar's palms apart and forearms forward as the person's, never moved back; an arm away from the body, not tracked, or hanging straight stays as it is; the nearness eases in from 15 to 5 cm; the reach keeps the bones' lengths and bends toward the hint; moving the wrists reaches the arms there with the elbows bent as they were and the hands keeping their turn; the palm is from the hand to the middle finger's base), `ArmContactTests` (EditMode: a forearm across the chest is folded, an elbow out with the wrist at the waist is on the hips, an arm hanging or reaching out is neither; a folded unseen hand holds the arm; a hand on the hips, seen or not, turns its palm to the body with the fingers straight, keeping the tracked fingers' direction but not up; a folded seen hand keeps its tracking and fingers), `VrmLoaderTests.Body_KeepsTheArmsOutOfTheHeadAndTorso` (logs the hips' bands of the three models).

Tests for hands that touch each other (2026-12-26): `FacePlacementTests` (EditMode: touching hands are held by the face as one, as far as they touch), `ArmPlacementTests` (EditMode: touching hands move alike, no farther than both arms reach; a move stays within the arm as far as it goes before leaving it; hands together put by the face keep their middle, as far apart as hands together are; points kept apart are no nearer than the gap), `ArmClearanceTests` (EditMode: touching hands are kept out of the body as one, the hand moved carrying the other, without a jump; kept out of the head, they move as one). The fingertips' gap on the recordings was measured with a probe outside the repository, replaying the recordings on the registered avatars.

Tests for keeping the hands out of the face (2026-12-27): `FaceFrontTests` (EditMode: the front is the front-most point across the face and none is past it; a gap between a mesh's points is filled from around it, but the grid does not grow past the head; the front reaches past the face's part, which leaves the outermost points out; the line along the camera's axis meets the front as the head is turned; a hand on the face lies on its front as measured, not on the part inside it; a hand in the face is brought out of it along the camera's axis only; hands together are brought out as one, and a hand behind the head is left to the arms). How far the hands went into the face on the recordings was measured with a probe outside the repository, against the triangles of the skin and hair bound to each registered avatar's head.

Tests for raised arms (2026-12-27): `ArmPlacementTests` (EditMode: hands together are held as far as the more bent arm is bent; on straight arms raised overhead they stay as the arms point), `ArmClearanceTests` (EditMode: a raised arm into the head goes out to its own side, the whole arm at the shoulder, staying straight, by the least turn, at its depth, the hand turning with it and the other arm untouched; a raised arm lies against the hair that sways, kept out of the head without it; held together with the other hand, it is kept out with it in depth; an arm whose forearm is past 45° from pointing up turns in depth, and once out goes out sideways up to 60°, keeping its bend; a hand at the chin, its forearm up and its upper arm down, turns in depth; an upper arm into the head with the forearm not raised still turns in depth). How the avatars' elbows followed the person's and how the arms touched the head and torso on the recording with the hands raised was measured with a probe outside the repository.

Tests of the automatic motion (2026-12-19): `VmdMotionTests` (EditMode: small VMD files written in the test are read from MMD's space into Unity's and meters, an A-pose arm into the T pose, the leg IK, linear morphs, an IK turned off by a key; files that are not VMD and forged bone counts are refused, and a forged optional section is cut off with all after it; full-width names, curves, the later key's curve, a parent's turn carrying its children, a motion with only unknown morphs having no face, motions too long refused, files moving none of the usual bones left out, and a zip giving its VMD files and the names of its terms-like files), `MotionPlayerTests` (EditMode: bones turn with the root, the hips move with the root and scale with the height, reaching legs put the ankles on their targets with the knees forward, legs that do not reach take their bones, a target out of reach is reached toward, a reaching leg blending into a turned one taking each part from its own side and moving a little each frame (2026-12-21), bones the motion does not move going along with their parent, bones only one motion moves handed over a little each frame both ways, parents as the nearest bones the model has and agreeing with the child candidates, one-sided bones held at their motion's pose (2026-12-22), arms through the head kept out as the body turns, with the fingers along (2026-12-22), the face shapes, every moment shown now and then, mostly the soft smile, and the blinks without a face, the face changing a little each frame, each moment looking as meant, the whole-face smile coming from the cheeks in full (2026-12-22), and the eyes looking back toward the viewer as the head turns), `MotionLibraryTests` (EditMode: a zip registers what can be read and returns what it left out and its terms files, the user is asked before copying and declining keeps nothing, unreadable files and other formats are refused, renaming, using, deleting, unknown fields kept; order: motions in use play in turn blending from the last pose, nothing plays when none is in use and the list is not read every frame, unreadable ones are left out, not the same one twice, the idle played first, between motions, and while none is in use; a motion starts where the body stands and the idle eases back across the floor without a jump, motions of other scales blending in the avatar's meters (2026-12-20)), `BuiltInMotionsTests` (EditMode: the shipped motions are added with names in the system's language and play, each is added once and one deleted does not come back, the list leaves out what was added and files outside its folder, nothing is added without a library), `StandingIdleTests` (EditMode: it keeps moving smoothly and idles join without a seam, the weight moves from foot to foot while the feet stay and the arms hang in front, the head looks about now and then and faces the front much of the time, the length between motions), `AvatarCardPanelTests` (UI PlayMode: on a tab of their own on the avatar page, not offered without a library, the list with switches, folded closed with its count, all turned on or off at once, the terms and readme names shown before adding), `RenderProbeOptionsTests` (a VMD is drawn as the automatic motion, `idle` draws the standing idle). `VrmaMotionTests` was added on 2026-12-20 (EditMode: small VRMA files written in the test are read; an arm raised in glTF raises the avatar's left arm, a parent's turn carries its children and the bones left unnamed follow their parent, the hips' movement is measured from their rest with their height known, expression weights, STEP keys; files that are not VRMA, accessors past their data, and files cut short are refused; `MotionFiles` tells VMD and VRMA apart by contents; scaling by the hips' height; the humanoid parents). Also on 2026-12-20: `VrmaMotionWriterTests` (EditMode: rotations written read back the same, the hips' movement and height kept, a bone left out hangs from its nearest ancestor, VRM's names of the bones), `UnityPackageMotionsTests` (EditMode: a package written in the test with the test rig's FBX and a Humanoid `.meta` whose skeleton has no parent names gives the take turned from the `.meta`'s T pose, the hips' rise and the rest places; clips under 1 s left out; a clip starting later; a model not set up as Humanoid giving none; the paths for the terms and the extracted files deleted; a file that is not a package refused; read back as a VRM animation; the bone mapping and the clips as pure functions), `MotionLibraryTests` (a package is opened by its reader and kept like an archive), and `FbxAnimationTests` (EditMode: the nodes, frame rate and take; sampling the arm and the hips; bytes that are not FBX refused; sampling after disposing). On 2026-12-23: `HumanPoseTests` (EditMode: a limb blends as a whole where each bone on its own went the other way round, the blend keeps going the way it went as the motion turns on past half a turn, a leg's bones come only from the motion that turns them, and the blend ends at either pose and keeps a bone both hold alike) and, in `IdleMotionTests`, a leg turning a little at each step of the hips as its thigh comes level with the foot's front, and, in `MotionPlayerTests`, reaching legs blending into a motion that takes the hips away turning a little each frame and the reach target going over from the reaching ankle to where the turned bones put it.

Tests made in step 5: `AvatarBodyTests` (EditMode: arms sideways, down, and forward, the elbow bent forward or up, mirroring, the torso's tilt and limit, how shoulders rise, unseen arms, a lost arm holding and then hanging (by its last shape since 2026-12-09: hanging down, out to the side, folded), an arm found again coming back eased in and out, a hidden wrist keeping the forearm's bend, the rest pose without tracking, `AvatarController` and the neck), `AvatarRecordingTests` (EditMode, Explicit, on the developer's recordings), `VrmLoaderTests.Body_PointsTheModelsOwnArms_AndAppliesWithinItsBudget` (on real models, the arm and forearm bones point as observed, and the application time).

Tests made in step 4: `AvatarFaceTests` (EditMode: response curves, fitting a part convention and the part values (a closed smile that keeps the eyes open, i and e, brows), the Expression Signal (feelings, eyes, mouth, sides, neutral, the same values part by part and whole-face), both eyes and winks, the mouth's shares and a closed mouth, feelings, gaze, tuning, mirroring and limiting the head, interpolation and a lost face, substituting blinks, `AvatarController`), `AvatarServiceTests` (the head turn from tracking, the mirroring option, applying and saving tuning), `VrmLookTests` (from a share of the eye range to angles), `VrmLoaderTests.Face_TurnsTheHead_MovesTheFace_AndAppliesWithinItsBudget` (head, expressions, gaze, and application time on real models). UI: `AvatarCardPanelTests` (the face tuning Card) and `LiveSetupPanelTests` (movement speed).

Tests made in step 3: `AvatarCoreTests`, `AvatarImportTests`, `AvatarServiceTests` (EditMode, fake loader), `VrmLoaderTests` (PlayMode, `[Explicit]`; samples are read from the folder in the `VV_SAMPLES_DIR` environment variable, else `samples` next to the repository, else the repository's `tests/samples`, by `VrmSamples`, which the tests on the samples share). The measurements on the developer's recordings with the samples are in `VrmRecordingTests` (PlayMode, `[Explicit]`), which replays a recording as the app runs it: corrections, 2D flattening when asked, smoothing, then 60 frames a second. The setup screen's Card: `AvatarCardPanelTests` (UI PlayMode).

### 14.1 The Render Probe

Motion is judged by how the avatar looks, and a screen recording by the user for each change was slow (the fist's thumb took several rounds). The render probe draws it instead (2026-10-27).

```text
pwsh tools/unity/render-probe.ps1 -Recording 20261025-122051.vvtrack -Times "8,16.5,19.5"
```

- It replays a developer's tracking recording (tracking detailed design 12) on a sample model as the app runs it: corrections, 2D when asked (`-TwoD`), smoothing at a level (`-Level`, the standard by default), then 60 frames a second (`RecordingReplay`, shared with `VrmRecordingTests`).
- At each time it writes:
  - `<seconds>-stream.png`: the avatar from the stream camera;
  - `<seconds>-<side>-front.png`: each of the avatar's hands up close, from the front;
  - `<seconds>-<side>-palm.png`: the same hand from its palm's side;
  - `fingers.csv`: the finger angles shown.
- It runs as the explicit PlayMode test `AvatarRenderProbe` in a mirrored copy, so the Editor can stay open. The output goes to `build/render-probe/` (not in Git). The images show the avatar, never the person.
- A sleeve can hide a hand from some angles; the palm's side shows a fist's fingers best.
- The first picture of a run can show the sway of hair and clothes and the materials garbled (2026-12-19); add a throwaway time before the times to check.
- Given a motion file (the full path of a `.vmd` or `.vrma`) as `-Recording`, it plays that motion instead, from time 0 as the automatic motion (7.12) does, and draws the whole body from the front (`-full`) and the side (`-side`) as well as from the stream camera (`-stream`). Motion files are the user's and stay out of Git.
- A motion is played a frame at a time, so swaying parts move with the body as in the app (2026-12-22). `-Sample` also takes the full path of a model kept outside the repository, such as the developer's own MMD zip, which is read with the MMD loader (a `.unitypackage` with the package loader); such models never go into the repository.
- `RenderProbeOptionsTests` checks how the options are read.
- The tool that bakes built-in motions from recordings (`bake-motion.ps1`) is described in 7.12.

---

## 15. Performance

- Per-frame application (`Avatar/Apply`) targets 0.3 ms or less (measured on the development PC and recorded here).
- A single frame while loading targets 50 ms or less, so switching avatars during a stream does not visibly freeze the image.
- SpringBone load depends on the model. It is measured and recorded.
- Measured (2026-10-20, development PC, `VrmLoaderTests`): the two VRM 1.0 samples (14 MB, 17 MB) loaded in 0.33–0.37 s, and the VRM 0.x sample (15 MB) in 0.58 s including the conversion to 1.0. The longest frame while loading was 46–47 ms for each. Per-frame application (`Avatar/Apply`) was measured in step 4.
- Measured (2026-10-20, development PC, `VrmLoaderTests`): per-frame application, the face computation and UniVRM's processing (SpringBone included) together, took a median of 0.031–0.033 ms, a 95th percentile of 0.035–0.038 ms, and at most 0.044–0.146 ms on the three samples. Moving the face part by part (2026-10-21), it took a median of 0.034–0.035 ms, a 95th percentile of 0.038–0.040 ms, and at most 0.057–0.130 ms. Within the 0.3 ms target.
- Measured (2026-10-22, step 5): with the upper body added, observations of the face only took a median of 0.038–0.039 ms. With the body moving too (the synthetic motion of raising and waving an arm), a median of 0.041 ms, a 95th percentile of 0.044–0.049 ms, and at most 0.062–2.808 ms (2.8 ms only on one sample's first frame). Within the target.
- Measured (2026-10-24, up to the arms' turning limit): per-frame application with the body moving took a median of 0.065 ms and a 95th percentile of 0.075 ms.
- Measured (2026-10-24, the hands and the forearms' twist): per-frame application with the body moving took a median of 0.080–0.093 ms and a 95th percentile of 0.114–0.124 ms. Within the target.
- Measured (2026-10-24, keeping the arms out of the head and torso): the body shape is measured once at load, in 13.4–30.8 ms on the three samples. The longest frame while loading was 47–48 ms, within the 50 ms target. With the arms kept out of the head and torso, per-frame application with the body moving (the synthetic motion of raising and waving an arm, which passes near the head) took a median of 0.084–0.092 ms and a 95th percentile of 0.113–0.121 ms (a median of 0.041 ms before). Searching all five directions to the same precision took a median of 0.146 ms and a 95th percentile of 0.24 ms, so a direction that does not clear at the least angle found so far is ruled out with one check.
- Measured shapes (same day): the head ellipsoid's half sizes were 7.4–10.2 cm across, 9.0–13.0 cm up and down, and 9.3–10.7 cm front to back. The torso parts' half sizes were 6.8–13.5 cm across and 7.3–10.6 cm front to back. The upper arm's thickness (radius) was 3.7–5.3 cm. Resting arms (70°) touched no torso on any of the three and were not moved. Folded arms came out of the chest by turning the whole arm 23–41° forward.

---

## 16. Directory / Namespace and Dependencies

```text
Assets/VirtualVessel/Avatar/
├─ Runtime/                                   VirtualVessel.Avatar
│  ├─ IAvatarService.cs     IAvatarService, AvatarState, AvatarPlacement
│  ├─ AvatarService.cs      AvatarService
│  ├─ StreamedAvatarProfile.cs
│  ├─ Core/                 IAvatarModel, IAvatarRig, IAvatarExpressions, AvatarBone, AvatarExpression,
│  │                        AvatarProfile, AvatarSettings, AvatarEntry, AvatarLicense, AvatarModelInfo,
│  │                        BlendShapeFaceShapes, RigBones, AvatarBodyMeasure (shared by VRM and VRChat; AvatarBodyMeasure measures the body right after loading, 7.6),
│  │                        AvatarAppearance, SwayTuning, SwayParts (the user's changes to the look and secondary motion)
│  ├─ Loading/              IAvatarLoader, AvatarProblem, AvatarFileCheck, AvatarImporter, AvatarImportReport, AvatarLoaders, AvatarStore,
│  │                        Humanoid/HumanoidRig (the humanoid rig the formats other than VRM share)
│  ├─ Outfits/              Outfits (avatar outfits detailed design)
│  ├─ Pose/                 AvatarRestPose, HeadPose, PoseRetargeting, BodyTarget, ArmSide, AvatarBodyShape, ArmClearance, ArmPlacement, FacePlacement, AvatarFace, ImageWrist, ArmContact, PoseChain, PlacedPart, HandRetargeting,
│  │                        PersonArm, ArmReach, HandPair, ArmBuild, ArmLimb, PlacedBody, ArmTurn, ArmHits, ArmCrossing, HipsClearance, ClearanceSides,
│  │                        FingerPose, FingerRetargeting, FingerTuning, FingerSmoothing
│  ├─ Motion/               HumanPose, HumanMotion, MotionPlayer, MotionFace, IMotionFormat, IMotionPackage, MotionFiles, MotionLibrary, MotionShuffle, AutoMotion (the automatic motion, 6.9, 7.12),
│  │                        MotionTracks, IMotionWriter (motions converted on adding)
│  ├─ Expression/           ExpressionCurve, ExpressionMapping, FaceFeatures, ExpressionController, ExpressionSignal, FaceTarget, FaceTuning, FacePart, FacePartProfile
│  └─ Runtime/              AvatarController, ArmMotion, FaceMotion, BodyMotion, HandMotion, ClearanceMotion, AddedTurnMotion, SteadyMotion, MotionTiming,
│                           ObservationClock, FrameClock, ShakeMeter
├─ Vrm/                                       VirtualVessel.Avatar.Vrm (the only assembly that references UniVRM's VRM loading; SpringBones/, Vrchat/, and Mmd/ use only its SpringBone jobs)
│  ├─ VrmAvatarLoader.cs
│  ├─ VrmAvatarModel.cs     IAvatarModel; turns UniVRM's own update off and runs it in Apply
│  ├─ VrmAvatarRig.cs       IAvatarRig on the control rig
│  ├─ VrmAvatarExpressions.cs
│  ├─ VrmLicense.cs         VRM meta to AvatarLicense (pure functions)
│  └─ VrmaMotion.cs, VrmaMotionFormat.cs, VrmaMotionWriter.cs  reading and writing VRM animations (7.12)
├─ SpringBones/, Vrchat/, UnityAssets/, Fbx/   VRChat avatar import detailed design 16
├─ Mmd/                                       MMD avatar import detailed design; also VmdMotionReader and VmdMotionFormat (reading VMD, 7.12)
└─ Tests/
   ├─ EditMode/
   └─ PlayMode/
```

- References: Core, Diagnostics, ProjectData, Tracking (from step 4). The VRM assembly references Avatar and UniVRM (`UniGLTF`, `UniGLTF.Utils`, `UniHumanoid`, `VRM10`, `VrmLib`). The composition root (Application) creates `VrmAvatarLoader`, `VrchatAvatarLoader` (`avatar-vrchat-import.md`), and `MmdAvatarLoader` (`avatar-mmd-import.md`) and passes them to `AvatarService` as `AvatarLoaders`. It also makes `AutoMotion` from `MotionFiles` (with `VmdMotionFormat` and `VrmaMotionFormat`, and `UnityPackageMotions` with `VrmaMotionWriter` for unitypackages) and `MotionLibrary` (`DataRoot/Motions`) and passes it in. The VRM assembly also references Tracking, for the face shapes (2026-12-20).
- UniVRM was added by UPM Git URL with a pinned version tag (v0.131.4: `https://github.com/vrm-c/UniVRM.git?path=/Packages/UniGLTF#v0.131.4` and `...?path=/Packages/VRM10#v0.131.4`). `packages-lock.json` pins the commit (`efd20f6`). It was confirmed to run on Unity 6.6. The license is MIT. The SBOM records `com.vrmc.gltf`, `com.vrmc.vrm`, and the `com.unity.mathematics` they depend on. The repository checks read a Git package's version from its tag and fail for one without a tag.
- UniVRM finds the shaders of run-time loaded models' materials by name, so MToon 1.0 (URP), UniUnlit, and URP Lit are in the Graphics Settings' always-included shaders. The release package's licenses include UniVRM's `LICENSE.txt` (`tools/release/licenses`) and UniGLTF's `LICENSE.md`.

---

## 17. Open Issues

| Item | Plan |
|---|---|
| Whether to accept VRM 0.x models | Decided: accepted by converting to 1.0 at load (6.8, system design 7.3; user's decision, 2026-10-18) |
| A VRM model for tests | Checked with the user's samples (outside the repository, in `E:\VirtualVessel\samples\`; two VRM 1.0 models and one 0.x model). After conversion, the 0.x model passed the tests of bones, root-space rotation, expressions, and disposal. Decided (2026-10-25): the user's own model `otoha-chan.vrm`, re-exported with a license that allows redistribution and modification, is in the repository at `tests/samples/` in Git LFS (`tests/samples/README.md`). The VRM tests use it where the developer's own set is not found. They stay Explicit until Unity runs in CI |
| Models without a thumbnail | "No image" is shown for now. Capturing one at load is considered if wanted |
| How models of different heights are framed | Decided: the avatar frame (Stage detailed design 7.2) chooses the part shown as a fraction of the height; the model's height is `IAvatarService.Height` (6.5) |
| Position matching such as touching the face (IK) | A hand near the torso is placed (7.10, 2026-12-08). Touching the face is considered together with full body |
| Setting the arm-down angle in the profile (`pose.armDownAngle`, 6.3) | Not built; the default 70° for now. Added to profile loading and the avatar Card if, for example, a model's arms sink into its body |
| Depth estimation (tracking detailed design 8.4) | Decided: four methods were compared on recordings, and a correction straightening arms that point at the camera was added (tracking detailed design 8.4). The avatar's elbow bend in "arms forward" went from a median of 40° to 6°. Awaiting the camera check. The earlier **known issue** (the user's camera check, 2026-10-22): an arm thrust forward does not straighten. In the recording "arms forward", the elbow bends 33–40° at the median and the wrist is only 36–39 cm ahead of the shoulder for an arm about 43–45 cm long: MediaPipe underestimates the depth. Fixed by working the depth out again from bone lengths (8.4) |
| The forearm's twist (the palm's direction) | Addressed: the hand and forearm turn from the palm (7.7; step 6, part 1, 2026-10-24). Awaiting the camera check. Before: added with the hands in step 6; the forearm kept the upper arm's twist. **Known issue** (same check): the elbow seems to bend the wrong way. The forearm does point at the wrist, so the cause is mainly the twist of the forearm and hand (the palm's direction). On a nearly straight arm, the bend from depth errors also makes the upper arm's twist unsteady, so depth estimation should reduce it too. The order is depth estimation, then step 6 (user's decision, 2026-10-22) |
| Checking the upper body (2026-10-22, the user's camera) | Mirroring has the sides right. The arms with the hands behind the head pass. The arms' direction and bending have the two issues above |
| Arms sinking into the head (2026-10-24, the user's camera) | Addressed: the arms are kept out of the head (7.6). The user checked it with the camera and accepted it (same day) |
| Arms sinking into the torso (arms folded in front of the chest, for example) | Addressed: the arms are kept out of the torso too (7.6; the user's request, 2026-10-24); out of each other and the hips and thighs, and folded hands placed at the person's height (7.6, 7.10; the user's request, 2026-12-08). Awaiting the camera check |
| Perfect Sync (models with the 52 ARKit expressions) | After v0.1.0 |
| Saving the part convention to the Avatar Profile (system design 7.12) | For now it is decided from the shape names each time a model loads (7.4). When a Setup screen lets the user choose the expression mapping, it is decided at registration and saved |
| Puffing the cheeks | MediaPipe's `CheekPuff` hardly responds, and VRM has no standard expression for it. The three samples (VRoid) have neither such an expression nor a blend shape for it. Considered together with Perfect Sync (user's request, 2026-10-21) |
| The cropped video of the face tuning Card | Decided: the user moves it up and down (UI `setup.md` chapter 9; where the face is depends on the avatar's height). Not saved. Choosing the part from the head's position automatically is considered with Camera Points |
| Expression defaults | Decided: the values the user tuned on a camera became the defaults (7.4, 2026-10-21). Someone whose face moves differently changes them on the tuning screen |
| FBX | Uses ufbx (user's decision, 2026-11-25). The loading part is designed in `avatar-vrchat-import.md`. Guessing bone mapping for standalone FBX avatars comes later |
| MMD models (PMX) | Supported (user's decision, 2026-12-05). Uses Unity MMD Tools; designed in `avatar-mmd-import.md` |
| Screens for adjusting the spawn point and camera position | In the flat composition, with the avatar frame of the placement editor (Stage detailed design 7.2, 2026-11-18). Adjusting with Stage Scenes and Camera Points comes with their design |
| Moving settings to Project / Profile | Done (2026-10-27): `avatar-settings.json` is in the project's folder (project data detailed design) |

---

## 18. Implementation Order

Tracking and Avatar proceed together in this order. Each step is one branch with its tests and a demo branch to try it (CLAUDE.md 29.2). The plan was to release v0.1.0 after step 7; it was released after step 6 instead, with steps 1 to 6 (the user's decision, 2026-10-25), and step 7 followed.

1. Tracking foundation (Tracking detailed design chapter 18, item 1)
2. MediaPipe and the camera (Tracking detailed design chapter 18, item 2)
3. Loading avatars: adding UniVRM (SBOM), registration, Data Root, `IFileDialog`, Video's avatar layer and Avatar Camera, the default spawn point, the avatar card on the setup screen
4. Face: expressions, gaze, head orientation, including the face tuning screen and ten levels of movement speed (Tracking detailed design 8.2)
5. Upper body: torso, shoulders, arms. Comparing depth estimation (Tracking detailed design 8.4)
6. Fingers: part 1 is the hands and the forearms' twist (7.7), part 2 the fingers (7.5)
7. Tracking settings screen (range choice with "full body: coming soon", smoothing levels, mirroring, reference pose), finishing diagnostics. Done (2026-10-26): what moves, the parts tracked, and the Pose model (light or standard) on the tracking Card, and the outliers on the Diagnostics screen; the smoothing levels and mirroring were already there. The reference pose, tried as the person's front, was not adopted (Tracking detailed design 8.5)
