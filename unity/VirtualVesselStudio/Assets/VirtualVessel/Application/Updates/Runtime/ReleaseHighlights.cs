using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.Application.Updates
{
    /// <summary>The main changes in a release's notes, which lead with a Japanese and then an English list (development workflow 21).</summary>
    public static class ReleaseHighlights
    {
        public const int MaxItems = 8;

        private const int MaxItemLength = 200;
        private const string JapaneseHeading = "の主な変更";
        private const string EnglishHeading = "What's new in";

        /// <summary>The bullets under the main changes' heading in the language, as plain text; empty when the notes have none. Pure.</summary>
        public static IReadOnlyList<string> Of(string notes, bool japanese)
        {
            string heading = japanese ? JapaneseHeading : EnglishHeading;
            return (notes ?? string.Empty).Replace("\r\n", "\n").Split('\n')
                .SkipWhile(line => !(line.StartsWith("#", StringComparison.Ordinal) && line.Contains(heading)))
                .Skip(1)
                .TakeWhile(line => !line.StartsWith("#", StringComparison.Ordinal) && !line.StartsWith("---", StringComparison.Ordinal) && !line.StartsWith(">", StringComparison.Ordinal))
                .Where(line => line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                .Select(line => Plain(line.Substring(2)))
                .Where(line => line.Length > 0)
                .Take(MaxItems)
                .ToArray();
        }

        private static string Plain(string markdown)
        {
            string text = markdown.Replace("**", string.Empty).Replace("`", string.Empty).Trim();
            return text.Length <= MaxItemLength ? text : text.Substring(0, MaxItemLength) + "…";
        }
    }
}
