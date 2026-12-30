using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Capture;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.Video;

namespace VirtualVessel.Stage.Tests
{
    /// <summary>The parts reach the stream video as their designs say (stream parts detailed design 5, 10).</summary>
    public sealed class StreamPartRenderingTests
    {
        private const int Width = 960;
        private const int Height = 540;

        private string _directory;
        private GameObject _cameraObject;
        private VideoService _video;
        private StageService _stage;
        private FrameLoop _loop;
        private TestClock _clock;
        private StreamLiveState _live;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _cameraObject = new GameObject("TestMainCamera");
            _loop = new FrameLoop();
            _clock = new TestClock();
            _live = default;
            var monotonic = new StopwatchMonotonicClock();
            _video = new VideoService(new VideoSettings { Width = Width, Height = Height, BackgroundColor = Color.black }, _cameraObject.AddComponent<Camera>(), _loop, monotonic, null, null);
            _video.InitializeAsync(CancellationToken.None).Wait();
            _stage = new StageService(new NoSources(), _video, _loop, StageService.CreateStore(_directory, _clock), monotonic, null, parts: new StreamPartInputs(_clock, () => _live));
            _stage.InitializeAsync(CancellationToken.None).Wait();
        }

        [TearDown]
        public void TearDown()
        {
            _stage.Dispose();
            _video.Dispose();
            UnityEngine.Object.Destroy(_cameraObject);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator APart_IsDrawnInItsPlace_AndTheRestShowsThrough()
        {
            yield return Frames(4);
            Color32[] before = Read();
            StreamPart telop = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "配信テスト ABC")).Value;
            yield return Place(telop, new NormalizedRect(0.25, 0.5, 0.5, 0.0889));

            Color32[] after = Read();
            int inside = 0;
            int outside = 0;
            for (int i = 0; i < after.Length; i++)
            {
                (double x, double y) = At(i);
                bool changed = Math.Abs(after[i].r - before[i].r) + Math.Abs(after[i].g - before[i].g) + Math.Abs(after[i].b - before[i].b) > 6;
                bool within = x > 0.249 && x < 0.751 && y > 0.499 && y < 0.5899;
                inside += changed && within ? 1 : 0;
                outside += changed && !within ? 1 : 0;
            }

            Assert.That(outside, Is.Zero, "Nothing around it changes.");
            Assert.That(inside, Is.GreaterThan(Width * Height * 0.5 * 0.0889 * 0.8));
            Assert.That(Count(after, White), Is.GreaterThan(200), "The text.");

