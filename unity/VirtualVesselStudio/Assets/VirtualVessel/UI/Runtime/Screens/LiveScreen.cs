using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Stage;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Preview;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the live screen (docs/&lt;lang&gt;/ui/screens/live.md).</summary>
    [StringKeys]
    public static class LiveStrings
    {
        public const string Layers = "live.layers";
        public const string Hint = "live.hint";
    }

    /// <summary>
    /// The live screen: the stream preview with placement editing on it, recording, and the stacking
    /// order (docs/&lt;lang&gt;/ui/screens/live.md). Capture is started and stopped on the setup screen.
    /// </summary>
    public sealed class LiveScreen : VisualElement
    {
        public const string UssClass = "vv-live";
        public const string PreviewClass = UssClass + "__preview";
        public const string LayersClass = UssClass + "__layers";
        public const string HintClass = UssClass + "__hint";

        /// <param name="services">
        /// The stream preview (null shows "no video"), Stage's videos to place (none leaves out placement
        /// editing), recording, and tracking for the arms and hands in view; a service that is null is left out.
        /// </param>
        public LiveScreen(ScreenServices services)
        {
            services ??= new ScreenServices();
            IStreamPreviewSource preview = services.StreamPreview;
            IReadOnlyList<IFrameSource> frames = services.FrameSources;
            ITrackingSource tracking = services.Tracking;
            AddToClassList(UssClass);
            Preview = new StreamPreview();
            Preview.AddToClassList(PreviewClass);
            if (preview != null)
            {
                Preview.Bind(preview);
            }

            // The screen scrolls, so nothing gives the preview a height to fill: it takes the stream's
            // shape from its width. A size, so code rather than USS (UI foundation detailed design 9.9).
            Preview.RegisterCallback<GeometryChangedEvent>(evt => Preview.style.height = evt.newRect.width * 9f / 16f);
            Add(Preview);

            // Under the stream, so recording starts and stops from here (recording detailed design 18.1).
            if (services.Recording != null)
            {
                Record = new RecordControl(services.Recording, services.Explorer, services.VoiceLab);
                Add(Record);
            }

            // Next to recording: going live and ending the stream (streaming detailed design 18.1).
            if (services.Streaming != null)
            {
                Stream = new StreamControl(services.Streaming, services.VoiceLab);
                Add(Stream);
            }

            // Next to recording, so the user sees the voice and the game are heard (audio detailed design 18).
            if (services.Audio != null && services.Audio.Sources.Count > 0)
            {
                Audio = new AudioStrip(services.Audio);
                Add(Audio);
            }

            // Right under the stream, so an arm that rests can be told from one the camera does not see.
            if (tracking != null)
            {
                Limbs = new LimbStatusRow(tracking);
                Add(Limbs);
            }

            // BGM and SE played while live (BGM and SE detailed design); they are registered on the setup screen.
            if (services.AudioClips != null && (services.Bgm != null || services.SoundEffects != null))
            {
                IAudioSource music = null;
                IAudioSource effects = null;
                foreach (IAudioSource source in services.Audio?.Sources ?? Array.Empty<IAudioSource>())
                {
                    music = source.Role == AudioSourceRole.Music ? source : music;
                    effects = source.Role == AudioSourceRole.SoundEffect ? source : effects;
                }

                Players = new AudioPlayersPanel(services.AudioClips, services.Bgm, services.SoundEffects, music, effects, services.Audio);
                Add(Players);
            }

            Canvas = new FrameCanvas();
            Canvas.SetSources(frames ?? Array.Empty<IFrameSource>());
            if (preview != null && frames != null && frames.Count > 0)
            {
                Preview.Overlay.Add(Canvas);
            }

            Card layers = Ui.Card(LiveStrings.Layers);
            layers.AddToClassList(LayersClass);
            Layers = new LayerList(Canvas);
            layers.Add(Layers);
            Add(layers);
            Add(Ui.Text(LiveStrings.Hint, HintClass, "vv-text-body"));

            // A video stretched over the whole stream leaves no empty place on the canvas to click, so a press on
            // an empty part around it clears the selection too (the user's review, 2026-11-14). Caught on the
            // panel's root, as the margins and the header around the preview are not this screen's (a handler on
            // the screen alone missed them, 2026-11-15). Presses on the canvas and the layer list are theirs, and a
            // control keeps the selection, so Record or a menu item does not drop it.
            EventCallback<PointerDownEvent> clearOutside = evt =>
            {
                if (evt.button == 0 && Canvas.Selected != null && ClearsSelection(evt.target as VisualElement, Canvas, Layers))
                {
                    Canvas.Select(null);
                }
            };
            RegisterCallback<AttachToPanelEvent>(evt => evt.destinationPanel.visualTree.RegisterCallback(clearOutside));
            RegisterCallback<DetachFromPanelEvent>(evt => evt.originPanel.visualTree.UnregisterCallback(clearOutside));
        }

        /// <summary>
        /// Whether a press on <paramref name="target"/> clears the placement selection: not on a control (anything
        /// that takes focus, such as a button or a menu) nor inside one of <paramref name="keep"/>. Pure.
        /// </summary>
        public static bool ClearsSelection(VisualElement target, params VisualElement[] keep)
        {
            if (target == null)
            {
                return false;
            }

            for (VisualElement element = target; element != null; element = element.parent)
            {
                if (element.focusable || Array.IndexOf(keep, element) >= 0)
                {
                    return false;
                }
            }

            return true;
        }

        public StreamPreview Preview { get; }

        /// <summary>Starting and stopping a recording; null without recording.</summary>
        public RecordControl Record { get; }

        public StreamControl Stream { get; }

        /// <summary>The sources' levels and mute buttons; null without audio.</summary>
        public AudioStrip Audio { get; }

        /// <summary>BGM and SE; null without them.</summary>
        public AudioPlayersPanel Players { get; }

        /// <summary>The arms and hands in view; null without tracking.</summary>
        public LimbStatusRow Limbs { get; }

        public FrameCanvas Canvas { get; }

        public LayerList Layers { get; }
    }
}
