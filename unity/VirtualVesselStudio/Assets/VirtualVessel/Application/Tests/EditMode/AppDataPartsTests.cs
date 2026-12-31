using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Application.Startup;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Storage;

namespace VirtualVessel.Application.Tests
{
    /// <summary>What each part of a reset deletes (UI setup.md 19; project data detailed design 6.1).</summary>
    public sealed class AppDataPartsTests
    {
        private string _temp;
        private string _data;
        private string _config;
        private string _builtIn;

        [SetUp]
        public void SetUp()
        {
            _temp = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _data = Path.Combine(_temp, "Data");
            _config = Path.Combine(_temp, "Config");
            _builtIn = Path.Combine(_temp, "BuiltIn");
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
        public void Bgm_IsItsFolder_AndTheBuiltInBgmComesBack_ButNotTheSoundEffectsTheUserDeleted()
        {
            Write(Path.Combine(_builtIn, BuiltInAudioClips.ManifestFile), "{ \"schemaVersion\": 1, \"clips\": [ { \"id\": \"bgm-a\", \"kind\": \"bgm\", \"file\": \"a.wav\" }, { \"id\": \"se-b\", \"kind\": \"soundEffect\", \"file\": \"b.wav\" } ] }");
            string audio = Path.Combine(_data, "Audio");
            Write(Path.Combine(audio, BuiltInAudioClips.StateFile), "{ \"schemaVersion\": 1, \"added\": [ \"bgm-a\", \"se-b\" ] }");
            AppDataPart bgm = Part(AppDataPartIds.Bgm);

            Assert.That(bgm.Paths(Locations()), Is.EqualTo(new[] { AudioClipLibrary.FolderOf(audio, AudioClipKind.Bgm) }));
            Assert.That(bgm.After(Locations()), Is.True);

            string state = File.ReadAllText(Path.Combine(audio, BuiltInAudioClips.StateFile));
            Assert.That(state, Does.Not.Contain("bgm-a"), "Added again at the next start.");
            Assert.That(state, Does.Contain("se-b"), "Still deleted if the user deleted it.");
        }

        [Test]
        public void EveryPart_HasAnId_TheScreenKnows()
        {
            var ids = AppDataParts.Create(_builtIn, new UtcSystemClock(), null).Select(part => part.Id).ToList();

            Assert.That(ids, Is.EqualTo(new[]
            {
                AppDataPartIds.Avatars, AppDataPartIds.Motions, AppDataPartIds.Bgm, AppDataPartIds.SoundEffects, AppDataPartIds.Voices,
                AppDataPartIds.VoiceLabRecords, AppDataPartIds.Settings, AppDataPartIds.StreamKeys, AppDataPartIds.Cache, AppDataPartIds.Logs,
            }));
            Assert.That(Part(AppDataPartIds.StreamKeys).After(Locations()), Is.True, "Without a store, as in tests, nothing to remove.");
        }

        private AppDataPart Part(string id)
        {
            return AppDataParts.Create(_builtIn, new UtcSystemClock(), null).Single(part => part.Id == id);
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
