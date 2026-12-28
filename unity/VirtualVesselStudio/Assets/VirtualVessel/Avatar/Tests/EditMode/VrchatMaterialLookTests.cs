using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The author's materials as lilToon looks (VRChat avatar import detailed design 6.7, 6.9, 6.10).</summary>
    public sealed class VrchatMaterialLookTests
    {
        [Test]
        public void LilToonsBuildOptimization_IsOff_SoAvatarsLoadedAtRuntimeKeepEveryFeature()
        {
            // lilToon's pre-build step turns off every feature no material in the build scenes uses. Avatars come
            // in at runtime, so that would strip outlines, MatCaps and the rest from the player (detailed design 6.10).
#if LILTOON_DISABLE_OPTIMIZATION
            Assert.Pass();
#else
            Assert.Fail("Add LILTOON_DISABLE_OPTIMIZATION to the Standalone scripting define symbols.");
#endif
        }

        [Test]
        public void ALilToonMaterial_KeepsItsVariantAndEveryValue()
        {
            UnityYamlDocument material = Material("efa77a80ca0344749b4f19fdd5891cbe", 2460,
                floats: "    - _ShadowStrength: 0.7\n    - _OutlineWidth: 0.1\n",
                colors: "    - _Color: {r: 1, g: 0.5, b: 0.25, a: 1}\n",
                textures: "    - _MainTex:\n        m_Texture: {fileID: 2800000, guid: aaaa, type: 3}\n        m_Scale: {x: 2, y: 1}\n        m_Offset: {x: 0.5, y: 0}\n");

            MaterialLook look = VrchatMaterialLooks.Read(material, ShaderFamily.LilToon);

            Assert.That(look.Shader, Is.EqualTo(VrchatMaterialLooks.LilToonOutline), "lilToon 2.4.1's outline variant by its GUID");
            Assert.That(look.RenderQueue, Is.EqualTo(2460));
            Assert.That(look.Floats["_ShadowStrength"], Is.EqualTo(0.7f));
            Assert.That(look.Colors["_Color"], Is.EqualTo(new Color(1f, 0.5f, 0.25f, 1f)));
            Assert.That(look.Textures["_MainTex"].Guid, Is.EqualTo("aaaa"));
            Assert.That(look.Textures["_MainTex"].Scale, Is.EqualTo(new Vector2(2f, 1f)));
            Assert.That(look.Textures["_MainTex"].Offset, Is.EqualTo(new Vector2(0.5f, 0f)));
        }

        [Test]
        public void AnUnknownLilToonVariant_TakesItsSavedRenderMode_WithoutAnOutline()
        {
            MaterialLook look = VrchatMaterialLooks.Read(Material("1a97144e4ad27a04aafd70f7b915cedb", -1, floats: "    - _TransparentMode: 2\n    - _OutlineWidth: 0.08\n"), ShaderFamily.LilToon);

            Assert.That(look.Shader, Is.EqualTo(VrchatMaterialLooks.LilToonTransparent));
        }

        [Test]
        public void OtherShaders_KeepTheMainTextureAndColor_AndTheirRenderMode()
        {
            UnityYamlDocument poiyomi = Material("poi", -1,
                floats: "    - _Mode: 1\n    - _Cutoff: 0.4\n    - _Cull: 0\n",
                colors: "    - _Color: {r: 0.5, g: 0.5, b: 0.5, a: 1}\n",
                textures: "    - _MainTex:\n        m_Texture: {fileID: 2800000, guid: bbbb, type: 3}\n        m_Scale: {x: 1, y: 1}\n        m_Offset: {x: 0, y: 0}\n");

            MaterialLook look = VrchatMaterialLooks.Read(poiyomi, ShaderFamily.Poiyomi);

            Assert.That(look.Shader, Is.EqualTo(VrchatMaterialLooks.LilToonCutout));
            Assert.That(look.Floats["_Cutoff"], Is.EqualTo(0.4f));
            Assert.That(look.Floats["_Cull"], Is.EqualTo(0f));
            Assert.That(look.Textures["_MainTex"].Guid, Is.EqualTo("bbbb"));
            Assert.That(look.Textures.Keys, Is.EqualTo(new[] { "_MainTex" }), "only what lilToon can use");

            MaterialLook toonLit = VrchatMaterialLooks.Read(Material("affc81f3d164d734d8f13053effb1c5c", 3000), ShaderFamily.VrchatStandard);
            Assert.That(toonLit.Floats["_UseShadow"], Is.EqualTo(0f), "Toon Lit has no shading");
            Assert.That(toonLit.Shader, Is.EqualTo(VrchatMaterialLooks.LilToonTransparent), "by its render queue");
        }

        [Test]
        public void AUnityChanToonMaterial_IsKnownByItsSteps_AndKeepsItsShadesStepsAndOutline()
        {
            // Unity-chan's hair: UTS2, whose shader is not in the package.
            UnityYamlDocument hair = Material("be891319084e9d147b09d89e80ce60e0", -1,
                floats: "    - _BaseColor_Step: 0.6\n    - _BaseShade_Feather: 0.02\n    - _ShadeColor_Step: 0.3\n    - _1st2nd_Shades_Feather: 0.05\n" +
                    "    - _Outline_Width: 0.5\n    - _CullMode: 0\n    - _Use_BaseAs1st: 0\n",
                colors: "    - _BaseColor: {r: 1, g: 0.9, b: 0.8, a: 1}\n    - _1st_ShadeColor: {r: 0.8, g: 0.6, b: 0.5, a: 0.5}\n" +
                    "    - _2nd_ShadeColor: {r: 0.5, g: 0.3, b: 0.2, a: 1}\n    - _Outline_Color: {r: 0.2, g: 0.1, b: 0, a: 0}\n",
                textures: "    - _MainTex:\n        m_Texture: {fileID: 2800000, guid: cccc, type: 3}\n        m_Scale: {x: 1, y: 1}\n        m_Offset: {x: 0, y: 0}\n");

            Assert.That(ShaderFamilies.Classify(hair, null), Is.EqualTo(ShaderFamily.UnityChanToon));
            Assert.That(ShaderFamilies.Reported(AvatarImportTopic.MaterialsApproximate), Does.Contain(ShaderFamily.UnityChanToon));

            MaterialLook look = VrchatMaterialLooks.Read(hair, ShaderFamily.UnityChanToon);

            Assert.That(look.Shader, Is.EqualTo(VrchatMaterialLooks.LilToonOutline));
            Assert.That(look.Textures["_MainTex"].Guid, Is.EqualTo("cccc"));
            Assert.That(look.Colors["_Color"], Is.EqualTo(new Color(1f, 0.9f, 0.8f, 1f)));
            Assert.That(look.Floats["_ShadowBorder"], Is.EqualTo(0.6f));
            Assert.That(look.Floats["_ShadowBlur"], Is.EqualTo(0.02f));
            Assert.That(look.Floats["_Shadow2ndBorder"], Is.EqualTo(0.3f));
            Assert.That(look.Floats["_ShadowMainStrength"], Is.EqualTo(0f), "the shade is its own color, not over the main texture");
            Assert.That(look.Colors["_ShadowColor"], Is.EqualTo(new Color(0.8f, 0.6f, 0.5f, 1f)), "lilToon reads alpha as strength");
            Assert.That(look.Colors["_Shadow2ndColor"], Is.EqualTo(new Color(0.5f, 0.3f, 0.2f, 1f)));
            Assert.That(look.Floats["_OutlineWidth"], Is.EqualTo(0.05f).Within(1e-6f), "millimeters to centimeters");
            Assert.That(look.Colors["_OutlineColor"].a, Is.EqualTo(1f));
            Assert.That(look.Floats["_Cull"], Is.EqualTo(0f));
        }

        [TestCase("Transparent", 3f, 2001, 2)]
        [TestCase("TransparentCutout", 9f, 2460, 1)]
        [TestCase(null, 0f, 3000, 2)]
        [TestCase(null, 3f, 2460, 1)]
        [TestCase(null, 1f, -1, 1)]
        [TestCase(null, 3f, -1, 2)]
        [TestCase(null, 0f, -1, 0)]
        public void RenderMode_TheTagFirst_ThenTheQueue_ThenTheMode(string renderType, float mode, int queue, int expected)
        {
            // The first two are avatar C's lashes and shirt (Poiyomi).
            var floats = new System.Collections.Generic.Dictionary<string, float> { ["_Mode"] = mode };
            Assert.That(VrchatMaterialLooks.RenderMode(ShaderFamily.Poiyomi, renderType, floats, queue), Is.EqualTo(expected));
        }

        [Test]
        public void ImportSettings_NormalMapsAndSrgbOffAreLinear_AndWrapAndFilterAreRead()
        {
            YamlNode normal = UnityYaml.ParseSingle(
                "TextureImporter:\n  textureType: 1\n  textureSettings:\n    filterMode: 0\n    wrapU: 1\n    wrapV: 2\n", UnityYamlLimits.Default);
            YamlNode mask = UnityYaml.ParseSingle("TextureImporter:\n  sRGBTexture: 0\n", UnityYamlLimits.Default);

            Assert.That(VrchatLook.ImportSettings(normal), Is.EqualTo((true, TextureWrapMode.Clamp, TextureWrapMode.Mirror, FilterMode.Point)));
            Assert.That(VrchatLook.ImportSettings(mask).Linear, Is.True);
            Assert.That(VrchatLook.ImportSettings(null), Is.EqualTo((false, TextureWrapMode.Repeat, TextureWrapMode.Repeat, FilterMode.Bilinear)), "Unity's defaults");
        }

        private static UnityYamlDocument Material(string shaderGuid, int queue, string floats = "", string colors = "", string textures = "")
        {
            string text =
                "--- !u!21 &2100000\n" +
                "Material:\n" +
                "  m_Name: Test\n" +
                "  m_Shader: {fileID: 4800000, guid: " + shaderGuid + ", type: 3}\n" +
                "  m_CustomRenderQueue: " + queue + "\n" +
                "  m_SavedProperties:\n" +
                (textures.Length > 0 ? "    m_TexEnvs:\n" + textures : "    m_TexEnvs: []\n") +
                (floats.Length > 0 ? "    m_Floats:\n" + floats : "    m_Floats: []\n") +
                (colors.Length > 0 ? "    m_Colors:\n" + colors : "    m_Colors: []\n");
            return UnityYaml.Parse(text, UnityYamlLimits.Default).Single(d => d.ClassId == 21);
        }
    }
}
