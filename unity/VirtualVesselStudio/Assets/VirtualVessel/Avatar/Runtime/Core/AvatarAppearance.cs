using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>The shaders the user can draw a material with (VRChat avatar import detailed design 7.1).</summary>
    public enum AvatarShaderChoice
    {
        /// <summary>lilToon, with the author's values; the only one with shadow, outline, and rim light controls.</summary>
        Toon,

        /// <summary>URP's Lit.</summary>
        Lit,

        /// <summary>URP's Simple Lit.</summary>
        SimpleLit,

        /// <summary>URP's Unlit.</summary>
        Unlit,
    }

    /// <summary>
    /// The user's change to one material's look, kept in the avatar's profile by material key (VRChat avatar
    /// import detailed design 6.11, 7.2). Each value is null where the author's is kept.
    /// </summary>
    public sealed class MaterialLookOverride : IEquatable<MaterialLookOverride>
    {
        /// <summary>
        /// The shader by name ("toon", "lit", "simplelit", "unlit"; <see cref="ShaderName"/>), kept as text so the
        /// file does not depend on the enum's order.
        /// </summary>
        public string Shader { get; set; }

        /// <summary>The name a profile keeps <paramref name="shader"/> by. Pure.</summary>
        public static string ShaderName(AvatarShaderChoice shader)
        {
            return shader.ToString().ToLowerInvariant();
        }

        /// <summary>The shader a name stands for; null for none or an unknown one. Pure.</summary>
        public static AvatarShaderChoice? ShaderOf(string name)
        {
            foreach (AvatarShaderChoice shader in (AvatarShaderChoice[])Enum.GetValues(typeof(AvatarShaderChoice)))
            {
                if (ShaderName(shader) == name)
                {
                    return shader;
                }
            }

            return null;
        }

        /// <summary>0 to 1; 0 draws no shadow.</summary>
        public float? ShadowStrength { get; set; }

        /// <summary>0 to 1, lilToon's outline width; 0 draws no outline.</summary>
        public float? OutlineWidth { get; set; }

        /// <summary>0 to 1; 0 draws no rim light.</summary>
        public float? RimStrength { get; set; }

        public bool IsEmpty => Shader == null && ShadowStrength == null && OutlineWidth == null && RimStrength == null;

        public MaterialLookOverride Clone()
        {
            return new MaterialLookOverride { Shader = Shader, ShadowStrength = ShadowStrength, OutlineWidth = OutlineWidth, RimStrength = RimStrength };
        }

        /// <summary>The values within range; null for none or an empty one. Pure.</summary>
        public static MaterialLookOverride Normalized(MaterialLookOverride value)
        {
            if (value == null)
            {
                return null;
            }

            var normalized = new MaterialLookOverride
            {
                Shader = ShaderOf(value.Shader) is AvatarShaderChoice shader ? ShaderName(shader) : null,
                ShadowStrength = Clamp(value.ShadowStrength),
                OutlineWidth = Clamp(value.OutlineWidth),
                RimStrength = Clamp(value.RimStrength),
            };
            return normalized.IsEmpty ? null : normalized;
        }

        public bool Equals(MaterialLookOverride other)
        {
            return other != null && Shader == other.Shader && ShadowStrength == other.ShadowStrength
                && OutlineWidth == other.OutlineWidth && RimStrength == other.RimStrength;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as MaterialLookOverride);
        }

        public override int GetHashCode()
        {
            return (Shader, ShadowStrength, OutlineWidth, RimStrength).GetHashCode();
        }

        private static float? Clamp(float? value)
        {
            return value is float v && !float.IsNaN(v) ? Mathf.Clamp01(v) : (float?)null;
        }
    }

    /// <summary>How one material is drawn now: the author's values with the user's change.</summary>
    public sealed class AvatarMaterialState
    {
        public AvatarMaterialState(string key, string name, AvatarShaderChoice shader, float shadowStrength, float outlineWidth, float rimStrength, bool changed)
        {
            Key = key;
            Name = name;
            Shader = shader;
            ShadowStrength = shadowStrength;
            OutlineWidth = outlineWidth;
            RimStrength = rimStrength;
            Changed = changed;
        }

        /// <summary>The key the profile keeps the change by.</summary>
        public string Key { get; }

        /// <summary>The name the author gave.</summary>
        public string Name { get; }

        public AvatarShaderChoice Shader { get; }

        public float ShadowStrength { get; }

        public float OutlineWidth { get; }

        public float RimStrength { get; }

        /// <summary>Whether the user changed it.</summary>
        public bool Changed { get; }
    }

    /// <summary>One mesh of the avatar, which the user may show or hide.</summary>
    public sealed class AvatarMeshState
    {
        public AvatarMeshState(string path, string name, bool shown)
        {
            Path = path;
            Name = name;
            Shown = shown;
        }

        /// <summary>The key the profile keeps the choice by: the mesh's path under the avatar.</summary>
        public string Path { get; }

        /// <summary>The name the author gave.</summary>
        public string Name { get; }

        public bool Shown { get; }
    }

    /// <summary>
    /// A model whose materials and meshes the user can change (VRChat avatar import detailed design 7.1). Main
    /// thread only.
    /// </summary>
    public interface IAvatarAppearance
    {
        IReadOnlyList<AvatarMaterialState> Materials { get; }

        /// <summary>Draws the material <paramref name="key"/> with <paramref name="change"/>; null goes back to the author's.</summary>
        void SetMaterial(string key, MaterialLookOverride change);

        IReadOnlyList<AvatarMeshState> Meshes { get; }

        void SetMeshShown(string path, bool shown);
    }
}
