using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Updates;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.Notifications
{
    /// <summary>
    /// Turns changes of the application's state into notices (UI foundation detailed design 7.8.4): streams
    /// and recordings starting and ending, problems of capture, tracking, and sound, unstable streams, low
    /// space for recordings, and long work (loading an avatar, building a voice, preparing Voice Lab) as
    /// progress. What each change says is decided by <see cref="AppNoticeRules"/>.
    /// </summary>
    /// <remarks>
    /// Main thread only. The state is read a few times a second rather than followed through events, as some
    /// of it changes on other threads and some has no events; a state that lasts less than one look may be
    /// missed, which the rules allow for.
    /// </remarks>
    public sealed class AppNotices : IDisposable
    {
        /// <summary>How often the state is read.</summary>
        public const long IntervalMs = 250;

        /// <summary>How often free space is read while recording; reading it touches the disk.</summary>
        public const double SpaceCheckSeconds = 60;

        private readonly ScreenServices _services;
        private readonly INotificationService _notices;
        private readonly Func<double> _now;
        private readonly Action _openUpdate;
        private readonly Dictionary<string, StatusView> _statuses = new Dictionary<string, StatusView>();
        private IVisualElementScheduledItem _timer;
        private bool _looked;
        private StreamingState _stream;
        private RecordingState _recording;
        private bool _toldInterrupted;
        private DropWatch _drops;
        private double _nextSpaceCheck = double.NaN;
        private AvatarState _avatar;
        private NoticeProgress _avatarProgress;
        private NoticeProgress _buildProgress;
        private NoticeProgress _setupProgress;
        private NoticeProgress _updateProgress;
        private AppUpdateStatus _update;

        /// <param name="now">Seconds on a clock that only moves forward.</param>
        /// <param name="openUpdate">Shows what a new version brings and asks whether to update.</param>
        public AppNotices(ScreenServices services, INotificationService notices, Func<double> now, Action openUpdate = null)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _notices = notices ?? throw new ArgumentNullException(nameof(notices));
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _openUpdate = openUpdate;
        }

        /// <summary>Starts reading the state on <paramref name="host"/>'s scheduler.</summary>
        public void Start(VisualElement host)
        {
            _timer?.Pause();
            _timer = host.schedule.Execute(Look).Every(IntervalMs);
        }

        public void Dispose()
        {
            _timer?.Pause();
            _timer = null;
        }

        /// <summary>Reads the state once and shows what changed; the timer calls it, and so can tests.</summary>
        public void Look()
        {
            double now = _now();
            bool first = !_looked;
            _looked = true;
            LookAtStream(now, first);
            LookAtRecording(now, first);
            LookAtStatuses(first);
            LookAtAvatar(first);
            LookAtVoiceLab();
            LookAtUpdates(first);
        }

        private void LookAtStream(double now, bool first)
        {
            IStreamingService streaming = _services.Streaming;
            if (streaming == null)
            {
                return;
            }

            StreamingState state = streaming.State.Value;
            if (!first)
            {
                Show(AppNoticeRules.Streaming(_stream, state, streaming.Problem.Value));
            }

            _stream = state;
            (DropWatch drops, bool warn) = _drops.Next(state == StreamingState.Live, streaming.Stats.DroppedFrames, now);
            _drops = drops;
            if (warn)
            {
                Show(new NoticeSpec(NoticeKind.Warning, NoticeText.Of(AppNoticeRules.StreamUnstable), NoticeText.Of(AppNoticeRules.StreamUnstableBody)));
            }
        }

        private void LookAtRecording(double now, bool first)
        {
            IRecordingService recording = _services.Recording;
            if (recording == null)
            {
                return;
            }

            if (!_toldInterrupted && recording.Interrupted != null)
            {
                _toldInterrupted = true;
                Show(AppNoticeRules.Interrupted(recording.Interrupted));
            }

            RecordingState state = recording.State.Value;
            if (!first)
            {
                Show(AppNoticeRules.Recording(_recording, state, recording.Problem.Value, recording.LastFile));
            }

            // Free space is read when a recording starts and then now and then, and warned of once per recording.
            if (state != RecordingState.Recording)
            {
                _nextSpaceCheck = double.NaN;
            }
            else if (_recording != RecordingState.Recording || first)
            {
                _nextSpaceCheck = now;
            }

            _recording = state;
            if (!double.IsNaN(_nextSpaceCheck) && now >= _nextSpaceCheck)
            {
                if (AppNoticeRules.IsLowSpace(recording.FreeBytes()))
                {
                    Show(new NoticeSpec(NoticeKind.Warning, NoticeText.Of(AppNoticeRules.LowSpace), new NoticeText(AppNoticeRules.LowSpaceBody, ("size", AppNoticeRules.LowSpaceBytes / (1024L * 1024 * 1024)))));
                    _nextSpaceCheck = double.PositiveInfinity;
                }
                else
                {
                    _nextSpaceCheck = now + SpaceCheckSeconds;
                }
            }
        }

        // Capture, tracking, and sound sources show the problems their cards show.
        private void LookAtStatuses(bool first)
        {
            foreach (IVideoCaptureSource source in _services.Captures?.Sources ?? Array.Empty<IVideoCaptureSource>())
            {
                bool window = source is ICaptureDeviceSource device && source.Kind == CaptureSourceKind.GameCapture && CaptureWindow.IsWindow(device.SelectedDeviceId);
                StatusView view = StatusView.Of(CaptureSourceCard.Describe(source.State.Value, source.Problem.Value, window));
                LookAtStatus("capture:" + source.Id, SetupScreen.TitleKey(source), view, first);
            }

            if (_services.Tracking != null)
            {
                TrackingProblem problem = _services.Tracking.Problem.Value;
                StatusView view = StatusView.Of(TrackingCard.Describe(_services.Tracking.State.Value, problem));

                // Nobody in view happens each time the user steps away; the card says so, a notice would nag.
                if (problem == TrackingProblem.NoPerson)
                {
                    view = new StatusView(view.Kind, view.StateKey, null);
                }

                LookAtStatus("tracking", TrackingStrings.Title, view, first);
            }

            foreach (IAudioSource source in _services.Audio?.Sources ?? Array.Empty<IAudioSource>())
            {
                StatusView view = StatusView.Of(AudioCard.Describe(source.State.Value, source.Problem.Value, source.Options.Value.Muted));
                LookAtStatus("audio:" + source.Id, AudioStrings.NameOf(source.Role), view, first);
            }
        }

        private void LookAtStatus(string id, string featureKey, StatusView view, bool first)
        {
            // The first look, also of a source added later, is not a change.
            StatusView? previous = !first && _statuses.TryGetValue(id, out StatusView seen) ? seen : (StatusView?)null;
            Show(AppNoticeRules.Status(NoticeText.Of(featureKey), previous, view));
            _statuses[id] = view;
        }

        // Loading an avatar shows as progress; a failure stays as an error, and a load that went well just ends.
        private void LookAtAvatar(bool first)
        {
            IAvatarService avatars = _services.Avatars;
            if (avatars == null)
            {
                return;
            }

            AvatarState state = avatars.State.Value;
            if (state == AvatarState.Loading && _avatarProgress == null)
            {
                _avatarProgress = _notices.BeginProgress(NoticeText.Of(AppNoticeRules.AvatarLoading));
            }
            else if (state != AvatarState.Loading && _avatarProgress != null)
            {
                if (state == AvatarState.Error)
                {
                    _avatarProgress.Finish(NoticeKind.Error, NoticeText.Of(AppNoticeRules.AvatarFailed), NoticeText.Of(AvatarCard.ProblemKeyOf(avatars.Problem.Value)));
                }
                else
                {
                    _avatarProgress.Dismiss();
                }

                _avatarProgress = null;
            }
            else if (!first && state == AvatarState.Error && _avatar != AvatarState.Error)
            {
                Show(new NoticeSpec(NoticeKind.Error, NoticeText.Of(AppNoticeRules.AvatarFailed), NoticeText.Of(AvatarCard.ProblemKeyOf(avatars.Problem.Value))));
            }

            _avatar = state;
        }

        // Building a voice and preparing Voice Lab take minutes, so they show as progress until they end.
        private void LookAtVoiceLab()
        {
            IVoiceLab lab = _services.VoiceLab;
            if (lab != null)
            {
                VoiceLabBuildProgress build = lab.BuildProgress;
                if (AppNoticeRules.Building(build.State))
                {
                    _buildProgress ??= _notices.BeginProgress(NoticeText.Of(AppNoticeRules.VoiceBuilding));
                    _buildProgress.Report(build.Fraction, NoticeText.Of(VoiceLabView.BuildStageKey(build.State)));
                }
                else if (_buildProgress != null)
                {
                    End(_buildProgress, AppNoticeRules.BuildEnded(build.State));
                    _buildProgress = null;
                }
            }

            IVoiceLabSetup setup = _services.VoiceLabSetup;
            if (setup != null)
            {
                VoiceLabSetupState state = setup.State;
                if (state == VoiceLabSetupState.Preparing)
                {
                    _setupProgress ??= _notices.BeginProgress(NoticeText.Of(AppNoticeRules.SetupRunning));
                    VoiceLabSetupProgress progress = setup.Progress;
                    _setupProgress.Report(progress.Fraction, NoticeText.Of(VoiceLabSetupText.StepKeys[(int)progress.Step]));
                }
                else if (_setupProgress != null)
                {
                    End(_setupProgress, AppNoticeRules.SetupEnded(state, setup.LastFailure));
                    _setupProgress = null;
                }
            }
        }

        // A version found by itself is told about once, with a button. What the update before this start came to is told
        // at the first look, as the user saw the application close for it. All of it shows at any notice level (the
        // user's decision, 2027-01-01): a version left out would be one never installed.
        private void LookAtUpdates(bool first)
        {
            IAppUpdates updates = _services.Updates;
            if (updates == null)
            {
                return;
            }

            if (first)
            {
                Show(AppNoticeRules.Updated(updates.Last, updates.Current.ToString()), always: true);
            }

            AppUpdateStatus status = updates.Status;
            if (ReferenceEquals(status, _update))
            {
                return;
            }

            bool news = status.State == AppUpdateState.Available && !status.Told;
            if (news && updates.IsLive)
            {
                // Nothing can be done about it during a stream or a recording, so it is told about afterwards.
                return;
            }

            _update = status;
            if (status.State == AppUpdateState.Downloading || status.State == AppUpdateState.Waiting || status.State == AppUpdateState.Restarting)
            {
                _updateProgress ??= _notices.BeginProgress(NoticeText.Of(AppNoticeRules.Updating), always: true);
                _updateProgress.Report(
                    status.State == AppUpdateState.Downloading ? status.Fraction : (float?)null,
                    new NoticeText(AppUpdateView.StateKeyOf(status, updates.IsLive), AppUpdateView.ArgsOf(status, updates.Current)));
            }
            else if (_updateProgress != null)
            {
                End(_updateProgress, status.State == AppUpdateState.Failed
                    ? new NoticeSpec(NoticeKind.Error, NoticeText.Of(AppNoticeRules.UpdateFailed), NoticeText.Of(AppUpdateView.ProblemKeyOf(status.Problem)))
                    : (NoticeSpec?)null);
                _updateProgress = null;
            }
            else if (news && _openUpdate != null)
            {
                var title = new NoticeText(AppNoticeRules.UpdateAvailable, ("version", status.Release.Version.ToString()));
                _notices.Show(NoticeKind.Info, title, null, new NoticeAction(AppNoticeRules.UpdateSee, _openUpdate), always: true);
            }
        }

        private static void End(NoticeProgress progress, NoticeSpec? result)
        {
            if (result.HasValue)
            {
                progress.Finish(result.Value.Kind, result.Value.Title, result.Value.Body);
            }
            else
            {
                progress.Dismiss();
            }
        }

        private void Show(NoticeSpec? spec, bool always = false)
        {
            if (spec.HasValue)
            {
                _notices.Show(spec.Value.Kind, spec.Value.Title, spec.Value.Body, always: always);
            }
        }
    }
}
