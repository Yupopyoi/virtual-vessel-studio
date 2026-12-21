using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The motions the user adds, and playing them in turn (avatar detailed design 7.12).</summary>
    public sealed class MotionLibraryTests
    {
        private string _root;
        private int _ids;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vv-motions-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public async Task Archive_RegistersEachReadableMotion_AndSaysWhatItLeftOut()
        {
            string pack = Zip("dance.zip", ("body.fake", new byte[] { 1, 2 }), ("camera.fake", new byte[] { 0 }), ("wave.fake", new byte[] { 1 }), ("readme.txt", new byte[] { 0x41 }));
            MotionLibrary library = Library();
            int changed = 0;
            library.Changed += () => changed++;

            CrudResult<MotionAdded> added = await library.AddAsync(pack, null, CancellationToken.None);

            Assert.That(added.Ok, Is.True, added.ToString());
            Assert.That(added.Value.Records.Select(r => r.Name), Is.EqualTo(new[] { "body", "wave" }));
            Assert.That(added.Value.Skipped, Is.EqualTo(1));
            Assert.That(added.Value.TermsFiles, Is.EqualTo(new[] { "readme.txt" }));
            Assert.That(changed, Is.EqualTo(1));
            IReadOnlyList<MotionRecord> listed = library.List().Value;
            Assert.That(listed.Count, Is.EqualTo(2));
            Assert.That(listed.All(r => r.Enabled), Is.True, "A new motion plays.");
            Assert.That(listed[0].SourceName, Is.EqualTo("dance.zip"));
            Assert.That(listed[0].TermsFiles, Is.EqualTo(new[] { "readme.txt" }));
            Assert.That(File.ReadAllBytes(listed[0].Path), Is.EqualTo(new byte[] { 1, 2 }), "The motion's own bytes are kept.");
        }

        [Test]
        public async Task Package_IsOpenedByItsReader_AndItsMotionsAreKeptLikeAnArchive()
        {
            string pack = Source("motions.pack", new byte[] { 9 });
            var files = new MotionFiles(new IMotionFormat[] { new FakeFormat() }, null, null, new IMotionPackage[] { new FakePackage() });
            var library = new MotionLibrary(Path.Combine(_root, "Motions"), files, new FixedClock(), () => (++_ids).ToString("D4"));

            CrudResult<MotionAdded> added = await library.AddAsync(pack, null, CancellationToken.None);

            Assert.That(files.FileExtensions, Does.Contain(".pack"));
            Assert.That(added.Ok, Is.True, added.ToString());
            Assert.That(added.Value.Records.Select(r => r.Name), Is.EqualTo(new[] { "Wait" }));
            Assert.That(added.Value.Skipped, Is.EqualTo(1));
            Assert.That(added.Value.TermsFiles, Is.EqualTo(new[] { "License.txt" }));
        }

        [Test]
        public async Task UserIsAskedFirst_WithWhatWouldBeAdded_AndDecliningKeepsNothing()
        {
            string pack = Zip("dance.zip", ("body.fake", new byte[] { 1 }), ("camera.fake", new byte[] { 0 }), ("readme.txt", new byte[] { 0x41 }));
            MotionLibrary library = Library();
            MotionPreview asked = null;

            CrudResult<MotionAdded> added = await library.AddAsync(pack, p =>
            {
                asked = p;
                return Task.FromResult(false);
            }, CancellationToken.None);

            Assert.That(asked.Count, Is.EqualTo(1));
            Assert.That(asked.Skipped, Is.EqualTo(1));
            Assert.That(asked.TermsFiles, Is.EqualTo(new[] { "readme.txt" }));
            Assert.That(added.Ok, Is.True);
            Assert.That(added.Value.Declined, Is.True);
            Assert.That(library.List().Value, Is.Empty);
        }

        [Test]
        public async Task FileWithoutAReadableMotion_IsRefused_AndNothingIsKept()
        {
            string pack = Source("camera.fake", new byte[] { 0 });
            MotionLibrary library = Library();

            CrudResult<MotionAdded> added = await library.AddAsync(pack, null, CancellationToken.None);

            Assert.That(added.Error, Is.EqualTo(CrudError.Invalid));
            Assert.That(library.List().Value, Is.Empty);
        }

        [Test]
        public async Task FileTheFormatDoesNotTake_IsRefused()
        {
            MotionLibrary library = Library();

            CrudResult<MotionAdded> added = await library.AddAsync(Source("song.mp3", new byte[] { 1 }), null, CancellationToken.None);

            Assert.That(added.Error, Is.EqualTo(CrudError.Invalid));
        }

        [Test]
        public async Task Motion_IsRenamedTurnedOffAndDeleted()
        {
            string pack = Source("one.fake", new byte[] { 1 });
            MotionLibrary library = Library();
            string id = (await library.AddAsync(pack, null, CancellationToken.None)).Value.Records[0].Id;

            CrudResult<MotionRecord> renamed = library.Update(id, new MotionChange(name: "  Jump  "));
            CrudResult<MotionRecord> off = library.Update(id, new MotionChange(enabled: false));
            CrudResult<MotionRecord> empty = library.Update(id, new MotionChange(name: " "));

            Assert.That(renamed.Value.Name, Is.EqualTo("Jump"));
            Assert.That(off.Value.Enabled, Is.False);
            Assert.That(off.Value.Name, Is.EqualTo("Jump"), "Other values are left as they are.");
            Assert.That(empty.Error, Is.EqualTo(CrudError.Invalid));
            Assert.That(library.Delete(id).Ok, Is.True);
            Assert.That(library.Get(id).Error, Is.EqualTo(CrudError.NotFound));
            Assert.That(library.Delete(id).Ok, Is.True, "Deleting what is gone succeeds.");
            Assert.That(library.Delete("../escape").Error, Is.EqualTo(CrudError.Invalid));
        }

        [Test]
        public async Task UnknownFieldsInAProfile_AreKept_WhenItIsChanged()
        {
            string pack = Source("one.fake", new byte[] { 1 });
            MotionLibrary library = Library();
            MotionRecord record = (await library.AddAsync(pack, null, CancellationToken.None)).Value.Records[0];
            string profile = Path.Combine(Path.GetDirectoryName(record.Path), MotionLibrary.ProfileFile);
            File.WriteAllText(profile, File.ReadAllText(profile).Replace("\"name\"", "\"future\": 7, \"name\""));

            library.Update(record.Id, new MotionChange(enabled: false));

            Assert.That(File.ReadAllText(profile), Does.Contain("future"));
        }

        [Test]
        public void Shuffle_PlaysEnabledMotionsInTurn_BlendingFromOneToTheNext()
        {
            var records = new List<MotionRecord> { Record("a", true), Record("b", true), Record("off", false) };
            var loaded = new List<string>();
            var shuffle = new MotionShuffle(
                () => records,
                r =>
                {
                    loaded.Add(r.Id);
                    return Task.FromResult(Still(r.Id == "a" ? 10f : 40f, 1f));
                },
                () => 0.0);
            var pose = new HumanPose();

            Assert.That(shuffle.Sample(0.0, pose), Is.True);
            Assert.That(shuffle.CurrentId, Is.EqualTo("a"));
            Assert.That(pose.Hips.y, Is.EqualTo(10f));
            Assert.That(shuffle.Sample(0.5, pose), Is.True);
            Assert.That(loaded, Is.EqualTo(new[] { "a", "b" }), "The next one is read while one plays.");

            shuffle.Sample(1.0, pose);
            Assert.That(shuffle.CurrentId, Is.EqualTo("b"), "Not the same one twice in a row.");
            Assert.That(pose.Hips.y, Is.EqualTo(10f).Within(1e-4f), "The blend starts from where the last one ended.");
            shuffle.Sample(1.0 + (MotionShuffle.BlendSeconds / 2), pose);
            Assert.That(pose.Hips.y, Is.EqualTo(25f).Within(0.5f));
            shuffle.Sample(1.0 + MotionShuffle.BlendSeconds, pose);
            Assert.That(pose.Hips.y, Is.EqualTo(40f));
            Assert.That(loaded.Contains("off"), Is.False);
        }

        [Test]
        public void Shuffle_WithNothingEnabled_PlaysNothing_UntilTheListChanges()
        {
            var records = new List<MotionRecord> { Record("a", false) };
            int lists = 0;
            var shuffle = new MotionShuffle(
                () =>
                {
                    lists++;
                    return records;
                },
                r => Task.FromResult(Still(1f, 1f)),
                () => 0.0);
            var pose = new HumanPose();

            Assert.That(shuffle.Sample(0.0, pose), Is.False);
            Assert.That(shuffle.Sample(0.1, pose), Is.False);
            Assert.That(lists, Is.EqualTo(1), "The list is not read every frame.");

            records[0] = Record("a", true);
            shuffle.ListChanged();

            Assert.That(shuffle.Sample(0.2, pose), Is.True);
        }

        [Test]
        public void Shuffle_LeavesOutAMotionThatCannotBeRead()
        {
            var records = new List<MotionRecord> { Record("bad", true), Record("good", true) };
            var failed = new List<string>();
            var shuffle = new MotionShuffle(
                () => records,
                r => r.Id == "bad" ? Task.FromException<HumanMotion>(new MotionFormatException("broken")) : Task.FromResult(Still(2f, 1f)),
                () => 0.0,
                (id, e) => failed.Add(id));
            var pose = new HumanPose();

            shuffle.Sample(0.0, pose);
            bool playing = shuffle.Sample(0.1, pose);

            Assert.That(failed, Is.EqualTo(new[] { "bad" }));
            Assert.That(playing, Is.True);
            Assert.That(shuffle.CurrentId, Is.EqualTo("good"));
        }

        [Test]
        public void Shuffle_WithAnIdle_PlaysItFirst_BetweenMotions_AndWhileNoneIsEnabled()
        {
            var records = new List<MotionRecord> { Record("a", true), Record("b", true) };
            var idles = new List<double>();
            var shuffle = new MotionShuffle(
                () => records,
                r => Task.FromResult(Still(r.Id == "a" ? 10f : 40f, 1f)),
                () => 0.0,
                idle: start =>
                {
                    idles.Add(start);
                    return Still(-5f, 2f);
                });
            var pose = new HumanPose();

            Assert.That(shuffle.Sample(0.0, pose), Is.True);
            Assert.That(shuffle.Idling, Is.True, "The idle plays first.");
            Assert.That(shuffle.CurrentId, Is.Null);
            Assert.That(pose.Hips.y, Is.EqualTo(-5f));

            shuffle.Sample(2.0, pose);
            Assert.That(shuffle.Idling, Is.False);
            Assert.That(shuffle.CurrentId, Is.EqualTo("a"), "A motion follows the idle.");

            shuffle.Sample(3.0, pose);
            Assert.That(shuffle.Idling, Is.True, "The idle follows a motion, not the next motion.");
            Assert.That(idles, Is.EqualTo(new[] { 0.0, 3.0 }), "Each idle starts at the time it begins, so idles join up.");

            records.Clear();
            shuffle.ListChanged();
            shuffle.Sample(5.0, pose);
            shuffle.Sample(7.0, pose);
            Assert.That(shuffle.Idling, Is.True, "With nothing enabled the idle goes on.");
            Assert.That(idles, Is.EqualTo(new[] { 0.0, 3.0, 5.0, 7.0 }));
        }

        [Test]
        public void Shuffle_StartsAMotionWhereTheBodyStands_AndTheIdleEasesBackAcrossTheFloor()
        {
            // The motion is made standing 5 cm to the side and walks 20 cm while it plays.
            var records = new List<MotionRecord> { Record("a", true) };
            var shuffle = new MotionShuffle(
                () => records,
                r => Task.FromResult(Moving(new Vector3(0.05f, 1f, 0f), new Vector3(0.25f, 1f, 0f), 1f)),
                () => 0.0,
                idle: start => Moving(new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f), 6f));
            var pose = new HumanPose();
            var places = new List<float>();
            for (int frame = 0; frame <= 30 * 13; frame++)
            {
                shuffle.Sample(frame / 30.0, pose);
                places.Add(MotionShuffle.FloorPlace(pose, 1f).x);
            }

            float largestStep = places.Zip(places.Skip(1), (a, b) => Mathf.Abs(b - a)).Max();
            Assert.That(places[(6 * 30) + 1], Is.EqualTo(0f).Within(0.01f), "The motion starts where the idle stood.");
            Assert.That(places[7 * 30], Is.EqualTo(0.2f).Within(0.001f), "It moves as it was made.");
            Assert.That(places[7 * 30] - places[(7 * 30) + 15], Is.LessThan(0.001f), "The idle stands where the motion ended at first.");
            Assert.That(places[13 * 30], Is.EqualTo(0f).Within(0.001f), "Then it eases back to where it stands.");
            Assert.That(largestStep, Is.LessThan(2f * 0.2f / 30f), "Nothing moves faster than twice the motion's own walk from one frame to the next.");
        }

        [Test]
        public void Shuffle_BlendsMotionsOfOtherScales_InTheAvatarsMeters()
        {
            var records = new List<MotionRecord> { Record("a", true) };
            HumanMotion idle = Moving(new Vector3(0.1f, 1f, 0f), new Vector3(0.1f, 1f, 0f), 2f);
            HumanMotion motion = Moving(new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.5f, 0f), 2f);
            var shuffle = new MotionShuffle(() => records, r => Task.FromResult(motion), () => 0.0, idle: start => idle);
            Func<HumanMotion, float> scaleOf = m => m == motion ? 2f : 1f;
            var pose = new HumanPose();

            shuffle.Sample(0.0, pose, scaleOf);
            shuffle.Sample(1.0, pose, scaleOf);
            shuffle.Sample(2.0, pose, scaleOf);

            Assert.That(shuffle.Idling, Is.False);
            Assert.That(MotionShuffle.FloorPlace(pose, 2f).x, Is.EqualTo(0.1f).Within(1e-4f), "Where the idle stood, in meters.");
            Assert.That(pose.Hips.y * 2f, Is.EqualTo(1f).Within(1e-4f), "The hips as high as they were, in meters.");
            shuffle.Sample(2.0 + MotionShuffle.BlendSeconds, pose, scaleOf);
            Assert.That(pose.Hips.y, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void ChooseNext_SkipsTheLastOne_UnlessItIsTheOnlyOne()
        {
            var both = new[] { Record("a", true), Record("b", true) };
            var unreadable = new HashSet<string>();

            Assert.That(MotionShuffle.ChooseNext(both, "a", unreadable, 0.0).Id, Is.EqualTo("b"));
            Assert.That(MotionShuffle.ChooseNext(new[] { Record("a", true) }, "a", unreadable, 0.9).Id, Is.EqualTo("a"));
            Assert.That(MotionShuffle.ChooseNext(both, null, unreadable, 0.99).Id, Is.EqualTo("b"));
            Assert.That(MotionShuffle.ChooseNext(new[] { Record("a", false) }, null, unreadable, 0.0), Is.Null);
        }

        private MotionLibrary Library()
        {
            var files = new MotionFiles(new IMotionFormat[] { new FakeFormat() }, null, paths => paths.Where(n => n.EndsWith("readme.txt", StringComparison.Ordinal)).Select(Path.GetFileName).ToList());
            return new MotionLibrary(Path.Combine(_root, "Motions"), files, new FixedClock(), () => (++_ids).ToString("D4"));
        }

        private string Source(string name, byte[] bytes)
        {
            string path = Path.Combine(_root, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private string Zip(string name, params (string Name, byte[] Bytes)[] files)
        {
            string path = Path.Combine(_root, name);
            using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach ((string file, byte[] bytes) in files)
                {
                    using (Stream stream = zip.CreateEntry("pack/" + file).Open())
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
            }

            return path;
        }

        private static MotionRecord Record(string id, bool enabled)
        {
            return new MotionRecord(id, id, enabled, id + ".vmd", id + ".zip", null, DateTimeOffset.UnixEpoch, id);
        }

        // A motion of seconds length whose hips move steadily from one offset to another.
        private static HumanMotion Moving(Vector3 from, Vector3 to, float seconds)
        {
            int count = Mathf.RoundToInt(seconds * HumanMotion.FramesPerSecond) + 1;
            var frames = new HumanPose[count];
            for (int i = 0; i < count; i++)
            {
                frames[i] = new HumanPose { Hips = Vector3.Lerp(from, to, i / (float)(count - 1)) };
            }

            return new HumanMotion(frames, new[] { AvatarBone.Hips }, 1.6f, false);
        }

        // A motion of seconds length whose hips stay at height.
        private static HumanMotion Still(float height, float seconds)
        {
            int count = (int)(seconds * HumanMotion.FramesPerSecond) + 1;
            var frames = new HumanPose[count];
            for (int i = 0; i < count; i++)
            {
                frames[i] = new HumanPose { Hips = new Vector3(0f, height, 0f) };
            }

            return new HumanMotion(frames, Array.Empty<AvatarBone>(), 1.6f, false);
        }

        private sealed class FakeFormat : IMotionFormat
        {
            public IReadOnlyList<string> FileExtensions { get; } = new[] { ".fake" };

            public long MaxBytes => 1024;

            public string Check(byte[] bytes)
            {
                return bytes.Length > 0 && bytes[0] == 1 ? null : "Not a body's motion.";
            }

            public Func<HumanMotion> Parse(byte[] bytes)
            {
                return () => Still(1f, 1f);
            }
        }

        private sealed class FakePackage : IMotionPackage
        {
            public IReadOnlyList<string> FileExtensions { get; } = new[] { ".PACK" };

            public MotionSource Open(string path, CancellationToken cancellationToken)
            {
                return new MotionSource(new[] { new MotionFile("Wait.fake", new byte[] { 1 }), new MotionFile("Broken.fake", new byte[] { 0 }) }, new[] { "License.txt" });
            }
        }

        private sealed class FixedClock : ISystemClock
        {
            public DateTimeOffset UtcNow { get; } = new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
