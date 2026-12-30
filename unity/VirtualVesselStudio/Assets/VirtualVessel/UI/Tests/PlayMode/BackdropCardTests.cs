using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The backdrop Card on the setup screen's Stage page (setup.md 20).</summary>
    public sealed class BackdropCardTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeBackdrop _backdrop;
        private FakeFiles _files;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _backdrop = new FakeBackdrop();
            _files = new FakeFiles();
            _host = new GameObject(nameof(BackdropCardTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices
            {
                Backdrop = _backdrop,
                FileDialog = _files,
            }));
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_host);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [Test]
        public void ProblemsAndKinds_HaveTheirTexts()
        {
            Assert.That(BackdropCard.ProblemKey(BackdropProblem.None), Is.Null);
            foreach (BackdropProblem problem in new[] { BackdropProblem.Unreadable, BackdropProblem.TooLarge, BackdropProblem.StorageFailed })
            {
                Assert.That(BackdropCard.ProblemKey(problem), Is.Not.Null, problem.ToString());
            }

            Assert.That(BackdropCard.NeedsFile(default, BackdropKind.Image), Is.True);
            Assert.That(BackdropCard.NeedsFile(new BackdropState(BackdropKind.ImageSample, "sky.png", null, "night", "aurora", BackdropProblem.None), BackdropKind.Image), Is.False);
            Assert.That(BackdropCard.NeedsFile(default, BackdropKind.VideoSample), Is.False);
        }

        [UnityTest]
        public IEnumerator AtFirst_TheDefaultSampleIsChosen_AndOnlyItsRowShows()
        {
            BackdropCard card = Open();
            yield return null;

            Assert.That(card.Kind.value, Is.EqualTo("image-sample"));
            Assert.That(card.ImageSampleChoice.value, Is.EqualTo("night"));
            Assert.That(card.ImageSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.ImageRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.VideoRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.VideoSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.Problem.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator ChoosingAPicture_WithoutOne_OpensTheFilePicker_AndCancellingGoesBack()
        {
            BackdropCard card = Open();
            yield return null;

            _files.Path = null;
            card.Kind.value = "image";
            yield return null;

            Assert.That(_files.Opened, Is.EqualTo(1));
            Assert.That(_files.Extensions, Is.EquivalentTo(BackdropRules.ImageExtensions));
            Assert.That(card.Kind.value, Is.EqualTo("image-sample"), "Nothing was picked, so the sample stays.");
            Assert.That(_backdrop.Added, Is.Empty);
        }

        [UnityTest]
        public IEnumerator APickedPicture_IsAdded_AndItsNameShows()
        {
            BackdropCard card = Open();
            yield return null;

            _files.Path = "C:/pictures/sky.png";
            card.Kind.value = "image";
            yield return null;

            Assert.That(_backdrop.Added.Single(), Is.EqualTo((BackdropKind.Image, "C:/pictures/sky.png")));
            Assert.That(card.Kind.value, Is.EqualTo("image"));
            Assert.That(card.ImageRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.ImageName.text, Is.EqualTo("sky.png"));

            card.Kind.value = "image-sample";
            card.Kind.value = "image";
            yield return null;
            Assert.That(_files.Opened, Is.EqualTo(1), "The picture already picked is shown again without picking.");
            Assert.That(_backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Image));
        }

        [UnityTest]
        public IEnumerator ASample_IsChosenFromItsList()
        {
            BackdropCard card = Open();
            card.ImageSampleChoice.value = "pastel";
            yield return null;
            Assert.That(_backdrop.State.Value.ImageSample, Is.EqualTo("pastel"));

            card.Kind.value = "video-sample";
            yield return null;

            Assert.That(card.VideoSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.ImageSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            card.VideoSampleChoice.value = "stars";
            yield return null;

            Assert.That(_backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.VideoSample));
            Assert.That(_backdrop.State.Value.VideoSample, Is.EqualTo("stars"));
            Assert.That(_files.Opened, Is.Zero);
        }

        [UnityTest]
        public IEnumerator APickedPicture_CanBeRemoved_AndTheSampleShowsAgain()
        {
            BackdropCard card = Open();
            yield return null;
            Assert.That(card.RemoveImage.enabledSelf, Is.False, "Nothing to remove yet.");

            _files.Path = "C:/pictures/sky.png";
            card.Kind.value = "image";
            yield return null;
            Assert.That(card.RemoveImage.enabledSelf, Is.True);

            Submit(card.RemoveImage);
            yield return null;

            Assert.That(_backdrop.Removed.Single(), Is.EqualTo(BackdropKind.Image));
            Assert.That(card.Kind.value, Is.EqualTo("image-sample"));
            Assert.That(card.ImageSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        }

        [UnityTest]
        public IEnumerator AProblem_ShowsWithItsText()
        {
            BackdropCard card = Open();
            _backdrop.Set(new BackdropState(BackdropKind.Image, "sky.png", null, "night", "aurora", BackdropProblem.StorageFailed));
            yield return null;

            Assert.That(card.Problem.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.Problem.TextKey, Is.EqualTo(BackdropStrings.ProblemStorage));
        }

        private static void Submit(VisualElement button)
        {
            using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        private BackdropCard Open()
        {
            _root.Shell.Open("setup");
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.StagePage;
            return screen.PageAt(SetupScreen.StagePage).Q<BackdropCard>();
        }

        internal sealed class FakeBackdrop : IStageBackdrop
        {
            private readonly ObservableValue<BackdropState> _state;

            public FakeBackdrop()
                : this(new BackdropState(BackdropKind.ImageSample, null, null, "night", "aurora", BackdropProblem.None))
            {
            }

            public FakeBackdrop(BackdropState state)
            {
                _state = new ObservableValue<BackdropState>(state);
            }

            public List<(BackdropKind, string)> Added { get; } = new List<(BackdropKind, string)>();

            public List<BackdropKind> Removed { get; } = new List<BackdropKind>();

            public IReadOnlyObservable<BackdropState> State => _state;

            public void Set(BackdropState state)
            {
                _state.Set(state);
            }

            public Task<CrudResult> AddFileAsync(BackdropKind kind, string path)
            {
                Added.Add((kind, path));
                BackdropState now = _state.Value;
                string name = Path.GetFileName(path);
                _state.Set(new BackdropState(kind, kind == BackdropKind.Image ? name : now.ImageName, kind == BackdropKind.Video ? name : now.VideoName, now.ImageSample, now.VideoSample, BackdropProblem.None));
                return Task.FromResult(CrudResult.Success);
            }

            public CrudResult Use(BackdropKind kind)
            {
                BackdropState now = _state.Value;
                _state.Set(new BackdropState(kind, now.ImageName, now.VideoName, now.ImageSample, now.VideoSample, BackdropProblem.None));
                return CrudResult.Success;
            }

            public CrudResult UseSample(BackdropKind kind, string id)
            {
                BackdropState now = _state.Value;
                bool image = kind == BackdropKind.ImageSample;
                _state.Set(new BackdropState(kind, now.ImageName, now.VideoName, image ? id : now.ImageSample, image ? now.VideoSample : id, BackdropProblem.None));
                return CrudResult.Success;
            }

            public CrudResult RemoveFile(BackdropKind kind)
            {
                Removed.Add(kind);
                BackdropState now = _state.Value;
                BackdropKind shown = now.Kind == kind ? BackdropKind.ImageSample : now.Kind;
                _state.Set(new BackdropState(shown, kind == BackdropKind.Image ? null : now.ImageName, kind == BackdropKind.Video ? null : now.VideoName, now.ImageSample, now.VideoSample, BackdropProblem.None));
                return CrudResult.Success;
            }
        }

        private sealed class FakeFiles : IFileDialog
        {
            public string Path { get; set; }

            public int Opened { get; private set; }

            public IReadOnlyList<string> Extensions { get; private set; }

            public Task<string> OpenAsync(FileDialogOptions options)
            {
                Opened++;
                Extensions = options.Filters.Single().Extensions;
                return Task.FromResult(Path);
            }

            public Task<string> PickFolderAsync(string title)
            {
                return Task.FromResult<string>(null);
            }
        }
    }
}
