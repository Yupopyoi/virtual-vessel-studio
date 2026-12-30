using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>The rules for stream parts and their form in the file (stream parts detailed design 3.1, 4). Pure functions.</summary>
    public static class StreamPartRules
    {
        public const string IdPrefix = "part-";

        /// <summary>More than a stream screen holds; each part keeps a picture of its own.</summary>
        public const int MaxParts = 16;

        public const int MaxTextLength = 500;

        public const int MaxNameLength = 50;

        private const double DefaultMargin = 0.02;
        private const double Cascade = 0.03;

        public static string NewId(Guid guid)
        {
            return IdPrefix + guid.ToString("N");
        }

        public static string KindId(StreamPartKind kind)
        {
            return kind switch
            {
                StreamPartKind.Elapsed => "elapsed",
                StreamPartKind.Telop => "telop",
                _ => "clock",
            };
        }

        /// <summary>The kind of an id; null for one this version does not know.</summary>
        public static StreamPartKind? KindOf(string id)
        {
            return id switch
            {
                "clock" => StreamPartKind.Clock,
                "elapsed" => StreamPartKind.Elapsed,
                "telop" => StreamPartKind.Telop,
                _ => (StreamPartKind?)null,
            };
        }

        /// <summary>The part of an entry in the file; null when this version cannot show it.</summary>
        public static StreamPart ToPart(StreamPartSettings saved)
        {
            StreamPartKind? kind = KindOf(saved?.Kind);
            if (kind == null || string.IsNullOrEmpty(saved.Id) || !saved.Id.StartsWith(IdPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            return Normalized(new StreamPart(saved.Id, kind.Value, saved.DesignId, saved.Name, saved.Text, saved.Weekday == "en" ? PartWeekday.English : PartWeekday.Japanese));
        }

        /// <summary>The parts of the file this version can show, in order; of entries with the same id, the first.</summary>
        public static IReadOnlyList<StreamPart> ToParts(StreamPartsSettings settings)
        {
            var ids = new HashSet<string>();
            return (settings?.Parts ?? new List<StreamPartSettings>())
                .Select(ToPart)
                .Where(part => part != null && ids.Add(part.Id))
                .Take(MaxParts)
                .ToArray();
        }

        /// <summary>A copy of the file's content with <paramref name="part"/> changed or added; everything else stays as it was.</summary>
        public static StreamPartsSettings With(StreamPartsSettings settings, StreamPart part)
        {
            StreamPartsSettings next = settings.Clone();
            StreamPartSettings entry = next.Parts.Find(saved => saved.Id == part.Id);
            if (entry == null)
            {
                entry = new StreamPartSettings { Id = part.Id };
                next.Parts.Add(entry);
            }

            entry.Kind = KindId(part.Kind);
            entry.Name = part.Name;
            entry.DesignId = part.DesignId;
            entry.Text = part.Text;
            entry.Weekday = part.Weekday == PartWeekday.English ? "en" : "ja";
            return next;
        }

        public static StreamPartsSettings Without(StreamPartsSettings settings, string id)
        {
            StreamPartsSettings next = settings.Clone();
            next.Parts.RemoveAll(saved => saved.Id == id);
            return next;
        }

        /// <summary>The part with its texts cut to the limits.</summary>
        public static StreamPart Normalized(StreamPart part)
        {
            return part.WithName(Cut(part.Name.Trim(), MaxNameLength)).WithText(Cut(part.Text, MaxTextLength));
        }

        /// <summary>
        /// Where a new part goes: the clock top left, the elapsed time top right, a telop at the bottom, at the design's
        /// own size on a 1920 wide stream. <paramref name="sameKind"/> parts of its kind there already move it a little.
        /// </summary>
        public static FrameLayout DefaultLayout(StreamPartKind kind, PartDesign design, double streamAspect, int sameKind, int order)
        {
            double width = Math.Min(1, design.Width / PartDesign.StreamWidth);
            double height = Math.Min(1, HeightFor(width, design, streamAspect));
            double shift = Cascade * sameKind;
            (double x, double y) = kind switch
            {
                StreamPartKind.Elapsed => (1 - width - DefaultMargin, DefaultMargin + shift),
                StreamPartKind.Telop => ((1 - width) / 2, 1 - height - DefaultMargin - shift),
                _ => (DefaultMargin, DefaultMargin + shift),
            };
            return new FrameLayout(new NormalizedRect(x, Math.Max(0, Math.Min(1 - height, y)), width, height), NormalizedRect.Full, order: order);
        }

        /// <summary>The placement after a part changes its design: the same corner and width, the height of the new shape.</summary>
        public static FrameLayout Reshaped(FrameLayout layout, PartDesign design, double streamAspect)
        {
            NormalizedRect p = layout.Placement;
            return new FrameLayout(new NormalizedRect(p.X, p.Y, p.Width, HeightFor(p.Width, design, streamAspect)), layout.Crop, layout.FlipHorizontal, layout.Locked, layout.AllowOutside, layout.Order, layout.Hidden);
        }

        /// <summary>
        /// The pixels to draw a design with, for its place on the stream: one of its units per pixel times the scale it is
        /// shown at, at most <paramref name="longest"/> on the long side.
        /// </summary>
        public static (int Width, int Height, float Scale) PixelsFor(FrameLayout layout, PartDesign design, int streamWidth, int longest)
        {
            double scale = layout.Placement.Width * streamWidth / design.Width;
            scale = Math.Min(scale, longest / Math.Max(design.Width, design.Height));
            int width = Math.Max(1, (int)Math.Round(design.Width * scale));
            int height = Math.Max(1, (int)Math.Round(design.Height * scale));
            return (width, height, (float)scale);
        }

        private static double HeightFor(double width, PartDesign design, double streamAspect)
        {
            return width * streamAspect * design.Height / design.Width;
        }

        // Not between the two halves of a character such as an emoji, which would leave a broken one.
        private static string Cut(string text, int length)
        {
            if (text.Length <= length)
            {
                return text;
            }

            return text.Substring(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length);
        }
    }
}
