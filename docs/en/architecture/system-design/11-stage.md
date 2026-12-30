# 11. Stage Management

## 11.1 Basic Policy

The stage management function manages the 3D backgrounds, lighting, camera placement information, avatar placement positions, etc. used for VTuber streaming.

This system separates the system itself, such as avatars, tracking, audio processing, and UI, from the stage environment used for streaming.

Stages are managed as Unity scenes and loaded / unloaded additively as needed.

### Rationale

Placing the stage in the same scene as avatars, tracking, etc. may cause the system itself to be recreated when the stage changes.

Therefore,

**the VTuber system itself**

and

**the stage used for streaming**

are separated per scene.

This allows only the stage to be changed while keeping avatar and tracking states.

---

## 11.2 Scene Structure

Unity scenes are broadly classified into the following two types.

### Persistent Scene

A scene that, as a rule, stays loaded while the application is running.

The system itself is placed here, for example:

- application management
- Avatar Manager
- tracking
- voice runtime
- camera
- UI
- streaming
- audio management

### Stage Scene

A scene used as the stage for streaming.

Stage-specific elements are placed here, for example:

- background objects
- buildings
- furniture
- small props
- lighting
- environment
- camera points
- avatar spawn points
- stage-specific effects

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

### Rationale

Clearly dividing the roles of scenes makes it easier to handle

- stage changes
- avatar changes
- tracking reinitialization
- UI state
- audio state

and so on independently of each other.

---

## 11.3 Stage Scene Loading

Stage scenes are added to the persistent scene by additive load.

When switching stages, the following processing is performed as a rule:

1. load the new stage scene
2. obtain stage information
3. initialize camera points, etc.
4. check avatar spawn points
5. start displaying the new stage
6. unload the old stage scene

As needed, the new stage is loaded before the old stage is destroyed to minimize blank time during switching.

### Rationale

If normal scene switching destroys even the persistent scene, avatars, audio, etc. must be reinitialized.

Using additive load allows only the stage to be replaced while keeping the system itself.

---

## 11.4 Stage Definition

A stage scene has the information needed to treat that scene as a stage in this system.

Conceptually, the following information is managed.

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

The stage management function does not directly search for arbitrary GameObjects inside the scene; it obtains stage information from an explicit entry point such as a stage root.

### Rationale

Searching the scene by name, etc. makes stage loading easily broken by

- GameObject name changes
- hierarchy changes
- added objects

Explicitly registering the information needed as a stage reduces dependence on the internal structure of the scene.

---

## 11.5 Camera Point Management

Camera points, which are candidate placements for the main camera, are placed in stage scenes.

A camera point can hold at least:

- ID
- display name
- position
- rotation
- field of view

Additional camera settings can be held as needed.

The main camera itself exists on the persistent scene side and is placed using the information of the selected camera point.

### Rationale

By giving the stage side only placement information instead of creating a camera per stage scene, the video output pipeline can always use the same main camera.

This allows camera switching and streaming processing to be separated.

---

## 11.6 Avatar Spawn Point Management

Avatar spawn points can be set in stage scenes as reference positions for placing avatars.

A spawn point holds at least:

- ID
- display name
- position
- rotation

Considering future multi-person support, multiple spawn points can be placed in one stage.

Example:

```text
Stage
├─ SpawnPoint_A
├─ SpawnPoint_B
└─ SpawnPoint_C
```

The initial implementation may use only one.

### Rationale

Writing avatar positions directly into code as fixed coordinates per stage would require program changes every time a stage is added.

Defining them on the stage side as spawn points allows stage creators to adjust placement in the Unity Editor.

Allowing multiple spawn points also prepares for future multi-avatar support.

---

## 11.7 Lighting and Environment Management

Lighting and environmental representation are, as a rule, managed on the stage scene side.

Examples:

- directional light
- point light
- spot light
- environment lighting
- skybox
- reflection probe
- fog
- post-processing-related settings

However, rendering settings that should be managed uniformly across the application are managed on the persistent side or in common rendering settings.

### Rationale

Lighting is an element that constitutes the appearance of the stage itself and differs per stage.

On the other hand, if each stage freely changes even render pipeline settings, rendering conditions change greatly on stage switching, and compatibility problems are likely.

Therefore,

**what should be changed as a stage effect**

and

**rendering settings that should be uniform across the system**

are separated.

---

## 11.8 Stage-specific Effects

Stage scenes can have stage-specific effects as needed.

Examples:

- turning on lights
- particles
- background animation
- object movement
- weather effects

However, stage-specific scripts avoid directly operating on the Avatar Runtime, Tracking Runtime, etc.

Required integration is done through published events and control interfaces.

### Rationale

A structure in which stage-specific scripts can freely access the system internals may cause the system itself to break when stages are added.

Restricting dependencies becomes especially important if user-created stages, etc. are handled in the future.

---

## 11.9 Stage Switching

Stages can be switched even during streaming.

During stage switching, the following are kept as far as possible:

- Avatar Runtime
- tracking
- voice runtime
- streaming
- main camera
- UI

Effects such as screen fades can be used as needed.

### Rationale

