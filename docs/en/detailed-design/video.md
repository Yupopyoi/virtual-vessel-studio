# Video Detailed Design

## 1. Purpose

This document defines the detailed design of the Video module. The Video module makes the stream video (the Stream Render Target) from the Main Camera and the screen contents that Stage decides.

It covers:

- The Main Camera (in the persistent scene, one for the whole application, system design 10.3)
- The Stream Render Target (the one video source for streaming, recording, and the preview, system design 10.5, 10.6)
- The layer of videos placed flat on the stream screen (the Stream Screen Layer); Stage puts its contents there
- The video and the numbers for the in-app preview (`IStreamPreviewSource`, UI foundation detailed design 9.9)
- The target frame rate and measuring the actual one

The following are left to later designs:

- Video encoding, recording, and streaming (system design 10.7–10.10)
- The avatar layer (added with the avatar design; 7.2)
- Moving to and switching Camera Points (with the Stage Scene design; system design 10.4, 11.5)
- The Diagnostic Camera (system design 5.17)
- A screen where the user changes the resolution and frame rate (with the stream settings design)

Related system design sections:

- 10.3 Camera management
- 10.5 Video generation
- 10.6 Preview
- 10.23 Linking capture video to Stage
- 15.5 Real-time video performance

### Overview

```mermaid
flowchart LR
    subgraph Stage["Stage Module"]
        Env["Stage (background)"]
        Screens["Stream Screens<br/>(capture videos placed flat)"]
    end

    subgraph Video["Video Module"]
        Main["Main Camera<br/>(Base)"]
        ScreenCam["Screen Camera<br/>(Overlay, orthographic)"]
        RT["Stream Render Target"]
        Preview["StreamPreviewSource"]
    end

    Env --> Main
    Screens --> ScreenCam
    Main --> RT
    ScreenCam --> RT
    RT --> Preview
    Preview --> UI["UI: StreamPreview"]
    RT --> Encoder["Readback and encoder, recording (recording detailed design)"]
```

---

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Setting up the Main Camera (target, layers drawn, background color) | Video |
| Creating, recreating, and releasing the Stream Render Target | Video |
| The order of the per-layer cameras (stage, flat videos, avatar) | Video |
| The coordinates of the flat video layer (0 to 1 over the stream screen) | Video |
| What goes on the layer (which capture video, where, in what order) | Stage |
| Saving placements and accepting edits | Stage (`IFrameSource`) |
| Showing the preview | UI (`StreamPreview`) |
| Measuring and diagnosing the video frame rate | Video |

---

## 3. Module Boundaries

- Video does not reference Capture. It draws capture videos as Stage placed them on the flat video layer.
- The interfaces for the UI (`IStreamPreviewSource`, `IRecordingService`, `IDesktopMascot`) are Video's own; the UI references Video to use them (system design 2.5). Video does not reference the UI.
- Stage uses Video's public contracts (`IStreamOutput`, `IStreamScreenLayer`). Video does not reference Stage.
- Unity's `Camera` and `RenderTexture` stay inside Video. Only a `Texture` (the video, to read) and the `Transform` of the flat video layer go out.

---

## 4. Main Classes and Interfaces

| Name | Kind | Summary |
|---|---|---|
| `VideoService` | Class (`IApplicationService`) | Sets up the Main Camera and the Stream Render Target, and measures every frame |
| `IStreamOutput` | Interface | The stream video (`Video`), its size, and the flat video layer |
| `IStreamScreenLayer` | Interface | Where flat videos go: a `Transform` that maps the stream screen to 0 to 1, and the layer number to draw |
| `StreamPreviewSource` | Class (`IStreamPreviewSource`) | The video and numbers for the preview |
| `VideoSettings` | Class | Resolution and target frame rate |
| `StreamFrameMeter` | Struct | Counts the actual frame rate (pure) |
| `ScreenLayerMath` | Static class | The orthographic camera's size and the 0-to-1 coordinates (pure functions) |

---

## 5. Public API

