using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>A texture a material uses: the image's GUID in the package, and its tiling.</summary>
    public readonly struct TextureSlot
    {
        public TextureSlot(string guid, Vector2 scale, Vector2 offset)
        {
            Guid = guid;
            Scale = scale;
            Offset = offset;
        }

        public string Guid { get; }

        public Vector2 Scale { get; }

        public Vector2 Offset { get; }
    }

    /// <summary>
    /// How one material of the package is drawn (VRChat avatar import detailed design 6.9): the lilToon
    /// shader to use and the lilToon property values, carried over from the author's material. Read off the
    /// main thread; no Unity objects.
    /// </summary>
    public sealed class MaterialLook
    {
        public string Name { get; set; } = string.Empty;

        public ShaderFamily Family { get; set; }

        /// <summary>The lilToon shader's name, such as "Hidden/lilToonCutout".</summary>
        public string Shader { get; set; } = VrchatMaterialLooks.LilToon;

        /// <summary>The material's own render queue, or -1 for the shader's.</summary>
        public int RenderQueue { get; set; } = -1;

        public Dictionary<string, float> Floats { get; } = new Dictionary<string, float>(StringComparer.Ordinal);

        public Dictionary<string, Color> Colors { get; } = new Dictionary<string, Color>(StringComparer.Ordinal);

        public Dictionary<string, TextureSlot> Textures { get; } = new Dictionary<string, TextureSlot>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Turns the author's materials into <see cref="MaterialLook"/>s drawn with lilToon (VRChat avatar import
    /// detailed design 6.7, 6.9). lilToon materials keep every value; other shaders keep their main texture
    /// and color, with the shadow and render mode carried over as near as lilToon has them. Pure.
    /// </summary>
    public static class VrchatMaterialLooks
    {
        public const string LilToon = "lilToon";
        public const string LilToonCutout = "Hidden/lilToonCutout";
        public const string LilToonTransparent = "Hidden/lilToonTransparent";
        public const string LilToonOutline = "Hidden/lilToonOutline";
        public const string LilToonCutoutOutline = "Hidden/lilToonCutoutOutline";
        public const string LilToonTransparentOutline = "Hidden/lilToonTransparentOutline";

        /// <summary>The shaders a look may name; the catalog keeps these in builds.</summary>
        public static readonly IReadOnlyList<string> Shaders = new[]
        {
            LilToon, LilToonCutout, LilToonTransparent, LilToonOutline, LilToonCutoutOutline, LilToonTransparentOutline,
        };

        // lilToon 2.4.1's shader GUIDs (its .shader.meta files), for the variants this application draws with.
        // The one- and two-pass transparent variants are drawn as the plain transparent ones.
        private static readonly Dictionary<string, string> s_lilToonGuids = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["df12117ecd77c31469c224178886498e"] = LilToon,
            ["85d6126cae43b6847aff4b13f4adb8ec"] = LilToonCutout,
            ["165365ab7100a044ca85fc8c33548a62"] = LilToonTransparent,
            ["b269573b9937b8340b3e9e191a3ba5a8"] = LilToonTransparent,
            ["6a77405f7dfdc1447af58854c7f43f39"] = LilToonTransparent,
            ["efa77a80ca0344749b4f19fdd5891cbe"] = LilToonOutline,
            ["3b4aa19949601f046a20ca8bdaee929f"] = LilToonCutoutOutline,
            ["3c79b10c7e0b2784aaa4c2f8dd17d55e"] = LilToonTransparentOutline,
            ["7171688840c632447b22ec14e2bdef7e"] = LilToonTransparentOutline,
            ["9cf054060007d784394b8b0bb703e441"] = LilToonTransparentOutline,
            ["381af8ba8e1740a41b9768ccfb0416c2"] = LilToon,
            ["b957dce3d03ff5445ac989f8de643c7f"] = LilToonCutout,
            ["0e3ece1bd59542743bccadb21f68318e"] = LilToonTransparent,
            ["583a88005abb81a4ebbce757b4851a0d"] = LilToonOutline,
            ["8cf5267d397b04846856f6d3d9561da0"] = LilToonCutoutOutline,
            ["1c12a37046f07ac4486881deaf0187ea"] = LilToonTransparentOutline,
        };

        // Where other shaders keep the main texture and color.
        private static readonly string[] s_mainTextures = { "_MainTex", "_BaseMap", "_MainTexture" };
        private static readonly string[] s_mainColors = { "_Color", "_BaseColor", "_MainColor" };

        /// <summary>The look of the material document <paramref name="material"/> of family <paramref name="family"/>.</summary>
        public static MaterialLook Read(UnityYamlDocument material, ShaderFamily family)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }

            var look = new MaterialLook { Name = material.Body["m_Name"]?.AsString() ?? string.Empty, Family = family };
            (Dictionary<string, float> floats, Dictionary<string, Color> colors, Dictionary<string, TextureSlot> textures) = Properties(material);
            int queue = material.Body["m_CustomRenderQueue"] != null && material.Body["m_CustomRenderQueue"].TryGetLong(out long q) ? (int)q : -1;

            if (family == ShaderFamily.LilToon)
            {
                UnityObjectRef shader = default;
                material.Body["m_Shader"]?.TryGetObjectRef(out shader);
                look.Shader = shader.Guid != null && s_lilToonGuids.TryGetValue(shader.Guid, out string known)
                    ? known

                    // An unknown variant: its render mode is saved; whether it had an outline is not (every lilToon
                    // material keeps outline values), so none.
                    : ShaderFor(floats.TryGetValue("_TransparentMode", out float mode) ? (int)mode : 0, outline: false);
                look.RenderQueue = queue;
                Copy(floats, look.Floats);
                Copy(colors, look.Colors);
                Copy(textures, look.Textures);
                return look;
            }

            if (family == ShaderFamily.UnityChanToon)
            {
                return UnityChanToonLook(look, floats, colors, textures, queue);
            }

            // Other shaders: the main texture and color, and the render mode and culling where they say them.
            foreach (string name in s_mainTextures)
            {
                if (textures.TryGetValue(name, out TextureSlot main) && main.Guid != null)
                {
                    look.Textures["_MainTex"] = main;
                    break;
                }
            }

            foreach (string name in s_mainColors)
            {
                if (colors.TryGetValue(name, out Color color))
                {
                    look.Colors["_Color"] = color;
                    break;
                }
            }

            int renderMode = RenderMode(family, material.Body["stringTagMap"]?["RenderType"]?.AsString(), floats, queue);
            look.Shader = ShaderFor(renderMode, false);

            // The author's queue keeps the drawing order they chose (avatar C's lashes: blended, but drawn at 2001).
            look.RenderQueue = queue;
            look.Floats["_TransparentMode"] = renderMode;
            if (floats.TryGetValue("_Cutoff", out float cutoff))
            {
                look.Floats["_Cutoff"] = cutoff;
            }

            if (floats.TryGetValue("_Cull", out float cull))
            {
                look.Floats["_Cull"] = cull;
            }

            // VRChat's Toon Lit has no shading, so neither does its look; the others keep lilToon's shadow, weakened
            // where the author's shader had none of its own to tune (detailed design 6.7).
            if (family == ShaderFamily.VrchatStandard)
            {
                look.Floats["_UseShadow"] = 0f;
            }
            else
            {
                look.Floats["_UseShadow"] = 1f;
                look.Floats["_ShadowStrength"] = family == ShaderFamily.Poiyomi ? 0.6f : 0.3f;
            }

            if (textures.TryGetValue("_EmissionMap", out TextureSlot emission) && emission.Guid != null && colors.TryGetValue("_EmissionColor", out Color emissionColor) && emissionColor.maxColorComponent > 0f)
            {
                look.Floats["_UseEmission"] = 1f;
                look.Textures["_EmissionMap"] = emission;
                look.Colors["_EmissionColor"] = emissionColor;
            }

            return look;
        }

        /// <summary>
        /// The look of a Unity-chan Toon Shader material in lilToon (detailed design 6.7): its main texture and
        /// color; its first and second shades as lilToon's two shadows, at the same steps and feathers (both
        /// shaders step on the half-Lambert term); the shades over the main texture where it says so; its outline,
        /// whose width (in millimeters) becomes lilToon's (in centimeters); its culling and cutout. Rim light,
        /// high color, and the angel ring are left out. Writes into <paramref name="look"/> and returns it.
        /// </summary>
        internal static MaterialLook UnityChanToonLook(
            MaterialLook look, IReadOnlyDictionary<string, float> floats, IReadOnlyDictionary<string, Color> colors, IReadOnlyDictionary<string, TextureSlot> textures, int queue)
        {
            if (textures.TryGetValue("_MainTex", out TextureSlot main) && main.Guid != null)
            {
                look.Textures["_MainTex"] = main;
            }

            look.Colors["_Color"] = colors.TryGetValue("_BaseColor", out Color baseColor) ? baseColor : colors.TryGetValue("_Color", out Color color) ? color : Color.white;
            float clipping = Value(floats, "_ClippingMode", 0f);
            int renderMode = clipping >= 2f ? 2 : clipping >= 1f ? 1 : 0;
            float outline = Value(floats, "_Outline_Width", 0f);
            look.Shader = ShaderFor(renderMode, outline > 0f);
            look.RenderQueue = queue;
            look.Floats["_TransparentMode"] = renderMode;
            look.Floats["_Cull"] = Value(floats, "_CullMode", 2f);
            if (renderMode == 1)
            {
                look.Floats["_Cutoff"] = Value(floats, "_Clipping_Level", 0.5f);
            }

            look.Floats["_UseShadow"] = 1f;
            look.Floats["_ShadowStrength"] = 1f;
            look.Floats["_ShadowBorder"] = Value(floats, "_BaseColor_Step", 0.5f);
            look.Floats["_ShadowBlur"] = Value(floats, "_BaseShade_Feather", 0.1f);
            look.Floats["_ShadowMainStrength"] = Value(floats, "_Use_BaseAs1st", 1f) > 0f ? 1f : 0f;
            look.Colors["_ShadowColor"] = Opaque(colors.TryGetValue("_1st_ShadeColor", out Color first) ? first : Color.white);
            look.Floats["_Shadow2ndBorder"] = Value(floats, "_ShadeColor_Step", 0f);
            look.Floats["_Shadow2ndBlur"] = Value(floats, "_1st2nd_Shades_Feather", 0.1f);
            look.Colors["_Shadow2ndColor"] = Opaque(colors.TryGetValue("_2nd_ShadeColor", out Color second) ? second : first);
            if (outline > 0f)
            {
                look.Floats["_OutlineWidth"] = outline * 0.1f;
                look.Colors["_OutlineColor"] = Opaque(colors.TryGetValue("_Outline_Color", out Color outlineColor) ? outlineColor : Color.black);
            }

            return look;
        }

        private static float Value(IReadOnlyDictionary<string, float> floats, string name, float otherwise)
        {
            return floats.TryGetValue(name, out float value) ? value : otherwise;
        }

        // lilToon reads the shadow and outline colors' alpha as their strength.
        private static Color Opaque(Color color)
        {
            return new Color(color.r, color.g, color.b, 1f);
        }

        /// <summary>The lilToon shader for a render mode (0 opaque, 1 cutout, 2 transparent), with or without an outline. Pure.</summary>
        public static string ShaderFor(int renderMode, bool outline)
        {
            switch (renderMode)
            {
                case 1:
                    return outline ? LilToonCutoutOutline : LilToonCutout;
                case 2:
                    return outline ? LilToonTransparentOutline : LilToonTransparent;
                default:
                    return outline ? LilToonOutline : LilToon;
            }
        }

        /// <summary>
        /// The render mode of another shader's material (0 opaque, 1 cutout, 2 transparent): the material's
        /// RenderType tag (Opaque, TransparentCutout, Transparent), which shaders write as they draw; else its own
        /// render queue (alpha test from 2450, transparent from 3000); else Poiyomi's and Unity Standard's _Mode.
        /// The queue alone can mislead: authors move blended materials into the opaque range to sort them. Pure.
        /// </summary>
        public static int RenderMode(ShaderFamily family, string renderType, IReadOnlyDictionary<string, float> floats, int renderQueue)
        {
            switch (renderType)
            {
                case "Opaque":
                    return 0;
                case "TransparentCutout":
                    return 1;
                case "Transparent":
                    return 2;
            }

            if (renderQueue >= 0)
            {
                return renderQueue >= 3000 ? 2 : renderQueue >= 2450 ? 1 : 0;
            }

            if (floats.TryGetValue("_Mode", out float mode) && (family == ShaderFamily.Poiyomi || family == ShaderFamily.UnityStandard))
            {
                // Standard: 0 opaque, 1 cutout, 2 fade, 3 transparent. Poiyomi: 0 opaque, 1 cutout, 2 and up blended kinds.
                return mode <= 0f ? 0 : mode < 2f ? 1 : 2;
            }

            return 0;
        }

        /// <summary>The saved float, color, and texture properties of a material document. Pure.</summary>
        public static (Dictionary<string, float> Floats, Dictionary<string, Color> Colors, Dictionary<string, TextureSlot> Textures) Properties(UnityYamlDocument material)
        {
            var floats = new Dictionary<string, float>(StringComparer.Ordinal);
            var colors = new Dictionary<string, Color>(StringComparer.Ordinal);
            var textures = new Dictionary<string, TextureSlot>(StringComparer.Ordinal);
            YamlNode saved = material?.Body["m_SavedProperties"];
            foreach (YamlNode item in saved?["m_Floats"]?.Items ?? Array.Empty<YamlNode>())
            {
                foreach (KeyValuePair<string, YamlNode> entry in item.Entries ?? Array.Empty<KeyValuePair<string, YamlNode>>())
                {
                    if (entry.Value.TryGetFloat(out float value))
                    {
                        floats[entry.Key] = value;
                    }
                }
            }

            foreach (YamlNode item in saved?["m_Colors"]?.Items ?? Array.Empty<YamlNode>())
            {
                foreach (KeyValuePair<string, YamlNode> entry in item.Entries ?? Array.Empty<KeyValuePair<string, YamlNode>>())
                {
                    colors[entry.Key] = new Color(Float(entry.Value, "r", 1f), Float(entry.Value, "g", 1f), Float(entry.Value, "b", 1f), Float(entry.Value, "a", 1f));
                }
            }

            foreach (YamlNode item in saved?["m_TexEnvs"]?.Items ?? Array.Empty<YamlNode>())
            {
                foreach (KeyValuePair<string, YamlNode> entry in item.Entries ?? Array.Empty<KeyValuePair<string, YamlNode>>())
                {
                    UnityObjectRef texture = default;
                    entry.Value["m_Texture"]?.TryGetObjectRef(out texture);
                    textures[entry.Key] = new TextureSlot(
                        texture.IsNone ? null : texture.Guid,
                        new Vector2(Float(entry.Value["m_Scale"], "x", 1f), Float(entry.Value["m_Scale"], "y", 1f)),
                        new Vector2(Float(entry.Value["m_Offset"], "x", 0f), Float(entry.Value["m_Offset"], "y", 0f)));
                }
            }

            return (floats, colors, textures);
        }

        private static void Copy<T>(Dictionary<string, T> from, Dictionary<string, T> to)
        {
            foreach (KeyValuePair<string, T> pair in from)
            {
                to[pair.Key] = pair.Value;
            }
        }

        private static float Float(YamlNode node, string field, float fallback)
        {
            return node?[field] != null && node[field].TryGetFloat(out float value) ? value : fallback;
        }
    }
}
