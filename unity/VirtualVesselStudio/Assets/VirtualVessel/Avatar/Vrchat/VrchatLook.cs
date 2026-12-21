using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>An image of the package as the material uses it: its bytes and the import settings of its .meta.</summary>
    public sealed class TextureData
    {
        public TextureData(string name, byte[] bytes, bool linear, TextureWrapMode wrapU, TextureWrapMode wrapV, FilterMode filter, (int Width, int Height, byte[] Rgba)? pixels = null)
        {
            Name = name;
            Bytes = bytes;
            Pixels = pixels;
            Linear = linear;
            WrapU = wrapU;
            WrapV = wrapV;
            Filter = filter;
        }

        public string Name { get; }

        /// <summary>PNG or JPEG bytes; null for an image read here (<see cref="Pixels"/>).</summary>
        public byte[] Bytes { get; }

        /// <summary>The pixels of an image Unity cannot read itself (TGA), bottom row first; null for PNG and JPEG.</summary>
        public (int Width, int Height, byte[] Rgba)? Pixels { get; }

        /// <summary>Not sRGB: a normal map or a mask whose .meta turns sRGB off.</summary>
        public bool Linear { get; }

        public TextureWrapMode WrapU { get; }

        public TextureWrapMode WrapV { get; }

        public FilterMode Filter { get; }
    }

    /// <summary>The looks of the avatar's materials and the images they use, read off the main thread.</summary>
    public sealed class PreparedLooks
    {
        /// <summary>Looks by the material's GUID in the package.</summary>
        public Dictionary<string, MaterialLook> Materials { get; } = new Dictionary<string, MaterialLook>(StringComparer.Ordinal);

        /// <summary>Images by their GUID in the package; one the loader cannot read is left out.</summary>
        public Dictionary<string, TextureData> Textures { get; } = new Dictionary<string, TextureData>(StringComparer.Ordinal);
    }

    /// <summary>
    /// The avatar's materials drawn with lilToon (VRChat avatar import detailed design 6.9, 6.10): the author's
    /// materials read as <see cref="MaterialLook"/>s, their PNG and JPEG images loaded with their .meta's
    /// settings, and lilToon materials made from both. Which material a slot shows follows Unity: the prefab's
    /// change to the slot, else the model's remap of the FBX material name (externalObjects).
    /// </summary>
    public static class VrchatLook
    {
        private const long MaxTextureBytes = 64L << 20;

        /// <summary>
        /// Reads the materials named by <paramref name="references"/> (by GUID) and the images they use from the
        /// extracted package. Any thread. A material that cannot be read is left out, so its slot stays empty.
        /// </summary>
        public static PreparedLooks Read(IReadOnlyDictionary<string, UnityAsset> assets, IEnumerable<UnityObjectRef> references)
        {
            var prepared = new PreparedLooks();
            foreach (UnityObjectRef reference in references)
            {
                if (reference.Guid == null || prepared.Materials.ContainsKey(reference.Guid)
                    || !assets.TryGetValue(reference.Guid, out UnityAsset asset) || asset.Extension != ".mat")
                {
                    continue;
                }

                try
                {
                    UnityYamlDocument document = null;
                    foreach (UnityYamlDocument d in UnityYaml.Parse(UnityPackageReader.ReadText(asset, VrchatPackageScanner.MaxTextBytes), UnityYamlLimits.Default))
                    {
                        if (d.ClassId == 21)
                        {
                            document = d;
                            break;
                        }
                    }

                    if (document == null)
                    {
                        continue;
                    }

                    ShaderFamily family = ShaderFamilies.Classify(document, VrchatMaterials.ShaderName(document, assets, VrchatPackageScanner.MaxTextBytes));
                    MaterialLook look = VrchatMaterialLooks.Read(document, family);
                    prepared.Materials[reference.Guid] = look;
                    foreach (TextureSlot slot in look.Textures.Values)
                    {
                        if (slot.Guid != null && !prepared.Textures.ContainsKey(slot.Guid) && ReadTexture(assets, slot.Guid) is TextureData texture)
                        {
                            prepared.Textures[slot.Guid] = texture;
                        }
                    }
                }
                catch (Exception exception) when (exception is UnityYamlException || exception is IOException || exception is UnityPackageException)
                {
                    // A broken material keeps its slot empty; the report tells the user (detailed design 12).
                }
            }

            return prepared;
        }

        /// <summary>
        /// The import settings of an image's .meta (TextureImporter): linear for normal maps (textureType 1) and
        /// images with sRGB off, the wrap modes, and the filter. Pure.
        /// </summary>
        public static (bool Linear, TextureWrapMode WrapU, TextureWrapMode WrapV, FilterMode Filter) ImportSettings(YamlNode meta)
        {
            YamlNode importer = meta?["TextureImporter"];
            bool normal = Long(importer?["textureType"], 0) == 1;
            bool srgb = Long(importer?["sRGBTexture"], 1) != 0;
            YamlNode settings = importer?["textureSettings"];
            return (
                normal || !srgb,
                Wrap(Long(settings?["wrapU"], -1), Long(settings?["wrapMode"], 0)),
                Wrap(Long(settings?["wrapV"], -1), Long(settings?["wrapMode"], 0)),
                Long(settings?["filterMode"], 1) == 0 ? FilterMode.Point : Long(settings?["filterMode"], 1) == 2 ? FilterMode.Trilinear : FilterMode.Bilinear);
        }

        /// <summary>
        /// lilToon materials for <paramref name="prepared"/>, by material GUID, with their textures. Main thread.
        /// <paramref name="findShader"/> gives a shader by name; a look whose shader is missing is drawn with
        /// URP's unlit shader and its main texture and color, so the avatar still shows.
        /// </summary>
        /// <param name="textures">The images made, by GUID, for materials made later with other shaders.</param>
        public static Dictionary<string, Material> Build(PreparedLooks prepared, Func<string, Shader> findShader, List<Object> created, out Dictionary<string, Texture2D> textures)
        {
            textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, TextureData> pair in prepared.Textures)
            {
                TextureData data = pair.Value;
                var texture = new Texture2D(data.Pixels?.Width ?? 2, data.Pixels?.Height ?? 2, TextureFormat.RGBA32, mipChain: true, linear: data.Linear) { name = data.Name };
                if (Fill(texture, data))
                {
                    texture.wrapModeU = data.WrapU;
                    texture.wrapModeV = data.WrapV;
                    texture.filterMode = data.Filter;
                    created.Add(texture);
                    textures[pair.Key] = texture;
                }
                else
                {
                    Object.DestroyImmediate(texture);
                }
            }

            Shader fallback = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, MaterialLook> pair in prepared.Materials)
            {
                MaterialLook look = pair.Value;
                Shader shader = findShader(look.Shader);
                var material = new Material(shader != null ? shader : fallback) { name = look.Name };
                created.Add(material);
                if (shader == null)
                {
                    Fallback(material, look, textures);
                }
                else
                {
                    Apply(material, look, textures);
                }

                materials[pair.Key] = material;
            }

            return materials;
        }

        /// <summary>Puts a look's values on a lilToon material; properties the shader does not have are skipped.</summary>
        private static void Apply(Material material, MaterialLook look, IReadOnlyDictionary<string, Texture2D> textures)
        {
            foreach (KeyValuePair<string, float> value in look.Floats)
            {
                if (material.HasProperty(value.Key))
                {
                    material.SetFloat(value.Key, value.Value);
                }
            }

            foreach (KeyValuePair<string, Color> value in look.Colors)
            {
                if (material.HasProperty(value.Key))
                {
                    material.SetColor(value.Key, value.Value);
                }
            }

            foreach (KeyValuePair<string, TextureSlot> slot in look.Textures)
            {
                if (!material.HasProperty(slot.Key))
                {
                    continue;
                }

                material.SetTexture(slot.Key, slot.Value.Guid != null && textures.TryGetValue(slot.Value.Guid, out Texture2D texture) ? texture : null);
                material.SetTextureScale(slot.Key, slot.Value.Scale);
                material.SetTextureOffset(slot.Key, slot.Value.Offset);
            }

            if (look.RenderQueue >= 0)
            {
                material.renderQueue = look.RenderQueue;
            }
        }

        private static void Fallback(Material material, MaterialLook look, IReadOnlyDictionary<string, Texture2D> textures)
        {
            Color color = look.Colors.TryGetValue("_Color", out Color c) ? c : Color.white;
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (look.Textures.TryGetValue("_MainTex", out TextureSlot main) && main.Guid != null && textures.TryGetValue(main.Guid, out Texture2D texture))
            {
                material.mainTexture = texture;
                if (material.HasProperty("_BaseMap"))
                {
                    material.SetTexture("_BaseMap", texture);
                }
            }
        }

        /// <summary>The image types read: PNG and JPEG by Unity, TGA here (detailed design 6.10); PSD is not.</summary>
        public static bool IsReadableImage(string extension)
        {
            return extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".tga";
        }

        private static bool Fill(Texture2D texture, TextureData data)
        {
            if (data.Pixels is (int, int, byte[] rgba))
            {
                // Level 0 only; Apply builds the rest of the mip chain.
                texture.SetPixelData(rgba, 0);
                texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                return true;
            }

            return ImageConversion.LoadImage(texture, data.Bytes, markNonReadable: true);
        }

        private static TextureData ReadTexture(IReadOnlyDictionary<string, UnityAsset> assets, string guid)
        {
            if (!assets.TryGetValue(guid, out UnityAsset asset) || asset.BodyFile == null || asset.BodyLength > MaxTextureBytes)
            {
                return null;
            }

            // PSD is reported as unreadable (detailed design 1).
            if (!IsReadableImage(asset.Extension))
            {
                return null;
            }

            YamlNode meta = null;
            try
            {
                meta = asset.MetaText != null ? UnityYaml.ParseSingle(asset.MetaText, UnityYamlLimits.Default) : null;
            }
            catch (UnityYamlException)
            {
                // Without readable settings the image is read as sRGB and repeating, as Unity's defaults.
            }

            (bool linear, TextureWrapMode wrapU, TextureWrapMode wrapV, FilterMode filter) = ImportSettings(meta);
            byte[] bytes = File.ReadAllBytes(asset.BodyFile);
            if (asset.Extension == ".tga")
            {
                // Decoded here, off the main thread; an image that does not decode is left out like a missing one.
                (int Width, int Height, byte[] Rgba)? pixels = TgaImage.Decode(bytes);
                return pixels == null ? null : new TextureData(Path.GetFileNameWithoutExtension(asset.PathName), null, linear, wrapU, wrapV, filter, pixels);
            }

            return new TextureData(Path.GetFileNameWithoutExtension(asset.PathName), bytes, linear, wrapU, wrapV, filter);
        }

        private static TextureWrapMode Wrap(long axis, long both)
        {
            long mode = axis >= 0 ? axis : both;
            switch (mode)
            {
                case 1:
                    return TextureWrapMode.Clamp;
                case 2:
                    return TextureWrapMode.Mirror;
                case 3:
                    return TextureWrapMode.MirrorOnce;
                default:
                    return TextureWrapMode.Repeat;
            }
        }

        private static long Long(YamlNode node, long fallback)
        {
            return node != null && node.TryGetLong(out long value) ? value : fallback;
        }
    }
}