```csharp
public interface IStreamOutput
{
    IReadOnlyObservable<Texture> Video { get; }   // The Stream Render Target; a different texture when the resolution changes
    VideoSize Size { get; }                       // Size of the stream video (default 1920×1080)
    IStreamScreenLayer Screens { get; }
    int AvatarLayer { get; }                      // The Unity layer avatars use (Avatar); -1 before start
    StreamCameraPose? Camera { get; }             // The Main Camera's position, rotation, vertical view, and aspect; null before start
}

public interface IAvatarCamera
{
    void SetFraming(AvatarFraming? framing);      // how the avatar is shot (7.6); null follows the Main Camera
    void SetShown(bool shown);                    // whether the avatar is drawn on the stream video (Stage detailed design 7.6); drawn by default
}

public interface IStreamScreenLayer
{
    // Children's localPosition: x from 0 (left) to 1 (right), y from 0 (top) to 1 (bottom) is the stream
    // screen. A smaller z is drawn in front.
    Transform Root { get; }
    int Layer { get; }                            // The Unity layer to set on the children's GameObjects
    void SetAvatarDepth(float? z);                // Where the avatar stands: children with a smaller z are in front of it, the others behind. Null: all behind (the default)
}

public readonly struct VideoSize
{
    public int Width { get; }
    public int Height { get; }
}
```

- What is placed under `IStreamScreenLayer.Root` is drawn only by the two Screen Cameras. Its `layer` must be `Layer`.
- The flat video layer is drawn above the stage, split into what is behind the avatar and what is in front of it (7.2).
- Avatar sets `AvatarLayer` on every part of an avatar, so only the Avatar Camera draws it. The composition passes it to Avatar (Avatar detailed design 3).
- The stage view reads `Camera` to draw the stream camera's marker (Stage detailed design 7.4.6). It only reads it: it is not a way to move the Main Camera. It does not include where the Avatar Camera shoots from with an avatar frame (7.6).

---

## 6. Data Model

### 6.1 VideoSettings

```csharp
public sealed class VideoSettings
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int TargetFrameRate { get; set; } = 60;
    public string QualityLevel { get; set; }     // The Unity quality level to draw with (6.3); null leaves it (tests)
    public Color BackgroundColor { get; set; }   // Background when there is no stage (dark navy by default)
    public Vector3? CameraPosition { get; set; } = (0, 1.25, -1.9);   // Where the Main Camera starts (7.5); null leaves it
    public float? CameraFieldOfView { get; set; } = 30;               // Vertical, degrees; null leaves it
}
```

- The resolution comes from the project's streaming profile (`width`, `height`) at startup (recording detailed design 10). At the light rendering quality it is brought down to 720 lines in the same shape (6.3). The other values are not saved.
- The resolution need not be 16:9. The preview and the placement editor follow the aspect ratio of `Size`.

### 6.2 Stream Render Target

| Item | Value | Reason |
|---|---|---|
| Format | `ARGB32`, sRGB | The color space is linear; without sRGB the preview looks washed out (seen in the UI foundation prototype) |
| Depth | 24 bit | For 3D drawing of the stage and the avatar |
| MSAA | None (at first) | Decided after measuring (chapter 17) |
| Name | `StreamRenderTarget` | To tell it apart in the Frame Debugger and so on |

### 6.3 Rendering Quality

How heavily the video is drawn is one of two levels, to suit the PC's GPU. On a laptop with an integrated GPU (Intel UHD Graphics, Core i5-10210U, 8 GB of memory) the standard drawing took the GPU about 95 ms a frame, under 10 fps (the user's report, 2026-12-28).

| Level | Unity `Quality Level` | Drawing | Stream video |
|---|---|---|---|
| Standard (`Standard`) | `PC` | `PC_RPAsset`, `PC_Renderer`: SSAO, shadows 2048, 4 cascades, soft, additional light shadows | As the streaming profile |
| Light (`Light`) | `Light` | `Light_RPAsset`, `Light_Renderer`: no SSAO, shadows 1024, 1 cascade, not soft, no additional light shadows | 720 lines (same shape, even width); a smaller size stays |

