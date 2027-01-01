# Application Foundation Detailed Design

## 1. Purpose

This document defines the detailed design of the application foundation that all modules rely on.

It covers:

- application lifecycle (startup and shutdown)
- composition root (creating, wiring, and disposing services)
- persistent scene
- common basic elements (clock, main thread dispatch, session, build information)
- minimal resolution of the Data Root

Logging (system design Chapter 5), performance measurement (5.13, 15.2–15.4), and the UI foundation (Chapter 14) are built on this foundation as separate detailed designs.

Related system design sections:

- 2.4 Module Division Policy
- 2.5 Inter-module Cooperation
- 5.6 Session Identification
- 5.28 Startup and Exit Logs
- 5.29 Version Information
- 6.7–6.10 Data Storage Areas, Data Root
- 7.10 / 11.2 Scene Structure
- 9.11 / 15.7 Separating Real-time Processing from the Main Thread
- 15.10–15.13 Stability, Failure Isolation, Graceful Degradation

---

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Controlling the order of application startup and shutdown | Application |
| Creating and wiring the services provided by each module | Application (composition root) |
| Deciding degradation or fatal errors on startup failure | Application |
| Basic contracts such as clock and main thread dispatch | Core |
| Session ID and detecting abnormal termination of the previous session | Application |
| Providing version information | Application |
| Resolving and creating the Data Root | ProjectData |

This foundation does not implement the functions of each module.

Application manages only the creation order and lifetime of services and is not involved in the internal processing of each service.

---

## 3. Module Boundaries

```text
VirtualVessel.Application   Composition root. May reference all modules
        ↓
VirtualVessel.ProjectData   Data Root resolution (minimal scope in this document)
        ↓
VirtualVessel.Core          Basic contracts independent of modules
```

Assemblies, namespaces, and reference directions follow `docs/en/development/unity-project-structure.md`.

Feature modules do not reference Application. Dependencies that a feature module needs are passed by Application as constructor arguments at creation.

Because Diagnostics is an assembly below ProjectData, it does not reference `IDataRoot`. Application obtains the log output directory from the Data Root and passes it as a path when creating the logging service.

No static service locator or global context that holds all services and allows arbitrary retrieval is provided. When components in the persistent scene need dependencies, the composition explicitly calls their initialization methods to pass them.

---

## 4. Main Classes and Interfaces

### 4.1 Core

| Name | Kind | Summary |
|---|---|---|
| `IApplicationService` | Interface | Contract for services whose lifetime the application manages |
| `IMonotonicClock` | Interface | Monotonically increasing high-resolution time |
| `ISystemClock` | Interface | Wall-clock time (UTC) |
| `IMainThreadDispatcher` | Interface | Passes work from any thread to the main thread |
| `StopwatchMonotonicClock` / `UtcSystemClock` | Class | Clock implementations. On Windows the monotonic clock reads QueryPerformanceCounter itself: the native plugins time audio and video in QPC values, and Unity's `Stopwatch` counts at the same rate from another zero (recording detailed design 8.1) |
| `MainThreadDispatcher` | Class | Queue-based implementation of `IMainThreadDispatcher`. The owner of the main thread calls `Drain` every frame |
| `IFrameLoop` / `FrameLoop` | Interface / Class | Registers and calls work run on the main thread every frame (5.5) |

The clocks and `MainThreadDispatcher` are pure .NET code that does not depend on UnityEngine and do not belong to a specific module, so they are placed in Core. This allows fast EditMode tests and reuse in other modules' tests.

### 4.2 Application

| Name | Kind | Summary |
|---|---|---|
| `ApplicationBootstrap` | MonoBehaviour | The single entry point placed in the persistent scene. Connects the Unity lifecycle with `ApplicationRuntime` and calls `MainThreadDispatcher.Drain` and `FrameLoop.Tick` every frame |
| `ApplicationRuntime` | Internal class | Runs the startup / shutdown sequence (Data Root resolution, session, composition, host). Separated from `ApplicationBootstrap` so that the parts that do not depend on UnityEngine can be tested in EditMode |
| `ApplicationHost` | Internal class | Manages the startup / shutdown order and state of services |
| `ApplicationComposition` | Internal class | Explicitly describes which services are created, in what order, and with which dependencies |
| `ApplicationServiceDescriptor` | Internal class | Service name, criticality, dependencies, initialization timeout, and creation logic |
| `ApplicationStartupOptions` | Public class | Developer-facing startup settings such as the Data Root override and shutdown timeout |
| `BufferedApplicationLog` | Internal class | Keeps foundation log entries from before and around the logging service in memory, and also writes them to the Unity console |
| `ApplicationState` | Enum | State of the whole application |
| `SessionInfo` | Public class | Session ID, start time, and whether the previous session terminated abnormally |
| `SessionMarker` | Internal class | Reads and writes the session marker |
| `BuildInfo` | Public class | Application version, Unity version, build identifier |
| `PersistentScenePlayModeStarter` | Editor | Always starts Play Mode from the persistent scene in the Editor |

