using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Audio.Tests
{
    /// <summary>The BGM and SE that come with the app (BGM and SE detailed design 6.3).</summary>
    public sealed class BuiltInAudioClipsTests
    {
        private string _root;
        private string _builtIn;
        private string _audio;
        private AudioClipLibrary _library;
        private int _ids;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vv-builtin-" + Guid.NewGuid().ToString("N"));
            _builtIn = Path.Combine(_root, "BuiltIn");
            _audio = Path.Combine(_root, "Audio");
            Directory.CreateDirectory(_builtIn);
            _library = new AudioClipLibrary(_audio, new StepClock(), Probe, () => (++_ids).ToString("x4"));
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        // As in AudioClipLibraryTests: a file's length is in its name, and "bad" cannot be read.
        private static AudioFileInfo Probe(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.Contains("bad"))
            {
                throw new InvalidDataException("Cannot be decoded.");
            }

            return new AudioFileInfo(TimeSpan.FromSeconds(int.Parse(name.Split('-').Last())), 48000, 1);
        }

        private static BuiltInAudioClip Clip(string id, string kind, string file, string ja = null, string en = null)
        {
            var names = new Dictionary<string, string>();
            if (ja != null)
            {
                names["ja"] = ja;
            }

            if (en != null)
            {
                names["en"] = en;
            }

            return new BuiltInAudioClip { Id = id, Kind = kind, File = file, Names = names };
        }

        private static AudioClipRecord Record(string id, IReadOnlyDictionary<string, string> names)
        {
            return new AudioClipRecord(id, AudioClipKind.Bgm, id, new AudioClipSettings(0f, true), default, names);
        }

        private void Ship(params BuiltInAudioClip[] clips)
        {
            foreach (BuiltInAudioClip clip in clips)
            {
                string path = Path.Combine(_builtIn, clip.File);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            }

            new ConfigFileStore<BuiltInAudioManifest>(_builtIn, BuiltInAudioClips.ManifestFile, BuiltInAudioManifest.SchemaVersion, () => new BuiltInAudioManifest(), new StepClock())
                .Save(new BuiltInAudioManifest { Clips = clips.ToList() });
        }

        private BuiltInAudioClips Samples(string language = "ja")
        {
            var samples = new BuiltInAudioClips(_library, _builtIn, _audio, language, new StepClock(), null);
            samples.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
            return samples;
        }

        private static CrudResult<int> Add(BuiltInAudioClips samples, AudioClipKind kind)
        {
            return samples.AddMissingAsync(kind, CancellationToken.None).GetAwaiter().GetResult();
        }

        private string[] Names(AudioClipKind kind)
        {
            return _library.List(kind).Value.Select(clip => clip.Name).ToArray();
        }

        private ConfigFileStore<BuiltInAudioState> StateStore()
        {
            return new ConfigFileStore<BuiltInAudioState>(_audio, BuiltInAudioClips.StateFile, BuiltInAudioState.SchemaVersion, () => new BuiltInAudioState(), new StepClock());
        }

        [Test]
        public void AtStart_NothingIsAdded_TheSamplesWaitForTheUser()
        {
            Ship(Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"), Clip("se-chime", "soundEffect", "se/chime-2.wav", "ピンポーン", "Chime"));

            using (BuiltInAudioClips samples = Samples())
            {
                Assert.That(Names(AudioClipKind.Bgm), Is.Empty);
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.EqualTo(1));
                Assert.That(samples.MissingCount(AudioClipKind.SoundEffect), Is.EqualTo(1));
            }
        }

        [Test]
        public void Adding_AddsEachOfTheKind_InTheLanguage_InOrder()
        {
            Ship(Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"),
                 Clip("bgm-waltz", "bgm", "bgm/waltz-36.wav", "ワルツ", "Waltz"),
                 Clip("se-chime", "soundEffect", "se/chime-2.wav", "ピンポーン", "Chime"));

            using (BuiltInAudioClips samples = Samples())
            {
                CrudResult<int> added = Add(samples, AudioClipKind.Bgm);

                Assert.That(added.Ok && added.Value == 2, Is.True);
                Assert.That(Names(AudioClipKind.Bgm), Is.EqualTo(new[] { "ポップ", "ワルツ" }));
                Assert.That(Names(AudioClipKind.SoundEffect), Is.Empty, "Only the kind asked for.");
                Assert.That(_library.List(AudioClipKind.Bgm).Value.All(clip => clip.Settings.Loop), Is.True, "Built-in BGM loops, like any BGM.");
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.Zero);
            }
        }

        [Test]
        public void AddingAgain_AddsOnlyWhatWasDeleted_NeverTwice()
        {
            Ship(Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"), Clip("bgm-waltz", "bgm", "bgm/waltz-36.wav", "ワルツ", "Waltz"));
            using (BuiltInAudioClips samples = Samples())
            {
                Add(samples, AudioClipKind.Bgm);
                AudioClipRecord pop = _library.List(AudioClipKind.Bgm).Value.First();
                Assert.That(_library.Update(pop.Id, new AudioClipChange(name: "My pop")).Ok, Is.True);
                string waltz = _library.List(AudioClipKind.Bgm).Value.Last().Id;
                Assert.That(_library.Delete(waltz).Ok, Is.True);
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.EqualTo(1), "A renamed one is still there.");

                Assert.That(Add(samples, AudioClipKind.Bgm).Value, Is.EqualTo(1));
            }

            using (BuiltInAudioClips samples = Samples())
            {
                Assert.That(Names(AudioClipKind.Bgm), Is.EqualTo(new[] { "My pop", "ワルツ" }));
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.Zero, "Remembered across starts.");
                Assert.That(Add(samples, AudioClipKind.Bgm).Value, Is.Zero);
            }
        }

        [Test]
        public void AFileFromBefore_FindsItsSamplesByTheirNames()
        {
            Ship(Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"), Clip("bgm-waltz", "bgm", "bgm/waltz-36.wav", "ワルツ", "Waltz"));
            var names = new Dictionary<string, string> { ["ja"] = "ポップ", ["en"] = "Pop" };
            Assert.That(_library.AddAsync(AudioClipKind.Bgm, Path.Combine(_builtIn, "bgm/pop-30.wav"), "ポップ", names, CancellationToken.None).GetAwaiter().GetResult().Ok, Is.True);
            // As written by a version that added the samples at start: both added, the waltz deleted since.
            StateStore().Save(new BuiltInAudioState { Added = new List<string> { "bgm-pop", "bgm-waltz" }, Records = null });

            using (BuiltInAudioClips samples = Samples())
            {
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.EqualTo(1));
                Add(samples, AudioClipKind.Bgm);
            }

            Assert.That(Names(AudioClipKind.Bgm), Is.EqualTo(new[] { "ポップ", "ワルツ" }));
            BuiltInAudioState state = StateStore().Load().Value;
            Assert.That(state.Records.Keys, Is.EquivalentTo(new[] { "bgm-pop", "bgm-waltz" }), "Now remembered by registration.");
        }

        [Test]
        public void OneThatCannotBeAdded_IsReported_AndTheOthersAdded()
        {
            Ship(Clip("bgm-broken", "bgm", "bgm/bad-30.wav", "壊れた", "Broken"), Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"));

            using (BuiltInAudioClips samples = Samples())
            {
                CrudResult<int> added = Add(samples, AudioClipKind.Bgm);

                Assert.That(added.Error, Is.EqualTo(CrudError.StorageFailed));
                Assert.That(Names(AudioClipKind.Bgm), Is.EqualTo(new[] { "ポップ" }), "The others are still added.");
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.EqualTo(1), "Tried again at the next press.");
            }
        }

        [Test]
        public void InEnglish_TheEnglishNames()
        {
            Ship(Clip("bgm-pop", "bgm", "bgm/pop-30.wav", "ポップ", "Pop"));

            using (BuiltInAudioClips samples = Samples("en"))
            {
                Add(samples, AudioClipKind.Bgm);
            }

            Assert.That(Names(AudioClipKind.Bgm), Is.EqualTo(new[] { "Pop" }));
        }

        [Test]
        public void WithoutTheFolder_NothingIsMissing()
        {
            Directory.Delete(_builtIn, true);

            using (BuiltInAudioClips samples = Samples())
            {
                Assert.That(samples.MissingCount(AudioClipKind.Bgm), Is.Zero);
                Assert.That(Add(samples, AudioClipKind.Bgm).Value, Is.Zero);
            }

            Assert.That(Names(AudioClipKind.Bgm), Is.Empty);
        }

        [Test]
        public void Present_FollowsTheRegistrations_AndTakesEachOnce()
        {
            var clips = new[] { Clip("bgm-a", "bgm", "a.wav", "あ", "A"), Clip("bgm-b", "bgm", "b.wav", "あ", "A"), Clip("bgm-c", "bgm", "c.wav") };
            var names = new Dictionary<string, string> { ["ja"] = "あ", ["en"] = "A" };
            var records = new[] { Record("r1", names), Record("r2", null) };
            var state = new BuiltInAudioState { Added = new List<string> { "bgm-a", "bgm-b", "bgm-c" }, Records = new Dictionary<string, string> { ["bgm-c"] = "gone" } };

            Dictionary<string, string> present = BuiltInAudioClips.Present(clips, state, records);

            Assert.That(present, Is.EquivalentTo(new Dictionary<string, string> { ["bgm-a"] = "r1" }), "b has the same names but r1 is taken; c's registration is gone.");
        }

        [Test]
        public void Missing_SkipsWhatWasAdded_AndWhatIsMalformed()
        {
            var clips = new[]
            {
                Clip("bgm-a", "bgm", "bgm/a.wav"),
                Clip("bgm-b", "bgm", "bgm/b.wav"),
                Clip("x-kind", "video", "x.wav"),
                Clip("x-up", "bgm", "../outside.wav"),
                Clip("x-rooted", "bgm", @"C:\outside.wav"),
                Clip(null, "bgm", "bgm/c.wav"),
                null,
            };

            IReadOnlyList<BuiltInAudioClip> missing = BuiltInAudioClips.Missing(clips, new[] { "bgm-a" });

            Assert.That(missing.Select(clip => clip.Id), Is.EqualTo(new[] { "bgm-b" }));
        }

        [Test]
        public void NameFor_FallsBackToEnglish_ThenTheId()
        {
            Assert.That(BuiltInAudioClips.NameFor(Clip("a", "bgm", "a.wav", "あ", "A"), "ja"), Is.EqualTo("あ"));
            Assert.That(BuiltInAudioClips.NameFor(Clip("a", "bgm", "a.wav", "あ", "A"), "fr"), Is.EqualTo("A"));
            Assert.That(BuiltInAudioClips.NameFor(Clip("a", "bgm", "a.wav"), "ja"), Is.EqualTo("a"));
        }

        [Test]
        public void TheShippedList_NamesEveryFile_InBothLanguages()
        {
            string folder = Path.Combine(UnityEngine.Application.streamingAssetsPath, BuiltInAudioClips.Folder);
            BuiltInAudioManifest manifest = new ConfigFileStore<BuiltInAudioManifest>(folder, BuiltInAudioClips.ManifestFile, BuiltInAudioManifest.SchemaVersion, () => new BuiltInAudioManifest(), new StepClock()).Load().Value;

            Assert.That(manifest.Clips, Is.Not.Empty, "tools/audio/build_builtin_audio.py writes the list.");
            Assert.That(BuiltInAudioClips.Missing(manifest.Clips, Array.Empty<string>()), Has.Count.EqualTo(manifest.Clips.Count), "Every entry is well formed.");
            Assert.That(manifest.Clips.Select(clip => clip.Id).Distinct().Count(), Is.EqualTo(manifest.Clips.Count), "IDs are unique.");
            foreach (BuiltInAudioClip clip in manifest.Clips)
            {
                Assert.That(File.Exists(Path.Combine(folder, clip.File)), Is.True, clip.File);
                Assert.That(clip.Names.ContainsKey("ja") && clip.Names.ContainsKey("en"), Is.True, clip.Id);
                Assert.That(clip.Names.Values.All(name => AudioClipLibrary.CleanName(name) == name), Is.True, $"{clip.Id}: a name the library accepts as it is.");
            }
        }

        private sealed class StepClock : ISystemClock
        {
            private static DateTimeOffset s_now = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

            public DateTimeOffset UtcNow
            {
                get
                {
                    // Shared and stepping, so registrations from two starts still list in the order they were added.
                    s_now = s_now.AddSeconds(1);
                    return s_now;
                }
            }
        }
    }
}
