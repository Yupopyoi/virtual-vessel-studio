using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>The main texture and color of one material of the package, read off the main thread.</summary>
    public sealed class ProvisionalMaterial
    {
        public ProvisionalMaterial(string name, Color color, byte[] texture)
        {
            Name = name ?? string.Empty;
            Color = color;
            Texture = texture;
        }

        public string Name { get; }

        public Color Color { get; }

        /// <summary>The PNG or JPEG bytes of the main texture; null when it has none the loader can read.</summary>
        public byte[] Texture { get; }
    }

    /// <summary>
    /// The provisional look of step 2 (VRChat avatar import detailed design 18): every material shown with
    /// its main texture and color on an unlit shader, until the shader interpreters of 6.7 come. Which
    /// material a slot shows follows Unity: the prefab's change to the slot, else the model's remap of the
    /// FBX material name (externalObjects).
    /// </summary>
    public static class VrchatProvisionalLook
    {
        private const long MaxTextureBytes = 64L << 20;

        /// <summary>The main texture reference and color of a material document. Pure.</summary>
        public static (UnityObjectRef Texture, Color Color) Describe(UnityYamlDocument material)
        {
            UnityObjectRef texture = default;
            Color color = Color.white;
            YamlNode properties = material?.Body["m_SavedProperties"];
            foreach (YamlNode item in properties?["m_TexEnvs"]?.Items ?? Array.Empty<YamlNode>())
            {
                foreach (string name in new[] { "_MainTex", "_BaseMap" })
                {
                    YamlNode entry = item[name];
                    if (entry?["m_Texture"] != null && entry["m_Texture"].TryGetObjectRef(out UnityObjectRef found) && !found.IsNone && texture.IsNone)
                    {
                        texture = found;
                    }
                }
            }

            foreach (YamlNode item in properties?["m_Colors"]?.Items ?? Array.Empty<YamlNode>())
            {
                YamlNode entry = item["_Color"] ?? item["_BaseColor"];
                if (entry != null)
                {
                    color = new Color(Float(entry["r"], 1f), Float(entry["g"], 1f), Float(entry["b"], 1f), Float(entry["a"], 1f));
                    break;
                }
            }

            return (texture, color);
        }

        /// <summary>
        /// Reads the materials named by <paramref name="references"/> (by GUID) and their main textures from
        /// the extracted package. Any thread. A material that cannot be read is left out.
        /// </summary>
        public static Dictionary<string, ProvisionalMaterial> Read(IReadOnlyDictionary<string, UnityAsset> assets, IEnumerable<UnityObjectRef> references)
        {
            var result = new Dictionary<string, ProvisionalMaterial>();
            foreach (UnityObjectRef reference in references)
            {
                if (reference.Guid == null || result.ContainsKey(reference.Guid) || !assets.TryGetValue(reference.Guid, out UnityAsset asset) || asset.Extension != ".mat")
                {
                    continue;
                }

                try
                {
                    string text = UnityPackageReader.ReadText(asset, VrchatPackageScanner.MaxTextBytes);
                    if (text == null)
                    {
                        continue;
                    }

                    UnityYamlDocument document = null;
                    foreach (UnityYamlDocument d in UnityYaml.Parse(text, UnityYamlLimits.Default))
                    {
                        if (d.ClassId == 21)
                        {
                            document = d;
                            break;
                        }
                    }

                    (UnityObjectRef texture, Color color) = Describe(document);
                    result[reference.Guid] = new ProvisionalMaterial(document?.Body["m_Name"]?.AsString(), color, TextureBytes(assets, texture));
                }
                catch (Exception exception) when (exception is UnityYamlException || exception is IOException || exception is UnityPackageException)
                {
                    // A broken material keeps its slot empty; the report tells the user (detailed design 12).
                }
            }

            return result;
        }

        /// <summary>Unlit materials for <paramref name="materials"/>, with their textures. Main thread.</summary>
        public static Dictionary<string, Material> Build(IReadOnlyDictionary<string, ProvisionalMaterial> materials, List<Object> created)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            var result = new Dictionary<string, Material>();
            foreach (KeyValuePair<string, ProvisionalMaterial> pair in materials)
            {
                var material = new Material(shader) { name = pair.Value.Name };
                created.Add(material);
                material.color = pair.Value.Color;
                if (material.HasProperty("_BaseColor"))
                {
                    material.SetColor("_BaseColor", pair.Value.Color);
                }

                if (pair.Value.Texture != null)
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = pair.Value.Name };
                    if (ImageConversion.LoadImage(texture, pair.Value.Texture, markNonReadable: true))
                    {
                        created.Add(texture);
                        material.mainTexture = texture;
                        if (material.HasProperty("_BaseMap"))
                        {
                            material.SetTexture("_BaseMap", texture);
                        }
                    }
                    else
                    {
                        Object.DestroyImmediate(texture);
                    }
                }

                result[pair.Key] = material;
            }

            return result;
        }

        private static byte[] TextureBytes(IReadOnlyDictionary<string, UnityAsset> assets, UnityObjectRef texture)
        {
            if (texture.Guid == null || !assets.TryGetValue(texture.Guid, out UnityAsset asset) || asset.BodyFile == null)
            {
                return null;
            }

            // PNG and JPEG only (detailed design 1); PSD and TGA are reported as unreadable in step 1.
            if (asset.Extension != ".png" && asset.Extension != ".jpg" && asset.Extension != ".jpeg")
            {
                return null;
            }

            return asset.BodyLength <= MaxTextureBytes ? File.ReadAllBytes(asset.BodyFile) : null;
        }

        private static float Float(YamlNode node, float fallback)
        {
            return node != null && node.TryGetFloat(out float value) ? value : fallback;
        }
    }
}
