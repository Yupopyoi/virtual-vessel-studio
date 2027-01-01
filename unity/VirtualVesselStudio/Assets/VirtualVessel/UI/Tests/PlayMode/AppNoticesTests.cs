using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The application's state turned into notices (UI foundation detailed design 7.8.4), with fake services.</summary>
    public sealed class AppNoticesTests
    {
        private StreamPanelTests.FakeStreaming _streaming;
        private RecordPanelTests.FakeRecording _recording;
        private LiveSetupPanelTests.FakeTracking _tracking;
        private FakeNotices _notices;
        private AppNotices _app;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _streaming = new StreamPanelTests.FakeStreaming();
            _recording = new RecordPanelTests.FakeRecording();
            _tracking = new LiveSetupPanelTests.FakeTracking();
            _notices = new FakeNotices();
            var services = new ScreenServices { Streaming = _streaming, Recording = _recording, Tracking = _tracking };
            _now = 100;
            _app = new AppNotices(services, _notices, () => _now);
        }

        [Test]
        public void StartingTheApplication_ListsNothing_ThenChangesShow()
        {
            _tracking.Set(TrackingState.Unavailable, TrackingProblem.CameraNotChosen);
            _app.Look();
            Assert.That(_notices.Shown, Is.Empty, "What is not set up yet is not a change.");

            _streaming.SetState(StreamingState.Live);
            _app.Look();
            _streaming.SetState(StreamingState.Idle);
            _app.Look();

            Assert.That(_notices.Shown.Select(n => n.Title.Key), Is.EqualTo(new[] { AppNoticeRules.StreamStarted, AppNoticeRules.StreamEnded }));
            Assert.That(_notices.Shown.All(n => n.Kind == NoticeKind.Success), Is.True);
        }

        [Test]
        public void ATrackingProblem_Shows_ButNobodyInViewDoesNot()
        {
            _tracking.Set(TrackingState.Running, TrackingProblem.None);
            _app.Look();

            _tracking.Set(TrackingState.Running, TrackingProblem.NoPerson);
            _app.Look();
            Assert.That(_notices.Shown, Is.Empty, "Stepping away is no problem to announce.");

            _tracking.Set(TrackingState.Unavailable, TrackingProblem.CameraNotFound);
            _app.Look();
            Assert.That(_notices.Shown.Single().Kind, Is.EqualTo(NoticeKind.Warning));
            Assert.That(_notices.Shown.Single().Body.Key, Is.EqualTo(TrackingStrings.ProblemNotFound));
        }

        [Test]
        public void ARecordingTheLastRunDidNotEnd_IsToldOnce_AlsoWhenFoundLater()
        {
            _app.Look();
            _recording.Interrupt(new InterruptedRecording(@"C:\Videos\clip.mp4", true, TimeSpan.FromSeconds(754)));
            _app.Look();
            _app.Look();

            NoticeSpec expected = AppNoticeRules.Interrupted(_recording.Interrupted);
            Assert.That(_notices.Shown.Single().Title.Key, Is.EqualTo(expected.Title.Key));
            Assert.That(_notices.Shown.Single().Kind, Is.EqualTo(NoticeKind.Warning));
        }

        [Test]
        public void ARecording_TellsItStarted_AndWhichFileItSaved()
        {
            _app.Look();
            _recording.SetState(RecordingState.Recording);
            _app.Look();
            _recording.Finish(@"C:\Videos\clip.mp4");
            _app.Look();

            Assert.That(_notices.Shown.Select(n => n.Title.Key), Is.EqualTo(new[] { AppNoticeRules.RecordingStarted, AppNoticeRules.RecordingSaved }));
            Assert.That(_notices.Shown[1].Body.Args.Single().Value, Is.EqualTo("clip.mp4"));
            Assert.That(_notices.Shown.Any(n => n.Title.Key == AppNoticeRules.LowSpace), Is.False, "12.5 GB is enough.");
        }

        [Test]
        public void AnUnstableStream_WarnsOnce()
        {
            _streaming.SetState(StreamingState.Live);
            _app.Look();
            for (int i = 1; i <= 4; i++)
            {
                _now += DropWatch.WindowSeconds;
                _streaming.Stats = new StreamingStats(6_000_000, 0, i * DropWatch.Burst, 0);
                _app.Look();
            }

            Assert.That(_notices.Shown.Count(n => n.Title.Key == AppNoticeRules.StreamUnstable), Is.EqualTo(1));
        }

        private sealed class FakeNotices : INotificationService
        {
            public List<(NoticeKind Kind, NoticeText Title, NoticeText Body)> Shown { get; } = new List<(NoticeKind, NoticeText, NoticeText)>();

            public NoticeAction Action { get; private set; }

            public void Show(NoticeKind kind, string titleKey, string bodyKey = null)
            {
                Show(kind, NoticeText.Of(titleKey), NoticeText.Of(bodyKey));
            }

            public void Show(NoticeKind kind, NoticeText title, NoticeText body, NoticeAction action = null, bool always = false)
            {
                Shown.Add((kind, title, body));
                Action = action;
            }

            public NoticeProgress BeginProgress(NoticeText title, NoticeText detail = null, bool always = false)
            {
                return new NoticeProgress(null);
            }
        }
    }
}