Tying stage switching to stopping streaming functions would require reinitializing audio and streaming just to change the background.

Treating the stage as an independent unit allows only the stage to be changed while streaming continues.

---

## 11.10 Stage Data Management

Stages added by users are registered in units that this system can manage.

Conceptually, the following information is managed.

```text
Stages/
└─ <StageId>/
    ├─ Stage Data
    ├─ stage-profile.json
    └─ thumbnail.png
```

The specific distribution and loading method, such as Unity scenes or AssetBundles, is decided in the detailed design.

### Rationale

Treating a stage merely as a Unity scene file makes it difficult to manage

- display name
- version
- thumbnail
- supported application version
- author information

and so on.

Therefore, stages are treated as managed objects in this system.

---

## 11.11 Separating Setup and Runtime

### Setup

Mainly handles:

- stage registration
- camera point settings
- spawn point settings
- checking lighting
- stage settings
- thumbnail settings
- operation checks

### Runtime

Mainly performs:

- loading stage scenes
- obtaining camera points
- obtaining spawn points
- stage switching
- executing stage-specific effects
- releasing stage scenes

### Rationale

Separating stage editing from stage use during streaming allows registered stages to be used at runtime simply by selecting them.

---

## 11.12 Error Handling and Diagnostics

Normal users are shown easy-to-understand information such as:

- The stage cannot be loaded
- The stage data is corrupted
- No camera point is set
- The stage is not supported

Developer logs record the following as needed:

- StageId
- stage version
- scene
- load time
- number of camera points
- number of spawn points
- missing objects
- exception
- stack trace

### Rationale

If adding and creating stages is opened to outside parties in the future, problems due to environment dependence or incomplete data become more likely.

Separating user-facing messages from developer diagnostic information achieves both clarity in normal use and investigability in OSS development.

---

## 11.13 Internal Division of Responsibilities

Responsibilities are divided into:

- Screens that place captured video in the stream picture (Stream Screens, saving their placement)
- The avatar's frame and where it stands
- Lights and ambient light
- The stage view (a view for looking around the stage; never on the stream)
- Loading stage scenes (3D stages) and camera points. Not implemented (decided with the 3D stage design)

The actual classes and folders are in chapter 16 of the [stage detailed design](../../detailed-design/stage.md). Names and structure live there; this section decides only how responsibilities are divided.

### Rationale

Separating stage loading, camera settings, avatar placement, etc. by responsibility instead of consolidating them into a single class limits the scope of changes when adding stage functions.

---


## 11.14 Capture Screen Surface

Screen surfaces for displaying capture textures obtained from GameCapture, SubScreenCapture, etc. can be placed in stage scenes.

A screen surface is a stage-specific display element and does not perform capture processing itself.

Conceptually:

```text
Capture Module
    ↓
Capture Texture
    ↓
Stage Screen Surface
    ↓
Main Camera
```

A screen surface can specify the `CaptureSourceId`, etc. to display as needed.

This allows each stage to change its configuration, for example to

- display the game screen as the full background
- display it on a large monitor
- display the sub-screen on a small screen

### Rationale

Giving the capture side knowledge of positions on the stage or material configuration tightly couples video input and stage representation.

The separation of responsibilities, with the Capture module handling video acquisition and the Stage module handling video placement, is maintained.

---

## 11.15 Stage View (Setup)

A 3D view for building the stage while looking at it in Setup is placed in the Stage module. It corresponds to Unity's Scene View. Its first use is placing lights (2026-11-22); when 3D stages (Stage Scenes) are handled, the same view is used to place Camera Points, Avatar Spawn Points, Screen Surfaces, and stage props (11.11 Setup).

Conceptually:

```text
Stage module (Setup)
    Stage view camera (a render target separate from the stream)
    + markers (gizmos) of editable things and handles to move them
        ↓ image
UI (settings screen)
    ↑ view control, selection, drag
```

- The stage view camera draws into a render target of its own, separate from the Main Camera. It is not part of the Video module's camera stack (chapter 10) and never appears in the stream.
- Markers and handles are drawn only by the stage view camera. The stream's cameras do not show them.
- It draws only while the view is open. With Setup not open during a stream, it costs nothing.
- Editable things (lights, and later Camera Points and the like) are registered inside the Stage module as "editable things", each with its marker, hit test, and kind of handle. The view and its operation are the same whatever kind of thing they are.
- The UI only shows the image and turns pointer and keyboard input into view control, selection, and drag commands. Stage does the 3D work (hit tests, how handles move).
- Edits apply and are saved through each thing's normal interface (for lights, the lighting settings). The view keeps no saved state of its own.

### Rationale