### 4.3 ProjectData

| Name | Kind | Summary |
|---|---|---|
| `IDataRoot` | Interface | Provides the resolved Data Root path and standard subdirectories |
| `DataRootResolver` | Internal class | Determines the Data Root from `bootstrap.json`, etc., and checks creation and writability. Also provides the settings folder (`ConfigDirectory`) |
| `FileNames` | Static class | Whether an ID or name can become a file or folder name under the Data Root without reaching outside its folder (`IsPlainName`). Every store that builds a path from an ID or a name it was given checks with it |
| `ConfigFileStore<T>` | Class | Reads and writes one settings file (11.1) |
| `ConfigDocument` / `ConfigMigration` | Class | Named access to settings fields for migrations, and one migration step. `ConfigDocument.Parse` also reads bundled read-only data, such as UI string tables |
| `ConfigLoadResult<T>` | Class | Load result (status and notes for the log) |

---

## 5. Public API

### 5.1 IApplicationService

```csharp
public interface IApplicationService : IDisposable
{
    string Name { get; }

    Task InitializeAsync(CancellationToken cancellationToken);

    Task ShutdownAsync(CancellationToken cancellationToken);
}
```

- `InitializeAsync` is called exactly once at application startup.
- `ShutdownAsync` is called only for services that started successfully, in reverse startup order.
- `Dispose` is called last regardless of whether `ShutdownAsync` succeeded.
- Both methods are started on the main thread.
- When Play Mode is exited in the Editor, the host waits synchronously on the main thread for `ShutdownAsync` to complete (see 7.2). Therefore, `ShutdownAsync` must not await work that resumes on the main thread after shutdown starts. Main-thread cleanup is done synchronously first, and `ConfigureAwait(false)` is used for any remaining waits.

### 5.2 Clock

```csharp
public interface IMonotonicClock
{
    long GetTimestamp();

    long Frequency { get; }

    TimeSpan GetElapsed(long startTimestamp, long endTimestamp);
}

public interface ISystemClock
{
    DateTimeOffset UtcNow { get; }
}
```

- `IMonotonicClock` is used for computing time differences, such as processing time measurement, performance measurement, and A/V synchronization.
- `ISystemClock` is used for human-readable time, such as log timestamps.
- `ISystemClock` is not used to compute time differences.

### 5.3 IMainThreadDispatcher

```csharp
public interface IMainThreadDispatcher
{
    bool IsMainThread { get; }

    void Post(Action action);
}
```

- `Post` can be called from any thread and does not block the caller.
- Posted work runs in order on the main thread within the next Unity frame.
- High-frequency processing such as the audio thread does not call `Post` every time; it is used only on state changes.

### 5.4 IDataRoot

```csharp
public interface IDataRoot
{
    string RootPath { get; }

    string GetDirectory(DataRootDirectory directory);
}
```

`DataRootDirectory` is an enum representing the standard directories of system design 6.10 (Projects, Profiles, Avatars, Logs, Cache, etc.).

### 5.5 IFrameLoop

```csharp
public interface IFrameLoop
{
    IDisposable Register(Action tick);
}
```

- Registers work called on the main thread every frame; disposing the returned value removes it. It is for work that follows Unity frames, such as uploading captured video to a texture (Capture detailed design 7.3).
- `ApplicationBootstrap.Update` calls `FrameLoop.Tick` after `MainThreadDispatcher.Drain`, which calls the work in registration order.
- One piece of work throwing does not stop the others. The exception is recorded as an error; later exceptions from the same work are not recorded.
- Work registered during a call runs from the next frame. Removal takes effect at once: work not yet called is skipped, so nothing runs after its owner was disposed.
- The composition passes it explicitly to the factories of the services that need it; it is not a static instance.
- `FrameLoop` is pure .NET code that does not depend on UnityEngine, so EditMode tests can call `Tick` directly.

