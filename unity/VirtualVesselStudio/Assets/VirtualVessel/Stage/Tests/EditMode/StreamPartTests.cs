using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

        [TestCase(PartClockZone.Japan, "3:30 1/1")]
        [TestCase(PartClockZone.Utc, "18:30 12/31")]
        public void AClock_ShowsTheTimeOfItsZone_WhereverThePcIs(PartClockZone zone, string expected)
        {
            StreamPart clock = new StreamPart("part-1", StreamPartKind.Clock).WithZone(zone);
            foreach (int hours in new[] { 0, 9, -8 })
            {
                DateTimeOffset now = new DateTimeOffset(2026, 12, 31, 18, 30, 0, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(hours));
                Assert.That(PartContent.Fill("{time} {date}", PartContent.Values(clock, now, TimeSpan.Zero)), Is.EqualTo(expected));
            }
        }

        [Test]
        public void AClocksZone_ComesBackFromItsForm_AndIsThePcsWithoutOne([Values] PartClockZone zone)
        {
            StreamPart clock = new StreamPart("part-1", StreamPartKind.Clock).WithZone(zone);
            Assert.That(StreamPartRules.ToParts(StreamPartRules.With(new StreamPartsSettings(), clock)).Single().Zone, Is.EqualTo(zone));
            Assert.That(StreamPartRules.ZoneOf(null), Is.EqualTo(PartClockZone.Pc), "A clock of an earlier version.");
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
            foreach (StreamPartKind kind in new[] { StreamPartKind.Clock, StreamPartKind.Elapsed, StreamPartKind.Telop })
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
            var part = new StreamPart("part-1", StreamPartKind.Telop, "builtin-telop-light", "Name", "Text", PartWeekday.English).WithColors(new PartColors("#102030", 40, null, "#FFFFFF"));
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

        [TestCase(1920, 1080, 0, 0, 1, 1)]
        [TestCase(480, 270, 0.375, 0.375, 0.25, 0.25)]
        [TestCase(3840, 1080, 0, 0.25, 1, 0.5)]
        [TestCase(1000, 4000, 0.4297, 0, 0.1406, 1)]
        public void ANewPicture_IsInTheMiddle_WholeOnTheScreen(double pictureWidth, double pictureHeight, double x, double y, double width, double height)
        {
            NormalizedRect p = StreamPartRules.DefaultLayout(StreamPartKind.Picture, (pictureWidth, pictureHeight), 16.0 / 9, 0, 0).Placement;
            Assert.That(new[] { p.X, p.Y, p.Width, p.Height }, Is.EqualTo(new[] { x, y, width, height }).Within(1e-4));
        }

        [Test]
        public void OnlyTheAppsCopies_AreNamedByAPart_OrDeleted()
        {
            string name = StreamPartRules.PictureCopyName("C:/art/Frame.PNG", Guid.NewGuid());
            Assert.That(name, Does.EndWith(".png"));
            Assert.That(StreamPartRules.IsPictureCopy(name), Is.True);
            foreach (string other in new[] { null, "", "picture-", "picture-/a.png", "../" + name, "frame.png", "picture-1.png", name + ".exe", "picture-" + new string('g', 32) + ".png" })
            {
                Assert.That(StreamPartRules.IsPictureCopy(other), Is.False, other);
            }

            StreamPart part = StreamPartRules.Normalized(new StreamPart("part-1", StreamPartKind.Picture).WithPicture("../secret.png"));
            Assert.That(part.Picture, Is.Null);

            string orphan = StreamPartRules.PictureCopyName("a.jpg", Guid.NewGuid());
            var settings = new StreamPartsSettings { Parts = { null, new StreamPartSettings { Id = "part-9", Kind = "slideshow", Picture = name } } };
            Assert.That(StreamPartRules.OrphanPictures(settings, new[] { name, orphan, "notes.txt" }), Is.EqualTo(new[] { orphan }), "A picture a newer version's part names is kept.");
        }

        [Test]
        public void ALargePicture_IsMadeSmaller_InItsShape()
        {
            Assert.That(StreamPartRules.WithinLongest(1920, 1080, 2048), Is.EqualTo((1920, 1080)));
            Assert.That(StreamPartRules.WithinLongest(4096, 1024, 2048), Is.EqualTo((2048, 512)));
            Assert.That(StreamPartRules.WithinLongest(1, 9000, 2048), Is.EqualTo((1, 2048)));
        }

        [TestCase(StreamPartKind.Clock)]
        [TestCase(StreamPartKind.Elapsed)]
        [TestCase(StreamPartKind.Telop)]
        [TestCase(StreamPartKind.Picture)]
        public void NewParts_AreOnTheScreen_InTheDesignsShape(StreamPartKind kind)
        {
            for (int sameKind = 0; sameKind < StreamPartRules.MaxParts; sameKind++)
            {
                FrameLayout layout = StreamPartRules.DefaultLayout(kind, s_design.Size, 16.0 / 9, sameKind, 7);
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
            Assert.That(StreamPartRules.PixelsFor(At(0.25), s_design, (1920, 1080), 2048), Is.EqualTo((480, 135, 1f)));
            Assert.That(StreamPartRules.PixelsFor(At(0.5), s_design, (1920, 1080), 2048), Is.EqualTo((960, 270, 2f)));
            Assert.That(StreamPartRules.PixelsFor(At(3), s_design, (1920, 1080), 2048).Width, Is.EqualTo(2048));
        }

        [Test]
        public void ATelop_IsAsLargeAsItsHeight_AndItsWidthIsRoom()
        {
            PartDesign telop = PartDesignReader.Read("t", "{\"schemaVersion\":1,\"kind\":\"telop\",\"width\":1200,\"height\":108,\"root\":{\"type\":\"box\"}}", out _);
            FrameLayout At(double width, double height) => FrameLayout.Create(new NormalizedRect(0.1, 0.2, width, height));
            Assert.That(StreamPartRules.PixelsFor(At(0.25, 0.1), telop, (1920, 1080), 2048), Is.EqualTo((480, 108, 1f)));
            Assert.That(StreamPartRules.PixelsFor(At(0.75, 0.1), telop, (1920, 1080), 2048), Is.EqualTo((1440, 108, 1f)), "Wider, with the same text size.");
            Assert.That(StreamPartRules.PixelsFor(At(0.25, 0.2), telop, (1920, 1080), 2048), Is.EqualTo((480, 216, 2f)));
            Assert.That(StreamPartRules.PixelsFor(At(1, 0.1), telop, (3840, 2160), 1920), Is.EqualTo((1920, 108, 1f)), "The limit makes all of it coarser.");

            NormalizedRect reshaped = StreamPartRules.Reshaped(At(0.7, 0.1), StreamPartKind.Telop, (1200, 100), (600, 200), 16.0 / 9).Placement;
            Assert.That((reshaped.X, reshaped.Y, reshaped.Width, reshaped.Height), Is.EqualTo((0.1, 0.2, 0.7, 0.2)), "Another design keeps the width given to it.");
            Assert.That(StreamPartRules.Reshaped(At(0.2, 0.1), StreamPartKind.Clock, (400, 100), (200, 100), 2).Placement.Width, Is.EqualTo(0.1).Within(1e-9));
        }
    }

    /// <summary>The user's colors on a design (stream parts detailed design 3.4).</summary>
    public sealed class PartRecoloringTests
    {
        private static readonly PartDesign s_design = PartDesignReader.Read("d", "{\"schemaVersion\":1,\"kind\":\"clock\",\"width\":10,\"height\":10,\"root\":{\"type\":\"box\",\"background\":\"#10203080\",\"colorRole\":\"background\",\"children\":[{\"type\":\"text\",\"color\":\"#FFFFFF\",\"colorRole\":\"text\"},{\"type\":\"line\",\"color\":\"#FFFFFF40\",\"colorRole\":\"text\"},{\"type\":\"box\",\"background\":\"#D92D3A\",\"colorRole\":\"accent\",\"children\":[{\"type\":\"text\",\"color\":\"#FFFFFF\",\"colorRole\":\"on-accent\"}]},{\"type\":\"line\",\"color\":\"#123456\"}]}}", out _);

        [Test]
        public void EachColor_GoesToItsElements_WithTheDesignsOpacity()
        {
            PartElement root = PartRecoloring.Apply(s_design, new PartColors("#FF0000", null, "#00FF00", "#FFFF00")).Root;
            Assert.That(root.Background, Is.EqualTo(new Color32(255, 0, 0, 0x80)));
            Assert.That(root.Children[0].Color, Is.EqualTo(new Color32(0, 255, 0, 255)));
            Assert.That(root.Children[1].Color, Is.EqualTo(new Color32(0, 255, 0, 0x40)), "A faint line stays faint.");
            Assert.That(root.Children[2].Background, Is.EqualTo(new Color32(255, 255, 0, 255)));
            Assert.That(root.Children[2].Children[0].Color, Is.EqualTo(new Color32(0, 0, 0, 255)), "Readable on yellow.");
            Assert.That(root.Children[3].Color, Is.EqualTo(new Color32(0x12, 0x34, 0x56, 255)), "Without a role, the design's.");
            Assert.That(s_design.Root.Children[0].Color, Is.EqualTo(new Color32(255, 255, 255, 255)), "The design itself is as it was.");
        }

        [Test]
        public void OnlyWhatIsSet_Changes()
        {
            Assert.That(PartRecoloring.Apply(s_design, PartColors.None), Is.SameAs(s_design));
            PartElement root = PartRecoloring.Apply(s_design, new PartColors(backgroundOpacity: 0)).Root;
            Assert.That(root.Background, Is.EqualTo(new Color32(0x10, 0x20, 0x30, 0)));
            Assert.That(root.Children[2].Children[0].Color, Is.EqualTo(new Color32(255, 255, 255, 255)));
        }

        [Test]
        public void TheDesignsColors_AreFound_AndFillInForThoseNotSet()
        {
            PartColors own = PartRecoloring.ColorsOf(s_design);
            Assert.That(own, Is.EqualTo(new PartColors("#102030", 50, "#FFFFFF", "#D92D3A")));
            Assert.That(new PartColors(text: "#000000").Or(own), Is.EqualTo(new PartColors("#102030", 50, "#000000", "#D92D3A")));
        }

        [Test]
        public void EveryBuiltInDesign_HasAllTheColors()
        {
            foreach (PartDesignInfo design in PartDesignLibrary.LoadBuiltIn(null).Infos)
            {
                PartColors colors = design.Colors;
                Assert.That(new object[] { colors.Background, colors.BackgroundOpacity, colors.Text, colors.Accent }, Has.None.Null, design.Id);
            }
        }

        [Test]
        public void WhatIsNoColor_IsTheDesigns()
        {
            Assert.That(new PartColors("red", 300, "#12", "ff8800"), Is.EqualTo(new PartColors(null, 100, null, "#FF8800")));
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
        public async Task APicture_IsCopied_ComesBack_AndIsDeletedWithItsPart()
        {
            string folder = Path.Combine(_directory, StreamPartRules.PictureFolder);
            string file = Picture("My frame.png");
            string id;
            using (StageService stage = Start())
            {
                CrudResult<StreamPart> added = await stage.Parts.AddPictureAsync(file);
                Assert.That(added.Ok, Is.True, added.ToString());
                id = added.Value.Id;
                Assert.That(added.Value.Name, Is.EqualTo("My frame"));
                IFrameSource screen = stage.Parts.Screens.Value.Single();
                Assert.That((screen.Video.width, screen.Video.height, screen.SourceAspect), Is.EqualTo((40, 20, 2.0)));
                Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EqualTo(new[] { added.Value.Picture }));

                Assert.That(stage.Parts.Update(added.Value.WithName("Frame").WithPicture(null)).Ok, Is.True);
                Assert.That(stage.Parts.Parts.Value.Single().Picture, Is.EqualTo(added.Value.Picture), "Its picture stays.");
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            File.WriteAllText(Path.Combine(folder, "notes.txt"), "the user's");
            File.WriteAllText(Path.Combine(folder, StreamPartRules.PictureCopyName("a.png", Guid.NewGuid())), "no part has it");
            using (StageService stage = Start())
            {
                await ((StreamPartService)stage.Parts).PruneTask;
                Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(2));
                IFrameSource screen = stage.Parts.Screens.Value.Single();
                for (int i = 0; i < 200 && screen.Video == null; i++)
                {
                    await Task.Delay(10);
                }

                Assert.That(screen.Video, Is.Not.Null);
                Assert.That(stage.Parts.Remove(id).Ok, Is.True);
                Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EqualTo(new[] { "notes.txt" }));
                Assert.That(File.Exists(file), Is.True, "The user's own file is never touched.");
            }
        }

        [Test]
        public void AFlowingText_IsOneLine_AndComesAgain()
        {
            Assert.That(PartContent.OneLine("one\r\ntwo\n\nthree"), Is.EqualTo("one\u3000two\u3000three"));
            Assert.That(PartContent.FlowPeriod(1000, 300, 80), Is.EqualTo(1080), "A long text follows itself after the gap.");
            Assert.That(PartContent.FlowPeriod(100, 300, 80), Is.EqualTo(300), "A short one never shows twice.");
            Assert.That(PartContent.FlowOffset(290, 20, 300), Is.EqualTo(10).Within(1e-9));
            Assert.That(PartContent.FlowOffset(5, 20, 0), Is.Zero);
        }

        [Test]
        public void HowATextShows_IsSaved_WithinTheSpeeds()
        {
            StreamPart part = new StreamPart("part-1", StreamPartKind.Telop, text: "a").WithTextMode(PartTextMode.Flow).WithFlowSpeed(9999);
            Assert.That(part.FlowSpeed, Is.EqualTo(StreamPartRules.MaxFlowSpeed));
            Assert.That(StreamPartRules.ToParts(StreamPartRules.With(new StreamPartsSettings(), part)).Single(), Is.EqualTo(part));

            StreamPart earlier = StreamPartRules.ToPart(new StreamPartSettings { Id = "part-2", Kind = "telop" });
            Assert.That((earlier.TextMode, earlier.FlowSpeed), Is.EqualTo((PartTextMode.Lines, StreamPartRules.DefaultFlowSpeed)), "A file without them.");
        }

        [Test]
        public async Task WhatIsNoPicture_IsRefused_AndLeavesNoCopy()
        {
            using StageService stage = Start();
            Directory.CreateDirectory(_directory);
            string broken = Path.Combine(_directory, "broken.png");
            File.WriteAllText(broken, "not a picture");
            Assert.That((await stage.Parts.AddPictureAsync(broken)).Error, Is.EqualTo(CrudError.Invalid));
            Assert.That((await stage.Parts.AddPictureAsync(Path.Combine(_directory, "a.gif"))).Error, Is.EqualTo(CrudError.Invalid));
            Assert.That((await stage.Parts.AddPictureAsync(Path.Combine(_directory, "none.png"))).Error, Is.EqualTo(CrudError.StorageFailed));
            Assert.That(Directory.GetFiles(Path.Combine(_directory, StreamPartRules.PictureFolder)), Is.Empty);
            Assert.That((stage.Parts.Parts.Value.Count, stage.Parts.Saved.Value.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public async Task AfterADamagedFile_PicturesAreKept()
        {
            string folder = Path.Combine(_directory, StreamPartRules.PictureFolder);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, StreamPartRules.PictureCopyName("a.png", Guid.NewGuid())), "of a part in the damaged file");
            File.WriteAllText(Path.Combine(_directory, StreamPartsSettings.FileName), "{ damaged");
            using StageService stage = Start();
            await ((StreamPartService)stage.Parts).PruneTask;
            Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(1));
        }

        [Test]
        public void TheDesignsColors_ComeBack_AfterARestartToo()
        {
            string id;
            using (StageService stage = Start())
            {
                StreamPart part = stage.Parts.Add(new StreamPart(null, StreamPartKind.Clock)).Value;
                id = part.Id;
                Assert.That(stage.Parts.Update(part.WithColors(new PartColors("#FF0000", 30))).Ok, Is.True);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start())
            {
                StreamPart part = stage.Parts.Parts.Value.Single();
                Assert.That(part.Colors, Is.EqualTo(new PartColors("#FF0000", 30)));
                Assert.That(stage.Parts.Update(part.WithColors(PartColors.None)).Ok, Is.True);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start())
            {
                Assert.That(stage.Parts.Parts.Value.Single(part => part.Id == id).Colors, Is.EqualTo(PartColors.None));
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

            NormalizedRect wide = screen.Layout.Value.Placement;
            Assert.That(parts.Update(part.WithDesign("builtin-clock-time-above-dark")).Ok, Is.True);
            NormalizedRect stacked = screen.Layout.Value.Placement;
            Assert.That((stacked.X, stacked.Y), Is.EqualTo((wide.X, wide.Y)));
            Assert.That(stacked.Width, Is.EqualTo(300.0 / 1920).Within(1e-9), "Its texts stay as large.");
            Assert.That(parts.Update(part.WithDesign("builtin-clock-dark")).Ok, Is.True);
            Assert.That(screen.Layout.Value.Placement.Width, Is.EqualTo(wide.Width).Within(1e-9));
            Assert.That(screen.Layout.Value.Placement.Height, Is.EqualTo(wide.Height).Within(1e-9));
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

        [Test]
        public async Task APart_IsRegistered_AndComesBackInAnotherProject_AsItWasLast()
        {
            var place = new NormalizedRect(0.1, 0.2, 0.5, 0.1);
            using (StageService stage = Start("one"))
            {
                StreamPart telop = stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, "builtin-telop-light", name: " Topic ", text: "Hello")).Value;
                Assert.That(stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, name: "Topic")).Value.Name, Is.EqualTo("Topic 2"), "They can be told apart.");
                Assert.That(stage.Parts.Update(telop.WithColors(new PartColors("#102030", 40)).WithTextMode(PartTextMode.Flow).WithFlowSpeed(200)).Ok, Is.True);
                IFrameSource screen = stage.Parts.Screens.Value[0];
                await screen.CommitLayoutAsync(screen.Layout.Value.WithPlacement(place).WithLocked(true), CancellationToken.None);

                Assert.That(stage.Parts.Remove(telop.Id).Ok, Is.True);
                Assert.That((stage.Parts.Parts.Value.Count, stage.Parts.Saved.Value.Count), Is.EqualTo((1, 2)), "Off the stream, still registered.");
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start("two"))
            {
                Assert.That(stage.Parts.Parts.Value, Is.Empty);
                Assert.That(stage.Parts.Saved.Value.Select(item => item.Name), Is.EqualTo(new[] { "Topic", "Topic 2" }));
                string id = stage.Parts.Saved.Value[0].Id;
                StreamPart added = (await stage.Parts.AddSavedAsync(id)).Value;
                Assert.That((added.SavedId, added.Name, added.Text, added.DesignId, added.TextMode, added.FlowSpeed), Is.EqualTo((id, "Topic", "Hello", "builtin-telop-light", PartTextMode.Flow, 200)));
                Assert.That(added.Colors, Is.EqualTo(new PartColors("#102030", 40)));
                FrameLayout first = stage.Parts.Screens.Value[0].Layout.Value;
                Assert.That((first.Placement, first.Locked), Is.EqualTo((place, false)));

                Assert.That((await stage.Parts.AddSavedAsync(id)).Error, Is.EqualTo(CrudError.Invalid), "Once is enough.");
                Assert.That(stage.Parts.Update(added.WithText("Bye")).Ok, Is.True);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start("one"))
            {
                Assert.That(stage.Parts.Saved.Value[0].Part.Text, Is.EqualTo("Bye"));
                string id = stage.Parts.Parts.Value.Single().SavedId;
                Assert.That((await stage.Parts.DeleteSavedAsync(id)).Ok, Is.True);
                Assert.That((stage.Parts.Parts.Value.Count, stage.Parts.Saved.Value.Count), Is.EqualTo((0, 1)), "Off the stream too.");
                Assert.That((await stage.Parts.DeleteSavedAsync(id)).Error, Is.EqualTo(CrudError.NotFound));
                Assert.That((await stage.Parts.AddSavedAsync(id)).Error, Is.EqualTo(CrudError.NotFound));
                Assert.That(Directory.GetDirectories(SavedFolder), Has.Length.EqualTo(1));
            }
        }

        [Test]
        public async Task AChangeInOneProject_ReachesThePartsOfTheOthers()
        {
            string id;
            using (StageService stage = Start("one"))
            {
                id = stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "Hello")).Value.SavedId;
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start("two"))
            {
                StreamPart part = (await stage.Parts.AddSavedAsync(id)).Value;
                Assert.That(stage.Parts.Update(part.WithText("Bye")).Ok, Is.True);
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            using (StageService stage = Start("one"))
            {
                Assert.That(stage.Parts.Parts.Value.Single().Text, Is.EqualTo("Bye"));
            }
        }

        [Test]
        public void APartWithoutItsRegistration_IsRegisteredAgain()
        {
            string id;
            using (StageService stage = Start())
            {
                id = stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "Hello")).Value.SavedId;
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            Directory.Delete(SavedFolder, recursive: true);
            using (StageService stage = Start())
            {
                Assert.That(stage.Parts.Parts.Value.Single().Text, Is.EqualTo("Hello"));
                Assert.That(stage.Parts.Saved.Value.Single().Id, Is.EqualTo(id), "The same one, for the other projects that have it.");
                Assert.That(stage.Parts.Saved.Value.Single().Layout, Is.EqualTo(stage.Parts.Screens.Value.Single().Layout.Value));
                stage.ShutdownAsync(CancellationToken.None).Wait();
            }

            // One that is there but cannot be read is not written over.
            File.WriteAllText(Path.Combine(SavedFolder, id, SavedPartSettings.FileName), "{");
            Directory.CreateDirectory(Path.Combine(SavedFolder, "saved-mine"));
            using (StageService stage = Start())
            {
                Assert.That(stage.Parts.Saved.Value.Single().Id, Is.Not.EqualTo(id));
                Assert.That(stage.Parts.Parts.Value.Single().SavedId, Is.EqualTo(stage.Parts.Saved.Value.Single().Id));
                Assert.That(Directory.Exists(Path.Combine(SavedFolder, id)), Is.True);
            }
        }

        [Test]
        public async Task ARegisteredPicture_HasACopyOfItsOwn()
        {
            using StageService stage = Start("one");
            StreamPart part = (await stage.Parts.AddPictureAsync(Picture("Frame.png"))).Value;
            Assert.That(stage.Parts.Remove(part.Id).Ok, Is.True);
            Assert.That(Directory.GetFiles(Path.Combine(_directory, "one", StreamPartRules.PictureFolder)), Is.Empty);

            CrudResult<StreamPart> added = await stage.Parts.AddSavedAsync(part.SavedId);
            Assert.That(added.Ok, Is.True, added.ToString());
            Assert.That(stage.Parts.Screens.Value.Single().Video.width, Is.EqualTo(40));
            Assert.That(stage.Parts.Update(added.Value.WithName("Mine")).Ok, Is.True);
            Assert.That(stage.Parts.Remove(added.Value.Id).Ok, Is.True);
            Assert.That((await stage.Parts.AddSavedAsync(part.SavedId)).Value.Name, Is.EqualTo("Mine"), "Its picture is still the registration's.");

            Assert.That((await stage.Parts.DeleteSavedAsync(part.SavedId)).Ok, Is.True);
            Assert.That(Directory.GetFileSystemEntries(SavedFolder), Is.Empty);
            Assert.That(stage.Parts.Parts.Value, Is.Empty);
        }

        [Test]
        public void ARegisteredPart_KeepsItsPlace_ExceptOverAnother()
        {
            var corner = new FrameLayout(new NormalizedRect(0.7, 0.05, 0.28, 0.1), NormalizedRect.Full, hidden: true, order: 3);
            FrameLayout alone = SavedPartRules.PlacedAgain(corner, Array.Empty<NormalizedRect>(), 9);
            Assert.That(alone, Is.EqualTo(new FrameLayout(corner.Placement, NormalizedRect.Full, order: 9)), "Seen at once, in front.");

            NormalizedRect moved = SavedPartRules.PlacedAgain(corner, new[] { corner.Placement }, 9).Placement;
            Assert.That(moved.X, Is.EqualTo(0.67).Within(1e-9), "To the side with room.");
            Assert.That(moved.Y, Is.EqualTo(0.08).Within(1e-9));

            var wide = new FrameLayout(new NormalizedRect(0.01, 0.8, 0.98, 0.1), NormalizedRect.Full);
            NormalizedRect inside = SavedPartRules.PlacedAgain(wide, new[] { wide.Placement }, 9).Placement;
            Assert.That((inside.X >= 0, inside.Right <= 1), Is.EqualTo((true, true)));
        }

        [Test]
        public void ANameAlreadyRegistered_GetsANumber_WithinTheLimit()
        {
            Assert.That(SavedPartRules.UniqueName("Clock", new[] { "Clock", "Clock 2" }), Is.EqualTo("Clock 3"));
            string full = new string('a', StreamPartRules.MaxNameLength);
            Assert.That(SavedPartRules.UniqueName(full, new[] { full }), Is.EqualTo(full.Substring(2) + " 2"));
            Assert.That((SavedPartRules.IsId("saved-../x"), SavedPartRules.IsId(SavedPartRules.NewId(Guid.NewGuid()) + ".part"), SavedPartRules.IsId(null)), Is.EqualTo((false, false, false)));
        }

        private string Picture(string name)
        {
            Directory.CreateDirectory(_directory);
            var texture = new Texture2D(40, 20, TextureFormat.RGBA32, false);
            string path = Path.Combine(_directory, name);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            return path;
        }

        private string SavedFolder => Path.Combine(_directory, "StreamParts");

        private StageService Start(string project = "")
        {
            var stage = new StageService(new FakeSources(_game), new FakeOutput(_root.transform), _loop, StageService.CreateStore(Path.Combine(_directory, project), _time), new StopwatchMonotonicClock(), null, parts: new StreamPartInputs(_time, () => default, SavedFolder));
            stage.InitializeAsync(CancellationToken.None).Wait();
            return stage;
        }

        private sealed class FixedClock : ISystemClock
        {
            public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
