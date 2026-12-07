using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The look of the avatar in use (setup.md 5; VRChat avatar import detailed design 7.1): a material's shader and,
    /// for lilToon, its shadow, outline, and rim light, with a way back to the author's; and which of its meshes
    /// show. Each section shows only when the avatar offers it.
    /// </summary>
    public sealed class AvatarLookView : VisualElement
    {
        public const string UssClass = "vv-avatar-look";
        public const string MeshRowClass = UssClass + "__mesh";
        public const string ResetRowClass = UssClass + "__reset";

        // The sliders run in percent, in steps of 5.
        private const float PercentPerUnit = 100f;

        private static readonly AvatarShaderChoice[] s_shaders = { AvatarShaderChoice.Toon, AvatarShaderChoice.Lit, AvatarShaderChoice.SimpleLit, AvatarShaderChoice.Unlit };
        private static readonly string[] s_shaderKeys = { AvatarStrings.ShaderToon, AvatarStrings.ShaderLit, AvatarStrings.ShaderSimpleLit, AvatarStrings.ShaderUnlit };

        private readonly IAvatarService _avatars;
        private readonly VisualElement _look;
        private readonly VisualElement _toonControls;
        private readonly VisualElement _meshes;
        private readonly VisualElement _meshRows;
        private readonly Dictionary<string, SwitchToggle> _meshToggles = new Dictionary<string, SwitchToggle>();
        private IReadOnlyList<AvatarMaterialState> _materials = Array.Empty<AvatarMaterialState>();

        public AvatarLookView(IAvatarService avatars)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            AddToClassList(UssClass);

            _look = AvatarAdjustmentsView.Section(AvatarStrings.Appearance, AvatarStrings.AppearanceHelp);
            Material = Ui.Select(null);
            Material.RegisterValueChangedCallback(_ => ShowMaterial());
            _look.Add(Ui.ControlRow(AvatarStrings.AppearanceMaterial, Material));
            Shader = Ui.Select(null);
            Shader.SetChoices(s_shaders.Select((s, i) => SelectChoice.FromKey(MaterialLookOverride.ShaderName(s), s_shaderKeys[i])));
            Shader.RegisterValueChangedCallback(evt => Change(o => o.Shader = evt.newValue));
            _look.Add(Ui.ControlRow(AvatarStrings.AppearanceShader, Shader, helpKey: AvatarStrings.AppearanceShaderHelp));

            _toonControls = new VisualElement();
            Shadow = Slider(AvatarStrings.AppearanceShadow, AvatarStrings.AppearanceShadowHelp, v => Change(o => o.ShadowStrength = v));
            Outline = Slider(AvatarStrings.AppearanceOutline, AvatarStrings.AppearanceOutlineHelp, v => Change(o => o.OutlineWidth = v));
            Rim = Slider(AvatarStrings.AppearanceRim, AvatarStrings.AppearanceRimHelp, v => Change(o => o.RimStrength = v));
            _toonControls.Add(Shadow);
            _toonControls.Add(Outline);
            _toonControls.Add(Rim);
            _look.Add(_toonControls);

            Reset = Ui.Button(AvatarStrings.AppearanceReset).WithTooltip(AvatarStrings.AppearanceResetHelp);
            Reset.clicked += () =>
            {
                if (Selected is AvatarMaterialState selected)
                {
                    _avatars.SetMaterialLook(selected.Key, null);
                }
            };
            var resetRow = new VisualElement();
            resetRow.AddToClassList(ResetRowClass);
            resetRow.Add(Reset);
            _look.Add(resetRow);
            Add(_look);

            _meshes = AvatarAdjustmentsView.Section(AvatarStrings.Meshes, AvatarStrings.MeshesHelp);
            _meshRows = new VisualElement();
            _meshes.Add(_meshRows);
            Add(_meshes);
            Show(null);
        }

        public SelectField Material { get; }

        public SelectField Shader { get; }

        public ValueSlider Shadow { get; }

        public ValueSlider Outline { get; }

        public ValueSlider Rim { get; }

        public ActionButton Reset { get; }

        /// <summary>The show-or-hide switch of each mesh, by its path, for tests.</summary>
        public IReadOnlyDictionary<string, SwitchToggle> MeshToggles => _meshToggles;

        private AvatarMaterialState Selected => _materials.FirstOrDefault(m => m.Key == Material.value);

        /// <summary>Shows what <paramref name="adjustments"/> offers; nothing for null (no avatar on the stream).</summary>
        public void Show(AvatarAdjustments adjustments)
        {
            _materials = adjustments?.Materials ?? Array.Empty<AvatarMaterialState>();
            _look.style.display = _materials.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_materials.Count > 0)
            {
                string kept = _materials.Any(m => m.Key == Material.value) ? Material.value : _materials[0].Key;

                // Material names are the author's and are not translated.
                Material.SetChoices(_materials.Select(m => SelectChoice.FromText(m.Key, m.Name)));
                Material.SetValueWithoutNotify(kept);
                ShowMaterial();
            }

            IReadOnlyList<AvatarMeshState> meshes = adjustments?.Meshes ?? Array.Empty<AvatarMeshState>();
            _meshes.style.display = meshes.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (meshes.Count != _meshToggles.Count || meshes.Any(m => !_meshToggles.ContainsKey(m.Path)))
            {
                _meshRows.Clear();
                _meshToggles.Clear();
                foreach (AvatarMeshState mesh in meshes)
                {
                    _meshRows.Add(MeshRow(mesh));
                }
            }

            foreach (AvatarMeshState mesh in meshes)
            {
                _meshToggles[mesh.Path].SetValueWithoutNotify(mesh.Shown);
            }
        }

        private void ShowMaterial()
        {
            if (!(Selected is AvatarMaterialState state))
            {
                return;
            }

            Shader.SetValueWithoutNotify(MaterialLookOverride.ShaderName(state.Shader));
            _toonControls.style.display = state.Shader == AvatarShaderChoice.Toon ? DisplayStyle.Flex : DisplayStyle.None;
            Shadow.SetValueWithoutNotify(state.ShadowStrength * PercentPerUnit);
            Outline.SetValueWithoutNotify(state.OutlineWidth * PercentPerUnit);
            Rim.SetValueWithoutNotify(state.RimStrength * PercentPerUnit);
            Reset.SetEnabled(state.Changed);
        }

        /// <summary>Sends the selected material's values with one changed; the others keep what is shown.</summary>
        private void Change(Action<MaterialLookOverride> change)
        {
            if (!(Selected is AvatarMaterialState state))
            {
                return;
            }

            var next = new MaterialLookOverride
            {
                Shader = MaterialLookOverride.ShaderName(state.Shader),
                ShadowStrength = state.ShadowStrength,
                OutlineWidth = state.OutlineWidth,
                RimStrength = state.RimStrength,
            };
            change(next);
            _avatars.SetMaterialLook(state.Key, next);
        }

        private VisualElement MeshRow(AvatarMeshState mesh)
        {
            var row = new VisualElement();
            row.AddToClassList(MeshRowClass);

            // The mesh's name is the author's, shown as written.
            var name = new Label(mesh.Name) { enableRichText = false };
            name.AddToClassList("vv-text-body");
            row.Add(name);
            var toggle = new SwitchToggle();
            string path = mesh.Path;
            toggle.RegisterValueChangedCallback(evt => _avatars.SetMeshShown(path, evt.newValue));
            row.Add(toggle);
            _meshToggles[mesh.Path] = toggle;
            return row;
        }

        private ValueSlider Slider(string labelKey, string helpKey, Action<float> changed)
        {
            ValueSlider slider = Ui.Slider(labelKey, 0f, PercentPerUnit, "%");
            slider.HelpKey = helpKey;
            slider.Step = 5f;
            slider.RegisterValueChangedCallback(evt => changed(evt.newValue / PercentPerUnit));
            return slider;
        }
    }
}
