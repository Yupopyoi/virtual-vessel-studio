using System;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Settings;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.Tests
{
    /// <summary>Which notices show, and which changes become notices (UI foundation detailed design 7.8).</summary>
    public sealed class AppNoticeRulesTests
    {
        [Test]
        public void Levels_HideWhatTheUserLeftOut_ButErrorsAlwaysShow()
        {
            Assert.That(NotificationPolicy.Shows(NoticeKind.Info, NoticeLevel.All), Is.True);
            Assert.That(NotificationPolicy.Shows(NoticeKind.Success, NoticeLevel.WarningsAndErrors), Is.False);
            Assert.That(NotificationPolicy.Shows(NoticeKind.Warning, NoticeLevel.WarningsAndErrors), Is.True);
            Assert.That(NotificationPolicy.Shows(NoticeKind.Warning, NoticeLevel.ErrorsOnly), Is.False);
            Assert.That(NotificationPolicy.Shows(NoticeKind.Error, NoticeLevel.ErrorsOnly), Is.True);
        }

        [Test]
        public void AProgressNotice_StaysUntilTheWorkEnds()
        {
            var options = new NotificationOptions();
            var progress = new NoticeRequest(NoticeKind.Info, NoticeText.Of("a"), null, 0, new NoticeProgress(null));

            Assert.That(NotificationPolicy.AutoHideAfter(progress, options), Is.Null);
            Assert.That(NotificationPolicy.AutoHideAfter(new NoticeRequest(NoticeKind.Info, "a", null, 0), options), Is.EqualTo(options.InfoDuration));
        }

        [Test]
        public void NoticeText_ResolvesNestedTexts_AndShowsKeysWithoutALocalizer()
        {
            var text = new NoticeText("outer", ("feature", new NoticeText("inner")));

            Assert.That(NoticeText.Resolve(null, text), Is.EqualTo("[outer]"));
            Assert.That(NoticeText.Resolve(null, null), Is.Empty);
            Assert.That(NoticeText.Of(null), Is.Null);
        }

        [Test]
        public void TheNoticeLevel_IsReadFromTheFile_AndAnUnknownOneShowsAll()
        {
            var choices = new UiSettingsChoices(new[] { "lavender" }, new[] { "NotoSans" }, new[] { "en" }, "en", false);
            var settings = UiSettings.CreateDefault("en");
            Assert.That(UiSettingsResolver.Resolve(settings, choices).Value.NoticeLevel, Is.EqualTo(NoticeLevel.All), "The default.");

            settings.NoticeLevel = UiSettingsResolver.NoticesErrors;
            Assert.That(UiSettingsResolver.Resolve(settings, choices).Value.NoticeLevel, Is.EqualTo(NoticeLevel.ErrorsOnly));

            settings.NoticeLevel = "loud";
            (ResolvedUiSettings resolved, var warnings) = UiSettingsResolver.Resolve(settings, choices);
            Assert.That(resolved.NoticeLevel, Is.EqualTo(NoticeLevel.All));
            Assert.That(warnings.Any(w => w.Contains("noticeLevel")), Is.True);

            foreach (NoticeLevel level in (NoticeLevel[])Enum.GetValues(typeof(NoticeLevel)))
            {
                Assert.That(AppSettingsCard.ParseNoticeLevelId(UiSettingsResolver.ToText(level)), Is.EqualTo(level), "The choice ids go both ways.");
            }
        }

        [Test]
        public void AStatus_TellsOfAProblemWhenItBegins_NotAtTheFirstLook()
        {
            NoticeText feature = NoticeText.Of("setup.tracking.title");
            var running = new StatusView(StatusKind.Success, "running", null);
            var missing = new StatusView(StatusKind.Warning, "waiting", "problem.notfound");
            var failed = new StatusView(StatusKind.Error, "failed", "problem.inuse");
            var muted = new StatusView(StatusKind.Warning, "muted", null);

            Assert.That(AppNoticeRules.Status(feature, null, missing), Is.Null, "Starting the application lists nothing.");
            Assert.That(AppNoticeRules.Status(feature, missing, missing), Is.Null, "Not again while it lasts.");
            Assert.That(AppNoticeRules.Status(feature, missing, running), Is.Null, "Getting better needs no notice.");
            Assert.That(AppNoticeRules.Status(feature, running, muted), Is.Null, "A mode the user chose is no problem.");

            NoticeSpec warning = AppNoticeRules.Status(feature, running, missing).Value;
            Assert.That(warning.Kind, Is.EqualTo(NoticeKind.Warning));
            Assert.That(warning.Title.Key, Is.EqualTo(AppNoticeRules.StatusTitle));
            Assert.That(((NoticeText)warning.Title.Args[0].Value).Key, Is.EqualTo("setup.tracking.title"), "Says which feature.");
            Assert.That(((NoticeText)warning.Title.Args[1].Value).Key, Is.EqualTo("waiting"));
            Assert.That(warning.Body.Key, Is.EqualTo("problem.notfound"), "Says what to do.");
            Assert.That(AppNoticeRules.Status(feature, missing, failed).Value.Kind, Is.EqualTo(NoticeKind.Error));
        }

        [Test]
        public void AStream_TellsItsStartEndCutsAndFailures_EvenWhenAStateWasMissed()
        {
            Assert.That(Key(AppNoticeRules.Streaming(StreamingState.Connecting, StreamingState.Live, StreamingProblem.None)), Is.EqualTo(AppNoticeRules.StreamStarted));
            Assert.That(Key(AppNoticeRules.Streaming(StreamingState.Idle, StreamingState.Live, StreamingProblem.None)), Is.EqualTo(AppNoticeRules.StreamStarted), "Connecting was too short to see.");
            Assert.That(AppNoticeRules.Streaming(StreamingState.Live, StreamingState.Reconnecting, StreamingProblem.None).Value.Kind, Is.EqualTo(NoticeKind.Warning));
            Assert.That(Key(AppNoticeRules.Streaming(StreamingState.Reconnecting, StreamingState.Live, StreamingProblem.None)), Is.EqualTo(AppNoticeRules.StreamReconnected));
            Assert.That(Key(AppNoticeRules.Streaming(StreamingState.Live, StreamingState.Idle, StreamingProblem.None)), Is.EqualTo(AppNoticeRules.StreamEnded), "Stopping was too short to see.");
            Assert.That(AppNoticeRules.Streaming(StreamingState.Failed, StreamingState.Idle, StreamingProblem.None), Is.Null, "Clearing a failure is no end of a stream.");

            NoticeSpec failed = AppNoticeRules.Streaming(StreamingState.Connecting, StreamingState.Failed, StreamingProblem.NoStreamKey).Value;
            Assert.That(failed.Kind, Is.EqualTo(NoticeKind.Error));
            Assert.That(failed.Body.Key, Is.EqualTo(StreamControl.ProblemKey(StreamingProblem.NoStreamKey)), "The same advice as the live screen.");
        }

        [Test]
        public void AnInterruptedRecording_SaysHowMuchIsSaved_AndWhere()
        {
            NoticeSpec saved = AppNoticeRules.Interrupted(new InterruptedRecording(@"C:\Videos\clip.mp4", true, TimeSpan.FromSeconds(754.6)));
            Assert.That(saved.Body.Key, Is.EqualTo(AppNoticeRules.RecordingInterruptedBody));
            Assert.That(saved.Body.Args.Select(a => a.Value), Is.EqualTo(new object[] { "00:12:34", @"C:\Videos\clip.mp4" }));

            NoticeSpec broken = AppNoticeRules.Interrupted(new InterruptedRecording(@"C:\Videos\clip.mp4", false, TimeSpan.Zero));
            Assert.That(broken.Body.Key, Is.EqualTo(AppNoticeRules.RecordingInterruptedUnplayableBody));
        }

        [Test]
        public void ARecording_TellsItsStartTheFileItSavedAndFailures()
        {
            Assert.That(Key(AppNoticeRules.Recording(RecordingState.Starting, RecordingState.Recording, RecordingProblem.None, null)), Is.EqualTo(AppNoticeRules.RecordingStarted));

            NoticeSpec saved = AppNoticeRules.Recording(RecordingState.Stopping, RecordingState.Idle, RecordingProblem.None, @"C:\Videos\2026-12-05 21-00-00.mp4").Value;
            Assert.That(saved.Kind, Is.EqualTo(NoticeKind.Success));
            Assert.That(saved.Body.Args.Single().Value, Is.EqualTo("2026-12-05 21-00-00.mp4"), "Only the file's name.");

            Assert.That(AppNoticeRules.Recording(RecordingState.Recording, RecordingState.Failed, RecordingProblem.FolderUnavailable, null).Value.Kind, Is.EqualTo(NoticeKind.Error));
            Assert.That(AppNoticeRules.Recording(RecordingState.Failed, RecordingState.Idle, RecordingProblem.None, null), Is.Null);
        }

        [Test]
        public void LowSpace_IsBelowTheLimit_AndUnknownSpaceIsNot()
        {
            Assert.That(AppNoticeRules.IsLowSpace(AppNoticeRules.LowSpaceBytes - 1), Is.True);
            Assert.That(AppNoticeRules.IsLowSpace(AppNoticeRules.LowSpaceBytes), Is.False);
            Assert.That(AppNoticeRules.IsLowSpace(null), Is.False);
        }

        [Test]
        public void DroppedFrames_WarnOfABurst_ThenStayQuietForAWhile()
        {
            var watch = default(DropWatch);
            bool warn;
            (watch, warn) = watch.Next(true, 100, 1000);
            Assert.That(warn, Is.False, "The first look only starts counting.");

            (watch, warn) = watch.Next(true, 110, 1000 + DropWatch.WindowSeconds);
            Assert.That(warn, Is.False, "A few frames are no burst.");

            (watch, warn) = watch.Next(true, 110 + DropWatch.Burst, 1000 + (2 * DropWatch.WindowSeconds));
            Assert.That(warn, Is.True);

            (watch, warn) = watch.Next(true, 110 + (3 * DropWatch.Burst), 1000 + (3 * DropWatch.WindowSeconds));
            Assert.That(warn, Is.False, "Quiet after a warning.");

            double later = 1000 + (2 * DropWatch.WindowSeconds) + DropWatch.QuietSeconds;
            (watch, _) = watch.Next(true, 200, later);
            (watch, warn) = watch.Next(true, 200 + DropWatch.Burst, later + DropWatch.WindowSeconds);
            Assert.That(warn, Is.True, "Warns again after the quiet time.");

            (watch, _) = watch.Next(false, 0, later + 20);
            (_, warn) = watch.Next(true, 500, later + 400);
            Assert.That(warn, Is.False, "A new stream starts counting again.");
        }

        [Test]
        public void LongWork_EndsWithItsResult_OrQuietlyWhenTheUserStoppedIt()
        {
            Assert.That(AppNoticeRules.Building(VoiceLabBuildState.Training), Is.True);
            Assert.That(AppNoticeRules.Building(VoiceLabBuildState.Completed), Is.False);
            Assert.That(AppNoticeRules.BuildEnded(VoiceLabBuildState.Completed).Value.Kind, Is.EqualTo(NoticeKind.Success));
            Assert.That(AppNoticeRules.BuildEnded(VoiceLabBuildState.Failed).Value.Kind, Is.EqualTo(NoticeKind.Error));
            Assert.That(AppNoticeRules.BuildEnded(VoiceLabBuildState.Cancelled), Is.Null);

            Assert.That(AppNoticeRules.SetupEnded(VoiceLabSetupState.Ready, VoiceLabSetupFailure.None).Value.Kind, Is.EqualTo(NoticeKind.Success));
            NoticeSpec failed = AppNoticeRules.SetupEnded(VoiceLabSetupState.Failed, VoiceLabSetupFailure.DiskFull).Value;
            Assert.That(failed.Title.Key, Is.EqualTo(VoiceLabSetupText.FailureKeys(VoiceLabSetupFailure.DiskFull).Title), "The same advice as Voice Lab.");
            Assert.That(AppNoticeRules.SetupEnded(VoiceLabSetupState.Paused, VoiceLabSetupFailure.None), Is.Null);
        }

        private static string Key(NoticeSpec? spec)
        {
            return spec?.Title.Key;
        }
    }
}
