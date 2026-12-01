using UnityEngine;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// The shaders the application draws avatars with (VRChat avatar import detailed design 6.10): lilToon's
    /// variants. Referencing them from this asset in Resources puts them in player builds, where
    /// <see cref="Shader.Find"/> alone finds only shaders something references.
    /// </summary>
    [CreateAssetMenu(menuName = "Virtual Vessel/Avatar Shader Catalog")]
    public sealed class AvatarShaderCatalog : ScriptableObject
    {
        /// <summary>The asset's name under a Resources folder.</summary>
        public const string ResourceName = "AvatarShaderCatalog";

        [SerializeField]
        private Shader[] _shaders = new Shader[0];

        /// <summary>The shader named <paramref name="name"/>, from the catalog, else by <see cref="Shader.Find"/>; null when neither has it.</summary>
        public static Shader Find(AvatarShaderCatalog catalog, string name)
        {
            if (catalog != null)
            {
                foreach (Shader shader in catalog._shaders)
                {
                    if (shader != null && shader.name == name)
                    {
                        return shader;
                    }
                }
            }

            return Shader.Find(name);
        }

        /// <summary>The catalog in Resources, or null when the build has none.</summary>
        public static AvatarShaderCatalog Load()
        {
            return Resources.Load<AvatarShaderCatalog>(ResourceName);
        }
    }
}
