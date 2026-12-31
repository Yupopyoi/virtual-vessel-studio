using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Capture;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Credits;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Preview;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The live and setup screens inside the real UI root (docs/&lt;lang&gt;/ui/screens/).</summary>
    public sealed class LiveSetupPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeDeviceSource _game;
        private FakePointerSource _sub;
        private FakeDeviceSource _camera;
        private FakeTracking _tracking;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _game = new FakeDeviceSource("game", CaptureSourceKind.GameCapture);
            _sub = new FakePointerSource("subscreen", CaptureSourceKind.SubScreenCapture);
            _camera = new FakeDeviceSource(CaptureService.TrackingCameraId, CaptureSourceKind.Camera);
            _tracking = new FakeTracking();
            _host = new GameObject(nameof(LiveSetupPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Captures = new FakeSources(_game, _sub, _camera), Tracking = _tracking, Credits = new FakeCredits() }));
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

        [UnityTest]
        public IEnumerator Setup_HasACardPerSource_AboveTheAppSettings()
        {
            _root.Shell.Open("setup");
            yield return null;

            var cards = _root.Content.Query<CaptureSourceCard>().ToList();
            Assert.That(cards.Count, Is.EqualTo(2), "The tracking camera has no capture Card of its own.");
            Assert.That(cards[0].Pointer, Is.Null, "A capture board has no cursor.");
            Assert.That(cards[1].Pointer, Is.Not.Null);
            Assert.That(_root.Content.Q<AppSettingsCard>(), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator Setup_ShowsOnePageAtATime_AndRemembersIt()
        {
            _root.Shell.Open("setup");
            yield return null;
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            CaptureSourceCard capture = screen.Q<CaptureSourceCard>();
            Assert.That(screen.Tabs.value, Is.EqualTo(SetupScreen.QuickPage), "The quick settings first (user's request, 2026-12-26).");
            Assert.That(screen.PageAt(SetupScreen.QuickPage).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(capture.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            screen.Tabs.value = SetupScreen.VideoPage;
            yield return null;
            Assert.That(capture.resolvedStyle.width, Is.GreaterThan(0f));
            Assert.That(screen.PageAt(SetupScreen.AvatarPage).resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "The avatar page, with its tabs.");

            // Measured on the real styles: everything on a page keeps M (16px) from the next, whichever module built it.
            // The page index, then the two capture Cards.
            List<VisualElement> items = capture.parent.Children().ToList();
            Assert.That(items.Count, Is.EqualTo(3));
            Assert.That(items[0], Is.InstanceOf<PageIndex>());
            Assert.That(items[2].worldBound.yMin - items[1].worldBound.yMax, Is.EqualTo(16f).Within(0.5f));

            screen.Tabs.value = SetupScreen.AvatarPage;
            yield return null;
            Assert.That(capture.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("avatar-registration"), "Registering first: an avatar is registered before it is set.");

            // The avatar page's own tabs, one at a time too; the open one is remembered.
            Assert.That(screen.AvatarTabs.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            screen.AvatarTabs.value = SetupScreen.AvatarInUseTab;
            yield return null;
            Assert.That(screen.Q<TrackingCard>().parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("avatar"));
            screen.AvatarTabs.value = SetupScreen.MascotTab;
            yield return null;
            Assert.That(screen.AvatarTabAt(SetupScreen.AvatarInUseTab).resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "The avatar's settings are on their own tab.");
            Assert.That(screen.AvatarTabAt(SetupScreen.MascotTab).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("mascot"));
            screen.AvatarTabs.value = SetupScreen.AvatarRegistrationTab;
            yield return null;
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("avatar-registration"));
            screen.Tabs.value = SetupScreen.OutputPage;
            yield return null;
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("output"));
            screen.Tabs.value = SetupScreen.AvatarPage;
            yield return null;
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("avatar-registration"), "Back on the avatar page, at the tab left open.");
        }

        [UnityTest]
        public IEnumerator EverySettingRow_IsExplainedBehindAHelpHint_NotInLinesUnderIt()
        {
            _root.Shell.Open("setup");
            yield return null;
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");

            List<SettingRow> rows = screen.Query<SettingRow>().ToList();
            Assert.That(rows.Count, Is.GreaterThan(10));
            Assert.That(rows.Where(row => string.IsNullOrEmpty(row.HelpKey)).Select(row => row.NameKey), Is.Empty);
            Assert.That(rows.Where(row => !string.IsNullOrEmpty(row.DescriptionKey)).Select(row => row.NameKey), Is.Empty, "Only notes for a situation go under a row.");

            CaptureSourceCard[] cards = screen.Query<CaptureSourceCard>().ToList().ToArray();
            Assert.That(DeviceHelp(cards[0]), Is.EqualTo(CaptureStrings.DeviceHelp), "The game screen: a board or a window.");
            Assert.That(DeviceHelp(cards[1]), Is.EqualTo(CaptureStrings.SubScreenDeviceHelp), "The sub monitor: a monitor.");
        }

        private static string DeviceHelp(CaptureSourceCard card)
        {
            return card.Query<SettingRow>().ToList().First(row => row.NameKey == CaptureStrings.Device).HelpKey;
        }

        [UnityTest]
        public IEnumerator EachPage_StartsWithLinksToItsCards_AndALinkScrollsToItsCard()
        {
            _root.Shell.Open("setup");
            yield return null;
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.VideoPage;
            yield return null;
            VisualElement video = screen.PageAt(SetupScreen.VideoPage);
            PageIndex index = video.Q<PageIndex>();
            Assert.That(video.IndexOf(index), Is.Zero, "At the top of the page.");
            Assert.That(index.Links.Select(link => link.TextKey), Is.EqualTo(new[] { CaptureStrings.GameTitle, CaptureStrings.SubScreenTitle }));
            Assert.That(index.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(index.Links[0].layout.width, Is.GreaterThan(80f), "Wide enough for its name.");
            Rect first = index.Links[0].layout;
            Rect second = index.Links[1].layout;
            Assert.That(second.xMin >= first.xMax + 7.5f || second.yMin >= first.yMax + 7.5f, Is.True, "S apart, beside it or wrapped below it.");

            // The avatar page's tab of the avatar in use here has only the tracking Card: nothing to choose between.
            // The avatar page itself has no links: each of its tabs has its own.
            VisualElement avatar = screen.AvatarTabAt(SetupScreen.AvatarInUseTab);
            screen.Tabs.value = SetupScreen.AvatarPage;
            yield return null;
            Assert.That(avatar.Q<PageIndex>().resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(screen.PageAt(SetupScreen.AvatarPage).Children().OfType<PageIndex>(), Is.Empty);

            // The app page's last Card is far down; its link brings it up.
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            VisualElement app = screen.PageAt(SetupScreen.AppPage);
            PageIndex appIndex = app.Q<PageIndex>();
            Card last = PageIndex.CardsOf(app).Last();
            ScrollView scroll = screen.GetFirstAncestorOfType<ScrollView>();
            float before = scroll.scrollOffset.y;
            Submit(appIndex.Links.Last());
            yield return null;
            yield return null;
            Assert.That(last.Expanded, Is.True, "Opened if it was closed.");
            Assert.That(scroll.scrollOffset.y, Is.GreaterThan(before), "Scrolled down to it.");
        }

        [Test]
        public void ALink_PutsItsCardJustBelowTheTop_WithinTheScrollRange()
        {
            Assert.That(PageIndex.OffsetFor(cardTop: 900f, contentTop: 100f, maxOffset: 2000f), Is.EqualTo(800f - PageIndex.TopMargin));
            Assert.That(PageIndex.OffsetFor(cardTop: 900f, contentTop: 100f, maxOffset: 300f), Is.EqualTo(300f), "Not past the end.");
            Assert.That(PageIndex.OffsetFor(cardTop: 105f, contentTop: 100f, maxOffset: 300f), Is.Zero, "Not before the start.");
        }

        [Test]
        public void PageOf_FallsBackToTheFirstPage_ForAnIdNotKnown()
        {
            Assert.That(SetupScreen.PageOf("output"), Is.EqualTo(SetupScreen.OutputPage));
            Assert.That(SetupScreen.PageOf("video"), Is.EqualTo(SetupScreen.VideoPage), "A page saved before the quick settings came first opens as before.");
            Assert.That(SetupScreen.PageOf("gone"), Is.EqualTo(SetupScreen.QuickPage));
            Assert.That(SetupScreen.PageOf(null), Is.EqualTo(SetupScreen.QuickPage));
        }

        [Test]
        public void TheAvatarPagesTabs_AreSavedByTheirOwnIds()
        {
            Assert.That(SetupScreen.PageOf("avatar"), Is.EqualTo(SetupScreen.AvatarPage));
            Assert.That(SetupScreen.AvatarTabOf("avatar"), Is.EqualTo(SetupScreen.AvatarInUseTab));
            Assert.That(SetupScreen.PageOf("avatar-registration"), Is.EqualTo(SetupScreen.AvatarPage));
            Assert.That(SetupScreen.AvatarTabOf("avatar-registration"), Is.EqualTo(SetupScreen.AvatarRegistrationTab));
            Assert.That(SetupScreen.PageOf("motions"), Is.EqualTo(SetupScreen.AvatarPage), "Saved when the motions had a tab of their own.");
            Assert.That(SetupScreen.AvatarTabOf("motions"), Is.EqualTo(SetupScreen.MascotTab), "They are with the mascot now.");
            Assert.That(SetupScreen.PageOf("mascot"), Is.EqualTo(SetupScreen.AvatarPage));
            Assert.That(SetupScreen.AvatarTabOf("mascot"), Is.EqualTo(SetupScreen.MascotTab));
            Assert.That(SetupScreen.AvatarTabOf("output"), Is.EqualTo(SetupScreen.AvatarRegistrationTab), "Another page opens the avatar page at its first tab.");
            Assert.That(SetupScreen.IdOf(SetupScreen.AvatarPage, SetupScreen.MascotTab), Is.EqualTo("mascot"));
            Assert.That(SetupScreen.IdOf(SetupScreen.AppPage, SetupScreen.MascotTab), Is.EqualTo("app"), "Only the avatar page saves its tab.");
            Assert.That(SetupScreen.PageOf("stage"), Is.EqualTo(SetupScreen.StagePage));
            Assert.That(SetupScreen.PageOf("app"), Is.EqualTo(SetupScreen.AppPage), "Saved before the stage page came, still the same page.");
        }

        [UnityTest]
        public IEnumerator TheTrackingCard_ChoosesTheMovementSpeed_AndFollowsIt()
        {
            _root.Shell.Open("setup");
            yield return null;
            TrackingCard card = _root.Content.Q<TrackingCard>();
            Assert.That(card.Speed.value, Is.EqualTo((float)SmoothingLevel.Default));

            card.Speed.value = 8f;
            Assert.That(_tracking.Options.Value.Smoothing, Is.EqualTo(8));

            _tracking.SetOptions(_tracking.Options.Value.WithSmoothing(2));
            Assert.That(card.Speed.value, Is.EqualTo(2f), "Follows a change made elsewhere.");

            Assert.That(TrackingCard.LevelOf(7.5f), Is.EqualTo(8));
            Assert.That(TrackingCard.LevelOf(0f), Is.EqualTo(SmoothingLevel.Min));
            Assert.That(TrackingCard.LevelOf(12f), Is.EqualTo(SmoothingLevel.Max));
        }

        [UnityTest]
        public IEnumerator TheTrackingCard_ChoosesTwoOrThreeD_AndFollowsIt()
        {
            _root.Shell.Open("setup");
            yield return null;
            TrackingCard card = _root.Content.Q<TrackingCard>();
            Assert.That(card.Depth.value, Is.EqualTo(0), "3D by default.");

            card.Depth.value = 1;
            Assert.That(_tracking.Options.Value.BodyDepth, Is.EqualTo(BodyDepth.Flat));

            _tracking.SetOptions(_tracking.Options.Value.WithBodyDepth(BodyDepth.Tracked));
            Assert.That(card.Depth.value, Is.EqualTo(0), "Follows a change made elsewhere.");
        }

        [UnityTest]
        public IEnumerator TheTrackingCard_ChoosesTheRangePartsAndModel_AndFollowsThem()
        {
            _root.Shell.Open("setup");
            yield return null;
            TrackingCard card = _root.Content.Q<TrackingCard>();
            Assert.That(card.Range.value, Is.EqualTo(1), "The upper body.");
            Assert.That(card.Range.IsItemEnabled(2), Is.False, "Full body is coming soon and cannot be chosen.");
            Assert.That(new[] { card.FaceToggle.value, card.BodyToggle.value, card.HandsToggle.value }, Has.All.True);
            Assert.That(card.Model.value, Is.EqualTo((int)PoseModel.Full));

            card.Range.value = 0;
            Assert.That(_tracking.Options.Value.BodyRange, Is.EqualTo(BodyRange.FaceAndTorso));
            Assert.That((card.HandsToggle.enabledSelf, card.HandsToggle.value), Is.EqualTo((false, false)), "No hands without the arms.");
            card.FaceToggle.value = false;
            card.FaceToggle.value = true;
            card.Range.value = 1;
            Assert.That((card.HandsToggle.enabledSelf, card.HandsToggle.value), Is.EqualTo((true, true)), "Their choice was kept.");

            card.HandsToggle.value = false;
            Assert.That(_tracking.Options.Value.Regions, Is.EqualTo(TrackingRegions.Face | TrackingRegions.Body));
            card.Model.value = (int)PoseModel.Lite;
            Assert.That(_tracking.Options.Value.PoseModel, Is.EqualTo(PoseModel.Lite));
            Assert.That(card.Model.ItemKeys, Is.EqualTo($"{TrackingStrings.ModelLite},{TrackingStrings.ModelFull}"), "Heavy is not offered.");

            _tracking.SetOptions(_tracking.Options.Value.WithRegions(TrackingRegions.Body).WithPoseModel(PoseModel.Full));
            Assert.That(card.FaceToggle.value, Is.False, "Follows a change made elsewhere.");
            Assert.That(card.HandsToggle.value, Is.False);
            Assert.That(card.Model.value, Is.EqualTo((int)PoseModel.Full));

            Assert.That(TrackingCard.RegionsOf(true, false, true), Is.EqualTo(TrackingRegions.Face | TrackingRegions.Hands));
            Assert.That(TrackingCard.RegionsOf(false, false, false), Is.EqualTo(TrackingRegions.None));
        }

        [UnityTest]
        public IEnumerator TheCredits_ListTheShippedComponents_AndShowAFullTextOnRequest()
        {
            _root.Shell.Open("setup");
            yield return null;
            List<CreditsCard> cards = _root.Shell.Host.GetScreen("setup").Query<CreditsCard>().ToList();
            Assert.That(cards.Select(card => card.Group), Is.EqualTo(new[] { CreditGroup.Application, CreditGroup.OnDemand }));
            Assert.That(cards[1].parent.Children().Last(), Is.SameAs(cards[1]), "The credits come last, Voice Lab's environment after the app.");
            Assert.That(cards[1].Rows.Select(row => row.Entry.Name), Is.EqualTo(new[] { "Python" }));
            CreditsCard credits = cards[0];
            Assert.That(credits.Rows.Select(row => row.Entry.Name), Is.EqualTo(new[] { "App", "Plugin", "Inside", "Tool part" }));
            Assert.That(credits.Rows[2].Row.ClassListContains(CreditsCard.NestedClass), Is.True, "A component built into another is indented.");
            Assert.That(credits.Rows[2].Toggle, Is.Null, "No full text, no button.");

            CreditsCard.CreditRow plugin = credits.Rows[1];
            Assert.That(plugin.Shown, Is.False);
            Assert.That(plugin.Text.Query<Label>().ToList(), Is.Empty, "Texts are read when first shown.");
            Submit(plugin.Toggle);
            yield return null;
            Assert.That(plugin.Shown, Is.True);
            Assert.That(plugin.Toggle.TextKey, Is.EqualTo(CreditStrings.Hide));
            List<Label> labels = plugin.Text.Query<Label>().ToList();
            Assert.That(labels.Select(label => label.text), Is.EqualTo(new[] { "licenses/a.md", "Plugin", "<b>MIT</b> text see https://example.org/", "licenses/gone.md", _root.Localizer.Get(CreditStrings.Missing) }), "Each file is named when there are several; Markdown shows as text, not its marks; a missing one says so.");
            Assert.That(labels[2].enableRichText, Is.False, "License texts are not read as rich text.");

            Submit(plugin.Toggle);
            Assert.That(plugin.Shown, Is.False);
            Assert.That(plugin.Toggle.TextKey, Is.EqualTo(CreditStrings.Show));
        }

        [UnityTest]
        public IEnumerator TheCardsControls_GoToTheSource_AndFollowIt()
        {
            _root.Shell.Open("setup");
            yield return null;
            CaptureSourceCard card = _root.Content.Query<CaptureSourceCard>().First();

            card.Capture.value = true;
            Assert.That(_game.Starts, Is.EqualTo(1));
            card.Devices.value = "Board B";
            Assert.That(_game.SelectedDeviceId, Is.EqualTo("Board B"));
            card.FlipVertical.value = true;
            Assert.That(_game.Flip.Value, Is.EqualTo(CaptureFlip.Vertical));

            _game.SetStatus(CaptureState.Stopped, CaptureProblem.DeviceNotChosen);
            Assert.That(card.Status.Status, Is.EqualTo(StatusKind.Warning));
            Assert.That(card.ProblemKey, Is.EqualTo(CaptureStrings.ProblemChoose));
            Assert.That(card.Capture.value, Is.False, "The toggle follows the state.");

            _game.SetStatus(CaptureState.Capturing, CaptureProblem.None);
            _game.SetInfo(new CaptureSourceInfo(1920, 1080, 59.94, "Board B"));
            Assert.That(card.Status.Status, Is.EqualTo(StatusKind.Success));
            Assert.That(card.Capture.value, Is.True);
            Assert.That(card.Info.text, Is.EqualTo("1920×1080 · 59.9 fps"));

            var video = new Texture2D(4, 4);
            _game.SetTexture(video);
            Assert.That(card.Preview.image, Is.SameAs(video), "The small preview shows the source's video.");
            _game.SetTexture(null);
            Assert.That(card.Preview.image, Is.Null);
            Object.Destroy(video);
        }

        [UnityTest]
        public IEnumerator TheTrackingCard_StartsTracking_AndChoosesItsCamera()
        {
            _root.Shell.Open("setup");
            yield return null;
            TrackingCard card = _root.Content.Q<TrackingCard>();
            Assert.That(card, Is.Not.Null);

            card.Track.value = true;
            Assert.That(_tracking.State.Value, Is.EqualTo(TrackingState.Running));
            card.Devices.value = "Board A";
            Assert.That(_camera.SelectedDeviceId, Is.EqualTo("Board A"));

            _tracking.Set(TrackingState.Unavailable, TrackingProblem.CameraNotChosen);
            Assert.That(card.Status.Status, Is.EqualTo(StatusKind.Warning));
            Assert.That(card.ProblemKey, Is.EqualTo(TrackingStrings.ProblemChoose));
            Assert.That(card.Track.value, Is.True, "Still on while it waits for the camera.");

            Assert.That(card.MirrorToggle.value, Is.True, "Mirrored by default.");
            Assert.That(card.Preview.resolvedStyle.scale.value.x, Is.EqualTo(-1f), "The image and points flip together.");
            card.MirrorToggle.value = false;
            Assert.That(_tracking.Options.Value.Mirror, Is.False);

            var video = new Texture2D(4, 4);
            _camera.SetTexture(video);
            Assert.That(card.Preview.image, Is.SameAs(video), "The camera image is shown to check the points on.");
            Object.Destroy(video);
        }

        [Test]
        public void TrackingDescribe_PairsEveryStateWithAShapeAndText()
        {
            Assert.That(TrackingCard.Describe(TrackingState.Stopped, TrackingProblem.None), Is.EqualTo((StatusKind.Idle, TrackingStrings.Stopped, (string)null)));
            Assert.That(TrackingCard.Describe(TrackingState.Running, TrackingProblem.None).Kind, Is.EqualTo(StatusKind.Success));
            Assert.That(TrackingCard.Describe(TrackingState.Running, TrackingProblem.NoPerson), Is.EqualTo((StatusKind.Warning, TrackingStrings.NoPerson, TrackingStrings.ProblemNoPerson)));
            Assert.That(TrackingCard.Describe(TrackingState.Error, TrackingProblem.CameraInUse).ProblemKey, Is.EqualTo(TrackingStrings.ProblemInUse));
            Assert.That(TrackingCard.Describe(TrackingState.Error, TrackingProblem.StartFailed).Kind, Is.EqualTo(StatusKind.Error));
            Assert.That(CaptureSourceCard.Describe(CaptureState.Error, CaptureProblem.DeviceInUse).ProblemKey, Is.EqualTo(CaptureStrings.ProblemInUse));
        }

        [Test]
        public void ThePartsLine_MarksEachPartWithAShapeAndAWord()
        {
            var frame = new TrackingFrame();
            frame.Face.Status = TrackingStatus.Tracked;
            frame.Body.Status = TrackingStatus.LowConfidence;
            frame.LeftHand.Status = TrackingStatus.Lost;
            frame.RightHand.Status = TrackingStatus.Disabled;

            Assert.That(TrackingCard.PartsLine(frame, true, key => key.Substring(key.LastIndexOf('.') + 1)), Is.EqualTo("face ✓   body ✓   lefthand –   righthand ×"));
            Assert.That(TrackingCard.PartsLine(frame, false, key => key), Is.Empty, "Nothing while tracking is off.");
        }

        [Test]
        public void TheLoadLine_ShowsNumbers_AndADashForAnUnknownGpu()
        {
            Assert.That(TrackingCard.LoadValues(new AppLoad(59.6, 12.4, 31.2), 29.8), Is.EqualTo(("60", "30", "12%", "31%")));
            Assert.That(TrackingCard.LoadValues(new AppLoad(60, 5, double.NaN), 0).Gpu, Is.EqualTo("—"));
            Assert.That(TrackingCard.ShakeText(new VirtualVessel.Avatar.AvatarShake(0.42f, 0.1f, float.NaN, 1.26f, 0f)), Is.EqualTo("1.3 mm"), "The most shaking part.");
            Assert.That(TrackingCard.ShakeText(VirtualVessel.Avatar.AvatarShake.None), Is.EqualTo("—"), "Not measured.");
        }

        [Test]
        public void ThePoints_FollowTheImageAsThePreviewFitsIt()
        {
            Rect wide = TrackingOverlay.FitRect(256, 144, 1280, 720);
            Assert.That(wide, Is.EqualTo(new Rect(0, 0, 256, 144)));

            Rect narrow = TrackingOverlay.FitRect(256, 144, 640, 480);
            Assert.That(narrow.width, Is.EqualTo(192f).Within(1e-4f));
            Assert.That(narrow.x, Is.EqualTo(32f).Within(1e-4f), "Centered, with bars on the sides.");
        }

        [UnityTest]
        public IEnumerator Live_ShowsThePreview_AndLeavesTheStackingToTheEditor()
        {
            _root.Shell.Open("live");
            yield return null;
            yield return null;

            var live = _root.Content.Q<LiveScreen>();
            Assert.That(live, Is.Not.Null);
            Assert.That(live.Preview.worldBound.height, Is.EqualTo(live.Preview.worldBound.width * 9f / 16f).Within(1f), "The preview takes the stream's shape.");
            Assert.That(live.Q<LayerList>(), Is.Null, "It is on the stream screen editor (the user's decision, 2026-12-31).");
        }

        [UnityTest]
        public IEnumerator Live_ThePanel_OpensAndCloses_AndThePreviewTakesTheRoom()
        {
            Object.Destroy(_host);
            var screens = new ScreenServices
            {
                StreamPreview = new BlankPreview(), FrameSources = new[] { new PlacedSource() }, Scenes = FakeStageScenes.Samples(),
                Streaming = new StreamPanelTests.FakeStreaming(), Recording = new RecordPanelTests.FakeRecording(),
            };
            BuildRoot(screens);
            var window = new RenderTexture(1536, 900, 24);
            _root.Panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _root.Panel.scale = 1f;
            _root.Panel.targetTexture = window;
            _root.Shell.Open("live");
            yield return null;
            yield return null;

            var live = _root.Content.Q<LiveScreen>();
            Assert.That(live.PanelOpen, Is.True, "At first, so that it is found.");
            Assert.That(live.Stream.StartButton.worldBound.center.y, Is.EqualTo(live.Record.StartButton.worldBound.center.y).Within(2f));
            Assert.That(live.Stream.StartButton.worldBound.xMax, Is.LessThan(live.Record.StartButton.worldBound.xMin));
            Assert.That(live.Preview.worldBound.xMax, Is.LessThanOrEqualTo(live.PanelTab.worldBound.xMin));
            Assert.That(live.LockButton.worldBound.xMin, Is.GreaterThan(live.PanelTab.worldBound.xMax));
            float beside = live.Preview.worldBound.width;

            // Shown only with a video, which this preview has none of.
            live.Preview.Info.style.display = DisplayStyle.Flex;
            yield return null;
            Rect numbers = live.Preview.Info.worldBound;
            Assert.That(numbers.yMin, Is.GreaterThanOrEqualTo(live.Record.StartButton.worldBound.yMax));
            screens.Recording.Start();
            ((StreamPanelTests.FakeStreaming)screens.Streaming).SetState(StreamingState.Live);
            yield return null;
            yield return null;
            Assert.That(live.Record.Chip.worldBound.width, Is.GreaterThan(0f));
            Assert.That(live.Preview.Info.worldBound.position, Is.EqualTo(numbers.position), "Recording or streaming does not move the numbers (the user's report, 2026-12-31).");

            Submit(live.PanelTab);
            yield return null;
            yield return null;
            Assert.That(live.PanelOpen, Is.False);
            Assert.That(live.Preview.worldBound.width, Is.GreaterThan(beside + 300f));
            Assert.That(live.Record.Chip.worldBound.width, Is.GreaterThan(0f), "Still in sight.");
            _root.Panel.targetTexture = null;
            Object.Destroy(window);

            Object.Destroy(_host);
            _root.Settings.FlushAsync().Wait();
            BuildRoot(screens);
            _root.Shell.Open("live");
            yield return null;
            Assert.That(_root.Content.Q<LiveScreen>().PanelOpen, Is.False, "Kept for the next start.");
        }

        [UnityTest]
        public IEnumerator Live_LockAll_StopsEditsThere_KeepsEachLock_AndIsRemembered()
        {
            Object.Destroy(_host);
            var game = new PlacedSource();
            var screens = new ScreenServices { StreamPreview = new BlankPreview(), FrameSources = new[] { game } };
            BuildRoot(screens);
            _root.Shell.Open("live");
            yield return null;
            yield return null;

            var live = _root.Content.Q<LiveScreen>();
            FrameLayout before = game.Layout.Value;
            live.Canvas.Select(game);
            Submit(live.LockButton);
            Assert.That(live.PlacementLocked, Is.True);
            Assert.That(live.Canvas.Selected, Is.Null, "Locking lets go of what was selected.");

            Vector2 point = live.Canvas.worldBound.center;
            PointerAt(live.Canvas, point, EventType.MouseDown);
            Assert.That(live.Canvas.Selected, Is.Null);
            live.Canvas.Run(FrameAction.Center);
            live.Canvas.MoveInStack(game, 0);
            Assert.That(game.Layout.Value, Is.EqualTo(before));
            Assert.That(before.Locked, Is.False, "The video's own lock is not touched.");

            live.Canvas.SetHidden(game, true);
            Assert.That(live.Canvas.Frames[0].Shown.Hidden, Is.True, "Showing and hiding still work.");
            live.Canvas.Undo();
            Assert.That(live.Canvas.Frames[0].Shown.Hidden, Is.True, "Ctrl+Z does not move anything while locked.");
            live.Canvas.SetHidden(game, false);

            _root.Shell.Open("stream-screen");
            yield return null;
            var editor = _root.Content.Q<StreamScreenEditor>();
            editor.Placement.Canvas.Select(game);
            Assert.That(editor.Placement.Canvas.Selected, Is.SameAs(game), "The stream screen editor still edits.");

            Object.Destroy(_host);
            _root.Settings.FlushAsync().Wait();
            BuildRoot(screens);
            _root.Shell.Open("live");
            yield return null;
            live = _root.Content.Q<LiveScreen>();
            Assert.That(live.PlacementLocked, Is.True, "Kept for the next start.");
            Submit(live.LockButton);
            live.Canvas.Select(game);
            Assert.That(live.Canvas.Selected, Is.SameAs(game));
        }

        [UnityTest]
        public IEnumerator Live_APressBesideThePreview_ClearsThePlacementSelection_ButANavItemKeepsIt()
        {
            Object.Destroy(_host);
            var game = new PlacedSource();
            BuildRoot(new ScreenServices { StreamPreview = new BlankPreview(), FrameSources = new[] { game } });
            yield return null;
            _root.Shell.Open("live");
            yield return null;
            yield return null;

            var live = _root.Content.Q<LiveScreen>();
            live.Canvas.Select(game);
            IPanel panel = live.panel;
            Rect preview = live.Preview.worldBound;
            // Beside the preview, in the screen's margin: the place the user clicked (2026-11-15).
            var point = new Vector2(preview.xMin - 24f, preview.center.y);
            VisualElement beside = panel.Pick(point);
            Assert.That(beside, Is.Not.Null);
            PointerAt(beside, point, EventType.MouseDown);
            Assert.That(live.Canvas.Selected, Is.Null, $"A press beside the preview clears the selection (pressed {beside.GetType().Name}).");

            live.Canvas.Select(game);
            var nav = panel.visualTree.Query<NavItem>().First();
            Pointer(nav, EventType.MouseDown);
            Assert.That(live.Canvas.Selected, Is.SameAs(game), "A control keeps it.");
        }

        [UnityTest]
        public IEnumerator StreamScreen_EditsTheLiveScreensPlacements_AndEachForgetsItsUndoWhenLeft()
        {
            Object.Destroy(_host);
            var game = new PlacedSource();
            BuildRoot(new ScreenServices { StreamPreview = new BlankPreview(), FrameSources = new[] { game } });
            yield return null;
            _root.Shell.Open("live");
            yield return null;
            var live = _root.Content.Q<LiveScreen>();
            live.Canvas.Select(game);
            live.Canvas.Run(FrameAction.ToggleLock);
            live.Canvas.Run(FrameAction.ToggleLock);
            Assert.That(live.Canvas.History.CanUndo, Is.True);

            _root.Shell.Open("stream-screen");
            yield return null;
            yield return null;
            Assert.That(live.Canvas.History.CanUndo, Is.False, "An undo there would take back what is edited here.");

            var editor = (StreamScreenEditor)_root.Shell.Host.GetScreen("stream-screen");
            StreamPreview preview = editor.Placement.Preview;
            Assert.That(preview.worldBound.width, Is.EqualTo(preview.parent.worldBound.width).Within(1f), "As wide as its column.");
            Assert.That(preview.worldBound.height, Is.EqualTo(preview.worldBound.width * 9f / 16f).Within(1f));
            Assert.That(editor.UndoButton.enabledSelf, Is.False);
            Assert.That(preview.Info.worldBound.yMin, Is.GreaterThanOrEqualTo(preview.worldBound.yMax), "The numbers are under the video, not over it.");

            FrameCanvas canvas = editor.Placement.Canvas;
            canvas.Select(game);
            canvas.Run(FrameAction.ToggleFlip);
            Assert.That(live.Canvas.Frames[0].Shown.FlipHorizontal, Is.True, "The same placement on both screens.");
            Assert.That(editor.UndoButton.enabledSelf, Is.True);
            Submit(editor.UndoButton);
            Assert.That(game.Layout.Value.FlipHorizontal, Is.False);
            Assert.That(editor.RedoButton.enabledSelf, Is.True);
            Submit(editor.RedoButton);
            Assert.That(game.Layout.Value.FlipHorizontal, Is.True);

            VisualElement side = editor.Q(className: StreamScreenEditor.SideClass);
            foreach (float width in new[] { StreamScreenEditor.StackedWidth + 1f, StreamScreenEditor.StackedWidth - 1f, StreamScreenEditor.StackedWidth + 1f })
            {
                editor.style.width = width;
                yield return null;
                yield return null;
                bool stacked = width < StreamScreenEditor.StackedWidth;
                Assert.That(side.worldBound.y >= preview.parent.worldBound.yMax, Is.EqualTo(stacked), $"At {width}, the column is under the preview only when both do not fit.");
                Assert.That(side.worldBound.xMax, Is.EqualTo(editor.worldBound.xMax).Within(1f), $"At {width}, it ends where the screen does.");
            }

            _root.Shell.Open("setup");
            Assert.That(canvas.History.CanUndo, Is.False);
            Assert.That(editor.UndoButton.enabledSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator StreamScreen_WithNothingToPlace_SaysSo()
        {
            _root.Shell.Open("stream-screen");
            yield return null;
            var editor = (StreamScreenEditor)_root.Shell.Host.GetScreen("stream-screen");
            Assert.That(editor.Placement, Is.Null);
            Assert.That(editor.Q<Label>(className: PlaceholderScreen.NoteClass), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator TheRangeOfMotion_FitsItsRow_InEachLanguage([Values("ja", "en")] string locale)
        {
            _root.Localizer.SetLocale(locale);
            _root.Shell.Open("setup");
            yield return null;
            TrackingCard card = _root.Content.Q<TrackingCard>();
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AvatarPage;
            screen.AvatarTabs.value = SetupScreen.AvatarInUseTab;
            yield return null;
            yield return null;
            Rect control = card.Range.worldBound;
            foreach (Label item in card.Range.Query<Label>(className: Segmented.ItemClass).ToList())
            {
                float text = item.MeasureTextSize(item.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                Assert.That(item.contentRect.width, Is.GreaterThan(0f).And.GreaterThanOrEqualTo(text - 1f), $"{control}: {item.text}");
                Assert.That(item.worldBound.xMax, Is.LessThanOrEqualTo(control.xMax + 0.5f), $"{control}: {item.text} {item.worldBound}");
            }

            Assert.That(control.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax));
        }

        [UnityTest]
        public IEnumerator HowToEdit_IsWrittenOnTheEditor_NotOnTheLiveScreen()
        {
            string hint = _root.Localizer.Get(LiveStrings.Hint);
            _root.Shell.Open("live");
            yield return null;
            Assert.That(_root.Content.Q<LiveScreen>().Query<Label>().Where(label => label.text == hint).ToList(), Is.Empty, "The user's request, 2026-12-31.");
        }

        [UnityTest]
        public IEnumerator Live_ShowsTheArmsAndHandsInView_WhileTrackingRuns()
        {
            _root.Shell.Open("live");
            yield return null;
            LimbStatusRow limbs = _root.Content.Q<LiveScreen>().Limbs;
            Assert.That(limbs, Is.Not.Null);
            Assert.That(limbs.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Hidden while tracking is stopped.");

            // Both arms out sideways, the left wrist below the image; the right hand seen.
            SyntheticMotion.WriteArms(_tracking.Current.Body, Vector3.left, Vector3.left, Vector3.right, Vector3.right, 1.0);
            _tracking.Current.Body.ImagePositions[(int)BodyJoint.LeftWrist] = new Vector2(0.2f, 1.1f);
            _tracking.Current.RightHand.Status = TrackingStatus.Tracked;
            _tracking.Start();
            yield return new WaitForSeconds(0.3f);

            Assert.That(limbs.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That((limbs.RightArm.Status, limbs.RightArm.TextKey), Is.EqualTo((StatusKind.Success, LimbStrings.RightArmSeen)));
            Assert.That((limbs.LeftArm.Status, limbs.LeftArm.TextKey), Is.EqualTo((StatusKind.Warning, LimbStrings.LeftArmPartly)), "The wrist is out of the image.");
            Assert.That((limbs.RightHand.Status, limbs.RightHand.TextKey), Is.EqualTo((StatusKind.Success, LimbStrings.RightHandSeen)));
            Assert.That((limbs.LeftHand.Status, limbs.LeftHand.TextKey), Is.EqualTo((StatusKind.Idle, LimbStrings.LeftHandUnseen)));

            _tracking.SetOptions(_tracking.Options.Value.WithBodyRange(BodyRange.FaceAndTorso));
            yield return new WaitForSeconds(0.3f);
            Assert.That(limbs.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "The arms are left out by choice.");
        }

        [Test]
        public void ALimb_IsSeen_AsTheAvatarUsesIt()
        {
            var body = new BodyPose();
            Assert.That(LimbStatusRow.Arm(body, left: true), Is.EqualTo(LimbSeen.Unseen), "No body.");
            SyntheticMotion.WriteArms(body, Vector3.left, Vector3.left, Vector3.right, Vector3.right, 1.0);
            Assert.That(LimbStatusRow.Arm(body, left: true), Is.EqualTo(LimbSeen.Seen));
            body.JointConfidence[(int)BodyJoint.LeftWrist] = 0.1f;
            Assert.That(LimbStatusRow.Arm(body, left: true), Is.EqualTo(LimbSeen.Partly), "A hidden wrist.");
            body.ImagePositions[(int)BodyJoint.LeftElbow] = new Vector2(-0.1f, 0.5f);
            Assert.That(LimbStatusRow.Arm(body, left: true), Is.EqualTo(LimbSeen.Unseen), "An elbow out of the image.");
            Assert.That(LimbStatusRow.Arm(body, left: false), Is.EqualTo(LimbSeen.Seen), "Each side on its own.");
            Assert.That(LimbStatusRow.Hand(null), Is.EqualTo(LimbSeen.Unseen));
            Assert.That(new[] { LimbSeen.Seen, LimbSeen.Partly, LimbSeen.Unseen }.Select(LimbStatusRow.KindOf), Is.EqualTo(new[] { StatusKind.Success, StatusKind.Warning, StatusKind.Idle }), "A shape for each, never color alone.");
        }

        [Test]
        public void Describe_PairsEveryStateWithAShapeAndText()
        {
            Assert.That(CaptureSourceCard.Describe(CaptureState.Stopped, CaptureProblem.None), Is.EqualTo((StatusKind.Idle, CaptureStrings.Stopped, (string)null)));
            Assert.That(CaptureSourceCard.Describe(CaptureState.Ready, CaptureProblem.NoSignal).Kind, Is.EqualTo(StatusKind.Warning));
            Assert.That(CaptureSourceCard.Describe(CaptureState.Unavailable, CaptureProblem.MonitorNotFound), Is.EqualTo((StatusKind.Warning, CaptureStrings.NotFound, CaptureStrings.ProblemNotFound)));
            Assert.That(CaptureSourceCard.Describe(CaptureState.Error, CaptureProblem.PluginMissing), Is.EqualTo((StatusKind.Error, CaptureStrings.Failed, CaptureStrings.ProblemFailed)), "Users see a missing plugin as a failure.");
            Assert.That(CaptureSourceCard.InfoText(default), Is.EqualTo("—"));
        }

        private void BuildRoot(ScreenServices screens)
        {
            _host = new GameObject(nameof(LiveSetupPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: screens));
        }

        private static void Click(VisualElement target)
        {
            Pointer(target, EventType.MouseDown);
            Pointer(target, EventType.MouseUp);
        }

        private static void PointerAt(VisualElement target, Vector2 position, EventType type)
        {
            var system = new Event { type = type, mousePosition = position, button = 0, clickCount = 1 };
            using (EventBase evt = type == EventType.MouseDown ? PointerDownEvent.GetPooled(system) : PointerUpEvent.GetPooled(system))
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }

        private static void Pointer(VisualElement target, EventType type)
        {
            var system = new Event { type = type, mousePosition = target.worldBound.center, button = 0, clickCount = 1 };
            using (EventBase evt = type == EventType.MouseDown ? PointerDownEvent.GetPooled(system) : PointerUpEvent.GetPooled(system))
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }

        /// <summary>A video on the stream that keeps the placement it is given, as Stage does.</summary>
        internal sealed class PlacedSource : IFrameSource
        {
            private readonly ObservableValue<bool> _visible;
            private readonly ObservableValue<Core.Geometry.FrameLayout> _layout;
            private readonly bool _hasVideo;

            // Over the whole stream by default, as when the user stretched the game (2026-11-15).
            public PlacedSource(string id = "game", string nameKey = null, Core.Geometry.FrameLayout? layout = null, bool hasVideo = true)
            {
                Id = id;
                NameKey = nameKey;
                DisplayName = new ObservableValue<string>(id);
                _hasVideo = hasVideo;
                _layout = new ObservableValue<Core.Geometry.FrameLayout>(layout ?? Core.Geometry.FrameLayout.Create(Core.Geometry.NormalizedRect.Full));
                _visible = new ObservableValue<bool>(hasVideo && !_layout.Value.Hidden);
            }

            public string Id { get; }

            public string NameKey { get; }

            public IReadOnlyObservable<string> DisplayName { get; }

            public IReadOnlyObservable<bool> Visible => _visible;

            public double SourceAspect => 16.0 / 9.0;

            public Texture Video => null;

            public IReadOnlyObservable<Core.Geometry.FrameLayout> Layout => _layout;

            /// <summary>The game screen, the sub monitor (hidden by the user), and the avatar's place without one.</summary>
            public static IReadOnlyList<IFrameSource> Samples()
            {
                return new IFrameSource[]
                {
                    new PlacedSource("game", "stage.screen.game"),
                    new PlacedSource("subscreen", "stage.screen.subscreen", new Core.Geometry.FrameLayout(new Core.Geometry.NormalizedRect(0.66, 0.04, 0.3, 0.3), Core.Geometry.NormalizedRect.Full, order: 1, hidden: true)),
                    new PlacedSource("avatar", "stage.avatar.name", new Core.Geometry.FrameLayout(new Core.Geometry.NormalizedRect(0.3, 0.1, 0.4, 0.9), Core.Geometry.NormalizedRect.Full, order: 2), hasVideo: false),
                };
            }

            public void PreviewLayout(Core.Geometry.FrameLayout layout)
            {
            }

            public System.Threading.Tasks.Task CommitLayoutAsync(Core.Geometry.FrameLayout layout, System.Threading.CancellationToken cancellationToken)
            {
                _layout.Value = layout;
                _visible.Value = _hasVideo && !layout.Hidden;
                return System.Threading.Tasks.Task.CompletedTask;
            }
        }

        internal sealed class BlankPreview : IStreamPreviewSource
        {
            public IReadOnlyObservable<Texture> Video { get; } = new ObservableValue<Texture>(null);

            public IReadOnlyObservable<PreviewStats> Stats { get; } = new ObservableValue<PreviewStats>(default);
        }

        private sealed class FakeCredits : ICreditFiles
        {
            private readonly Dictionary<string, string> _files = new Dictionary<string, string>
            {
                [CreditFiles.SbomPath] = @"{ ""bomFormat"": ""CycloneDX"",
                    ""metadata"": { ""component"": { ""name"": ""App"", ""version"": ""0.1.0"", ""licenses"": [ { ""license"": { ""id"": ""Apache-2.0"" } } ] } },
                    ""components"": [
                        { ""name"": ""Plugin"", ""version"": ""1.0"", ""licenses"": [ { ""license"": { ""id"": ""MIT"" } } ],
                          ""properties"": [
                            { ""name"": ""virtual-vessel-studio:license-file"", ""value"": ""licenses/a.md"" },
                            { ""name"": ""virtual-vessel-studio:license-file"", ""value"": ""licenses/gone.md"" } ],
                          ""components"": [ { ""name"": ""Inside"" } ] },
                        { ""name"": ""Tool"", ""scope"": ""excluded"" },
                        { ""name"": ""Tool part"" },
                        { ""name"": ""Python"", ""scope"": ""optional"" } ] }",
                ["licenses/a.md"] = "# Plugin\n\n<b>MIT</b> text\nsee <https://example.org/>\n",
            };

            public string ReadText(string packagePath)
            {
                return _files.TryGetValue(packagePath, out string text) ? text : null;
            }
        }

        internal class FakeDeviceSource : ICaptureDeviceSource
        {
            private readonly ObservableValue<CaptureState> _state = new ObservableValue<CaptureState>(CaptureState.Stopped);
            private readonly ObservableValue<CaptureProblem> _problem = new ObservableValue<CaptureProblem>(CaptureProblem.None);
            private readonly ObservableValue<CaptureSourceInfo> _info = new ObservableValue<CaptureSourceInfo>(default);
            private readonly ObservableValue<CaptureFlip> _flip = new ObservableValue<CaptureFlip>(CaptureFlip.None);

            public FakeDeviceSource(string id, CaptureSourceKind kind)
            {
                Id = id;
                Kind = kind;
            }

            public string Id { get; }

            public CaptureSourceKind Kind { get; }

            public int Starts { get; private set; }

            public IReadOnlyObservable<CaptureState> State => _state;

            public IReadOnlyObservable<CaptureProblem> Problem => _problem;

            public IReadOnlyObservable<CaptureSourceInfo> Info => _info;

            private readonly ObservableValue<Texture> _texture = new ObservableValue<Texture>(null);

            public IReadOnlyObservable<Texture> Texture => _texture;

            public long FrameCount => 0;

            public long LastFrameTimestamp => 0;

            public void SetTexture(Texture texture)
            {
                _texture.Value = texture;
            }

            public IReadOnlyObservable<CaptureFlip> Flip => _flip;

            public IReadOnlyList<CaptureDevice> Devices { get; set; } = new[] { new CaptureDevice("Board A", "Board A"), new CaptureDevice("Board B", "Board B") };

            public string SelectedDeviceId { get; private set; }

            public void SetFlip(CaptureFlip flip)
            {
                _flip.Value = flip;
            }

            public void Start()
            {
                Starts++;
            }

            public void Stop()
            {
            }

            public void RefreshDevices()
            {
            }

            public void SelectDevice(string deviceId)
            {
                SelectedDeviceId = deviceId;
            }

            public void SetStatus(CaptureState state, CaptureProblem problem)
            {
                _problem.Value = problem;
                _state.Value = state;
            }

            public void SetInfo(CaptureSourceInfo info)
            {
                _info.Value = info;
            }
        }

        private sealed class FakePointerSource : FakeDeviceSource, IPointerOption
        {
            private readonly ObservableValue<bool> _pointer = new ObservableValue<bool>(true);

            public FakePointerSource(string id, CaptureSourceKind kind)
                : base(id, kind)
            {
            }

            public IReadOnlyObservable<bool> DrawPointer => _pointer;

            public void SetDrawPointer(bool draw)
            {
                _pointer.Value = draw;
            }
        }

        internal sealed class FakeTracking : ITrackingSource
        {
            private readonly ObservableValue<TrackingState> _state = new ObservableValue<TrackingState>(TrackingState.Stopped);
            private readonly ObservableValue<TrackingProblem> _problem = new ObservableValue<TrackingProblem>(TrackingProblem.None);
            private readonly ObservableValue<TrackingOptions> _options = new ObservableValue<TrackingOptions>(TrackingOptions.Default);

            public IReadOnlyObservable<TrackingState> State => _state;

            public IReadOnlyObservable<TrackingProblem> Problem => _problem;

            public TrackingRegions Supported => TrackingRegions.All;

            public IReadOnlyObservable<TrackingOptions> Options => _options;

            public TrackingFrame Current { get; } = new TrackingFrame();

            public double ObservationsPerSecond => 30;

            public void Start()
            {
                Set(TrackingState.Running, TrackingProblem.None);
            }

            public void Stop()
            {
                Set(TrackingState.Stopped, TrackingProblem.None);
            }

            public void SetOptions(TrackingOptions options)
            {
                _options.Value = options;
            }

            public void Set(TrackingState state, TrackingProblem problem)
            {
                _problem.Value = problem;
                _state.Value = state;
            }
        }

        internal sealed class FakeSources : ICaptureSources
        {
            public FakeSources(params IVideoCaptureSource[] sources)
            {
                Sources = sources;
            }

            public IReadOnlyList<IVideoCaptureSource> Sources { get; }

            public IVideoCaptureSource Find(string id)
            {
                foreach (IVideoCaptureSource source in Sources)
                {
                    if (source.Id == id)
                    {
                        return source;
                    }
                }

                return null;
            }
        }
    }
}
