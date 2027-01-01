using System;
using System.Collections.Generic;
using VirtualVessel.Application.Updates;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;
using VirtualVessel.UI.Credits;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Preview;
using VirtualVessel.UI.Shortcuts;
using VirtualVessel.Video;
using VirtualVessel.Video.Mascot;
using VirtualVessel.Video.Recording;
using VirtualVessel.Voice;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The application's services the live and settings screens show (docs/&lt;lang&gt;/ui/screens/), in
    /// one place so that a new one reaches its Card without a new parameter at every step on the way.
    /// The application composition fills it once; a service that is not there is null, and its part of
    /// the screens says so or is left out.
    /// </summary>
    public sealed class ScreenServices
    {
        /// <summary>The stream video for the live screen and the face picture (Video); null shows "no video".</summary>
        public IStreamPreviewSource StreamPreview { get; set; }

        /// <summary>The videos to place on the live screen (Stage).</summary>
        public IReadOnlyList<IFrameSource> FrameSources { get; set; } = Array.Empty<IFrameSource>();

        /// <summary>The clock, elapsed time, and telops over the stream (Stage); null leaves them out.</summary>
        public IStreamParts StreamParts { get; set; }

        /// <summary>The scenes to switch between (Stage); null leaves them out.</summary>
        public IStageScenes Scenes { get; set; }

        /// <summary>What covers the stream as the scenes change (Stage); null leaves them out.</summary>
        public IStageTransitions Transitions { get; set; }

        /// <summary>The avatar's frame among them (Stage), so the face picture zooms about the avatar; null zooms about the stream's middle.</summary>
        public IFrameSource AvatarFrame { get; set; }

        /// <summary>The capture sources (Capture); null says capture is unavailable.</summary>
        public ICaptureSources Captures { get; set; }

        /// <summary>The sound sources (Audio); null says audio is unavailable.</summary>
        public IAudioService Audio { get; set; }

        /// <summary>The voice conversion prototype, for the Diagnostics screen; null leaves its Card out.</summary>
        public IVoiceConversion Voice { get; set; }

        /// <summary>Converting a recording with a voice for the user to hear (Voice), for Voice Lab's STEP 4; null leaves it out.</summary>
        public IVoiceTrial VoiceTrial { get; set; }

        /// <summary>Voice Lab (VoiceLab), for its screen; null shows it as not set up.</summary>
        public IVoiceLab VoiceLab { get; set; }

        /// <summary>Preparing Voice Lab on this PC (Voice Lab detailed design 8.1); null leaves Voice Lab as it is.</summary>
        public IVoiceLabSetup VoiceLabSetup { get; set; }

        /// <summary>What Voice Lab has made, for its Made voices tab; null leaves the tab out.</summary>
        public IVoiceLabLibrary VoiceLabLibrary { get; set; }

        /// <summary>Playing samples to the user only (Audio), for Voice Lab's candidates; null leaves out the play buttons.</summary>
        public IAudioPreview AudioPreview { get; set; }

        /// <summary>The registered BGM and SE (BGM and SE detailed design); null without them.</summary>
        public IAudioClipLibrary AudioClips { get; set; }

        /// <summary>The BGM and SE that come with the app, added when the user asks; null leaves out "Add samples".</summary>
        public IAudioSamples AudioSamples { get; set; }

        public IBgmPlayer Bgm { get; set; }

        public ISoundEffectPlayer SoundEffects { get; set; }

        /// <summary>
        /// The keys that play sound effects from any app (BGM and SE detailed design 8.3); null leaves out the
        /// shortcut column.
        /// </summary>
        public IGlobalShortcuts Shortcuts { get; set; }

        /// <summary>Windows' own settings pages, such as microphone access; null leaves out the buttons that open them.</summary>
        public ISystemSettings SystemSettings { get; set; }

        /// <summary>The picture quality on this PC (Video); null leaves the rendering Card out.</summary>
        public IVideoQuality VideoQuality { get; set; }

        /// <summary>The stream video's size and frame rate (Video); null leaves their rows out of the rendering Card.</summary>
        public IVideoFormat VideoFormat { get; set; }

        /// <summary>Recording the stream (Video); null says recording is unavailable.</summary>
        public IRecordingService Recording { get; set; }

        /// <summary>Streaming (Streaming); null says streaming is unavailable.</summary>
        public IStreamingService Streaming { get; set; }

        /// <summary>Showing files and folders in Explorer; null leaves out "Open folder".</summary>
        public IFileExplorer Explorer { get; set; }

        /// <summary>Tracking (Tracking); null says it is unavailable.</summary>
        public ITrackingSource Tracking { get; set; }

        /// <summary>Developers' recordings of tracking (Tracking), for the Diagnostics screen; null leaves them out.</summary>
        public ITrackingRecordings TrackingRecordings { get; set; }

        /// <summary>Avatars (Avatar); null says they are unavailable.</summary>
        public IAvatarService Avatars { get; set; }

        /// <summary>The desktop mascot (Video); null when this PC cannot show it, which offers nothing.</summary>
        public IDesktopMascot Mascot { get; set; }

        /// <summary>The file-picking screen, such as for registering avatars; null disables picking files.</summary>
        public IFileDialog FileDialog { get; set; }

        /// <summary>The sample model shipped with the application, registered without picking a file; null hides that button.</summary>
        public string SampleAvatar { get; set; }

        /// <summary>The shipped license files for the credits; null leaves the credits out.</summary>
        public ICreditFiles Credits { get; set; }

        /// <summary>The stage's light (Stage); null leaves it out.</summary>
        public IStageLighting Lighting { get; set; }

        /// <summary>The 3D view for placing the lights (Stage detailed design 7.4); null without Stage.</summary>
        public IStageView StageView { get; set; }

        /// <summary>The space the app's data uses, deleting its logs, and resetting it; null leaves that Card out.</summary>
        public IAppStorage Storage { get; set; }

        /// <summary>The application's own updates; null leaves that Card out.</summary>
        public IAppUpdates Updates { get; set; }

        /// <summary>What the stage shows behind the avatar (Stage detailed design 7.5); null leaves it out.</summary>
        public IStageBackdrop Backdrop { get; set; }
    }
}
