using System.Collections.Generic;
using UMT;
using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Corrections to the materials the PMX reader makes, so a model looks as it does in MMD. Main thread only.
    /// </summary>
    internal static class MmdMaterials
    {
        // lilToon's multi shader turns its shadow on with this keyword (lilMaterialUtils.SetupMultiMaterial
        // maps _UseShadow to it); setting the float alone does not change what is drawn.
        private const string LilToonShadowKeyword = "_REQUIRE_UV2";
        private static readonly int s_useShadow = Shader.PropertyToID("_UseShadow");
        private static readonly int s_shadowColor = Shader.PropertyToID("_ShadowColor");
        private static readonly int s_shadowBorderColor = Shader.PropertyToID("_ShadowBorderColor");

        /// <summary>
        /// Whether MMD shades the material: a material with no toon is drawn with MMD's white toon, so it
        /// shows its texture without a shadow side. Pure.
        /// </summary>
        public static bool HasToon(PMXMaterial material, int textureCount)
        {
            return material.toonTextureReferenceFlag
                ? material.builtinToonIndex >= 0
                : material.toonTextureIndex >= 0 && material.toonTextureIndex < textureCount;
        }

        /// <summary>
        /// The color MMD multiplies the shadow side by: a toon is a vertical ramp read from its top where the
        /// light falls to its bottom where it does not, so the bottom row is the shadow. The row is averaged
        /// so a stray pixel at an edge does not decide it. Pure.
        /// </summary>
        /// <param name="bottomRow">The toon's bottom row, as Unity stores it (row 0).</param>
        /// <returns>The shadow color, opaque; white for an empty row.</returns>
        public static Color ToonShadowColor(IReadOnlyList<Color> bottomRow)
        {
            if (bottomRow == null || bottomRow.Count == 0)
            {
                return Color.white;
            }

            float r = 0f;
            float g = 0f;
            float b = 0f;
            for (int i = 0; i < bottomRow.Count; i++)
            {
                r += bottomRow[i].r;
                g += bottomRow[i].g;
                b += bottomRow[i].b;
            }

            int n = bottomRow.Count;
            return new Color(r / n, g / n, b / n, 1f);
        }

        /// <summary>
        /// Shades the materials as MMD's toons do. The reader gives every material a shadow in the ambient
        /// color and ignores toons, which greys most of a model lit from above. A material without a toon
        /// loses its shadow (MMD's white toon); a material with the model's own toon takes the toon's shadow
        /// color. Shared toons (toon01–toon10) ship with MMD, not with the model, so those keep the reader's
        /// shadow.
        /// </summary>
        /// <param name="pmxMaterials">The model's PMX materials.</param>
        /// <param name="texturesByIndex">The reader's textures by PMX texture index; null where unreadable.</param>
        /// <param name="materials">The reader's materials, in PMX material order.</param>
        public static void ShadeAsToons(IReadOnlyList<PMXMaterial> pmxMaterials, IReadOnlyList<Texture2D> texturesByIndex, IReadOnlyList<Material> materials)
        {
            var shadowByToon = new Dictionary<Texture2D, Color>();
            int count = Mathf.Min(pmxMaterials.Count, materials.Count);
            for (int i = 0; i < count; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty(s_useShadow))
                {
                    continue;
                }

                PMXMaterial pmxMaterial = pmxMaterials[i];
                if (!HasToon(pmxMaterial, texturesByIndex.Count))
                {
                    material.SetFloat(s_useShadow, 0f);
                    material.DisableKeyword(LilToonShadowKeyword);
                    continue;
                }

                if (pmxMaterial.toonTextureReferenceFlag)
                {
                    continue;
                }

                Texture2D toon = texturesByIndex[pmxMaterial.toonTextureIndex];
                if (toon == null || !toon.isReadable)
                {
                    continue;
                }

                if (!shadowByToon.TryGetValue(toon, out Color shadow))
                {
                    shadow = ToonShadowColor(toon.GetPixels(0, 0, toon.width, 1));
                    shadowByToon.Add(toon, shadow);
                }

                // The border takes the same color: the reader's is halfway to the ambient color, which
                // draws a grey line where the shadow starts.
                material.SetColor(s_shadowColor, shadow);
                material.SetColor(s_shadowBorderColor, shadow);
            }
        }
    }
}
