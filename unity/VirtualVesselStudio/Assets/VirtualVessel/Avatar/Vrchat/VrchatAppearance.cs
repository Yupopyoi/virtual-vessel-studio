using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// The user's changes to a VRChat avatar's look (VRChat avatar import detailed design 7.1): per material, the
    /// shader (lilToon or one of URP's) and lilToon's shadow, outline, and rim light; per mesh, whether it shows.
    /// The author's lilToon material is kept, so going back to it is exact. Main thread only.
    /// </summary>
    internal sealed class VrchatAppearance : IAvatarAppearance
    {
        private const string UrpLit = "Universal Render Pipeline/Lit";
        private const string UrpSimpleLit = "Universal Render Pipeline/Simple Lit";
        private const string UrpUnlit = "Universal Render Pipeline/Unlit";

        private readonly List<Entry> _materials = new List<Entry>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly IReadOnlyDictionary<string, Texture2D> _textures;
        private readonly Func<string, Shader> _findShader;
        private readonly List<Object> _created;
        private bool _visible = true;

        public VrchatAppearance(
            Transform root,
            IReadOnlyDictionary<string, Material> materials,
            IReadOnlyDictionary<string, MaterialLook> looks,
            IReadOnlyDictionary<string, Texture2D> textures,
            Func<string, Shader> findShader,
            List<Object> created)
        {
            _textures = textures;
            _findShader = findShader;
            _created = created;
            var byMaterial = new Dictionary<Material, Entry>();
            foreach (KeyValuePair<string, Material> pair in materials)
            {
                if (pair.Value != null && looks.TryGetValue(pair.Key, out MaterialLook look) && !byMaterial.ContainsKey(pair.Value))
                {
                    var entry = new Entry { Key = pair.Key, Look = look, Author = pair.Value, AuthorShader = pair.Value.shader, Defaults = Defaults(look) };
                    byMaterial.Add(pair.Value, entry);
                    _materials.Add(entry);
                }
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = renderer.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] != null && byMaterial.TryGetValue(shared[i], out Entry entry))
                    {
                        entry.Slots.Add((renderer, i));
                    }
                }

                // What the prefab shows is the default; a hidden object is shown by activating it.
                _meshes.Add(new Mesh
                {
                    Path = PathOf(renderer.transform, root),
                    Renderer = renderer,
                    PrefabShown = renderer.enabled && renderer.gameObject.activeInHierarchy,
                    WasActive = renderer.gameObject.activeSelf,
                });
            }

            _materials.Sort((a, b) => string.CompareOrdinal(a.Look.Name, b.Look.Name));
            foreach (Mesh mesh in _meshes)
            {
                mesh.Shown = mesh.PrefabShown;
            }
        }

        public IReadOnlyList<AvatarMaterialState> Materials => _materials.Select(State).ToList();

        public IReadOnlyList<AvatarMeshState> Meshes => _meshes.Select(m => new AvatarMeshState(m.Path, m.Renderer != null ? m.Renderer.name : m.Path, m.Shown)).ToList();

        /// <summary>
        /// The author's values as the controls show them: shadow strength (0 when lilToon's shadow is off), outline
        /// width (0 without an outline variant), and rim light (its color's alpha, 0 when off). Pure.
        /// </summary>
        public static (float Shadow, float Outline, float Rim) Defaults(MaterialLook look)
        {
            bool shadow = look.Floats.TryGetValue("_UseShadow", out float useShadow) && useShadow > 0f;
            float strength = look.Floats.TryGetValue("_ShadowStrength", out float s) ? s : 1f;
            bool outline = look.Shader.Contains("Outline");
            float width = look.Floats.TryGetValue("_OutlineWidth", out float w) ? w : 0.08f;
            bool rim = look.Floats.TryGetValue("_UseRim", out float useRim) && useRim > 0f;
            float rimAlpha = look.Colors.TryGetValue("_RimColor", out Color rimColor) ? rimColor.a : 1f;
            return (shadow ? Mathf.Clamp01(strength) : 0f, outline ? Mathf.Clamp01(width) : 0f, rim ? Mathf.Clamp01(rimAlpha) : 0f);
        }

        /// <summary>
        /// The lilToon shader for a look with or without an outline, keeping its render mode (opaque, cutout,
        /// transparent). Pure.
        /// </summary>
        public static string ToonShader(string authorShader, bool outline)
        {
            int mode = authorShader.Contains("Transparent") ? 2 : authorShader.Contains("Cutout") ? 1 : 0;
            return VrchatMaterialLooks.ShaderFor(mode, outline);
        }

        public void SetMaterial(string key, MaterialLookOverride change)
        {
            Entry entry = _materials.FirstOrDefault(e => e.Key == key);
            if (entry == null)
            {
                return;
            }

            entry.Change = MaterialLookOverride.Normalized(change);
            Apply(entry);
        }

        public void SetMeshShown(string path, bool shown)
        {
            Mesh mesh = _meshes.FirstOrDefault(m => m.Path == path);
            if (mesh == null || mesh.Renderer == null)
            {
                return;
            }

            mesh.Shown = shown;
            ShowMesh(mesh);
        }

        /// <summary>Shows or hides the whole avatar, each mesh as chosen.</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            foreach (Mesh mesh in _meshes)
            {
                ShowMesh(mesh);
            }
        }

        private void ShowMesh(Mesh mesh)
        {
            if (mesh.Renderer == null)
            {
                return;
            }

            // An object the prefab left inactive becomes active when shown, and goes back when hidden again.
            mesh.Renderer.gameObject.SetActive(mesh.Shown || mesh.WasActive);
            mesh.Renderer.enabled = _visible && mesh.Shown;
        }

        private AvatarMaterialState State(Entry entry)
        {
            MaterialLookOverride change = entry.Change;
            (float shadow, float outline, float rim) = entry.Defaults;
            return new AvatarMaterialState(
                entry.Key,
                entry.Look.Name,
                MaterialLookOverride.ShaderOf(change?.Shader) ?? AvatarShaderChoice.Toon,
                change?.ShadowStrength ?? shadow,
                change?.OutlineWidth ?? outline,
                change?.RimStrength ?? rim,
                change != null);
        }

        private void Apply(Entry entry)
        {
            AvatarMaterialState state = State(entry);
            Material material = state.Shader == AvatarShaderChoice.Toon ? Toon(entry, state) : Urp(entry, state.Shader);
            foreach ((Renderer renderer, int slot) in entry.Slots)
            {
                if (renderer == null)
                {
                    continue;
                }

                Material[] shared = renderer.sharedMaterials;
                if (slot < shared.Length)
                {
                    shared[slot] = material;
                    renderer.sharedMaterials = shared;
                }
            }
        }

        /// <summary>The author's lilToon material with the controls' values; the outline variant follows the width.</summary>
        private Material Toon(Entry entry, AvatarMaterialState state)
        {
            Material material = entry.Author;
            Shader shader = entry.Change?.OutlineWidth is float width
                ? _findShader(ToonShader(entry.Look.Shader, width > 0f))
                : entry.AuthorShader;
            if (shader != null && material.shader != shader)
            {
                int queue = material.renderQueue;
                material.shader = shader;
                material.renderQueue = queue;
            }

            Set(material, "_UseShadow", state.ShadowStrength > 0f ? 1f : 0f);
            Set(material, "_ShadowStrength", state.ShadowStrength);
            Set(material, "_OutlineWidth", state.OutlineWidth);
            Set(material, "_UseRim", state.RimStrength > 0f ? 1f : 0f);
            if (material.HasProperty("_RimColor"))
            {
                Color rim = material.GetColor("_RimColor");
                rim.a = state.RimStrength;
                material.SetColor("_RimColor", rim);
            }

            return material;
        }

        /// <summary>A URP material with the look's main image, color, and render mode, made once per shader.</summary>
        private Material Urp(Entry entry, AvatarShaderChoice choice)
        {
            if (entry.Urp.TryGetValue(choice, out Material made))
            {
                return made;
            }

            Shader shader = _findShader(choice == AvatarShaderChoice.Lit ? UrpLit : choice == AvatarShaderChoice.SimpleLit ? UrpSimpleLit : UrpUnlit);
            if (shader == null)
            {
                return entry.Author;
            }

            var material = new Material(shader) { name = entry.Look.Name + " (" + choice + ")" };
            _created.Add(material);
            MaterialLook look = entry.Look;
            Color color = look.Colors.TryGetValue("_Color", out Color c) ? c : Color.white;
            material.SetColor("_BaseColor", color);
            if (look.Textures.TryGetValue("_MainTex", out TextureSlot main) && main.Guid != null && _textures.TryGetValue(main.Guid, out Texture2D texture))
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", main.Scale);
                material.SetTextureOffset("_BaseMap", main.Offset);
            }

            if (look.Floats.TryGetValue("_Cull", out float cull))
            {
                Set(material, "_Cull", cull);
            }

            int mode = look.Shader.Contains("Transparent") ? 2 : look.Shader.Contains("Cutout") ? 1 : 0;
            if (mode == 1)
            {
                Set(material, "_AlphaClip", 1f);
                Set(material, "_Cutoff", look.Floats.TryGetValue("_Cutoff", out float cutoff) ? cutoff : 0.5f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (mode == 2)
            {
                Set(material, "_Surface", 1f);
                Set(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
                Set(material, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                Set(material, "_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }

            entry.Urp[choice] = material;
            return material;
        }

        private static void Set(Material material, string name, float value)
        {
            if (material.HasProperty(name))
            {
                material.SetFloat(name, value);
            }
        }

        private static string PathOf(Transform transform, Transform root)
        {
            var names = new List<string>();
            for (Transform t = transform; t != null && t != root; t = t.parent)
            {
                names.Insert(0, t.name);
            }

            return string.Join("/", names);
        }

        private sealed class Entry
        {
            public string Key;
            public MaterialLook Look;
            public Material Author;
            public Shader AuthorShader;
            public (float Shadow, float Outline, float Rim) Defaults;
            public MaterialLookOverride Change;
            public List<(Renderer Renderer, int Slot)> Slots = new List<(Renderer, int)>();
            public Dictionary<AvatarShaderChoice, Material> Urp = new Dictionary<AvatarShaderChoice, Material>();
        }

        private sealed class Mesh
        {
            public string Path;
            public Renderer Renderer;
            public bool PrefabShown;
            public bool WasActive;
            public bool Shown;
        }
    }
}
