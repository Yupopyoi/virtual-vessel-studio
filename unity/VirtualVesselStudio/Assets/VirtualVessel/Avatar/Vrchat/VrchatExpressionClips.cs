using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>One face shape an expression clip sets: the object's path under the avatar, the shape, and its value (0 to 100).</summary>
    public readonly struct ClipShape
    {
        public ClipShape(string path, string shape, float value)
        {
            Path = path;
            Shape = shape;
            Value = value;
        }

        public string Path { get; }

        public string Shape { get; }

        public float Value { get; }
    }

    /// <summary>An expression clip of the package: its name and the face shapes it sets at time 0.</summary>
    public sealed class ExpressionClip
    {
        public ExpressionClip(string name, IReadOnlyList<ClipShape> shapes)
        {
            Name = name;
            Shapes = shapes;
        }

        public string Name { get; }

        public IReadOnlyList<ClipShape> Shapes { get; }
    }

    /// <summary>
    /// The package's expression clips (VRChat avatar import detailed design 6.8): animation clips that set
    /// face shapes. The values at time 0 make one expression. Which standard expression a clip shows is
    /// guessed from its name; the user's own choice comes with the setup screen.
    /// </summary>
    public static class VrchatExpressionClips
    {
        // SkinnedMeshRenderer's class ID in animation bindings.
        private const long SkinnedMeshRendererClass = 137;

        private const string BlendShapePrefix = "blendShape.";

        // Words in clip names, by expression, best first. Lowercase; Japanese as written by authors.
        private static readonly (AvatarExpression Expression, string[] Words)[] s_words =
        {
            (AvatarExpression.Happy, new[] { "smile", "happy", "joy", "laugh", "笑", "にこ", "ニコ", "スマイル" }),
            (AvatarExpression.Angry, new[] { "angry", "anger", "怒", "upset", "offended" }),
            (AvatarExpression.Sad, new[] { "sad", "sorrow", "cry", "悲", "泣" }),
            (AvatarExpression.Surprised, new[] { "surprise", "omg", "shock", "驚", "びっくり", "ビックリ" }),
            (AvatarExpression.Relaxed, new[] { "relax", "calm", "なご", "穏" }),
        };

        // Clips that turn an expression off ("smile_off") are not expressions.
        private static readonly string[] s_offWords = { "_off", " off", "-off", "off_" };

        /// <summary>
        /// The standard expression a clip named <paramref name="name"/> shows, with the rank of the word
        /// that matched (lower is better), or null. Pure.
        /// </summary>
        public static (AvatarExpression Expression, int Rank)? Guess(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string lower = name.ToLowerInvariant();
            if (s_offWords.Any(w => lower.Contains(w)) || lower.EndsWith("off", StringComparison.Ordinal))
            {
                return null;
            }

            foreach ((AvatarExpression expression, string[] words) in s_words)
            {
                for (int rank = 0; rank < words.Length; rank++)
                {
                    if (lower.Contains(words[rank]))
                    {
                        return (expression, rank);
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// The clips that may show each standard expression, best first: by the rank of the matched word,
        /// then the shorter name, then the name. Pure.
        /// </summary>
        public static IReadOnlyDictionary<AvatarExpression, IReadOnlyList<string>> Candidates(IEnumerable<string> names)
        {
            var found = new Dictionary<AvatarExpression, List<(string Name, int Rank)>>();
            foreach (string name in names)
            {
                if (Guess(name) is (AvatarExpression expression, int rank))
                {
                    if (!found.TryGetValue(expression, out List<(string, int)> list))
                    {
                        list = new List<(string, int)>();
                        found.Add(expression, list);
                    }

                    list.Add((name, rank));
                }
            }

            return found.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value
                    .OrderBy(c => c.Rank)
                    .ThenBy(c => c.Name.Length)
                    .ThenBy(c => c.Name, StringComparer.Ordinal)
                    .Select(c => c.Name)
                    .ToList());
        }

        /// <summary>
        /// The face shapes a clip sets at time 0, from its text; empty when it sets none. Curves other than
        /// a SkinnedMeshRenderer's blend shapes are left out. Pure.
        /// </summary>
        public static IReadOnlyList<ClipShape> ReadShapes(string clipText, UnityYamlLimits limits)
        {
            var shapes = new List<ClipShape>();
            foreach (UnityYamlDocument document in UnityYaml.Parse(clipText, limits))
            {
                IReadOnlyList<YamlNode> curves = document.Body?["m_FloatCurves"]?.Items;
                if (curves == null)
                {
                    continue;
                }

                foreach (YamlNode curve in curves)
                {
                    string attribute = curve["attribute"]?.AsString();
                    if (attribute == null || !attribute.StartsWith(BlendShapePrefix, StringComparison.Ordinal)
                        || !(curve["classID"] != null && curve["classID"].TryGetLong(out long classId) && classId == SkinnedMeshRendererClass))
                    {
                        continue;
                    }

                    if (FirstValue(curve["curve"]?["m_Curve"]?.Items) is float value)
                    {
                        shapes.Add(new ClipShape(curve["path"]?.AsString() ?? string.Empty, attribute.Substring(BlendShapePrefix.Length), value));
                    }
                }
            }

            return shapes;
        }

        /// <summary>The value of the earliest key, or null for a curve without keys.</summary>
        private static float? FirstValue(IReadOnlyList<YamlNode> keys)
        {
            float? value = null;
            float earliest = float.MaxValue;
            foreach (YamlNode key in keys ?? Array.Empty<YamlNode>())
            {
                if (key["time"] != null && key["time"].TryGetFloat(out float time) && time < earliest
                    && key["value"] != null && key["value"].TryGetFloat(out float v))
                {
                    earliest = time;
                    value = v;
                }
            }

            return value;
        }

        /// <summary>
        /// Reads the clips whose names guess a standard expression, best first per expression, from
        /// <paramref name="assets"/>. Clips that cannot be read are left out.
        /// </summary>
        public static IReadOnlyDictionary<AvatarExpression, IReadOnlyList<ExpressionClip>> Read(
            IReadOnlyDictionary<string, UnityAsset> assets, UnityYamlLimits limits, long maxTextBytes)
        {
            var byName = new Dictionary<string, UnityAsset>(StringComparer.Ordinal);
            foreach (UnityAsset asset in assets.Values.OrderBy(a => a.PathName, StringComparer.Ordinal))
            {
                if (asset.Extension == ".anim" && asset.BodyFile != null && asset.BodyLength <= maxTextBytes)
                {
                    // Two clips of one name: the first by path is kept, so loading gives the same result each time.
                    string name = System.IO.Path.GetFileNameWithoutExtension(asset.PathName);
                    if (!byName.ContainsKey(name))
                    {
                        byName.Add(name, asset);
                    }
                }
            }

            var result = new Dictionary<AvatarExpression, IReadOnlyList<ExpressionClip>>();
            foreach (KeyValuePair<AvatarExpression, IReadOnlyList<string>> candidates in Candidates(byName.Keys))
            {
                var clips = new List<ExpressionClip>();
                foreach (string name in candidates.Value)
                {
                    try
                    {
                        IReadOnlyList<ClipShape> shapes = ReadShapes(UnityPackageReader.ReadText(byName[name], maxTextBytes), limits);
                        if (shapes.Count > 0)
                        {
                            clips.Add(new ExpressionClip(name, shapes));
                        }
                    }
                    catch (UnityYamlException)
                    {
                        // A clip that is not readable Unity text is not a candidate; the others still are.
                    }
                }

                result[candidates.Key] = clips;
            }

            return result;
        }
    }
}
