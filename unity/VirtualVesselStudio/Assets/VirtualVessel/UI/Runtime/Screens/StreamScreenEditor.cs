using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Preview;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the stream screen page (docs/&lt;lang&gt;/ui/screens/setup.md 21).</summary>
    [StringKeys]
    public static class StreamScreenStrings
    {
        public const string Unavailable = "setup.stream-screen.unavailable";
        public const string Undo = "setup.stream-screen.undo";
        public const string UndoTip = "setup.stream-screen.undo.tip";
        public const string Redo = "setup.stream-screen.redo";
        public const string RedoTip = "setup.stream-screen.redo.tip";
    }

    /// <summary>
    /// The settings' stream screen page (system design 11.16): everything placed flat on the stream, arranged on a
    /// large preview. It edits the same placements as the live screen, with the same editor.
    /// </summary>
    public sealed class StreamScreenEditor : VisualElement
    {
        public const string UssClass = "vv-stream-screen";
        public const string ToolbarClass = UssClass + "__toolbar";
        public const string HintClass = UssClass + "__hint";

        public StreamScreenEditor(IStreamPreviewSource preview, IReadOnlyList<IFrameSource> frames)
        {
            AddToClassList(UssClass);
            Placement = new StreamPlacement(preview, frames);
            Add(Placement.Preview);

            // Ctrl+Z works only while the canvas has focus, and nothing says so; the buttons always do.
            UndoButton = Ui.Button(StreamScreenStrings.Undo).WithTooltip(StreamScreenStrings.UndoTip, "Ctrl+Z");
            RedoButton = Ui.Button(StreamScreenStrings.Redo).WithTooltip(StreamScreenStrings.RedoTip, "Ctrl+Y");
            UndoButton.clicked += Placement.Canvas.Undo;
            RedoButton.clicked += Placement.Canvas.Redo;
            var toolbar = new VisualElement();
            toolbar.AddToClassList(ToolbarClass);
            toolbar.Add(UndoButton);
            toolbar.Add(RedoButton);
            Add(toolbar);
            Placement.Canvas.History.Changed += RefreshHistory;
            RefreshHistory();

            Add(Ui.Text(LiveStrings.Hint, HintClass, "vv-text-body"));
            Card layers = Ui.Card(LiveStrings.Layers);
            layers.Add(Placement.Layers);
            Add(layers);
            Placement.ClearSelectionOutside(this);
        }

        public StreamPlacement Placement { get; }

        public ActionButton UndoButton { get; }

        public ActionButton RedoButton { get; }

        private void RefreshHistory()
        {
            UndoButton.SetEnabled(Placement.Canvas.History.CanUndo);
            RedoButton.SetEnabled(Placement.Canvas.History.CanRedo);
        }
    }
}
