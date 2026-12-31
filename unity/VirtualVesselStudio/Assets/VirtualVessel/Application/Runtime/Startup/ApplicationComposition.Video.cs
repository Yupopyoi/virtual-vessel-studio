using System;
using System.Collections.Generic;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Credentials;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Shortcuts;
using VirtualVessel.Video;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.Startup
{
    // The stream video and what builds on it: the stage, recording, and streaming.
    internal static partial class ApplicationComposition
    {
        // Read once, by whichever needs it first: Video for its size and level, Tracking for its first parts.
        private static VideoQualityChoice VideoQualityOf(ApplicationCompositionContext context, Built built)
        {
            return built.VideoQuality ??= LoadVideoQuality(context, built.Log("Video", "Stream"));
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
    }
}
