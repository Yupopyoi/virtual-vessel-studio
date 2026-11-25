using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;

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
                Dir(PrefabGuid + "/"),
                File(PrefabGuid + "/pathname", "Assets/Avatar/Avatar.prefab\n00"),
                File(PrefabGuid + "/asset.meta", "fileFormatVersion: 2\nguid: " + PrefabGuid + "\n"),
                File(PrefabGuid + "/asset", "%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: Avatar\n"),
                File("./" + ModelGuid.ToUpperInvariant() + "/pathname", "Assets/Avatar/Avatar.fbx"),
                File("./" + ModelGuid.ToUpperInvariant() + "/asset", new byte[1000]),
                File(PrefabGuid + "/preview.png", new byte[10]));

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
                File("../escape/asset", "outside"),
                File("/absolute/asset", "outside"),
                File(PrefabGuid + "/../../escape", "outside"),
                File(PrefabGuid + "/Editor/script.cs", "class X {}"),
                File("not-a-guid/asset", "outside"),
                Link(PrefabGuid + "/asset", "/etc/passwd"));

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
            byte[] package = Package(File(PrefabGuid + "/pathname", "a"), File(ModelGuid + "/pathname", "b"));
            var limits = new UnityPackageLimits(1 << 20, 1 << 20, 1, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_EntryOverSizeLimit_Throws()
        {
            byte[] package = Package(File(PrefabGuid + "/asset", new byte[2000]));
            var limits = new UnityPackageLimits(1 << 20, 1000, 100, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_TotalOverLimit_Throws()
        {
            byte[] package = Package(File(PrefabGuid + "/asset", new byte[600]), File(ModelGuid + "/asset", new byte[600]));
            var limits = new UnityPackageLimits(1000, 1 << 20, 100, 200, 1 << 20);

            Assert.Throws<UnityPackageException>(() => Extract(package, limits));
        }

        [Test]
        public void Extract_CompressionBomb_Throws()
        {
            // 80 MB of zeros compresses to well under 1 MB, far beyond a 1:200 ratio.
            byte[] package = Package(File(PrefabGuid + "/asset", new byte[80 << 20]));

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
            byte[] tar = Tar(new[] { File(PrefabGuid + "/asset", new byte[5000]) });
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

        private static Entry File(string name, string text)
        {
            return File(name, Encoding.UTF8.GetBytes(text));
        }

        private static Entry File(string name, byte[] data)
        {
            return new Entry(name, data, '0', null);
        }

        private static Entry Dir(string name)
        {
            return new Entry(name, new byte[0], '5', null);
        }

        private static Entry Link(string name, string target)
        {
            return new Entry(name, new byte[0], '2', target);
        }

        private static byte[] Package(params Entry[] entries)
        {
            return Gzip(Tar(entries));
        }

        private static byte[] Gzip(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionMode.Compress))
                {
                    gzip.Write(data, 0, data.Length);
                }

                return output.ToArray();
            }
        }

        // Writes a minimal ustar archive, as Unity's exporter does.
        private static byte[] Tar(IEnumerable<Entry> entries)
        {
            using (var output = new MemoryStream())
            {
                foreach (Entry entry in entries)
                {
                    var header = new byte[512];
                    WriteText(header, 0, entry.Name, 100);
                    WriteText(header, 100, "0000644", 8);
                    WriteText(header, 124, Convert.ToString(entry.Data.Length, 8).PadLeft(11, '0'), 12);
                    header[156] = (byte)entry.Type;
                    if (entry.LinkTarget != null)
                    {
                        WriteText(header, 157, entry.LinkTarget, 100);
                    }

                    WriteText(header, 257, "ustar", 6);
                    for (int i = 148; i < 156; i++)
                    {
                        header[i] = (byte)' ';
                    }

                    int sum = 0;
                    foreach (byte value in header)
                    {
                        sum += value;
                    }

                    WriteText(header, 148, Convert.ToString(sum, 8).PadLeft(6, '0'), 7);
                    output.Write(header, 0, header.Length);
                    output.Write(entry.Data, 0, entry.Data.Length);
                    int padding = (512 - (entry.Data.Length % 512)) % 512;
                    output.Write(new byte[padding], 0, padding);
                }

                output.Write(new byte[1024], 0, 1024);
                return output.ToArray();
            }
        }

        private static void WriteText(byte[] block, int offset, string text, int length)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Array.Copy(bytes, 0, block, offset, Math.Min(bytes.Length, length));
        }

        private readonly struct Entry
        {
            public Entry(string name, byte[] data, char type, string linkTarget)
            {
                Name = name;
                Data = data;
                Type = type;
                LinkTarget = linkTarget;
            }

            public string Name { get; }

            public byte[] Data { get; }

            public char Type { get; }

            public string LinkTarget { get; }
        }
    }
}
