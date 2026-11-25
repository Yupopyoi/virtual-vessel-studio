using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;
using static VirtualVessel.Avatar.Tests.TestPackages;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class UnityPackageReaderTests
    {
        private const string PrefabGuid = "0123456789abcdef0123456789abcdef";
        private const string ModelGuid = "fedcba9876543210fedcba9876543210";

        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-package-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void Extract_IndexesAssetsByGuid()
        {
            byte[] package = Package(
                DirEntry(PrefabGuid + "/"),
                FileEntry(PrefabGuid + "/pathname", "Assets/Avatar/Avatar.prefab\n00"),
                FileEntry(PrefabGuid + "/asset.meta", "fileFormatVersion: 2\nguid: " + PrefabGuid + "\n"),
                FileEntry(PrefabGuid + "/asset", "%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: Avatar\n"),
                FileEntry("./" + ModelGuid.ToUpperInvariant() + "/pathname", "Assets/Avatar/Avatar.fbx"),
                FileEntry("./" + ModelGuid.ToUpperInvariant() + "/asset", new byte[1000]),
                FileEntry(PrefabGuid + "/preview.png", new byte[10]));

            UnityPackageReader reader = Extract(package, UnityPackageLimits.Default);

            Assert.That(reader.Assets, Has.Count.EqualTo(2));
            UnityAsset prefab = reader.Assets[PrefabGuid];
            Assert.That(prefab.PathName, Is.EqualTo("Assets/Avatar/Avatar.prefab"));
            Assert.That(prefab.Extension, Is.EqualTo(".prefab"));
            Assert.That(prefab.MetaText, Does.StartWith("fileFormatVersion: 2"));
            Assert.That(UnityPackageReader.ReadText(prefab, 1 << 20), Does.Contain("m_Name: Avatar"));
            UnityAsset model = reader.Assets[ModelGuid];
            Assert.That(model.BodyLength, Is.EqualTo(1000));
            Assert.That(model.BodyFile, Is.EqualTo(Path.Combine(_folder, "cache", ModelGuid, "asset")));
            Assert.That(reader.SkippedEntries, Is.Zero);
        }

        [Test]
        public void Extract_NamesOutsideThePattern_AreNotWritten()
        {
            byte[] package = Package(
                FileEntry("../escape/asset", "outside"),
                FileEntry("/absolute/asset", "outside"),
                FileEntry(PrefabGuid + "/../../escape", "outside"),
                FileEntry(PrefabGuid + "/Editor/script.cs", "class X {}"),
                FileEntry("not-a-guid/asset", "outside"),
                LinkEntry(PrefabGuid + "/asset", "/etc/passwd"));

            UnityPackageReader reader = Extract(package, UnityPackageLimits.Default);

            Assert.That(reader.Assets, Is.Empty);
            Assert.That(reader.SkippedEntries, Is.EqualTo(6));
            Assert.That(Directory.Exists(Path.Combine(_folder, "escape")), Is.False);
            Assert.That(Directory.GetFileSystemEntries(Path.Combine(_folder, "cache")), Is.Empty);
        }

        [TestCase("0123456789abcdef0123456789abcdef/asset", true)]
        [TestCase("./0123456789ABCDEF0123456789ABCDEF/pathname", true)]
        [TestCase("0123456789abcdef0123456789abcdef/asset.meta", true)]
        [TestCase("0123456789abcdef0123456789abcde/asset", false)]
        [TestCase("0123456789abcdef0123456789abcdeg/asset", false)]
        [TestCase("0123456789abcdef0123456789abcdef/../asset", false)]
        [TestCase("0123456789abcdef0123456789abcdef/sub/asset", false)]
        [TestCase("0123456789abcdef0123456789abcdef/other", false)]
        [TestCase("", false)]
        public void TryClassify_AcceptsOnlyGuidAndKnownParts(string name, bool expected)
        {
            Assert.That(UnityPackageReader.TryClassify(name, out _, out _), Is.EqualTo(expected));
        }

        [Test]
        public void Extract_TooManyEntries_Throws()
        {
            byte[] package = Package(FileEntry(PrefabGuid + "/pathname", "a"), FileEntry(ModelGuid + "/pathname", "b"));
            var limits = new UnityPackageLimits(1 << 20, 1 << 20, 1, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_EntryOverSizeLimit_Throws()
        {
            byte[] package = Package(FileEntry(PrefabGuid + "/asset", new byte[2000]));
            var limits = new UnityPackageLimits(1 << 20, 1000, 100, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_TotalOverLimit_Throws()
        {
            byte[] package = Package(FileEntry(PrefabGuid + "/asset", new byte[600]), FileEntry(ModelGuid + "/asset", new byte[600]));
            var limits = new UnityPackageLimits(1000, 1 << 20, 100, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_CompressionBomb_Throws()
        {
            // 80 MB of zeros compresses to well under 1 MB, far beyond a 1:200 ratio.
            byte[] package = Package(FileEntry(PrefabGuid + "/asset", new byte[80 << 20]));

            Assert.Throws<UnityPackageException>(() => Extract(package, UnityPackageLimits.Default));
        }

        [Test]
        public void Extract_NotGzip_Throws()
        {
            Assert.Throws<UnityPackageException>(() => Extract(Encoding.ASCII.GetBytes("glTF not a package at all"), UnityPackageLimits.Default));
        }

        [Test]
        public void Extract_Truncated_Throws()
        {
            byte[] tar = Tar(new[] { FileEntry(PrefabGuid + "/asset", new byte[5000]) });
            byte[] truncated = new byte[2000];
            Array.Copy(tar, truncated, truncated.Length);

            Assert.Throws<UnityPackageException>(() => Extract(Gzip(truncated), UnityPackageLimits.Default));
        }

        private UnityPackageReader Extract(byte[] package, UnityPackageLimits limits)
        {
            using (var stream = new MemoryStream(package))
            {
                return UnityPackageReader.Extract(stream, Path.Combine(_folder, "cache"), limits);
            }
        }
    }
}
