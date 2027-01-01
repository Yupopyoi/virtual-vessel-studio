using System;
using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Stage;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Settings;
using VirtualVessel.Video;
using VirtualVessel.VoiceLab;
using VirtualVessel.VoiceLab.Activation;
using VirtualVessel.Voice;

namespace VirtualVessel.Application.Startup
{
    // The UI, last, and what the screens are handed.
    internal static partial class ApplicationComposition
    {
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
            VoiceLabService voiceLab = built.VoiceLab = Configure(VoiceLabService.Create(context.ConfigDirectory, context.DataRoot.GetDirectory(DataRootDirectory.VoiceLab), context.DataRoot.GetDirectory(DataRootDirectory.VoiceModels), context.SystemClock, built.Log("VoiceLab", "Design"), appScripts: GetVoiceLabScripts(context.Environment, UnityEngine.Application.dataPath)), built.Voice);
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
                VoiceLabSetup = built.VoiceLabSetup = PauseWhileLive(CreateVoiceLabSetup(context, voiceLab, built.Log("VoiceLab", "Activation")), built.Streaming, built.Recording),
                AudioPreview = built.Audio,
                AudioClips = built.Clips,
                AudioSamples = built.Samples,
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
                Storage = new AppStorage(context.ConfigDirectory, context.DataRoot, AppDataParts.Create(null), () => ResetKeeps(voiceLab), () => context.UiRoot?.QuitWithoutAsking()),
                Updates = built.Updates,
                Backdrop = built.Stage?.Backdrop,
            };
        }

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
