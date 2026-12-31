using System;
using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Session;
using VirtualVessel.Audio;
using VirtualVessel.Avatar;
using VirtualVessel.Avatar.Mmd;
using VirtualVessel.Avatar.Vrchat;
using VirtualVessel.Avatar.Vrm;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Projects;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
#if VV_MEDIAPIPE
using VirtualVessel.Tracking.MediaPipe;
#endif
using VirtualVessel.UI;
using VirtualVessel.UI.Credits;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Settings;
using VirtualVessel.Video;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.Startup
{
    /// <summary>How each module's service is made, from its settings and the services it needs.</summary>
    internal static partial class ApplicationComposition
    {
        /// <summary>
        /// Opens the project in use (project data detailed design 7). The settings files of the version
        /// before projects are copied into the first one: tracking and capture as its profiles, the avatar
        /// and the stream screen's layout as the project's own.
        /// </summary>
        private static OpenedProject OpenProject(ApplicationCompositionContext context, ILog log)
        {
            var legacy = new LegacySettings(
                new Dictionary<ProfileKind, string> { [ProfileKind.Tracking] = TrackingSettings.FileName, [ProfileKind.Capture] = CaptureSettings.FileName },
                new[] { AvatarSettings.FileName, StageSettings.FileName });
            var folders = new ProjectFolders(context.ConfigDirectory, context.DataRoot.GetDirectory(DataRootDirectory.Projects), context.DataRoot.GetDirectory(DataRootDirectory.Profiles));
            OpenedProject project = ProjectOpener.Open(folders, legacy, context.SystemClock, ProjectOpener.NewId);
            foreach (string note in project.Notes)
            {
                log?.Information(note);
            }

            log?.Information($"Project {project.ProjectId} ({project.Manifest.DisplayName}) open: tracking profile {project.Manifest.TrackingProfileId}, capture profile {project.Manifest.CaptureProfileId}, streaming profile {project.Manifest.StreamingProfileId}, audio profile {project.Manifest.AudioProfileId}.");
            return project;
        }

        /// <summary>How long after a change settings are saved, so a slider being dragged is written once.</summary>
        private static readonly TimeSpan s_saveDelay = TimeSpan.FromSeconds(0.5);

        /// <summary>
        /// Reads a module's settings from <paramref name="store"/>, logs where they came from, and makes the
        /// scheduler that saves its changes. <paramref name="what"/> names the module in the log.
        /// </summary>
        private static (T Value, ConfigSaveScheduler<T> Saves) LoadSettings<T>(ConfigFileStore<T> store, string what, ApplicationCompositionContext context, ILog log)
            where T : class
        {
            ConfigLoadResult<T> loaded = store.Load();
            log?.Information($"{what} settings {loaded.Status} from {store.FilePath}.");
            var saves = new ConfigSaveScheduler<T>(store, context.MonotonicClock, s_saveDelay, failure => log?.Warning($"Failed to save the {what.ToLowerInvariant()} settings to {store.FilePath}.", failure));
            return (loaded.Value, saves);
        }

        /// <summary>
        /// The project's streaming profile, or its defaults unsaved when there is no settings folder (tests).
        /// A value out of range falls back to its default (<see cref="RecordingSettings.Usable"/>).
        /// </summary>
        private static (RecordingSettings Value, ConfigSaveScheduler<RecordingSettings> Saves) LoadStreaming(ApplicationCompositionContext context, OpenedProject project, ILog log)
        {
            if (project == null)
            {
                return (new RecordingSettings(), null);
            }

            (RecordingSettings settings, ConfigSaveScheduler<RecordingSettings> saves) = LoadSettings(
                RecordingService.CreateStore(project.ProfileDirectory(ProfileKind.Streaming), context.SystemClock, project.ProfileFileName(ProfileKind.Streaming)),
                "Streaming",
                context,
                log);
            return ((settings ?? new RecordingSettings()).Usable(), saves);
        }

        /// <summary>
        /// The stream video in the streaming profile's size, made smaller at the light picture quality, and drawn at
        /// that quality's level (video detailed design 6.3); the rest as Video's defaults. Pure.
        /// </summary>
        public static VideoSettings VideoSettingsOf(RecordingSettings streaming, VideoQualityLevel quality)
        {
            (int width, int height) = VideoQuality.SizeFor(quality, streaming.Width, streaming.Height);
            return new VideoSettings { Width = width, Height = height, QualityLevel = VideoQuality.LevelNameOf(quality) };
        }

        /// <summary>
        /// The picture quality chosen on this PC (video detailed design 6.3). Without a settings folder (tests)
        /// it is automatic and not saved.
        /// </summary>
        private static VideoQualityChoice LoadVideoQuality(ApplicationCompositionContext context, ILog log)
        {
            string gpu = UnityEngine.SystemInfo.graphicsDeviceName;
            if (context.ConfigDirectory == null)
            {
                return new VideoQualityChoice(null, null, gpu, log);
            }

            ConfigFileStore<VideoQualitySettings> store = VideoQualityChoice.CreateStore(context.ConfigDirectory, context.SystemClock);
            ConfigLoadResult<VideoQualitySettings> loaded = store.Load();
            log?.Information($"Picture quality settings {loaded.Status} from {store.FilePath}.");
            return new VideoQualityChoice(loaded.Value, store, gpu, log);
        }

        private static AvatarService CreateAvatar(ApplicationCompositionContext context, OpenedProject project, VideoService video, StageService stage, TrackingService tracking, IPerformanceMetrics metrics, ILog log)
        {
            (AvatarSettings settings, ConfigSaveScheduler<AvatarSettings> saves) = LoadSettings(AvatarService.CreateStore(project.Directory, context.SystemClock), "Avatar", context, log);

            // UniVRM stays behind VrmAvatarLoader, and the VRChat and FBX reading behind VrchatAvatarLoader; the rest
            // of Avatar sees only IAvatarLoader (avatar detailed design 3, VRChat avatar import detailed design 3).
            // Unity MMD Tools' and UniVRM's motion reading stay behind VmdMotionFormat and VrmaMotionFormat, seen
            // as IMotionFormat (7.12). Zips of motions name their files and readmes as MMD's packages do. A
            // unitypackage's humanoid FBX animations are converted to VRM animations on adding (7.12).
            var motionFiles = new MotionFiles(
                new IMotionFormat[] { new VmdMotionFormat(), new VrmaMotionFormat() },
                VmdMotionFormat.DecodeZipName,
                VmdMotionFormat.TermsFiles,
                new IMotionPackage[]
                {
                    new UnityPackageMotions(new VrmaMotionWriter(), context.DataRoot.GetDirectory(DataRootDirectory.Cache), VmdMotionFormat.TermsFiles),
                });
            var motions = new MotionLibrary(
                context.DataRoot.GetDirectory(DataRootDirectory.Motions),
                motionFiles,
                context.SystemClock,
                () => Guid.NewGuid().ToString("N").Substring(0, 12));
            return new AvatarService(
                new AvatarLoaders(new VrmAvatarLoader(), new VrchatAvatarLoader(), new MmdAvatarLoader()),
                new AvatarStore(context.DataRoot.GetDirectory(DataRootDirectory.Avatars), context.SystemClock),
                settings,
                saves,
                () => new AvatarPlacement(video.AvatarLayer, stage.SpawnPoints.Default),
                context.FrameLoop,
                context.MonotonicClock,
                context.SystemClock,
                metrics,
                log,
                tracking,
                new AutoMotion(motions, motionFiles, new System.Random().NextDouble, log));
        }

        /// <summary>
        /// Audio's stream bus for a recording as plain values, so Video does not reference Audio (recording
        /// detailed design 3); none when Audio did not start. Read when each recording starts.
        /// </summary>
        public static RecordingAudio RecordingAudioOf(IAudioService audio)
        {
            if (audio == null || !audio.RecordingTap.IsValid)
            {
                return default;
            }

            return new RecordingAudio(audio.RecordingTap.Context, audio.RecordingTap.Read, audio.StreamLatency);
        }

        /// <summary>The same for a stream, with its own tap, so a stream and a recording can run at once.</summary>
        public static RecordingAudio StreamingAudioOf(IAudioService audio)
        {
            if (audio == null || !audio.StreamingTap.IsValid)
            {
                return default;
            }

            return new RecordingAudio(audio.StreamingTap.Context, audio.StreamingTap.Read, audio.StreamLatency);
        }

        /// <summary>
        /// Whether the stream is live, for the parts on it (stream parts detailed design 6). Reconnecting is: the viewers'
        /// stream goes on, and so does its time. Recording alone is not.
        /// </summary>
        internal static StreamLiveState LiveStateOf(StreamingState state, TimeSpan elapsed)
        {
            return state == StreamingState.Live || state == StreamingState.Reconnecting ? new StreamLiveState(true, elapsed) : default;
        }

        private static AudioService CreateAudio(ApplicationCompositionContext context, OpenedProject project, IPerformanceMetrics metrics, ILog log)
        {
            (AudioSettings settings, ConfigSaveScheduler<AudioSettings> saves) = LoadSettings(
                AudioService.CreateStore(project.ProfileDirectory(ProfileKind.Audio), context.SystemClock, project.ProfileFileName(ProfileKind.Audio)),
                "Audio",
                context,
                log);

            // WASAPI stays behind NativeAudioEngine; the rest of the application sees IAudioService (audio detailed design 3).
            return new AudioService(settings, saves, NativeAudioEngine.Create, context.FrameLoop, context.MonotonicClock, ProjectOpener.NewId, metrics, log);
        }

        private static TrackingService CreateTracking(ApplicationCompositionContext context, OpenedProject project, CaptureService capture, VideoQualityLevel quality, IPerformanceMetrics metrics, ILog log)
        {
            ConfigFileStore<TrackingSettings> store = TrackingService.CreateStore(project.ProfileDirectory(ProfileKind.Tracking), context.SystemClock, project.ProfileFileName(ProfileKind.Tracking));
            bool first = !File.Exists(store.FilePath);
            (TrackingSettings settings, ConfigSaveScheduler<TrackingSettings> saves) = LoadSettings(store, "Tracking", context, log);
            settings = FirstTrackingSettings(settings ?? new TrackingSettings(), first, quality);
            IVideoCaptureSource camera = capture?.Find(CaptureService.TrackingCameraId);
            return new TrackingService(CreateTrackingProvider(context, camera, metrics, log), camera, context.FrameLoop, context.MonotonicClock, settings, saves, metrics, log);
        }

        /// <summary>
        /// The tracking settings to start with. A profile that has none yet starts tracking, so choosing a camera is
        /// all it takes; nothing opens until one is chosen (user's request, 2026-12-29). On a PC drawing at the light
        /// quality it starts without the hands, whose inference was the slowest on a laptop with an integrated GPU
        /// (100 ms on average, against 68 for the body and 54 for the face; tracking detailed design 10). Saved
        /// settings stay as they are. Pure.
        /// </summary>
        public static TrackingSettings FirstTrackingSettings(TrackingSettings settings, bool first, VideoQualityLevel quality)
        {
            if (!first)
            {
                return settings;
            }

            TrackingSettings next = settings.Clone();
            next.Running = true;
            if (quality == VideoQualityLevel.Light)
            {
                next.Regions &= ~TrackingRegions.Hands;
            }

            return next;
        }

        /// <summary>
        /// The MediaPipe provider when the plugin is installed. Without it the project still compiles
        /// and runs, and tracking reports that it cannot start (tracking detailed design 16.2).
        /// </summary>
        private static ITrackingProvider CreateTrackingProvider(ApplicationCompositionContext context, IVideoCaptureSource camera, IPerformanceMetrics metrics, ILog log)
        {
            if (camera == null)
            {
                return null;
            }

#if VV_MEDIAPIPE
            string models = Path.Combine(UnityEngine.Application.streamingAssetsPath, MediaPipeTracking.ModelFolder);
            return MediaPipeTracking.Create(camera, models, context.MonotonicClock, metrics, log);
#else
            log?.Warning("MediaPipeUnityPlugin is not installed, so tracking is unavailable. Run tools/deps/fetch-mediapipe.ps1.");
            return null;
#endif
        }

        private static ApplicationLoggingService CreateLogging(ApplicationCompositionContext context)
        {
            var header = new LogSessionHeader(
                context.Session.SessionId,
                context.Session.StartedAtUtc,
                context.BuildInfo.ApplicationVersion,
                context.BuildInfo.BuildIdentifier,
                context.BuildInfo.UnityVersion,
                context.BuildInfo.OperatingSystem);

            var service = new LoggingService(
                new LoggingSettings(),
                GetLogDirectory(context.DataRoot, context.Environment),
                header,
                context.SystemClock,
                context.MonotonicClock);

            return new ApplicationLoggingService(service, context.FoundationLog);
        }
    }
}
