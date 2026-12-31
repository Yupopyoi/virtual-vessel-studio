using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Capture;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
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
            _stage = new StageService(new NoSources(), _video, _loop, StageService.CreateStore(_directory, _clock), monotonic, null, parts: new StreamPartInputs(_clock, () => _live, Path.Combine(_directory, "StreamParts")));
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
        public IEnumerator ShowingAPart_MakesItsPanelOnlyInTheFrameLoop()
        {
            // Scenes are switched from buttons: a panel made while the panels update left the window black for a frame.
            yield return Frames(2);
            int before = PartPanels();
            _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock));
            Assert.That(PartPanels(), Is.EqualTo(before));

            yield return Frames(1);
            Assert.That(PartPanels(), Is.EqualTo(before + 1));
        }

        private static int PartPanels()
        {
            return Resources.FindObjectsOfTypeAll<UnityEngine.UIElements.PanelSettings>().Count(panel => panel.name.StartsWith("StreamPart ", StringComparison.Ordinal));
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
        public IEnumerator TheTimeAndTheDate_AreAboveEachOther_InEitherOrder()
        {
            // The accent color stands for the date's line: LIVE is on it.
            _live = new StreamLiveState(true, TimeSpan.FromSeconds(5));
            StreamPart clock = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock, "builtin-clock-time-above-dark")).Value;
            var place = new NormalizedRect(0.1, 0.1, 0.5, 0.5333);
            yield return Place(clock, place);
            Color32[] pixels = Read();
            Assert.That(Rows(pixels, Red).Min(), Is.GreaterThan(place.Y + (place.Height / 2)), "The date at the bottom.");
            double time = Rows(pixels, White).Average();
            Assert.That(time, Is.LessThan(Rows(pixels, Red).Average()));
            Assert.That(Rows(pixels, Red).Max(), Is.LessThan(place.Y + (place.Height * 0.97)), "Inside the box.");

            _stage.Parts.Update(clock.WithDesign("builtin-clock-date-above-dark"));
            yield return Frames(4);
            pixels = Read();
            Assert.That(Rows(pixels, Red).Max(), Is.LessThan(place.Y + (place.Height / 2)), "The date at the top.");
            Assert.That(Rows(pixels, White).Average(), Is.GreaterThan(time));
        }

        private static double[] Rows(Color32[] pixels, Func<Color32, bool> which)
        {
            return Enumerable.Range(0, pixels.Length).Where(i => which(pixels[i])).Select(i => At(i).Y).ToArray();
        }

        [UnityTest]
        public IEnumerator APart_IsDrawnAgain_OnlyWhenItLooksDifferent()
        {
            StreamPart clock = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Value;
            yield return Frames(4);
            StreamPartScreen screen = Screen(clock);
            Assert.That(Renderer(clock).Drawings, Is.EqualTo(1));

            _clock.UtcNow += TimeSpan.FromSeconds(1);
            yield return Frames(4);
            Assert.That(Renderer(clock).Drawings, Is.EqualTo(1), "It has no seconds.");

            _clock.UtcNow += TimeSpan.FromMinutes(1);
            yield return Frames(4);
            Assert.That(Renderer(clock).Drawings, Is.EqualTo(2));

            screen.CommitLayoutAsync(screen.Layout.Value.WithHidden(true), CancellationToken.None).Wait();
            _clock.UtcNow += TimeSpan.FromMinutes(1);
            yield return Frames(4);
            Assert.That(Renderer(clock).Drawings, Is.EqualTo(2), "Hidden.");
            Assert.That(screen.QuadShown, Is.False);

            screen.CommitLayoutAsync(screen.Layout.Value.WithHidden(false), CancellationToken.None).Wait();
            yield return Frames(4);
            Assert.That(Renderer(clock).Drawings, Is.EqualTo(3), "Shown again, at once with the time now.");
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
        public IEnumerator AFlowingTelop_KeepsItsSize_AndMovesLeft()
        {
            StreamPart telop = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "\u3000\u3000I" + new string(' ', 400) + "I").WithTextMode(PartTextMode.Flow).WithFlowSpeed(StreamPartRules.MinFlowSpeed)).Value;
            yield return Place(telop, new NormalizedRect(0, 0, 1, 0.1778));
            PartRenderer renderer = Renderer(telop);
            int drawings = renderer.Drawings;
            double first = LeftmostWhite(Read());
            Assert.That(first, Is.LessThan(0.2), "It starts with its beginning in view.");
            renderer.Flow(20);
            yield return Frames(2);
            Color32[] moved = Read();
            Assert.That(LeftmostWhite(moved), Is.LessThan(first - 0.005), "Moved to the left.");

            // Far enough for the first letter to be gone, and then for the text to come again.
            renderer.Flow(200);
            yield return Frames(2);
            Assert.That(Count(Read(), White), Is.Zero, "Cut off at the edge of its room, not over the line.");
            Assert.That(renderer.Drawings, Is.EqualTo(drawings), "Only moved.");

            _stage.Parts.Update(telop.WithText(string.Concat(Enumerable.Repeat("あ", 90))));
            yield return Frames(4);
            Color32[] pixels = Read();
            double[] rows = Enumerable.Range(0, pixels.Length).Where(i => White(pixels[i])).Select(i => At(i).Y).ToArray();
            Assert.That(rows.Max() - rows.Min(), Is.LessThan(0.09), "One line.");
            for (int i = 0; i < 12; i++)
            {
                renderer.Flow(500);
                yield return Frames(1);
                Assert.That(Count(Read(), White), Is.GreaterThan(300), "A long text leaves no empty moment.");
            }
        }

        private static double LeftmostWhite(Color32[] pixels)
        {
            return Enumerable.Range(0, pixels.Length).Where(i => White(pixels[i])).Select(i => At(i).X).DefaultIfEmpty(1).Min();
        }

        [UnityTest]
        public IEnumerator AWiderTelop_KeepsItsTextSize_AlsoWhileDragged()
        {
            StreamPart telop = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "ABC")).Value;
            StreamPartScreen screen = Screen(telop);
            Assert.That(screen.KeepsShape, Is.False);
            var narrow = new NormalizedRect(0, 0, 0.4, 0.1778);
            yield return Place(telop, narrow);
            int white = Count(Read(), White);
            double left = LeftmostWhite(Read());

            screen.PreviewLayout(FrameLayout.Create(new NormalizedRect(0, 0, 0.9, 0.1778)));
            yield return Frames(6);
            Color32[] dragged = Read();
            Assert.That(screen.Video.width, Is.EqualTo(864), "Drawn again before the drag ends.");
            Assert.That(Count(dragged, White), Is.EqualTo(white).Within(white / 20));
            Assert.That(LeftmostWhite(dragged), Is.EqualTo(left).Within(0.003));

            screen.PreviewLayout(screen.Layout.Value);
            yield return Frames(6);
            Assert.That(screen.Video.width, Is.EqualTo(384), "An edit given up goes back.");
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

        [UnityTest]
        public IEnumerator TheUsersColors_ReplaceTheDesigns_AndAClearBackgroundLeavesTheText()
        {
            yield return Frames(4);
            Color32[] before = Read();
            _live = new StreamLiveState(true, TimeSpan.FromSeconds(5));
            StreamPart clock = _stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock).WithColors(new PartColors("#00FF00", 100, "#0000FF", "#FFFF00"))).Value;
            yield return Place(clock, new NormalizedRect(0.1, 0.1, 0.4, 0.2667));
            Color32[] colored = Read();
            Assert.That(Count(colored, c => c.g > 215 && c.r < 60 && c.b < 60), Is.GreaterThan(5000), "The background.");
            Assert.That(Count(colored, c => c.b > 190 && c.r < 60 && c.g < 80), Is.GreaterThan(200), "The text.");
            Assert.That(Count(colored, c => c.r > 215 && c.g > 215 && c.b < 60), Is.GreaterThan(100), "The LIVE sign.");

            _live = default;
            _stage.Parts.Update(clock.WithColors(new PartColors(backgroundOpacity: 0, text: "#0000FF")));
            yield return Frames(5);
            Color32[] clear = Read();
            int changed = Enumerable.Range(0, clear.Length).Count(i => Math.Abs(clear[i].r - before[i].r) + Math.Abs(clear[i].g - before[i].g) + Math.Abs(clear[i].b - before[i].b) > 6);
            Assert.That(changed, Is.InRange(200, (int)(Width * Height * 0.4 * 0.2667 * 0.4)), "Only the text and the line.");
        }

        [UnityTest]
        public IEnumerator APicture_ShowsWithItsOpacity_AndNoTraceOfItsClearPixelsColor()
        {
            // Left half opaque red, right half clear but white underneath, as pictures from drawing tools often are.
            string file = Path.Combine(_directory, "frame.png");
            Directory.CreateDirectory(_directory);
            var source = new Texture2D(64, 32, TextureFormat.RGBA32, false);
            source.SetPixels32(Enumerable.Range(0, 64 * 32).Select(i => i % 64 < 32 ? new Color32(220, 20, 40, 255) : new Color32(255, 255, 255, 0)).ToArray());
            File.WriteAllBytes(file, source.EncodeToPNG());
            UnityEngine.Object.Destroy(source);
            yield return Frames(4);
            Color32[] before = Read();

            Task<CrudResult<StreamPart>> adding = _stage.Parts.AddPictureAsync(file);
            yield return new WaitUntil(() => adding.IsCompleted);
            Assert.That(adding.Result.Ok, Is.True, adding.Result.ToString());
            yield return Place(adding.Result.Value, new NormalizedRect(0.25, 0.25, 0.5, 0.5));
            Color32[] after = Read();
            for (int i = 0; i < after.Length; i++)
            {
                (double x, double y) = At(i);
                bool rows = y > 0.26 && y < 0.74;
                if (rows && x > 0.26 && x < 0.48)
                {
                    Assert.That(Math.Abs(after[i].r - 220) + Math.Abs(after[i].g - 20) + Math.Abs(after[i].b - 40), Is.LessThan(12), $"The picture's color at {x}, {y}: {after[i]}");
                }
                else if (rows && x > 0.52 && x < 0.74)
                {
                    Assert.That(Math.Abs(after[i].r - before[i].r) + Math.Abs(after[i].g - before[i].g) + Math.Abs(after[i].b - before[i].b), Is.LessThan(6), $"Clear at {x}, {y}.");
                }
            }

            Assert.That(Count(after, White), Is.LessThanOrEqualTo(Count(before, White)), "No white edge.");
        }

        private PartRenderer Renderer(StreamPart part) => ((DesignLook)Screen(part).Look).Renderer;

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
