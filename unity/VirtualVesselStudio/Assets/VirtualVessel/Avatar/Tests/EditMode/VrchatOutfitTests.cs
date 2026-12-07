using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using static VirtualVessel.Avatar.Tests.TestPackages;
using L = VirtualVessel.Avatar.Tests.VrchatAvatarLoaderTests;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Outfits put on a VRChat avatar while it loads (avatar outfits detailed design 8, 14): a self-made outfit
    /// package around the test FBX, fitted with Modular Avatar's Merge Armature and Shape Changer, or by its
    /// bone names alone.
    /// </summary>
    public sealed class VrchatOutfitTests
    {
        private const string OutfitModelGuid = "0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a";
        private const string OutfitPrefabGuid = "0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b";
        private const string MergeArmatureScript = "2df373bf91cf30b4bbd495e11cb1a2ec";
        private const string ShapeChangerScript = "2db441f589c3407bb6fb5f02ff8ab541";
        private const string MergeAnimatorScript = "1bb122659f724ebf85fe095ac02dc339";

        private string _folder;
        private string _avatar;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-outfit-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            var entries = new List<Entry>();
            entries.AddRange(Asset(L.ModelGuid, "Assets/Rig/test-rig.fbx", L.ModelMeta(), File.ReadAllBytes(L.Fbx)));
            entries.AddRange(Asset(L.PrefabGuid, "Assets/Rig/Test Avatar.prefab", "guid: " + L.PrefabGuid, L.AvatarPrefab()));
            entries.AddRange(Asset(L.ClothGuid, "Assets/Rig/Cloth.mat", "guid: " + L.ClothGuid, L.Material("Cloth", null, "{r: 0.2, g: 0.4, b: 0.8, a: 1}")));
            entries.AddRange(Asset(L.SkinGuid, "Assets/Rig/Skin.mat", "guid: " + L.SkinGuid, L.Material("Skin", null, "{r: 1, g: 1, b: 1, a: 1}")));
            _avatar = Path.Combine(_folder, "avatar.unitypackage");
            File.WriteAllBytes(_avatar, Package(entries));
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
        public async Task LoadAsync_FitsTheOutfitsBonesToTheAvatars_SoItFollowsTheAvatar()
        {
            string outfit = WriteOutfit(modularAvatar: true);
            int avatarTriangles = await TrianglesOfBodyAsync();

            using IAvatarModel model = await LoadAsync(outfit, null);
            OutfitLoadState state = ((IAvatarOutfits)model).Outfits.Single();
            Transform avatarHand = model.Root.Find("Armature/Hips/Spine/Chest/UpperArm.L/LowerArm.L/Hand.L");
            Transform outfitHand = avatarHand.Find("Hand.L");

            Assert.That(state.Loaded, Is.True, state.Detail);
            Assert.That(state.MatchedBones, Is.GreaterThanOrEqualTo(11), "every bone of the rig");
            Assert.That(state.UnmatchedBones, Is.Zero);
            Assert.That(outfitHand, Is.Not.Null, "the outfit's hand under the avatar's");
            Assert.That(model.Root.Find("Test Outfit/Body"), Is.Not.Null, "the outfit's mesh under the avatar's root");

            model.Rig.SetRotation(AvatarBone.LeftUpperArm, Quaternion.AngleAxis(30f, Vector3.forward));
            model.Apply();

            Assert.That(Vector3.Distance(outfitHand.position, avatarHand.position), Is.LessThan(1e-4f), "the outfit moves with the avatar");
            Assert.That(state.Shapes.Single().Shape, Is.EqualTo("Smile"));
            Assert.That(state.Shapes.Single().Delete && state.Shapes.Single().Applied, Is.True);
            Assert.That(Triangles(model.Root.Find("Body")), Is.LessThan(avatarTriangles), "the skin Smile moves is hidden under the outfit");
        }

        [Test]
        public async Task LoadAsync_LeavesTheBodyShapeAsItIs_WhenTheUserTurnedItOff()
        {
            string outfit = WriteOutfit(modularAvatar: true);
            int avatarTriangles = await TrianglesOfBodyAsync();

            using IAvatarModel model = await LoadAsync(outfit, new Dictionary<string, float> { ["Smile"] = 0f });
            OutfitLoadState state = ((IAvatarOutfits)model).Outfits.Single();

            Assert.That(state.Shapes.Single().Applied, Is.False);
            Assert.That(Triangles(model.Root.Find("Body")), Is.EqualTo(avatarTriangles));
        }

        [Test]
        public async Task LoadAsync_FitsAnOutfitWithoutModularAvatar_ByItsBoneNames()
        {
            string outfit = WriteOutfit(modularAvatar: false);

            using IAvatarModel model = await LoadAsync(outfit, null);
            OutfitLoadState state = ((IAvatarOutfits)model).Outfits.Single();

            Assert.That(state.Loaded, Is.True, state.Detail);
            Assert.That(state.MatchedBones, Is.GreaterThanOrEqualTo(11));
            Assert.That(model.Root.Find("Armature/Hips/Hips"), Is.Not.Null);
        }

        [Test]
        public async Task LoadAsync_FitsTwoOutfitsWithTheSameBoneNames_BothToTheAvatarsBones()
        {
            string first = WriteOutfit(modularAvatar: true);
            string second = WriteOutfit(modularAvatar: false);
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));

            using IAvatarModel model = await loader.LoadAsync(_avatar, null, new[]
            {
                new OutfitRequest("1", first, OutfitPrefabGuid, null),
                new OutfitRequest("2", second, OutfitPrefabGuid, null),
            }, CancellationToken.None);
            Transform avatarHand = model.Root.Find("Armature/Hips/Spine/Chest/UpperArm.L/LowerArm.L/Hand.L");

            Assert.That(((IAvatarOutfits)model).Outfits.Select(o => o.MatchedBones), Is.All.GreaterThanOrEqualTo(11));
            Assert.That(avatarHand.Cast<Transform>().Count(t => t.name == "Hand.L"), Is.EqualTo(2), "each outfit's hand under the avatar's, not one in the other");
        }

        [Test]
        public async Task LoadAsync_ShowsTheAvatarWithoutAnOutfitThatCannotBeRead()
        {
            string broken = Path.Combine(_folder, "broken.unitypackage");
            File.WriteAllText(broken, "not a package");

            using IAvatarModel model = await new VrchatAvatarLoader(Path.Combine(_folder, "temp"))
                .LoadAsync(_avatar, null, new[] { new OutfitRequest("o", broken, OutfitPrefabGuid, null) }, CancellationToken.None);
            OutfitLoadState state = ((IAvatarOutfits)model).Outfits.Single();

            Assert.That(state.Loaded, Is.False);
            Assert.That(state.Detail, Is.Not.Empty);
            Assert.That(model.Root.Find("Body"), Is.Not.Null, "the avatar itself");
        }

        [Test]
        public async Task FindOutfitsAsync_FindsTheOutfit_AndReportsWhatItCannotRead()
        {
            string outfit = WriteOutfit(modularAvatar: true);
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            OutfitTarget target;
            using (IAvatarModel avatar = await loader.LoadAsync(_avatar, CancellationToken.None))
            {
                target = OutfitTarget.Of(avatar);
            }

            OutfitScan scan = await loader.FindOutfitsAsync(outfit, target, CancellationToken.None);
            OutfitCandidate candidate = scan.Candidates.Single();

            Assert.That(target.HipsPath, Is.EqualTo("Armature/Hips"));
            Assert.That(candidate.Id, Is.EqualTo(OutfitPrefabGuid));
            Assert.That(candidate.Name, Is.EqualTo("Test Outfit"));
            Assert.That(candidate.Match, Is.GreaterThan(0.5f));
            Assert.That(candidate.Report.Readable.Select(f => f.Topic), Does.Contain(AvatarImportTopic.OutfitBones));
            Assert.That(candidate.Report.Readable.Select(f => f.Topic), Does.Contain(AvatarImportTopic.OutfitBodyShapes));
            Assert.That(candidate.Report.Unreadable.Select(f => f.Topic), Does.Contain(AvatarImportTopic.OutfitAnimations));
            Assert.That(Directory.GetDirectories(Path.Combine(_folder, "temp")), Is.Empty, "the extracted files are gone");
        }

        [Test]
        public async Task FindOutfitsAsync_SkipsAvatars()
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            var target = new OutfitTarget(new[] { "Armature", "Armature/Hips" }, "Armature/Hips");

            OutfitScan scan = await loader.FindOutfitsAsync(_avatar, target, CancellationToken.None);

            Assert.That(scan.Candidates, Is.Empty, "the avatar's own prefab is not an outfit");
        }

        private async Task<IAvatarModel> LoadAsync(string outfit, IReadOnlyDictionary<string, float> shapes)
        {
            var loader = new VrchatAvatarLoader(Path.Combine(_folder, "temp"));
            return await loader.LoadAsync(_avatar, null, new[] { new OutfitRequest("o", outfit, OutfitPrefabGuid, shapes) }, CancellationToken.None);
        }

        private async Task<int> TrianglesOfBodyAsync()
        {
            using IAvatarModel model = await new VrchatAvatarLoader(Path.Combine(_folder, "temp")).LoadAsync(_avatar, CancellationToken.None);
            return Triangles(model.Root.Find("Body"));
        }

        private static int Triangles(Transform body)
        {
            Mesh mesh = body.GetComponent<SkinnedMeshRenderer>().sharedMesh;
            int count = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                count += mesh.GetTriangles(s).Length / 3;
            }

            return count;
        }

        private string WriteOutfit(bool modularAvatar)
        {
            var entries = new List<Entry>();
            entries.AddRange(Asset(OutfitModelGuid, "Assets/Outfit/outfit.fbx", OutfitModelMeta(), File.ReadAllBytes(L.Fbx)));
            entries.AddRange(Asset(OutfitPrefabGuid, "Assets/Outfit/Test Outfit.prefab", "guid: " + OutfitPrefabGuid, OutfitPrefab(modularAvatar)));
            string path = Path.Combine(_folder, modularAvatar ? "outfit-ma.unitypackage" : "outfit.unitypackage");
            File.WriteAllBytes(path, Package(entries));
            return path;
        }

        private static string OutfitModelMeta()
        {
            return "guid: " + OutfitModelGuid + "\n" +
                "ModelImporter:\n" +
                "  meshes:\n    globalScale: 1\n    useFileScale: 1\n    sortHierarchyByName: 1\n" +
                "  animationType: 2\n";
        }

        private static string OutfitPrefab(bool modularAvatar)
        {
            long root = UnityFileId.FromKey(UnityFileId.GameObjectKey(Array.Empty<string>()));
            long armature = UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Armature" }));
            string prefab =
                "--- !u!1001 &600\n" +
                "PrefabInstance:\n" +
                "  m_Modification:\n" +
                "    m_Modifications: []\n" +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + OutfitModelGuid + ", type: 3}\n";
            if (!modularAvatar)
            {
                return prefab;
            }

            return prefab +
                "--- !u!1 &601 stripped\n" +
                "GameObject:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + armature + ", guid: " + OutfitModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 600}\n" +
                "--- !u!1 &602 stripped\n" +
                "GameObject:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + root + ", guid: " + OutfitModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 600}\n" +
                "--- !u!114 &610\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 601}\n" +
                "  m_Script: {fileID: 11500000, guid: " + MergeArmatureScript + ", type: 3}\n" +
                "  mergeTarget:\n" +
                "    referencePath: Armature\n" +
                "    targetObject: {fileID: 0}\n" +
                "  prefix: \n" +
                "  suffix: \n" +
                "--- !u!114 &620\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 602}\n" +
                "  m_Script: {fileID: 11500000, guid: " + ShapeChangerScript + ", type: 3}\n" +
                "  m_shapes:\n" +
                "  - Object:\n" +
                "      referencePath: Body\n" +
                "      targetObject: {fileID: 0}\n" +
                "    ShapeName: Smile\n" +
                "    ChangeType: 0\n" +
                "    Value: 100\n" +
                "--- !u!114 &630\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 602}\n" +
                "  m_Script: {fileID: 11500000, guid: " + MergeAnimatorScript + ", type: 3}\n";
        }
    }
}