            // The corners of its rounded box are clear: the backdrop is as it was.
            int corner = ((int)((1 - 0.5) * Height) - 1) * Width + (int)(0.25 * Width);
            Assert.That(Math.Abs(after[corner].r - before[corner].r) + Math.Abs(after[corner].g - before[corner].g), Is.LessThan(12), "A clear corner.");
        }

        [UnityTest]
        public IEnumerator Live_ShowsOnlyWhileStreaming()
        {
            StreamPart clock = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Value;
            yield return Place(clock, new NormalizedRect(0.1, 0.1, 0.4, 0.2667));
            Assert.That(Count(Read(), Red), Is.Zero);

            _live = new StreamLiveState(true, TimeSpan.FromSeconds(5));
            yield return Frames(4);
            Assert.That(Count(Read(), Red), Is.GreaterThan(100));

            _live = default;
            yield return Frames(4);
            Assert.That(Count(Read(), Red), Is.Zero);
        }

        [UnityTest]
        public IEnumerator APart_IsDrawnAgain_OnlyWhenItLooksDifferent()
        {
            StreamPart clock = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Value;
            yield return Frames(4);
            StreamPartScreen screen = Screen(clock);
            Assert.That(screen.Renderer.Drawings, Is.EqualTo(1));

            _clock.UtcNow += TimeSpan.FromSeconds(1);
            yield return Frames(4);
            Assert.That(screen.Renderer.Drawings, Is.EqualTo(1), "It has no seconds.");

            _clock.UtcNow += TimeSpan.FromMinutes(1);
            yield return Frames(4);
            Assert.That(screen.Renderer.Drawings, Is.EqualTo(2));

            screen.CommitLayoutAsync(screen.Layout.Value.WithHidden(true), CancellationToken.None).Wait();
            _clock.UtcNow += TimeSpan.FromMinutes(1);
            yield return Frames(4);
            Assert.That(screen.Renderer.Drawings, Is.EqualTo(2), "Hidden.");
            Assert.That(screen.QuadShown, Is.False);

            screen.CommitLayoutAsync(screen.Layout.Value.WithHidden(false), CancellationToken.None).Wait();
            yield return Frames(4);
            Assert.That(screen.Renderer.Drawings, Is.EqualTo(3), "Shown again, at once with the time now.");
            Assert.That(screen.QuadShown, Is.True);
        }

        [UnityTest]
        public IEnumerator ALongTelop_GetsSmaller_ToFitItsBox()
        {
            StreamPart telop = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "あ")).Value;
            var place = new NormalizedRect(0, 0, 1, 0.1778);
            yield return Place(telop, place);
            int one = Count(Read(), White);

            // 90 characters at the design's size need about four lines; the box holds one and a half.
            _stage.Parts.Update(telop.WithText(string.Concat(Enumerable.Repeat("あ", 90))));
            yield return Frames(4);
            Color32[] pixels = Read();
            Assert.That(Count(pixels, White), Is.GreaterThan(one * 5), "Many characters are there, though smaller.");
            Assert.That(Enumerable.Range(0, pixels.Length).Where(i => White(pixels[i])).All(i => At(i).Y > 0.005 && At(i).Y < 0.173), Is.True, "Inside the box.");
        }

        [UnityTest]
        public IEnumerator TheEarlierDrawing_ShowsUntilTheNewSizeIsReady()
        {
            StreamPart telop = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "ABC")).Value;
            yield return Place(telop, new NormalizedRect(0, 0, 0.5, 0.0889));
            StreamPartScreen screen = Screen(telop);
            Texture before = screen.Video;
            Assert.That((before.width, before.height), Is.EqualTo((480, 48)));

            screen.CommitLayoutAsync(FrameLayout.Create(new NormalizedRect(0, 0, 1, 0.1778)), CancellationToken.None).Wait();
            for (int i = 0; i < 4; i++)
            {
                yield return Frames(1);
                Assert.That(Count(Read(), White), Is.GreaterThan(50), $"Frame {i}: never empty.");
            }

            Assert.That((screen.Video.width, screen.Video.height), Is.EqualTo((960, 96)));
        }

        private static bool White(Color32 c) => c.r > 215 && c.g > 215 && c.b > 215;

        private static bool Red(Color32 c) => c.r > 190 && c.g < 80 && c.b < 90;

        private static int Count(Color32[] pixels, Func<Color32, bool> which) => pixels.Count(which);

        // Pixels start at the bottom, placements at the top.
        private static (double X, double Y) At(int index) => (((index % Width) + 0.5) / Width, 1 - (((index / Width) + 0.5) / Height));

        private StreamPartScreen Screen(StreamPart part)
        {
            return (StreamPartScreen)_stage.Parts.Screens.Value.Single(screen => screen.Id == part.Id);
        }

        private IEnumerator Place(StreamPart part, NormalizedRect place)
        {
            Screen(part).CommitLayoutAsync(FrameLayout.Create(place), CancellationToken.None).Wait();
            return Frames(5);
        }

        private IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _loop.Tick(null);
                yield return null;
            }
        }

        private Color32[] Read()
        {
            return StageRenderingTests.ReadBack((RenderTexture)_video.Video.Value);
        }

        private sealed class NoSources : ICaptureSources
        {
            public IReadOnlyList<IVideoCaptureSource> Sources { get; } = Array.Empty<IVideoCaptureSource>();

            public IVideoCaptureSource Find(string id) => null;
        }

        private sealed class TestClock : ISystemClock
        {
            public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
