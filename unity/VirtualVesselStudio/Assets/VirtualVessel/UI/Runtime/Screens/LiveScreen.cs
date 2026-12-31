using System;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Icons;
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
        public const string Lock = "live.lock";
        public const string LockTip = "live.lock.tip";
        public const string Unlock = "live.unlock";
        public const string UnlockTip = "live.unlock.tip";
        public const string LockedHint = "live.locked.hint";
    }

    /// <summary>
    /// The live screen: the stream preview with placement editing on it, and under it what is used while live: the
    /// stream and the recording, the scenes, the sound, and tracking (docs/&lt;lang&gt;/ui/screens/live.md). Capture is started
    /// and stopped on the setup screen, and the stacking order is on the stream screen editor.
    /// </summary>
    public sealed class LiveScreen : VisualElement, IScreen
    {
        public const string UssClass = "vv-live";
        public const string PreviewClass = UssClass + "__preview";
        public const string ControlsClass = UssClass + "__controls";
        public const string ScenesClass = UssClass + "__scenes";
        public const string LockClass = UssClass + "__lock";
        public const string HintClass = UssClass + "__hint";

        private readonly StreamPlacement _placement;
        private readonly Icon _lockIcon;
        private readonly KeyedText _hintText;

        /// <param name="services">
        /// The stream preview (null shows "no video"), Stage's videos to place (none leaves out placement
        /// editing), recording, and tracking for the arms and hands in view; a service that is null is left out.
        /// </param>
        /// <param name="locked">Whether everything is locked at first (<see cref="PlacementLocked"/>).</param>
        /// <param name="lockChanged">Told when the user locks or unlocks everything, to keep it for the next start.</param>
        public LiveScreen(ScreenServices services, bool locked = false, Action<bool> lockChanged = null)
        {
            services ??= new ScreenServices();
            ITrackingSource tracking = services.Tracking;
            AddToClassList(UssClass);
            _placement = new StreamPlacement(services.StreamPreview, services.FrameSources, services.StreamParts, services.Scenes);
            Preview.AddToClassList(PreviewClass);
            Add(Preview);
            LockButton = Ui.Button(null);
            LockButton.AddToClassList(LockClass);
            _lockIcon = new Icon(IconName.Unlock) { pickingMode = PickingMode.Ignore };
            _lockIcon.AddToClassList(LockClass + "-icon");
            LockButton.Insert(0, _lockIcon);
            LockButton.clicked += () =>
            {
                PlacementLocked = !PlacementLocked;
                lockChanged?.Invoke(PlacementLocked);
            };

            // One line in the order the user asked for (2026-12-31): the stream, the recording, the numbers, the lock.
            var controls = new VisualElement();
            controls.AddToClassList(ControlsClass);
            Add(controls);
            if (services.Streaming != null)
            {
                Stream = new StreamControl(services.Streaming, services.VoiceLab);
                controls.Add(Stream);
                Add(Stream.Notes);
            }

            if (services.Recording != null)
            {
                Record = new RecordControl(services.Recording, services.Explorer, services.VoiceLab);
                controls.Add(Record);
                Add(Record.Notes);
            }

            controls.Add(Preview.Info);
            if (Canvas.parent != null)
            {
                controls.Add(LockButton);
            }

            // Scenes are made on the stream screen editor; one alone leaves nothing to choose.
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

            // So the user sees the voice and the game are heard (audio detailed design 18).
            if (services.Audio != null && services.Audio.Sources.Count > 0)
            {
                Audio = new AudioStrip(services.Audio);
                Add(Audio);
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

            // Tracking after the sound: an arm that rests can be told from one the camera does not see.
            if (tracking != null)
            {
                Limbs = new LimbStatusRow(tracking);
                Add(Limbs);
            }

            Label hint = QuietText.Of(new Label { pickingMode = PickingMode.Ignore });
            hint.AddToClassList(HintClass);
            hint.AddToClassList("vv-text-body");
            _hintText = new KeyedText(hint, text => hint.text = text);
            Add(hint);
            PlacementLocked = locked;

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

        /// <summary>Locks everything on the stream against edits from this screen at one press, and unlocks it.</summary>
        public ActionButton LockButton { get; }

        /// <summary>
        /// Whether nothing on the stream can be moved from here (live.md 3). Each video's own lock stays as it is, and the
        /// stream screen editor still moves them (the user's decision, 2026-12-31).
        /// </summary>
        public bool PlacementLocked
        {
            get => Canvas.EditingLocked;
            private set
            {
                Canvas.EditingLocked = value;
                _lockIcon.Name = value ? IconName.Lock : IconName.Unlock;
                LockButton.TextKey = value ? LiveStrings.Unlock : LiveStrings.Lock;
                LockButton.WithTooltip(value ? LiveStrings.UnlockTip : LiveStrings.LockTip);
                LockButton.Variant = value ? ButtonVariant.Primary : ButtonVariant.Secondary;
                _hintText.Key = value ? LiveStrings.LockedHint : LiveStrings.Hint;
            }
        }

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

        private static void ShowScenes(VisualElement row, int count)
        {
            row.style.display = count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
