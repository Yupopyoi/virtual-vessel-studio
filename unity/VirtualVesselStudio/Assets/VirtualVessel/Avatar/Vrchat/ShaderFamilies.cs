using System;
using System.Collections.Generic;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>The shader family of a material, which decides how its look is carried over (detailed design 6.7).</summary>
    public enum ShaderFamily
    {
        Unknown,
        LilToon,
        MToon,
        VrchatStandard,
        UnityStandard,
        Poiyomi,

        /// <summary>
        /// Unity-chan Toon Shader (UTS2) and its successor Unity Toon Shader, distributed apart from the models
        /// that use them, such as Unity-chan's.
        /// </summary>
        UnityChanToon,
    }

    /// <summary>
    /// Tells a material's shader family ([3] of VRChat avatar import detailed design 6.7). The shader
    /// reference decides first: materials keep properties of shaders they used before (a checked Quest
    /// material used VRChat's Toon Lit but still had lilToon values). Property names decide only when the
    /// shader is not known. Pure.
    /// </summary>
    public static class ShaderFamilies
    {
        // VRChat SDK mobile shaders, read from checked avatars: Toon Lit and Standard Lite.
        private static readonly HashSet<string> s_vrchatStandardGuids = new HashSet<string>
        {
            "affc81f3d164d734d8f13053effb1c5c",
            "0b7113dea2069fc4e8943843eff19f70",
        };

        // Unity's built-in shaders all live in this pseudo asset; fileID 46 is Standard.
        private const string BuiltinGuid = "0000000000000000f000000000000000";

        /// <summary>
        /// The family of the material <paramref name="material"/>. <paramref name="shaderName"/> is the
        /// declared name of the shader when the shader asset is in the package (for example a locked
        /// Poiyomi copy), otherwise null.
        /// </summary>
        public static ShaderFamily Classify(UnityYamlDocument material, string shaderName)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }

            UnityObjectRef shader = default;
            material.Body["m_Shader"]?.TryGetObjectRef(out shader);
            if (shader.Guid != null && s_vrchatStandardGuids.Contains(shader.Guid))
            {
                return ShaderFamily.VrchatStandard;
            }

            if (shader.Guid == BuiltinGuid)
            {
                return ShaderFamily.UnityStandard;
            }

            if (shaderName != null)
            {
                string lower = shaderName.ToLowerInvariant();
                if (lower.Contains("poiyomi"))
                {
                    return ShaderFamily.Poiyomi;
                }

                if (lower.Contains("liltoon"))
                {
                    return ShaderFamily.LilToon;
                }

                if (lower.Contains("mtoon"))
                {
                    return ShaderFamily.MToon;
                }
            }

            if (HasFloat(material, "_lilToonVersion"))
            {
                return ShaderFamily.LilToon;
            }

            if (HasFloat(material, "_MToonVersion"))
            {
                return ShaderFamily.MToon;
            }

            if (HasFloatStartingWith(material, "_Poi"))
            {
                return ShaderFamily.Poiyomi;
            }

            // Unity-chan Toon Shader writes its version from 2.0.7; older materials have only its steps.
            return HasFloat(material, "_utsVersion") || (HasFloat(material, "_BaseColor_Step") && HasFloat(material, "_ShadeColor_Step"))
                ? ShaderFamily.UnityChanToon
                : ShaderFamily.Unknown;
        }

        /// <summary>
        /// The families whose materials an import report counts under <paramref name="topic"/>: drawn almost as
        /// made, close, approximately, or not known (detailed design 6.7). Avatars and outfits report alike. Pure.
        /// </summary>
        public static ShaderFamily[] Reported(AvatarImportTopic topic)
        {
            switch (topic)
            {
                case AvatarImportTopic.MaterialsAsMade:
                    return new[] { ShaderFamily.LilToon, ShaderFamily.MToon };
                case AvatarImportTopic.MaterialsClose:
                    return new[] { ShaderFamily.VrchatStandard, ShaderFamily.UnityStandard };
                case AvatarImportTopic.MaterialsApproximate:
                    return new[] { ShaderFamily.Poiyomi, ShaderFamily.UnityChanToon };
                case AvatarImportTopic.MaterialsUnknown:
                    return new[] { ShaderFamily.Unknown };
                default:
                    return Array.Empty<ShaderFamily>();
            }
        }

        /// <summary>The name in the first "Shader \"...\"" line of shader source, or null. Pure.</summary>
        public static string DeclaredName(string shaderSource)
        {
            if (shaderSource == null)
            {
                return null;
            }

            int start = shaderSource.IndexOf("Shader \"", StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            start += 8;
            int end = shaderSource.IndexOf('"', start);
            return end > start ? shaderSource.Substring(start, end - start) : null;
        }

        private static bool HasFloat(UnityYamlDocument material, string name)
        {
            foreach (YamlNode item in material.Body.Path("m_SavedProperties/m_Floats")?.Items ?? new YamlNode[0])
            {
                if (item.Entries.Count > 0 && item.Entries[0].Key == name)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasFloatStartingWith(UnityYamlDocument material, string prefix)
        {
            foreach (YamlNode item in material.Body.Path("m_SavedProperties/m_Floats")?.Items ?? new YamlNode[0])
            {
                if (item.Entries.Count > 0 && item.Entries[0].Key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
