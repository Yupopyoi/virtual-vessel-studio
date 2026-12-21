using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Avatar.Vrm;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The motions that come with the app (avatar detailed design 7.12).</summary>
    public sealed class BuiltInMotionsTests
    {
        private static readonly string s_shipped = Path.Combine(Application.streamingAssetsPath, BuiltInMotions.Folder);
        private string _root;
        private string _motions;
        private MotionLibrary _library;
        private int _ids;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vv-builtin-motions-" + Guid.NewGuid().ToString("N"));
            _motions = Path.Combine(_root, "Motions");
            var files = new MotionFiles(new IMotionFormat[] { new VrmaMotionFormat() }, null, paths => new List<string>());
            _library = new MotionLibrary(_motions, files, new UtcSystemClock(), () => (++_ids).ToString("D4"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        // The library comes back to the caller's context after reading, so the adding runs on with Unity's updates.
        [UnityTest]
        public IEnumerator TheShippedMotions_AreAdded_InTheLanguage_AndPlay()
        {
            yield return Add("ja");

            List<MotionRecord> records = _library.List().Value.ToList();
            var manifest = new ConfigFileStore<BuiltInMotionManifest>(s_shipped, BuiltInMotions.ManifestFile, BuiltInMotionManifest.SchemaVersion, () => new BuiltInMotionManifest(), new UtcSystemClock()).Load().Value;
            Assert.That(manifest.Motions, Is.Not.Empty);
            Assert.That(records.Select(r => r.Name), Is.EquivalentTo(manifest.Motions.Select(m => m.Names["ja"])));
            Assert.That(records.All(r => r.Enabled), Is.True);

            foreach (MotionRecord record in records)
            {
                HumanMotion motion = new VrmaMotionFormat().Parse(File.ReadAllBytes(record.Path))();
                Assert.That(motion.Seconds, Is.InRange(1f, 20f), record.Name);
                Assert.That(motion.Bones, Has.Member(AvatarBone.LeftHand).And.Member(AvatarBone.RightHand));
            }
        }

        [UnityTest]
        public IEnumerator AMotionIsAddedOnce_AndOneTheUserDeleted_DoesNotComeBack()
        {
            yield return Add("en");
            MotionRecord first = _library.List().Value.First();
            Assert.That(first.Name, Is.EqualTo("Wave"));
            _library.Delete(first.Id);

            yield return Add("en");

            Assert.That(_library.List().Value, Has.Count.EqualTo(0));
        }

        [Test]
        public void TheList_LeavesOutWhatWasAdded_AndFilesOutsideItsFolder()
        {
            var motions = new[]
            {
                new BuiltInMotion { Id = "a", File = "a.vrma" },
                new BuiltInMotion { Id = "b", File = "../b.vrma" },
                new BuiltInMotion { Id = "c", File = "sub/c.vrma" },
                new BuiltInMotion { Id = "", File = "d.vrma" },
            };

            Assert.That(BuiltInMotions.Missing(motions, new[] { "c" }).Select(m => m.Id), Is.EqualTo(new[] { "a" }));
            Assert.That(BuiltInMotions.NameFor(new BuiltInMotion { Id = "x", Names = new Dictionary<string, string> { ["en"] = "X" } }, "ja"), Is.EqualTo("X"));
            Assert.That(BuiltInMotions.NameFor(new BuiltInMotion { Id = "x" }, "ja"), Is.EqualTo("x"));
        }

        [Test]
        public void WithoutALibrary_NothingIsAdded()
        {
            using (var builtIn = new BuiltInMotions(null, s_shipped, _motions, "ja", new UtcSystemClock(), null))
            {
                builtIn.InitializeAsync(CancellationToken.None);
                Assert.That(builtIn.Adding.IsCompleted, Is.True);
            }

            Assert.That(Directory.Exists(_motions) && Directory.GetFiles(_motions).Length > 0, Is.False);
        }

        private IEnumerator Add(string language)
        {
            using (var builtIn = new BuiltInMotions(_library, s_shipped, _motions, language, new UtcSystemClock(), null))
            {
                builtIn.InitializeAsync(CancellationToken.None);
                double until = Time.realtimeSinceStartupAsDouble + 30.0;
                while (!builtIn.Adding.IsCompleted && Time.realtimeSinceStartupAsDouble < until)
                {
                    yield return null;
                }

                Assert.That(builtIn.Adding.IsCompleted, Is.True, "The adding finished.");
                builtIn.Adding.GetAwaiter().GetResult();
            }
        }
    }
}
