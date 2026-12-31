using System;
using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Session;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Credentials;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Projects;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI;
using VirtualVessel.UI.Credits;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Settings;
using VirtualVessel.UI.Shortcuts;
using VirtualVessel.Video;
using VirtualVessel.Video.Mascot;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;
using VirtualVessel.VoiceLab.Activation;
using VirtualVessel.Voice;
using VirtualVessel.Voice.Models;

namespace VirtualVessel.Application.Startup
{
    // One method per service, or group of services, that Create lists, in its order.
    internal static partial class ApplicationComposition
    {
        // Global keys are Windows' own.
        private static bool HasShortcuts => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsPlayer || UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor;

        /// <summary>
        /// The services as their factories make them. Factories run in the order they are listed, so a later one reads
        /// an earlier one's instance here; one that did not start stays null.
        /// </summary>
        private sealed class Built
        {
            public ApplicationLoggingService Logging;
            public PerformanceMetricsService Metrics;
            public Lazy<OpenedProject> Project;
            public CaptureService Capture;
            public AudioService Audio;
            public AudioClipLibrary Clips;
            public BgmPlayer Bgm;
            public SoundEffectPlayer SoundEffects;
            public SoundCuePlayer SoundCues;
            public ShortcutGroups Shortcuts;
            public SoundEffectShortcuts EffectShortcuts;
            public VoiceService Voice;
            public VideoService Video;
            public VideoQualityChoice VideoQuality;
            public StageService Stage;
            public RecordingService Recording;
            public StreamingService Streaming;
            public TrackingService Tracking;
            public TrackingRecordings Recordings;
            public AvatarService Avatar;
            public DesktopMascotService Mascot;

            // The avatar's height for Stage's avatar frame. Stage starts before Avatar, which stands at Stage's spawn
            // point, so Stage gets this relay and Avatar fills it once it starts (Stage detailed design 7.2).
            public readonly ObservableValue<float?> AvatarHeight = new ObservableValue<float?>(null);

            public ILog Log(string module, string category)
            {
                return Logging.Provider.GetLog(module, category);
            }
        }

        // Logging starts first and stops last so that every other service's lifecycle is recorded. Services added later
        // receive its Provider in their factories and list LoggingService.ServiceName in their dependencies.
        private static IEnumerable<ApplicationServiceDescriptor> LoggingDescriptors(ApplicationCompositionContext context, Built built)
        {
            yield return new ApplicationServiceDescriptor(
                LoggingService.ServiceName,
                ServiceCriticality.Required,
                () => built.Logging = CreateLogging(context));
        }

        // Metrics come right after logging so that they stop before it and their totals reach the log. Services that
        // measure pass this instance to their factories as IPerformanceMetrics.
        private static IEnumerable<ApplicationServiceDescriptor> MetricsDescriptors(ApplicationCompositionContext context, Built built)
        {
            yield return new ApplicationServiceDescriptor(
                PerformanceMetricsService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Metrics = new PerformanceMetricsService(
                    CreatePerformanceSettings(context.Environment),
                    context.MonotonicClock,
                    context.SystemClock,
                    built.Log("Diagnostics", "Performance")),
                new[] { LoggingService.ServiceName });
        }

