using System;
using System.IO;
using System.Linq;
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
    /// <summary>What the operations do to the settings (Stage detailed design 7.7).</summary>
    public sealed class SceneRulesTests
    {
        [Test]
        public void SettingsWithoutScenes_AreTheFirstScene()
        {
            var settings = new StageSettings();
            Assert.That(SceneRules.ListOf(settings).Single(), Is.EqualTo(new StageScene(SceneRules.FirstId, string.Empty)));
            Assert.That(SceneRules.CurrentOf(settings), Is.EqualTo(SceneRules.FirstId));
        }

        [Test]
        public void ASwitch_KeepsWhatEachSceneShows_AndLeavesItsArgumentAsItWas()
        {
            StageSettings first = At(0.1);
            first.LightIntensity = 0.5f;
            StageSettings added = SceneRules.Added(first, "scene-b", " Talk ");
            Assert.That(SceneRules.ListOf(added).Select(scene => scene.Name), Is.EqualTo(new[] { string.Empty, "Talk" }));
            Assert.That((added.Scene, added.Screens["game"].ToLayout().Value.Placement.X), Is.EqualTo(("scene-b", 0.1)), "A copy of the one shown.");
            Assert.That((first.Scene, first.Scenes), Is.EqualTo(((string)null, (System.Collections.Generic.List<SceneSettings>)null)));

            added.Screens = At(0.6).Screens;
            StageSettings back = SceneRules.Switched(added, SceneRules.FirstId);
            Assert.That((back.Scene, back.Screens["game"].ToLayout().Value.Placement.X), Is.EqualTo((SceneRules.FirstId, 0.1)));
            Assert.That(back.LightIntensity, Is.EqualTo(0.5f), "The lights are the project's, not a scene's.");
            Assert.That(SceneRules.Switched(back, "scene-b").Screens["game"].ToLayout().Value.Placement.X, Is.EqualTo(0.6));
        }

        [Test]
        public void KeysAreOneScenes_SoACopyDoesNotTakeThem()
        {
            StageSettings settings = SceneRules.WithShortcut(new StageSettings(), SceneRules.FirstId, " Ctrl+1 ");
            Assert.That(SceneRules.ListOf(settings).Single().Shortcut, Is.EqualTo("Ctrl+1"));

            StageSettings added = SceneRules.Added(settings, "scene-b", "B");
            Assert.That(SceneRules.ListOf(added).Select(scene => scene.Shortcut), Is.EqualTo(new[] { "Ctrl+1", null }));
            Assert.That(SceneRules.ListOf(SceneRules.WithShortcut(added, SceneRules.FirstId, string.Empty))[0].Shortcut, Is.Null);
        }

        [Test]
        public void Moving_StopsAtTheEnds_AndTheNeighborComesForADeletedScene()
        {
            StageSettings settings = SceneRules.Added(SceneRules.Added(new StageSettings(), "scene-b", "B"), "scene-c", "C");
            string[] Ids(StageSettings of) => SceneRules.ListOf(of).Select(scene => scene.Id).ToArray();
            Assert.That(Ids(SceneRules.Moved(settings, "scene-c", -1)), Is.EqualTo(new[] { SceneRules.FirstId, "scene-c", "scene-b" }));
            Assert.That(Ids(SceneRules.Moved(settings, "scene-c", 1)), Is.EqualTo(Ids(settings)));
            Assert.That(SceneRules.NeighborOf(SceneRules.ListOf(settings), "scene-b"), Is.EqualTo("scene-c"));
            Assert.That(SceneRules.NeighborOf(SceneRules.ListOf(settings), "scene-c"), Is.EqualTo("scene-b"));
            Assert.That(Ids(SceneRules.Without(settings, "scene-b")), Is.EqualTo(new[] { SceneRules.FirstId, "scene-c" }));
        }

        [Test]
        public void AFileEditedByHand_StillHasACurrentScene()
        {
            var settings = new StageSettings
            {
                Scene = "scene-gone",
                Scenes = new System.Collections.Generic.List<SceneSettings> { null, new SceneSettings { Id = "scene-a" }, new SceneSettings { Id = "scene-a", Name = "again" }, new SceneSettings() },
            };
            Assert.That(SceneRules.ListOf(settings).Select(scene => scene.Id), Is.EqualTo(new[] { "scene-a" }));
            Assert.That(SceneRules.CurrentOf(settings), Is.EqualTo("scene-a"));
        }

        [Test]
        public void TheAddedBackdropFiles_AreShared_AndARemovedOneIsNoLongerChosen()
        {
            BackdropSettings one = BackdropRules.WithFile(null, BackdropKind.Image, "image-1.png", "one.png");
            BackdropSettings choice = BackdropRules.ChoiceOf(one);
            Assert.That(choice.Images, Is.Null, "The list is not a scene's.");
            BackdropSettings two = BackdropRules.WithFile(one, BackdropKind.Image, "image-2.png", "two.png");

            BackdropSettings back = BackdropRules.InScene(two, choice);
            Assert.That(BackdropRules.CopyOf(back, BackdropKind.Image), Is.EqualTo("image-1.png"));
            Assert.That(BackdropRules.FilesOf(back, BackdropKind.Image).Count, Is.EqualTo(2));

            BackdropSettings gone = BackdropRules.InScene(BackdropRules.WithoutFile(two, BackdropKind.Image, "image-1.png"), choice);
            Assert.That(BackdropRules.ShownKind(gone), Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(BackdropRules.InScene(null, null), Is.Null);
        }

        [Test]
        public void ThePartsFile_KeepsThePartsOfEachScene()
        {
            var settings = new StreamPartsSettings { Parts = { new StreamPartSettings { Id = "part-1", Saved = "saved-1", Picture = "a.png" } } };
            StreamPartsSettings second = StreamPartRules.InScene(settings, "scene-b");
            Assert.That(second.Parts.Single().Id, Is.EqualTo("part-1"), "The new scene is a copy.");
            second.Parts.Clear();
            Assert.That(StreamPartRules.PicturesOf(second), Is.EqualTo(new[] { "a.png" }), "The other scene still has it.");
            Assert.That(StreamPartRules.InScene(second, SceneRules.FirstId).Parts.Single().Id, Is.EqualTo("part-1"));
            Assert.That(StreamPartRules.PicturesOf(StreamPartRules.WithoutScene(second, SceneRules.FirstId)), Is.Empty);
            Assert.That(StreamPartRules.InScene(StreamPartRules.WithoutSaved(second, "saved-1"), SceneRules.FirstId).Parts, Is.Empty);
        }

        private static StageSettings At(double x)
        {
            var settings = new StageSettings();
            settings.Screens["game"] = ScreenSettings.From(FrameLayout.Create(new NormalizedRect(x, 0.1, 0.3, 0.3)));
            return settings;
        }
    }

    /// <summary>Scenes on the stage, with their parts and backdrop, and their saving (Stage detailed design 7.7).</summary>
    public sealed class StageScenesTests
    {
        private static readonly NormalizedRect s_left = new NormalizedRect(0.05, 0.1, 0.3, 0.3);
        private static readonly NormalizedRect s_right = new NormalizedRect(0.6, 0.1, 0.3, 0.3);

        private string _directory;
        private GameObject _root;
        private FrameLoop _loop;
        private UtcSystemClock _time;
        private StageService _stage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _root = new GameObject("StageScenesTests");
            _loop = new FrameLoop();
            _time = new UtcSystemClock();
            _stage = Create();
        }

        [TearDown]
        public void TearDown()
        {
            _stage.ShutdownAsync(CancellationToken.None).Wait();
            _stage.Dispose();
            UnityEngine.Object.DestroyImmediate(_root);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private IFrameSource Game => _stage.Screens[0];

        [Test]
        public void EachScene_HasItsPlacements_Parts_AndBackdrop_AlsoNextTime()
        {
            Place(Game, s_left);
            string shared = AddTelop("Both");
            string second = _stage.Scenes.Add("Talk").Value.Id;
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(second));
            Assert.That(Game.Layout.Value.Placement, Is.EqualTo(s_left), "A copy.");

            Place(Game, s_right);
            Place(_stage.Parts.Screens.Value.Single(), s_right);
            string own = AddTelop("Only here");
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.ImageSample, "pastel").Ok, Is.True);

            for (int i = 0; i < 2; i++)
            {
                Assert.That(_stage.Scenes.Use(SceneRules.FirstId).Ok, Is.True);
                Assert.That(Game.Layout.Value.Placement, Is.EqualTo(s_left));
                Assert.That(_stage.Parts.Screens.Value.Select(screen => screen.Id), Is.EqualTo(new[] { shared }));
                Assert.That(_stage.Parts.Screens.Value[0].Layout.Value.Placement, Is.Not.EqualTo(s_right));
                Assert.That(_stage.Backdrop.State.Value.ImageSample, Is.EqualTo("night"));

                Reopen();
                Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(SceneRules.FirstId));
                Assert.That(_stage.Scenes.Scenes.Value.Select(scene => scene.Name), Is.EqualTo(new[] { string.Empty, "Talk" }));
                Assert.That(Game.Layout.Value.Placement, Is.EqualTo(s_left));

                Assert.That(_stage.Scenes.Use(second).Ok, Is.True);
                Assert.That(Game.Layout.Value.Placement, Is.EqualTo(s_right));
                Assert.That(_stage.Parts.Screens.Value.Select(screen => screen.Id), Is.EqualTo(new[] { shared, own }));
                Assert.That(_stage.Parts.Screens.Value[0].Layout.Value.Placement, Is.EqualTo(s_right));
                Assert.That(_stage.Backdrop.State.Value.ImageSample, Is.EqualTo("pastel"));
                Reopen();
                Assert.That(_stage.Parts.Screens.Value.Count, Is.EqualTo(2));
            }
        }

        [Test]
        public void AVideoNeverMoved_GoesBackToItsPlace_AfterAnotherSceneMovedIt()
        {
            NormalizedRect original = Game.Layout.Value.Placement;
            _stage.Scenes.Add("B");
            Place(Game, s_right);
            _stage.Scenes.Use(SceneRules.FirstId);
            Reopen();
            Assert.That(Game.Layout.Value.Placement, Is.EqualTo(original));
        }

        [Test]
        public void APartInBothScenes_IsNotDrawnAgain()
        {
            AddTelop("Both");
            IFrameSource before = _stage.Parts.Screens.Value.Single();
            _stage.Scenes.Add("B");
            Assert.That(_stage.Parts.Screens.Value.Single(), Is.SameAs(before), "It would be missing for a moment.");
        }

        [Test]
        public void TheSceneIsLeft_OnlyAfterAnEditIsConfirmedInIt()
        {
            string second = _stage.Scenes.Add("B").Value.Id;
            Action confirm = () => Place(Game, s_right);
            _stage.Scenes.Changing += confirm;
            _stage.Scenes.Use(SceneRules.FirstId);
            _stage.Scenes.Changing -= confirm;
            Assert.That(Game.Layout.Value.Placement, Is.Not.EqualTo(s_right));
            _stage.Scenes.Use(second);
            Assert.That(Game.Layout.Value.Placement, Is.EqualTo(s_right));
        }

        [Test]
        public void ADeletedScene_IsGone_AndTheLastOneStays()
        {
            Assert.That(_stage.Scenes.Delete(SceneRules.FirstId).Error, Is.EqualTo(CrudError.Invalid));
            string second = _stage.Scenes.Add("B").Value.Id;
            Place(Game, s_right);
            Assert.That(_stage.Scenes.Delete(second).Ok, Is.True);
            Assert.That((_stage.Scenes.Current.Value, _stage.Scenes.Scenes.Value.Count), Is.EqualTo((SceneRules.FirstId, 1)));
            Assert.That(Game.Layout.Value.Placement, Is.Not.EqualTo(s_right));
            Assert.That(_stage.Scenes.Use(second).Error, Is.EqualTo(CrudError.NotFound));
            Assert.That(_stage.Scenes.Rename(second, "x").Error, Is.EqualTo(CrudError.NotFound));
            Reopen();
            Assert.That(_stage.Scenes.Scenes.Value.Count, Is.EqualTo(1));
        }

        [Test]
        public void ThereIsALimit_AndNamesAreCut()
        {
            string id = _stage.Scenes.Add("B").Value.Id;
            Assert.That(_stage.Scenes.Rename(id, " " + new string('a', 80)).Ok, Is.True);
            Assert.That(_stage.Scenes.Scenes.Value[1].Name, Is.EqualTo(new string('a', SceneRules.MaxNameLength)));
            Assert.That(_stage.Scenes.Move(id, -1).Ok, Is.True);
            Assert.That(_stage.Scenes.Scenes.Value[0].Id, Is.EqualTo(id));
            while (_stage.Scenes.Scenes.Value.Count < SceneRules.MaxScenes)
            {
                Assert.That(_stage.Scenes.Add("C").Ok, Is.True);
            }

            Assert.That(_stage.Scenes.Add("C").Error, Is.EqualTo(CrudError.Invalid));
        }

        [Test]
        public async Task APictureInAnotherScene_IsKept_UntilNoSceneHasIt()
        {
            Directory.CreateDirectory(_directory);
            string file = Path.Combine(_directory, "frame.png");
            var texture = new Texture2D(40, 20);
            File.WriteAllBytes(file, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            StreamPart picture = (await _stage.Parts.AddPictureAsync(file)).Value;
            string copy = Path.Combine(_directory, StreamPartRules.PictureFolder, picture.Picture);

            string second = _stage.Scenes.Add("B").Value.Id;
            Assert.That(_stage.Parts.Remove(picture.Id).Ok, Is.True);
            Assert.That(File.Exists(copy), Is.True, "The first scene shows it.");
            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That(_stage.Parts.Screens.Value.Single().Id, Is.EqualTo(picture.Id));

            _stage.Scenes.Use(second);
            Assert.That(_stage.Scenes.Delete(SceneRules.FirstId).Ok, Is.True);
            Assert.That(File.Exists(copy), Is.False);
        }

        [Test]
        public async Task ADeletedRegistration_LeavesEveryScene()
        {
            AddTelop("Both");
            string saved = _stage.Parts.Saved.Value.Single().Id;
            _stage.Scenes.Add("B");
            Assert.That((await _stage.Parts.DeleteSavedAsync(saved)).Ok, Is.True);
            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That(_stage.Parts.Parts.Value, Is.Empty);
            Reopen();
            Assert.That(_stage.Parts.Saved.Value, Is.Empty, "One left in a scene would register it again.");
        }

        [Test]
        public void AFrameAfterTheShutdown_TouchesNothing()
        {
            AddTelop("On the stream");
            _stage.ShutdownAsync(CancellationToken.None).Wait();
            UnityEngine.Object.DestroyImmediate(_root); // As Video does while the other services still shut down.

            Assert.DoesNotThrow(() => _loop.Tick(exception => throw exception));
        }

        private static void Place(IFrameSource source, NormalizedRect placement)
        {
            source.CommitLayoutAsync(source.Layout.Value.WithPlacement(placement), CancellationToken.None).Wait();
        }

        private string AddTelop(string text)
        {
            return _stage.Parts.Add(new StreamPart(null, StreamPartKind.Telop, text: text)).Value.Id;
        }

        private void Reopen()
        {
            _stage.ShutdownAsync(CancellationToken.None).Wait();
            _stage.Dispose();
            _stage = Create();
        }

        private StageService Create()
        {
            var stage = new StageService(new FakeSources(new FakeSource("game")), new FakeOutput(_root.transform), _loop, StageService.CreateStore(_directory, _time), new StopwatchMonotonicClock(), null, parts: new StreamPartInputs(_time, () => default, Path.Combine(_directory, "StreamParts")));
            stage.InitializeAsync(CancellationToken.None).Wait();
            return stage;
        }
    }
}