- What light leaves out was decided by turning each cost off on that laptop and measuring (a probe build, 2026-12-28). With nothing off, about 10 fps (GPU about 95 ms); 720p about 18 fps (about 50 ms); no SSAO about 25 fps (about 38 ms); light shadows about 12 fps (about 80 ms). The three together, with post-processing, HDR, and the depth and opaque copies also off, gave 60 fps (about 11 ms). Post-processing, HDR, the copies, and a 30 fps target made nothing faster, so light keeps them and the picture's look.
- The level is switched with `QualitySettings.SetQualityLevel`, not by editing the pipeline assets: an asset edited during Play in the Editor would be saved into the project. `VideoService` switches at startup and gives the project's level back when it stops.
- The choice is Automatic, Standard, or Light, saved as `quality` in `video-quality-settings.json` in this PC's settings folder (`VideoQualitySettings`; GPUs differ by PC, so it is not in a project). Automatic is saved as `null`. An unknown value reads as automatic.
- Automatic makes it light when the GPU's name (`SystemInfo.graphicsDeviceName`) is an integrated GPU's (`VideoQuality.IsIntegratedGpu`). For Intel, everything but the discrete cards, whose Arc is followed by `A` or `B` and three digits (A770, B580). For AMD Radeon, everything but the discrete RX, Pro, R5-R9, and HD with four digits. Windows' software renderer (Microsoft Basic Render Driver) is light too. Other names (NVIDIA and unknown ones) stay standard. The GPU memory Unity reports includes an integrated GPU's shared memory (3961 MB on a PC with 8 GB), so memory does not tell them apart.
- The quality is decided once at startup (`VideoQualityChoice.Active`), as the stream size is handed to recording and streaming then. A choice made on the settings screen is saved at once and applies from the next start (setup screen chapter 18).
- The quality decided, and what automatic gives on this PC, are logged at startup.
- The quality decided, and what automatic gives on this PC, are logged at startup.
- At the light quality, a project with no saved tracking settings starts without the hands (tracking detailed design 10). On the laptop above, Light drew at 42-51 fps without tracking and 31-38 fps with it, the main thread then taking about 26 ms (2026-12-29).

---

## 7. State / Lifecycle

### 7.1 VideoService

- An Optional application service that starts after logging and performance metrics. It needs the persistent scene's Main Camera, so the composition registers it only when `ApplicationBootstrap` passes one.
- At start it creates the Stream Render Target, sets up the Main Camera (including its default position, 7.5), and creates the Screen Camera and the Avatar Camera. It sets the target frame rate (`Application.targetFrameRate`, with VSync off).
- Every frame it counts the actual frame rate through `IFrameLoop` and updates the preview numbers about every second.
- At shutdown it removes the Main Camera's target, gives back its culling mask, position, and field of view, and destroys the Screen Camera, the Avatar Camera, and the Stream Render Target. The Main Camera belongs to the scene and is not destroyed.

### 7.2 Camera Order

The layers are drawn with the Universal Render Pipeline's camera stack.

| Order | Camera | Kind | Draws | Clears |
|---|---|---|---|---|
| 1 | Main Camera | Base, perspective | The stage (everything except the two layers below) | Background color |
| 2 | Screen Camera | Overlay, orthographic | What is behind the avatar on the flat video layer (`StreamScreens`) | Nothing |
| 3 | Avatar Camera | Overlay, same position and field of view as the Main Camera; with an avatar frame, its framing (7.6) | The avatar layer (`Avatar`) | Depth only |
| 4 | Front Screen Camera | Overlay, orthographic; runs only while a video is in front of the avatar | What is in front of the avatar on the flat video layer | Depth only |

