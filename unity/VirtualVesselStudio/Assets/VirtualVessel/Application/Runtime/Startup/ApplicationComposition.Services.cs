using System;
using System.Collections.Generic;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Updates;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.Projects;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI.Shortcuts;
using VirtualVessel.Video;
using VirtualVessel.Video.Mascot;
using VirtualVessel.Video.Recording;
using VirtualVessel.Voice;
using VirtualVessel.VoiceLab;
using VirtualVessel.VoiceLab.Activation;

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
            public BuiltInAudioClips Samples;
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
            public AppUpdateService Updates;
            public VoiceLabService VoiceLab;
            public VoiceLabSetupService VoiceLabSetup;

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
    }
}
