using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace VirtualVessel.Application.Updates
{
    /// <summary>
    /// The folder ".update" in the application's own, where an update is prepared and the updater works (app update
    /// detailed design 6). On the same volume, so the updater only moves files. The names are also in
    /// native/updater/src/update_run.h.
    /// </summary>
    public sealed class UpdateFolder
    {
        public const string FolderName = ".update";

        /// <summary>The updater as shipped beside the application; a copy of it runs, so that it can replace itself.</summary>
        public const string UpdaterName = "VirtualVesselStudio.Updater.exe";

        private const string TargetFile = "target.txt";
        private const string StartedFile = "started.txt";
        private const string LogFile = "updater.log";
        private const int MaxLogBytes = 64 * 1024;

        private readonly string _app;
        private readonly string _executable;

        /// <param name="app">The folder the application is installed in.</param>
        /// <param name="executable">The application's program in it.</param>
        public UpdateFolder(string app, string executable)
        {
            _app = app ?? throw new ArgumentNullException(nameof(app));
            _executable = executable ?? throw new ArgumentNullException(nameof(executable));
            Path = System.IO.Path.Combine(app, FolderName);
        }

        public string Path { get; }

        public string Package => System.IO.Path.Combine(Path, "package.zip");

        public string Next => System.IO.Path.Combine(Path, "next");

        /// <summary>Whether the application was installed with its updater.</summary>
        public bool HasUpdater => File.Exists(System.IO.Path.Combine(_app, UpdaterName)) && File.Exists(System.IO.Path.Combine(_app, UpdatePackage.FileListName));

        /// <summary>What an update came to, when the version <paramref name="target"/> was to be started and <paramref name="current"/> runs. Pure.</summary>
        public static LastUpdate OutcomeOf(string target, ReleaseVersion current)
        {
            if (!ReleaseVersion.TryParse(target?.Trim(), out ReleaseVersion version))
            {
                return LastUpdate.None;
            }

            return version.Equals(current) ? LastUpdate.Updated : LastUpdate.PutBack;
        }

        /// <summary>Starts with an empty folder. Throws when the application's folder cannot be written to.</summary>
        public void Prepare()
        {
            Remove();
            Directory.CreateDirectory(Path);
        }

        public long FreeBytes()
        {
            return new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(_app))).AvailableFreeSpace;
        }

        public void Unpack(CancellationToken cancellationToken)
        {
            UpdatePackage.Unpack(Package, Next, _executable, cancellationToken);
            File.Delete(Package);
        }

        /// <summary>Starts the updater, which waits for this process to end.</summary>
        public void StartUpdater(ReleaseVersion target)
        {
            string updater = System.IO.Path.Combine(Path, "updater.exe");
            File.Copy(System.IO.Path.Combine(_app, UpdaterName), updater, overwrite: true);
            File.WriteAllText(System.IO.Path.Combine(Path, TargetFile), target.ToString());
            using Process self = Process.GetCurrentProcess();

            // Through the shell, which hands on none of this process's handles: one on a file of the application would
            // keep the updater from moving it. Not in the application's folder for the same reason.
            using Process started = Process.Start(new ProcessStartInfo
            {
                FileName = updater,
                Arguments = string.Format(CultureInfo.InvariantCulture, "--app \"{0}\" --exe \"{1}\" --pid {2}", _app.TrimEnd('\\', '/'), _executable, self.Id),
                UseShellExecute = true,
                WorkingDirectory = Environment.SystemDirectory,
            });
        }

        /// <summary>What the update before this start came to, and what the updater wrote.</summary>
        public (LastUpdate Last, string Log) ReadOutcome(ReleaseVersion current)
        {
            string target = System.IO.Path.Combine(Path, TargetFile);
            if (!File.Exists(target))
            {
                return (LastUpdate.None, null);
            }

            string log = System.IO.Path.Combine(Path, LogFile);
            bool readable = File.Exists(log) && new FileInfo(log).Length <= MaxLogBytes;
            return (OutcomeOf(File.ReadAllText(target), current), readable ? ReadShared(log) : null);
        }

        /// <summary>Tells the updater that this version has started, so that the old one is no longer put back.</summary>
        public void MarkStarted()
        {
            string target = System.IO.Path.Combine(Path, TargetFile);
            if (File.Exists(target))
            {
                File.WriteAllText(System.IO.Path.Combine(Path, StartedFile), string.Empty);
                File.Delete(target);
            }
        }

        /// <summary>
        /// Deletes what is left of an update once its updater has ended. The updater's own copy goes first: Windows
        /// refuses it while it runs, and then everything stays, the old version's files included.
        /// </summary>
        /// <returns>False when something is still there.</returns>
        public bool TryRemove()
        {
            try
            {
                Remove();
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Calls <see cref="TryRemove"/> until it succeeds, as the updater ends a moment after the start.</summary>
        public async Task<bool> RemoveWhenDoneAsync(int attempts, TimeSpan between, CancellationToken cancellationToken)
        {
            for (int i = 0; i < attempts; i++)
            {
                await Task.Delay(between, cancellationToken).ConfigureAwait(false);
                if (TryRemove())
                {
                    return true;
                }
            }

            return false;
        }

        private static string ReadShared(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }

        private void Remove()
        {
            if (!Directory.Exists(Path))
            {
                return;
            }

            File.Delete(System.IO.Path.Combine(Path, "updater.exe"));
            Directory.Delete(Path, recursive: true);
        }
    }
}
