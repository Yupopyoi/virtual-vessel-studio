using System;
using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Projects;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Shortcuts;
using VirtualVessel.Voice;
using VirtualVessel.Voice.Models;

namespace VirtualVessel.Application.Startup
{
    // The audio services: the mixer, the BGM and SE, and the voice conversion on the microphone.
    internal static partial class ApplicationComposition
    {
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

            // The BGM and SE that come with the app, added to the library in the system's language when the user asks.
            yield return new ApplicationServiceDescriptor(
                BuiltInAudioClips.ServiceName,
                ServiceCriticality.Optional,
                () => built.Samples = new BuiltInAudioClips(
                    built.Clips,
                    Path.Combine(UnityEngine.Application.streamingAssetsPath, BuiltInAudioClips.Folder),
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
    }
}