- The avatar is one entry in the stacking order of the flat videos (the user's report, 2026-12-30: it was the only one in the list that could not be moved). Until then every flat video went behind it (the user's decision, 2026-10-17).
- The two Screen Cameras see the same layer and split only the distances they draw: one from the avatar's depth on, the other up to it (`ScreenLayerMath.Split`, a pure function). A video changes sides by its depth (z) alone, and one Unity layer is enough.
- While no video is in front of the avatar, the Front Screen Camera is off. URP leaves a disabled overlay camera out of the stack, so as much is drawn as before.
- The two Screen Cameras are not children of the Main Camera. They sit at the origin with an orthographic projection and draw only the stream screen, so flat videos stay put when the Main Camera moves.
- The Unity layers `StreamScreens` and `Avatar` are added to the project settings. The Main Camera draws neither.
- The Avatar Camera is a child of the Main Camera, so the avatar is seen from the stage camera. It copies the Main Camera's field of view and clip planes every frame. URP overlay cameras clear depth by default (the setting is read-only from code), so the stage's depth never hides the avatar.
- With the Main Camera drawing into the Stream Render Target, no camera would draw the application window, and the UI drawn on top of the window would not show. A Window Camera that draws nothing and only clears (no layers, cleared to black) keeps it drawn.

### 7.3 Coordinates of the Flat Video Layer

- The Screen Camera looks along +Z from the origin, with an orthographic height of 1. Its width is the aspect ratio (1.78 for 16:9).
- The Screen Camera's and the Avatar Camera's aspect ratios are set to the stream's size (`Size.Aspect`), as an overlay camera takes the window's shape, not its target's. Once the window kept the taskbar it was no longer 16:9, and flat videos were drawn narrower than their frames (the user's report, 2026-11-15).
- `Root` gets a position and scale (x by the aspect ratio, y by -1) so that its top-left is (0, 0) and its bottom-right (1, 1) (`ScreenLayerMath`, pure functions).
- `localPosition.z` sets the stacking. Stage gives videos with a larger order a smaller z.

### 7.4 Changing the Resolution

- When the resolution in `VideoSettings` changes, a new Stream Render Target is created and set on the Main Camera, `Video` becomes the new texture, and then the old one is released. The preview swaps on the change of `Video`.
- For now only the value at startup is used (a screen to change it comes later).

### 7.5 The Default Camera Position

- Until Camera Points exist, the Main Camera starts at (0, 1.25, -1.9), looking along +Z, with a vertical field of view of 30°: in front of an avatar at the default spawn point (the origin, Stage detailed design 7.1), framing its upper body. A narrow field of view keeps a close-up of the face free of wide-angle distortion.
- The values are in `VideoSettings`; null leaves the camera as the scene put it. The original values are given back at shutdown.

### 7.6 How the Avatar Is Shot (Avatar Camera)

- Stage passes the framing it derives from the avatar frame (Stage detailed design 7.2) with `IAvatarCamera.SetFraming(AvatarFraming? framing)`. Null shoots from the Main Camera's position and field of view (7.2).
- `AvatarFraming` holds the camera's world position and rotation and the projection's left, right, bottom, and top at distance 1 (a perspective projection with a shifted center).
- With a framing, Video sets the Avatar Camera's world position, rotation, and `projectionMatrix` (`Matrix4x4.Frustum`, near 0.05 m, far 20 m) every frame. The Avatar Camera stays a child of the Main Camera; as it is set again every frame, the framing does not change when the Main Camera moves.
- Removing the framing restores the projection with `ResetProjectionMatrix` and goes back to following the Main Camera.
- The stage, backdrop, and flat videos are shot by the Main Camera and the Screen Camera, so they do not change.

---

## 8. Main Sequences

### 8.1 From Startup to the Preview

1. `ApplicationBootstrap` passes the persistent scene's Main Camera to the composition.
2. `VideoService.InitializeAsync` creates the Stream Render Target and sets it as the Main Camera's `targetTexture`. It removes `StreamScreens` from the layers the Main Camera draws and clears with the background color.
3. It creates the two Screen Cameras and the Avatar Camera and adds them to the Main Camera's camera stack.
4. `StageService` (Stage detailed design) places flat videos under `IStreamScreenLayer.Root`.
5. The UI's `StreamPreview` shows `StreamPreviewSource.Video`. It is the same texture that is streamed, so what is seen is what goes out.

