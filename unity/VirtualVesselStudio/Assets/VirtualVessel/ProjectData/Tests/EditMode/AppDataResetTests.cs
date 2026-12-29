using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Storage;

namespace VirtualVessel.ProjectData.Tests
{
    /// <summary>Resetting the app and deleting its folders (project data detailed design 6.1).</summary>
    public sealed class AppDataResetTests
    {
        private string _temp;
        private DataRootResolver _resolver;
        private string _app;

        [SetUp]
        public void SetUp()
        {
            _temp = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);
            _resolver = new DataRootResolver(_temp);
            _app = _resolver.ApplicationDataDirectory;
            Directory.CreateDirectory(_app);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_temp))
            {
                foreach (string link in Directory.EnumerateDirectories(_temp, "*", SearchOption.AllDirectories).Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0).ToList())
                {
                    Directory.Delete(link);
                }

                Directory.Delete(_temp, recursive: true);
            }
        }

        [Test]
        public void Plan_DeletesTheDefaultDataRootWhole_AndConfigButWhatIsKept()
        {
            string app = Path.Combine("C:\\", "AppData", "VirtualVesselStudio");
            string[] config = { Path.Combine(app, "Config", "ui-settings.json"), Path.Combine(app, "Config", "voice-activation.json") };

            var plan = AppDataReset.Plan(app, Path.Combine(app, "Data"), config, new[] { "VOICE-activation.json" });

            Assert.That(plan, Is.EqualTo(new[] { Path.Combine(app, "Data"), config[0], Path.Combine(app, "bootstrap.json") }), "Kept by name, whatever its case.");
        }

        [Test]
        public void Plan_InAFolderTheUserChose_DeletesOnlyTheAppsOwnFolders()
        {
            string app = Path.Combine("C:\\", "AppData", "VirtualVesselStudio");
            string chosen = Path.Combine("D:\\", "Mine");

            var plan = AppDataReset.Plan(app, chosen, Array.Empty<string>(), Array.Empty<string>());

            Assert.That(plan, Does.Not.Contain(chosen), "The folder itself may hold the user's own files.");
            Assert.That(plan, Does.Contain(Path.Combine(chosen, "Avatars")));
            Assert.That(plan, Does.Contain(Path.Combine(chosen, "Logs")));
            Assert.That(plan.Count(path => path.StartsWith(chosen, StringComparison.Ordinal)), Is.EqualTo(Enum.GetValues(typeof(DataRootDirectory)).Length));
        }

        [Test]
        public void AReset_IsDoneAtTheNextStart_KeepingWhatWasAskedAndWhatIsNotTheApps()
        {
            string data = _resolver.DefaultDataRootPath;
            Write(Path.Combine(data, "Avatars", "a", "model.vrm"));
            Write(Path.Combine(data, "Logs", "app.log"));
            Write(Path.Combine(_resolver.ConfigDirectory, "ui-settings.json"));
            Write(Path.Combine(_resolver.ConfigDirectory, "voice-activation.json"));
            Write(Path.Combine(_app, "External", "VoiceLab", "env.bin"));
            bool secretsRemoved = false;

            Assert.That(AppDataReset.RunPending(_resolver, null, () => secretsRemoved = true).Asked, Is.False, "Nothing until asked.");
            Assert.That(secretsRemoved, Is.False);
            Assert.That(AppDataReset.Request(_app, new[] { "voice-activation.json" }).Ok, Is.True);
            Assert.That(File.Exists(Path.Combine(data, "Avatars", "a", "model.vrm")), Is.True, "Asking deletes nothing yet.");

            AppDataResetResult reset = AppDataReset.RunPending(_resolver, null, () => secretsRemoved = true);

            Assert.That(reset.Done, Is.True);
            Assert.That(reset.Left, Is.Empty);
            Assert.That(Directory.Exists(data), Is.False);
            Assert.That(File.Exists(Path.Combine(_resolver.ConfigDirectory, "ui-settings.json")), Is.False);
            Assert.That(File.Exists(Path.Combine(_resolver.ConfigDirectory, "voice-activation.json")), Is.True, "Kept as asked.");
            Assert.That(File.Exists(Path.Combine(_app, "External", "VoiceLab", "env.bin")), Is.True, "Voice Lab's environment has its own row.");
            Assert.That(secretsRemoved, Is.True);
            Assert.That(File.Exists(AppDataReset.MarkerPath(_app)), Is.False, "Once.");
        }

        [Test]
        public void AResetInAFolderTheUserChose_LeavesTheirOwnFiles()
        {
            string chosen = Path.Combine(_temp, "Chosen");
            Write(Path.Combine(chosen, "Avatars", "model.vrm"));
            Write(Path.Combine(chosen, "my-notes.txt"));
            File.WriteAllText(_resolver.BootstrapFilePath, "{ \"schemaVersion\": 1, \"dataRoot\": \"" + chosen.Replace("\\", "\\\\") + "\" }");
            AppDataReset.Request(_app, Array.Empty<string>());

            AppDataReset.RunPending(_resolver, null, null);

            Assert.That(Directory.Exists(Path.Combine(chosen, "Avatars")), Is.False);
            Assert.That(File.Exists(Path.Combine(chosen, "my-notes.txt")), Is.True);
            Assert.That(File.Exists(_resolver.BootstrapFilePath), Is.False, "The next start uses the default place.");
        }

        [Test]
        public void ARequestThatIsNotValid_ResetsNothing()
        {
            Write(Path.Combine(_resolver.ConfigDirectory, "ui-settings.json"));
            File.WriteAllText(AppDataReset.MarkerPath(_app), "..\\..\\elsewhere\n");

            AppDataResetResult reset = AppDataReset.RunPending(_resolver, null, null);

            Assert.That(reset.Asked, Is.True);
            Assert.That(reset.Done, Is.False);
            Assert.That(File.Exists(Path.Combine(_resolver.ConfigDirectory, "ui-settings.json")), Is.True);
            Assert.That(File.Exists(AppDataReset.MarkerPath(_app)), Is.False);
            Assert.That(AppDataReset.Request(_app, new[] { "..\\x" }).Ok, Is.False, "Never written either.");
        }

        [Test]
        public void AFileInUse_IsLeftAndNamed_AndTheRestIsDeleted()
        {
            string folder = Path.Combine(_temp, "Logs");
            Write(Path.Combine(folder, "old.log"));
            Write(Path.Combine(folder, "sub", "older.log"));
            string open = Path.Combine(folder, "now.log");
            Write(open);
            using (new FileStream(open, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var left = StorageFiles.DeleteContents(folder);

                Assert.That(left, Is.EqualTo(new[] { open }));
            }

            Assert.That(File.Exists(Path.Combine(folder, "old.log")), Is.False);
            Assert.That(Directory.Exists(Path.Combine(folder, "sub")), Is.False);
            Assert.That(Directory.Exists(folder), Is.True, "The folder itself stays.");
        }

        [Test]
        public void SizeOf_CountsEveryFile()
        {
            string folder = Path.Combine(_temp, "Sized");
            Write(Path.Combine(folder, "a.bin"), 100);
            Write(Path.Combine(folder, "b", "c.bin"), 50);

            Assert.That(StorageFiles.SizeOf(folder, CancellationToken.None), Is.EqualTo(150));
            Assert.That(StorageFiles.SizeOf(Path.Combine(folder, "a.bin"), CancellationToken.None), Is.EqualTo(100));
            Assert.That(StorageFiles.SizeOf(Path.Combine(folder, "none"), CancellationToken.None), Is.Zero);
            Assert.Throws<OperationCanceledException>(() => StorageFiles.SizeOf(folder, new CancellationToken(true)));
        }

        [Test]
        public void ALink_IsNeitherMeasuredNorFollowed_WhenDeleting()
        {
            string target = Path.Combine(_temp, "Theirs");
            Write(Path.Combine(target, "keep.bin"), 10);
            string folder = Path.Combine(_temp, "Ours");
            Write(Path.Combine(folder, "a.bin"), 5);
            string link = Path.Combine(folder, "link");
            if (!MakeJunction(link, target))
            {
                Assert.Ignore("A junction could not be made here.");
            }

            Assert.That(StorageFiles.SizeOf(folder, CancellationToken.None), Is.EqualTo(5));
            Assert.That(StorageFiles.Delete(folder), Is.Empty);
            Assert.That(Directory.Exists(folder), Is.False);
            Assert.That(File.Exists(Path.Combine(target, "keep.bin")), Is.True, "What the link points to stays.");
        }

        private static void Write(string path, int bytes = 1)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[bytes]);
        }

        private static bool MakeJunction(string link, string target)
        {
            var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false };
            using (Process process = Process.Start(start))
            {
                process.WaitForExit(10000);
                return process.HasExited && process.ExitCode == 0 && Directory.Exists(link);
            }
        }
    }
}
