using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Startup;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Credentials;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.UI;

namespace VirtualVessel.Application
{
    /// <summary>
    /// The single entry point of the application, placed in the persistent scene.
    /// </summary>
    /// <remarks>
    /// Connects the Unity lifecycle (Awake, Update, quit) to <see cref="ApplicationRuntime"/> and owns
    /// nothing else. It deliberately exposes no static instance: services receive their dependencies
    /// from the composition root, not from a global lookup.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class ApplicationBootstrap : MonoBehaviour
    {
        // Bounds how much posted work can run in one frame so a burst cannot cause a frame spike.
        private const int MaxDispatchedActionsPerFrame = 256;

        [SerializeField]
        [Tooltip("The UI entry point in the persistent scene. Without it the application runs with no UI.")]
        private UiRoot _uiRoot;

        [SerializeField]
        [Tooltip("The Main Camera in the persistent scene, which renders the stream video. Without it there is no stream video.")]
        private Camera _mainCamera;

        private MainThreadDispatcher _dispatcher;
        private FrameLoop _frameLoop;
        private BufferedApplicationLog _log;
        private ApplicationRuntime _runtime;
        private Task _startTask;
        private Task _stopTask;
        private bool _quitAllowed;
        private volatile bool _quitWhenStopped;

        internal ApplicationState State => _runtime?.State ?? ApplicationState.NotStarted;

        internal ApplicationRuntime Runtime => _runtime;

        /// <summary>Ends the application; a system test replaces it, as ending Play would end the test run.</summary>
        internal Action QuitApplication { get; set; } = QuitUnity;

        private void Awake()
        {
            if (FindObjectsByType<ApplicationBootstrap>().Length > 1)
            {
                Debug.LogError($"[Application] More than one {nameof(ApplicationBootstrap)} exists. The duplicate on '{name}' is destroyed.");
                Destroy(gameObject);
                return;
            }

            StartCoroutine(ApplicationWindow.OpenMaximized());

            var systemClock = new UtcSystemClock();
            _dispatcher = new MainThreadDispatcher();
            _frameLoop = new FrameLoop();
            _log = new BufferedApplicationLog(() => systemClock.UtcNow, WriteToUnityConsole);

            ApplicationStartupOptions options = ApplicationStartupOptions.FromEnvironment(
                Environment.GetCommandLineArgs(),
                Environment.GetEnvironmentVariable);
            var credentials = new WindowsCredentialStore(options.AppDataOverride == null ? WindowsCredentialStore.DefaultPrefix : WindowsCredentialStore.PrefixFor(options.AppDataOverride));

            _runtime = new ApplicationRuntime(
                options,
                BuildInfo.FromUnity(),
                UnityEngine.Application.isEditor ? RuntimeEnvironment.Editor : RuntimeEnvironment.Player,
                options.AppDataOverride == null ? DataRootResolver.ForCurrentUser() : new DataRootResolver(options.AppDataOverride),
                new StopwatchMonotonicClock(),
                systemClock,
                _dispatcher,
                _log,
                ApplicationComposition.Create,
                _uiRoot,
                _frameLoop,
                _mainCamera);
            _runtime.ResetParts = AppDataParts.Create(() => credentials.RemoveAll().Status == CredentialStatus.Ok);
            _runtime.Credentials = credentials;

            UnityEngine.Application.wantsToQuit += OnWantsToQuit;
            if (_uiRoot != null)
            {
                _uiRoot.QuitConfirmed += Quit;
            }

#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            UnityEditor.EditorApplication.quitting += OnEditorQuitting;
#endif
            _startTask = StartRuntimeAsync();
        }

        private void Update()
        {
            // Quit on the frame after the shutdown finished: here it is always the main thread, and never inside
            // wantsToQuit (see StopRuntimeAndQuitAsync).
            if (_quitWhenStopped)
            {
                _quitWhenStopped = false;
                UnityEngine.Application.Quit();
                return;
            }

            _dispatcher?.Drain(MaxDispatchedActionsPerFrame, OnDispatchedActionFailed);
            _frameLoop?.Tick(OnFrameWorkFailed);
        }

        private void OnApplicationQuit()
        {
            // In the Editor, exiting Play Mode does not raise wantsToQuit and does not wait for
            // asynchronous work, so shut down synchronously here. In a player build the asynchronous
            // path below has already run, and this does nothing.
            StopNow();
        }

        private void StopNow()
        {
            if (_runtime != null && _stopTask == null)
            {
                try
                {
                    _runtime.Stop();
                }
                catch (Exception exception)
                {
                    _log.Write(ApplicationLogLevel.Error, "Unexpected failure during synchronous shutdown.", exception);
                }
            }
        }

        private void OnDestroy()
        {
            UnityEngine.Application.wantsToQuit -= OnWantsToQuit;
            if (_uiRoot != null)
            {
                _uiRoot.QuitConfirmed -= Quit;
            }

#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            UnityEditor.EditorApplication.quitting -= OnEditorQuitting;
#endif
        }

#if UNITY_EDITOR
        // Closing the Editor during Play ended Unity without the services stopping: the tracking camera kept running,
        // the Editor's process never ended and held the camera, and the desktop mascot stayed on the desktop (user's
        // report, 2026-12-01). Stopping here lets each service release what it holds before Unity tears down.
        private void OnEditorQuitting()
        {
            _log?.Write(ApplicationLogLevel.Information, "The Editor is closing during Play. The application stops.");
            StopNow();
        }

        // A recompile during Play replaces the managed world without quitting. Nothing would stop the
        // services, and native threads whose handles are lost keep running until the Editor closes:
        // the game's sound goes on playing after Play ends.
        private void OnBeforeAssemblyReload()
        {
            _log?.Write(ApplicationLogLevel.Warning, "Scripts were recompiled during Play. The application stops; stop Play and start it again.");
            StopNow();
        }
#endif

        /// <summary>
        /// Starts the asynchronous shutdown without quitting Unity. Used by tests.
        /// </summary>
        internal Task ShutdownAsync()
        {
            if (_stopTask == null)
            {
                _stopTask = StopRuntimeAsync();
            }

            return _stopTask;
        }

        private bool OnWantsToQuit()
        {
            if (_quitAllowed)
            {
                return true;
            }

            // Cancel the first quit request, shut down asynchronously, then quit again.
            if (_stopTask == null)
            {
                // The user asked to quit; what the shutdown leaves on screen is not worth showing.
                ApplicationWindow.Hide();
                _stopTask = StopRuntimeAndQuitAsync();
            }

            return false;
        }

        private async Task StartRuntimeAsync()
        {
            try
            {
                await _runtime.StartAsync();
            }
            catch (Exception exception)
            {
                _log.Write(ApplicationLogLevel.Error, "Unexpected failure during application startup.", exception);
            }

            ShowStartupProblemIfNeeded();
            ConfirmUpdate();
        }

        // Tells the updater that this version works, or it puts the old one back. A missing Data Root is not the new
        // version's fault, and the screen for it is up.
        private void ConfirmUpdate()
        {
            if (_runtime.State != ApplicationState.Running && _runtime.UnavailableDataRootPath == null)
            {
                return;
            }

            try
            {
                RuntimeEnvironment environment = UnityEngine.Application.isEditor ? RuntimeEnvironment.Editor : RuntimeEnvironment.Player;
                ApplicationComposition.GetUpdateFolder(environment, UnityEngine.Application.dataPath)?.MarkStarted();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log.Write(ApplicationLogLevel.Warning, "The updater could not be told that the application started.", exception);
            }
        }

        private void ShowStartupProblemIfNeeded()
        {
            if (_uiRoot == null)
            {
                return;
            }

            ApplicationServiceStatus ui = _runtime.Host?.Services.FirstOrDefault(status => status.Name == UiApplicationService.ServiceName);
            StartupProblemKind? problem = StartupProblemPolicy.Decide(_runtime.State, _runtime.UnavailableDataRootPath != null, ui?.State);
            if (problem == null)
            {
                return;
            }

            try
            {
                _uiRoot.ShowStartupProblem(problem.Value, _runtime.UnavailableDataRootPath, _runtime.ConfigDirectory, Quit);
                _log.Write(ApplicationLogLevel.Warning, $"Showing the startup problem screen ({problem.Value}).");
            }
            catch (Exception exception)
            {
                _log.Write(ApplicationLogLevel.Error, "Failed to show the startup problem screen.", exception);
            }
        }

        private void Quit()
        {
            QuitApplication();
        }

        private static void QuitUnity()
        {
#if UNITY_EDITOR
            // Application.Quit does nothing in the Editor; leaving Play Mode runs the same shutdown.
            UnityEditor.EditorApplication.isPlaying = false;
#else
            UnityEngine.Application.Quit();
#endif
        }

        private async Task StopRuntimeAsync()
        {
            try
            {
                if (_startTask != null)
                {
                    await _startTask;
                }

                await _runtime.StopAsync();
            }
            catch (Exception exception)
            {
                _log.Write(ApplicationLogLevel.Error, "Unexpected failure during application shutdown.", exception);
            }
        }

        // The quit itself waits for the next Update. Called here, it was lost (2026-11-14, the quit button left the
        // window open on an empty scene): when every service stops without waiting, this runs inside the wantsToQuit
        // that started it, whose answer (false) cancels the quit; and a continuation off the main thread cannot quit.
        private async Task StopRuntimeAndQuitAsync()
        {
            await StopRuntimeAsync();
            _quitAllowed = true;
            _quitWhenStopped = true;
        }

        private void OnFrameWorkFailed(Exception exception)
        {
            _log.Write(ApplicationLogLevel.Error, "Per-frame work failed. Its later failures are not recorded.", exception);
        }

        private void OnDispatchedActionFailed(Exception exception)
        {
            _log.Write(ApplicationLogLevel.Error, "An action posted to the main thread failed.", exception);
        }

        private static void WriteToUnityConsole(ApplicationLogEntry entry)
        {
            string message = $"[Application] {entry.Message}";
            switch (entry.Level)
            {
                case ApplicationLogLevel.Error:
                    Debug.LogError(entry.Exception == null ? message : $"{message}\n{entry.Exception}");
                    break;
                case ApplicationLogLevel.Warning:
                    Debug.LogWarning(entry.Exception == null ? message : $"{message}\n{entry.Exception}");
                    break;
                default:
                    Debug.Log(message);
                    break;
            }
        }
    }
}
