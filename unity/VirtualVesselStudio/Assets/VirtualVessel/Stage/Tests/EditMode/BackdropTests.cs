using System;
using System.IO;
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
        [TestCase("a.png", BackdropKind.Animated, false)]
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
        public void APictureOrVideoWithoutItsFile_ShowsTheDefault()
        {
            Assert.That(BackdropRules.ShownKind(null), Is.EqualTo(BackdropKind.Default));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "image" }), Is.EqualTo(BackdropKind.Default));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "video", Video = "../x.mp4" }), Is.EqualTo(BackdropKind.Default));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "image", Image = "image-1.png" }), Is.EqualTo(BackdropKind.Image));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "animated" }), Is.EqualTo(BackdropKind.Animated));
            Assert.That(BackdropRules.ShownKind(new BackdropSettings { Kind = "hologram" }), Is.EqualTo(BackdropKind.Default), "A kind of a later version.");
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
        public void EveryMovingPicture_HasItsShader()
        {
            foreach (string id in BackdropRules.AnimatedIds)
            {
                Assert.That(Resources.Load<Shader>(BackdropRules.ShaderPathOf(id)), Is.Not.Null, id);
            }

            Assert.That(BackdropRules.AnimatedIdOrFirst("unknown"), Is.EqualTo(BackdropRules.AnimatedIds[0]));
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
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Default));
            Assert.That(_stage.BackdropMaterial.mainTexture, Is.Not.Null);
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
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
        public async Task ANewPicture_ReplacesTheOldCopy()
        {
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("a.png", 8, 8));
            await _stage.Backdrop.AddFileAsync(BackdropKind.Image, Picture("b.png", 16, 8));

            Assert.That(Directory.GetFiles(Path.Combine(_directory, BackdropRules.Folder)), Has.Length.EqualTo(1));
            Assert.That(_stage.Backdrop.State.Value.ImageName, Is.EqualTo("b.png"));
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
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Default));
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
            Assert.That(_stage.Backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Default));
        }

        [Test]
        public void AMovingPicture_DrawsWithItsShader_AndIsSaved()
        {
            Assert.That(_stage.Backdrop.UseAnimated("stars").Ok, Is.True);

            Assert.That(_stage.BackdropMaterial.shader.name, Is.EqualTo("VirtualVessel/Backdrop/Stars"));
            Assert.That(_stage.Backdrop.State.Value.AnimatedId, Is.EqualTo("stars"));
            Assert.That(_stage.Backdrop.UseAnimated("fireworks").Error, Is.EqualTo(CrudError.Invalid));

            Reopen();
            Assert.That(_stage.BackdropMaterial.shader.name, Is.EqualTo("VirtualVessel/Backdrop/Stars"));
            Assert.That(_stage.Backdrop.Use(BackdropKind.Default).Ok, Is.True);
            Assert.That(_stage.BackdropMaterial.mainTexture.name, Is.EqualTo("StageBackdrop"));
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
