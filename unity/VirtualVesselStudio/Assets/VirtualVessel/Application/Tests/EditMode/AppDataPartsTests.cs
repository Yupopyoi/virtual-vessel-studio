using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Application.Startup;
using VirtualVessel.Audio.Clips;
using VirtualVessel.ProjectData.Storage;

namespace VirtualVessel.Application.Tests
{
    /// <summary>What each part of a reset deletes (UI setup.md 19; project data detailed design 6.1).</summary>
    public sealed class AppDataPartsTests
    {
        private string _temp;
        private string _data;
        private string _config;

        [SetUp]
        public void SetUp()
        {
            _temp = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _data = Path.Combine(_temp, "Data");
            _config = Path.Combine(_temp, "Config");
            Directory.CreateDirectory(_temp);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_temp))
            {
                Directory.Delete(_temp, recursive: true);
            }
        }

        [Test]
        public void Voices_AreOnlyTheRegisteredOnes()
        {
            Write(Path.Combine(_data, "VoiceModels", "voice-20261107-1", "model.json"));
            Write(Path.Combine(_data, "VoiceModels", "Shared", "1", "contentvec.sentis"));
            Write(Path.Combine(_data, "VoiceModels", "Prototype", "voice.sentis"));

            var paths = PathsOf(AppDataPartIds.Voices);

            Assert.That(paths, Is.EqualTo(new[] { Path.Combine(_data, "VoiceModels", "voice-20261107-1") }), "Not the shared models Voice Lab placed, nor the prototype's.");
        }

        [Test]
        public void Settings_AreConfigButWhatIsKept_AndTheProfilesAndProjects_NotWhereTheDataIs()
        {
            Write(Path.Combine(_config, "ui-settings.json"));
            Write(Path.Combine(_config, "voice-activation.json"));

            var paths = PathsOf(AppDataPartIds.Settings, "voice-activation.json");

            Assert.That(paths, Is.EquivalentTo(new[] { Path.Combine(_config, "ui-settings.json"), Path.Combine(_data, "Profiles"), Path.Combine(_data, "Projects") }));
            Assert.That(paths.Any(path => path.EndsWith("bootstrap.json", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void BgmAndSoundEffects_AreTheirFolders_AndTheSamplesRecordStays()
        {
            string audio = Path.Combine(_data, "Audio");

            Assert.That(PathsOf(AppDataPartIds.Bgm), Is.EqualTo(new[] { AudioClipLibrary.FolderOf(audio, AudioClipKind.Bgm) }));
            Assert.That(PathsOf(AppDataPartIds.SoundEffects), Is.EqualTo(new[] { AudioClipLibrary.FolderOf(audio, AudioClipKind.SoundEffect) }));
            Assert.That(PathsOf(AppDataPartIds.Bgm).Concat(PathsOf(AppDataPartIds.SoundEffects)).Any(path => path.EndsWith(BuiltInAudioClips.StateFile, StringComparison.Ordinal)), Is.False,
                "Its registrations are gone, so the samples count as missing and can be added again.");
        }

        [Test]
        public void RegisteredStreamPartsAndTransitions_AreOutsideTheProjects_SoTheyAreAPartOfTheirOwn()
        {
            Assert.That(PathsOf(AppDataPartIds.StreamParts), Is.EqualTo(new[] { Path.Combine(_data, "StreamParts"), Path.Combine(_data, "Transitions") }));
        }

        [Test]
        public void EveryPart_HasAnId_TheScreenKnows()
        {
            var ids = AppDataParts.Create(null).Select(part => part.Id).ToList();

            Assert.That(ids, Is.EqualTo(new[]
            {
                AppDataPartIds.Avatars, AppDataPartIds.Motions, AppDataPartIds.Bgm, AppDataPartIds.SoundEffects, AppDataPartIds.StreamParts, AppDataPartIds.Voices,
                AppDataPartIds.VoiceLabRecords, AppDataPartIds.Settings, AppDataPartIds.StreamKeys, AppDataPartIds.Cache, AppDataPartIds.Logs,
            }));
            Assert.That(Part(AppDataPartIds.StreamKeys).After(Locations()), Is.True, "Without a store, as in tests, nothing to remove.");
        }

        private AppDataPart Part(string id)
        {
            return AppDataParts.Create(null).Single(part => part.Id == id);
        }

        private string[] PathsOf(string id, params string[] keep)
        {
            return Part(id).Paths(Locations(keep)).ToArray();
        }

        private AppDataLocations Locations(params string[] keep)
        {
            return new AppDataLocations(_temp, _config, _data, keep);
        }

        private static void Write(string path, string text = "x")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }
    }
}
