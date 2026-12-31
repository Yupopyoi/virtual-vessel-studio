using System;
using System.Linq;
using UnityEngine;

namespace VirtualVessel.Stage
{
    /// <summary>A design with the user's colors (stream parts detailed design 3.4). Pure functions.</summary>
    public static class PartRecoloring
    {
        // Black and white have the same contrast (WCAG 2) on this relative luminance.
        private const double EvenLuminance = 0.179;

        /// <summary><paramref name="design"/> itself when no color is set.</summary>
        public static PartDesign Apply(PartDesign design, PartColors colors)
        {
            return colors.Equals(PartColors.None) ? design : new PartDesign(design.Id, design.Kind, design.Width, design.Height, Apply(design.Root, colors));
        }

        /// <summary>The colors a design has where the user sets none, from the first element of each role.</summary>
        public static PartColors ColorsOf(PartDesign design)
        {
            Color32? background = Find(design.Root, PartColorRole.Background);
            return new PartColors(
                Code(background),
                background is Color32 color ? (int)Math.Round(color.a / 255.0 * PartColors.MaxOpacity) : (int?)null,
                Code(Find(design.Root, PartColorRole.Text)),
                Code(Find(design.Root, PartColorRole.Accent)));
        }

        /// <summary>Black or white, whichever has more contrast on <paramref name="background"/>.</summary>
        public static Color32 ReadableOn(Color background)
        {
            Color linear = background.linear;
            double luminance = (0.2126 * linear.r) + (0.7152 * linear.g) + (0.0722 * linear.b);
            return luminance > EvenLuminance ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
        }

        private static PartElement Apply(PartElement element, PartColors colors)
        {
            PartElement changed = element.Clone();
            Color32 color = Recolored(OwnColor(element), element.ColorRole, colors);
            if (element.Type == PartElementType.Box)
            {
                changed.Background = color;
            }
            else
            {
                changed.Color = color;
            }

            changed.Children = element.Children.Select(child => Apply(child, colors)).ToArray();
            return changed;
        }

        private static Color32 Recolored(Color32 own, PartColorRole role, PartColors colors)
        {
            switch (role)
            {
                case PartColorRole.Background:
                    byte opacity = colors.BackgroundOpacity is int percent ? (byte)Math.Round(percent * 255.0 / PartColors.MaxOpacity) : own.a;
                    return WithCode(new Color32(own.r, own.g, own.b, opacity), colors.Background);
                case PartColorRole.Text:
                    return WithCode(own, colors.Text);
                case PartColorRole.Accent:
                    return WithCode(own, colors.Accent);
                case PartColorRole.OnAccent when StageLightColors.TryParse(colors.Accent, out Color accent):
                    return ReadableOn(accent);
                default:
                    return own;
            }
        }

        // The opacity stays: a thin line of the design stays thin in any color.
        private static Color32 WithCode(Color32 own, string code)
        {
            if (!StageLightColors.TryParse(code, out Color color))
            {
                return own;
            }

            Color32 changed = color;
            changed.a = own.a;
            return changed;
        }

        private static Color32 OwnColor(PartElement element)
        {
            return element.Type == PartElementType.Box ? element.Background : element.Color;
        }

        private static Color32? Find(PartElement element, PartColorRole role)
        {
            return element.ColorRole == role ? OwnColor(element) : element.Children.Select(child => Find(child, role)).FirstOrDefault(found => found.HasValue);
        }

        private static string Code(Color32? color)
        {
            return color is Color32 value ? StageLightColors.ToCode(value) : null;
        }
    }
}
