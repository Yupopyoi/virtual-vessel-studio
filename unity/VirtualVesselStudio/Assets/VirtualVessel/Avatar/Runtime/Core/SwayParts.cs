using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Groups a model's swaying chains into parts the user tunes one by one (avatar detailed design 6.3): the
    /// name of a chain's first bone without its numbers and its side, so <c>髪1_L</c> and <c>髪2_R</c> are both
    /// <c>髪</c>. The same for every format, and the names are those the model's author gave, but for the
    /// breasts, which go into <see cref="Other"/>.
    /// </summary>
    public static class SwayParts
    {
        /// <summary>
        /// The part the breasts' chains go into, shown as "Other" and listed last. How the breasts sway is a
        /// sensitive matter, so the screen never names them: their tuning is there for those who look for it
        /// (the user's decision, 2026-12-23). No bone name gives this key, as a name with a word in it never
        /// keeps its leading separator.
        /// </summary>
        public const string Other = "_other";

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

        // The breasts by the names their authors give them: VRoid's J_Sec_L_Bust1, MMD's 左胸 and leftbreast,
        // Breast_L, Oppai_R.
        private static readonly Regex s_breasts = new Regex(
            "bust|breast|oppai|boob|mune|胸|乳|おっぱい|ムネ",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // Something worn on the chest and named after it, which sways as clothes do: an MMD model's
        // leftbreastリボン, 胸リボン, a 胸元 frill.
        private static readonly Regex s_worn = new Regex(
            "ribbon|リボン|tie|タイ|bow|button|ボタン|strap|ストラップ|belt|ベルト|frill|フリル|lace|レース|necklace|ネックレス|pendant|ペンダント|brooch|ブローチ|cloth|服|coat|コート|pocket|ポケット|badge|chain|チェーン|元",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>The part a chain starting at <paramref name="boneName"/> belongs to. Pure.</summary>
        public static string KeyOf(string boneName)
        {
            string name = NameOf(boneName);
            return IsBreast(name) ? Other : name;
        }

        /// <summary>
        /// The parts of chains starting at <paramref name="boneNames"/>, each once, in their order, but
        /// <see cref="Other"/> last. Pure.
        /// </summary>
        public static IReadOnlyList<string> Of(IEnumerable<string> boneNames)
        {
            var parts = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool other = false;
            foreach (string boneName in boneNames ?? Array.Empty<string>())
            {
                string part = KeyOf(boneName);
                if (part == Other)
                {
                    other = true;
                }
                else if (seen.Add(part))
                {
                    parts.Add(part);
                }
            }

            if (other)
            {
                parts.Add(Other);
            }

            return parts;
        }

        // The bone's name without its numbers and its side.
        private static string NameOf(string boneName)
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

        private static bool IsBreast(string name)
        {
            return s_breasts.IsMatch(name) && !s_worn.IsMatch(name);
        }
    }
}
