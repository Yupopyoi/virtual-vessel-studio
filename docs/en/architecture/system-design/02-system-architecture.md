# 2. Overall System Architecture

## 2.1 Overall Architecture

This system is built around a Unity application.

The main streaming runtime functions are placed inside Unity, and local external services / processes are used as needed for training, generation, analysis, etc.

The conceptual overall structure is shown below.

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

The arrows in the diagram mainly indicate

- control requests
- data transfer
- state references

and do not necessarily mean direct references between classes.

### Rationale

Placing Unity at the center of the application allows functions that cooperate during streaming, such as

- 3D rendering
- tracking
- audio
- UI
- streaming

to be handled on the same runtime.

At the same time, separating heavy setup processing such as training into external services avoids bringing unnecessary Python dependencies into the streaming runtime.

---

## 2.2 Division of Roles Between Unity and External Services

The responsibilities of Unity and external services are clearly separated.

### Unity Side

Mainly responsible for:

- application lifecycle
- UI
- project management
- avatar
- tracking
- runtime voice conversion
- audio mixing
- video input such as GameCapture / SubScreenCapture
- stage
- camera
- rendering
- streaming
- recording
- diagnostics
- external service lifecycle management

### External Service / Process Side

Mainly responsible for:

- voice generation
- voice clone
- voice analysis
- RVC training
- dataset processing
- model conversion
- other setup / analysis processing

### Basic Principle

Except for processing that can only be performed by an external service, the main streaming runtime does not depend on external services.

### Rationale

Separating the streaming runtime from the training environment limits the impact on normal streaming with registered assets even when

- Python environment failures
- external service failures
- dependency errors

occur.

---

## 2.3 Single-application UX with Internal Multi-service Structure

From the user's point of view, the system is a single application.

Internally, multiple processes such as

- the Unity runtime
- the VoxCPM2 service
- the voice analysis service
- the RVC training process

may exist.

However, normal users do not need to start or stop them individually.

```mermaid
flowchart LR

    User["User"]

    App["VTuber Application"]

    Vox["VoxCPM2"]
    Analysis["Voice Analysis"]
    RVC["RVC Training"]

    User --> App

    App -->|"Only when needed"| Vox
    App -->|"Only when needed"| Analysis
    App -->|"Only when needed"| RVC
```

The normal UI does not display

- ports
- PIDs
- venv
- Python commands

and similar details.

For example, when voice generation is started, it is displayed as user-facing states such as

```text
Preparing the voice generation service
        ↓
Available
        ↓
Generating voice
```

### Rationale

Even if the internal structure is complex, the way the application is used does not have to be complex.

Maintaining a single-application UX reduces the user's burden of environment setup and operation.

---

## 2.4 Module Division Policy

The inside of the system is divided into modules by responsibility.

The main modules are assumed to be:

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

Each module manages the internal implementation required for its responsibility.

For example, the Avatar module internally has

- avatar loading
- avatar runtime
- skeleton
- pose
- expression
- extension motion

The Tracking module manages

- providers
- normalization
- filtering
- calibration

The Capture module manages

- capture sources
- the GameCapture adapter
- the SubScreenCapture adapter
- capture state
- passing capture textures

### Module Division Principles

The basics are:

1. One module does not directly manage the internal implementation of multiple functions.
2. A module does not freely depend on the internal classes of other modules.
3. The externally exposed interface is limited.
4. Internal changes in a module do not propagate to other modules.
5. No giant global manager is created.

### Rationale

Consolidating everything into a single application manager or similar

- makes responsibilities unclear
- makes unit testing difficult
- widens the impact of changes
- makes it harder for Claude Code to determine the scope of a change

---

## 2.5 Inter-module Cooperation

Inter-module cooperation uses the following according to purpose:

- interface
- data contract
- command
- runtime state (the current state and notification of its changes)

Directly referencing concrete classes inside a module is not the default. Only the Application module, which assembles the system, knows concrete classes (see "Composition" in this section).

---

### Interface

Used as a stable boundary for using functions from other modules.

Examples:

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

Used when passing data between modules.

Examples:

```text
TrackingFrame
TrackingOptions
ExpressionSignal
CaptureSourceInfo
CrudResult
```

### Command

Passes user operations to the runtime.

The UI wraps an operation in an `IUiCommand`, which calls methods of the modules' interfaces. Running it and reporting failures (a message for the user and a log for developers) are handled in one place by the UI's `CommandRunner`. Modules do not define a command class per operation.

### Runtime State

Exposes the current state and its changes to the UI, diagnostics, and other modules.

It is exposed as Core's `IReadOnlyObservable<T>`; receivers read the value or subscribe to changes. No event classes are created only to announce state changes.

The UI does not directly reference internal variables of modules.

---

### Interface Ownership

1. An interface is owned by the module that provides (implements) the function. Users reference that module. The UI is treated as one of the users.
2. The UI owns only interfaces that the UI itself implements or that belong to the screen mechanisms (text, dialogs, notifications, commands, shortcuts). A feature interface is not placed in the UI just because the UI uses it.
3. Types passed together with an interface (states, problems, setting values, exceptions) live in the same module as the interface.
4. A failure carrying a user-facing string key (`UserFacingException`) lives in Core so that any module can throw it.
5. Only when a lower-layer module needs a function of a higher layer does the lower layer own the interface and the higher layer implement it.

### Dependency Direction

References between modules are restricted by Unity assembly definitions, without cycles. Higher layers reference lower layers, never the reverse.

