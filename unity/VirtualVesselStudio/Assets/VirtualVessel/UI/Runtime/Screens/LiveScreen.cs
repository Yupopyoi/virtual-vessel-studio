using System;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Preview;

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
    public sealed class LiveScreen : VisualElement, IScreen
    {
        public const string UssClass = "vv-live";
        public const string PreviewClass = UssClass + "__preview";
        public const string LayersClass = UssClass + "__layers";
        public const string ScenesClass = UssClass + "__scenes";
        public const string HintClass = UssClass + "__hint";

        private readonly StreamPlacement _placement;

        /// <param name="services">
        /// The stream preview (null shows "no video"), Stage's videos to place (none leaves out placement
        /// editing), recording, and tracking for the arms and hands in view; a service that is null is left out.
        /// </param>
        public LiveScreen(ScreenServices services)
        {
            services ??= new ScreenServices();
            ITrackingSource tracking = services.Tracking;
            AddToClassList(UssClass);
            _placement = new StreamPlacement(services.StreamPreview, services.FrameSources, services.StreamParts, services.Scenes);
            Preview.AddToClassList(PreviewClass);
            Add(Preview);
            Add(Preview.Info);

            // Right under the stream it changes. Scenes are made on the stream screen editor; one alone leaves nothing to choose.
            if (services.Scenes != null)
            {
                Scenes = new SceneButtons(services.Scenes);
                var row = new VisualElement();
                row.AddToClassList(ScenesPanel.RowClass);
                row.AddToClassList(ScenesClass);
                row.Add(Ui.Text(SceneStrings.Title, ScenesPanel.LabelClass, "vv-text-body"));
                row.Add(Scenes);
                Add(row);
                PanelLifetime.WhileAttached(row, _ =>
                {
                    ShowScenes(row, services.Scenes.Scenes.Value.Count);
                    return services.Scenes.Scenes.Subscribe(scenes => ShowScenes(row, scenes.Count));
                });
            }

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

            Card layers = Ui.Card(LiveStrings.Layers);
            layers.AddToClassList(LayersClass);
            layers.Add(Layers);
            Add(layers);
            Add(Ui.Text(LiveStrings.Hint, HintClass, "vv-text-body"));

            _placement.ClearSelectionOutside(this);
        }

        // What can be undone is only what was edited here: the settings' stream screen page edits the same placements
        // while this screen is hidden (UI foundation detailed design 9.3).
        void IScreen.OnShown()
        {
        }

        void IScreen.OnHidden()
        {
            Canvas.EndEditing();
        }

        public StreamPreview Preview => _placement.Preview;

        /// <summary>Going to another scene; null without them.</summary>
        public SceneButtons Scenes { get; }

        /// <summary>Starting and stopping a recording; null without recording.</summary>
        public RecordControl Record { get; }

        public StreamControl Stream { get; }

        /// <summary>The sources' levels and mute buttons; null without audio.</summary>
        public AudioStrip Audio { get; }

        /// <summary>BGM and SE; null without them.</summary>
        public AudioPlayersPanel Players { get; }

        /// <summary>The arms and hands in view; null without tracking.</summary>
        public LimbStatusRow Limbs { get; }

        public FrameCanvas Canvas => _placement.Canvas;

        public LayerList Layers => _placement.Layers;

        private static void ShowScenes(VisualElement row, int count)
        {
            row.style.display = count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
