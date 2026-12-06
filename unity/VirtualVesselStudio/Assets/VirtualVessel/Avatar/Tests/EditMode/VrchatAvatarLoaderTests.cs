using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using static VirtualVessel.Avatar.Tests.TestPackages;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// A whole VRChat avatar loaded from a self-made package around the test FBX (VRChat avatar import
    /// detailed design 8.2): the prefab's changes, the look drawn with lilToon, and the normalized skeleton.
    /// </summary>
    public sealed class VrchatAvatarLoaderTests
    {
        internal const string ModelGuid = "a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";
        internal const string PrefabGuid = "b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2";
        internal const string ClothGuid = "c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3";
        internal const string SkinGuid = "d4d4d4d4d4d4d4d4d4d4d4d4d4d4d4d4";
        internal const string TextureGuid = "e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5";
        private const string SmileClipGuid = "f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6";
        private const string SmileOffClipGuid = "a7a7a7a7a7a7a7a7a7a7a7a7a7a7a7a7";

        // Node, parent, and Unity's Humanoid name for the bones of the test rig.
        private static readonly string[][] s_bones =
        {
            new[] { "Armature", "test-rig(Clone)", null },
            new[] { "Hips", "Armature", "Hips" },
            new[] { "Spine", "Hips", "Spine" },
            new[] { "Chest", "Spine", "Chest" },
            new[] { "Neck", "Chest", "Neck" },
            new[] { "Head", "Neck", "Head" },
            new[] { "UpperArm.L", "Chest", "LeftUpperArm" },
            new[] { "LowerArm.L", "UpperArm.L", "LeftLowerArm" },
            new[] { "Hand.L", "LowerArm.L", "LeftHand" },
            new[] { "UpperArm.R", "Chest", "RightUpperArm" },
            new[] { "LowerArm.R", "UpperArm.R", "RightLowerArm" },
            new[] { "Hand.R", "LowerArm.R", "RightHand" },
        };

        private string _folder;
        private string _package;

        internal static string Fbx => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx"));

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-vrchat-loader-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            var texture = new Texture2D(4, 4);
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);

            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Rig/test-rig.fbx", ModelMeta(), File.ReadAllBytes(Fbx)));
            entries.AddRange(Asset(PrefabGuid, "Assets/Rig/Test Avatar.prefab", "guid: " + PrefabGuid, AvatarPrefab()));
            entries.AddRange(Asset(ClothGuid, "Assets/Rig/Cloth.mat", "guid: " + ClothGuid, Material("Cloth", null, "{r: 0.2, g: 0.4, b: 0.8, a: 1}")));
            entries.AddRange(Asset(SkinGuid, "Assets/Rig/Skin.mat", "guid: " + SkinGuid, Material("Skin", TextureGuid, "{r: 1, g: 1, b: 1, a: 1}")));
            entries.AddRange(Asset(TextureGuid, "Assets/Rig/Skin.png", "guid: " + TextureGuid, png));
            entries.AddRange(Asset(SmileClipGuid, "Assets/Rig/Face/smile.anim", "guid: " + SmileClipGuid, Clip("smile", 80f)));
            entries.AddRange(Asset(SmileOffClipGuid, "Assets/Rig/Face/smile_off.anim", "guid: " + SmileOffClipGuid, Clip("smile_off", 0f)));
            _package = Path.Combine(_folder, "test-avatar.unitypackage");
            File.WriteAllBytes(_package, Package(entries));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public async Task LoadAsync_BuildsTheAvatarAsThePrefabDescribesIt()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);

            Transform root = model.Root;
            var body = root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            Assert.That(model.Info.Name, Is.EqualTo("Test Avatar"));
            Assert.That(model.Info.Format, Is.EqualTo("vrchat"));
            Assert.That(root.Find("Armature/Hips/Spine/Chest/Neck/Head/Prop").gameObject.activeSelf, Is.False, "the prefab hides Prop");
            Assert.That(((Vector4)body.sharedMaterials[0].color - new Vector4(0.2f, 0.4f, 0.8f, 1f)).magnitude, Is.LessThan(1e-3f), "Cloth through the model's remap");
            Assert.That(body.sharedMaterials[1].mainTexture, Is.Not.Null, "Skin through the prefab's slot, with its texture");
            Assert.That(body.sharedMaterials[0].shader.name, Is.EqualTo("lilToon"), "drawn with lilToon, from the shader catalog");
            Assert.That(body.sharedMaterials[0].GetFloat("_ShadowStrength"), Is.EqualTo(0.3f).Within(1e-5f), "Unity's Standard shader: a weak shadow");
            Assert.That(body.enabled, Is.False, "hidden until placed");

            model.SetVisible(true);

            Assert.That(body.enabled, Is.True);
            Assert.That(Directory.Exists(Path.Combine(_folder, "temp")) ? Directory.GetDirectories(Path.Combine(_folder, "temp")) : new string[0], Is.Empty, "the extracted files are gone");
        }

        [Test]
        public async Task LoadAsync_StartsInTheTPoseOfTheMetaAndRotatesFromIt()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            Transform lowerArm = model.Root.Find("Armature/Hips/Spine/Chest/UpperArm.L/LowerArm.L");

            // The file has the arm 30 degrees down; the .meta's T pose has it level.
            Assert.That(Vector3.Distance(lowerArm.position, new Vector3(-0.30f, 1.40f, 0f)), Is.LessThan(1e-4f), $"T pose, at {lowerArm.position}");

            model.Rig.SetRotation(AvatarBone.LeftUpperArm, Quaternion.AngleAxis(30f, Vector3.forward));
            model.Apply();

            var lowered = new Vector3(-(0.05f + 0.25f * Mathf.Cos(Mathf.PI / 6f)), 1.40f - 0.125f, 0f);
            Assert.That(Vector3.Distance(lowerArm.position, lowered), Is.LessThan(1e-4f), $"lowered, at {lowerArm.position}");
            Assert.That(model.Rig.BoneLength(AvatarBone.LeftUpperArm), Is.EqualTo(0.25f).Within(1e-4f));
        }

        [Test]
        public async Task LoadAsync_MovesTheMouthBlinkAndExpressionsFromThePrefabsValues()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            var body = model.Root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            IAvatarExpressions expressions = model.Expressions;

            Assert.That(expressions.Has(AvatarExpression.Aa) && expressions.Has(AvatarExpression.Blink) && expressions.Has(AvatarExpression.Happy), Is.True);
            Assert.That(expressions.Has(AvatarExpression.Ih), Is.False, "the descriptor names no shape for it");
            Assert.That(body.GetBlendShapeWeight(0), Is.EqualTo(20f), "the prefab's Smile value");

            expressions.SetWeight(AvatarExpression.Happy, 0.5f);
            expressions.SetWeight(AvatarExpression.Blink, 1f);
            model.Apply();

            Assert.That(body.GetBlendShapeWeight(0), Is.EqualTo(50f).Within(1e-3f), "half way from the prefab's 20 to the clip's 80; not smile_off");
            Assert.That(body.GetBlendShapeWeight(1), Is.EqualTo(100f).Within(1e-3f), "Blink, by the descriptor's eyelid index");

            expressions.SetWeight(AvatarExpression.Happy, 0f);
            expressions.SetWeight(AvatarExpression.Blink, 0f);
            expressions.SetWeight(AvatarExpression.Aa, 1f);
            model.Apply();

            Assert.That(body.GetBlendShapeWeight(0), Is.EqualTo(100f).Within(1e-3f), "Aa is Smile in the descriptor");
            Assert.That(body.GetBlendShapeWeight(1), Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public async Task ExpressionClips_CanBeChosen_AndAShapeNoLongerUsedGoesBackToThePrefabsValue()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            var body = model.Root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            var choices = (IAvatarExpressionChoices)model.Expressions;

            Assert.That(choices.Clips, Is.EqualTo(new[] { "smile", "smile_off" }));
            Assert.That(choices.ClipOf(AvatarExpression.Happy), Is.EqualTo("smile"), "guessed from the name");
            Assert.That(choices.ClipOf(AvatarExpression.Sad), Is.Null);

            choices.SetClip(AvatarExpression.Happy, "smile_off");
            model.Expressions.SetWeight(AvatarExpression.Happy, 1f);
            model.Apply();
            Assert.That(body.GetBlendShapeWeight(0), Is.EqualTo(0f).Within(1e-3f), "smile_off sets Smile to 0");

            choices.SetClip(AvatarExpression.Happy, null);
            Assert.That(model.Expressions.Has(AvatarExpression.Happy), Is.False);
            model.Expressions.SetWeight(AvatarExpression.Aa, 0f);
            model.Apply();
            Assert.That(body.GetBlendShapeWeight(0), Is.EqualTo(20f).Within(1e-3f), "back to the prefab's value");

            choices.SetClip(AvatarExpression.Happy, "no such clip");
            Assert.That(choices.ClipOf(AvatarExpression.Happy), Is.Null);
        }

        [Test]
        public async Task LoadAsync_TurnsTheDescriptorsEyesByItsRotations()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);

            // The test rig has no eyes; the descriptor names the two Hair nodes as eyes.
            Transform left = model.Root.Find("Armature/Hips/Spine/Chest/Neck/Head/Hair");
            Transform right = model.Root.Find("Armature/Hips/Spine/Chest/Neck/Head/Hair 1");
            model.Expressions.SetLook(1f, 0f);
            model.Apply();

            Assert.That(Quaternion.Angle(left.localRotation, Quaternion.AngleAxis(30f, Vector3.up)), Is.LessThan(0.01f), "fully to the avatar's right");
            Assert.That(Quaternion.Angle(right.localRotation, Quaternion.AngleAxis(30f, Vector3.up)), Is.LessThan(0.01f));

            model.Expressions.SetLook(0f, -0.5f);
            model.Apply();

            Assert.That(Quaternion.Angle(left.localRotation, Quaternion.AngleAxis(5f, Vector3.right)), Is.LessThan(0.01f), "half way down");
        }

        [Test]
        public async Task LoadAsync_RunsThePhysBones_WithTheirEndpointsAndTheCollidersThePrefabAdds()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            SpringBoneChains springs = ((VrchatAvatarModel)model).Springs;
            Transform head = model.Root.Find("Armature/Hips/Spine/Chest/Neck/Head");
            Transform prop = head.Find("Prop");

            Assert.That(springs.SpringCount, Is.EqualTo(1), springs.Summary);
            Assert.That(springs.Summary, Does.Contain("1 colliders"));
            Assert.That(prop.Find("Prop_end").localPosition, Is.EqualTo(new Vector3(0f, 0.05f, 0f)), "the endpoint, so the leaf moves");
            Assert.That(head.Find("HeadCollider").localPosition, Is.EqualTo(new Vector3(0f, 0.1f, 0f)), "the prefab's collider object under the head");

            // Gravity pulls Prop, which points up from the head, away from its rest direction.
            Quaternion rest = prop.localRotation;
            for (int i = 0; i < 30; i++)
            {
                springs.Process(1f / 60f);
            }

            Assert.That(Quaternion.Angle(prop.localRotation, rest), Is.GreaterThan(1f));
        }

        [Test]
        public async Task Appearance_SwitchesShadersAndToonValues_AndGoesBackToTheAuthors()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            var appearance = (IAvatarAppearance)model;
            var body = model.Root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            AvatarMaterialState cloth = appearance.Materials.Single(m => m.Name == "Cloth");

            Assert.That(cloth.Shader, Is.EqualTo(AvatarShaderChoice.Toon));
            Assert.That(cloth.ShadowStrength, Is.EqualTo(0.3f).Within(1e-5f), "Unity's Standard material: a weak shadow");
            Assert.That(cloth.Changed, Is.False);

            appearance.SetMaterial(cloth.Key, new MaterialLookOverride { Shader = "unlit" });
            Assert.That(body.sharedMaterials[0].shader.name, Is.EqualTo("Universal Render Pipeline/Unlit"));
            Assert.That(((Vector4)body.sharedMaterials[0].GetColor("_BaseColor") - new Vector4(0.2f, 0.4f, 0.8f, 1f)).magnitude, Is.LessThan(1e-3f), "the color carries over");

            appearance.SetMaterial(cloth.Key, new MaterialLookOverride { Shader = "toon", ShadowStrength = 0.8f, OutlineWidth = 0.1f, RimStrength = 0.5f });
            Material toon = body.sharedMaterials[0];
            Assert.That(toon.shader.name, Is.EqualTo("Hidden/lilToonOutline"), "an outline needs the outline variant");
            Assert.That(toon.GetFloat("_ShadowStrength"), Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(toon.GetColor("_RimColor").a, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(appearance.Materials.Single(m => m.Key == cloth.Key).Changed, Is.True);

            appearance.SetMaterial(cloth.Key, null);
            Assert.That(body.sharedMaterials[0].shader.name, Is.EqualTo("lilToon"), "back to the author's variant");
            Assert.That(appearance.Materials.Single(m => m.Key == cloth.Key).ShadowStrength, Is.EqualTo(0.3f).Within(1e-5f));
        }

        [Test]
        public async Task Meshes_ShowAsThePrefabDoes_AndTheUserCanShowAHiddenOne()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            using IAvatarModel model = await loader.LoadAsync(_package, CancellationToken.None);
            var appearance = (IAvatarAppearance)model;
            Renderer prop = model.Root.Find("Armature/Hips/Spine/Chest/Neck/Head/Prop").GetComponent<Renderer>();

            Assert.That(appearance.Meshes.Single(m => m.Name == "Prop").Shown, Is.False, "the prefab hides it");
            Assert.That(appearance.Meshes.Single(m => m.Name == "Body").Shown, Is.True);

            model.SetVisible(true);
            appearance.SetMeshShown(appearance.Meshes.Single(m => m.Name == "Prop").Path, true);
            Assert.That(prop.gameObject.activeInHierarchy && prop.enabled, Is.True);

            model.SetVisible(false);
            Assert.That(prop.enabled, Is.False, "hidden with the avatar");
            appearance.SetMeshShown(appearance.Meshes.Single(m => m.Name == "Prop").Path, false);
            Assert.That(prop.gameObject.activeSelf, Is.False, "inactive again, as the prefab left it");
        }

        [Test]
        public async Task Variants_ListThePackagesAvatars_AndTheInfoCarriesTheReport()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            IReadOnlyList<AvatarCandidate> variants = await loader.FindVariantsAsync(_package, CancellationToken.None);

            Assert.That(variants.Select(v => v.Id), Is.EqualTo(new[] { PrefabGuid }));
            Assert.That(variants[0].Report.Usable, Is.True);

            using IAvatarModel model = await loader.LoadAsync(_package, PrefabGuid, CancellationToken.None);
            Assert.That(model.Info.Report, Is.Not.Null, "shown before registering");
            Assert.That(model.Info.Report.Readable.Any(f => f.Topic == AvatarImportTopic.HumanBones), Is.True);
            Assert.That(Directory.Exists(Path.Combine(_folder, "temp")) ? Directory.GetDirectories(Path.Combine(_folder, "temp")) : new string[0], Is.Empty);
        }

        [Test]
        public void TermsFiles_AreTheTextsAndPdfsNamedLikeTerms()
        {
            var assets = new Dictionary<string, UnityAsset>
            {
                ["1"] = new UnityAsset("1", "Assets/A/利用規約.txt", null, null, 0),
                ["2"] = new UnityAsset("2", "Assets/A/Terms_of_Use.pdf", null, null, 0),
                ["3"] = new UnityAsset("3", "Assets/A/body.png", null, null, 0),
                ["4"] = new UnityAsset("4", "Assets/A/notes.txt", null, null, 0),
            };

            Assert.That(VrchatPackageScanner.TermsFiles(assets), Is.EqualTo(new[] { "Terms_of_Use.pdf", "利用規約.txt" }));
        }

        [Test]
        public async Task LoadAsync_PackageWithoutAvatar_FailsAsNotAnAvatar()
        {
            string empty = Path.Combine(_folder, "empty.unitypackage");
            File.WriteAllBytes(empty, Package(Asset(ClothGuid, "Assets/Cloth.mat", "guid: " + ClothGuid, Material("Cloth", null, "{r: 1, g: 1, b: 1, a: 1}")).ToList()));
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));

            // Awaited rather than Assert.ThrowsAsync, which blocks the main thread the loader returns to.
            AvatarLoadException exception = null;
            try
            {
                using (await loader.LoadAsync(empty, CancellationToken.None))
                {
                }
            }
            catch (AvatarLoadException e)
            {
                exception = e;
            }

            Assert.That(exception?.Problem, Is.EqualTo(AvatarProblem.NoAvatar));
        }

        internal static string ModelMeta()
        {
            var text = new StringBuilder();
            text.Append("guid: ").Append(ModelGuid).Append('\n');
            text.Append("ModelImporter:\n");
            text.Append("  externalObjects:\n  - first:\n      type: UnityEngine:Material\n      assembly: UnityEngine.CoreModule\n      name: Cloth\n");
            text.Append("    second: {fileID: 2100000, guid: ").Append(ClothGuid).Append(", type: 2}\n");
            text.Append("  meshes:\n    globalScale: 1\n    useFileScale: 1\n    sortHierarchyByName: 1\n");
            text.Append("  humanDescription:\n    human:\n");
            foreach (string[] bone in s_bones.Where(b => b[2] != null))
            {
                text.Append("    - boneName: ").Append(bone[0]).Append("\n      humanName: ").Append(bone[2]).Append('\n');
            }

            // The T pose: every bone without rotation, as in a model whose arms are level.
            text.Append("    skeleton:\n    - name: test-rig(Clone)\n      parentName: \n");
            foreach (string[] bone in s_bones)
            {
                text.Append("    - name: ").Append(bone[0]).Append("\n      parentName: ").Append(bone[1]).Append('\n');
                text.Append("      rotation: {x: 0, y: 0, z: 0, w: 1}\n");
            }

            text.Append("  animationType: 3\n");
            return text.ToString();
        }

        internal static string AvatarPrefab()
        {
            long root = UnityFileId.FromKey(UnityFileId.GameObjectKey(Array.Empty<string>()));
            long prop = UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Armature", "Hips", "Spine", "Chest", "Neck", "Head", "Prop" }));
            long body = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Body" }, "SkinnedMeshRenderer"));
            string[] head = { "Armature", "Hips", "Spine", "Chest", "Neck", "Head" };
            long leftEye = UnityFileId.FromKey(UnityFileId.ComponentKey(head.Append("Hair").ToArray(), "Transform"));
            long rightEye = UnityFileId.FromKey(UnityFileId.ComponentKey(head.Append("Hair 1").ToArray(), "Transform"));

            // Looking right turns 30 degrees about Y, down 10 degrees about X; the other directions do not turn.
            string still = "{x: 0, y: 0, z: 0, w: 1}";
            string right = Rotation(0f, Mathf.Sin(Mathf.PI / 12f), Mathf.Cos(Mathf.PI / 12f));
            string down = Rotation(Mathf.Sin(Mathf.PI / 36f), 0f, Mathf.Cos(Mathf.PI / 36f));
            string Look(string name, string rotation) => "    " + name + ":\n      linked: 1\n      left: " + rotation + "\n      right: " + rotation + "\n";

            long propObject = UnityFileId.FromKey(UnityFileId.GameObjectKey(head.Append("Prop").ToArray()));
            long headTransform = UnityFileId.FromKey(UnityFileId.ComponentKey(head, "Transform"));

            // The visemes in the descriptor's order: sil, PP, FF, TH, DD, kk, CH, SS, nn, RR, aa, E, ih, oh, ou.
            string visemes = string.Concat(Enumerable.Range(0, 15).Select(i => "  - " + (i == 10 ? "Smile" : "-none-") + "\n"));
            return
                "--- !u!1001 &500\n" +
                "PrefabInstance:\n" +
                "  m_Modification:\n" +
                "    m_Modifications:\n" +
                "    - target: {fileID: " + prop + ", guid: " + ModelGuid + ", type: 3}\n" +
                "      propertyPath: m_IsActive\n" +
                "      value: 0\n" +
                "      objectReference: {fileID: 0}\n" +
                "    - target: {fileID: " + body + ", guid: " + ModelGuid + ", type: 3}\n" +
                "      propertyPath: m_BlendShapeWeights.Array.data[0]\n" +
                "      value: 20\n" +
                "      objectReference: {fileID: 0}\n" +
                "    - target: {fileID: " + body + ", guid: " + ModelGuid + ", type: 3}\n" +
                "      propertyPath: m_Materials.Array.data[1]\n" +
                "      value: \n" +
                "      objectReference: {fileID: 2100000, guid: " + SkinGuid + ", type: 2}\n" +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + ModelGuid + ", type: 3}\n" +
                "--- !u!1 &501 stripped\n" +
                "GameObject:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + root + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!114 &510\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: 542108242, guid: " + VrchatScripts.AvatarsDllGuid + ", type: 3}\n" +
                "  lipSync: 3\n" +
                "  VisemeSkinnedMesh: {fileID: 520}\n" +
                "  VisemeBlendShapes:\n" + visemes +
                "  customEyeLookSettings:\n" +
                "    leftEye: {fileID: 521}\n" +
                "    rightEye: {fileID: 522}\n" +
                Look("eyesLookingStraight", still) + Look("eyesLookingUp", still) + Look("eyesLookingDown", down) +
                Look("eyesLookingLeft", still) + Look("eyesLookingRight", right) +
                "    eyelidType: 2\n" +
                "    eyelidsSkinnedMesh: {fileID: 520}\n" +
                "    eyelidsBlendshapes: 01000000ffffffffffffffff\n" +
                "--- !u!137 &520 stripped\n" +
                "SkinnedMeshRenderer:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + body + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!4 &521 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + leftEye + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!4 &522 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + rightEye + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +

                // A PhysBone on Prop, which has no children, with an endpoint and a collider.
                "--- !u!1 &530 stripped\n" +
                "GameObject:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + propObject + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!114 &531\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 530}\n" +
                "  m_Script: {fileID: " + VrchatScripts.PhysBoneClass + ", guid: " + VrchatScripts.DynamicsDllGuid + ", type: 3}\n" +
                "  integrationType: 0\n" +
                "  rootTransform: {fileID: 0}\n" +
                "  ignoreTransforms: []\n" +
                "  endpointPosition: {x: 0, y: 0.05, z: 0}\n" +
                "  multiChildType: 0\n" +
                "  pull: 0.2\n" +
                "  spring: 0.2\n" +
                "  stiffness: 0.2\n" +
                "  gravity: 1\n" +
                "  immobile: 0\n" +
                "  radius: 0.01\n" +
                "  colliders:\n" +
                "  - {fileID: 542}\n" +
                "  limitType: 0\n" +

                // The collider sits on an object the prefab adds under the head.
                "--- !u!1 &540\n" +
                "GameObject:\n" +
                "  m_Component:\n" +
                "  - component: {fileID: 541}\n" +
                "  - component: {fileID: 542}\n" +
                "  m_Name: HeadCollider\n" +
                "--- !u!4 &541\n" +
                "Transform:\n" +
                "  m_GameObject: {fileID: 540}\n" +
                "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n" +
                "  m_LocalPosition: {x: 0, y: 0.1, z: 0}\n" +
                "  m_LocalScale: {x: 1, y: 1, z: 1}\n" +
                "  m_Father: {fileID: 543}\n" +
                "--- !u!114 &542\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 540}\n" +
                "  m_Script: {fileID: " + VrchatScripts.PhysBoneColliderClass + ", guid: " + VrchatScripts.DynamicsDllGuid + ", type: 3}\n" +
                "  rootTransform: {fileID: 0}\n" +
                "  shapeType: 0\n" +
                "  radius: 0.05\n" +
                "  height: 0\n" +
                "  position: {x: 0, y: 0, z: 0}\n" +
                "  rotation: {x: 0, y: 0, z: 0, w: 1}\n" +
                "  insideBounds: 0\n" +
                "--- !u!4 &543 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + headTransform + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n";
        }

        private static string Rotation(float x, float y, float w)
        {
            System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
            return "{x: " + x.ToString("R", invariant) + ", y: " + y.ToString("R", invariant) + ", z: 0, w: " + w.ToString("R", invariant) + "}";
        }

        /// <summary>An expression clip setting the Smile of Body to <paramref name="smile"/>, and of an object this model lacks.</summary>
        private static string Clip(string name, float smile)
        {
            string Curve(string path) =>
                "  - serializedVersion: 2\n" +
                "    curve:\n" +
                "      serializedVersion: 2\n" +
                "      m_Curve:\n" +
                "      - serializedVersion: 3\n" +
                "        time: 0\n" +
                "        value: " + smile.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" +
                "    attribute: blendShape.Smile\n" +
                "    path: " + path + "\n" +
                "    classID: 137\n";
            return
                "--- !u!74 &7400000\n" +
                "AnimationClip:\n" +
                "  m_Name: " + name + "\n" +
                "  m_FloatCurves:\n" +
                Curve("Other Avatar/Face") +
                Curve("Body");
        }

        internal static string Material(string name, string textureGuid, string color)
        {
            return
                "--- !u!21 &2100000\n" +
                "Material:\n" +
                "  m_Name: " + name + "\n" +
                "  m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}\n" +
                "  m_SavedProperties:\n" +
                "    m_TexEnvs:\n" +
                "    - _MainTex:\n" +
                "        m_Texture: {fileID: " + (textureGuid != null ? "2800000, guid: " + textureGuid + ", type: 3" : "0") + "}\n" +
                "    m_Colors:\n" +
                "    - _Color: " + color + "\n";
        }
    }
}
