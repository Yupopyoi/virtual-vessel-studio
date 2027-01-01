using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Session;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Credentials;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.UI;

namespace VirtualVessel.Application.Startup
{
    /// <summary>
    /// Runs the startup and shutdown sequence of the application foundation.
    /// </summary>
    /// <remarks>
    /// Separated from the MonoBehaviour entry point so that the whole sequence, including Data Root
    /// failures and session markers, can be tested in EditMode with temporary directories.
    /// </remarks>
    internal sealed class ApplicationRuntime
    {
        private readonly ApplicationStartupOptions _options;
        private readonly BuildInfo _buildInfo;
        private readonly DataRootResolver _dataRootResolver;
        private readonly IMonotonicClock _monotonicClock;
        private readonly ISystemClock _systemClock;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;
        private readonly RuntimeEnvironment _environment;
        private readonly BufferedApplicationLog _log;
        private readonly Func<ApplicationCompositionContext, IReadOnlyList<ApplicationServiceDescriptor>> _compose;
        private readonly UiRoot _uiRoot;
        private readonly IFrameLoop _frameLoop;
        private readonly UnityEngine.Camera _mainCamera;

        private SessionMarker _sessionMarker;
        private bool _sessionMarkerWritten;
        private ApplicationState _startupFailureState = ApplicationState.NotStarted;

        public ApplicationRuntime(
            ApplicationStartupOptions options,
            BuildInfo buildInfo,
            RuntimeEnvironment environment,
            DataRootResolver dataRootResolver,
            IMonotonicClock monotonicClock,
            ISystemClock systemClock,
            IMainThreadDispatcher mainThreadDispatcher,
            BufferedApplicationLog log,
            Func<ApplicationCompositionContext, IReadOnlyList<ApplicationServiceDescriptor>> compose,
            UiRoot uiRoot = null,
            IFrameLoop frameLoop = null,
            UnityEngine.Camera mainCamera = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _buildInfo = buildInfo ?? throw new ArgumentNullException(nameof(buildInfo));
            _environment = environment;
            _dataRootResolver = dataRootResolver ?? throw new ArgumentNullException(nameof(dataRootResolver));
            _monotonicClock = monotonicClock ?? throw new ArgumentNullException(nameof(monotonicClock));
            _systemClock = systemClock ?? throw new ArgumentNullException(nameof(systemClock));
            _mainThreadDispatcher = mainThreadDispatcher ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _compose = compose ?? throw new ArgumentNullException(nameof(compose));
            _uiRoot = uiRoot;
            _frameLoop = frameLoop;
            _mainCamera = mainCamera;
        }

        public ApplicationState State => Host?.State ?? _startupFailureState;

        /// <summary>
        /// The parts of the data a reset asked for deletes at start (project data detailed design 6.1); none in tests
        /// unless they set them, so a test's folders never reach the user's secrets.
        /// </summary>
        public IReadOnlyList<AppDataPart> ResetParts { get; set; }

        /// <summary>Where the stream keys are kept; null for the user's own store.</summary>
        public ICredentialStore Credentials { get; set; }

        public ApplicationHost Host { get; private set; }

        public IDataRoot DataRoot { get; private set; }

        public SessionInfo Session { get; private set; }

        /// <summary>Folder of the small settings files such as ui-settings.json (system design 6.8).</summary>
        public string ConfigDirectory => _dataRootResolver.ConfigDirectory;

        /// <summary>The Data Root that could not be used, when that stopped startup; otherwise null.</summary>
        public string UnavailableDataRootPath { get; private set; }

        public async Task StartAsync()
        {
            if (State != ApplicationState.NotStarted)
            {
                throw new InvalidOperationException($"The application can only be started once. Current state: {State}.");
            }

            _startupFailureState = ApplicationState.Starting;
            _log.Write(ApplicationLogLevel.Information, $"Starting {_buildInfo}.");

            // First: nothing has opened a file of the app's yet.
            RunPendingReset();
            if (!TryResolveDataRoot())
            {
                _startupFailureState = ApplicationState.Failed;
                return;
            }

            StartSession();

            var context = new ApplicationCompositionContext(DataRoot, Session, _buildInfo, _environment, _monotonicClock, _systemClock, _mainThreadDispatcher, _log, _dataRootResolver.ConfigDirectory, _uiRoot, _frameLoop, _mainCamera, Credentials);
            IReadOnlyList<ApplicationServiceDescriptor> descriptors;
            try
            {
                descriptors = _compose(context);
            }
            catch (Exception exception)
            {
                _log.Write(ApplicationLogLevel.Error, "Failed to compose application services.", exception);
                _startupFailureState = ApplicationState.Failed;
                return;
            }

            Host = new ApplicationHost(descriptors, _monotonicClock, _log, _options.ShutdownTimeout);
            await Host.StartAsync();
        }

