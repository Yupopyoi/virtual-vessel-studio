using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Vrchat;
using static VirtualVessel.Avatar.Tests.TestPackages;
using static VirtualVessel.Avatar.Tests.VrchatAvatarLoaderTests;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// An avatar from a package without avatar settings: a prefab that shows a humanoid model, such as Unity-chan's
    /// (VRChat avatar import detailed design 6.2, 6.8): which prefabs count, the materials of one saved unpacked, and
    /// the face guessed from the names of the BlendShapes.
    /// </summary>
    public sealed class HumanoidPackageAvatarTests
    {
        private const string UnpackedGuid = "c8c8c8c8c8c8c8c8c8c8c8c8c8c8c8c8";
        private const string BoxesGuid = "d9d9d9d9d9d9d9d9d9d9d9d9d9d9d9d9";

        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-humanoid-package-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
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
        public async Task AnUnpackedHumanoidPrefab_LoadsWithItsMaterials_AndBlinksByTheShapesName()
        {
            string package = WritePackage(withUnpacked: true, withBoxes: true, withAvatar: false);
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));

            IReadOnlyList<AvatarCandidate> variants = await loader.FindVariantsAsync(package, CancellationToken.None);
            Assert.That(variants.Select(v => v.Id), Is.EqualTo(new[] { UnpackedGuid }), "the prefab of boxes is drawn without skinning and is no avatar");

            using IAvatarModel model = await loader.LoadAsync(package, CancellationToken.None);
            var body = model.Root.Find("Body").GetComponent<SkinnedMeshRenderer>();
            Assert.That(model.Info.Name, Is.EqualTo("Unpacked"));
            Assert.That(body.sharedMaterials[0].mainTexture, Is.Not.Null, "Skin from the prefab's own renderer, not the model's Cloth");
            Assert.That(model.Expressions.Has(AvatarExpression.Blink), Is.True, "\"Blink\" by its name");
            Assert.That(model.Expressions.Has(AvatarExpression.Aa), Is.False, "no shape is named for a vowel");

            model.Expressions.SetWeight(AvatarExpression.Blink, 1f);
            model.Apply();

            Assert.That(body.GetBlendShapeWeight(1), Is.EqualTo(100f).Within(1e-3f));
        }

        [Test]
        public async Task APackageWithAnAvatar_OffersOnlyIt_NotItsOtherHumanoidPrefabs()
        {
            string package = WritePackage(withUnpacked: true, withBoxes: false, withAvatar: true);
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));

            IReadOnlyList<AvatarCandidate> variants = await loader.FindVariantsAsync(package, CancellationToken.None);

            Assert.That(variants.Select(v => v.Id), Is.EqualTo(new[] { PrefabGuid }), "clothes are often humanoid models too");
        }

        [Test]
        public async Task APrefabOfBoxesOnly_IsNoAvatar()
        {
            string package = WritePackage(withUnpacked: false, withBoxes: true, withAvatar: false);
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));

            // Awaited rather than Assert.ThrowsAsync, which blocks the main thread the loader returns to.
            AvatarLoadException exception = null;
            try
            {
                using (await loader.LoadAsync(package, CancellationToken.None))
                {
                }
            }
            catch (AvatarLoadException e)
            {
                exception = e;
            }

            Assert.That(exception?.Problem, Is.EqualTo(AvatarProblem.NoAvatar));
        }

        [Test]
        public void FaceGuess_ReadsUnityChansNames()
        {
            // Unity-chan's meshes: the mouth's vowels, and eyes and eyelashes that close together.
            var meshes = new[]
            {
                new MeshShapes(new[] { "mesh_root", "BLW_DEF" }, new[] { "blendShape3.BLW_DEF", "blendShape3.BLW_SMILE" }),
                new MeshShapes(new[] { "mesh_root", "EL_DEF" }, new[] { "blendShape2.EYE_DEF_C", "blendShape2.EYE_SMILE1" }),
                new MeshShapes(new[] { "mesh_root", "EYE_DEF" }, new[] { "blendShape2.EYE_SMILE1", "blendShape2.EYE_DEF_C" }),
                new MeshShapes(new[] { "mesh_root", "MTH_DEF" }, new[] { "blendShape1.MTH_DEF", "blendShape1.MTH_A", "blendShape1.MTH_I", "blendShape1.MTH_U", "blendShape1.MTH_E", "blendShape1.MTH_O", "blendShape1.MTH_SMILE1" }),
            };

            FaceGuess guess = FaceShapeGuess.Guess(meshes);

            Assert.That(guess.MouthPath, Is.EqualTo(new[] { "mesh_root", "MTH_DEF" }));
            Assert.That(guess.MouthShapes[AvatarExpression.Aa], Is.EqualTo("blendShape1.MTH_A"));
            Assert.That(guess.MouthShapes[AvatarExpression.Oh], Is.EqualTo("blendShape1.MTH_O"));
            Assert.That(guess.MouthShapes.Count, Is.EqualTo(5));
            Assert.That(guess.Blinks.Select(b => (b.Path.Last(), b.Shape)), Is.EqualTo(new[] { ("EL_DEF", 0), ("EYE_DEF", 1) }));
        }

        [TestCase("vrc.v_aa", AvatarExpression.Aa)]
        [TestCase("mouth_o", AvatarExpression.Oh)]
        [TestCase("あ", AvatarExpression.Aa)]
        [TestCase("口_う", AvatarExpression.Ou)]
        [TestCase("blendShape1.MTH_E", AvatarExpression.Ee)]
        [TestCase("BLW_E", null)]
        [TestCase("eye", null)]
        public void VowelOf_StripsWhatMakersPutBeforeTheVowel(string name, AvatarExpression? expected)
        {
            Assert.That(FaceShapeGuess.VowelOf(name), Is.EqualTo(expected));
        }

        [TestCase("Blink", 2)]
        [TestCase("まばたき", 2)]
        [TestCase("eye_close", 1)]
        [TestCase("blendShape2.EYE_DEF_C", 1)]
        [TestCase("Blink_L", 0)]
        [TestCase("ウインク", 0)]
        [TestCase("eye_close_half", 0)]
        [TestCase("Smile", 0)]
        public void BlinkRank_PrefersBlinkNames_AndRefusesOneEye(string name, int expected)
        {
            Assert.That(FaceShapeGuess.BlinkRank(name), Is.EqualTo(expected));
        }

        [Test]
        public void FaceGuess_WithoutShapesFindsNothing()
        {
            FaceGuess guess = FaceShapeGuess.Guess(new[] { new MeshShapes(new[] { "Body" }, new[] { "A", "Smile" }) });

            Assert.That(guess.MouthPath, Is.Null, "one vowel is not a mouth");
            Assert.That(guess.Blinks, Is.Empty);
        }

        private string WritePackage(bool withUnpacked, bool withBoxes, bool withAvatar)
        {
            var texture = new Texture2D(4, 4);
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);

            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Rig/test-rig.fbx", ModelMeta(), File.ReadAllBytes(VrchatAvatarLoaderTests.Fbx)));
            entries.AddRange(Asset(ClothGuid, "Assets/Rig/Cloth.mat", "guid: " + ClothGuid, Material("Cloth", null, "{r: 0.2, g: 0.4, b: 0.8, a: 1}")));
            entries.AddRange(Asset(SkinGuid, "Assets/Rig/Skin.mat", "guid: " + SkinGuid, Material("Skin", TextureGuid, "{r: 1, g: 1, b: 1, a: 1}")));
            entries.AddRange(Asset(TextureGuid, "Assets/Rig/Skin.png", "guid: " + TextureGuid, png));
            if (withUnpacked)
            {
                entries.AddRange(Asset(UnpackedGuid, "Assets/Rig/Unpacked.prefab", "guid: " + UnpackedGuid, UnpackedPrefab()));
            }

            if (withBoxes)
            {
                entries.AddRange(Asset(BoxesGuid, "Assets/Rig/Boxes.prefab", "guid: " + BoxesGuid, BoxesPrefab()));
            }

            if (withAvatar)
            {
                entries.AddRange(Asset(PrefabGuid, "Assets/Rig/Test Avatar.prefab", "guid: " + PrefabGuid, AvatarPrefab()));
            }

            string path = Path.Combine(_folder, "humanoid.unitypackage");
            File.WriteAllBytes(path, Package(entries));
            return path;
        }

        // Saved unpacked, as older Unity versions did: every object written out, the renderer drawing the model's
        // mesh with Skin in both slots. Positions are left out so the model's own stay.
        private static string UnpackedPrefab()
        {
            return
                "--- !u!1 &100\n" +
                "GameObject:\n" +
                "  m_Component:\n" +
                "  - component: {fileID: 101}\n" +
                "  m_Name: Unpacked\n" +
                "--- !u!4 &101\n" +
                "Transform:\n" +
                "  m_GameObject: {fileID: 100}\n" +
                "  m_Father: {fileID: 0}\n" +
                "--- !u!1 &110\n" +
                "GameObject:\n" +
                "  m_Component:\n" +
                "  - component: {fileID: 111}\n" +
                "  - component: {fileID: 112}\n" +
                "  m_Name: Body\n" +
                "--- !u!4 &111\n" +
                "Transform:\n" +
                "  m_GameObject: {fileID: 110}\n" +
                "  m_Father: {fileID: 101}\n" +
                "--- !u!137 &112\n" +
                "SkinnedMeshRenderer:\n" +
                "  m_GameObject: {fileID: 110}\n" +
                "  m_Materials:\n" +
                "  - {fileID: 2100000, guid: " + SkinGuid + ", type: 2}\n" +
                "  - {fileID: 2100000, guid: " + SkinGuid + ", type: 2}\n" +
                "  m_Mesh: {fileID: 4300000, guid: " + ModelGuid + ", type: 3}\n";
        }

        // Unity-chan's BoxUnityChan: the model's meshes drawn rigidly on its bones.
        private static string BoxesPrefab()
        {
            return
                "--- !u!1 &200\n" +
                "GameObject:\n" +
                "  m_Component:\n" +
                "  - component: {fileID: 201}\n" +
                "  - component: {fileID: 202}\n" +
                "  - component: {fileID: 203}\n" +
                "  m_Name: Boxes\n" +
                "--- !u!4 &201\n" +
                "Transform:\n" +
                "  m_GameObject: {fileID: 200}\n" +
                "  m_Father: {fileID: 0}\n" +
                "--- !u!33 &202\n" +
                "MeshFilter:\n" +
                "  m_GameObject: {fileID: 200}\n" +
                "  m_Mesh: {fileID: 4300000, guid: " + ModelGuid + ", type: 3}\n" +
                "--- !u!23 &203\n" +
                "MeshRenderer:\n" +
                "  m_GameObject: {fileID: 200}\n" +
                "  m_Materials:\n" +
                "  - {fileID: 2100000, guid: " + ClothGuid + ", type: 2}\n";
        }
    }
}
