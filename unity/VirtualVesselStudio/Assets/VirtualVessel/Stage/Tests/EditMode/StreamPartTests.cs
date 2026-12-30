using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage.Tests
{
    /// <summary>What the parts' texts say (stream parts detailed design 3.2, 6).</summary>
    public sealed class PartContentTests
    {
        private static readonly DateTime s_thursday = new DateTime(2026, 12, 31, 9, 5, 7);

        [Test]
        public void TimeAndDate_FollowTheGivenTime()
        {
            PartValues values = PartContent.Values(new StreamPart("part-1", StreamPartKind.Clock), s_thursday, TimeSpan.Zero);
            Assert.That(PartContent.Fill("{time}:{seconds} {date} ({weekday})", values), Is.EqualTo("9:05:07 12/31 (木)"));
        }

        [Test]
        public void EveryWeekday_HasItsName()
        {
            string Days(PartWeekday weekday) => string.Join(" ", Enumerable.Range(0, 7).Select(day => PartContent.Values(new StreamPart(null, StreamPartKind.Clock, weekday: weekday), new DateTime(2026, 12, 27).AddDays(day), TimeSpan.Zero).Weekday));
            Assert.That(Days(PartWeekday.Japanese), Is.EqualTo("日 月 火 水 木 金 土"));
            Assert.That(Days(PartWeekday.English), Is.EqualTo("Sun Mon Tue Wed Thu Fri Sat"));
        }

        [TestCase(0, "0:00:00")]
        [TestCase(59.9, "0:00:59")]
        [TestCase(3600 + 62, "1:01:02")]
        [TestCase((30 * 3600) + 1, "30:00:01")]
        [TestCase(-5, "0:00:00")]
        public void Elapsed_IsHoursMinutesAndSeconds(double seconds, string expected)
        {
            Assert.That(PartContent.Elapsed(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));
        }

        [Test]
        public void WhatIsInserted_IsNotReadAgain()
        {
            var values = new PartValues("9:05", "07", "12/31", "木", "0:00:01", "{time} <b>{text}</b>");
            Assert.That(PartContent.Fill("[{text}]", values), Is.EqualTo("[{time} <b>{text}</b>]"));
        }

        [TestCase("{nobody} {time}", "{nobody} 9:05")]
        [TestCase("{{time}", "{9:05")]
        [TestCase("{time", "{time")]
        [TestCase("}{", "}{")]
        [TestCase("", "")]
        public void ANameNotKnown_StaysAsWritten(string template, string expected)
        {
            Assert.That(PartContent.Fill(template, new PartValues("9:05", null, null, null, null, null)), Is.EqualTo(expected));
        }

        [Test]
        public void TheSignature_ChangesOnlyWithWhatShows()
        {
            PartDesign design = PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"clock\",\"width\":10,\"height\":10,\"root\":{\"type\":\"box\",\"children\":[{\"type\":\"text\",\"content\":\"{time}\"},{\"type\":\"text\",\"content\":\"{elapsed}\",\"showWhen\":\"live\"}]}}", out _);
            string At(string time, string elapsed, bool live) => PartContent.Signature(design, new PartValues(time, null, null, null, elapsed, null), live);

            Assert.That(At("9:05", "0:00:02", false), Is.EqualTo(At("9:05", "0:00:01", false)), "The elapsed time does not show.");
            Assert.That(At("9:06", "0:00:01", false), Is.Not.EqualTo(At("9:05", "0:00:01", false)));
            Assert.That(At("9:05", "0:00:01", true), Is.Not.EqualTo(At("9:05", "0:00:01", false)));
            Assert.That(At("9:05", "0:00:02", true), Is.Not.EqualTo(At("9:05", "0:00:01", true)));
        }
    }

    /// <summary>A design is untrusted data (stream parts detailed design 3.2, 9).</summary>
    public sealed class PartDesignReaderTests
    {
        [Test]
        public void EveryBuiltInDesign_IsUsable_AndEachKindHasOne()
        {
            foreach (string id in PartDesignLibrary.BuiltInIds)
            {
                PartDesign design = PartDesignReader.Read(id, Resources.Load<TextAsset>(PartDesignLibrary.ResourceFolder + id)?.text, out string problem);
                Assert.That(design, Is.Not.Null, $"{id}: {problem}");
                Assert.That(id, Does.StartWith("builtin-" + StreamPartRules.KindId(design.Kind)));
            }

            PartDesignLibrary library = PartDesignLibrary.LoadBuiltIn(null);
            foreach (StreamPartKind kind in Enum.GetValues(typeof(StreamPartKind)))
            {
                Assert.That(library.For(new StreamPart(null, kind))?.Kind, Is.EqualTo(kind));
                Assert.That(library.For(new StreamPart(null, kind, "gone"))?.Kind, Is.EqualTo(kind), "A design that is not there.");
            }

            Assert.That(library.For(new StreamPart(null, StreamPartKind.Telop, "builtin-clock-dark")).Kind, Is.EqualTo(StreamPartKind.Telop), "A design of another kind.");
        }

        [Test]
        public void Values_AreRead()
        {
            PartDesign design = Read("{\"type\":\"box\",\"direction\":\"row\",\"align\":\"center\",\"gap\":4,\"background\":\"#01020304\",\"children\":[{\"type\":\"text\",\"content\":\"a\",\"font\":\"mono\",\"size\":20,\"bold\":true,\"showWhen\":\"not-live\"},{\"type\":\"line\",\"length\":5}]}", out string problem);
            Assert.That(design, Is.Not.Null, problem);
            PartElement root = design.Root;
            Assert.That((root.Row, root.Align, root.Justify, root.Gap), Is.EqualTo((true, PartAlign.Center, PartAlign.Start, 4f)));
            Assert.That(root.Background, Is.EqualTo(new Color32(1, 2, 3, 4)));
            PartElement text = root.Children[0];
            Assert.That((text.Content, text.Font, text.Size, text.Bold, text.ShowWhen), Is.EqualTo(("a", PartFont.Mono, 20f, true, PartShowWhen.NotLive)));
            Assert.That((root.Children[1].Type, root.Children[1].Length), Is.EqualTo((PartElementType.Line, 5f)));
        }

        [TestCase("{\"type\":\"script\"}")]
        [TestCase("{\"type\":\"text\",\"size\":401}")]
        [TestCase("{\"type\":\"text\",\"size\":-1}")]
        [TestCase("{\"type\":\"text\",\"size\":NaN}")]
        [TestCase("{\"type\":\"text\",\"size\":\"12\"}")]
        [TestCase("{\"type\":\"text\",\"color\":\"red\"}")]
        [TestCase("{\"type\":\"text\",\"color\":\"#12345\"}")]
        [TestCase("{\"type\":\"text\",\"content\":5}")]
        [TestCase("{\"type\":\"box\",\"children\":{}}")]
        [TestCase("{\"type\":\"box\",\"children\":[1]}")]
        [TestCase("{\"type\":\"box\",\"align\":\"middle\"}")]
        [TestCase("[]")]
        [TestCase("{")]
        public void WhatIsWrong_IsRefused(string root)
        {
            Assert.That(Read(root, out string problem), Is.Null);
            Assert.That(problem, Is.Not.Empty);
        }

        [Test]
        public void ADesignOverTheLimits_IsRefused()
        {
            string Texts(int count) => "{\"type\":\"box\",\"children\":[" + string.Join(",", Enumerable.Repeat("{\"type\":\"text\"}", count)) + "]}";
            Assert.That(Read(Texts(PartDesignReader.MaxElements - 1), out _), Is.Not.Null);
            Assert.That(Read(Texts(PartDesignReader.MaxElements), out _), Is.Null);

            string Nested(int levels) => string.Concat(Enumerable.Repeat("{\"type\":\"box\",\"children\":[", levels - 1)) + "{\"type\":\"box\"}" + string.Concat(Enumerable.Repeat("]}", levels - 1));
            Assert.That(Read(Nested(PartDesignReader.MaxLevels), out _), Is.Not.Null);
            Assert.That(Read(Nested(PartDesignReader.MaxLevels + 1), out _), Is.Null);
            Assert.That(Read(Nested(5000), out _), Is.Null, "Brackets without end.");

            Assert.That(Read("{\"type\":\"text\",\"content\":\"" + new string('a', PartDesignReader.MaxContentLength + 1) + "\"}", out _), Is.Null);
            Assert.That(PartDesignReader.Read("d", new string(' ', PartDesignReader.MaxBytes + 1), out _), Is.Null);
            Assert.That(PartDesignReader.Read("d", null, out _), Is.Null);
        }

        [Test]
        public void AnotherVersionKindOrSize_IsRefused()
        {
            Assert.That(PartDesignReader.Read("d", "{\"schemaVersion\":2,\"kind\":\"clock\",\"width\":10,\"height\":10,\"root\":{\"type\":\"box\"}}", out _), Is.Null);
            Assert.That(PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"weather\",\"width\":10,\"height\":10,\"root\":{\"type\":\"box\"}}", out _), Is.Null);
            Assert.That(PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"clock\",\"width\":0,\"height\":10,\"root\":{\"type\":\"box\"}}", out _), Is.Null);
            Assert.That(PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"clock\",\"width\":10,\"height\":10}", out _), Is.Null);
        }

        private static PartDesign Read(string root, out string problem)
        {
            return PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"clock\",\"width\":10,\"height\":10,\"root\":" + root + "}", out problem);
        }
    }

    /// <summary>The rules for parts, their file, and their places (stream parts detailed design 3.1, 4, 5).</summary>
    public sealed class StreamPartRulesTests
    {
        private static readonly PartDesign s_design = new PartDesign("d", StreamPartKind.Clock, 480, 135, new PartElement());

        [Test]
        public void APart_ComesBackFromItsForm()
        {
            var part = new StreamPart("part-1", StreamPartKind.Telop, "builtin-telop-light", "Name", "Text", PartWeekday.English);
            StreamPartsSettings settings = StreamPartRules.With(new StreamPartsSettings(), part);
            Assert.That(StreamPartRules.ToParts(settings), Is.EqualTo(new[] { part }));
            Assert.That(StreamPartRules.ToParts(StreamPartRules.Without(settings, "part-1")), Is.Empty);
        }

        [Test]
        public void EntriesThisVersionCannotShow_AreLeftOut_ButStayInTheFile()
        {
            var settings = new StreamPartsSettings { Parts = { new StreamPartSettings { Id = "part-1", Kind = "weather" }, null, new StreamPartSettings { Id = "game", Kind = "clock" }, new StreamPartSettings { Id = "part-2", Kind = "clock" }, new StreamPartSettings { Id = "part-2", Kind = "telop" } } };
            Assert.That(StreamPartRules.ToParts(settings).Select(part => (part.Id, part.Kind)), Is.EqualTo(new[] { ("part-2", StreamPartKind.Clock) }));

            StreamPartsSettings changed = StreamPartRules.With(settings, new StreamPart("part-3", StreamPartKind.Clock));
            Assert.That(changed.Parts.Select(part => part.Kind), Does.Contain("weather"));
        }

        [Test]
        public void LongTexts_AreCut_NotThroughACharacter()
        {
            string text = new string('a', StreamPartRules.MaxTextLength - 1) + "\U0001F600";
            StreamPart cut = StreamPartRules.Normalized(new StreamPart(null, StreamPartKind.Telop, name: "  " + new string('n', 80), text: text));
            Assert.That(cut.Text, Is.EqualTo(new string('a', StreamPartRules.MaxTextLength - 1)));
            Assert.That(cut.Name, Is.EqualTo(new string('n', StreamPartRules.MaxNameLength)));
        }

        [TestCase(StreamPartKind.Clock)]
        [TestCase(StreamPartKind.Elapsed)]
        [TestCase(StreamPartKind.Telop)]
        public void NewParts_AreOnTheScreen_InTheDesignsShape(StreamPartKind kind)
        {
            for (int sameKind = 0; sameKind < StreamPartRules.MaxParts; sameKind++)
            {
                FrameLayout layout = StreamPartRules.DefaultLayout(kind, s_design, 16.0 / 9, sameKind, 7);
                NormalizedRect p = layout.Placement;
                Assert.That(p.Left >= 0 && p.Top >= 0 && p.Right <= 1 && p.Bottom <= 1, Is.True, $"{sameKind}: {p}");
                Assert.That(p.Width, Is.EqualTo(0.25).Within(1e-9));
                Assert.That(p.Height, Is.EqualTo(0.125).Within(1e-9));
                Assert.That(layout.Order, Is.EqualTo(7));
            }
        }

        [Test]
        public void TheDrawing_HasThePixelsItShowsAt_UpToALimit()
        {
            FrameLayout At(double width) => FrameLayout.Create(new NormalizedRect(0, 0, width, 0.1));
            Assert.That(StreamPartRules.PixelsFor(At(0.25), s_design, 1920, 2048), Is.EqualTo((480, 135, 1f)));
            Assert.That(StreamPartRules.PixelsFor(At(0.5), s_design, 1920, 2048), Is.EqualTo((960, 270, 2f)));
            Assert.That(StreamPartRules.PixelsFor(At(3), s_design, 1920, 2048).Width, Is.EqualTo(2048));
        }
    }

    /// <summary>Adding, changing, and removing parts, and their saving (stream parts detailed design 2, 4).</summary>
    public sealed class StreamPartServiceTests
    {
        private string _directory;
        private GameObject _root;
        private FrameLoop _loop;
        private FakeSource _game;
        private FixedClock _time;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _root = new GameObject("StreamPartServiceTests");
            _loop = new FrameLoop();
            _game = new FakeSource("game");
            _time = new FixedClock();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_root);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [Test]
        public void WithoutInputs_ThereAreNoParts()
        {
            using var stage = new StageService(new FakeSources(_game), new FakeOutput(_root.transform), _loop, StageService.CreateStore(_directory, _time), new StopwatchMonotonicClock(), null);
            stage.InitializeAsync(CancellationToken.None).Wait();
            Assert.That(stage.Parts, Is.Null);
        }

        [Test]
        public void AnAddedPart_IsInFrontOfTheVideos_AndComesBackWithItsPlace()
        {
            string id;
            var place = new NormalizedRect(0.5, 0.5, 0.2, 0.1);
            using (StageService stage = Start())
            {
                IStreamParts parts = stage.Parts;
                CrudResult<StreamPart> added = parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "Hello"));
                Assert.That(added.Ok, Is.True, added.ToString());
                id = added.Value.Id;
                Assert.That(added.Value.DesignId, Is.EqualTo("builtin-telop-dark"), "The kind's first design.");
                IFrameSource screen = parts.Screens.Value.Single();
                Assert.That((screen.Id, screen.NameKey, screen.Visible.Value), Is.EqualTo((id, "stage.part.telop", true)));
                Assert.That(screen.Layout.Value.Order, Is.GreaterThan(stage.Screens[0].Layout.Value.Order));
                Assert.That((screen.CanCrop, screen.CanFlip, screen.CanStopCapture), Is.EqualTo((false, false, false)));
                screen.CommitLayoutAsync(FrameLayout.Create(place), CancellationToken.None).Wait();
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start())
            {
                Assert.That(stage.Parts.Parts.Value.Single().Text, Is.EqualTo("Hello"));
                Assert.That(stage.Parts.Screens.Value.Single().Id, Is.EqualTo(id));
                Assert.That(stage.Parts.Screens.Value.Single().Layout.Value.Placement, Is.EqualTo(place));

                Assert.That(stage.Parts.Remove(id).Ok, Is.True);
                Assert.That(stage.Parts.Remove(id).Error, Is.EqualTo(CrudError.NotFound));
                Assert.That(stage.Parts.Screens.Value, Is.Empty);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start())
            {
                Assert.That(stage.Parts.Parts.Value, Is.Empty, "A removed part stays removed.");
            }
        }

        [Test]
        public void WhatAnotherVersionWrote_IsKept()
        {
            Directory.CreateDirectory(_directory);
            string file = Path.Combine(_directory, StreamPartsSettings.FileName);
            File.WriteAllText(file, "{\"schemaVersion\":1,\"parts\":[{\"id\":\"part-w\",\"kind\":\"weather\",\"city\":\"Tokyo\"},{\"id\":\"part-c\",\"kind\":\"clock\",\"designId\":\"mine\",\"blink\":true}]}", Encoding.UTF8);
            using (StageService stage = Start())
            {
                StreamPart clock = stage.Parts.Parts.Value.Single();
                Assert.That(stage.Parts.Update(clock.WithName("Clock")).Ok, Is.True);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            string saved = File.ReadAllText(file);
            Assert.That(saved, Does.Contain("Tokyo").And.Contain("blink").And.Contain("\"mine\"").And.Contain("Clock"));
        }

        [Test]
        public void Update_ChangesTheName_AndTheShapeWithTheDesign()
        {
            using StageService stage = Start();
            IStreamParts parts = stage.Parts;
            StreamPart part = parts.Add(new StreamPart(null, StreamPartKind.Clock)).Value;
            int lists = 0;
            using IDisposable watch = parts.Screens.Subscribe(_ => lists++);

            Assert.That(parts.Update(part.WithName("A")).Ok, Is.True);
            Assert.That(parts.Update(part.WithName("AB")).Ok, Is.True);
            IFrameSource screen = parts.Screens.Value.Single();
            Assert.That((screen.NameKey, screen.DisplayName.Value), Is.EqualTo(((string)null, "AB")));
            Assert.That(lists, Is.EqualTo(1), "Only when the kind's name goes or comes back.");

            Assert.That(parts.Update(new StreamPart(part.Id, StreamPartKind.Telop)).Error, Is.EqualTo(CrudError.Invalid));
            Assert.That(parts.Update(part.WithId("part-none")).Error, Is.EqualTo(CrudError.NotFound));
            Assert.That(parts.Update(part.WithDesign("builtin-clock-light")).Ok, Is.True);
            Assert.That(parts.Parts.Value.Single().DesignId, Is.EqualTo("builtin-clock-light"));
        }

        [Test]
        public void MoreThanTheLimit_IsRefused()
        {
            using StageService stage = Start();
            for (int i = 0; i < StreamPartRules.MaxParts; i++)
            {
                Assert.That(stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Ok, Is.True);
            }

            Assert.That(stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Error, Is.EqualTo(CrudError.Invalid));
        }

        private StageService Start()
        {
            var stage = new StageService(new FakeSources(_game), new FakeOutput(_root.transform), _loop, StageService.CreateStore(_directory, _time), new StopwatchMonotonicClock(), null, parts: new StreamPartInputs(_time, () => default));
            stage.InitializeAsync(CancellationToken.None).Wait();
            return stage;
        }

        private sealed class FixedClock : ISystemClock
        {
            public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
