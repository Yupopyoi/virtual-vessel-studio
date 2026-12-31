using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Preview;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The placement editor of a screen: the stream preview, the canvas on it, and the layer list. The live screen and
    /// the stream screen editor each have one and arrange its parts themselves; only the latter shows the list (system design 11.16).
    /// </summary>
    public sealed class StreamPlacement
    {
        private LayerList _layers;

        /// <param name="preview">The stream preview; null shows "no video" and no editor.</param>
        /// <param name="frames">Stage's videos to place.</param>
        /// <param name="parts">The stream parts, which come and go; null for none. Without either there is no editor.</param>
        /// <param name="scenes">The scenes the placements are of; null when there is only one.</param>
        public StreamPlacement(IStreamPreviewSource preview, IReadOnlyList<IFrameSource> frames, IStreamParts parts = null, IStageScenes scenes = null)
        {
            Preview = new StreamPreview();
            if (preview != null)
            {
                Preview.Bind(preview);
            }

            // The screen scrolls, so nothing gives the preview a height to fill: it takes the stream's
            // shape from its width. A size, so code rather than USS (UI foundation detailed design 9.9).
            Preview.RegisterCallback<GeometryChangedEvent>(evt => Preview.style.height = evt.newRect.width * 9f / 16f);
            Canvas = new FrameCanvas();
            frames ??= Array.Empty<IFrameSource>();
            Canvas.SetSources(frames);
            if (parts != null)
            {
                PanelLifetime.WhileAttached(Canvas, _ =>
                {
                    Canvas.SetSources(frames.Concat(parts.Screens.Value));
                    return parts.Screens.Subscribe(screens => Canvas.SetSources(frames.Concat(screens)));
                });
            }

            if (scenes != null)
            {
                // An edit under way belongs to the scene it was made in, and so do the undo steps.
                Canvas.RegisterCallback<AttachToPanelEvent>(_ => scenes.Changing += Canvas.EndEditing);
                Canvas.RegisterCallback<DetachFromPanelEvent>(_ => scenes.Changing -= Canvas.EndEditing);
            }

            if (CanEdit(preview, frames, parts))
            {
                Preview.Overlay.Add(Canvas);
            }
        }

        public StreamPreview Preview { get; }

        public FrameCanvas Canvas { get; }

        /// <summary>The stacking order, made when a screen shows it.</summary>
        public LayerList Layers => _layers ??= new LayerList(Canvas);

        /// <summary>Whether there is a stream to see and something to place on it. Pure.</summary>
        public static bool CanEdit(IStreamPreviewSource preview, IReadOnlyList<IFrameSource> frames, IStreamParts parts)
        {
            return preview != null && ((frames != null && frames.Count > 0) || parts != null);
        }

        /// <summary>
        /// Makes a press on an empty part around the preview clear the selection, while <paramref name="screen"/> is on
        /// a panel.
        /// </summary>
        /// <remarks>
        /// A video stretched over the whole stream leaves no empty place on the canvas to click, so a press on
        /// an empty part around it clears the selection too (the user's review, 2026-11-14). Caught on the
        /// panel's root, as the margins and the header around the preview are not the screen's (a handler on
        /// the screen alone missed them, 2026-11-15). Presses on the canvas and the layer list are theirs, and a
        /// control keeps the selection, so Record or a menu item does not drop it.
        /// </remarks>
        public void ClearSelectionOutside(VisualElement screen)
        {
            EventCallback<PointerDownEvent> clearOutside = evt =>
            {
                if (evt.button == 0 && Canvas.Selected != null && ClearsSelection(evt.target as VisualElement, Canvas, _layers))
                {
                    Canvas.Select(null);
                }
            };
            screen.RegisterCallback<AttachToPanelEvent>(evt => evt.destinationPanel.visualTree.RegisterCallback(clearOutside));
            screen.RegisterCallback<DetachFromPanelEvent>(evt => evt.originPanel.visualTree.UnregisterCallback(clearOutside));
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
    }
}
