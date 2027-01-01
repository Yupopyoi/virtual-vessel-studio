using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace VirtualVessel.Application.Updates.Tests
{
    public sealed class UpdatePackageTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-update-package-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_folder, recursive: true);
        }

        [TestCase("VirtualVesselStudio/App.exe", "App.exe")]
        [TestCase("VirtualVesselStudio\\App_Data\\a b.txt", "App_Data/a b.txt")]
        [TestCase("VirtualVesselStudio/App_Data/", null)]
        public void AnEntrysPath_IsWithoutThePackagesFolder(string entry, string expected)
        {
            Assert.That(UpdatePackage.RelativePathOf(entry), Is.EqualTo(expected));
        }

        [TestCase("App.exe")]
        [TestCase("Other/App.exe")]
        [TestCase("VirtualVesselStudio/../App.exe")]
        [TestCase("VirtualVesselStudio/a/../../App.exe")]
        [TestCase("VirtualVesselStudio//App.exe")]
        [TestCase("VirtualVesselStudio/C:/App.exe")]
        [TestCase("VirtualVesselStudio/App.exe:stream")]
        [TestCase("VirtualVesselStudio/App.exe.")]
        [TestCase("/App.exe")]
        public void AnEntryThatCouldLeaveTheFolder_IsRefused(string entry)
        {
            Assert.That(() => UpdatePackage.RelativePathOf(entry), Throws.InstanceOf<InvalidDataException>());
        }

        [Test]
        public void AWholePackage_IsUnpacked()
        {
            Unpack(TestRelease.Files());

            Assert.That(File.ReadAllText(Path.Combine(_folder, "next", "App_Data", "データ.bin")), Is.EqualTo("new data"));
        }

        [Test]
        public void FilesOtherThanTheListed_AreRefused()
        {
            Dictionary<string, string> files = TestRelease.Files().ToDictionary(file => file.Key, file => file.Value);
            files["extra.dll"] = "extra";

            Assert.That(() => Unpack(files), Throws.InstanceOf<InvalidDataException>());
        }

        [Test]
        public void APackageWithoutTheApplication_IsRefused()
        {
            Assert.That(() => Unpack(new Dictionary<string, string> { [UpdatePackage.FileListName] = UpdatePackage.FileListName }), Throws.InstanceOf<InvalidDataException>());
        }

        private void Unpack(IReadOnlyDictionary<string, string> files)
        {
            string zip = Path.Combine(_folder, "package.zip");
            File.WriteAllBytes(zip, TestRelease.Zip(files));
            UpdatePackage.Unpack(zip, Path.Combine(_folder, "next"), TestRelease.Executable, CancellationToken.None);
        }
    }
}
