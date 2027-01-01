using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;

namespace VirtualVessel.Updates.Tests
{
    public sealed class AppUpdateServiceTests
    {
        private const string FolderPrefix = "vv-updates-";

        private string _root;
        private string _app;
        private TestRelease _release;
        private Queue _mainThread;
        private AppUpdateOptions _options;
        private AppUpdateService _service;
        private bool _live;
        private bool _busy;
        private int _quits;

        [OneTimeSetUp]
        public void DeleteWhatEarlierRunsLeft()
        {
            foreach (string folder in Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
            {
                Delete(folder);
            }
        }

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), FolderPrefix + Path.GetRandomFileName());
            _app = Path.Combine(_root, "app");
            Directory.CreateDirectory(_app);
            File.WriteAllText(Path.Combine(_app, UpdatePackage.FileListName), string.Empty);

            // Stands in for the updater: a program of Windows that ends at once.
            File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), Path.Combine(_app, UpdateFolder.UpdaterName));
            _release = new TestRelease("1.1.0");
            _mainThread = new Queue();
            _live = false;
            _busy = false;
            _quits = 0;
            _options = new AppUpdateOptions
            {
                Current = TestRelease.Parse("1.0.0"),
                Folder = new UpdateFolder(_app, TestRelease.Executable),
                Keys = new[] { TestRelease.Key },
                IsLive = () => _live,
                IsBusy = () => _busy,
                Quit = () => _quits++,
                ChecksByItself = true,
                BusyInterval = TimeSpan.FromMilliseconds(5),
            };
            _service = Create();
        }

        [TearDown]
        public void TearDown()
        {
            _service.Dispose();

            // Windows holds a program that was just copied and run for a while after it has ended, for longer on a busy
            // PC. Not a failure: what is left goes with the next run.
            SpinWait.SpinUntil(() => Delete(_root), 2000);
        }

        [Test]
        public void ANewVersion_IsFoundAndToldOnce()
        {
            Check(automatic: true);
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.Available));
            Assert.That(_service.Status.Told, Is.False);

            Check(automatic: true);
            Assert.That(_service.Status.Told, Is.True, "The daily check does not tell about the same version again.");
        }

        [Test]
        public void ASkippedVersion_IsNotToldAfterARestart_ButStillFoundByHand()
        {
            Check(automatic: true);
            _service.Skip();
            _service.Dispose();
            _service = Create();

            Check(automatic: true);
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.Available));
            Assert.That(_service.Status.Told, Is.True);

            _service.Dispose();
            _release = new TestRelease("1.2.0");
            _service = Create();
            Check(automatic: true);
            Assert.That(_service.Status.Told, Is.False, "A later version is told about.");
        }

        [Test]
        public void TheSetting_StopsTheAutomaticCheck()
        {
            _service.CheckAutomatically = false;
            _service.Dispose();
            _service = Create();
            _service.InitializeAsync(default);
            _mainThread.Run();

            Assert.That(_service.CheckAutomatically, Is.False);
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.None));
        }

        [Test]
        public void Starting_LooksByItself()
        {
            _service.InitializeAsync(default);
            Until(AppUpdateState.Available);
            Assert.That(_service.Status.Told, Is.False);
        }

        [Test]
        public void BeingOffline_IsToldOnlyWhenTheUserLooked()
        {
            _release.Failure = new UpdateSourceException("offline");

            Check(automatic: true);
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.None));

            Check(automatic: false);
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.Failed));
            Assert.That(_service.Status.Problem, Is.EqualTo(AppUpdateProblem.Connection));
        }

        [Test]
        public void DuringAStreamOrARecording_NoUpdateBegins()
        {
            Check(automatic: false);
            _live = true;
            _service.Install();
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.Available));

            _live = false;
            _service.Install();
            Until(AppUpdateState.Restarting);
        }

        [Test]
        public void AnUpdate_IsPreparedAndHandedToTheUpdater()
        {
            Check(automatic: false);
            _service.Install();
            Until(AppUpdateState.Restarting);

            string work = Path.Combine(_app, UpdateFolder.FolderName);
            Assert.That(_quits, Is.EqualTo(1));
            Assert.That(File.ReadAllText(Path.Combine(work, "next", TestRelease.Executable)), Is.EqualTo("new app"));
            Assert.That(File.Exists(Path.Combine(work, "package.zip")), Is.False);
            Assert.That(File.ReadAllText(Path.Combine(work, "target.txt")), Is.EqualTo("1.1.0"));
            Assert.That(File.Exists(Path.Combine(work, "updater.exe")), Is.True);
        }

        [Test]
        public void AStream_HoldsTheUpdateBack()
        {
            _busy = true;
            Check(automatic: false);
            _service.Install();
            Until(AppUpdateState.Waiting);
            for (int i = 0; i < 20; i++)
            {
                _mainThread.Run();
                Thread.Sleep(2);
            }

            Assert.That(_quits, Is.Zero);
            _live = false;
            _busy = false;
            Until(AppUpdateState.Restarting);
            Assert.That(_quits, Is.EqualTo(1));
        }

        [Test]
        public void CancelingTheDownloadOrTheWait_LeavesTheVersionAvailable([Values] bool whileDownloading)
        {
            _busy = true;
            _release.Hold = whileDownloading ? new TaskCompletionSource<bool>().Task : Task.CompletedTask;
            Check(automatic: false);
            _service.Install();
            Until(whileDownloading ? AppUpdateState.Downloading : AppUpdateState.Waiting);

            _service.Cancel();
            Until(AppUpdateState.Available);

            _service.Work.Wait(5000);
            Assert.That(Directory.Exists(Path.Combine(_app, UpdateFolder.FolderName)), Is.False);
            Assert.That(_quits, Is.Zero);
        }

        [Test]
        public void AnotherSignature_IsRefused()
        {
            _release.Signature = TestRelease.Sign("something else");
            _release.Publish(sign: false);
            AssertFails(AppUpdateProblem.NotTrusted);
        }

        [Test]
        public void APackageOtherThanTheManifests_IsRefused()
        {
            // The same size, so that only the hash tells.
            _release.Package[_release.Package.Length / 2] ^= 1;
            _release.Publish();
            AssertFails(AppUpdateProblem.NotTrusted);
        }

        [Test]
        public void AnOldSignedManifestUnderANewNumber_IsRefused()
        {
            _release.Manifest = new TestRelease("1.0.5").Manifest;
            _release.Publish();
            AssertFails(AppUpdateProblem.NotTrusted);
        }

        [Test]
        public void AFolderThatCannotBeWritten_IsToldAsSuch()
        {
            // A file where the folder would be.
            File.WriteAllText(Path.Combine(_app, UpdateFolder.FolderName), string.Empty);
            AssertFails(AppUpdateProblem.Folder);
        }

        [Test]
        public void ACopyWithoutItsUpdater_OrWithoutKeys_CannotInstall()
        {
            Check(automatic: false);
            Assert.That(_service.CanInstall(_service.Status.Release), Is.True);

            _options.Keys = Array.Empty<UpdateKey>();
            Assert.That(_service.CanInstall(_service.Status.Release), Is.False);

            _options.Keys = new[] { TestRelease.Key };
            File.Delete(Path.Combine(_app, UpdateFolder.UpdaterName));
            Assert.That(_service.CanInstall(_service.Status.Release), Is.False);

            _options.Folder = null;
            Assert.That(_service.CanInstall(_service.Status.Release), Is.False);
            _service.Install();
            Assert.That(_service.Status.State, Is.EqualTo(AppUpdateState.Available));
        }

        [TestCase("1.0.0", LastUpdate.Updated)]
        [TestCase("1.1.0", LastUpdate.PutBack)]
        [TestCase(null, LastUpdate.None)]
        public void TheStartAfterAnUpdate_KnowsWhatItCameTo(string target, LastUpdate expected)
        {
            string work = Path.Combine(_app, UpdateFolder.FolderName);
            Directory.CreateDirectory(work);
            if (target != null)
            {
                File.WriteAllText(Path.Combine(work, "target.txt"), target);
            }

            _service.Dispose();
            _service = Create();
            Assert.That(_service.Last, Is.EqualTo(expected));

            _options.Folder.MarkStarted();
            Assert.That(File.Exists(Path.Combine(work, "started.txt")), Is.EqualTo(target != null));
            Assert.That(Create().Last, Is.EqualTo(LastUpdate.None), "Told once.");
        }

        [Test]
        public void TheWorkFolder_StaysWhileTheUpdaterRuns()
        {
            string work = Path.Combine(_app, UpdateFolder.FolderName);
            Directory.CreateDirectory(Path.Combine(work, "previous"));
            File.WriteAllText(Path.Combine(work, "previous", "old.dll"), "old");
            string updater = Path.Combine(work, "updater.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), updater);
            using (Process running = Process.Start(new ProcessStartInfo(updater, "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true }))
            {
                try
                {
                    Assert.That(_options.Folder.TryRemove(), Is.False);
                    Assert.That(File.Exists(Path.Combine(work, "previous", "old.dll")), Is.True);
                }
                finally
                {
                    running.Kill();
                    running.WaitForExit();
                }
            }

            Assert.That(() => _options.Folder.TryRemove(), Is.True.After(60000, 50));
            Assert.That(Directory.Exists(work), Is.False);
        }

        private static bool Delete(string folder)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private AppUpdateService Create()
        {
            return new AppUpdateService(_options, _release, UpdateSettings.CreateStore(_root, new UtcSystemClock()), _mainThread, null);
        }

        private void Check(bool automatic)
        {
            _service.Check(automatic);
            Assert.That(_service.Work.Wait(5000), Is.True);
        }

        private void AssertFails(AppUpdateProblem problem)
        {
            Check(automatic: false);
            _service.Install();
            Until(AppUpdateState.Failed);
            Assert.That(_service.Status.Problem, Is.EqualTo(problem));
            Assert.That(_service.Status.Release, Is.Not.Null, "Trying again is possible.");
            Assert.That(_quits, Is.Zero);
            Assert.That(Directory.Exists(Path.Combine(_app, UpdateFolder.FolderName)), Is.False);
        }

        private void Until(AppUpdateState state)
        {
            var watch = Stopwatch.StartNew();
            while (_service.Status.State != state && watch.ElapsedMilliseconds < 5000)
            {
                _mainThread.Run();
                Thread.Sleep(2);
            }

            Assert.That(_service.Status.State, Is.EqualTo(state), $"Problem: {_service.Status.Problem}");
        }

        private sealed class Queue : IMainThreadDispatcher
        {
            private readonly ConcurrentQueue<Action> _actions = new ConcurrentQueue<Action>();

            public bool IsMainThread => true;

            public void Post(Action action)
            {
                _actions.Enqueue(action);
            }

            public void Run()
            {
                while (_actions.TryDequeue(out Action action))
                {
                    action();
                }
            }
        }
    }
}
