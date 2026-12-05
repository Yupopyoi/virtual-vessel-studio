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
        /// Turns lilToon's shadow off on the materials MMD does not shade. The reader gives every material a
        /// shadow in the ambient color, which greys most of a model lit from above.
        /// </summary>
        /// <param name="pmxMaterials">The model's PMX materials.</param>
        /// <param name="textureCount">How many textures the model names.</param>
        /// <param name="materials">The reader's materials, in PMX material order.</param>
        public static void DropShadowsWithoutToon(IReadOnlyList<PMXMaterial> pmxMaterials, int textureCount, IReadOnlyList<Material> materials)
        {
            int count = Mathf.Min(pmxMaterials.Count, materials.Count);
            for (int i = 0; i < count; i++)
            {
                Material material = materials[i];
                if (material == null || HasToon(pmxMaterials[i], textureCount) || !material.HasProperty(s_useShadow))
                {
                    continue;
                }

                material.SetFloat(s_useShadow, 0f);
                material.DisableKeyword(LilToonShadowKeyword);
            }
        }
    }
}