```text
Application        references every module and assembles them
  ↓
UI                 references the feature modules
  ↓
Feature modules    Capture, Audio, Tracking, Avatar, Voice, Video, Stage, Streaming, VoiceLab, Updates
  ↓
ExternalServices, ProjectData
  ↓
Diagnostics        logs, performance metrics
  ↓
Core
```

Between feature modules, only the following references are allowed.

| Referencing module | Referenced module | Purpose |
|---|---|---|
| Tracking | Capture | camera video |
| Avatar | Tracking | observations |
| Voice | Audio | output of the converted voice |
| Stage | Capture, Video | captured video, stream screen layers |
| Streaming | Video | video to stream |
| VoiceLab | Voice | registering made voices |

Before adding any other reference, update this section first. The repository checks (`tools/ci/repo_checks.py`) read the assembly definitions and verify these directions.

### Main Interfaces by Module

| Module | Main interfaces it owns | Main users |
|---|---|---|
| Core | `IApplicationService`, `IFrameLoop`, `IReadOnlyObservable<T>`, `IMonotonicClock`, `ISystemClock`, `IMainThreadDispatcher` | every module |
| Diagnostics | `ILog`, `ILogProvider`, `IPerformanceMetrics` | every module |
| ProjectData | `IDataRoot`, `ICredentialStore`, `CrudResult` | Application, Streaming, each module |
| ExternalServices | `IExternalProcessRunner` | VoiceLab |
| Capture | `ICaptureSources`, `IVideoCaptureSource`, `ICaptureDeviceSource` | Tracking, Stage, UI |
| Audio | `IAudioService`, `IAudioStage`, `IBgmPlayer`, `ISoundEffectPlayer`, `IAudioClipLibrary`, `IAudioPreview` | Voice, UI |
| Tracking | `ITrackingSource`, `ITrackingProvider`, `ITrackingRecordings` | Avatar, UI |
| Avatar | `IAvatarService`, `IAvatarLoader` | UI, Application |
| Voice | `IVoiceConversion`, `IVoiceTrial`, `IVoiceModelRepository` | UI, VoiceLab |
| Video | `IStreamOutput`, `IStreamScreenLayer`, `IAvatarCamera`, `IFrameSink`, `IStreamFrameReader`, `IStreamPreviewSource`, `IRecordingService`, `IDesktopMascot` | Stage, Streaming, UI |
| Stage | `IFrameSource`, `IStageLighting`, `IStageView`, `IAvatarSpawnPoints` | UI |
| Streaming | `IStreamingService` | UI |
| VoiceLab | `IVoiceLab`, `IVoiceLabLibrary`, `IVoiceLabSetup` | UI |
| Updates | `IAppUpdates` | UI |
| UI | `ILocalizer`, `IUiCommand`, `IDialogService`, `IFileDialog`, `INotificationService`, `IGlobalShortcuts` | inside the UI, Application |

The detailed promises of each interface (meaning of arguments, which thread may call it, whether a returned value may be kept) are written in each module's detailed design and in the interface's documentation in the source code.

### Composition

Only the Application module's `ApplicationComposition` creates concrete classes and passes them to modules as interfaces. Automatic discovery (reflection) is not used, so that the creation order and the dependencies can be reviewed in one place.

Each service implements `IApplicationService`. The host initializes services in startup order and shuts them down in reverse order.

---

### Suppressing Direct Dependencies

For example, the UI does not directly call a concrete implementation, as in

```text
Button
  ↓
VrmAvatarLoader
```

Instead, it uses

```text
Button
  ↓
Command
  ↓
Avatar module interface
  ↓
Internal implementation
```

### Rationale

This allows the same processing to be reused from different input sources such as the UI, external devices, and automation.

Reducing dependencies on concrete classes also limits the impact of internal implementation changes.

Placing interfaces with the module that owns the function, and keeping one dependency direction, lets feature modules be used without the screens (shortcuts, the desktop mascot, automation, tests), and leaves no doubt about where a new interface belongs.

---

## 2.6 Common Data Formats and Abstraction Policy

Data used between modules avoids, as far as possible, directly using formats specific to a particular library or external OSS.

Data is converted into system-wide data contracts before use.

### Tracking

For example, MediaPipe-specific landmark information is not passed directly to the Avatar module.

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

VRM- or FBX-specific bone structures are not exposed to the Tracking module.

```text
VRM / FBX
   ↓
Skeleton Mapping
   ↓
Common Avatar Bone
```

### Expression

VRM expressions and FBX blend shapes are not handled directly on the face tracking side.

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

RVC-specific processing is not exposed to the audio mixer, etc.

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

Concrete capture implementations such as GameCaptureUnityPlugin and DXGI Desktop Duplication are not exposed directly to the Stage or Video modules.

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

A capture source provides only video. The game's sound (a capture board's audio input, the sound of a game on this PC) does not go through Capture: the Audio module takes it directly from the device or the program (12.16). The setup screen pairs a video with the sound of the same game.

A capture source is responsible only for acquiring video. Where on the stage the acquired video is displayed is the responsibility of the Stage module, and how the final video is streamed or recorded is the responsibility of the Video / Streaming modules.

### Streaming

Streaming-service-specific processing is not exposed to rendering.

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

### Principles of Common Data Formats

Common data contracts are kept as independent as possible from specific technologies such as

- model format
- tracking library
- voice engine
- capture backend
- streaming service

They also include, as needed,

- timestamp
- confidence
- state
- version

### Rationale

If external library types are used directly at module boundaries, changing that library requires changing many modules.

Converting from specific technologies into a common representation once limits the scope of changes.
