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
using UnityEngine.UIElements;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.UI.Tests
{
    /// <summary>
    /// The stream screen editor in windows of many heights (docs/&lt;lang&gt;/ui/screens/stream-screen.md 2). The preview's
    /// height follows its width, so a scroll bar that takes width made the layout go back and forth ("Layout update failed
    /// to stabilize", the user's report, 2026-12-30). An error logged by the panel fails a test.
    /// </summary>
    public sealed class StreamScreenLayoutTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private RenderTexture _window;
        private AvatarLikeSource _avatar;
        private FakeStageScenes _scenes;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _avatar = new AvatarLikeSource();
            _scenes = FakeStageScenes.Samples();
            _host = new GameObject(nameof(StreamScreenLayoutTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { StreamPreview = new LiveSetupPanelTests.BlankPreview(), FrameSources = new IFrameSource[] { _avatar }, StreamParts = new FakeStreamParts(), Scenes = _scenes, Shortcuts = new FakeSceneKeys(), Transitions = FakeStageTransitions.Samples(), Backdrop = new BackdropCardTests.FakeBackdrop(BackdropRules.WithFile(null, BackdropKind.Image, "image-1.png", "a-long-name-of-a-picture-of-the-sea.png")) }));
            _root.Settings.SetLanguage("ja");
            _root.Panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _root.Panel.scale = 1f;
            _root.Shell.Open("stream-screen");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            _root.Panel.targetTexture = null;
            UnityEngine.Object.Destroy(_host);
            UnityEngine.Object.Destroy(_window);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private StreamScreenEditor Editor => (StreamScreenEditor)_root.Shell.Host.GetScreen("stream-screen");

        [UnityTest]
        public IEnumerator TheLayoutSettles_AtAnyHeight([Values("stream-screen", "live")] string screen, [Values(1024, 1536)] int width)
        {
            _root.Shell.Open(screen);
            for (int height = 600; height <= 1300; height += 7)
            {
                Resize(width, height);
                yield return null;
            }

            Resize(width, 640);
            yield return null;
            yield return null;
            var page = (ScrollView)_root.Shell.Host.GetPage(screen);
            if (screen == "live")
            {
                Assert.That(page.verticalScroller.highValue, Is.LessThan(1f), "The live screen never scrolls (the user's request, 2026-12-31).");
            }
        }

        [UnityTest]
        public IEnumerator OnlyTheColumnScrolls_AndThePreviewStaysInView([Values(620, 900)] int height)
        {
            Resize(1536, height);
            yield return null;
            Editor.Parts.AddTelop.SetEnabled(true);
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = Editor.Parts.AddTelop;
                Editor.Parts.AddTelop.SendEvent(submit);
            }

            yield return null;
            yield return null;
            var page = (ScrollView)_root.Shell.Host.GetPage("stream-screen");
            var side = Editor.Q<ScrollView>(className: StreamScreenEditor.SideClass);
            Assert.That(page.verticalScroller.highValue, Is.LessThan(1f), "The page has nothing to scroll.");
            Assert.That(side.verticalScroller.highValue, Is.GreaterThan(100f), "The settings do.");
            Assert.That(side.worldBound.yMax, Is.LessThanOrEqualTo(height));

            Rect preview = Editor.Placement.Preview.worldBound;
            side.ScrollTo(Editor.Parts.RemoveButton);
            yield return null;
            Assert.That(Editor.Placement.Preview.worldBound, Is.EqualTo(preview), "The preview stays.");
            Assert.That(Editor.UndoButton.worldBound.yMax, Is.LessThan(height), "With what is under it.");
            Assert.That(Editor.Parts.RemoveButton.worldBound.yMax, Is.LessThan(height), "The last control can be reached.");
        }

        [UnityTest]
        public IEnumerator ThePreview_IsAsWideAsItsColumn_WithSeveralScenes()
        {
            Resize(1024, 768);
            yield return null;
            yield return null;
            float preview = Editor.Placement.Preview.Overlay.worldBound.width;
            Assert.That(preview, Is.EqualTo(Editor.Placement.Preview.parent.worldBound.width).Within(2f), "No height is missing for it (the user's request, 2026-12-31).");
            Assert.That(Editor.RedoButton.worldBound.xMax, Is.EqualTo(Editor.Placement.Preview.parent.worldBound.xMax).Within(2f), "At the end of the line with the numbers.");
        }

        [UnityTest]
        public IEnumerator AnAddedScene_OpensItsSettings_InView()
        {
            Resize(1536, 900);
            yield return null;
            yield return null;
            Assert.That(Editor.Scenes.Settings.Expanded, Is.False, "Not in the way of the scene's contents.");
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = Editor.Scenes.AddButton;
                Editor.Scenes.AddButton.SendEvent(submit);
            }

            yield return new WaitForSeconds(0.2f);
            Assert.That(Editor.Scenes.Settings.Expanded, Is.True, "A new scene wants a name.");
            Assert.That(Editor.Scenes.NameInput.worldBound.yMax, Is.LessThan(900f));
            Assert.That(Editor.Scenes.NameInput.worldBound.yMin, Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator TheColumn_HasTheSceneFirst_ThenWhatIsOnIt_ThenWhatScenesShare()
        {
            Resize(1536, 900);
            yield return null;
            yield return null;
            float[] tops = new VisualElement[] { Editor.Scenes.Buttons, Editor.Scenes.Settings, Editor.Scenes.Contents, Editor.Q<BackdropCard>(), Editor.Parts, Editor.Placement.Layers, Editor.Shared, Editor.Transitions }.Select(part => part.worldBound.yMin).ToArray();
            Assert.That(tops, Is.Ordered.Ascending);
            Assert.That(Editor.Shared.Label.text, Is.EqualTo("全シーン共通の設定"));
            Assert.That(Editor.Placement.Preview.worldBound.yMin, Is.LessThanOrEqualTo(Editor.Scenes.worldBound.yMin + 1f), "Nothing is over the preview.");
        }

        [UnityTest]
        public IEnumerator APartsSettings_OpenFromTheList_WithTheNameAtTheTop_AndCloseAgain([Values(1536, 800)] int width)
        {
            Resize(width, 900);
            yield return null;
            foreach (ActionButton add in new[] { Editor.Parts.AddTelop, Editor.Parts.AddClock })
            {
                Press(add);
                yield return null;
            }

            SavedPartsPanel.Row telop = Editor.Parts.Saved.Rows[0];
            Editor.Placement.Canvas.Select(null);
            Editor.Q<ScrollView>(className: StreamScreenEditor.SideClass).scrollOffset = Vector2.zero;
            yield return null;
            Press(telop.SettingsButton);
            yield return new WaitForSeconds(0.2f);
            Assert.That(Editor.Parts.Selected.SavedId, Is.EqualTo(telop.Item.Id));
            Assert.That(Editor.Placement.Canvas.Selected.Id, Is.EqualTo(Editor.Parts.Selected.Id), "Selected on the preview too.");
            ScrollView scrolls = width > StreamScreenEditor.StackedWidth ? Editor.Q<ScrollView>(className: StreamScreenEditor.SideClass) : Editor.GetFirstAncestorOfType<ScrollView>();
            Assert.That(Editor.Parts.NameInput.worldBound.yMin - scrolls.contentViewport.worldBound.yMin, Is.InRange(0f, 16f), "The settings start at the top.");
            Assert.That(telop.SettingsButton.TextKey, Is.EqualTo(StreamPartsStrings.SavedSettingsClose));

            Press(telop.SettingsButton);
            yield return null;
            Assert.That(Editor.Parts.Selected, Is.Null);
            Assert.That(telop.SettingsButton.TextKey, Is.EqualTo(StreamPartsStrings.SavedSettings));

            Press(telop.ShowButton);
            yield return null;
            Assert.That(telop.SettingsButton.enabledSelf, Is.False, "Off the stream, its changes could not be seen.");
        }

        private static void Press(ActionButton button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator TheBackdrop_FitsTheColumn_ApartFromItsNeighbors()
        {
            Resize(1536, 900);
            yield return null;
            yield return null;
            var card = Editor.Q<BackdropCard>();
            float right = card.worldBound.xMax;
            foreach (VisualElement control in new VisualElement[] { card.Kind, card.ImageFile, card.ChooseImage, card.RemoveImage })
            {
                Assert.That(control.worldBound.xMax, Is.LessThan(right), control.GetType().Name);
            }

            Assert.That(card.worldBound.yMin, Is.GreaterThan(card.parent[0].worldBound.yMax + 8f), "Room above it.");
        }

        [UnityTest]
        public IEnumerator AFrameReachingPastTheStream_KeepsItsHandlesInside()
        {
            Resize(1536, 900);
            Editor.Placement.Canvas.Select(_avatar);
            yield return null;
            yield return null;
            Rect stream = Editor.Placement.Preview.Overlay.worldBound;
            Editor.Placement.Canvas.Query(className: MediaFrame.HandleClass).ForEach(handle =>
            {
                Vector2 center = handle.worldBound.center;
                Assert.That(center.y, Is.InRange(stream.yMin - 1f, stream.yMax + 1f));
            });
        }

        private void Resize(int width, int height)
        {
            RenderTexture earlier = _window;
            _window = new RenderTexture(width, height, 24);
            _root.Panel.targetTexture = _window;
            UnityEngine.Object.Destroy(earlier);
        }

        /// <summary>A frame reaching far past the stream's top and bottom, as the avatar's does.</summary>
        private sealed class AvatarLikeSource : IFrameSource
        {
            private readonly ObservableValue<FrameLayout> _layout = new ObservableValue<FrameLayout>(FrameLayout.Create(new NormalizedRect(0.23, -0.15, 0.42, 1.5)).WithAllowOutside(true));

            public string Id => "avatar";

            public string NameKey => null;

            public IReadOnlyObservable<string> DisplayName { get; } = new ObservableValue<string>("avatar");

            public IReadOnlyObservable<bool> Visible { get; } = new ObservableValue<bool>(true);

            public double SourceAspect => 1;

            public Texture Video => null;

            public IReadOnlyObservable<FrameLayout> Layout => _layout;

            public bool CanCrop => false;

            public void PreviewLayout(FrameLayout layout)
            {
            }

            public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
            {
                _layout.Value = layout;
                return Task.CompletedTask;
            }
        }
    }
}
