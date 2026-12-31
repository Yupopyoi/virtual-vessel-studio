using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>The rules for registered parts and their form in the file (stream parts detailed design 3.6). Pure functions.</summary>
    public static class SavedPartRules
    {
        public const string IdPrefix = "saved-";

        private const double Shift = 0.03;

        public static string NewId(Guid guid)
        {
            return IdPrefix + guid.ToString("N");
        }

        /// <summary>Whether a name is one <see cref="NewId"/> gives: no other folder is ever read or deleted.</summary>
        public static bool IsId(string id)
        {
            return id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal) && Guid.TryParseExact(id.Substring(IdPrefix.Length), "N", out _);
        }

        public static SavedPartSettings ToSettings(SavedPart saved)
        {
            return new SavedPartSettings
            {
                AddedAtUtc = saved.AddedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                Part = StreamPartRules.With(new StreamPartsSettings(), saved.Part.WithId(StreamPartRules.IdPrefix + saved.Id.Substring(IdPrefix.Length))).Parts[0],
                Layout = saved.Layout.HasValue ? ScreenSettings.From(saved.Layout.Value) : null,
            };
        }

        /// <summary>The registration a file describes; null when this version cannot show it.</summary>
        public static SavedPart ToSaved(string id, SavedPartSettings settings)
        {
            StreamPart part = StreamPartRules.ToPart(settings?.Part);
            if (part == null || (part.Kind == StreamPartKind.Picture && part.Picture == null))
            {
                return null;
            }

            DateTimeOffset.TryParse(settings.AddedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset added);
            return new SavedPart(id, part.WithSaved(null), settings.Layout?.ToLayout(), added);
        }

        /// <summary>A placed part with the look of its registration, or of another placed part of it: its own id and picture file stay.</summary>
        public static StreamPart Linked(StreamPart look, StreamPart placed)
        {
            return look.WithId(placed.Id).WithSaved(placed.SavedId).WithPicture(placed.Picture);
        }

        /// <summary>The name, with a number after it when another registration has it, so that they can be told apart.</summary>
        public static string UniqueName(string name, IEnumerable<string> taken)
        {
            var names = new HashSet<string>(taken, StringComparer.Ordinal);
            string plain = name.Trim();
            string unique = StreamPartRules.CutName(plain, string.Empty);
            for (int number = 2; names.Contains(unique); number++)
            {
                unique = StreamPartRules.CutName(plain, " " + number.ToString(CultureInfo.InvariantCulture));
            }

            return unique;
        }

        /// <summary>
        /// Where a registered part goes: where it was, moved a little for each part whose corner is there already, toward
        /// the side with room and never further out than it was. Not locked and not hidden, or it would seem not to come.
        /// </summary>
        public static FrameLayout PlacedAgain(FrameLayout saved, IReadOnlyCollection<NormalizedRect> shown, int order)
        {
            NormalizedRect at = saved.Placement;
            for (int step = 1; step <= shown.Count && shown.Any(other => SameCorner(other, at)); step++)
            {
                at = new NormalizedRect(
                    Moved(saved.Placement.X, saved.Placement.Width, step),
                    Moved(saved.Placement.Y, saved.Placement.Height, step),
                    saved.Placement.Width,
                    saved.Placement.Height);
            }

            return new FrameLayout(at, saved.Crop, saved.FlipHorizontal, allowOutside: saved.AllowOutside, order: order);
        }

        private static double Moved(double start, double size, int step)
        {
            double shift = start + size + Shift <= 1 ? Shift : -Shift;
            return Math.Max(Math.Min(0, start), Math.Min(Math.Max(1 - size, start), start + (shift * step)));
        }

        private static bool SameCorner(NormalizedRect a, NormalizedRect b)
        {
            const double Near = 0.005;
            return Math.Abs(a.X - b.X) < Near && Math.Abs(a.Y - b.Y) < Near;
        }
    }
}
