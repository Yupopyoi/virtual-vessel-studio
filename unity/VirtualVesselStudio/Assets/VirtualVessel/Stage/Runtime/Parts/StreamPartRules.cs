using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>The rules for stream parts and their form in the file (stream parts detailed design 3.1, 4). Pure functions.</summary>
    public static class StreamPartRules
    {
        public const string IdPrefix = "part-";

        /// <summary>More than a stream screen holds; each part keeps a picture of its own.</summary>
        public const int MaxParts = 32;

        public const int MaxTextLength = 500;

        public const int MaxNameLength = 50;

        public const int MinFlowSpeed = 20;

        public const int MaxFlowSpeed = 400;

        /// <summary>About three characters of a built-in telop a second: slow enough to read.</summary>
        public const int DefaultFlowSpeed = 120;

        /// <summary>The folder in the project's folder that keeps the copies of the picture parts' files.</summary>
        public const string PictureFolder = "PartPictures";

        private const string PicturePrefix = "picture-";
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
                StreamPartKind.Picture => "picture",
                _ => "clock",
            };
        }

        /// <summary>A clock's time zone as it is saved and chosen.</summary>
        public static string ZoneId(PartClockZone zone)
        {
            return zone switch
            {
                PartClockZone.Japan => "jst",
                PartClockZone.Utc => "utc",
                _ => "pc",
            };
        }

        /// <summary>The time zone of an id; the PC's for none and for one this version does not know.</summary>
        public static PartClockZone ZoneOf(string id)
        {
            return id switch
            {
                "jst" => PartClockZone.Japan,
                "utc" => PartClockZone.Utc,
                _ => PartClockZone.Pc,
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
                "picture" => StreamPartKind.Picture,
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

            return Normalized(new StreamPart(saved.Id, kind.Value, saved.DesignId, saved.Name, saved.Text, saved.Weekday == "en" ? PartWeekday.English : PartWeekday.Japanese)
                .WithZone(ZoneOf(saved.TimeZone))
                .WithTextMode(saved.TextMode == "flow" ? PartTextMode.Flow : PartTextMode.Lines)
                .WithFlowSpeed(saved.FlowSpeed ?? DefaultFlowSpeed)
                .WithColors(new PartColors(saved.BackgroundColor, saved.BackgroundOpacity, saved.TextColor, saved.AccentColor))
                .WithPicture(saved.Picture)
                .WithSaved(SavedPartRules.IsId(saved.Saved) ? saved.Saved : null));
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
            entry.TimeZone = ZoneId(part.Zone);
            entry.TextMode = part.TextMode == PartTextMode.Flow ? "flow" : "lines";
            entry.FlowSpeed = part.FlowSpeed;
            entry.BackgroundColor = part.Colors.Background;
            entry.BackgroundOpacity = part.Colors.BackgroundOpacity;
            entry.TextColor = part.Colors.Text;
            entry.AccentColor = part.Colors.Accent;
            entry.Picture = part.Picture;
            entry.Saved = part.SavedId;
            return next;
        }

        public static StreamPartsSettings Without(StreamPartsSettings settings, string id)
        {
            StreamPartsSettings next = settings.Clone();
            next.Parts.RemoveAll(saved => saved.Id == id);
            return next;
        }

        /// <summary>
        /// The file's content with the parts of another scene, and those shown until now kept for theirs. A scene the file
        /// does not know yet has the same parts: it was just added as a copy.
        /// </summary>
        public static StreamPartsSettings InScene(StreamPartsSettings settings, string scene)
        {
            StreamPartsSettings next = settings.Clone();
            string before = settings.Scene ?? SceneRules.FirstId;
            if (before == scene)
            {
                return next;
            }

            next.Scenes ??= new List<ScenePartsSettings>();
            List<StreamPartSettings> parts = next.Scenes.Find(entry => entry.Id == scene)?.Parts ?? StreamPartsSettings.CloneParts(next.Parts);
            next.Scenes.RemoveAll(entry => entry.Id == scene || entry.Id == before);
            next.Scenes.Add(new ScenePartsSettings { Id = before, Parts = next.Parts });
            next.Scene = scene;
            next.Parts = parts;
            return next;
        }

        /// <summary>The file's content without what it keeps for a scene that is not shown.</summary>
        public static StreamPartsSettings WithoutScene(StreamPartsSettings settings, string scene)
        {
            StreamPartsSettings next = settings.Clone();
            next.Scenes?.RemoveAll(entry => entry.Id == scene);
            return next;
        }

        /// <summary>The file's content without the parts of a registration in any scene: one left would register it again.</summary>
        public static StreamPartsSettings WithoutSaved(StreamPartsSettings settings, string savedId)
        {
            StreamPartsSettings next = settings.Clone();
            next.Parts.RemoveAll(part => part.Saved == savedId);
            next.Scenes?.ForEach(entry => entry.Parts.RemoveAll(part => part.Saved == savedId));
            return next;
        }

        /// <summary>The part with its texts cut to the limits, and no picture that is not a copy's name.</summary>
        public static StreamPart Normalized(StreamPart part)
        {
            return part.WithName(Cut(part.Name.Trim(), MaxNameLength))
                .WithText(Cut(part.Text, MaxTextLength))
                .WithPicture(part.Kind == StreamPartKind.Picture && IsPictureCopy(part.Picture) ? part.Picture : null);
        }

        /// <summary>A new name for a picture's copy.</summary>
        public static string PictureCopyName(string sourcePath, Guid id)
        {
            return PicturePrefix + id.ToString("N") + Path.GetExtension(sourcePath).ToLowerInvariant();
        }

        /// <summary>
        /// Whether a name is one <see cref="PictureCopyName"/> gives: a hand-edited file must not point the app at other
        /// files, and nothing else in the folder is ever deleted.
        /// </summary>
        public static bool IsPictureCopy(string name)
        {
            return name != null
                && Path.GetFileName(name) == name
                && name.StartsWith(PicturePrefix, StringComparison.Ordinal)
                && BackdropRules.Accepts(BackdropKind.Image, name)
                && Guid.TryParseExact(Path.GetFileNameWithoutExtension(name).Substring(PicturePrefix.Length), "N", out _);
        }

        /// <summary>The copies no entry of any scene names, whatever the entry's kind.</summary>
        public static IReadOnlyList<string> OrphanPictures(StreamPartsSettings settings, IEnumerable<string> fileNames)
        {
            var kept = new HashSet<string>(PicturesOf(settings), StringComparer.OrdinalIgnoreCase);
            return fileNames.Where(name => IsPictureCopy(name) && !kept.Contains(name)).ToArray();
        }

        /// <summary>The pictures the entries of every scene name.</summary>
        public static IReadOnlyList<string> PicturesOf(StreamPartsSettings settings)
        {
            return settings.Parts
                .Concat((settings.Scenes ?? new List<ScenePartsSettings>()).SelectMany(scene => scene?.Parts ?? new List<StreamPartSettings>()))
                .Where(part => part?.Picture != null)
                .Select(part => part.Picture)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        /// <summary>
        /// Where a new part goes: the clock top left, the elapsed time top right, a telop at the bottom, a picture in the
        /// middle, at its own size on a 1920 wide stream but whole on the screen. <paramref name="sameKind"/> parts of its
        /// kind there already move it a little.
        /// </summary>
        public static FrameLayout DefaultLayout(StreamPartKind kind, (double Width, double Height) size, double streamAspect, int sameKind, int order)
        {
            double width = Math.Min(1, size.Width / PartDesign.StreamWidth);
            double height = HeightFor(width, size, streamAspect);
            if (height > 1)
            {
                width /= height;
                height = 1;
            }

            double shift = Cascade * sameKind;
            (double x, double y) = kind switch
            {
                StreamPartKind.Elapsed => (1 - width - DefaultMargin, DefaultMargin + shift),
                StreamPartKind.Telop => ((1 - width) / 2, 1 - height - DefaultMargin - shift),
                StreamPartKind.Picture => ((1 - width) / 2, ((1 - height) / 2) + shift),
                _ => (DefaultMargin, DefaultMargin + shift),
            };
            return new FrameLayout(new NormalizedRect(x, Math.Max(0, Math.Min(1 - height, y)), width, height), NormalizedRect.Full, order: order);
        }

        /// <summary>
        /// Whether a part of the kind takes any shape: a telop's text has more room in a wider box. The others show in their
        /// design's or picture's shape.
        /// </summary>
        public static bool TakesAnyShape(StreamPartKind kind)
        {
            return kind == StreamPartKind.Telop;
        }

        /// <summary>
        /// The placement after a part changes its design from one of <paramref name="oldSize"/>: the same corner, with texts
        /// as large as before, in the new shape, or as wide as before for a kind that takes any shape.
        /// </summary>
        public static FrameLayout Reshaped(FrameLayout layout, StreamPartKind kind, (double Width, double Height) oldSize, (double Width, double Height) size, double streamAspect)
        {
            NormalizedRect p = layout.Placement;
            if (TakesAnyShape(kind))
            {
                return layout.WithPlacement(new NormalizedRect(p.X, p.Y, p.Width, p.Height * size.Height / oldSize.Height));
            }

            double width = p.Width * size.Width / oldSize.Width;
            return layout.WithPlacement(new NormalizedRect(p.X, p.Y, width, HeightFor(width, size, streamAspect)));
        }

        /// <summary>
        /// The pixels to draw a design with, for its place on the stream: one of its units per pixel times the scale it is
        /// shown at, at most <paramref name="longest"/> on the long side. A kind that takes any shape is as large as its
        /// height says, and its width is room.
        /// </summary>
        public static (int Width, int Height, float Scale) PixelsFor(FrameLayout layout, PartDesign design, (int Width, int Height) stream, int longest)
        {
            if (TakesAnyShape(design.Kind))
            {
                double boxWidth = layout.Placement.Width * stream.Width;
                double boxHeight = layout.Placement.Height * stream.Height;
                double shrink = Math.Min(1, longest / Math.Max(boxWidth, boxHeight));
                return (Math.Max(1, (int)Math.Round(boxWidth * shrink)), Math.Max(1, (int)Math.Round(boxHeight * shrink)), (float)(boxHeight * shrink / design.Height));
            }

            double scale = layout.Placement.Width * stream.Width / design.Width;
            scale = Math.Min(scale, longest / Math.Max(design.Width, design.Height));
            int width = Math.Max(1, (int)Math.Round(design.Width * scale));
            int height = Math.Max(1, (int)Math.Round(design.Height * scale));
            return (width, height, (float)scale);
        }

        /// <summary>A size made smaller, in its shape, until its long side is at most <paramref name="longest"/>.</summary>
        public static (int Width, int Height) WithinLongest(int width, int height, int longest)
        {
            double scale = Math.Min(1, (double)longest / Math.Max(width, height));
            return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        }

        private static double HeightFor(double width, (double Width, double Height) size, double streamAspect)
        {
            return width * streamAspect * size.Height / size.Width;
        }

        /// <summary>A name cut so that it fits with <paramref name="suffix"/> after it.</summary>
        internal static string CutName(string name, string suffix)
        {
            return Cut(name, MaxNameLength - suffix.Length) + suffix;
        }

        // Not between the two halves of a character such as an emoji, which would leave a broken one.
        internal static string Cut(string text, int length)
        {
            if (text.Length <= length)
            {
                return text;
            }

            return text.Substring(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length);
        }
    }
}
