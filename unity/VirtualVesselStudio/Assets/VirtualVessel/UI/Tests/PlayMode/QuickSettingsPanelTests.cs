using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Tracking;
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

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _avatars = new AvatarCardPanelTests.FakeAvatars();
            _tracking = new LiveSetupPanelTests.FakeTracking();
            _mascot = new FakeMascot();
            _host = new GameObject(nameof(QuickSettingsPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Avatars = _avatars, Tracking = _tracking, Mascot = _mascot }));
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