        // Capture is Optional: without a capture board or a monitor everything else keeps working (capture detailed
        // design 7.1). Its sources are updated every frame, so it needs the frame loop, which tests without frames
        // leave out.
        private static IEnumerable<ApplicationServiceDescriptor> CaptureDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                CaptureService.ServiceName,
                ServiceCriticality.Optional,
                // The settings are the project's capture profile (project data detailed design 6); without a settings
                // folder nothing is saved.
                () => built.Capture = built.Project != null
                    ? CaptureService.Create(
                        CaptureService.CreateStore(built.Project.Value.ProfileDirectory(ProfileKind.Capture), context.SystemClock, built.Project.Value.ProfileFileName(ProfileKind.Capture)),
                        context.FrameLoop,
                        context.MonotonicClock,
                        built.Metrics,
                        built.Log("Capture", "Sources"))
                    : CaptureService.Create(
                        new CaptureSettings(),
                        context.FrameLoop,
                        context.MonotonicClock,
                        built.Metrics,
                        built.Log("Capture", "Sources")),
                new[] { LoggingService.ServiceName });
        }

        // Audio captures the microphone and the game's audio and mixes them for recording (audio detailed design 7),
        // before Video so its stream bus is there for recording. Optional: without the plugin or a device everything
        // else runs, and recordings are video only.
        private static IEnumerable<ApplicationServiceDescriptor> AudioDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null || built.Project == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                AudioService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Audio = CreateAudio(context, built.Project.Value, built.Metrics, built.Log("Audio", "Sources")),
                new[] { LoggingService.ServiceName });
        }

        // BGM and SE (BGM and SE detailed design): the registered files in the Data Root, and the players over the audio
        // engine's deck and voices. Optional, like Audio: without them the rest runs, and the Cards say so.
        private static IEnumerable<ApplicationServiceDescriptor> AudioPlayerDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null || built.Project == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                BgmPlayer.ServiceName,
                ServiceCriticality.Optional,
                () =>
                {
                    built.Clips = new AudioClipLibrary(context.DataRoot.GetDirectory(DataRootDirectory.Audio), context.SystemClock, AudioFile.Probe, () => Guid.NewGuid().ToString("N").Substring(0, 12));
                    built.Bgm = new BgmPlayer(() => built.Audio?.PlayerEngine, built.Clips, context.FrameLoop, context.MonotonicClock, built.Log("Audio", "BGM"), built.Metrics);

                    // A track that plays has its file open; it is not deleted until it has stopped.
                    BgmPlayer bgm = built.Bgm;
                    built.Clips.InUse = id => bgm.Status.Value.HoldsTrack && bgm.Status.Value.TrackId == id;
                    return built.Bgm;
                },
                new[] { LoggingService.ServiceName, AudioService.ServiceName });

            yield return new ApplicationServiceDescriptor(
                SoundEffectPlayer.ServiceName,
                ServiceCriticality.Optional,
                () => built.SoundEffects = new SoundEffectPlayer(() => built.Audio?.PlayerEngine, built.Clips, built.Log("Audio", "SoundEffects"), built.Metrics),
                new[] { LoggingService.ServiceName, AudioService.ServiceName, BgmPlayer.ServiceName });

            // Sounds other modules bring, such as a scene transition's: before Stage, so it closes after it.
            yield return new ApplicationServiceDescriptor(
                SoundCuePlayer.ServiceName,
                ServiceCriticality.Optional,
                () => built.SoundCues = new SoundCuePlayer(() => built.Audio?.PlayerEngine, built.Log("Audio", "SoundCues")),
                new[] { LoggingService.ServiceName, AudioService.ServiceName });

            // Keys that play sound effects from any app, so they work while the user is in a game (BGM and SE detailed
            // design 8.3). Windows only; without it, the sound effects still play from their buttons.
            if (HasShortcuts)
            {
                yield return new ApplicationServiceDescriptor(
                    ShortcutGroups.ServiceName,
                    ServiceCriticality.Optional,
                    () => built.Shortcuts = new ShortcutGroups(new WindowsGlobalShortcuts(built.Log("UI", "Shortcuts"))),
                    new[] { LoggingService.ServiceName });

                yield return new ApplicationServiceDescriptor(
                    SoundEffectShortcuts.ServiceName,
                    ServiceCriticality.Optional,
                    () =>
                    {
                        ILog log = built.Log("UI", "Shortcuts");
                        return built.EffectShortcuts = new SoundEffectShortcuts(built.Clips, built.SoundEffects, built.Shortcuts.Add(), log);
                    },
                    new[] { LoggingService.ServiceName, SoundEffectPlayer.ServiceName, ShortcutGroups.ServiceName });
            }

            // The BGM and SE that come with the app, added once to the library in the system's language.
            yield return new ApplicationServiceDescriptor(
                BuiltInAudioClips.ServiceName,
                ServiceCriticality.Optional,
                () => new BuiltInAudioClips(
                    built.Clips,
                    BuiltInAudioFolder,
                    context.DataRoot.GetDirectory(DataRootDirectory.Audio),
                    Localizer.ChooseInitialLocale(UnityEngine.Application.systemLanguage, new[] { "ja", BuiltInAudioClips.FallbackLanguage }),
                    context.SystemClock,
                    built.Log("Audio", "BuiltIn")),
                new[] { LoggingService.ServiceName, BgmPlayer.ServiceName, SoundEffectPlayer.ServiceName });
        }

        // The voice conversion, a stage on the microphone. Its models stay outside the repository, in the Data Root;
        // without them the Card says so.
        private static IEnumerable<ApplicationServiceDescriptor> VoiceDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null || built.Project == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                VoiceService.ServiceName,
                ServiceCriticality.Optional,
                () =>
                {
                    ILog voiceLog = built.Log("Voice", "Conversion");
                    OpenedProject project = built.Project.Value;

                    // The voice for the stream is the project's voice profile; the user's measured pitch is this PC's.
                    VoiceStorage storage = VoiceStorage.Open(project.ProfileDirectory(ProfileKind.Voice), project.ProfileFileName(ProfileKind.Voice), context.ConfigDirectory, context.SystemClock, context.MonotonicClock, context.FrameLoop, voiceLog);
                    string voiceModels = context.DataRoot.GetDirectory(DataRootDirectory.VoiceModels);
                    return built.Voice = new VoiceService(built.Audio.MicrophoneStage, context.FrameLoop, VoiceModelLibrary.Create(voiceModels, new VoiceModelStore(voiceModels, context.SystemClock)), voiceLog, built.Metrics, storage);
                },
                new[] { LoggingService.ServiceName, AudioService.ServiceName });
        }

        // Video renders the stream with the persistent scene's Main Camera (video detailed design 7.1), and recording,
        // streaming, and the stage build on it. Optional: without it there is no stream video, and everything else runs.
        private static IEnumerable<ApplicationServiceDescriptor> VideoDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.MainCamera == null || context.FrameLoop == null)
            {
                yield break;
            }

            // The project's streaming profile gives the stream video its size and the recordings their encoding
            // (recording detailed design 10), so it is read before Video starts.
            var streaming = new Lazy<(RecordingSettings Value, ConfigSaveScheduler<RecordingSettings> Saves)>(
                () => LoadStreaming(context, built.Project?.Value, built.Log("Video", "Recording")));
            yield return new ApplicationServiceDescriptor(
                VideoService.ServiceName,
                ServiceCriticality.Optional,
                () =>
                {
                    // The picture quality is this PC's, read before Video starts, as it sets the stream size (video
                    // detailed design 6.3).
                    ILog log = built.Log("Video", "Stream");
                    return built.Video = new VideoService(
                        VideoSettingsOf(streaming.Value.Value, VideoQualityOf(context, built).Active),
                        context.MainCamera,
                        context.FrameLoop,
                        context.MonotonicClock,
                        built.Metrics,
                        log);
                },
                new[] { LoggingService.ServiceName });

            // Recording reads the stream video back and encodes it (recording detailed design 7). Optional: without the
            // encoder plugin or its service everything else runs. After Video, so a recording in progress is finished
            // before the stream video stops.
            yield return new ApplicationServiceDescriptor(
                RecordingService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Recording = new RecordingService(
                    streaming.Value.Value,
                    streaming.Value.Saves,
                    built.Video.Size,
                    context.FrameLoop,
                    context.MonotonicClock,
                    RecordingEnvironment.Native(built.Video.Video, context.MonotonicClock, () => RecordingAudioOf(built.Audio), new RecordingMarker(context.DataRoot.GetDirectory(DataRootDirectory.Logs))),
                    built.Metrics,
                    built.Log("Video", "Recording")),
                new[] { LoggingService.ServiceName, VideoService.ServiceName });

            // Streaming reads the stream video back as NV12 and sends it (streaming detailed design 7). Optional, like
            // recording; a stream in progress disconnects before the stream video stops. Its settings share the
            // profile's file, so Recording writes them.
            yield return new ApplicationServiceDescriptor(
                StreamingService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Streaming = new StreamingService(
                    streaming.Value.Value.Stream,
                    settings => built.Recording?.SaveStream(settings),
                    built.Video.Size,
                    streaming.Value.Value.FrameRate,
                    streaming.Value.Value.AudioBitrate,
                    context.FrameLoop,
                    context.MonotonicClock,
                    new WindowsCredentialStore(),
                    StreamingEnvironment.Native(built.Video.Video, context.MonotonicClock, () => StreamingAudioOf(built.Audio)),
                    built.Metrics,
                    built.Log("Streaming", "Service")),
                new[] { LoggingService.ServiceName, VideoService.ServiceName, RecordingService.ServiceName });

            // Stage puts the capture videos on the stream screen (Stage detailed design 7), so it needs both; when
            // either does not start, the host does not create it.
            if (context.ConfigDirectory != null)
            {
                yield return new ApplicationServiceDescriptor(
                    StageService.ServiceName,
                    ServiceCriticality.Optional,
                    () => built.Stage = new StageService(
                        built.Capture,
                        built.Video,
                        context.FrameLoop,
                        StageService.CreateStore(built.Project.Value.Directory, context.SystemClock),
                        context.MonotonicClock,
                        built.Log("Stage", "Screens"),
                        built.Video,
                        built.AvatarHeight,
                        new StreamPartInputs(context.SystemClock, () => built.Streaming == null ? default : LiveStateOf(built.Streaming.State.Value, built.Streaming.Elapsed), context.DataRoot.GetDirectory(DataRootDirectory.StreamParts)),
                        new StageTransitionInputs(context.SystemClock, context.DataRoot.GetDirectory(DataRootDirectory.Transitions), built.SoundCues == null ? null : new TransitionSounds(built.SoundCues))),
                    new[] { LoggingService.ServiceName, CaptureService.ServiceName, VideoService.ServiceName });

                // Keys that change the scene from any app, as the sound effects' do; without them, the buttons still do.
                if (HasShortcuts)
                {
                    yield return new ApplicationServiceDescriptor(
                        SceneShortcuts.ServiceName,
                        ServiceCriticality.Optional,
                        () => new SceneShortcuts(() => built.Stage?.Scenes, built.Shortcuts.Add(), context.MainThreadDispatcher, built.Log("UI", "Shortcuts")),
                        new[] { LoggingService.ServiceName, StageService.ServiceName, ShortcutGroups.ServiceName });
                }
            }
        }

        // Tracking runs on the tracking camera, one of the capture sources (tracking detailed design 5.3). Optional:
        // without it the avatar keeps its rest pose and everything else runs. The developers' recordings of tracking
        // (tracking detailed design 12) come after it, in the Data Root's Cache, so they stop first and close a
        // recording in progress.
        // Read once, by whichever needs it first: Video for its size and level, Tracking for its first parts.
        private static VideoQualityChoice VideoQualityOf(ApplicationCompositionContext context, Built built)
        {
            return built.VideoQuality ??= LoadVideoQuality(context, built.Log("Video", "Stream"));
        }

        private static IEnumerable<ApplicationServiceDescriptor> TrackingDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null || context.ConfigDirectory == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                TrackingService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Tracking = CreateTracking(context, built.Project.Value, built.Capture, VideoQualityOf(context, built).Active, built.Metrics, built.Log("Tracking", "Source")),
                new[] { LoggingService.ServiceName, CaptureService.ServiceName });
            yield return new ApplicationServiceDescriptor(
                TrackingRecordings.ServiceName,
                ServiceCriticality.Optional,
                () => built.Recordings = new TrackingRecordings(
                    built.Tracking,
                    Path.Combine(context.DataRoot.GetDirectory(DataRootDirectory.Cache), TrackingRecordings.FolderName),
                    () => context.SystemClock.UtcNow.UtcDateTime,
                    () => context.MonotonicClock.GetTimestamp() / (double)context.MonotonicClock.Frequency,
                    built.Log("Tracking", "Recordings")),
                new[] { LoggingService.ServiceName, TrackingService.ServiceName });
        }

        // Avatar puts the chosen avatar on the stream (avatar detailed design 8.1): on Video's avatar layer at Stage's
        // spawn point, so it needs both. Optional: without it the stream has no avatar.
        private static IEnumerable<ApplicationServiceDescriptor> AvatarDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.MainCamera == null || context.FrameLoop == null || context.ConfigDirectory == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                AvatarService.ServiceName,
                ServiceCriticality.Optional,
                // Tracking, when it started, was created just before: its frame work runs first each frame.
                () =>
                {
                    built.Avatar = CreateAvatar(context, built.Project.Value, built.Video, built.Stage, built.Tracking, built.Metrics, built.Log("Avatar", "Avatars"));
                    built.Avatar.Height.Subscribe(height => built.AvatarHeight.Value = height);
                    AvatarMotionLink.Link(built.Avatar, built.Tracking);
                    return built.Avatar;
                },
                new[] { LoggingService.ServiceName, VideoService.ServiceName, StageService.ServiceName });

            // The motions that come with the app, added once to the motion library in the system's language.
            yield return new ApplicationServiceDescriptor(
                BuiltInMotions.ServiceName,
                ServiceCriticality.Optional,
                () => new BuiltInMotions(
                    built.Avatar?.Motions,
                    Path.Combine(UnityEngine.Application.streamingAssetsPath, BuiltInMotions.Folder),
                    context.DataRoot.GetDirectory(DataRootDirectory.Motions),
                    Localizer.ChooseInitialLocale(UnityEngine.Application.systemLanguage, new[] { "ja", BuiltInMotions.FallbackLanguage }),
                    context.SystemClock,
                    built.Log("Avatar", "BuiltInMotions")),
                new[] { LoggingService.ServiceName, AvatarService.ServiceName });
        }

        // The desktop mascot shows the avatar on Video's avatar layer at Stage's spawn point, alone on the desktop
        // (desktop mascot design). Optional: without it the mascot is not offered.
        private static IEnumerable<ApplicationServiceDescriptor> MascotDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.FrameLoop == null || context.ConfigDirectory == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                DesktopMascotService.ServiceName,
                ServiceCriticality.Optional,
                () =>
                {
                    // The window's place belongs to this PC's screens, so it is kept with the application's
                    // settings, not with a project.
                    ILog log = built.Log("Video", "Mascot");
                    (MascotSettings settings, ConfigSaveScheduler<MascotSettings> saves) = LoadSettings(
                        DesktopMascotService.CreateStore(context.ConfigDirectory, context.SystemClock), "Mascot", context, log);
                    return built.Mascot = new DesktopMascotService(
                        built.Video,
                        () => built.Avatar?.State.Value == AvatarState.Ready && built.Stage != null
                            ? new MascotSubject(built.Stage.SpawnPoints.Default, built.AvatarHeight.Value ?? 0f)
                            : (MascotSubject?)null,
                        context.FrameLoop,
                        settings,
                        saves,
                        log);
                },
                new[] { LoggingService.ServiceName, VideoService.ServiceName, StageService.ServiceName, AvatarService.ServiceName });
        }

        // The UI comes last so that it is built after every service it shows has started, and it stops first. It is
        // Optional: without a UI the bootstrap shows the startup problem screen.
        private static IEnumerable<ApplicationServiceDescriptor> UiDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.UiRoot == null || context.ConfigDirectory == null)
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                UiApplicationService.ServiceName,
                ServiceCriticality.Optional,
                () => new UiApplicationService(
                    context.UiRoot,
                    new UiRootContext(
                        context.ConfigDirectory,
                        context.MonotonicClock,
                        context.SystemClock,
                        context.MainThreadDispatcher,
                        built.Log("UI", "Root"),
                        SystemMotionPreference.PrefersReducedMotion(),
                        context.BuildInfo.ApplicationVersion,
                        built.Metrics,

                        // Detailed metrics follow Developer Mode once the UI is up (performance metrics detailed design 7.1).
                        DeveloperModeReceivers(built.Metrics, built.Recordings),
                        CreateScreenServices(context, built))),
                new[] { LoggingService.ServiceName });
        }

        // The live and setup screens (docs/<lang>/ui/screens/). Services that are not there leave their part of the
        // screens saying so.
        private static ScreenServices CreateScreenServices(ApplicationCompositionContext context, Built built)
        {
            // Made in the order they were before the composition was split: the trial, then Voice Lab, then its setup.
            VoiceTrialService trial = built.Voice == null ? null : new VoiceTrialService(context.FrameLoop, built.Voice.Library, built.Log("Voice", "Trial"));
            VoiceLabService voiceLab = Configure(VoiceLabService.Create(context.ConfigDirectory, context.DataRoot.GetDirectory(DataRootDirectory.VoiceLab), context.DataRoot.GetDirectory(DataRootDirectory.VoiceModels), context.SystemClock, built.Log("VoiceLab", "Design"), appScripts: GetVoiceLabScripts(context.Environment, UnityEngine.Application.dataPath)), built.Voice);
            return new ScreenServices
            {
                StreamPreview = built.Video?.Preview,
                VideoQuality = built.VideoQuality,
                VideoFormat = built.Recording,
                FrameSources = built.Stage?.Screens,
                AvatarFrame = built.Stage?.AvatarFrameSource,
                StreamParts = built.Stage?.Parts,
                Scenes = built.Stage?.Scenes,
                Transitions = built.Stage?.Transitions,
                Captures = built.Capture,
                Audio = built.Audio,
                Voice = built.Voice,
                VoiceTrial = trial,
                VoiceLab = voiceLab,
                VoiceLabLibrary = voiceLab.Library,
                VoiceLabSetup = PauseWhileLive(CreateVoiceLabSetup(context, voiceLab, built.Log("VoiceLab", "Activation")), built.Streaming, built.Recording),
                AudioPreview = built.Audio,
                AudioClips = built.Clips,
                Bgm = built.Bgm,
                SoundEffects = built.SoundEffects,
                Shortcuts = built.EffectShortcuts?.Keys,
                SystemSettings = new WindowsSystemSettings(),
                Recording = built.Recording,
                Streaming = built.Streaming,
                Explorer = new WindowsFileExplorer(),
                Tracking = built.Tracking,
                TrackingRecordings = built.Recordings,
                Avatars = built.Avatar,
                Mascot = built.Mascot != null && built.Mascot.Available ? built.Mascot : null,
                FileDialog = new WindowsFileDialog(),
                SampleAvatar = ExistingOrNull(GetSampleAvatar(context.Environment, UnityEngine.Application.dataPath)),
                Credits = CreateCreditFiles(context.Environment, UnityEngine.Application.dataPath, built.Log("UI", "Credits")),
                Lighting = built.Stage,
                StageView = built.Stage?.View,
                Storage = new AppStorage(context.ConfigDirectory, context.DataRoot, AppDataParts.Create(BuiltInAudioFolder, context.SystemClock, null), () => ResetKeeps(voiceLab), () => context.UiRoot?.QuitWithoutAsking()),
                Backdrop = built.Stage?.Backdrop,
            };
        }

        /// <summary>The BGM and sound effects that come with the app.</summary>
        public static string BuiltInAudioFolder => Path.Combine(UnityEngine.Application.streamingAssetsPath, BuiltInAudioClips.Folder);

        // Voice Lab's environment has a row of its own and is not reset (user's decision, 2026-12-30): its records stay
        // while it is there, or the app would no longer know it built it, nor where, and could not delete it.
        private static IReadOnlyCollection<string> ResetKeeps(IVoiceLab voiceLab)
        {
            return voiceLab.EnvironmentState == VoiceLabEnvironmentState.None
                ? Array.Empty<string>()
                : new[] { VoiceActivationRecord.FileName, VoiceLabService.EnvironmentFile, VoiceLabActivation.DeveloperBackupFile };
        }

        // A clone without the sample (or a package built without it) shows no sample button.
        private static string ExistingOrNull(string path)
        {
            return File.Exists(path) ? path : null;
        }

        // Voice Lab's preparation (Voice Lab detailed design 8.1): its scripts, the shared models' folder in the Data
        // Root, and the logs of the check of the PC.
        private static VoiceLabSetupService CreateVoiceLabSetup(ApplicationCompositionContext context, VoiceLabService voiceLab, ILog log)
        {
            return VoiceLabSetupService.Create(
                context.ConfigDirectory,
                GetVoiceLabScripts(context.Environment, UnityEngine.Application.dataPath),
                Path.Combine(context.DataRoot.GetDirectory(DataRootDirectory.VoiceModels), "Shared", "1"),
                Path.Combine(GetLogDirectory(context.DataRoot, context.Environment), "voice-lab"),
                voiceLab,
                context.SystemClock,
                log);
        }
    }
}
