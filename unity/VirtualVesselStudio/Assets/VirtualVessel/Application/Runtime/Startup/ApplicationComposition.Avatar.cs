using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.Stage;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI.Localization;
using VirtualVessel.Video;
using VirtualVessel.Video.Mascot;

namespace VirtualVessel.Application.Startup
{
    // Tracking, the avatar it moves, and the desktop mascot.
    internal static partial class ApplicationComposition
    {
        // Tracking runs on the tracking camera, one of the capture sources (tracking detailed design 5.3). Optional:
        // without it the avatar keeps its rest pose and everything else runs. The developers' recordings of tracking
        // (tracking detailed design 12) come after it, in the Data Root's Cache, so they stop first and close a
        // recording in progress.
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
    }
}
