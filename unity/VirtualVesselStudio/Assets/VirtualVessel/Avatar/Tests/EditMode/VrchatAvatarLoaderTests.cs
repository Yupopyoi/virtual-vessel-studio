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
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// A whole VRChat avatar loaded from a self-made package around the test FBX (VRChat avatar import
    /// detailed design 8.2): the prefab's changes, the provisional look, and the normalized skeleton.
    /// </summary>
    public sealed class VrchatAvatarLoaderTests
    {
        private const string ModelGuid = "a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";
        private const string PrefabGuid = "b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2";
        private const string ClothGuid = "c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3";
        private const string SkinGuid = "d4d4d4d4d4d4d4d4d4d4d4d4d4d4d4d4";
        private const string TextureGuid = "e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5";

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

        private static string Fbx => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx"));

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

            Assert.That(exception?.Problem, Is.EqualTo(AvatarProblem.NotVrm));
        }

        private static string ModelMeta()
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

        private static string AvatarPrefab()
        {
            long root = UnityFileId.FromKey(UnityFileId.GameObjectKey(Array.Empty<string>()));
            long prop = UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Armature", "Hips", "Spine", "Chest", "Neck", "Head", "Prop" }));
            long body = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Body" }, "SkinnedMeshRenderer"));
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
                "  lipSync: 0\n";
        }

        private static string Material(string name, string textureGuid, string color)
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
