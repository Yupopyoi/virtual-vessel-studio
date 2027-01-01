using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Updates
{
    /// <summary>What the update service is given by the composition.</summary>
    public sealed class AppUpdateOptions
    {
        public ReleaseVersion Current { get; set; }

        /// <summary>Where the application is installed; null where it cannot replace itself, as in the Editor.</summary>
        public UpdateFolder Folder { get; set; }

        public IReadOnlyList<UpdateKey> Keys { get; set; } = UpdateKeys.Accepted;

        /// <summary>Whether new versions are looked for without being asked, as far as the user's setting allows it.</summary>
        public bool ChecksByItself { get; set; }

        /// <summary>Whether a stream or a recording runs, during which no update is begun; asked on the main thread.</summary>
        public Func<bool> IsLive { get; set; }

        /// <summary>
        /// Whether something runs that closing would break; asked on the main thread. Also what <see cref="IsLive"/> tells,
        /// as a stream can start while an update is downloaded.
        /// </summary>
        public Func<bool> IsBusy { get; set; }

        /// <summary>Ends the application the normal way, without asking; called on the main thread.</summary>
        public Action Quit { get; set; }

        public Action<string> OpenUrl { get; set; }

        /// <summary>How often the end of what <see cref="IsBusy"/> tells is looked for.</summary>
        public TimeSpan BusyInterval { get; set; } = TimeSpan.FromSeconds(1);
    }

    /// <summary>
    /// Looks for a new version on GitHub, downloads and checks it, and hands it to the updater (app update detailed
    /// design 3). The network and the files are worked on in the background; the status is a snapshot the screens read.
    /// </summary>
    public sealed class AppUpdateService : IApplicationService, IAppUpdates
    {
        public const string ServiceName = "AppUpdates";

        /// <summary>How often a running application looks again.</summary>
        public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        private const int CleanUpAttempts = 60;
        private static readonly TimeSpan s_cleanUpInterval = TimeSpan.FromSeconds(5);
        private const int MaxListBytes = 4 * 1024 * 1024;
        private const int MaxManifestBytes = 64 * 1024;
        private const long SpareBytes = 200L * 1024 * 1024;

        private readonly AppUpdateOptions _options;
        private readonly IUpdateSource _source;
        private readonly ConfigFileStore<UpdateSettings> _store;
        private readonly IMainThreadDispatcher _mainThread;
        private readonly ILog _log;
        private readonly object _folderGate = new object();
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private CancellationTokenSource _install;
        private bool _folderInUse;
        private UpdateSettings _settings;
        private volatile AppUpdateStatus _status = new AppUpdateStatus(AppUpdateState.None);

        public AppUpdateService(AppUpdateOptions options, IUpdateSource source, ConfigFileStore<UpdateSettings> store, IMainThreadDispatcher mainThread, ILog log)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _mainThread = mainThread ?? throw new ArgumentNullException(nameof(mainThread));
            _log = log;
            _settings = LoadSettings();
            Last = ReadLast();
        }

        public string Name => ServiceName;

        public ReleaseVersion Current => _options.Current;

        public AppUpdateStatus Status => _status;

        public LastUpdate Last { get; }

        public bool IsSkipped => _status.Release != null && _status.Release.Version.ToString() == _settings.SkippedVersion;

        public bool IsLive => _options.IsLive?.Invoke() == true;

        /// <summary>The check or update under way, for tests.</summary>
        internal Task Work { get; private set; } = Task.CompletedTask;

        public bool CheckAutomatically
        {
            get => _settings.CheckAutomatically;
            set => Save(settings => settings.CheckAutomatically = value);
        }

        /// <summary>Whether a check or an update runs, or the application is closing for one. Pure.</summary>
        public static bool IsUnderWay(AppUpdateState state)
        {
            return state == AppUpdateState.Checking || state == AppUpdateState.Downloading || state == AppUpdateState.Waiting || state == AppUpdateState.Restarting;
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            if (_options.ChecksByItself)
            {
                _ = RepeatAsync();
            }

            if (_options.Folder != null)
            {
                _ = CleanUpAsync();
            }

            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _closing.Cancel();
            return Task.CompletedTask;
        }

        public bool CanInstall(AppRelease release)
        {
            return release != null && release.HasPackage && _options.Keys.Count > 0 && _options.Folder != null && _options.Folder.HasUpdater;
        }

        public void Check()
        {
            Check(automatic: false);
        }

        public void Install()
        {
            AppRelease release = _status.Release;
            if (IsUnderWay(_status.State) || !CanInstall(release) || IsLive)
            {
                return;
            }

            _status = new AppUpdateStatus(AppUpdateState.Downloading, release);
            _install?.Dispose();
            _install = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            CancellationToken token = _install.Token;
            Work = Task.Run(() => InstallAsync(release, token));
        }

        public void Cancel()
        {
            _install?.Cancel();
        }

        public void Skip()
        {
            AppRelease release = _status.Release;
            if (release != null)
            {
                Save(settings => settings.SkippedVersion = release.Version.ToString());
            }
        }

        public void OpenPage()
        {
            _options.OpenUrl?.Invoke(_status.Release?.PageUrl ?? AppReleases.Repository + "releases");
        }

        public void Dispose()
        {
            _closing.Cancel();
            (_source as IDisposable)?.Dispose();
        }

        internal void Check(bool automatic)
        {
            AppUpdateStatus before = _status;
            if (IsUnderWay(before.State) || _closing.IsCancellationRequested)
            {
                return;
            }

            string skipped = _settings.SkippedVersion;
            _status = new AppUpdateStatus(AppUpdateState.Checking, before.Release);
            Work = Task.Run(() => CheckAsync(automatic, skipped, before));
        }

        // What is left of the last update. Its updater ends a moment after this version has started, and holds the folder
        // until then.
        private async Task CleanUpAsync()
        {
            try
            {
                for (int i = 0; i < CleanUpAttempts; i++)
                {
                    await Task.Delay(s_cleanUpInterval, _closing.Token).ConfigureAwait(false);
                    lock (_folderGate)
                    {
                        if (_folderInUse || _options.Folder.TryRemove())
                        {
                            return;
                        }
                    }
                }

                _log?.Warning("The files of the last update could not be deleted; the next start tries again.");
            }
            catch (OperationCanceledException)
            {
                // The application closes.
            }
        }

        // Now and then once a day, as long as the setting allows it.
        private async Task RepeatAsync()
        {
            try
            {
                while (true)
                {
                    _mainThread.Post(() =>
                    {
                        if (CheckAutomatically)
                        {
                            Check(automatic: true);
                        }
                    });
                    await Task.Delay(Interval, _closing.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // The application closes.
            }
        }

        private async Task CheckAsync(bool automatic, string skipped, AppUpdateStatus before)
        {
            try
            {
                byte[] list = await _source.ReadAsync(AppReleases.ListUrl, MaxListBytes, _closing.Token).ConfigureAwait(false);
                AppRelease release = AppReleases.Newest(Encoding.UTF8.GetString(list), _options.Current);
                bool told = !automatic || release?.Version.ToString() == skipped || release?.Version.Equals(before.Release?.Version ?? default) == true;
                _status = release == null
                    ? new AppUpdateStatus(AppUpdateState.UpToDate)
                    : new AppUpdateStatus(AppUpdateState.Available, release, told: told);
                _log?.Information(release == null ? "No new version was found." : $"Version {release.Version} is available.");
            }
            catch (OperationCanceledException)
            {
                _status = before;
            }
            catch (Exception exception) when (exception is UpdateSourceException || exception is FormatException)
            {
                // Being offline is normal, so a check nobody asked for fails quietly.
                _log?.Information($"Looking for a new version failed: {exception.Message}");
                _status = automatic ? before : new AppUpdateStatus(AppUpdateState.Failed, before.Release, problem: AppUpdateProblem.Connection);
            }
            catch (Exception exception)
            {
                _log?.Error("Looking for a new version failed unexpectedly.", exception);
                _status = automatic ? before : new AppUpdateStatus(AppUpdateState.Failed, before.Release, problem: AppUpdateProblem.Unexpected);
            }
        }

        private async Task InstallAsync(AppRelease release, CancellationToken token)
        {
            UpdateFolder folder = _options.Folder;
            try
            {
                _log?.Information($"The update to {release.Version} begins.");
                UpdateManifest manifest = await ReadManifestAsync(release, token).ConfigureAwait(false);
                lock (_folderGate)
                {
                    _folderInUse = true;
                    PrepareFolder(folder, manifest);
                }

                await _source.DownloadAsync(release.PackageUrl, folder.Package, manifest.Size, new Received(this, release, manifest.Size), token).ConfigureAwait(false);
                if (!UpdatePackage.Matches(folder.Package, manifest))
                {
                    throw new UpdateFailedException(AppUpdateProblem.NotTrusted, "The package is not the one of the manifest.");
                }

                folder.Unpack(token);
                _status = new AppUpdateStatus(AppUpdateState.Waiting, release, 1);
                while (!await TryRestartAsync(folder, release, token).ConfigureAwait(false))
                {
                    await Task.Delay(_options.BusyInterval, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                _log?.Information("The update was canceled.");
                folder.TryRemove();
                _status = new AppUpdateStatus(AppUpdateState.Available, release);
            }
            catch (Exception exception)
            {
                AppUpdateProblem problem = ProblemOf(exception);
                _log?.Error($"The update to {release.Version} failed ({problem}).", exception);
                folder.TryRemove();
                _status = new AppUpdateStatus(AppUpdateState.Failed, release, problem: problem);
            }
        }

        private async Task<UpdateManifest> ReadManifestAsync(AppRelease release, CancellationToken token)
        {
            byte[] bytes = await _source.ReadAsync(release.ManifestUrl, MaxManifestBytes, token).ConfigureAwait(false);
            byte[] signature = await _source.ReadAsync(release.SignatureUrl, MaxManifestBytes, token).ConfigureAwait(false);
            if (!UpdateSignature.IsValid(bytes, Encoding.ASCII.GetString(signature), _options.Keys))
            {
                throw new UpdateFailedException(AppUpdateProblem.NotTrusted, "The manifest's signature is not valid.");
            }

            UpdateManifest manifest = UpdateManifest.Parse(bytes);
            if (!manifest.Version.Equals(release.Version))
            {
                throw new UpdateFailedException(AppUpdateProblem.NotTrusted, $"The manifest is of {manifest.Version}, not {release.Version}.");
            }

            return manifest;
        }

        private static void PrepareFolder(UpdateFolder folder, UpdateManifest manifest)
        {
            try
            {
                folder.Prepare();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                throw new UpdateFailedException(AppUpdateProblem.Folder, "The application's folder cannot be written to.", exception);
            }

            if (folder.FreeBytes() < manifest.Size + manifest.UnpackedSize + SpareBytes)
            {
                throw new UpdateFailedException(AppUpdateProblem.DiskSpace, "There is not enough free space for the update.");
            }
        }

        // Asked and quit in one go on the main thread, so no stream can begin in between.
        private Task<bool> TryRestartAsync(UpdateFolder folder, AppRelease release, CancellationToken token)
        {
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _mainThread.Post(() =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (_options.IsBusy?.Invoke() == true)
                    {
                        result.SetResult(false);
                        return;
                    }

                    folder.StartUpdater(release.Version);
                    _status = new AppUpdateStatus(AppUpdateState.Restarting, release, 1);
                    _log?.Information("The application closes for the update.");
                    result.SetResult(true);
                    _options.Quit?.Invoke();
                }
                catch (OperationCanceledException)
                {
                    result.TrySetCanceled();
                }
                catch (Exception exception)
                {
                    result.TrySetException(exception);
                }
            });
            return WithCancellation(result.Task, token);
        }

        // Nothing posted runs once the application has stopped.
        private static async Task<bool> WithCancellation(Task<bool> task, CancellationToken token)
        {
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => canceled.TrySetCanceled()))
            {
                return await (await Task.WhenAny(task, canceled.Task).ConfigureAwait(false)).ConfigureAwait(false);
            }
        }

        private static AppUpdateProblem ProblemOf(Exception exception)
        {
            switch (exception)
            {
                case UpdateFailedException failed:
                    return failed.Problem;
                case UpdateSourceException _:
                    return AppUpdateProblem.Connection;
                case FormatException _:
                case InvalidDataException _:
                    return AppUpdateProblem.NotTrusted;
                case IOException _:
                case UnauthorizedAccessException _:
                    return AppUpdateProblem.Folder;
                default:
                    return AppUpdateProblem.Unexpected;
            }
        }

        private LastUpdate ReadLast()
        {
            if (_options.Folder == null)
            {
                return LastUpdate.None;
            }

            try
            {
                (LastUpdate last, string log) = _options.Folder.ReadOutcome(_options.Current);
                if (last != LastUpdate.None)
                {
                    _log?.Write(last == LastUpdate.Updated ? LogLevel.Information : LogLevel.Warning, $"The last update ended with {last}. The updater wrote:\n{log}");
                }

                return last;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning("The last update's outcome could not be read.", exception);
                return LastUpdate.None;
            }
        }

        private UpdateSettings LoadSettings()
        {
            try
            {
                return _store.Load().Value;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning("The update settings could not be read.", exception);
                return new UpdateSettings();
            }
        }

        private void Save(Action<UpdateSettings> change)
        {
            UpdateSettings next = _settings.Clone();
            change(next);
            _settings = next;
            try
            {
                // Changed by hand now and then, so it is written at once.
                _store.Save(next);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning("The update settings could not be saved.", exception);
            }
        }

        private sealed class Received : IProgress<long>
        {
            private readonly AppUpdateService _service;
            private readonly AppRelease _release;
            private readonly long _size;

            public Received(AppUpdateService service, AppRelease release, long size)
            {
                _service = service;
                _release = release;
                _size = size;
            }

            public void Report(long value)
            {
                _service._status = new AppUpdateStatus(AppUpdateState.Downloading, _release, (float)value / _size);
            }
        }

        private sealed class UpdateFailedException : Exception
        {
            public UpdateFailedException(AppUpdateProblem problem, string message, Exception innerException = null)
                : base(message, innerException)
            {
                Problem = problem;
            }

            public AppUpdateProblem Problem { get; }
        }
    }
}
