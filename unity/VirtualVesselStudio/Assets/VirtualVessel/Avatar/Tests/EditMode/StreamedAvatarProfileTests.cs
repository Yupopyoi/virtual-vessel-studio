using System;
using System.IO;
using NUnit.Framework;
using VirtualVessel.Core.Time;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Saving the profile of the avatar on the stream (avatar detailed design 6.2).</summary>
    public sealed class StreamedAvatarProfileTests
    {
        private static readonly string s_a = new string('a', 32);
        private static readonly string s_b = new string('b', 32);

        private string _root;
        private AvatarStore _store;
        private SteppedClock _clock;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vv-streamed-profile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _store = new AvatarStore(_root, new UtcSystemClock());
            _clock = new SteppedClock();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }

        [Test]
        public void LoadingTheSameAvatarAgain_KeepsItsWaitingChange_AndWritesItOnce()
        {
            var profile = new StreamedAvatarProfile(_store, _clock, null, null);
            profile.Open(s_a, new AvatarProfile { AvatarId = s_a }, null);
            profile.Save(Named(s_a, "Dress"), null);

            // Putting an outfit on loads the avatar again; nothing is written yet, as the change still waits.
            profile.Open(s_a, profile.Profile, null);
            Assert.That(File.Exists(ProfileFile(s_a)), Is.False, "No second saver writes the same file.");

            _clock.Advance(StreamedAvatarProfile.SaveDelay.TotalSeconds + 0.1);
            profile.Tick();
            profile.FlushAsync().Wait();
            Assert.That(Read(s_a).DisplayName, Is.EqualTo("Dress"));
        }

        [Test]
        public void Flushing_WaitsForTheWriteOfAnAvatarThatLeftTheStream()
        {
            var profile = new StreamedAvatarProfile(_store, _clock, null, null);
            profile.Open(s_a, new AvatarProfile { AvatarId = s_a }, null);
            profile.Save(Named(s_a, "First"), null);

            profile.Open(s_b, new AvatarProfile { AvatarId = s_b }, null);
            profile.FlushAsync().Wait();

            Assert.That(Read(s_a).DisplayName, Is.EqualTo("First"), "Written when it left the stream, and waited for.");
        }

        [Test]
        public void Forgetting_DropsTheWaitingChange()
        {
            var profile = new StreamedAvatarProfile(_store, _clock, null, null);
            profile.Open(s_a, new AvatarProfile { AvatarId = s_a }, null);
            profile.Save(Named(s_a, "Gone"), null);

            profile.Forget();
            profile.FlushAsync().Wait();

            Assert.That(File.Exists(ProfileFile(s_a)), Is.False, "The avatar's folder is about to go.");
            Assert.That(profile.Profile, Is.Null);
        }

        private static AvatarProfile Named(string avatarId, string name)
        {
            return new AvatarProfile { AvatarId = avatarId, DisplayName = name };
        }

        private string ProfileFile(string avatarId)
        {
            return _store.ProfileStoreOf(avatarId).FilePath;
        }

        private AvatarProfile Read(string avatarId)
        {
            return _store.ProfileStoreOf(avatarId).Load().Value;
        }

        private sealed class SteppedClock : IMonotonicClock
        {
            private long _now = 1_000_000;

            public long Frequency => 1_000_000;

            public long GetTimestamp()
            {
                return _now;
            }

            public TimeSpan GetElapsed(long startTimestamp, long endTimestamp)
            {
                return TimeSpan.FromTicks((endTimestamp - startTimestamp) * 10);
            }

            public void Advance(double seconds)
            {
                _now += (long)(seconds * Frequency);
            }
        }
    }
}
