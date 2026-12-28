using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>One mesh's BlendShapes, by the mesh's path under the model's root.</summary>
    public readonly struct MeshShapes
    {
        public MeshShapes(IReadOnlyList<string> path, IReadOnlyList<string> shapes)
        {
            Path = path;
            Shapes = shapes;
        }

        public IReadOnlyList<string> Path { get; }

        public IReadOnlyList<string> Shapes { get; }
    }

    /// <summary>What the names of a model's BlendShapes say moves its mouth and closes its eyes.</summary>
    public sealed class FaceGuess
    {
        public FaceGuess(IReadOnlyList<string> mouthPath, IReadOnlyDictionary<AvatarExpression, string> mouthShapes, IReadOnlyList<(IReadOnlyList<string> Path, int Shape)> blinks)
        {
            MouthPath = mouthPath;
            MouthShapes = mouthShapes;
            Blinks = blinks;
        }

        /// <summary>The path of the mesh whose shapes say the vowels, or null.</summary>
        public IReadOnlyList<string> MouthPath { get; }

        /// <summary>The vowels (Aa, Ih, Ou, Ee, Oh) by the full names of their shapes on that mesh.</summary>
        public IReadOnlyDictionary<AvatarExpression, string> MouthShapes { get; }

        /// <summary>
        /// Every mesh with the shape that closes both eyes, and its index there: eyes and eyelashes are often
        /// meshes of their own that close together.
        /// </summary>
        public IReadOnlyList<(IReadOnlyList<string> Path, int Shape)> Blinks { get; }
    }

    /// <summary>
    /// Guesses the mouth and the blink of a model that comes without avatar settings from the names of its
    /// BlendShapes (VRChat avatar import detailed design 6.8; user's decision, 2026-12-20). Names are compared
    /// after the last dot, which FBX exporters put the shape group before ("blendShape1.MTH_A"), without case, and
    /// without the prefixes tools and makers put before a vowel ("vrc.v_aa", "MTH_A", "mouth_a"). Pure.
    /// </summary>
    public static class FaceShapeGuess
    {
        private static readonly string[] s_vowelPrefixes = { "vrc.", "v_", "mth_", "mouth_", "mouth.", "mouth", "mth", "m_", "口_", "口" };

        private static readonly (AvatarExpression Expression, string[] Names)[] s_vowels =
        {
            (AvatarExpression.Aa, new[] { "a", "aa", "あ", "ア" }),
            (AvatarExpression.Ih, new[] { "i", "ih", "い", "イ" }),
            (AvatarExpression.Ou, new[] { "u", "ou", "う", "ウ" }),
            (AvatarExpression.Ee, new[] { "e", "ee", "え", "エ" }),
            (AvatarExpression.Oh, new[] { "o", "oh", "お", "オ" }),
        };

        // A shape for one eye, or half closed, is not a blink.
        private static readonly string[] s_oneSideWords = { "left", "right", "wink", "half", "ウィンク", "ウインク", "半" };

        public static FaceGuess Guess(IReadOnlyList<MeshShapes> meshes)
        {
            IReadOnlyList<string> mouthPath = null;
            var mouthShapes = new Dictionary<AvatarExpression, string>();
            foreach (MeshShapes mesh in meshes ?? Array.Empty<MeshShapes>())
            {
                Dictionary<AvatarExpression, string> vowels = Vowels(mesh.Shapes);
                if (vowels.Count >= 2 && vowels.Count > mouthShapes.Count)
                {
                    mouthPath = mesh.Path;
                    mouthShapes = vowels;
                }
            }

            return new FaceGuess(mouthPath, mouthShapes, Blinks(meshes ?? Array.Empty<MeshShapes>()));
        }

        /// <summary>The vowel a shape's name says, or null. Pure.</summary>
        public static AvatarExpression? VowelOf(string shapeName)
        {
            string name = Plain(shapeName);
            bool stripped = true;
            while (stripped)
            {
                stripped = false;
                foreach (string prefix in s_vowelPrefixes)
                {
                    if (name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length)
                    {
                        name = name.Substring(prefix.Length);
                        stripped = true;
                        break;
                    }
                }
            }

            foreach ((AvatarExpression expression, string[] names) in s_vowels)
            {
                if (names.Contains(name))
                {
                    return expression;
                }
            }

            return null;
        }

        /// <summary>
        /// How surely a shape's name says it closes both eyes: 2 for "blink", "まばたき", and the like, 1 for an
        /// eye shape named closed ("eye_close", Unity-chan's "EYE_DEF_C"), 0 for none. Pure.
        /// </summary>
        public static int BlinkRank(string shapeName)
        {
            string name = Plain(shapeName);
            if (s_oneSideWords.Any(w => name.Contains(w)) || name.EndsWith("_l", StringComparison.Ordinal) || name.EndsWith("_r", StringComparison.Ordinal))
            {
                return 0;
            }

            if (name.Contains("blink") || name.Contains("まばたき") || name.Contains("目閉じ") || name.Contains("目を閉じる"))
            {
                return 2;
            }

            bool eye = name.Contains("eye") || name.Contains("目");
            return eye && (name.Contains("close") || name.EndsWith("_c", StringComparison.Ordinal)) ? 1 : 0;
        }

        private static Dictionary<AvatarExpression, string> Vowels(IReadOnlyList<string> shapes)
        {
            var result = new Dictionary<AvatarExpression, string>();
            foreach (string shape in shapes ?? Array.Empty<string>())
            {
                AvatarExpression? vowel = VowelOf(shape);
                if (vowel.HasValue && !result.ContainsKey(vowel.Value))
                {
                    result.Add(vowel.Value, shape);
                }
            }

            return result;
        }

        private static List<(IReadOnlyList<string> Path, int Shape)> Blinks(IReadOnlyList<MeshShapes> meshes)
        {
            // The best name on any mesh; then that name on every mesh, eyelashes included.
            string best = null;
            int bestRank = 0;
            foreach (MeshShapes mesh in meshes)
            {
                foreach (string shape in mesh.Shapes ?? Array.Empty<string>())
                {
                    int rank = BlinkRank(shape);
                    if (rank > bestRank)
                    {
                        best = Plain(shape);
                        bestRank = rank;
                    }
                }
            }

            var result = new List<(IReadOnlyList<string> Path, int Shape)>();
            if (best == null)
            {
                return result;
            }

            foreach (MeshShapes mesh in meshes)
            {
                IReadOnlyList<string> shapes = mesh.Shapes ?? Array.Empty<string>();
                for (int i = 0; i < shapes.Count; i++)
                {
                    if (Plain(shapes[i]) == best)
                    {
                        result.Add((mesh.Path, i));
                        break;
                    }
                }
            }

            return result;
        }

        private static string Plain(string shapeName)
        {
            string name = (shapeName ?? string.Empty).Trim();
            int dot = name.LastIndexOf('.');

            // "vrc.v_aa" keeps its prefix, which is stripped as one; other groups end at the last dot.
            if (dot >= 0 && !name.StartsWith("vrc.", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(dot + 1);
            }

            return name.ToLowerInvariant();
        }
    }
}
