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
using VirtualVessel.UI.Controls;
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
                StreamPreview = new LiveSetupPanelTests.BlankPreview(),
                StreamParts = new FakeStreamParts(),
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
            Assert.That(BackdropCard.NeedsFile(new BackdropState(BackdropKind.ImageSample, "sky.png", null, "night", "aurora", BackdropProblem.None, new[] { new BackdropFile("image-1.png", "sky.png") }), BackdropKind.Image), Is.False);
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
            Assert.That(card.ImageFile.DisplayedText, Is.EqualTo("sky.png"));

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

            card.Kind.value = "none";
            yield return null;
            Assert.That(_backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.None));
            Assert.That(card.Kind.DisplayedText, Is.EqualTo("なし"));
            Assert.That(new[] { card.ImageSampleRow, card.VideoSampleRow, card.ImageRow, card.VideoRow }.All(row => row.resolvedStyle.display == DisplayStyle.None), Is.True, "Nothing more to choose.");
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

            Assert.That(_backdrop.Removed.Single().Item1, Is.EqualTo(BackdropKind.Image));
            Assert.That(card.Kind.value, Is.EqualTo("image-sample"));
            Assert.That(card.ImageSampleRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        }

        [UnityTest]
        public IEnumerator AddedPictures_AreKept_AndOneCanBeChosenAgain()
        {
            BackdropCard card = Open();
            yield return null;

            _files.Path = "C:/pictures/sky.png";
            card.Kind.value = "image";
            yield return null;
            _files.Path = "C:/pictures/sea.png";
            Submit(card.ChooseImage);
            yield return null;

            Assert.That(_backdrop.State.Value.Images.Select(file => file.Name), Is.EqualTo(new[] { "sky.png", "sea.png" }));
            Assert.That(card.ImageFile.DisplayedText, Is.EqualTo("sea.png"), "The one just added shows.");

            card.ImageFile.value = _backdrop.State.Value.Images[0].File;
            yield return null;
            Assert.That(_backdrop.State.Value.ImageName, Is.EqualTo("sky.png"));

            // Removing the chosen one chooses the other; the kind stays.
            Submit(card.RemoveImage);
            yield return null;
            Assert.That(_backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Image));
            Assert.That(card.ImageFile.DisplayedText, Is.EqualTo("sea.png"));
        }

        [Test]
        public void TheSameNameTwice_IsToldApartByItsPlace()
        {
            IReadOnlyList<SelectChoice> choices = BackdropCard.FileChoices(new[] { new BackdropFile("image-1.png", "sky.png"), new BackdropFile("image-2.png", "sea.png"), new BackdropFile("image-3.png", "sky.png") });
            Assert.That(choices.Select(choice => choice.Id), Is.EqualTo(new[] { "image-1.png", "image-2.png", "image-3.png" }));
            Assert.That(choices.Select(choice => choice.Resolve(null)), Is.EqualTo(new[] { "sky.png (1)", "sea.png", "sky.png (2)" }));
        }

        [UnityTest]
        public IEnumerator AProblem_ShowsWithItsText()
        {
            BackdropCard card = Open();
            _backdrop.Set(BackdropRules.WithFile(null, BackdropKind.Image, "image-1.png", "sky.png"), BackdropProblem.StorageFailed);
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
            _root.Shell.Open("stream-screen");
            return _root.Shell.Host.GetPage("stream-screen").Q<BackdropCard>();
        }

        /// <summary>The backdrop's rules over settings in memory, without files or a quad.</summary>
        internal sealed class FakeBackdrop : IStageBackdrop
        {
            private readonly ObservableValue<BackdropState> _state;
            private BackdropSettings _settings;
            private BackdropProblem _problem;
            private int _copies;

            public FakeBackdrop()
                : this(null)
            {
            }

            public FakeBackdrop(BackdropSettings settings, BackdropProblem problem = BackdropProblem.None)
            {
                _settings = settings;
                _problem = problem;
                _state = new ObservableValue<BackdropState>(StateOf());
            }

            public List<(BackdropKind, string)> Added { get; } = new List<(BackdropKind, string)>();

            public List<(BackdropKind, string)> Removed { get; } = new List<(BackdropKind, string)>();

            public IReadOnlyObservable<BackdropState> State => _state;

            public void Set(BackdropSettings settings, BackdropProblem problem)
            {
                _settings = settings;
                _problem = problem;
                _state.Set(StateOf());
            }

            public Task<CrudResult> AddFileAsync(BackdropKind kind, string path)
            {
                Added.Add((kind, path));
                Change(BackdropRules.WithFile(_settings, kind, $"{BackdropRules.KindId(kind)}-{++_copies}{Path.GetExtension(path)}", Path.GetFileName(path)));
                return Task.FromResult(CrudResult.Success);
            }

            public CrudResult Use(BackdropKind kind)
            {
                Change(BackdropRules.WithKind(_settings, kind));
                return CrudResult.Success;
            }

            public CrudResult UseSample(BackdropKind kind, string id)
            {
                Change(BackdropRules.WithSample(_settings, kind, id));
                return CrudResult.Success;
            }

            public CrudResult UseFile(BackdropKind kind, string copyName)
            {
                BackdropSettings next = BackdropRules.WithChosenFile(_settings, kind, copyName);
                if (next == null)
                {
                    return CrudResult.Fail(CrudError.NotFound, copyName);
                }

                Change(next);
                return CrudResult.Success;
            }

            public CrudResult RemoveFile(BackdropKind kind, string copyName)
            {
                Removed.Add((kind, copyName));
                Change(BackdropRules.WithoutFile(_settings, kind, copyName));
                return CrudResult.Success;
            }

            private void Change(BackdropSettings next)
            {
                _settings = next;
                _problem = BackdropProblem.None;
                _state.Set(StateOf());
            }

            private BackdropState StateOf()
            {
                return new BackdropState(
                    BackdropRules.ShownKind(_settings),
                    _settings?.ImageName,
                    _settings?.VideoName,
                    BackdropRules.ImageSampleOf(_settings),
                    BackdropRules.VideoSampleOf(_settings),
                    _problem,
                    BackdropRules.FilesOf(_settings, BackdropKind.Image),
                    BackdropRules.FilesOf(_settings, BackdropKind.Video),
                    BackdropRules.CopyOf(_settings, BackdropKind.Image),
                    BackdropRules.CopyOf(_settings, BackdropKind.Video));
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
