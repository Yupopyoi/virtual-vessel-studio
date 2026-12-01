using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>The avatar's materials by shader family, and the textures that cannot be read yet.</summary>
    public sealed class MaterialReading
    {
        public MaterialReading(IReadOnlyDictionary<ShaderFamily, IReadOnlyList<string>> namesByFamily, IReadOnlyCollection<string> unreadableTextures)
        {
            NamesByFamily = namesByFamily;
            UnreadableTextures = unreadableTextures;
        }

        /// <summary>Material names (file names without extension) by family.</summary>
        public IReadOnlyDictionary<ShaderFamily, IReadOnlyList<string>> NamesByFamily { get; }

        /// <summary>Package paths of textures in formats other than PNG and JPEG.</summary>
        public IReadOnlyCollection<string> UnreadableTextures { get; }

        public IReadOnlyDictionary<ShaderFamily, int> Counts => NamesByFamily.ToDictionary(f => f.Key, f => f.Value.Count);
    }

    /// <summary>
    /// Finds the materials an avatar uses (model remaps and any material reference in its prefabs) and tells
    /// their shader families ([3] of VRChat avatar import detailed design; 6.7). Reads material and shader
    /// texts from the package; shader code is never compiled or run.
    /// </summary>
    public static class VrchatMaterials
    {
        private static readonly string[] s_readableTextureExtensions = { ".png", ".jpg", ".jpeg" };

        public static MaterialReading Read(
            IReadOnlyDictionary<string, UnityAsset> assets,
            IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents,
            ModelImporterSettings model,
            long maxTextBytes)
        {
            var materials = new HashSet<string>();
            if (model != null)
            {
                foreach (UnityObjectRef remap in model.MaterialRemaps.Values)
                {
                    AddIfMaterial(assets, remap.Guid, materials);
                }
            }

            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                CollectMaterials(document.Value.Body, assets, materials);
            }

            var families = new Dictionary<ShaderFamily, List<string>>();
            var unreadableTextures = new HashSet<string>();
            foreach (string guid in materials)
            {
                UnityAsset asset = assets[guid];
                if (asset.BodyFile == null || asset.BodyLength > maxTextBytes)
                {
                    continue;
                }

                UnityYamlDocument material = UnityYaml.Parse(UnityPackageReader.ReadText(asset, maxTextBytes), UnityYamlLimits.Default)
                    .FirstOrDefault(d => d.ClassId == 21);
                if (material == null)
                {
                    continue;
                }

                ShaderFamily family = ShaderFamilies.Classify(material, ShaderName(material, assets, maxTextBytes));
                if (!families.TryGetValue(family, out List<string> names))
                {
                    names = new List<string>();
                    families[family] = names;
                }

                names.Add(System.IO.Path.GetFileNameWithoutExtension(asset.PathName ?? guid));
                foreach (string texture in UnreadableTextures(material, assets))
                {
                    unreadableTextures.Add(texture);
                }
            }

            return new MaterialReading(families.ToDictionary(f => f.Key, f => (IReadOnlyList<string>)f.Value), unreadableTextures);
        }

        private static IEnumerable<string> UnreadableTextures(UnityYamlDocument material, IReadOnlyDictionary<string, UnityAsset> assets)
        {
            foreach (YamlNode item in material.Body.Path("m_SavedProperties/m_TexEnvs")?.Items ?? new YamlNode[0])
            {
                if (item.Entries.Count > 0 && item.Entries[0].Value["m_Texture"] != null
                    && item.Entries[0].Value["m_Texture"].TryGetObjectRef(out UnityObjectRef texture)
                    && texture.Guid != null && assets.TryGetValue(texture.Guid, out UnityAsset image)
                    && image.BodyFile != null && !s_readableTextureExtensions.Contains(image.Extension))
                {
                    yield return image.PathName;
                }
            }
        }

        internal static string ShaderName(UnityYamlDocument material, IReadOnlyDictionary<string, UnityAsset> assets, long maxTextBytes)
        {
            if (material.Body["m_Shader"] != null && material.Body["m_Shader"].TryGetObjectRef(out UnityObjectRef shader)
                && shader.Guid != null && assets.TryGetValue(shader.Guid, out UnityAsset asset)
                && asset.Extension == ".shader" && asset.BodyFile != null && asset.BodyLength <= maxTextBytes)
            {
                // Only the declared name is read; shader code is never compiled or run (detailed design 13).
                return ShaderFamilies.DeclaredName(UnityPackageReader.ReadText(asset, maxTextBytes));
            }

            return null;
        }

        // Walks every value of a document for references to material assets of the package.
        private static void CollectMaterials(YamlNode node, IReadOnlyDictionary<string, UnityAsset> assets, HashSet<string> materials)
        {
            if (node == null)
            {
                return;
            }

            if (node.Kind == YamlNodeKind.Map)
            {
                if (node.TryGetObjectRef(out UnityObjectRef reference))
                {
                    AddIfMaterial(assets, reference.Guid, materials);
                    return;
                }

                foreach (KeyValuePair<string, YamlNode> entry in node.Entries)
                {
                    CollectMaterials(entry.Value, assets, materials);
                }
            }
            else if (node.Kind == YamlNodeKind.List)
            {
                foreach (YamlNode item in node.Items)
                {
                    CollectMaterials(item, assets, materials);
                }
            }
        }

        private static void AddIfMaterial(IReadOnlyDictionary<string, UnityAsset> assets, string guid, HashSet<string> materials)
        {
            if (guid != null && assets.TryGetValue(guid, out UnityAsset asset) && asset.Extension == ".mat")
            {
                materials.Add(guid);
            }
        }
    }
}
