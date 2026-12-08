using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Groups a model's swaying chains into parts the user tunes one by one (avatar detailed design 6.3): the
    /// name of a chain's first bone without its numbers and its side, so <c>髪1_L</c> and <c>髪2_R</c> are both
    /// <c>髪</c>. The same for every format, and the names are those the model's author gave.
    /// </summary>
    public static class SwayParts
    {
        private static readonly Regex s_digits = new Regex("[0-9０-９]+", RegexOptions.CultureInvariant);
        private static readonly Regex s_separators = new Regex(@"[_.\-\s＿・]+", RegexOptions.CultureInvariant);

        // A side written as a word of its own.
        private static readonly HashSet<string> s_sides = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "l", "r", "left", "right", "左", "右",
        };

        // A side written into a word: 左耳, 耳右, LeftEar, EarLeft, EarL.
        private static readonly Regex s_sideAffixes = new Regex(
            @"^[左右]|[左右]$|^(Left|Right)(?=\p{Lu})|(?<=\p{Ll})(Left|Right|L|R)$",
            RegexOptions.CultureInvariant);

        /// <summary>The part a chain starting at <paramref name="boneName"/> belongs to. Pure.</summary>
        public static string KeyOf(string boneName)
        {
            string name = boneName?.Trim() ?? string.Empty;
            var words = new List<string>();
            foreach (string word in s_separators.Split(s_digits.Replace(name, " ")))
            {
                if (word.Length == 0 || s_sides.Contains(word))
                {
                    continue;
                }

                string kept = s_sideAffixes.Replace(word, string.Empty);
                if (kept.Length > 0)
                {
                    words.Add(kept);
                }
            }

            return words.Count > 0 ? string.Join("_", words) : name;
        }

        /// <summary>The parts of chains starting at <paramref name="boneNames"/>, each once, in their order. Pure.</summary>
        public static IReadOnlyList<string> Of(IEnumerable<string> boneNames)
        {
            var parts = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string boneName in boneNames ?? Array.Empty<string>())
            {
                string part = KeyOf(boneName);
                if (seen.Add(part))
                {
                    parts.Add(part);
                }
            }

            return parts;
        }
    }
}
