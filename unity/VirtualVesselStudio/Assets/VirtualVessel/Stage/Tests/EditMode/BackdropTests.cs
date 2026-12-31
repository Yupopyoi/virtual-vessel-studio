using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage.Tests
{
    public sealed class BackdropRulesTests
    {
        [Test]
        public void AWiderPicture_ShowsTheMiddleOfItsWidth_AndATallerOne_TheMiddleOfItsHeight()
        {
            Vector4 wide = BackdropRules.Cover(2f, 1f);
            Assert.That(wide.x, Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(wide.y, Is.EqualTo(1f));
            Assert.That(wide.z, Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(wide.w, Is.EqualTo(0f));

            Vector4 tall = BackdropRules.Cover(1f, 2f);
            Assert.That(tall.x, Is.EqualTo(1f));
            Assert.That(tall.y, Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(tall.w, Is.EqualTo(0.25f).Within(1e-6));

            Assert.That(BackdropRules.Cover(0f, 1f), Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)));
            Assert.That(BackdropRules.Cover(float.NaN, 1f), Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)));
        }

        [TestCase("a.PNG", BackdropKind.Image, true)]
        [TestCase("a.jpeg", BackdropKind.Image, true)]
        [TestCase("a.gif", BackdropKind.Image, false)]
        [TestCase("a.mp4", BackdropKind.Video, true)]
        [TestCase("a.png", BackdropKind.Video, false)]
        [TestCase("a.png", BackdropKind.VideoSample, false)]
        [TestCase("a.png", BackdropKind.ImageSample, false)]
        [TestCase(null, BackdropKind.Image, false)]
        public void OnlyAKindsOwnFiles_AreAccepted(string path, BackdropKind kind, bool accepted)
        {
            Assert.That(BackdropRules.Accepts(kind, path), Is.EqualTo(accepted));
        }

        [TestCase("image-0123.png", true)]
        [TestCase("../stage-settings.json", false)]
        [TestCase("..", false)]
        [TestCase("C:/Windows/a.png", false)]
        [TestCase("sub/a.png", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void OnlyANameInTheFolder_NamesACopy(string name, bool copy)
        {
            Assert.That(BackdropRules.IsCopyName(name), Is.EqualTo(copy));
        }

        [Test]
        public void APictureOrVideoWithoutItsFile_ShowsThePictureSample()
        {
            Assert.That(BackdropRules.ShownKind(null), Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "image" }), Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "video", Video = "../x.mp4" }), Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "image", Image = "image-1.png" }), Is.EqualTo(BackdropKind.Image));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "video-sample" }), Is.EqualTo(BackdropKind.VideoSample));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "hologram" }), Is.EqualTo(BackdropKind.ImageSample), "A kind of a later version.");
        }

        [Test]
        public void TheFirstDemosKinds_ReadAsTheSamples()
        {
            var old = new BackdropSettings { Kind = "animated", Animated = "stars" };
            Assert.That(BackdropRules.ShownKind(old), Is.EqualTo(BackdropKind.VideoSample));
            Assert.That(BackdropRules.VideoSampleOf(old), Is.EqualTo("stars"));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "default" }), Is.EqualTo(BackdropKind.ImageSample));

            BackdropSettings next = BackdropRules.WithSample(old, BackdropKind.VideoSample, "bokeh");
            Assert.That(BackdropRules.VideoSampleOf(next), Is.EqualTo("bokeh"));
            Assert.That(next.Animated, Is.Null, "The old field is written no more.");
        }

        [Test]
        public void RemovingTheShownFile_ChoosesThePictureSample_AndKeepsTheOtherFile()
        {
            var settings = BackdropRules.WithFile(null, BackdropKind.Video, "video-2.mp4", "waves.mp4");
            settings = BackdropRules.WithFile(settings, BackdropKind.Image, "image-1.png", "sky.png");

            BackdropSettings withoutImage = BackdropRules.WithoutFile(settings, BackdropKind.Image, "image-1.png");
            Assert.That(withoutImage.Kind, Is.EqualTo("image-sample"));
            Assert.That(withoutImage.Image, Is.Null);
            Assert.That(withoutImage.ImageName, Is.Null);
            Assert.That(withoutImage.Video, Is.EqualTo("video-2.mp4"));

            BackdropSettings withoutVideo = BackdropRules.WithoutFile(settings, BackdropKind.Video, "video-2.mp4");
            Assert.That(withoutVideo.Kind, Is.EqualTo("image"), "Another kind's file going leaves the choice.");
            Assert.That(BackdropRules.CopyOf(withoutVideo, BackdropKind.Video), Is.Null);
        }

        [Test]
        public void AddedFiles_AreKept_AndOneCanBeChosenAgainOrRemoved()
        {
            var settings = BackdropRules.WithFile(null, BackdropKind.Image, "image-1.png", "sky.png");
            settings = BackdropRules.WithFile(settings, BackdropKind.Image, "image-2.png", "sea.png");
            settings = BackdropRules.WithFile(settings, BackdropKind.Image, "image-3.png", "town.png");
            Assert.That(BackdropRules.FilesOf(settings, BackdropKind.Image).Select(file => file.File), Is.EqualTo(new[] { "image-1.png", "image-2.png", "image-3.png" }));
            Assert.That(settings.Image, Is.EqualTo("image-3.png"), "The one just added shows.");

            BackdropSettings chosen = BackdropRules.WithChosenFile(BackdropRules.WithKind(settings, BackdropKind.ImageSample), BackdropKind.Image, "image-1.png");
            Assert.That(chosen.Kind, Is.EqualTo("image"));
            Assert.That(chosen.ImageName, Is.EqualTo("sky.png"));
            Assert.That(BackdropRules.WithChosenFile(settings, BackdropKind.Image, "image-9.png"), Is.Null);

            BackdropSettings otherRemoved = BackdropRules.WithoutFile(chosen, BackdropKind.Image, "image-2.png");
            Assert.That(otherRemoved.Image, Is.EqualTo("image-1.png"), "Removing another leaves the choice.");
            BackdropSettings chosenRemoved = BackdropRules.WithoutFile(chosen, BackdropKind.Image, "image-1.png");
            Assert.That(chosenRemoved.Kind, Is.EqualTo("image"));
            Assert.That(chosenRemoved.Image, Is.EqualTo("image-3.png"), "The newest of the rest.");
            Assert.That(settings.Images, Has.Count.EqualTo(3), "The settings given are not changed.");
        }

        [Test]
        public void APictureWrittenBeforeTheList_ReadsAsOneOfTheAddedFiles()
        {
            var settings = new BackdropSettings { Kind = "image", Image = "image-1.png", ImageName = "sky.png", Images = new List<BackdropFile> { new BackdropFile("image-2.png", "sea.png"), new BackdropFile("../x.png", "x"), new BackdropFile("image-2.png", "again") } };

            Assert.That(BackdropRules.FilesOf(settings, BackdropKind.Image).Select(file => file.Name), Is.EqualTo(new[] { "sea.png", "sky.png" }));
        }

        [Test]
        public void OnlyTheAppsCopiesThatAreNoLongerNamed_AreOrphans()
        {
            string image = "image-" + Guid.NewGuid().ToString("N") + ".png";
            string oldVideo = "video-" + Guid.NewGuid().ToString("N") + ".mp4";
            string keptImage = "image-" + Guid.NewGuid().ToString("N") + ".png";
            var settings = BackdropRules.WithFile(null, BackdropKind.Image, keptImage, "sea.png");
            settings = BackdropRules.WithFile(settings, BackdropKind.Image, image, "sky.png");

            var orphans = BackdropRules.Orphans(settings, new[] { image, keptImage, oldVideo, "notes.txt", "video-mine.mp4" });

            Assert.That(orphans, Is.EqualTo(new[] { oldVideo }), "An added picture not shown is kept.");
        }

        [Test]
        public void ChoosingAKind_KeepsTheOtherFiles()
        {
            var settings = BackdropRules.WithFile(null, BackdropKind.Image, "image-1.png", "sky.png");
            settings = BackdropRules.WithFile(settings, BackdropKind.Video, "video-2.mp4", "waves.mp4");
            settings = BackdropRules.WithKind(settings, BackdropKind.Image);

            Assert.That(settings.Kind, Is.EqualTo("image"));
            Assert.That(settings.Image, Is.EqualTo("image-1.png"));
            Assert.That(settings.ImageName, Is.EqualTo("sky.png"));
            Assert.That(settings.Video, Is.EqualTo("video-2.mp4"));
        }

        [Test]
        public void EveryMovingSample_HasItsShader()
        {
            foreach (string id in BackdropRules.VideoSampleIds)
            {
                Assert.That(Resources.Load<Shader>(BackdropRules.ShaderPathOf(id)), Is.Not.Null, id);
            }

            Assert.That(BackdropRules.SampleOrFirst(BackdropKind.VideoSample, "unknown"), Is.EqualTo(BackdropRules.VideoSampleIds[0]));
            Assert.That(BackdropRules.SampleOrFirst(BackdropKind.Image, "night"), Is.Null, "A kind without samples.");
        }

        [Test]
        public void EveryPictureSample_IsDrawnInItsOwnColors()
        {
            var tops = new System.Collections.Generic.HashSet<Color>();
            foreach (string id in BackdropRules.ImageSampleIds)
            {
                tops.Add(DefaultBackdrop.Gradient(1f, DefaultBackdrop.Palettes(id)));
            }

            Assert.That(tops, Has.Count.EqualTo(BackdropRules.ImageSampleIds.Count));
            Assert.That(DefaultBackdrop.Render(16, 9, DefaultBackdrop.Palettes(BackdropRules.ImageSampleIds[0])), Is.EqualTo(DefaultBackdrop.Render(16, 9)), "The first is the default picture.");
        }
    }

    public sealed class StageBackdropTests
    {
        private string _directory;
        private string _files;
        private GameObject _root;
        private FakeSource _game;
        private ManualClock _clock;
        private FrameLoop _loop;
        private StageService _stage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _files = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_files);
            _root = new GameObject("TestLayer");
            _game = new FakeSource("game");
            _clock = new ManualClock();
            _loop = new FrameLoop();
            _stage = Create();
        }

        [TearDown]
        public void TearDown()
        {
            _stage.Dispose();
            _game.Dispose();
            UnityEngine.Object.DestroyImmediate(_root);
            foreach (string directory in new[] { _directory, _files })
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        [Test]
        public void AtFirst_TheDefaultPictureIsShown()
        {
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(_stage.Backdrop.State.Value.ImageSample, Is.EqualTo("night"));
            Assert.That(_stage.BackdropMaterial.mainTexture, Is.Not.Null);
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
        }

        [Test]
        public void None_ShowsNothing_IsSaved_AndASampleComesBack()
        {
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.ImageSample, "pastel").Ok, Is.True);
            Assert.That(_stage.Backdrop.Use(BackdropKind.None).Ok, Is.True);
            Assert.That(_stage.BackdropObject.GetComponent<Renderer>().enabled, Is.False);

            _stage.ShutdownAsync(CancellationToken.None).Wait();
            _stage.Dispose();
            _stage = Create();
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.None));
            Assert.That(_stage.BackdropObject.GetComponent<Renderer>().enabled, Is.False);

            Assert.That(_stage.Backdrop.Use(BackdropKind.ImageSample).Ok, Is.True);
            Assert.That(_stage.Backdrop.State.Value.ImageSample, Is.EqualTo("pastel"), "The choice is kept.");
            Assert.That(_stage.BackdropObject.GetComponent<Renderer>().enabled, Is.True);
        }

        [Test]
        public async Task APicture_IsCopiedIntoTheProject_Shown_AndReadBackNextTime()
        {
            string picture = Picture("sky.png", 40, 10);

            CrudResult result = await _stage.Backdrop.AddFileAsync(BackdropKind.Image, picture);

            Assert.That(result.Ok, Is.True, result.Detail);
            BackdropState state = _stage.Backdrop.State.Value;
            Assert.That(state.Kind, Is.EqualTo(BackdropKind.Image));
            Assert.That(state.ImageName, Is.EqualTo("sky.png"));
            Assert.That(state.Problem, Is.EqualTo(BackdropProblem.None));
            Assert.That(_stage.BackdropMaterial.mainTexture.width, Is.EqualTo(40));
            Assert.That(_stage.BackdropMaterial.mainTextureScale.x, Is.LessThan(1f), "A wider picture than the quad is cut at its sides.");
            Assert.That(Directory.GetFiles(Path.Combine(_directory, BackdropRules.Folder)), Has.Length.EqualTo(1));

            Reopen();
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Image));
            Assert.That(_stage.BackdropMaterial.mainTexture.width, Is.EqualTo(40));
        }

        [Test]
        public async Task ANewPicture_IsKeptWithTheOld_AndEitherShowsWhenChosen()
        {
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("a.png", 8, 8));
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("b.png", 16, 8));

            Assert.That(Directory.GetFiles(Path.Combine(_directory, BackdropRules.Folder)), Has.Length.EqualTo(2));
            BackdropState state = _stage.Backdrop.State.Value;
            Assert.That(state.ImageName, Is.EqualTo("b.png"));
            Assert.That(_stage.BackdropMaterial.mainTexture.width, Is.EqualTo(16));

            Assert.That(_stage.Backdrop.UseFile(BackdropKind.Image, state.Images[0].File).Ok, Is.True);
            Assert.That(_stage.BackdropMaterial.mainTexture.width, Is.EqualTo(8));
            Assert.That(_stage.Backdrop.UseFile(BackdropKind.Image, "image-none.png").Error, Is.EqualTo(CrudError.NotFound));

            Reopen();
            Assert.That(_stage.Backdrop.State.Value.Images, Has.Count.EqualTo(2));
            Assert.That(_stage.Backdrop.State.Value.ImageName, Is.EqualTo("a.png"));
            Assert.That(File.Exists(Path.Combine(_files, "a.png")), Is.True, "The user's own file is never touched.");
        }

        [Test]
        public async Task AFileThatIsNotAPicture_IsRefused_AndLeavesNoCopy()
        {
            string broken = Path.Combine(_files, "broken.png");
            File.WriteAllText(broken, "not a picture");

            CrudResult result = await _stage.Backdrop.AddFileAsync(BackdropKind.Image, broken);

            Assert.That(result.Ok, Is.False);
            Assert.That(_stage.Backdrop.State.Value.Problem, Is.EqualTo(BackdropProblem.Unreadable));
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(Directory.GetFiles(Path.Combine(_directory, BackdropRules.Folder)), Is.Empty);
        }

        [Test]
        public async Task AWrongExtension_IsInvalid_BeforeAnythingIsCopied()
        {
            CrudResult result = await _stage.Backdrop.AddFileAsync(BackdropKind.Video, Picture("a.png", 4, 4));

            Assert.That(result.Error, Is.EqualTo(CrudError.Invalid));
            Assert.That(Directory.Exists(Path.Combine(_directory, BackdropRules.Folder)), Is.False);
        }

        [Test]
        public void APictureWithoutAFile_CannotBeChosen()
        {
            CrudResult result = _stage.Backdrop.Use(BackdropKind.Image);

            Assert.That(result.Error, Is.EqualTo(CrudError.NotFound));
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.ImageSample));
        }

        [Test]
        public void APictureSample_IsDrawn_AndSaved()
        {
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.ImageSample, "pastel").Ok, Is.True);

            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop pastel"));
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.ImageSample, "aurora").Error, Is.EqualTo(CrudError.Invalid), "A moving sample is not a picture sample.");
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.Image, "night").Error, Is.EqualTo(CrudError.Invalid));

            Reopen();
            Assert.That(_stage.Backdrop.State.Value.ImageSample, Is.EqualTo("pastel"));
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop pastel"));
        }

        [Test]
        public async Task RemovingThePicture_DeletesTheCopy_ShowsTheSample_AndLeavesTheUsersFile()
        {
            string picture = Picture("sky.png", 40, 10);
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, picture);

            CrudResult removed = _stage.Backdrop.RemoveFile(BackdropKind.Image, _stage.Backdrop.State.Value.Image);

            Assert.That(removed.Ok, Is.True, removed.Detail);
            BackdropState state = _stage.Backdrop.State.Value;
            Assert.That(state.Kind, Is.EqualTo(BackdropKind.ImageSample));
            Assert.That(state.ImageName, Is.Null);
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
            Assert.That(Directory.GetFiles(Path.Combine(_directory, BackdropRules.Folder)), Is.Empty);
            Assert.That(File.Exists(picture), Is.True, "The user's own file is never touched.");
            Assert.That(_stage.Backdrop.RemoveFile(BackdropKind.Image, "image-none.png").Error, Is.EqualTo(CrudError.NotFound));

            Reopen();
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.ImageSample));
        }

        [Test]
        public async Task ACopyLeftBehind_IsDeletedAtTheNextStart()
        {
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("sky.png", 8, 8));
            string folder = Path.Combine(_directory, BackdropRules.Folder);
            string left = Path.Combine(folder, "video-" + Guid.NewGuid().ToString("N") + ".mp4");
            string mine = Path.Combine(folder, "notes.txt");
            File.WriteAllText(left, "a video that was still open");
            File.WriteAllText(mine, "not the app's");

            Reopen();
            await _stage.PruneTask;

            Assert.That(File.Exists(left), Is.False);
            Assert.That(File.Exists(mine), Is.True, "Only the app's copies are deleted.");
            Assert.That(Directory.GetFiles(folder, "image-*"), Has.Length.EqualTo(1), "The picture in use stays.");
        }

        [Test]
        public void AMovingSample_DrawsWithItsShader_AndIsSaved()
        {
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.VideoSample, "stars").Ok, Is.True);

            Assert.That(_stage.BackdropMaterial.shader.name, Is.EqualTo("VirtualVessel/Backdrop/Stars"));
            Assert.That(_stage.Backdrop.State.Value.VideoSample, Is.EqualTo("stars"));
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.VideoSample, "fireworks").Error, Is.EqualTo(CrudError.Invalid));

            Reopen();
            Assert.That(_stage.BackdropMaterial.shader.name, Is.EqualTo("VirtualVessel/Backdrop/Stars"));
            Assert.That(_stage.Backdrop.Use(BackdropKind.ImageSample).Ok, Is.True);
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
        }

        [Test]
        public async Task TheBackdropsOfOtherScenes_StayReady_AndAreReadAheadAtStart()
        {
            Assert.That(_stage.Backdrop.UseSample(BackdropKind.ImageSample, "pastel").Ok, Is.True);
            Texture pastel = _stage.BackdropMaterial.mainTexture;
            string second = _stage.Scenes.Add("B").Value.Id;
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("sky.png", 40, 10));
            Texture sky = _stage.BackdropMaterial.mainTexture;
            string skyKey = BackdropPictures.FileKey(_stage.Backdrop.State.Value.Image);

            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That(_stage.BackdropMaterial.mainTexture, Is.SameAs(pastel), "Not drawn again.");
            _stage.Scenes.Use(second);
            Assert.That(_stage.BackdropMaterial.mainTexture, Is.SameAs(sky), "Not read again.");
            _stage.Scenes.Use(SceneRules.FirstId);

            Reopen();
            await _stage.BackdropPictures.Reading;
            Assert.That(_stage.BackdropPictures.Has(skyKey), Is.True, "The scene not shown yet.");

            Assert.That(_stage.Scenes.Delete(second).Ok, Is.True);
            Assert.That(_stage.BackdropPictures.Has(skyKey), Is.False, "No scene shows it.");
        }

        [Test]
        public async Task APictureNoLongerNeededWhileItIsRead_IsNotKept()
        {
            string sunset = BackdropPictures.SampleKey("sunset");
            string pastel = BackdropPictures.SampleKey("pastel");
            using var pictures = new BackdropPictures(_files, null);
            pictures.Keep(new[] { sunset, pastel });
            pictures.Keep(new[] { pastel });
            await pictures.Reading;
            Assert.That((pictures.Has(sunset), pictures.Has(pastel)), Is.EqualTo((false, true)));
        }

        [Test]
        public void APictureWhoseCopyIsGone_ShowsTheDefault_WithAProblem()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, StageSettings.FileName), "{\"schemaVersion\": 1, \"backdrop\": {\"kind\": \"image\", \"image\": \"image-gone.png\", \"imageName\": \"sky.png\"}}");

            Reopen();

            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Image), "The choice is kept, for when the file comes back.");
            Assert.That(_stage.Backdrop.State.Value.Problem, Is.EqualTo(BackdropProblem.StorageFailed));
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
        }

        private string Picture(string name, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                string path = Path.Combine(_files, name);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                return path;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private void Reopen()
        {
            _clock.Advance(0.5);
            _loop.Tick(null);
            _stage.ShutdownAsync(CancellationToken.None).Wait();
            _stage.Dispose();
            _stage = Create();
        }

        private StageService Create()
        {
            var stage = new StageService(new FakeSources(_game), new FakeOutput(_root.transform), _loop, StageService.CreateStore(_directory, new UtcSystemClock()), _clock, null);
            stage.InitializeAsync(CancellationToken.None).Wait();
            return stage;
        }
    }
}
