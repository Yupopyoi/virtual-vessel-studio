using System;
using System.IO;
using VirtualVessel.Application.Updates;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.Notifications
{
    /// <summary>A notice to show: its kind, title, and body.</summary>
    public readonly struct NoticeSpec
    {
        public NoticeSpec(NoticeKind kind, NoticeText title, NoticeText body = null)
        {
            Kind = kind;
            Title = title;
            Body = body;
        }

        public NoticeKind Kind { get; }

        public NoticeText Title { get; }

        public NoticeText Body { get; }
    }

    /// <summary>A status as a card shows it: shape and color, the state's text, and what to do (null for nothing).</summary>
    public readonly struct StatusView : IEquatable<StatusView>
    {
        public StatusView(StatusKind kind, string stateKey, string problemKey)
        {
            Kind = kind;
            StateKey = stateKey;
            ProblemKey = problemKey;
        }

        public StatusKind Kind { get; }

        public string StateKey { get; }

        public string ProblemKey { get; }

        public static StatusView Of((StatusKind Kind, string StateKey, string ProblemKey) described)
        {
            return new StatusView(described.Kind, described.StateKey, described.ProblemKey);
        }

        public bool Equals(StatusView other)
        {
            return Kind == other.Kind
                && string.Equals(StateKey, other.StateKey, StringComparison.Ordinal)
                && string.Equals(ProblemKey, other.ProblemKey, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is StatusView other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Kind, StateKey, ProblemKey);
        }
    }

    /// <summary>
    /// Watches the dropped frames of a live stream: a burst within one window warns, and no second warning
    /// comes for a while, so an unstable line does not fill the screen (UI foundation detailed design 7.8.4).
    /// </summary>
    public readonly struct DropWatch
    {
        /// <summary>The window over which dropped frames are counted.</summary>
        public const double WindowSeconds = 10;

        /// <summary>About a second of video at 30 fps lost within one window.</summary>
        public const long Burst = 30;

        /// <summary>The quiet time after a warning.</summary>
        public const double QuietSeconds = 300;

        private DropWatch(bool watching, double windowStart, long windowDropped, double lastWarning)
        {
            Watching = watching;
            WindowStart = windowStart;
            WindowDropped = windowDropped;
            LastWarning = lastWarning;
        }

        public bool Watching { get; }

        public double WindowStart { get; }

        public long WindowDropped { get; }

        public double LastWarning { get; }

        /// <summary>
        /// The watch after a look at <paramref name="dropped"/> frames at <paramref name="now"/> seconds, and
        /// whether to warn. Not live starts the count again. Pure.
        /// </summary>
        public (DropWatch Watch, bool Warn) Next(bool live, long dropped, double now)
        {
            if (!live)
            {
                return (new DropWatch(false, now, dropped, LastWarning), false);
            }

            if (!Watching || dropped < WindowDropped)
            {
                return (new DropWatch(true, now, dropped, LastWarning), false);
            }

            if (now - WindowStart < WindowSeconds)
            {
                return (this, false);
            }

            bool burst = dropped - WindowDropped >= Burst;
            bool quiet = LastWarning <= 0 || now - LastWarning >= QuietSeconds;
            bool warn = burst && quiet;
            return (new DropWatch(true, now, dropped, warn ? now : LastWarning), warn);
        }
    }

    /// <summary>
    /// Which changes of the application's state become notices, and what they say (UI foundation detailed
    /// design 7.8.4). Every function here is pure; <see cref="AppNotices"/> reads the state and shows them.
    /// </summary>
    [StringKeys]
    public static class AppNoticeRules
    {
        /// <summary>Below this much free space where recordings go, the user is warned (about 15 minutes at the highest quality).</summary>
        public const long LowSpaceBytes = 5L * 1024 * 1024 * 1024;

        public const string StatusTitle = "notice.status.title";
        public const string AvatarRegistered = "notice.avatar.registered";
        public const string Added = "notice.added";
        public const string StreamStarted = "notice.stream.started";
        public const string StreamReconnected = "notice.stream.reconnected";
        public const string StreamReconnecting = "notice.stream.reconnecting";
        public const string StreamReconnectingBody = "notice.stream.reconnecting.body";
        public const string StreamEnded = "notice.stream.ended";
        public const string StreamFailed = "notice.stream.failed";
        public const string StreamUnstable = "notice.stream.unstable";
        public const string StreamUnstableBody = "notice.stream.unstable.body";
        public const string RecordingStarted = "notice.recording.started";
        public const string RecordingSaved = "notice.recording.saved";
        public const string RecordingSavedBody = "notice.recording.saved.body";
        public const string RecordingFailed = "notice.recording.failed";
        public const string RecordingInterrupted = "notice.recording.interrupted";
        public const string RecordingInterruptedBody = "notice.recording.interrupted.body";
        public const string RecordingInterruptedUnplayableBody = "notice.recording.interrupted.unplayable.body";
        public const string LowSpace = "notice.recording.lowspace";
        public const string LowSpaceBody = "notice.recording.lowspace.body";
        public const string AvatarLoading = "notice.avatar.loading";
        public const string AvatarFailed = "notice.avatar.failed";
        public const string VoiceBuilding = "notice.voicelab.build";
        public const string VoiceBuilt = "notice.voicelab.build.done";
        public const string VoiceBuiltBody = "notice.voicelab.build.done.body";
        public const string VoiceBuildFailed = "notice.voicelab.build.failed";
        public const string VoiceBuildFailedBody = "notice.voicelab.build.failed.body";
        public const string SetupRunning = "notice.voicelab.setup";
        public const string SetupDone = "notice.voicelab.setup.done";
        public const string SetupDoneBody = "notice.voicelab.setup.done.body";
        public const string UpdateAvailable = "notice.update.available";
        public const string UpdateSee = "notice.update.see";
        public const string Updating = "notice.update.running";
        public const string UpdateFailed = "notice.update.failed";
        public const string UpdateDone = "notice.update.done";
        public const string UpdatePutBack = "notice.update.put-back";
        public const string UpdatePutBackBody = "notice.update.put-back.body";

        /// <summary>What the update before this start came to; null when there was none.</summary>
        public static NoticeSpec? Updated(LastUpdate last, string current)
        {
            return last switch
            {
                LastUpdate.Updated => new NoticeSpec(NoticeKind.Success, new NoticeText(UpdateDone, ("version", current))),
                LastUpdate.PutBack => new NoticeSpec(NoticeKind.Error, NoticeText.Of(UpdatePutBack), NoticeText.Of(UpdatePutBackBody)),
                _ => null,
            };
        }

        /// <summary>
        /// A notice when a status turns into a problem: a warning or an error that says what to do, titled
        /// "{feature}: {state}". The first look (<paramref name="previous"/> null) shows nothing, so starting
        /// the application does not list everything that is not set up yet. A change that only says a mode,
        /// such as muted, has no problem text and shows nothing.
        /// </summary>
        public static NoticeSpec? Status(NoticeText feature, StatusView? previous, StatusView next)
        {
            if (previous == null || previous.Value.Equals(next) || next.ProblemKey == null)
            {
                return null;
            }

            NoticeKind? kind = next.Kind switch
            {
                StatusKind.Warning => NoticeKind.Warning,
                StatusKind.Error => NoticeKind.Error,
                _ => null,
            };
            if (kind == null)
            {
                return null;
            }

            return new NoticeSpec(kind.Value, new NoticeText(StatusTitle, ("feature", feature), ("state", new NoticeText(next.StateKey))), NoticeText.Of(next.ProblemKey));
        }

        /// <summary>
        /// The notice for a stream going from <paramref name="previous"/> to <paramref name="next"/>. States in
        /// between may be missed between two looks, so each case accepts the states it may come from.
        /// </summary>
        public static NoticeSpec? Streaming(StreamingState previous, StreamingState next, StreamingProblem problem)
        {
            if (previous == next)
            {
                return null;
            }

            return next switch
            {
                StreamingState.Live when previous == StreamingState.Reconnecting => new NoticeSpec(NoticeKind.Success, NoticeText.Of(StreamReconnected)),
                StreamingState.Live => new NoticeSpec(NoticeKind.Success, NoticeText.Of(StreamStarted)),
                StreamingState.Reconnecting => new NoticeSpec(NoticeKind.Warning, NoticeText.Of(StreamReconnecting), NoticeText.Of(StreamReconnectingBody)),
                StreamingState.Idle when previous == StreamingState.Live || previous == StreamingState.Stopping || previous == StreamingState.Reconnecting
                    => new NoticeSpec(NoticeKind.Success, NoticeText.Of(StreamEnded)),
                StreamingState.Failed => new NoticeSpec(NoticeKind.Error, NoticeText.Of(StreamFailed), NoticeText.Of(StreamControl.ProblemKey(problem))),
                _ => null,
            };
        }

        /// <summary>The notice for a recording going from <paramref name="previous"/> to <paramref name="next"/>.</summary>
        public static NoticeSpec? Recording(RecordingState previous, RecordingState next, RecordingProblem problem, string lastFile)
        {
            if (previous == next)
            {
                return null;
            }

            return next switch
            {
                RecordingState.Recording => new NoticeSpec(NoticeKind.Success, NoticeText.Of(RecordingStarted)),
                RecordingState.Idle when previous == RecordingState.Recording || previous == RecordingState.Stopping
                    => new NoticeSpec(NoticeKind.Success, NoticeText.Of(RecordingSaved), lastFile == null ? null : new NoticeText(RecordingSavedBody, ("file", Path.GetFileName(lastFile)))),
                RecordingState.Failed => new NoticeSpec(NoticeKind.Error, NoticeText.Of(RecordingFailed), NoticeText.Of(RecordControl.ProblemKey(problem))),
                _ => null,
            };
        }

        /// <summary>The notice for a recording the last run did not end; it says where the file is, since nobody chose to stop it.</summary>
        public static NoticeSpec Interrupted(InterruptedRecording recording)
        {
            NoticeText body = recording.Playable
                ? new NoticeText(RecordingInterruptedBody, ("length", RecordControl.FormatElapsed(recording.Length)), ("file", recording.File))
                : new NoticeText(RecordingInterruptedUnplayableBody, ("file", recording.File));
            return new NoticeSpec(NoticeKind.Warning, NoticeText.Of(RecordingInterrupted), body);
        }

        /// <summary>Whether <paramref name="freeBytes"/> where recordings go is low; unknown space is not.</summary>
        public static bool IsLowSpace(long? freeBytes)
        {
            return freeBytes.HasValue && freeBytes.Value < LowSpaceBytes;
        }

        /// <summary>Whether a voice is being built in <paramref name="state"/>.</summary>
        public static bool Building(VoiceLabBuildState state)
        {
            return state == VoiceLabBuildState.Preparing || state == VoiceLabBuildState.Preprocessing
                || state == VoiceLabBuildState.Training || state == VoiceLabBuildState.PostProcessing;
        }

        /// <summary>The result of a build that ended in <paramref name="state"/>; null when the user stopped it.</summary>
        public static NoticeSpec? BuildEnded(VoiceLabBuildState state)
        {
            return state switch
            {
                VoiceLabBuildState.Completed => new NoticeSpec(NoticeKind.Success, NoticeText.Of(VoiceBuilt), NoticeText.Of(VoiceBuiltBody)),
                VoiceLabBuildState.Failed => new NoticeSpec(NoticeKind.Error, NoticeText.Of(VoiceBuildFailed), NoticeText.Of(VoiceBuildFailedBody)),
                _ => null,
            };
        }

        /// <summary>The result of preparing Voice Lab that ended in <paramref name="state"/>; null when it was paused.</summary>
        public static NoticeSpec? SetupEnded(VoiceLabSetupState state, VoiceLabSetupFailure failure)
        {
            switch (state)
            {
                case VoiceLabSetupState.Ready:
                    return new NoticeSpec(NoticeKind.Success, NoticeText.Of(SetupDone), NoticeText.Of(SetupDoneBody));
                case VoiceLabSetupState.Failed:
                    (string title, string body) = VoiceLabSetupText.FailureKeys(failure);
                    return new NoticeSpec(NoticeKind.Error, NoticeText.Of(title), NoticeText.Of(body));
                default:
                    return null;
            }
        }
    }
}