---

## 6. Data Model

### 6.1 ApplicationState

```text
NotStarted
Starting
Running
ShuttingDown
Stopped
Failed
```

Even if some optional services fail, the state is `Running`; per-service state is held separately (see 8.3).

### 6.2 Service Criticality

| Criticality | Handling on failure |
|---|---|
| Required | The application becomes `Failed`, and subsequent services are not started |
| Optional | The service is marked unavailable, and startup continues (graceful degradation) |

Required is limited to services without which neither diagnosis nor recovery is possible.

In the initial stage, Data Root resolution and logging are required.

### 6.3 bootstrap.json

The format of `%LOCALAPPDATA%\VirtualVesselStudio\bootstrap.json` from system design 6.8 is as follows.

```json
{
  "schemaVersion": 1,
  "dataRoot": "D:\\VirtualVesselStudioData"
}
```

- `dataRoot` is optional.
- Unknown properties are preserved and not discarded (CLAUDE.md 25).

### 6.4 Session Marker

```text
<Data Root>/Logs/session.lock
```

```json
{
  "sessionId": "<id>",
  "startedAtUtc": "<ISO 8601>",
  "applicationVersion": "<version>"
}
```

---

## 7. State / Lifecycle

### 7.1 Startup

A built application runs one instance at a time (Unity's `forceSingleInstance`). Two instances would fight over the camera, the microphone, and the capture devices, write the same settings and logs, and could publish the same stream key twice.

The app opens as a normal window, maximized, not as a full screen that hides the taskbar (user decision, 2026-11-14): while streaming it is used beside a browser, the chat, and the game. The window can be resized, and restored it is 1280×720. The player settings (`fullscreenMode` set to Windowed, `resizableWindow`) are not enough: Unity saves the last display mode per user and uses it next time, and earlier versions saved full screen. So at startup `ApplicationBootstrap` turns a full screen back into a window and then maximizes it (`ApplicationWindow.OpenMaximized`). Unity shows and sizes the window during the first frames, which undid an earlier maximize and left it at 1280×720 (2026-11-15), so the maximize waits for frames to be drawn, checks that it held, and tries again until it does (for about two seconds). In the Editor it does nothing.

```mermaid
sequenceDiagram
    participant Unity
    participant Bootstrap as ApplicationBootstrap
    participant Host as ApplicationHost
    participant Services as Services

    Unity->>Bootstrap: Awake
    Bootstrap->>Host: Create(Composition, Options)
    Bootstrap->>Host: StartAsync()
    Host->>Host: Create clock / BuildInfo / session
    loop In composition order
        Host->>Services: Create
        Host->>Services: InitializeAsync(timeout)
        Services-->>Host: Success / failure
    end
    Host-->>Bootstrap: Running or Failed
```

1. Create the clock and build information.
2. Generate the session ID.
3. Resolve the Data Root.
4. Check whether a previous session marker exists; if it remains, determine that the previous session terminated abnormally.
5. Write a new session marker.
6. Create services in the order described in the composition and call `InitializeAsync`.
7. Become `Running` when all required services succeed.

### 7.2 Shutdown

1. On Unity's `Application.wantsToQuit`, return `false` the first time and start shutdown. Hide the player window as it starts: frames are still drawn while the shutdown takes the UI, the avatar, and the stage down, so without this the bare default sky shows for a moment before the window closes (2026-11-14). The shutdown timeout bounds the shutdown, so the hidden process does not linger. The Editor's window is not hidden.
2. Call `ShutdownAsync` on services that started successfully, in reverse startup order.
3. `Dispose` all services.
4. Delete the session marker (recording a normal exit).
5. Set the state to `Stopped` and call `Application.Quit()` again in the next frame's `Update`. Called in the shutdown's own continuation, the quit was cancelled and the window stayed open on an empty scene (2026-11-14): when every service stops without waiting, the continuation runs inside the `wantsToQuit` that began the shutdown, whose answer `false` cancels the quit, and a continuation off the main thread cannot call `Application.Quit()`.

The Quit item in the UI calls `Application.Quit()` after its confirmation and takes the same path. Streams and recordings are closed here too.

A timeout is set for the whole shutdown; if exceeded, the remaining processing is abandoned and the application exits. Services that timed out are recorded.

When Play Mode is exited in the Editor, Unity does not raise `Application.wantsToQuit` and does not wait for asynchronous work. Therefore, the same sequence runs synchronously in `OnApplicationQuit`. Each service's `ShutdownAsync` is then waited for synchronously on the main thread and cut off within the shutdown timeout. When scripts are recompiled during Play Mode, the same sequence runs just before the reload (`AssemblyReloadEvents.beforeAssemblyReload`): a reload does not go through quitting, and if nothing stops them, native threads keep running with no way left to reach them (the sound went on until the Editor was closed, 2026-10-31). When the Editor itself is closed during Play Mode, the same sequence runs just before it closes (`EditorApplication.quitting`): Unity then ended without the application's shutdown, the tracking camera was never stopped, the Editor's process did not end and kept holding the camera, and the desktop mascot stayed (2026-12-01).

If shutdown happens in the middle of startup, services that are still initializing are disposed without `ShutdownAsync` being called.

### 7.3 State Transitions

```mermaid
stateDiagram-v2
    [*] --> NotStarted
    NotStarted --> Starting
    Starting --> Running
    Starting --> Failed : Required service failed
    Running --> ShuttingDown
    Failed --> ShuttingDown
    ShuttingDown --> Stopped
    Stopped --> [*]
```

Even in the `Failed` state, shutdown runs normally and stops services that had started successfully.

---

## 8. Main Sequences

### 8.1 Required Service Failure

1. Detect the exception or timeout.
2. Record the failed service name, exception, and elapsed time.
3. Do not create subsequent services.
4. Stop started services in reverse order.
5. Enter the `Failed` state and notify the user that the application cannot start.

The user-facing screen is the startup problem screen in UI foundation detailed design 7.9. After startup, `ApplicationBootstrap` calls `UiRoot.ShowStartupProblem` when the state is `Failed` or when the UI service (`UI`) is not running. When the cause is an unusable Data Root, the screen says so and shows the folder path.

### 8.2 Optional Service Failure

1. Record the failure.
2. Register the service as unavailable.
3. Do not create services that depend on it (the composition makes dependencies explicit).
4. Continue startup.

### 8.3 Exposing Service State

`ApplicationHost` holds the following for each service and makes it available to diagnostics:

- service name
- criticality
- state (NotCreated / Initializing / Running / Failed / Stopped)
- startup duration
- failure reason

---

## 9. Threading / async

- Startup and shutdown processing in `ApplicationHost` runs on the main thread.
- If heavy processing is done in `InitializeAsync` / `ShutdownAsync`, each service is responsible for moving it to a worker thread.
- Application passes a `CancellationToken` shared by all services and cancels it when shutdown starts.
- `async void` is not used. The entry point called from Unity is limited to `ApplicationBootstrap`, which always catches exceptions.
- `MainThreadDispatcher` only adds to an internal queue and does not block the calling thread. The per-frame drain has an item limit to avoid concentrating load in one frame.

---

## 10. Configuration

Startup behavior is specified with `ApplicationStartupOptions`.

| Item | Default | Purpose |
|---|---|---|
| Data Root override | None | Use a temporary directory for tests and development |
| Place of the user's data (app data) | None (`%LOCALAPPDATA%`) | Run the whole application with its settings, data, and stream keys all separate from the user's |
| Service initialize timeout | Per service (default 10 seconds) | Prevent indefinite waiting at startup |
| Shutdown timeout | 10 seconds | Prevent indefinite waiting at shutdown |

The Data Root override can be specified from the following. It is not shown in the normal user UI.

1. The command-line argument `--data-root <path>`
2. The environment variable `VIRTUAL_VESSEL_DATA_ROOT`

If both are specified, the command-line argument takes precedence. The environment variable is used so that PlayMode tests and CI do not use the developer's real Data Root.

The app data is given with the command-line argument `--app-data <path>` or the environment variable `VIRTUAL_VESSEL_APP_DATA` (the argument takes precedence). It stands in for `%LOCALAPPDATA%`, so `bootstrap.json`, Config, and the default Data Root are under it. Stream keys are kept in Windows credentials under names of that folder's own. With the Data Root override alone, the settings and credentials would be the user's, so tests of the whole application use this (`tests/system`, `Application/Tests/System`). Only the default place of Voice Lab's environment stays the same (activating Voice Lab is not part of these tests).

---

## 11. Storage

| Target | Location |
|---|---|
| `bootstrap.json` | `%LOCALAPPDATA%\VirtualVesselStudio\` |
| Settings files (`ui-settings.json`, etc.) | `%LOCALAPPDATA%\VirtualVesselStudio\Config\` (system design 6.8). Not affected by the Data Root override |
| Session marker | `<Data Root>/Logs/session.lock` |

### Data Root Resolution Order

1. The Data Root override in `ApplicationStartupOptions`
2. `dataRoot` in `bootstrap.json`
3. The default `%LOCALAPPDATA%\VirtualVesselStudio\Data`

After resolution, the standard directories of system design 6.10 that the foundation uses (Logs, Cache) are created, and writability is checked.

Changing and migrating the Data Root (system design 6.26) is out of scope for this document.

### 11.1 Reading and Writing Settings Files (ConfigFileStore)

Settings files are user assets (CLAUDE.md Chapter 25). One `ConfigFileStore<T>` is created per kind of settings and read and written with `Load()` and `Save()`.

```csharp
var store = new ConfigFileStore<UiSettings>(
    resolver.ConfigDirectory, "ui-settings.json", currentVersion: 1,
    createDefault: () => new UiSettings(), clock: systemClock, migrations: null);
ConfigLoadResult<UiSettings> result = store.Load();
store.Save(result.Value);
```

| Situation | Behavior |
|---|---|
| No file | Returns the default (`Created`) |
| Older version | Applies migrations one step at a time (`Migrated`, system design 6.15) |
| Newer version | Reads the known fields. On save, keeps unknown fields and the version number (`NewerVersion`), so the newer version does not migrate the file twice |
| Fields unknown to this version | Kept as read and written back on save, including nested ones |
| Some field has the wrong type | Only that field falls back to its default, and a note is returned |
| Not valid JSON, no `schemaVersion`, a failed migration, or over 1 MiB | Moved aside to `<name>.broken-<timestamp>.json`; continues with defaults (`Recovered`) |
| Save | Writes a temporary file (`<name>.tmp`), flushes it to disk, then replaces the original. On failure the original is unchanged |

- ProjectData does not depend on logging. The caller records the load result's notes (`Warnings`) in the log.
- Migrations work on fields by name (dot-separated, such as `"audio.inputDevice"`) through `ConfigDocument`, so the JSON library's types do not leave the module.
- Other modules that read bundled JSON data use `ConfigDocument.Parse(text)`. It throws `FormatException` unless the text is a JSON object.
- Data checked field by field as it is read, such as untrusted data, uses `JsonValue.Parse(text, maxDepth)`, or `ParseList` for a list (the designs of the stream parts, GitHub's releases). A value of another type is not replaced with a default; the caller looks at its `Kind` and refuses it.
- Settings kept in a list derive from `ExtensibleSettings`. `ConfigFileStore` replaces lists whole, so each element carries the fields it does not know.
- Strings that look like dates (such as `"2026-10-13"`) stay strings and are not read as dates, because reading them as dates would change their text when written back.
- Field names are the C# property names in camelCase.

**JSON library**

| Item | Contents |
|---|---|
| Package | `com.unity.nuget.newtonsoft-json` 3.2.2 (maintained by Unity Technologies; Newtonsoft.Json 13.0.2) |
| License | The package as a whole is under the Unity Companion License. The bundled `Newtonsoft.Json.dll` and `Json.Net.Unity3D` are MIT |
| Distribution | Include the MIT copyright notices and license text in the third-party license list of the distribution |
| Scope | Only ProjectData's `Config/`. The DLL is automatically referenceable from every assembly, so `JsonLibraryBoundaryTests` detects use from other modules |

Unity's built-in `JsonUtility` handles only fields defined on the class and cannot keep unknown fields to write them back, so it is not used. Reading the existing `bootstrap.json` stays on `JsonUtility`, because its fields are fixed and it is never written.

---

## 12. Error Handling and Recovery

| Event | Handling |
|---|---|
| `bootstrap.json` is corrupted | Use the default Data Root; keep the file without overwriting it. Record a warning |
| The specified Data Root is not writable | Required failure, `Failed`. Prompt the user to check the Data Root |
| The session marker cannot be written | Continue startup and record a warning |
| Optional service failure | Degrade and continue as in 8.2 |
| Shutdown timeout | Record it and continue exiting |

---

## 13. Logging and Diagnostics

This foundation records the following. The concrete output method is defined in the logging detailed design.

- At startup: application version, Unity version, OS, Data Root, session ID, and whether the previous session terminated abnormally (system design 5.28)
- Startup results and durations of each service
- At shutdown: normal exit, shutdown duration, and what timed out

Records produced before the logging service starts are kept in memory and output after logging starts.

---

## 14. Testing Strategy

| Kind | Target |
|---|---|
| EditMode | Startup order, reverse-order shutdown, behavior on required / optional failure, timeout, guaranteed dispose (using fake services) |
| EditMode | Data Root resolution order, corrupted `bootstrap.json`, unwritable directory (using temporary directories) |
| EditMode | Detecting abnormal termination of the previous session with the session marker |
| EditMode | Ordering guarantee and item limit of the main thread dispatcher |
| EditMode | `FrameLoop` call order, isolating exceptions, removing registrations, registering during a call |
| PlayMode | Loading the persistent scene, reaching `Running`, and shutting down normally |

`ApplicationHost` is implemented without depending on UnityEngine so that it can be tested quickly in EditMode.

---

## 15. Performance

- The duration of the whole startup and of each service is recorded so that startup time regressions can be detected.
- `IMonotonicClock.GetTimestamp` does not allocate.
- `IMainThreadDispatcher.Post` does not block for long periods on locks.

---

## 16. Directory / Namespace

```text
Assets/VirtualVessel/
├─ Core/
│  ├─ Runtime/                      VirtualVessel.Core (noEngineReferences)
│  │  ├─ Lifecycle/IApplicationService.cs
│  │  ├─ Time/IMonotonicClock.cs, ISystemClock.cs, StopwatchMonotonicClock.cs, UtcSystemClock.cs
│  │  └─ Threading/IMainThreadDispatcher.cs, MainThreadDispatcher.cs
│  └─ Tests/EditMode/
│
├─ Application/
│  ├─ Runtime/                      VirtualVessel.Application
│  │  ├─ ApplicationBootstrap.cs
│  │  ├─ Hosting/ApplicationHost.cs, ApplicationServiceDescriptor.cs, ...
│  │  ├─ Startup/ApplicationRuntime.cs, ApplicationComposition.cs (+ .Modules.cs; the services by module in .Services.cs, .Audio.cs, .Video.cs, .Avatar.cs, .Screens.cs), ApplicationCompositionContext.cs, ApplicationStartupOptions.cs
│  │  ├─ Logging/ApplicationLog.cs
│  │  ├─ Session/SessionInfo.cs, SessionMarker.cs
│  │  └─ Build/BuildInfo.cs
│  ├─ Editor/                       VirtualVessel.Application.Editor
│  │  └─ PersistentScenePlayModeStarter.cs
│  └─ Tests/EditMode/, Tests/PlayMode/
│
└─ ProjectData/
   ├─ Runtime/                      VirtualVessel.ProjectData
   │  ├─ DataRoot/IDataRoot.cs, DataRootResolver.cs, BootstrapSettings.cs, ...
   │  └─ Config/ConfigFileStore.cs, ConfigDocument.cs, ConfigLoadResult.cs
   └─ Tests/EditMode/

Assets/Scenes/
└─ Persistent.unity                 Build index 0
```

The `SampleScene` left from the URP template was removed from the build settings and deleted when `Persistent.unity` was created.

Even when Play Mode is started in the Editor from a scene other than the persistent scene, `PersistentScenePlayModeStarter` sets `EditorSceneManager.playModeStartScene` so that Play Mode starts from the persistent scene.

Because PlayMode tests also enter Play Mode, this setting is cleared while tests run and in batch mode. This prevents tests from starting the real application against the developer's Data Root.

---

## 17. Open Issues

| Item | Planned handling |
|---|---|
| Embedding the build identifier (Git commit, etc.) | Done: the release build (`ReleaseBuild`) writes `StreamingAssets/build-id.txt`, and `BuildInfo` reads it |
| Preventing multiple instances from running at the same time (conflicting use of the same Data Root) | Designed separately after confirming the need |
| Changing and migrating the Data Root | Project / Data detailed design |
| Choosing the Data Root during first-time setup (show the default, allow changing it, and explain the storage size) | UI foundation and Project / Data detailed designs (system design 14.32) |
| Opening the Data Root in Explorer from the setup screen | UI foundation and Project / Data detailed designs |

The default Data Root is under `%LOCALAPPDATA%` (a hidden folder), which makes it hard for users to find. Therefore, the default is kept unchanged, and the two functions above let users notice and check the storage location.

The Documents folder is not used as the default because it may be synchronized with OneDrive, etc., which can cause problems with large datasets and synchronized SQLite files.
