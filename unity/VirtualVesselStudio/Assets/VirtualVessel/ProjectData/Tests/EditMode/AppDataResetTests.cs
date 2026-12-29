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
    /// <summary>Resetting parts of the app's data and deleting its folders (project data detailed design 6.1).</summary>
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
        public void OnlyTheChosenParts_AreReset_AtTheNextStart()
        {
            string data = _resolver.DefaultDataRootPath;
            Write(Path.Combine(data, "Avatars", "a", "model.vrm"));
            Write(Path.Combine(data, "Motions", "m.vmd"));
            int afterRuns = 0;
            var parts = new[]
            {
                new AppDataPart("avatars", at => new[] { Path.Combine(at.DataRoot, "Avatars") }, _ => ++afterRuns > 0),
                new AppDataPart("motions", at => new[] { Path.Combine(at.DataRoot, "Motions") }),
            };

            Assert.That(AppDataReset.RunPending(_resolver, null, parts).Asked, Is.False, "Nothing until asked.");
            Assert.That(AppDataReset.Request(_app, new[] { "avatars" }, Array.Empty<string>()).Ok, Is.True);
            Assert.That(File.Exists(Path.Combine(data, "Avatars", "a", "model.vrm")), Is.True, "Asking deletes nothing yet.");

            AppDataResetResult reset = AppDataReset.RunPending(_resolver, null, parts);

            Assert.That(reset.Done, Is.True);
            Assert.That(reset.Parts, Is.EqualTo(new[] { "avatars" }));
            Assert.That(reset.Left, Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(data, "Avatars")), Is.False);
            Assert.That(File.Exists(Path.Combine(data, "Motions", "m.vmd")), Is.True, "Not chosen.");
            Assert.That(afterRuns, Is.EqualTo(1), "What changes with the part runs after it.");
            Assert.That(File.Exists(AppDataReset.MarkerPath(_app)), Is.False, "Once.");
        }

        [Test]
        public void ThePartsFindTheirFiles_WhereTheUserMovedTheDataRoot_WithTheFilesToKeep()
        {
            string chosen = Path.Combine(_temp, "Chosen");
            Write(Path.Combine(chosen, "Avatars", "model.vrm"));
            File.WriteAllText(_resolver.BootstrapFilePath, "{ \"schemaVersion\": 1, \"dataRoot\": \"" + chosen.Replace("\\", "\\\\") + "\" }");
            AppDataLocations seen = default;
            var parts = new[]
            {
                new AppDataPart("avatars", at =>
                {
                    seen = at;
                    return new[] { Path.Combine(at.DataRoot, "Avatars") };
                }),
            };
            AppDataReset.Request(_app, new[] { "avatars" }, new[] { "voice-activation.json" });

            AppDataReset.RunPending(_resolver, null, parts);

            Assert.That(Directory.Exists(Path.Combine(chosen, "Avatars")), Is.False);
            Assert.That(seen.DataRoot, Is.EqualTo(Path.GetFullPath(chosen)));
            Assert.That(seen.Config, Is.EqualTo(_resolver.ConfigDirectory));
            Assert.That(seen.KeepConfigFiles, Is.EqualTo(new[] { "voice-activation.json" }));
            Assert.That(File.Exists(_resolver.BootstrapFilePath), Is.True, "The Data Root stays where the user put it.");
        }

        [Test]
        public void ARequest_IsReadBackAsWritten_AndOneNotValidResetsNothing()
        {
            var read = AppDataReset.Parse(new[] { "part avatars", "part bgm", "keep a.json" });
            Assert.That(read.Parts, Is.EqualTo(new[] { "avatars", "bgm" }));
            Assert.That(read.Keep, Is.EqualTo(new[] { "a.json" }));
            Assert.That(AppDataReset.Parse(new[] { "keep a.json" }).Parts, Is.Null, "No part.");
            Assert.That(AppDataReset.Parse(new[] { "part ..\\x" }).Parts, Is.Null);
            Assert.That(AppDataReset.Parse(new[] { "something" }).Parts, Is.Null);

            Write(Path.Combine(_resolver.DefaultDataRootPath, "Avatars", "model.vrm"));
            File.WriteAllText(AppDataReset.MarkerPath(_app), "part avatars\nkeep ..\\..\\elsewhere\n");
            var parts = new[] { new AppDataPart("avatars", at => new[] { Path.Combine(at.DataRoot, "Avatars") }) };

            AppDataResetResult reset = AppDataReset.RunPending(_resolver, null, parts);

            Assert.That(reset.Asked, Is.True);
            Assert.That(reset.Done, Is.False);
            Assert.That(File.Exists(Path.Combine(_resolver.DefaultDataRootPath, "Avatars", "model.vrm")), Is.True);
            Assert.That(File.Exists(AppDataReset.MarkerPath(_app)), Is.False);
            Assert.That(AppDataReset.Request(_app, new[] { "avatars" }, new[] { "..\\x" }).Ok, Is.False, "Never written either.");
            Assert.That(AppDataReset.Request(_app, Array.Empty<string>(), Array.Empty<string>()).Ok, Is.False, "Nothing chosen.");
        }

        [Test]
        public void APartWhoseChangeFails_IsReported()
        {
            AppDataReset.Request(_app, new[] { "stream-keys" }, null);

            AppDataResetResult reset = AppDataReset.RunPending(_resolver, null, new[] { new AppDataPart("stream-keys", null, _ => false) });

            Assert.That(reset.FailedParts, Is.EqualTo(new[] { "stream-keys" }));
        }

        [Test]
        public void TheSettingsKeep_TheFilesAskedFor_InAnyCase()
        {
            string[] keep = { "VOICE-activation.json" };

            Assert.That(AppDataReset.IsDeletedConfig(Path.Combine("C:\\", "Config", "voice-activation.json"), keep), Is.False);
            Assert.That(AppDataReset.IsDeletedConfig(Path.Combine("C:\\", "Config", "ui-settings.json"), keep), Is.True);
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
