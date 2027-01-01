using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.Time;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.Screens;
using VirtualVessel.Updates;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The application's updates: the Card on the app page, the question, and the notices (docs/&lt;lang&gt;/ui/screens/setup.md 21).</summary>
    public sealed class AppUpdateCardTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeUpdates _updates;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _updates = new FakeUpdates();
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
        public IEnumerator TheCard_OffersWhatCanBeDoneNow()
        {
            yield return Build();
            AppUpdateCard card = Card();
            Assert.That(card.StateLabel.text, Is.EqualTo("1.0.0"));
            Press(card.Button);
            Assert.That(_updates.Asked, Is.EqualTo(new[] { nameof(IAppUpdates.Check) }));
            Assert.That(card.SkipButton.style.display.value, Is.EqualTo(DisplayStyle.None));

            _updates.Status = new AppUpdateStatus(AppUpdateState.Checking);
            card.Show();
            Assert.That(card.Button.enabledSelf, Is.False);

            _updates.Status = new AppUpdateStatus(AppUpdateState.Downloading, FakeUpdates.Release, 0.42f);
            card.Show();
            Assert.That(card.StateLabel.text, Does.Contain("1.1.0").And.Contain("42%"));
            Press(card.Button);
            Assert.That(_updates.Asked.Last(), Is.EqualTo(nameof(IAppUpdates.Cancel)));

            _updates.Status = new AppUpdateStatus(AppUpdateState.Failed, FakeUpdates.Release, problem: AppUpdateProblem.DiskSpace);
            card.Show();
            Assert.That(card.Problem.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.Problem.TextKey, Is.EqualTo(AppUpdateStrings.ProblemDiskSpace));
            Assert.That(card.Button.TextKey, Is.EqualTo(AppUpdateStrings.Update), "Trying again is possible.");
        }

        [UnityTest]
        public IEnumerator AProblem_StaysInsideItsChip_AndApartFromTheButtons([Values("ja", "en")] string language)
        {
            yield return Build();
            _root.Settings.SetLanguage(language);
            AppUpdateCard card = Card();
            card.style.width = 480;
            foreach (AppUpdateProblem problem in Enum.GetValues(typeof(AppUpdateProblem)).Cast<AppUpdateProblem>().Where(problem => problem != AppUpdateProblem.None))
            {
                _updates.Status = new AppUpdateStatus(AppUpdateState.Failed, FakeUpdates.Release, problem: problem);
                card.Show();
                yield return null;
                yield return null;
                Label text = card.Problem.Q<Label>(className: "vv-chip__label");
                float needed = text.MeasureTextSize(text.text, text.contentRect.width, VisualElement.MeasureMode.AtMost, 0, VisualElement.MeasureMode.Undefined).y;
                Assert.That(text.worldBound.xMax, Is.LessThanOrEqualTo(card.Problem.worldBound.xMax + 0.5f), problem.ToString());
                Assert.That(text.contentRect.height, Is.GreaterThanOrEqualTo(needed - 0.5f), problem.ToString());
                Assert.That(card.Problem.worldBound.Overlaps(card.SkipButton.worldBound), Is.False, problem.ToString());
                Assert.That(card.Problem.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 0.5f), problem.ToString());
            }
        }

        [UnityTest]
        public IEnumerator Skipping_LeavesTheUpdateOnOffer()
        {
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release);
            yield return Build();
            AppUpdateCard card = Card();
            Assert.That(card.Button.Variant, Is.EqualTo(ButtonVariant.Primary));

            Press(card.SkipButton);

            Assert.That(_updates.IsSkipped, Is.True);
            Assert.That(card.SkipButton.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.Button.TextKey, Is.EqualTo(AppUpdateStrings.Update));
        }

        [UnityTest]
        public IEnumerator TheSetting_IsPassedOn()
        {
            yield return Build();
            Card().Automatic.value = false;
            yield return null;
            Assert.That(_updates.CheckAutomatically, Is.False);
        }

        [UnityTest]
        public IEnumerator ANewVersionFoundByItself_IsTold_AndItsButtonAsksWithTheChanges()
        {
            yield return Build();
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release, told: false);
            _root.AppNotices.Look();
            _root.AppNotices.Look();
            Notice notice = _root.Notifications.Visible.Single();
            Assert.That(notice.Title.text, Does.Contain("1.1.0"));

            Press(notice.ActionButton);
            yield return null;

            Assert.That(_root.Notifications.Visible, Is.Empty);
            string[] changes = _root.Dialogs.Current.Query<Label>(className: AppUpdateDialog.HighlightClass).ToList().Select(label => label.text).ToArray();
            Assert.That(changes, Is.EqualTo(new[] { "・The app can update itself", "・Fingers <b>spread</b> as yours do" }));
            Assert.That(_root.Dialogs.Current.Q<Label>(className: AppUpdateDialog.HighlightClass).enableRichText, Is.False);
            Assert.That(_updates.Asked, Is.Empty, "Nothing begins before the answer.");

            Press(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_updates.Asked, Is.EqualTo(new[] { nameof(IAppUpdates.Install) }));
        }

        [UnityTest]
        public IEnumerator DuringAStreamOrARecording_NoUpdateBegins()
        {
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release, told: false);
            yield return Build();
            _root.AppNotices.Look();
            _updates.IsLive = true;
            AppUpdateCard card = Card();
            card.Show();
            Assert.That(card.Button.enabledSelf, Is.False);
            Assert.That(card.StateLabel.text, Does.Contain("after the stream or recording"));

            // The notice was there before.
            Press(_root.Notifications.Visible.Single().ActionButton);
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Null);
            Assert.That(_root.Notifications.Visible.Single().Request.TitleKey, Is.EqualTo(AppUpdateStrings.Live));

            _updates.IsLive = false;
            card.Show();
            Assert.That(card.Button.enabledSelf, Is.True);

            // It begins while the question is open.
            Press(card.Button);
            yield return null;
            _updates.IsLive = true;
            Press(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_updates.Asked, Is.Empty);
        }

        [UnityTest]
        public IEnumerator AVersionFoundDuringAStream_IsToldAfterwards()
        {
            _updates.IsLive = true;
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release, told: false);
            yield return Build();
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible, Is.Empty);

            _updates.IsLive = false;
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Single().Title.text, Does.Contain("1.1.0"));
        }

        [UnityTest]
        public IEnumerator TheNoticesOfUpdates_ShowAtAnyLevel()
        {
            _updates.Last = LastUpdate.Updated;
            yield return Build();
            _root.Settings.SetNoticeLevel(NoticeLevel.ErrorsOnly);
            yield return null;
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Single().Kind, Is.EqualTo(NoticeKind.Success), "Updated.");

            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release, told: false);
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Count(notice => notice.ActionButton != null), Is.EqualTo(1), "A new version.");

            _updates.Status = new AppUpdateStatus(AppUpdateState.Downloading, FakeUpdates.Release, 0.5f);
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Count(notice => notice.Meter != null), Is.EqualTo(1), "The progress.");
        }

        [UnityTest]
        public IEnumerator ACopyThatCannotReplaceItself_IsSentToThePage()
        {
            _updates.Installable = false;
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release);
            yield return Build();
            Press(Card().Button);
            yield return null;
            Press(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_updates.Asked, Is.EqualTo(new[] { nameof(IAppUpdates.OpenPage) }));
        }

        [UnityTest]
        public IEnumerator AVersionAlreadyTold_ShowsNoNotice()
        {
            _updates.Status = new AppUpdateStatus(AppUpdateState.Available, FakeUpdates.Release);
            yield return Build();
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TheUpdate_IsFollowed_AndAFailureSaysWhatToDo()
        {
            yield return Build();
            _updates.Status = new AppUpdateStatus(AppUpdateState.Downloading, FakeUpdates.Release, 0.5f);
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Single().Meter.Progress, Is.EqualTo(0.5f));

            _updates.Status = new AppUpdateStatus(AppUpdateState.Failed, FakeUpdates.Release, problem: AppUpdateProblem.Connection);
            _root.AppNotices.Look();
            Notice notice = _root.Notifications.Visible.Single();
            Assert.That(notice.Kind, Is.EqualTo(NoticeKind.Error));
            Assert.That(notice.Request.BodyKey, Is.EqualTo(AppUpdateStrings.ProblemConnection));
        }

        [UnityTest]
        public IEnumerator TheStartAfterAnUpdate_SaysWhatItCameTo([Values(LastUpdate.Updated, LastUpdate.PutBack)] LastUpdate last)
        {
            _updates.Last = last;
            yield return Build();
            _root.AppNotices.Look();
            _root.AppNotices.Look();
            Assert.That(_root.Notifications.Visible.Single().Kind, Is.EqualTo(last == LastUpdate.Updated ? NoticeKind.Success : NoticeKind.Error));
        }

        private static void Press(ActionButton button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private IEnumerator Build()
        {
            _host = new GameObject(nameof(AppUpdateCardTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, true, screens: new ScreenServices { Updates = _updates }));
            _root.Settings.SetLanguage("en");
            _root.Shell.Open("setup");
            ((SetupScreen)_root.Shell.Host.GetScreen("setup")).Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
        }

        private AppUpdateCard Card()
        {
            return ((SetupScreen)_root.Shell.Host.GetScreen("setup")).PageAt(SetupScreen.AppPage).Q<AppUpdateCard>();
        }
    }
}
