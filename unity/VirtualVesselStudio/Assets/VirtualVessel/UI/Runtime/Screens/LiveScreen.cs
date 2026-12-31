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
using VirtualVessel.UI.Settings;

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
        public const string OpenPanel = "live.panel.open";
        public const string ClosePanel = "live.panel.close";
    }

    /// <summary>
    /// The live screen: the stream preview with placement editing on it, under it the stream and the
    /// recording, and beside it a panel that opens and closes with the lock, the scenes, the sound, and tracking
    /// (docs/&lt;lang&gt;/ui/screens/live.md). The screen never scrolls; the preview takes the room the panel leaves. Capture
    /// is started and stopped on the setup screen, and the stacking order is on the stream screen editor.
    /// </summary>
    public sealed class LiveScreen : VisualElement, IScreen
    {
        public const string UssClass = "vv-live";
        public const string PreviewClass = UssClass + "__preview";
        public const string MainClass = UssClass + "__main";
        public const string ControlsClass = UssClass + "__controls";
        public const string PanelTabClass = UssClass + "__panel-tab";
        public const string PanelOpenClass = UssClass + "--panel-open";
        public const string NarrowClass = UssClass + "--narrow";
        public const string SideClass = UssClass + "__side";
        public const string SideContentClass = UssClass + "__side-content";
        public const string ScenesClass = UssClass + "__scenes";
        public const string SoundClass = UssClass + "__sound";
        public const string LockClass = UssClass + "__lock";
        public const string HintClass = UssClass + "__hint";

        /// <summary>Narrower than this, the open panel lies over the preview, which would get too small to see beside it.</summary>
        public const float NarrowWidth = 640f;

        private readonly StreamPlacement _placement;
        private readonly Icon _lockIcon;
        private readonly VisualElement _side;
        private readonly Label _hint;

        /// <param name="services">
        /// The stream preview (null shows "no video"), Stage's videos to place (none leaves out placement
        /// editing), recording, and tracking for the arms and hands in view; a service that is null is left out.
        /// </param>
        /// <param name="settings">Keeps the lock and whether the panel is open for the next start; null keeps neither.</param>
        public LiveScreen(ScreenServices services, UiSettingsService settings = null)
        {
            services ??= new ScreenServices();
            ITrackingSource tracking = services.Tracking;
            AddToClassList(UssClass);
            _placement = new StreamPlacement(services.StreamPreview, services.FrameSources, services.StreamParts, services.Scenes);
            Preview.AddToClassList(PreviewClass);

            var main = new VisualElement();
            main.AddToClassList(MainClass);
            main.Add(Preview);
            Add(main);

            PanelTab = Ui.Button(null);
            PanelTab.AddToClassList(PanelTabClass);
            var arrow = new Icon(IconName.ChevronDown) { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList(PanelTabClass + "-icon");
            PanelTab.Add(arrow);
            PanelTab.clicked += () =>
            {
                PanelOpen = !PanelOpen;
                settings?.SetLivePanelOpen(PanelOpen);
            };
            Add(PanelTab);

            // Only the panel scrolls, when a low window cannot hold it (the user's request, 2026-12-31).
            var side = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            side.AddToClassList(SideClass);
            side.contentContainer.AddToClassList(SideContentClass);
            ScreenHost.FloatScroller(side);
            Add(side);
            _side = side;

            LockButton = Ui.Button(null);
            LockButton.AddToClassList(LockClass);
            _lockIcon = new Icon(IconName.Unlock) { pickingMode = PickingMode.Ignore };
            _lockIcon.AddToClassList(LockClass + "-icon");
            LockButton.Insert(0, _lockIcon);
            LockButton.clicked += () =>
            {
                PlacementLocked = !PlacementLocked;
                settings?.SetLivePlacementLocked(PlacementLocked);
            };

            // The only controls that stay in sight with the panel closed (the user's decision, 2026-12-31).
            var controls = new VisualElement();
            controls.AddToClassList(ControlsClass);
            main.Add(controls);

            // On a line of its own right under them, so that a recording that starts does not move it (the user's request, 2026-12-31).
            main.Add(Preview.Info);
            if (services.Streaming != null)
            {
                Stream = new StreamControl(services.Streaming, services.VoiceLab);
                controls.Add(Stream);
                main.Add(Stream.Notes);
            }

            if (services.Recording != null)
            {
                Record = new RecordControl(services.Recording, services.Explorer, services.VoiceLab);
                controls.Add(Record);
                main.Add(Record.Notes);
            }

            _hint = Ui.Text(LiveStrings.Hint, HintClass, "vv-text-body");
            if (Canvas.parent != null)
            {
                side.Add(LockButton);
                side.Add(_hint);
            }

            // Scenes are made on the stream screen editor; one alone leaves nothing to choose.
            if (services.Scenes != null)
            {
                Scenes = new SceneButtons(services.Scenes);
                Card card = Ui.Card(SceneStrings.Title);
                card.AddToClassList(ScenesClass);
                card.Add(Scenes);
                side.Add(card);
                PanelLifetime.WhileAttached(card, _ =>
                {
                    ShowScenes(card, services.Scenes.Scenes.Value.Count);
                    return services.Scenes.Scenes.Subscribe(scenes => ShowScenes(card, scenes.Count));
                });
            }

            // So the user sees the voice and the game are heard (audio detailed design 18).
            if (services.Audio != null && services.Audio.Sources.Count > 0)
            {
                Audio = new AudioStrip(services.Audio);
                Card card = Ui.Card(AudioStrings.Title);
                card.AddToClassList(SoundClass);
                card.Add(Audio);
                side.Add(card);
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
                side.Add(Players);
            }

            // Tracking after the sound: an arm that rests can be told from one the camera does not see.
            if (tracking != null)
            {
                Limbs = new LimbStatusRow(tracking);
                side.Add(Limbs);
            }

            PlacementLocked = settings?.LivePlacementLocked ?? false;
            PanelOpen = settings?.LivePanelOpen ?? true;
            _placement.ClearSelectionOutside(this);
            RegisterCallback<AttachToPanelEvent>(_ => ScreenHost.SetFill(this, true));
            RegisterCallback<GeometryChangedEvent>(evt => EnableInClassList(NarrowClass, evt.newRect.width < NarrowWidth));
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
                _hint.style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        /// <summary>Opens and closes the panel; at the panel's edge, or the screen's while it is closed.</summary>
        public ActionButton PanelTab { get; }

        /// <summary>Whether the panel beside the preview shows; the preview is smaller then.</summary>
        public bool PanelOpen
        {
            get => _side.style.display.value != DisplayStyle.None;
            private set
            {
                _side.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                EnableInClassList(PanelOpenClass, value);
                PanelTab.WithTooltip(value ? LiveStrings.ClosePanel : LiveStrings.OpenPanel);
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

        private static void ShowScenes(VisualElement card, int count)
        {
            card.style.display = count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
