using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the stream screen editor (docs/&lt;lang&gt;/ui/screens/stream-screen.md).</summary>
    [StringKeys]
    public static class StreamScreenStrings
    {
        public const string Unavailable = "stream.editor.unavailable";
        public const string Undo = "stream.editor.undo";
        public const string UndoTip = "stream.editor.undo.tip";
        public const string Redo = "stream.editor.redo";
        public const string RedoTip = "stream.editor.redo.tip";
        public const string Shared = "stream.editor.shared";
    }

    /// <summary>
    /// The stream screen editor (system design 11.16): everything placed flat on the stream, arranged on a large
    /// preview. It edits the same placements as the live screen, with the same editor.
    /// </summary>
    public sealed class StreamScreenEditor : VisualElement, IScreen
    {
        public const string UssClass = "vv-stream-screen";
        public const string StackedClass = UssClass + "--stacked";
        public const string MainClass = UssClass + "__main";
        public const string SideClass = UssClass + "__side";
        public const string SideContentClass = UssClass + "__side-content";
        public const string LayersClass = UssClass + "__layers";
        public const string FooterClass = UssClass + "__footer";
        public const string ToolbarClass = UssClass + "__toolbar";
        public const string HintClass = UssClass + "__hint";

        /// <summary>Narrower than this, the column goes under the preview, which would get too small to arrange on.</summary>
        public const float StackedWidth = 880f;

        /// <param name="services">The stream preview, Stage's videos to place, and the stream parts; without them a line says so.</param>
        public StreamScreenEditor(ScreenServices services)
        {
            services ??= new ScreenServices();
            AddToClassList(UssClass);
            if (!StreamPlacement.CanEdit(services.StreamPreview, services.FrameSources, services.StreamParts))
            {
                Add(Ui.Text(StreamScreenStrings.Unavailable, PlaceholderScreen.NoteClass, "vv-text-body"));
                return;
            }

            Placement = new StreamPlacement(services.StreamPreview, services.FrameSources, services.StreamParts, services.Scenes);
            var main = new VisualElement();
            main.AddToClassList(MainClass);
            main.Add(Placement.Preview);

            // One line, so that the preview gets the height.
            var footer = new VisualElement();
            footer.AddToClassList(FooterClass);
            footer.Add(Placement.Preview.Info);
            footer.Add(CreateToolbar());
            main.Add(footer);
            main.Add(Ui.Text(LiveStrings.Hint, HintClass, "vv-text-body"));
            Add(main);

            // Only the column scrolls, so the stream stays in view while its settings are changed (the user's request, 2026-12-30).
            var side = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            side.AddToClassList(SideClass);
            side.contentContainer.AddToClassList(SideContentClass);
            ScreenHost.FloatScroller(side);

            // The scene first: the backdrop, the parts, and the stacking order under it are the scene's (the user's request, 2026-12-31).
            if (services.Scenes != null)
            {
                Scenes = new ScenesPanel(services.Scenes, services.Transitions, services.Shortcuts);
                side.Add(Scenes);
            }

            // From the back of the stream to the front: the backdrop, the parts, then how everything is stacked (the user's request, 2026-12-31).
            if (services.Backdrop != null)
            {
                side.Add(new BackdropCard(services.Backdrop, services.FileDialog));
            }

            if (services.StreamParts != null)
            {
                Parts = new StreamPartsCard(services.StreamParts, Placement.Canvas, services.FileDialog);
                side.Add(Parts);

                // Wherever the focus is on this screen, such as on the button that just added the part, except in a text.
                RegisterCallback<KeyDownEvent>(OnDeleteKey, TrickleDown.TrickleDown);
            }

            Card layers = Ui.Card(LiveStrings.Layers);
            layers.Add(Placement.Layers);
            layers.AddToClassList(LayersClass);
            side.Add(layers);

            // Last and apart, as every scene shares them (the user's request, 2026-12-31).
            if (services.Transitions != null)
            {
                Shared = new SectionDivider(IconName.Setup, StreamScreenStrings.Shared);
                side.Add(Shared);
                Transitions = new TransitionsCard(services.Transitions, services.FileDialog);
                side.Add(Transitions);
            }

            Add(side);
            Placement.ClearSelectionOutside(this);
            RegisterCallback<GeometryChangedEvent>(e =>
            {
                bool stacked = e.newRect.width < StackedWidth;
                EnableInClassList(StackedClass, stacked);
                ScreenHost.SetFill(this, !stacked);
            });
        }

        /// <summary>The placement editor; null when there is nothing to edit.</summary>
        public StreamPlacement Placement { get; }

        /// <summary>The scenes at the top of the column; null without them.</summary>
        public ScenesPanel Scenes { get; }

        /// <summary>The Card of the clock, elapsed time, telops, and pictures; null without them.</summary>
        public StreamPartsCard Parts { get; }

        /// <summary>The heading over what every scene shares; null without anything to share.</summary>
        public SectionDivider Shared { get; }

        /// <summary>The Card of the transitions between scenes; null without them.</summary>
        public TransitionsCard Transitions { get; }

        public ActionButton UndoButton { get; private set; }

        public ActionButton RedoButton { get; private set; }

        void IScreen.OnShown()
        {
        }

        void IScreen.OnHidden()
        {
            // The live screen edits the same placements: an undo kept here would take back what is changed there.
            Placement?.Canvas.EndEditing();
        }

        // Before the canvas, where the key stops a capture; the selected part is no capture.
        private void OnDeleteKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Delete && !evt.ctrlKey && !evt.commandKey && !evt.shiftKey && !evt.altKey && Parts.Selected != null && !IsTextInput(evt.target as VisualElement))
            {
                Parts.RemoveSelected();
                evt.StopPropagation();
            }
        }

        /// <summary>Whether keys pressed on an element belong to a text being typed. Pure.</summary>
        public static bool IsTextInput(VisualElement target)
        {
            for (VisualElement element = target; element != null; element = element.parent)
            {
                if (element is TextField)
                {
                    return true;
                }
            }

            return false;
        }

        private VisualElement CreateToolbar()
        {
            // Ctrl+Z works only while the canvas has focus, and nothing says so; the buttons always do.
            UndoButton = Ui.Button(StreamScreenStrings.Undo).WithTooltip(StreamScreenStrings.UndoTip, "Ctrl+Z");
            RedoButton = Ui.Button(StreamScreenStrings.Redo).WithTooltip(StreamScreenStrings.RedoTip, "Ctrl+Y");
            UndoButton.clicked += Placement.Canvas.Undo;
            RedoButton.clicked += Placement.Canvas.Redo;
            var toolbar = new VisualElement();
            toolbar.AddToClassList(ToolbarClass);
            toolbar.Add(UndoButton);
            toolbar.Add(RedoButton);
            Placement.Canvas.History.Changed += RefreshHistory;
            RefreshHistory();
            return toolbar;
        }

        private void RefreshHistory()
        {
            UndoButton.SetEnabled(Placement.Canvas.History.CanUndo);
            RedoButton.SetEnabled(Placement.Canvas.History.CanRedo);
        }
    }
}
