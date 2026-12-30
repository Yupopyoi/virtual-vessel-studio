using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage.Tests
{
    /// <summary>The rules of the transitions between scenes (Stage detailed design 7.8).</summary>
    public sealed class TransitionRulesTests
    {
        private static readonly string s_id = TransitionRules.NewId(new Guid("11111111222233334444555555555555"));

        [Test]
        public void ASceneComesWithItsOwn_ThenTheUsualOne_ThenTheFade()
        {
            var registered = new[] { s_id };
            Assert.That(TransitionRules.ChoiceOf(null, null, registered), Is.EqualTo(TransitionRules.Fade), "Never chosen.");
            Assert.That(TransitionRules.ChoiceOf(null, s_id, registered), Is.EqualTo(s_id));
            Assert.That(TransitionRules.ChoiceOf(TransitionRules.None, s_id, registered), Is.EqualTo(TransitionRules.None));
            Assert.That(TransitionRules.ChoiceOf(s_id, TransitionRules.None, Array.Empty<string>()), Is.EqualTo(TransitionRules.None), "Its own is deleted.");
            Assert.That(TransitionRules.ChoiceOf(null, s_id, Array.Empty<string>()), Is.EqualTo(TransitionRules.Fade), "The usual one is deleted.");
        }

        [Test]
        public void OnlyItsOwnIds_AreIds()
        {
            Assert.That(TransitionRules.IsId(s_id), Is.True);
            Assert.That(new[] { null, "fade", "transition-", "transition-..", "saved-11111111222233334444555555555555" }.Any(TransitionRules.IsId), Is.False);
        }

        [TestCase("a.PNG", TransitionKind.Picture)]
        [TestCase("a.webm", TransitionKind.Video)]
        [TestCase("a.mp4", TransitionKind.Video)]
        [TestCase("a.mov", TransitionKind.None)]
        [TestCase(null, TransitionKind.None)]
        public void AFile_IsWhatItsExtensionSays(string path, TransitionKind kind)
        {
            Assert.That(TransitionRules.KindOf(path), Is.EqualTo(kind));
        }

        [Test]
        public void TheFade_StartsFromTheSceneBefore_AndEndsClear()
        {
            TransitionMoment start = TransitionRules.FadeAt(0);
            Assert.That((start.Opacity, start.Swapped, start.Done), Is.EqualTo((1f, true, false)));
            Assert.That(TransitionRules.FadeAt(TransitionRules.FadeSeconds / 2).Opacity, Is.EqualTo(0.5f).Within(0.001f));
            TransitionMoment end = TransitionRules.FadeAt(TransitionRules.FadeSeconds);
            Assert.That((end.Opacity, end.Done), Is.EqualTo((0f, true)));
        }

        [TestCase(1.5)]
        [TestCase(0.5)]
        public void APicture_ChangesTheScenes_OnlyWhileItIsFullyThere(double seconds)
        {
            bool swapped = false;
            for (double time = 0; time < seconds; time += 0.01)
            {
                TransitionMoment moment = TransitionRules.PictureAt(time, seconds);
                Assert.That(moment.Done, Is.False);
                if (moment.Swapped && !swapped)
                {
                    swapped = true;
                    Assert.That(moment.Opacity, Is.EqualTo(1f).Within(0.001f));
                }
            }

            Assert.That(swapped, Is.True);
            Assert.That(TransitionRules.PictureAt(0, seconds).Opacity, Is.Zero);
            Assert.That(TransitionRules.PictureAt(seconds, seconds).Done, Is.True);
        }

        [Test]
        public void AVideo_GoesByItsOwnTime_AndByTheClockWhenItStalls()
        {
            TransitionMoment At(double time, double clock, bool ended = false) => TransitionRules.VideoAt(time, clock, ended, 2, 1);
            Assert.That(At(0.9, 1.5).Swapped, Is.False, "A little behind.");
            Assert.That(At(1.0, 1.0).Swapped, Is.True);
            Assert.That(At(0, 1 + TransitionRules.VideoLateSeconds).Swapped, Is.True, "It never started.");
            Assert.That(At(0, 2 + TransitionRules.VideoLateSeconds).Done, Is.True, "The stream is not left covered.");
            Assert.That((At(0.1, 0.1, ended: true).Swapped, At(0.1, 0.1, ended: true).Done), Is.EqualTo((true, true)), "It failed.");
        }

        [Test]
        public void APictureOfAnotherShape_CoversTheScreen_CutEvenly()
        {
            Assert.That(TransitionRules.CoveringCrop(16.0 / 9, 16.0 / 9), Is.EqualTo(NormalizedRect.Full));
            NormalizedRect wide = TransitionRules.CoveringCrop(4, 2);
            Assert.That((wide.X, wide.Y, wide.Width, wide.Height), Is.EqualTo((0.25, 0.0, 0.5, 1.0)));
            NormalizedRect tall = TransitionRules.CoveringCrop(1, 2);
            Assert.That((tall.X, tall.Y, tall.Width, tall.Height), Is.EqualTo((0.0, 0.25, 1.0, 0.5)));
            Assert.That(TransitionRules.CoveringCrop(0, 2), Is.EqualTo(NormalizedRect.Full));
        }

        [Test]
        public void ARegistration_ComesBackFromItsFile_WithinItsLimits()
        {
            var item = new SavedTransition(s_id, TransitionKind.Video, "Swoosh", "file.webm", 2.5, 1.25, -6f, true, new DateTimeOffset(2026, 12, 31, 1, 2, 3, TimeSpan.Zero));
            SavedTransition back = TransitionRules.ToSaved(s_id, TransitionRules.ToSettings(item));
            Assert.That((back.Kind, back.Name, back.File, back.Seconds, back.SwapAt, back.GainDb, back.HasSound, back.AddedAt), Is.EqualTo((item.Kind, item.Name, item.File, item.Seconds, item.SwapAt, item.GainDb, item.HasSound, item.AddedAt)));

            SavedTransition changed = TransitionRules.Normalized(item.With(name: new string('a', 80), seconds: 2.5, swapAt: 9, gainDb: 90f));
            Assert.That((changed.Name.Length, changed.SwapAt, changed.GainDb), Is.EqualTo((TransitionRules.MaxNameLength, 2.5, TransitionRules.MaxGainDb)));
        }

        [Test]
        public void AFileThatIsNotOurs_IsNotUsed()
        {
            TransitionSettings Settings(string kind, string file, double? seconds) => new TransitionSettings { Kind = kind, File = file, Seconds = seconds };
            Assert.That(TransitionRules.ToSaved(s_id, Settings("picture", "file.png", null)).Seconds, Is.EqualTo(TransitionRules.MinPictureSeconds));
            Assert.That(TransitionRules.ToSaved(s_id, Settings("picture", "../../other/file.png", 1)), Is.Null, "Another folder.");
            Assert.That(TransitionRules.ToSaved(s_id, Settings("picture", "file.webm", 1)), Is.Null);
            Assert.That(TransitionRules.ToSaved(s_id, Settings("video", "file.webm", null)), Is.Null);
            Assert.That(TransitionRules.ToSaved(s_id, Settings("video", "file.webm", 31)), Is.Null);
            Assert.That(TransitionRules.ToSaved(s_id, Settings("later", "file.webm", 1)), Is.Null);
            Assert.That(TransitionRules.ToSaved(s_id, null), Is.Null);
        }

        [Test]
        public void ASound_RisesAtTheStart_AndFallsAtTheEnd()
        {
            const int Rate = 1000;
            float[] samples = Enumerable.Repeat(0.5f, 2 * 3 * Rate).ToArray();
            float[] faded = TransitionSound.Faded(samples, samples.Length, 2, Rate, 2.0);
            Assert.That(faded.Length, Is.EqualTo(2 * 2 * Rate), "Cut to the video's length.");
            Assert.That((faded[0], faded[1], faded[faded.Length - 1]), Is.EqualTo((0f, 0f, 0f)));

            // A quarter of the two seconds each.
            float[] left = faded.Where((_, i) => i % 2 == 0).ToArray();
            for (int i = 1; i < left.Length; i++)
            {
                Assert.That(left[i], i < 500 ? Is.GreaterThan(left[i - 1]) : i > 1500 ? Is.LessThan(left[i - 1]) : Is.EqualTo(0.5f).Within(0.0001f), $"At {i} ms.");
            }

            Assert.That(TransitionSound.Faded(samples, samples.Length, 2, Rate, 30).Length, Is.EqualTo(samples.Length), "Shorter than its video.");
        }

        [Test]
        public void ASound_IsWrittenAsAWave()
        {
            byte[] wave = TransitionSound.ToWave(new[] { 0f, 1f, -1f, 2f }, 2, 48000);
            Assert.That(wave.Length, Is.EqualTo(44 + 8));
            Assert.That(System.Text.Encoding.ASCII.GetString(wave, 0, 4) + System.Text.Encoding.ASCII.GetString(wave, 8, 8), Is.EqualTo("RIFFWAVEfmt "));
            Assert.That((BitConverter.ToInt16(wave, 22), BitConverter.ToInt32(wave, 24), BitConverter.ToInt32(wave, 40)), Is.EqualTo(((short)2, 48000, 8)));
            Assert.That(new[] { 44, 46, 48, 50 }.Select(at => BitConverter.ToInt16(wave, at)), Is.EqualTo(new short[] { 0, 32767, -32767, 32767 }), "Never wrapped around.");
        }
    }

    /// <summary>Playing one transition at a time (Stage detailed design 7.8).</summary>
    public sealed class TransitionPlayerTests
    {
        private FakeScreen _screen;
        private TransitionPlayer _player;
        private List<string> _swaps;

        [SetUp]
        public void SetUp()
        {
            _screen = new FakeScreen();
            _player = new TransitionPlayer(_screen);
            _swaps = new List<string>();
        }

        [Test]
        public void AFade_ChangesTheScenesAtOnce_AndALongFrameDoesNotUseItUp()
        {
            _player.Begin(new TransitionShow(TransitionKind.Fade, new FakeMedia(), TransitionRules.FadeSeconds, 0), () => _swaps.Add("a"));
            Assert.That(_swaps, Is.EqualTo(new[] { "a" }));
            Assert.That(_screen.Opacity, Is.EqualTo(1f), "Covered as the scenes change.");
            _player.Tick(3);
            Assert.That((_player.Running, _screen.Opacity > 0.8f), Is.EqualTo((true, true)));
            for (int i = 0; i < 5; i++)
            {
                _player.Tick(0.1);
            }

            Assert.That((_player.Running, _screen.Opacity), Is.EqualTo((false, (float?)null)));
            Assert.That(_swaps.Count, Is.EqualTo(1));
        }

        [Test]
        public void AVideo_ChangesTheScenes_AtItsTime_ToTheOneAskedForLast()
        {
            var video = new FakeMedia();
            _player.Begin(new TransitionShow(TransitionKind.Video, video, 2, 1), () => _swaps.Add("a"));
            Assert.That((_swaps.Count, _player.Covering), Is.EqualTo((0, true)));
            _player.Replace(() => _swaps.Add("b"));
            video.Time = 1.01;
            _player.Tick(1);
            Assert.That(_swaps, Is.EqualTo(new[] { "b" }));
            Assert.That(_player.Covering, Is.False);
            video.Ended = true;
            _player.Tick(0.1);
            Assert.That((_player.Running, video.Starts, video.Stops), Is.EqualTo((false, 1, 1)));
        }

        [Test]
        public void ANewOne_EndsTheOneBefore_WithItsSceneThere()
        {
            var before = new FakeMedia();
            _player.Begin(new TransitionShow(TransitionKind.Video, before, 2, 1), () => _swaps.Add("a"));
            var after = new FakeMedia { OnStart = () => Assert.That(before.Stops, Is.Zero, "A fade starts from how the stream looks.") };
            _player.Begin(new TransitionShow(TransitionKind.Fade, after, TransitionRules.FadeSeconds, 0), () => _swaps.Add("b"));
            Assert.That(_swaps, Is.EqualTo(new[] { "a", "b" }));
            Assert.That(before.Stops, Is.EqualTo(1));

            var again = new TransitionShow(TransitionKind.Fade, after, TransitionRules.FadeSeconds, 0);
            after.OnStart = null;
            _player.Begin(again, null);
            Assert.That(after.Stops, Is.Zero, "The same one started again is not stopped.");
        }

        [Test]
        public void Finishing_BringsTheScene_AndUncoversTheStream()
        {
            _player.Begin(new TransitionShow(TransitionKind.Picture, new FakeMedia(), 1.5, 0), () => _swaps.Add("a"));
            Assert.That(_swaps, Is.Empty);
            _player.Finish();
            _player.Finish();
            Assert.That(_swaps, Is.EqualTo(new[] { "a" }));
            Assert.That(_screen.Opacity, Is.Null);
        }

        private sealed class FakeMedia : ITransitionMedia
        {
            public Action OnStart { get; set; }

            public int Starts { get; private set; }

            public int Stops { get; private set; }

            public Texture Texture => null;

            public bool Solid => false;

            public double Time { get; set; }

            public bool Ended { get; set; }

            public void Start()
            {
                Starts++;
                OnStart?.Invoke();
            }

            public void Stop()
            {
                Stops++;
            }
        }

        private sealed class FakeScreen : ITransitionScreen
        {
            public float? Opacity { get; private set; }

            public void Show(Texture texture, float opacity, bool solid)
            {
                Opacity = opacity;
            }

            public void Hide()
            {
                Opacity = null;
            }
        }
    }
}
