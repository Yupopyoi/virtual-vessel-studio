using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Video;
using VirtualVessel.Video.Mascot;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The quick settings on the first page of the settings screen (docs/&lt;lang&gt;/ui/screens/setup.md 16).</summary>
    public sealed class QuickSettingsPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private AvatarCardPanelTests.FakeAvatars _avatars;
        private LiveSetupPanelTests.FakeTracking _tracking;
        private FakeMascot _mascot;
        private LiveSetupPanelTests.FakeDeviceSource _game;
        private LiveSetupPanelTests.FakeDeviceSource _camera;
        private AudioPanelTests.FakeAudio _audio;
        private StreamPanelTests.FakeStreaming _streaming;
        private AudioClipCardTests.FakeClips _clips;
        private AudioClipCardTests.FakeBgm _bgm;
        private ObservableValue<Texture> _streamVideo;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _avatars = new AvatarCardPanelTests.FakeAvatars();
            _tracking = new LiveSetupPanelTests.FakeTracking();
            _mascot = new FakeMascot();
            _game = new LiveSetupPanelTests.FakeDeviceSource("game", CaptureSourceKind.GameCapture);
            _game.Devices = new[] { new CaptureDevice("Board A", "Board A"), new CaptureDevice(CaptureWindow.IdOf("game.exe"), "Game") };
            _camera = new LiveSetupPanelTests.FakeDeviceSource(CaptureService.TrackingCameraId, CaptureSourceKind.Camera);
            _audio = new AudioPanelTests.FakeAudio();
            _streaming = new StreamPanelTests.FakeStreaming();
            _clips = new AudioClipCardTests.FakeClips();
            _clips.Add(AudioClipKind.Bgm, "bgm-1", "Fluffy afternoon", 95);
            _bgm = new AudioClipCardTests.FakeBgm();
            _streamVideo = new ObservableValue<Texture>(null);
            _host = new GameObject(nameof(QuickSettingsPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices
            {
                Avatars = _avatars,
                Tracking = _tracking,
                Mascot = _mascot,
                Captures = new LiveSetupPanelTests.FakeSources(_game, _camera),
                Audio = _audio,
                Streaming = _streaming,
                SampleAvatar = "C:\\app\\Samples\\sample.vrm",
                AudioClips = _clips,
                AudioSamples = new AudioClipCardTests.FakeSamples(_clips),
                Bgm = _bgm,
                StreamPreview = new FakePreview(_streamVideo),
                Backdrop = new BackdropCardTests.FakeBackdrop(),
            }));
            _root.Shell.Open("setup");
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
        public IEnumerator TheAvatarChosenHere_IsTheOneOnTheAvatarPage()
        {
            _avatars.Add("a", "A");
            _avatars.Add("b", "B");
            yield return null;
            QuickAvatarCard card = _root.Content.Q<QuickAvatarCard>();
            Assert.That(card.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "The first page.");
            Assert.That(card.Choice.value, Is.EqualTo("a"));

            card.Choice.value = "b";
            yield return null;

            Assert.That(_avatars.CurrentAvatarId.Value, Is.EqualTo("b"));
            Assert.That(_root.Content.Q<AvatarCard>().Choice.value, Is.EqualTo("b"), "The same setting, on both pages.");
        }

        [UnityTest]
        public IEnumerator Tracking_IsTurnedOnAndOffHere_OnlyWhileTrackingMovesTheAvatar()
        {
            QuickMotionCard card = _root.Content.Q<QuickMotionCard>();
            Assert.That(card.TrackingRows.All(row => row.resolvedStyle.display == DisplayStyle.Flex), Is.True);
            Assert.That(card.Step.Ready, Is.False, "Tracking not running yet.");

            card.Track.value = true;
            yield return null;
            Assert.That(_tracking.State.Value, Is.EqualTo(TrackingState.Running));
            Assert.That(card.Status.TextKey, Is.EqualTo(TrackingCard.Describe(TrackingState.Running, TrackingProblem.None).StateKey), "Its state in the title band.");
            Assert.That(card.Step.Ready, Is.True);

            card.Range.value = 0;
            yield return null;
            Assert.That(_tracking.Options.Value.BodyRange, Is.EqualTo(BodyRange.FaceAndTorso));
            Assert.That((card.Hands.enabledSelf, card.Hands.value), Is.EqualTo((false, false)));
            card.Range.value = 1;
            yield return null;
            Assert.That((card.Hands.enabledSelf, card.Hands.value), Is.EqualTo((true, true)));

            card.Hands.value = false;
            yield return null;
            Assert.That(_tracking.Options.Value.Regions & TrackingRegions.Hands, Is.EqualTo(TrackingRegions.None), "The hands left out.");
            Assert.That(_tracking.Options.Value.Regions & TrackingRegions.Face, Is.EqualTo(TrackingRegions.Face), "The other parts kept.");

            card.Track.value = false;
            yield return null;
            Assert.That(_tracking.State.Value, Is.EqualTo(TrackingState.Stopped));

            card.Mirror.value = !_tracking.Options.Value.Mirror;
            yield return null;
            Assert.That(_tracking.Options.Value.Mirror, Is.EqualTo(card.Mirror.value), "Mirroring, as on the tracking Card.");

            // The automatic motion is chosen on the tracking Card, not here (user's request, 2026-12-29); while it
            // moves the avatar, there is nothing to turn on.
            Assert.That(card.Query<Segmented>().ToList(), Is.EqualTo(new[] { card.Range }), "No choice of the motion here.");
            _avatars.SetMotion(AvatarMotion.Auto);
            yield return null;
            Assert.That(card.TrackingRows.All(row => row.resolvedStyle.display == DisplayStyle.None), Is.True);
            Assert.That(card.Status.TextKey, Is.EqualTo(QuickSettingsStrings.MotionAuto));
            Assert.That(card.Step.Ready, Is.True, "The automatic motion needs nothing more.");

            _avatars.SetMotion(AvatarMotion.Tracking);
            yield return null;
            Assert.That(card.TrackingRows.All(row => row.resolvedStyle.display == DisplayStyle.Flex), Is.True);
        }

        [UnityTest]
        public IEnumerator AddingAnAvatar_ComesFirst_AndWhereItIsShownIsNotAskedHere()
        {
            _avatars.Add("a", "A");
            yield return null;
            QuickAvatarCard card = _root.Content.Q<QuickAvatarCard>();
            List<SettingRow> rows = card.Query<SettingRow>().ToList();

            // User's request, 2026-12-29: an avatar is added before one is chosen, and the desktop is not about streaming.
            Assert.That(rows.Select(row => row.NameKey), Is.EqualTo(new[] { QuickSettingsStrings.Add, AvatarStrings.Use }));
            Assert.That(card.Query<Segmented>().ToList(), Is.Empty, "No choice of where the avatar is shown.");
        }

        [UnityTest]
        public IEnumerator TheDesktopMascot_HasATabOfItsOwn_OnTheAvatarPage()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Open("mascot");
            yield return null;

            // User's request, 2026-12-27: off the tab of the avatar in use, onto its own.
            Assert.That(screen.AvatarTabAt(SetupScreen.MascotTab).Q<DesktopMascotCard>(), Is.Not.Null);
            Assert.That(screen.AvatarTabAt(SetupScreen.MascotTab).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(screen.AvatarTabAt(SetupScreen.AvatarInUseTab).Q<DesktopMascotCard>(), Is.Null);
            Assert.That(_root.Settings.LastSetupPage, Is.EqualTo("mascot"));

            // What moves the avatar, chosen here too (user's request, 2026-12-30), the same choice as the tracking settings'.
            DesktopMascotCard mascot = screen.AvatarTabAt(SetupScreen.MascotTab).Q<DesktopMascotCard>();
            mascot.Motion.value = 1;
            yield return null;
            Assert.That(_avatars.Motion.Value, Is.EqualTo(AvatarMotion.Auto));
            Assert.That(_root.Content.Q<TrackingCard>().Motion.value, Is.EqualTo(1), "The tracking settings show the same.");
            _avatars.SetMotion(AvatarMotion.Tracking);
            yield return null;
            Assert.That(mascot.Motion.value, Is.EqualTo(0), "And it follows a choice made elsewhere.");
        }

        [UnityTest]
        public IEnumerator TheGameScreen_IsCapturedFromHere_AndItsCardShowsTheSameChoice()
        {
            QuickCaptureCard card = _root.Content.Q<QuickCaptureCard>();
            CaptureSourceCard own = _root.Content.Q<CaptureSourceCard>();
            Assert.That(card.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "On the first page.");

            card.Capture.value = true;
            yield return null;
            Assert.That(_game.Starts, Is.EqualTo(1));

            // A source that is stopped tells nothing when a device is chosen, so the choice itself tells the other place.
            card.Devices.value = "Board A";
            yield return null;
            Assert.That(_game.SelectedDeviceId, Is.EqualTo("Board A"));
            Assert.That(own.Devices.value, Is.EqualTo("Board A"));
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo("board"), "The board's sound comes with it, as on its own Card.");

            card.Input.value = CaptureSourceCard.WindowInput;
            yield return null;
            Assert.That(_game.SelectedDeviceId, Is.Null, "The board is let go, for a window to be chosen.");
            Assert.That(own.Input.value, Is.EqualTo(CaptureSourceCard.WindowInput));
            Assert.That(card.Devices.Choices.Select(choice => choice.Id), Is.EqualTo(new[] { string.Empty, CaptureWindow.IdOf("game.exe") }));

            own.Devices.value = CaptureWindow.IdOf("game.exe");
            yield return null;
            Assert.That(card.Devices.value, Is.EqualTo(CaptureWindow.IdOf("game.exe")), "A choice on its own Card shows here.");
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo(AudioApplication.IdOf("game.exe")), "The game's own sound.");

            _game.SetStatus(CaptureState.Unavailable, CaptureProblem.None);
            yield return null;
            Assert.That(card.Status.TextKey, Is.EqualTo(CaptureStrings.NotFound));
            Assert.That(card.ProblemKey, Is.EqualTo(CaptureStrings.ProblemWindowNotFound), "What to do, about the game's window.");
        }

        [UnityTest]
        public IEnumerator TheMicrophone_IsChosenAndMutedHere_AsOnTheAudioCard()
        {
            QuickMicrophoneCard card = _root.Content.Q<QuickMicrophoneCard>();
            Assert.That(card.Devices.value, Is.EqualTo("mic"));

            card.Devices.value = "board";
            yield return null;
            Assert.That(_audio.Microphone.Options.Value.DeviceId, Is.EqualTo("board"));

            card.Mute.value = true;
            yield return null;
            Assert.That(_audio.Microphone.Options.Value.Muted, Is.True);

            _audio.Microphone.Report(AudioSourceState.Running, AudioProblem.None);
            yield return null;
            Assert.That(card.Status.TextKey, Is.EqualTo(AudioStrings.Muted), "Muted, in its state.");

            _audio.Microphone.SetOptions(_audio.Microphone.Options.Value.WithMuted(false));
            _audio.Microphone.Report(AudioSourceState.Error, AudioProblem.AccessDenied);
            yield return null;
            Assert.That(card.Mute.value, Is.False, "It follows a change made elsewhere.");
            Assert.That(card.ProblemKey, Is.EqualTo(AudioStrings.ProblemAccessDenied));
        }

        [UnityTest]
        public IEnumerator TheDestinationAndTheKey_AreSetHere_AndTheUrlOnlyForAnotherServer()
        {
            QuickStreamingCard card = _root.Content.Q<QuickStreamingCard>();
            Assert.That(card.UrlRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "YouTube's URL is already set.");
            Assert.That(card.KeyText.text, Is.EqualTo("未登録"));

            card.Destination.value = StreamingCard.DestinationIndex(StreamDestinationKind.CustomRtmp);
            yield return null;
            Assert.That(_streaming.Options.Value.Destination, Is.EqualTo(StreamDestinationKind.CustomRtmp));
            Assert.That(card.UrlRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

            Submit(card.RegisterButton);
            yield return null;
            yield return null;
            TextInput field = _root.Dialogs.Current.Q<TextInput>();
            Assert.That(field.Masked, Is.True, "The key is entered masked, as on the streaming Card.");
            field.value = "abcd";
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;
            Assert.That(_streaming.Key, Is.EqualTo("abcd"));
            Assert.That(card.KeyText.text, Is.EqualTo("登録済み"));
            Assert.That(card.Status.TextKey, Is.EqualTo(QuickSettingsStrings.StreamingSet), "The key, and the server's URL kept from YouTube.");

            _streaming.SetOptions(_streaming.Options.Value.WithServerUrl(string.Empty));
            yield return null;
            Assert.That(card.Status.TextKey, Is.EqualTo(QuickSettingsStrings.StreamingNoUrl), "Another server needs its URL.");
            Assert.That(card.Step.Ready, Is.False);

            card.Destination.value = (int)StreamDestinationKind.YouTube;
            yield return null;
            Assert.That(card.Status.TextKey, Is.EqualTo(QuickSettingsStrings.StreamingSet));
            Assert.That(card.Step.Ready, Is.True);

            _streaming.SetState(StreamingState.Live);
            yield return null;
            Assert.That(card.Locked.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "While streaming, nothing can change, and it says why.");
            Assert.That(card.RegisterButton.enabledInHierarchy, Is.False);
            Assert.That(card.Destination.enabledInHierarchy, Is.False);
        }

        [UnityTest]
        public IEnumerator TheConnection_CanBeTestedHere()
        {
            QuickStreamingCard card = _root.Content.Q<QuickStreamingCard>();
            Assert.That(card.TestResult.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            Submit(card.TestButton);
            yield return null;
            yield return null;
            Assert.That(card.TestResult.text, Is.EqualTo("接続できました。"));

            _streaming.TestResult = StreamingProblem.Rejected;
            Submit(card.TestButton);
            yield return null;
            yield return null;
            Assert.That(card.TestResult.text, Does.Contain("ストリームキー"));

            _streaming.SetOptions(_streaming.Options.Value.WithServerUrl("rtmp://localhost/other"));
            yield return null;
            Assert.That(card.TestResult.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "It was about another server.");

            _streaming.SetState(StreamingState.Live);
            yield return null;
            Assert.That(card.TestButton.enabledInHierarchy, Is.False);
        }

        [UnityTest]
        public IEnumerator TheKey_CanBeRemovedHere_AfterAConfirmation()
        {
            QuickStreamingCard card = _root.Content.Q<QuickStreamingCard>();
            Assert.That(card.RemoveButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Nothing to remove yet.");

            _streaming.SetStreamKey("key");
            yield return null;
            Assert.That(card.RemoveButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

            Submit(card.RemoveButton);
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Not.Null, "Removing is confirmed first.");
            Assert.That(_streaming.Options.Value.KeyRegistered, Is.True, "Not yet removed.");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;
            Assert.That(_streaming.Options.Value.KeyRegistered, Is.False);
            Assert.That(card.RemoveButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.Status.TextKey, Is.EqualTo(QuickSettingsStrings.StreamingNoKey));
        }

        [UnityTest]
        public IEnumerator TheDevices_AreSearchedAgain_BesideTheirChoice_AndTheTrackingCanBeChecked()
        {
            QuickMotionCard motion = _root.Content.Q<QuickMotionCard>();
            QuickCaptureCard capture = _root.Content.Q<QuickCaptureCard>();
            yield return null;

            // User's request, 2026-12-29: no row of its own named "Device list"; the button sits by the device.
            Assert.That(motion.RefreshButton.parent, Is.SameAs(motion.Devices.parent));
            Assert.That(capture.RefreshButton.parent, Is.SameAs(capture.Devices.parent));
            Assert.That(motion.RefreshButton.TextKey, Is.EqualTo(CaptureStrings.RefreshButton));

            Assert.That(motion.Check.Collapsible, Is.True);
            Assert.That(motion.Check.Expanded, Is.False, "Folded at first (user's request, 2026-12-29).");
            Assert.That(motion.Check.Q<TrackingPreview>(), Is.Not.Null, "The camera's picture and what tracking finds, as on the tracking Card.");
            Assert.That(motion.TrackingRows, Has.Member(motion.Check), "Hidden with the other tracking rows for the automatic motion.");
        }

        [UnityTest]
        public IEnumerator TheSteps_AreNumbered_AndTheLastCardNamesTheOnesNotReady()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            QuickStep[] steps =
            {
                screen.Q<QuickAvatarCard>().Step,
                screen.Q<QuickMotionCard>().Step,
                screen.Q<QuickCaptureCard>().Step,
                screen.Q<QuickMicrophoneCard>().Step,
                BgmStep(screen),
                screen.Q<QuickStreamingCard>().Step,
            };
            Assert.That(steps.Select(step => step.NumberText), Is.EqualTo(new[] { "STEP 1", "STEP 2", "STEP 3", "STEP 4", "STEP 5", "STEP 6" }), "Numbered as shown: the rendering step is not there without its service.");
            Assert.That(
                steps.Select(step => step.Need),
                Is.EqualTo(new[] { QuickStepNeed.Required, QuickStepNeed.Required, QuickStepNeed.Optional, QuickStepNeed.Recommended, QuickStepNeed.Optional, QuickStepNeed.Required }),
                "The game screen is optional; streaming goes on without the microphone (user's request, 2026-12-29).");
            Assert.That(steps.Select(step => step.Card.Q<Label>(className: QuickStep.OptionalClass) != null), Is.EqualTo(new[] { false, false, true, true, true, false }), "Every step streaming goes on without says so.");

            Assert.That(screen.PageAt(SetupScreen.QuickPage).Q<BackdropCard>(), Is.Null, "On the stream screen editor (user's request, 2026-12-30).");

            QuickReadyCard ready = screen.Q<QuickReadyCard>();
            Assert.That(ready.Status.Status, Is.EqualTo(StatusKind.Warning));
            Assert.That(ready.Message.text, Is.EqualTo("まだ設定していない手順：STEP 1 アバター、STEP 2 動かし方、STEP 6 配信"), "The microphone does not hold streaming back.");

            _avatars.Add("a", "A");
            _avatars.SetMotion(AvatarMotion.Auto);
            StreamingOptions options = _streaming.Options.Value;
            _streaming.SetOptions(new StreamingOptions(options.Destination, options.ServerUrl, keyRegistered: true, options.Codec, options.Av1Available, options.VideoBitrate));
            yield return null;
            Assert.That(ready.Status.Status, Is.EqualTo(StatusKind.Success), "Every step needed is ready; the game screen and the microphone are not needed.");
            Assert.That(ready.Status.TextKey, Is.EqualTo(QuickSettingsStrings.Ready));
            Assert.That(ready.Message.text, Is.EqualTo("配信の準備ができました。STEP 4 マイク は設定していませんが、そのまま配信できます。"), "The microphone is still named.");

            _audio.Microphone.Report(AudioSourceState.Running, AudioProblem.None);
            yield return null;
            Assert.That(ready.Message.text, Is.EqualTo("配信の準備ができました。配信画面編集で映すものを並べて、ライブ画面で配信を始めてください。"));

            string opened = null;
            _root.Shell.Opened += id => opened = id;
            Assert.That(ready.Query<ActionButton>().ToList(), Is.EqualTo(new[] { ready.GoEditor }), "One way on (user's request, 2026-12-31).");
            Submit(ready.GoEditor);
            yield return null;
            Assert.That(opened, Is.EqualTo("stream-screen"));
        }

        [UnityTest]
        public IEnumerator AnAvatar_IsAddedHere_WithoutLeavingThePage()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            QuickAvatarCard card = screen.Q<QuickAvatarCard>();
            Assert.That(card.SampleButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "The sample, as on the registration tab.");
            Assert.That(card.FileButton.Variant, Is.EqualTo(ButtonVariant.Secondary), "The page's one Primary is the way to the live screen.");

            Submit(card.SampleButton);
            yield return null;
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Not.Null, "Its terms are asked about as for any model.");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Imported, Is.EqualTo(new[] { "C:\\app\\Samples\\sample.vrm" }));
            Assert.That(screen.Tabs.value, Is.EqualTo(SetupScreen.QuickPage), "Still on the quick settings (user's request, 2026-12-29).");
        }

        [UnityTest]
        public IEnumerator TheKeyButton_SaysChange_OnceAKeyIsRegistered()
        {
            QuickStreamingCard card = _root.Content.Q<QuickStreamingCard>();
            Assert.That(card.RegisterButton.TextKey, Is.EqualTo(StreamingCardStrings.KeyRegister));
            _streaming.SetStreamKey("key");
            yield return null;
            Assert.That(card.RegisterButton.TextKey, Is.EqualTo(StreamingCardStrings.KeyChange), "Registering again replaces the key.");
            Assert.That(_root.Content.Q<StreamingCard>().RegisterButton.TextKey, Is.EqualTo(StreamingCardStrings.KeyChange), "On the streaming Card too.");
        }

        [Test]
        public void TheUrl_IsAskedHere_OnlyForAnotherServer()
        {
            Assert.That(QuickStreamingCard.AsksUrl(StreamDestinationKind.YouTube), Is.False);
            Assert.That(QuickStreamingCard.AsksUrl(StreamDestinationKind.CustomRtmp), Is.True);
        }

        [Test]
        public void Tracking_IsOffered_UnlessTheAutomaticMotionMovesTheAvatar()
        {
            Assert.That(QuickMotionCard.OffersTracking(AvatarMotion.Tracking), Is.True);
            Assert.That(QuickMotionCard.OffersTracking(AvatarMotion.Auto), Is.False);
            Assert.That(QuickMotionCard.OffersTracking(null), Is.True, "Without avatars, tracking still runs.");
            Assert.That(TrackingCard.MotionAt(TrackingCard.MotionIndex(AvatarMotion.Auto)), Is.EqualTo(AvatarMotion.Auto));
            Assert.That(TrackingCard.MotionAt(TrackingCard.MotionIndex(AvatarMotion.Tracking)), Is.EqualTo(AvatarMotion.Tracking));
            Assert.That(DesktopMascotCard.Labels(null).Leave, Is.EqualTo(DesktopMascotStrings.MenuLeave), "The keys without a localizer.");
        }

        [UnityTest]
        public IEnumerator Bgm_IsAddedAndPlayedHere_AsOnTheAudioPage()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            AudioClipCard bgm = screen.PageAt(SetupScreen.QuickPage).Q<AudioClipCard>();
            Assert.That(bgm, Is.Not.Null, "A step of the quick settings (user's request, 2026-12-29).");
            Assert.That(bgm.AddButton, Is.Not.Null);
            Assert.That(bgm.Q<BgmMixRows>(), Is.Null, "How BGM is mixed stays on the audio page.");

            Submit(bgm.Rows.Single().PlayButton);
            yield return null;
            Assert.That(_bgm.Played, Is.EqualTo(("bgm-1", true)), "It plays from here.");

            Assert.That(bgm.SamplesButton.style.display.value, Is.EqualTo(DisplayStyle.Flex), "The samples are added from here too (user's decision, 2026-12-30).");
            Submit(bgm.SamplesButton);
            yield return null;
            Assert.That(bgm.Rows, Has.Count.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator TheCheck_ShowsTheStreamBesideTheCamera()
        {
            QuickMotionCard motion = _root.Content.Q<QuickMotionCard>();
            yield return null;
            Assert.That(motion.StreamVideo, Is.Not.Null, "The avatar moving, on the stream (user's request, 2026-12-29).");
            Assert.That(motion.StreamVideo.Image.image, Is.Null);
            var texture = new Texture2D(4, 4);
            try
            {
                _streamVideo.Set(texture);
                yield return null;
                Assert.That(motion.StreamVideo.Image.image, Is.SameAs(texture));
            }
            finally
            {
                Object.Destroy(texture);
            }
        }

        private static QuickStep BgmStep(SetupScreen screen)
        {
            Card card = screen.PageAt(SetupScreen.QuickPage).Q<AudioClipCard>().Card;
            return screen.Q<QuickReadyCard>().Steps.Single(step => step.Card == card);
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = target;
                target.SendEvent(submit);
            }
        }

        private sealed class FakePreview : IStreamPreviewSource
        {
            public FakePreview(IReadOnlyObservable<Texture> video)
            {
                Video = video;
            }

            public IReadOnlyObservable<Texture> Video { get; }

            public IReadOnlyObservable<PreviewStats> Stats { get; } = new ObservableValue<PreviewStats>(default);
        }

        private sealed class FakeMascot : IDesktopMascot
        {
            private readonly ObservableValue<bool> _active = new ObservableValue<bool>(false);

            public bool Available => true;

            public IReadOnlyObservable<bool> Active => _active;

            public bool Enter(MascotLabels labels)
            {
                _active.Value = true;
                return true;
            }

            public void Leave()
            {
                _active.Value = false;
            }
        }
    }
}