The positions and directions of 3D things are hard to grasp from numbers alone (user's remark, 2026-11-22). Once Stage Scenes are handled, the kinds of things to place grow. Rather than a dedicated screen per kind, a shared view and operation like the Scene View, prepared first, means adding a kind only adds an "editable thing".

A camera and render target separate from the stream structurally prevent Setup's view or markers from mixing into the stream (CLAUDE.md chapter 7: a diagnostic camera must not become the stream output).

---

## 11.16 Editing the Stream Screen

Everything placed flat on the stream video (the game screen, the sub monitor, the avatar's frame, the stream parts) is arranged on one screen. It is a screen of its own between Live and Setup (Stream screen), where the user edits while seeing the same video as the stream, large (user's decision, 2026-12-30).

```text
Stream screen                     Live: placement editing on the preview
(building it with care)           (quick fixes while streaming)
          └──── the same placement editor ────┘
                      ↓ placement (position, size, stacking, shown/hidden)
Stage ── flat video layer ──→ stream video (preview, stream, recording)
```

- Only Stage holds and saves the placements. The two screens edit the same placements with the same component and keep no saved state of their own.
- There is one stacking order whatever the kind of thing placed. The avatar is in it too, frontmost at first (Stage detailed design 7.2).
- Each thing placed can be shown or hidden. Hidden means it is not on the stream video; its capture, or the avatar's motion, goes on. It is saved in the project like the placement.
- Editing works while streaming too, and the flow of the stream video does not stop (11.9).

### Rationale

As the kinds of things to place grow, building the screen between the live screen's controls (streaming, recording, sound) becomes cramped. It is built on its own screen with room, and the live screen's placement editing stays for fixing things at once while streaming. With one way of operating, the user learns it once.

---

## 11.17 Stream Parts

Small displays, mostly text, laid over the stream video are stream parts. The first kinds are three: a clock and date (with a LIVE sign), the stream's elapsed time, and a telop (any text) (user's decision, 2026-12-30). A picture the user chooses can be a part too; it has no design (the user's request, 2026-12-30).

```text
Part = kind + design + placement (11.16)

Design (data) ─┐
               ├→ Stage: draws each part to an image → flat video layer
Content ───────┘
 (time and date: the PC's clock; live or not and elapsed time: Streaming; text: the user)
```

- **A design is data only**: boxes, texts, and lines nested in each other, with no program in it. If other people's designs can be loaded one day, loading one must not be able to do harm. Its size and number of elements are limited.
- The user can change a design's colors for each part. The design's data does not change.
- The built-in designs are data of the same form as the user's. A built-in design never changes; editing one makes a copy.
- Designs are changed in a design editor inside the application.
- **Stage draws them**, with UI Toolkit, each part into a render target of its own. They are drawn apart from the application's screens, so those screens and their colors never appear in the stream. A part is drawn again only when its content or design changes.
- "LIVE" shows only while streaming, not while only recording.
- Stage does not reference Streaming. Application passes whether the stream is live and the elapsed time as values.
- A part's text is content the user makes, kept apart from the application's own texts (string tables, 14.6). Its font is chosen from the fonts bundled with the application, whose licenses have been checked.
- Parts are registered and then used (the user's decision, 2026-12-30). The registrations are in the Data Root and shared by all projects. Changing a part on the stream screen changes the registered part, and taking it off the stream screen leaves it registered.
- Which parts are shown and where, and the user's designs, are saved in the project's folder. All of these carry a format version.

The data's form, how parts are drawn, and the editor's layout are decided in the stream parts detailed design (`detailed-design/stream-parts.md`).

### Rationale

- Loading web (HTML) designs is freer, but needs an embedded browser, and what is loaded is hard to keep safe.
- Handled as one of Stage's videos, a part uses placement, stacking, streaming, and recording as they are.

---

## 11.18 Scenes

An arrangement of the stream screen (for a game, for talking, for a break) is saved as a scene, and the user switches between them (user's decision, 2026-12-30).

| Each scene's own | The same in all scenes |
|---|---|
| Position, size, stacking, and shown or hidden of what is placed flat (11.16) | The avatar and its motion, the voice, BGM and sound effects, the lights |
| Which parts are shown (11.17) | What the parts contain (their registrations) |
| The backdrop chosen | The backdrop files added, and starting and stopping captures |
| The transition chosen for coming to the scene (the project's usual one when none is) | The registered transitions |

- Only Stage holds and saves the scenes. They belong to the project.
- There is always at least one scene. The placements from before there were scenes are the first scene as they are. A new scene starts as a copy of the current one.
- The scene edited is always the one on the stream. Preparing another without showing it would mean drawing the video twice, which is heavy.
- Switching stops neither the stream, a recording, captures, tracking, nor sound.
- Each scene can have a keyboard shortcut, which works while other apps such as a game are used too (14.27; the same mechanism as the SE shortcuts).

### Transitions

While one scene gives way to another, a transition covers the stream (user's decision, 2026-12-31).

- The kinds are none, a fade (the first setting, about 0.5 seconds), a picture, and a video. The user registers pictures and videos: the application keeps a copy of the file, usable in every project. The choices belong to the project.
- A transition is in front of everything, the avatar included.
- A video's sound plays too, rising at its start and falling at its end. It goes through the Audio module; Stage does not reference Audio.
- A transition never stops the stream, a recording, captures, or sound. When one cannot be shown, the scene changes at once rather than wait.
- The fade goes to the next scene from a copy (one still picture) of the stream as it last looked. Keeping the earlier scene moving would mean drawing the video twice, which is heavy.

### Rationale

When only the placements change, the avatar and the sound go on as they are. This is not stage switching (11.9): no stage is loaded.
