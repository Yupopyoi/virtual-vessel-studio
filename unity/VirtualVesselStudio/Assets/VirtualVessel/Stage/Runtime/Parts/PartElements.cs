using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// UI Toolkit elements from a design (stream parts detailed design 5). Every look comes from the design's data: the
    /// application's own styles and colors are not used.
    /// </summary>
    internal static class PartElements
    {
        // The smallest a fitted text gets, of its own size: below it is cut off rather than unreadable.
        private const float SmallestFit = 0.35f;

        /// <summary>The element, or null for one that does not show now.</summary>
        /// <param name="fonts">The font for a text, from its font and whether it is bold.</param>
        /// <param name="flow">Whether the texts of any length flow on one line instead of taking several.</param>
        public static VisualElement Build(PartElement design, PartValues values, bool live, bool flow, Func<PartFont, bool, FontAsset> fonts)
        {
            if (!PartContent.Shows(design.ShowWhen, live))
            {
                return null;
            }

            VisualElement element = design.Type switch
            {
                PartElementType.Text when flow && design.Fit => new FlowingText(design, PartContent.Fill(design.Content, values), fonts),
                PartElementType.Text => Text(design, PartContent.Fill(design.Content, values), fonts),
                PartElementType.Line => Line(design),
                _ => Box(design, values, live, flow, fonts),
            };
            element.pickingMode = PickingMode.Ignore;
            if (design.Grow)
            {
                element.style.flexGrow = 1;
                element.style.flexShrink = 1;
                element.style.flexBasis = 0;
                element.style.alignSelf = Align.Stretch;
            }
            else
            {
                element.style.flexShrink = 0;
            }

            return element;
        }

        /// <summary>Puts new values into the texts that <see cref="Build"/> made under <paramref name="root"/>.</summary>
        public static void SetTexts(VisualElement root, PartValues values)
        {
            root.Query<Label>().ForEach(label =>
            {
                string text = PartContent.Fill(((PartElement)label.userData).Content, values);
                label.text = label.parent is FlowingText ? PartContent.OneLine(text) : text;
            });
        }

        private static VisualElement Box(PartElement design, PartValues values, bool live, bool flow, Func<PartFont, bool, FontAsset> fonts)
        {
            var box = new VisualElement();
            IStyle style = box.style;
            style.flexDirection = design.Row ? FlexDirection.Row : FlexDirection.Column;
            style.justifyContent = design.Justify switch
            {
                PartAlign.Center => Justify.Center,
                PartAlign.End => Justify.FlexEnd,
                _ => Justify.FlexStart,
            };
            style.alignItems = design.Align switch
            {
                PartAlign.Center => Align.Center,
                PartAlign.End => Align.FlexEnd,
                _ => Align.FlexStart,
            };
            style.paddingLeft = style.paddingRight = design.PaddingX;
            style.paddingTop = style.paddingBottom = design.PaddingY;
            style.backgroundColor = (Color)design.Background;
            style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = design.BorderWidth;
            style.borderLeftColor = style.borderRightColor = style.borderTopColor = style.borderBottomColor = (Color)design.BorderColor;
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = design.Radius;
            foreach (PartElement child in design.Children)
            {
                VisualElement built = Build(child, values, live, flow, fonts);
                if (built == null)
                {
                    continue;
                }

                if (child.Type == PartElementType.Line && child.Length <= 0)
                {
                    // As long as the box: across it by stretching, along it by growing.
                    built.style.alignSelf = Align.Stretch;
                    built.style.flexGrow = child.Row == design.Row ? 1 : 0;
                }

                if (box.childCount > 0)
                {
                    if (design.Row)
                    {
                        built.style.marginLeft = design.Gap;
                    }
                    else
                    {
                        built.style.marginTop = design.Gap;
                    }
                }

                box.Add(built);
            }

            return box;
        }

        internal static Label Text(PartElement design, string text, Func<PartFont, bool, FontAsset> fonts)
        {
            // The text may be the user's: no markup, no escapes.
            var label = new Label { enableRichText = false, parseEscapeSequences = false, text = text, userData = design };
            IStyle style = label.style;
            style.unityFontDefinition = FontDefinition.FromSDFFont(fonts(design.Font, design.Bold));

            // The bold sans is a font of its own; only the monospace one is thickened.
            style.unityFontStyleAndWeight = design.Bold && design.Font == PartFont.Mono ? FontStyle.Bold : FontStyle.Normal;
            style.fontSize = design.Size;
            style.color = (Color)design.Color;
            style.marginLeft = style.marginRight = style.marginTop = style.marginBottom = 0;
            style.paddingLeft = style.paddingRight = style.paddingTop = style.paddingBottom = 0;
            style.whiteSpace = design.Fit ? WhiteSpace.Normal : WhiteSpace.NoWrap;
            style.unityTextAlign = design.TextAlign switch
            {
                PartAlign.Center => TextAnchor.MiddleCenter,
                PartAlign.End => TextAnchor.MiddleRight,
                _ => TextAnchor.MiddleLeft,
            };
            if (design.Fit)
            {
                style.overflow = Overflow.Hidden;
                style.unityTextAutoSize = new TextAutoSize(TextAutoSizeMode.BestFit, design.Size * SmallestFit, design.Size);
            }

            return label;
        }

        private static VisualElement Line(PartElement design)
        {
            var line = new VisualElement();
            line.style.backgroundColor = (Color)design.Color;
            if (design.Row)
            {
                line.style.height = design.Thickness;
                line.style.width = design.Length > 0 ? new StyleLength(design.Length) : new StyleLength(StyleKeyword.Auto);
            }
            else
            {
                line.style.width = design.Thickness;
                line.style.height = design.Length > 0 ? new StyleLength(design.Length) : new StyleLength(StyleKeyword.Auto);
            }

            return line;
        }
    }
}