        public async Task StopAsync()
        {
            if (Host != null)
            {
                await Host.StopAsync();
            }

            EndSession();
        }

        /// <summary>Synchronous shutdown for the Editor's Play Mode exit.</summary>
        public void Stop()
        {
            Host?.Stop();
            EndSession();
        }

        private void RunPendingReset()
        {
            AppDataResetResult reset;
            try
            {
                reset = AppDataReset.RunPending(_dataRootResolver, _options.DataRootOverride, ResetParts);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log.Write(ApplicationLogLevel.Error, "The reset asked for could not be done.", exception);
                return;
            }

            if (!reset.Asked)
            {
                return;
            }

            if (!reset.Done)
            {
                _log.Write(ApplicationLogLevel.Warning, reset.Problem);
                return;
            }

            _log.Write(ApplicationLogLevel.Information, $"Reset as asked: {string.Join(", ", reset.Parts)}.");
            if (reset.Left.Count > 0)
            {
                _log.Write(ApplicationLogLevel.Warning, $"The reset left {reset.Left.Count} item(s) it could not delete, such as {reset.Left[0]}.");
            }

            if (reset.FailedParts.Count > 0)
            {
                _log.Write(ApplicationLogLevel.Warning, $"The reset could not finish {string.Join(", ", reset.FailedParts)}.");
            }
        }

        private bool TryResolveDataRoot()
        {
            try
            {
                DataRootResolution resolution = _dataRootResolver.Resolve(_options.DataRootOverride);
                DataRoot = resolution.DataRoot;
                foreach (string warning in resolution.Warnings)
                {
                    _log.Write(ApplicationLogLevel.Warning, warning);
                }

                _log.Write(ApplicationLogLevel.Information, $"Data Root: {DataRoot.RootPath} (source: {resolution.Source}).");
                return true;
            }
            catch (DataRootUnavailableException exception)
            {
                UnavailableDataRootPath = exception.Path;
                _log.Write(ApplicationLogLevel.Error, $"The Data Root '{exception.Path}' cannot be used. The application cannot start.", exception);
                return false;
            }
        }

        private void StartSession()
        {
            _sessionMarker = new SessionMarker(DataRoot.GetDirectory(DataRootDirectory.Logs));
            PreviousSession previous = _sessionMarker.ReadLeftover();
            Session = new SessionInfo(SessionInfo.NewSessionId(), _systemClock.UtcNow, previous);

            if (previous != null)
            {
                _log.Write(
                    ApplicationLogLevel.Warning,
                    $"The previous session did not exit normally (session: {previous.SessionId ?? "unknown"}, started: {previous.StartedAtUtc ?? "unknown"}, version: {previous.ApplicationVersion ?? "unknown"}).");
            }

            try
            {
                _sessionMarker.Write(Session, _buildInfo.ApplicationVersion);
                _sessionMarkerWritten = true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Without a marker, the next run cannot detect a crash of this run. Startup is still safe.
                _log.Write(ApplicationLogLevel.Warning, $"Failed to write the session marker at {_sessionMarker.FilePath}.", exception);
            }

            _log.Write(ApplicationLogLevel.Information, $"Session {Session.SessionId} started.");
        }

        private void EndSession()
        {
            if (!_sessionMarkerWritten)
            {
                return;
            }

            try
            {
                _sessionMarker.Delete();
                _sessionMarkerWritten = false;
                _log.Write(ApplicationLogLevel.Information, $"Session {Session.SessionId} ended normally.");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log.Write(ApplicationLogLevel.Warning, $"Failed to delete the session marker at {_sessionMarker.FilePath}. The next start will report an abnormal exit.", exception);
            }
        }
    }
}