---

## 9. Threading / Async

- Cameras, render targets, and numbers are all updated on the main thread.
- Drawing is left to Unity's render loop; Video does not call rendering every frame.

---

## 10. Configuration

`VideoSettings` (6.1) is passed when `VideoService` is created. Its resolution comes from the streaming profile (recording detailed design 10). The rendering Card of the setup screen chooses the size (1280×720, 1600×900, 1920×1080, 2560×1440) and the frame rate (30 or 60 fps) from a list (`VideoFormats`; user's decision, 2026-12-30). The recording service writes the profile, so `RecordingService` saves them as `IVideoFormat`, from the next start; this run's recordings and streams keep the values they started with. The rendering quality (6.3) is read from the settings folder before `VideoService`, and sets the resolution and `QualityLevel`.

---

## 11. Logging and Diagnostics

- At startup, the resolution, target frame rate, color space, and Stream Render Target format are recorded at Information.
- Performance metrics:

| Metric | Kind | Content |
|---|---|---|
| `Video/FrameInterval` | Timer | The interval between frames (the source of the actual frame rate) |
| `Video/Frames` | Counter | Frames drawn |

- Preview numbers (`PreviewStats`): the actual frame rate (about every second), the target frame rate, and the resolution. The bitrate is `null` until there is an encoder.

---

## 12. Error Handling and Recovery

| Event | Handling |
|---|---|
| No Main Camera is passed | VideoService is not registered. The preview says there is no video |
| The Stream Render Target cannot be created | Recorded as an Optional service that failed to start. Other features keep running |
| The Main Camera was destroyed | Detected the next frame; an Error is recorded and the preview video is removed |

---

## 13. Security and Privacy

- The stream video does not leave the process (until there is an encoder). The preview is shown only inside the application.
- Development views such as the Diagnostic Camera are never drawn into the Stream Render Target (system design 5.18).

---

## 14. Testing Strategy

| Kind | Target |
|---|---|
| EditMode | `ScreenLayerMath` (0-to-1 coordinates, aspect ratio), `StreamFrameMeter` (pure functions) |
| PlayMode | A colored quad placed on the flat video layer is drawn at the right place in the Stream Render Target (pixels read back); the Main Camera clears with the background color |
| PlayMode | At shutdown the target is removed and what was created is destroyed |
| PlayMode | With a framing, something on the avatar layer is drawn at the frame's place (pixels read back); without it, it follows the Main Camera |

---

## 15. Performance (System Design 15.5)

- One more overlay camera pass. Flat videos are a few quads, so it is light.
- The Stream Render Target is about 8 MB at 1920×1080 (color) plus depth.
- On an integrated GPU, SSAO and the resolution cost the most (measured in 6.3). The light level gave 42-51 fps on that laptop without tracking (6.3).
- The frame rate is measured by `Video/FrameInterval`. Falling below the target shows on the preview (a warning).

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
│  ├─ Recording/                    Recording (recording detailed design 16)
│  ├─ IStreamPreviewSource.cs        IStreamPreviewSource, PreviewStats
│  ├─ StreamPreviewSource.cs
│  ├─ StreamFrameMeter.cs
│  └─ ScreenLayerMath.cs
└─ Tests/
   ├─ EditMode/
   └─ PlayMode/
```

References: Core, Diagnostics, ProjectData (saving the streaming profile), URP.

---

## 17. Open Issues

| Item | Planned handling |
|---|---|
| Streaming | Done: [streaming detailed design](streaming.md) (the encoder and recording: recording detailed design) |
| A screen to change the resolution and frame rate | With the stream settings design |
| The avatar layer | Done: the Avatar Camera and the avatar layer (`AvatarLayer`, 7.2) |
| MSAA, HDR | After measuring. On a laptop with an integrated GPU, turning HDR off made nothing faster (6.3) |
| Choosing front or back of the avatar per video | When it is asked for (7.2) |

---

## 18. Implementation Order

Listed in chapter 18 of the Stage detailed design.
