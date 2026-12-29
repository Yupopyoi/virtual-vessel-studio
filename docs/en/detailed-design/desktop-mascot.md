# Desktop Mascot Detailed Design

## 1. Purpose

Hide the application's screens and show only the avatar on the desktop, moved by tracking (system design 10.3 "Desktop mascot", 14.2 "Mascot view"). It gives a use to people who do not stream, and people who stream can capture this window with its transparency in their streaming software.

Decisions (the user, 2026-11-30): the window is controlled by a small in-house native part, it may be used while streaming, and the window is small, around the avatar.

## 2. Responsibilities and boundaries

| Part | Module | Role |
|---|---|---|
| `VirtualVessel.Mascot.Native` (`native/mascot`) | Video (native) | The transparent window, dragging, the right-click menu, the notification-area icon, and hiding and showing the application's window |
| `DesktopMascotService` | Video | The Mascot Camera, reading back what it draws and handing it to the window, and handling the menu's commands |
| `DesktopMascotMath` | Video | The window's sizes, where the camera stands, and where the window first appears (pure functions) |
| `IDesktopMascot`, `MascotLabels` | Video | What the screens use (the UI references Video; system design 2.5) |
| `DesktopMascotCard` | UI | "Show on the desktop" on its own tab of the avatar page of the setup screen (2026-12-27); the quick settings offer the same as "Show the avatar in" (`QuickAvatarCard`, setup screen 16.2) |

- The Mascot Camera is never the stream output (system design 10.3). The stream video is a separate render target (10.5), so streaming and recording go on during the mascot view.
- Where the avatar stands and its height come from the composition root (Application), from Stage's spawn point and Avatar's height (`MascotSubject`). Video references neither Avatar nor Stage.

## 3. The window

At the summary stage, the plan was to make Unity's own window transparent. Checking before implementation found the following, so Unity's window is left as it is and the avatar is shown in a separate native window (a layered window):

- The project uses D3D11 with the DXGI flip-model swapchain (`useFlipModelSwapchain: 1`), with which DWM cannot make Unity's window background transparent. Turning it off would change how the whole application presents.
- With a layered window's per-pixel alpha (`UpdateLayeredWindow`, `ULW_ALPHA`), Windows passes clicks on transparent pixels to the windows behind. Nothing has to read the pixel under the cursor back from the GPU.
- It works the same inside the Editor, so it can be tried there (the build-only constraint is gone).

## 4. Flow

1. "Show on the desktop" calls `Enter`: it opens the window (`vv_mascot_open`), makes the Mascot Camera, and minimizes the application's window (`vv_mascot_show_host(0)`; not in the Editor). With the window hidden (`SW_HIDE`), the built application drew the avatar small and with parts missing in the Mascot Camera; minimized, or still shown, it drew it right (the user's report, 2026-12-02). So the application stays on the taskbar.
2. Every frame: take the menu's commands (`vv_mascot_poll`), put the camera in front of the avatar, and read back what it drew asynchronously (`AsyncGPUReadback`, one at a time). The read image goes to the window (`vv_mascot_submit`).
3. The window's thread turns the pixels into premultiplied BGRA (`ToPremultipliedBgra`) and shows them with `UpdateLayeredWindow`.
4. "Back to the app" in the right-click menu of the avatar or the icon calls `Leave`: it closes the window, removes the camera, and restores the application's window to its size before (`SW_RESTORE`). Entering is the button; leaving is the menu, as the application's window is minimized. Opening the application's window from the taskbar leaves the mascot out. A left click on the icon brings the mascot in front of windows that hid it (the user's report, 2026-12-01; it does not take the focus).

## 5. The Mascot Camera

- Orthographic. It draws only the avatar's layer (`cullingMask`) on a clear background (`(0, 0, 0, 0)`).
- Post-processing is off, as it writes opaque alpha; so is anti-aliasing.
- Placement (`DesktopMascotMath.Framing`): 3 m in front of the spawn point, facing the avatar. The view runs from just below the feet (the height × -0.02) to above a hand raised straight up (the height × 1.3), as a raised hand was cut (the user's report, 2026-12-01). An unknown height counts as 1.6 m.
- It draws into an sRGB ARGB32 texture, as the stream's render target is.

## 6. The window

- Size: a height of 200, 260, 320, 420, 540, 700, 900, 1100, 1400, 1800, or 2200 px (540 first; both ends widened at the user's request, and 1800 and 2200 added for large screens such as 4K, 2026-12-06), and a width of the height × 0.75. "Larger" and "Smaller" in the menu step once. At the largest size "Larger", and at the smallest "Smaller", is grayed out and cannot be chosen (`vv_mascot_set_resizable`). When the size changes, the bottom center (the feet) stays.
- First place: the bottom right of the screen (48 px from the right edge, 96 px from the bottom). After that, where it was last.
- Always on top: on at first, switched from the menu.
- Saving: the place, the height (in px, matched to the nearest step, so it still works when the steps change), and always-on-top are saved in `mascot-settings.json` in the application's settings folder (`MascotSettings`; a place on this PC's screens, so not part of a project). They are written when a drag ends, when the size or always-on-top changes, and when leaving (gathered after 0.5 s). On opening, when more than half of the window at the saved place would be off the screens (all monitors together), the place is dropped and the window starts at the bottom right (as after unplugging a monitor).
- It has no taskbar button (`WS_EX_TOOLWINDOW`) and shows a notification-area icon instead, added again when Explorer restarts.

## 7. Threads

- A thread of its own creates the window and runs its messages. Unity's main thread hands images and settings over under a lock and posts a message; it never touches the window's drawing.
- A newer image replaces the one waiting (only one waits). Up to 64 commands wait.

### 7.1 Leaving no window behind

When the application ends with the mascot out, the window must not stay on the desktop (the user's report, 2026-12-01: closing the Editor during Play left it).

- The shutdown (`ShutdownAsync`, `Dispose`) brings the mascot back. Even when a step of that fails, closing the window and showing the application's window always happen.
- `Application.quitting` (and `EditorApplication.quitting` in the Editor) brings it back too, as closing the Editor during Play ends Unity without the application's shutdown.
- The native DLL pins itself in memory when it opens a window (`GET_MODULE_HANDLE_EX_FLAG_PIN`). Unity unloads plugins when it ends; unloaded under the running window thread, the process did not end and the window stayed. Pinned, the window goes when the process ends.
- The last guard: when the caller has not been in touch (`vv_mascot_poll`, `vv_mascot_submit`) for 5 seconds, the window and its icon hide themselves, and come back when it is again.

## 8. Tests

- Native (`vv_mascot_tests`): the pixel conversion and flipping, the place after resizing, the C functions' argument checks, and opening a real window, showing an image, and closing it. `--hardware` shows a half-transparent square for two seconds.
- EditMode: `DesktopMascotMathTests` (sizes, the range of steps, the camera's place, the first place).
- PlayMode: `DesktopMascotTests`. A box on the avatar's layer is drawn opaque while the background and a box on another layer are transparent; the window's size; leaving cleans up.

## 9. Open issues

- A frame-rate cap while neither streaming nor recording (power saving).
- A shortcut to enter and leave (a global one that works while the application's window is hidden).
- A notice to check the avatar's terms of use.
