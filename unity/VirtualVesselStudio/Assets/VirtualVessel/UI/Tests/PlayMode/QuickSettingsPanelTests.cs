using System;
using System.Collections;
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
        private AudioPanelTests.FakeAudio _audio;
        private StreamPanelTests.FakeStreaming _streaming;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _avatars = new AvatarCardPanelTests.FakeAvatars();
            _tracking = new LiveSetupPanelTests.FakeTracking();
            _mascot = new FakeMascot();
            _game = new LiveSetupPanelTests.FakeDeviceSource("game", CaptureSourceKind.GameCapture);
            _game.Devices = new[] { new CaptureDevice("Board A", "Board A"), new CaptureDevice(CaptureWindow.IdOf("game.exe"), "Game") };
            _audio = new AudioPanelTests.FakeAudio();
            _streaming = new StreamPanelTests.FakeStreaming();
            _host = new GameObject(nameof(QuickSettingsPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices
            {
                Avatars = _avatars,
                Tracking = _tracking,
                Mascot = _mascot,
                Captures = new LiveSetupPanelTests.FakeSources(_game),
                Audio = _audio,
                Streaming = _streaming,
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
            QuickSettingsCard card = _root.Content.Q<QuickSettingsCard>();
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
            QuickSettingsCard card = _root.Content.Q<QuickSettingsCard>();
            Assert.That(card.TrackRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

            card.Track.value = true;
            yield return null;
            Assert.That(_tracking.State.Value, Is.EqualTo(TrackingState.Running));
            Assert.That(card.TrackStatus.TextKey, Is.EqualTo(TrackingCard.Describe(TrackingState.Running, TrackingProblem.None).StateKey), "Its state beside the switch.");

            card.Track.value = false;
            yield return null;
            Assert.That(_tracking.State.Value, Is.EqualTo(TrackingState.Stopped));

            // The automatic motion moves the avatar without tracking, so there is nothing to turn on.
            card.Motion.value = 1;
            yield return null;
            Assert.That(_avatars.Motion.Value, Is.EqualTo(AvatarMotion.Auto));
            Assert.That(card.TrackRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            _avatars.SetMotion(AvatarMotion.Tracking);
            yield return null;
            Assert.That(card.Motion.value, Is.EqualTo(0), "It follows a change made elsewhere.");
            Assert.That(card.TrackRow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        }

        [UnityTest]
        public IEnumerator TheDesktop_CanBeChosenOnceAnAvatarIsShown_AndTheChoiceFollowsTheMascot()
        {
            QuickSettingsCard card = _root.Content.Q<QuickSettingsCard>();
            Assert.That(card.Where.IsItemEnabled(QuickSettingsCard.Desktop), Is.False, "No avatar shown yet.");
            Assert.That(card.Where.TooltipKey, Is.EqualTo(DesktopMascotStrings.NeedsAvatar), "Its tooltip tells why.");

            _avatars.Add("a", "A");
            yield return null;
            Assert.That(card.Where.IsItemEnabled(QuickSettingsCard.Desktop), Is.True);
            Assert.That(card.Where.TooltipKey, Is.Null);

            card.Where.value = QuickSettingsCard.Desktop;
            yield return null;
            Assert.That(_mascot.Entered, Is.EqualTo(1));
            Assert.That(_mascot.Labels.Leave, Is.Not.Null.And.Not.Empty, "The mascot's menu text.");
            Assert.That(card.Where.value, Is.EqualTo(QuickSettingsCard.Desktop));

            // Leaving from the mascot's own menu puts the choice back.
            _mascot.Leave();
            yield return null;
            Assert.That(card.Where.value, Is.EqualTo(QuickSettingsCard.AppWindow));

            card.Where.value = QuickSettingsCard.Desktop;
            yield return null;
            card.Where.value = QuickSettingsCard.AppWindow;
            yield return null;
            Assert.That(_mascot.Active.Value, Is.False, "The app's screen takes the mascot away.");

            // A mascot that could not open leaves the choice on the app's screen.
            _mascot.Fails = true;
            card.Where.value = QuickSettingsCard.Desktop;
            yield return null;
            Assert.That(card.Where.value, Is.EqualTo(QuickSettingsCard.AppWindow));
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

            _streaming.SetState(StreamingState.Live);
            yield return null;
            Assert.That(card.Locked.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "While streaming, nothing can change, and it says why.");
            Assert.That(card.RegisterButton.enabledInHierarchy, Is.False);
            Assert.That(card.Destination.enabledInHierarchy, Is.False);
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
            Assert.That(QuickSettingsCard.OffersTrack(AvatarMotion.Tracking), Is.True);
            Assert.That(QuickSettingsCard.OffersTrack(AvatarMotion.Auto), Is.False);
            Assert.That(QuickSettingsCard.OffersTrack(null), Is.True, "Without avatars, tracking still runs.");
            Assert.That(TrackingCard.MotionAt(TrackingCard.MotionIndex(AvatarMotion.Auto)), Is.EqualTo(AvatarMotion.Auto));
            Assert.That(TrackingCard.MotionAt(TrackingCard.MotionIndex(AvatarMotion.Tracking)), Is.EqualTo(AvatarMotion.Tracking));
            Assert.That(DesktopMascotCard.Labels(null).Leave, Is.EqualTo(DesktopMascotStrings.MenuLeave), "The keys without a localizer.");
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = target;
                target.SendEvent(submit);
            }
        }

        private sealed class FakeMascot : IDesktopMascot
        {
            private readonly ObservableValue<bool> _active = new ObservableValue<bool>(false);

            public bool Available => true;

            public IReadOnlyObservable<bool> Active => _active;

            public int Entered { get; private set; }

            public MascotLabels Labels { get; private set; }

            /// <summary>Whether entering fails, as when the window could not open.</summary>
            public bool Fails { get; set; }

            public bool Enter(MascotLabels labels)
            {
                Entered++;
                Labels = labels;
                if (Fails)
                {
                    return false;
                }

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
