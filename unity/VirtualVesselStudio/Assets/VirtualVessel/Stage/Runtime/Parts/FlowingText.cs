using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// A text on one line that moves from right to left and comes again (stream parts detailed design 3.5). It starts with
    /// its beginning in view, and a second copy follows, so that a long text leaves no empty moment.
    /// </summary>
    internal sealed class FlowingText : VisualElement
    {
        // Between the end of the text and its beginning, in heights of its letters.
        private const float Gap = 2f;

        // Room for a line of letters, in their heights.
        private const float LineHeight = 1.4f;

        private readonly Label[] _copies = new Label[2];
        private readonly float _gap;
        private double _offset;

        public FlowingText(PartElement design, string text, Func<PartFont, bool, FontAsset> fonts)
        {
            _gap = design.Size * Gap;
            style.overflow = Overflow.Hidden;
            style.flexGrow = 1;
            style.minHeight = design.Size * LineHeight;
            for (int i = 0; i < _copies.Length; i++)
            {
                Label copy = PartElements.Text(design, PartContent.OneLine(text), fonts);
                copy.pickingMode = PickingMode.Ignore;

                // Never wrapped, with the spaces the user put in: NoWrap would make several of them one.
                copy.style.whiteSpace = WhiteSpace.Pre;
                copy.style.unityTextAutoSize = new TextAutoSize(TextAutoSizeMode.None, design.Size, design.Size);
                copy.style.unityTextAlign = TextAnchor.MiddleLeft;
                copy.style.position = Position.Absolute;
                copy.style.left = 0;
                copy.style.top = 0;
                copy.style.bottom = 0;

                // Moved every frame without a new layout.
                copy.usageHints = UsageHints.DynamicTransform;
                Add(copy);
                _copies[i] = copy;
            }

            // Out of sight until the layout tells where it follows.
            _copies[1].style.visibility = Visibility.Hidden;
        }

        /// <summary>Moves the text on by <paramref name="pixels"/> of the design.</summary>
        public void Move(double pixels)
        {
            float text = _copies[0].layout.width;
            if (!(text > 0f))
            {
                // Not laid out yet.
                return;
            }

            double period = PartContent.FlowPeriod(text, layout.width, _gap);
            _offset = PartContent.FlowOffset(_offset, pixels, period);
            _copies[0].style.translate = new Translate((float)-_offset, 0);
            _copies[1].style.translate = new Translate((float)(period - _offset), 0);
            _copies[1].style.visibility = Visibility.Visible;
        }
    }
}
