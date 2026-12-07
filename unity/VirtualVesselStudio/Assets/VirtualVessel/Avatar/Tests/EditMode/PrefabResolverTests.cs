using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;
using static VirtualVessel.Avatar.Tests.TestPackages;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class PrefabResolverTests
    {
        private const string ModelGuid = "11111111111111111111111111111111";
        private const string BaseGuid = "22222222222222222222222222222222";
        private const string VariantGuid = "33333333333333333333333333333333";
        private const string MaterialGuid = "44444444444444444444444444444444";
        private const string ToolGuid = "99999999999999999999999999999999";

        // A model meta in Unity's layout: the skeleton root is named after the instance.
        private const string ModelMeta =
            "fileFormatVersion: 2\n" +
            "guid: " + ModelGuid + "\n" +
            "ModelImporter:\n" +
            "  serializedVersion: 22200\n" +
            "  externalObjects:\n" +
            "  - first:\n" +
            "      type: UnityEngine:Material\n" +
            "      assembly: UnityEngine.CoreModule\n" +
            "      name: Skin\n" +
            "    second: {fileID: 2100000, guid: " + MaterialGuid + ", type: 2}\n" +
            "  meshes:\n" +
            "    globalScale: 0.01\n" +
            "    useFileScale: 0\n" +
            "    bakeAxisConversion: 1\n" +
            "  humanDescription:\n" +
            "    human:\n" +
            "    - boneName: Hips\n" +
            "      humanName: Hips\n" +
            "    - boneName: Hair\n" +
            "      humanName: Jaw\n" +
            "    skeleton:\n" +
            "    - name: Avatar(Clone)\n" +
            "      parentName: \n" +
            "    - name: Armature\n" +
            "      parentName: Avatar(Clone)\n" +
            "    - name: Hips\n" +
            "      parentName: Armature\n" +
            "      position: {x: 0, y: 1.05, z: 0}\n" +
            "      rotation: {x: 0.5, y: -0.5, z: -0.5, w: 0.5}\n" +
            "      scale: {x: 1, y: 1, z: 1}\n" +
            "    - name: Hair\n" +
            "      parentName: Hips\n" +
            "    - name: Body\n" +
            "      parentName: Avatar(Clone)\n" +
            "  animationType: 3\n";

        private string _folder;
        private PrefabResolver _resolver;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-prefab-tests-" + Guid.NewGuid().ToString("N"));
            long hairTransform = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Armature", "Hips", "Hair" }, "Transform"));
            long bodyRenderer = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Body" }, "SkinnedMeshRenderer"));
            long hipsTransform = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Armature", "Hips" }, "Transform"));
            string basePrefab =
                "--- !u!1001 &500\n" +
                "PrefabInstance:\n" +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + ModelGuid + ", type: 3}\n" +
                "--- !u!4 &501 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + hairTransform + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!137 &502 stripped\n" +
                "SkinnedMeshRenderer:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + bodyRenderer + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!1 &503\n" +
                "GameObject:\n" +
                "  m_Name: Helper\n" +
                "--- !u!114 &504\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 503}\n" +
                "  m_Script: {fileID: 1, guid: " + ToolGuid + ", type: 3}\n" +
                "  root: {fileID: 501}\n" +
                "  mesh: {fileID: 502}\n" +
                "  missing: {fileID: 999}\n" +
                "  material: {fileID: 2100000, guid: " + MaterialGuid + ", type: 2}\n" +
                "  tool: {fileID: 7, guid: " + ToolGuid + ", type: 3}\n";
            string variant =
                "--- !u!1001 &600\n" +
                "PrefabInstance:\n" +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + BaseGuid + ", type: 3}\n" +
                "--- !u!114 &601 stripped\n" +
                "MonoBehaviour:\n" +
                "  m_CorrespondingSourceObject: {fileID: 504, guid: " + BaseGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 600}\n" +

                // The base prefab does not write the model's Hips, as nothing in it refers to it; Unity names it
                // there by the ID of its instance (500).
                "--- !u!4 &602 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + ((hipsTransform ^ 500) & long.MaxValue) + ", guid: " + BaseGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 600}\n";
            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Avatar.fbx", ModelMeta, "Kaydara FBX Binary"));
            entries.AddRange(Asset(BaseGuid, "Assets/Avatar.prefab", "guid: " + BaseGuid, basePrefab));
            entries.AddRange(Asset(VariantGuid, "Assets/Avatar Variant.prefab", "guid: " + VariantGuid, variant));
            entries.AddRange(Asset(MaterialGuid, "Assets/Skin.mat", "guid: " + MaterialGuid, "--- !u!21 &2100000\nMaterial:\n  m_Name: Skin\n"));
            using (var stream = new MemoryStream(Package(entries)))
            {
                UnityPackageReader package = UnityPackageReader.Extract(stream, Path.Combine(_folder, "cache"), UnityPackageLimits.Default);
                _resolver = new PrefabResolver(package.Assets, UnityYamlLimits.Default, 1 << 20);
            }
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
        public void Resolve_FindsAnObjectOfANestedInstanceThatTheNestingPrefabDoesNotWrite()
        {
            ResolvedObject hips = _resolver.Resolve(VariantGuid, new UnityObjectRef(602, null, 0));

            Assert.That(hips.Kind, Is.EqualTo(ResolvedKind.Model));
            Assert.That(hips.ModelObject.Path, Is.EqualTo(new[] { "Armature", "Hips" }));
            Assert.That(_resolver.Resolve(BaseGuid, new UnityObjectRef(12345, null, 0)).Kind, Is.EqualTo(ResolvedKind.Missing), "an ID no instance's source has");
        }

        [Test]
        public void InSource_UndoesUnitysIdOfANestedObject_WithEitherTopBit()
        {
            long negative = unchecked((long)0xF000000000000123UL);

            (long clear, long set) = UnityFileId.InSource((negative ^ 500) & long.MaxValue, 500);

            Assert.That(set, Is.EqualTo(negative));
            Assert.That(clear, Is.EqualTo(negative & long.MaxValue));
        }

        [Test]
        public void Model_ReadsHumanoidSkeletonScaleAndRemaps()
        {
            ModelImporterSettings model = _resolver.Model(ModelGuid);

            Assert.That(model.IsHumanoid, Is.True);
            Assert.That(model.HumanBones.Select(b => b.BoneName + ">" + b.HumanName), Is.EqualTo(new[] { "Hips>Hips", "Hair>Jaw" }));
            Assert.That(model.Skeleton, Has.Count.EqualTo(5));
            SkeletonNode hips = model.Skeleton[2];
            Assert.That((hips.PositionY, hips.RotationX, hips.RotationY, hips.RotationZ, hips.RotationW), Is.EqualTo((1.05f, 0.5f, -0.5f, -0.5f, 0.5f)), "the reference pose");
            Assert.That((model.Skeleton[3].RotationW, model.Skeleton[3].PositionX), Is.EqualTo((1f, 0f)), "identity when the .meta gives no pose");
            Assert.That(model.Meshes.GlobalScale, Is.EqualTo(0.01f));
            Assert.That(model.Meshes.UseFileScale, Is.False);
            Assert.That(model.Meshes.BakeAxisConversion, Is.True);
            Assert.That(model.Meshes.SortHierarchyByName, Is.True, "Unity's default when the .meta does not say");
            Assert.That(model.MaterialRemaps["Skin"].Guid, Is.EqualTo(MaterialGuid));
            Assert.That(model.HasLegacyIdTable, Is.False);
        }

        [Test]
        public void BuildObjectTable_MapsIdsToPathsBelowTheRoot()
        {
            IReadOnlyDictionary<long, ModelObject> table = _resolver.Model(ModelGuid).BuildObjectTable();

            ModelObject root = table[UnityFileId.FromKey(UnityFileId.GameObjectKey(new string[0]))];
            Assert.That(root.Path, Is.Empty);
            ModelObject hips = table[UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Armature", "Hips" }, "Transform"))];
            Assert.That(hips.Path, Is.EqualTo(new[] { "Armature", "Hips" }));
            Assert.That(hips.Type, Is.EqualTo("Transform"));
        }

        [Test]
        public void BuildObjectTable_RepeatedParentName_LeavesOutOnlyItsDescendants()
        {
            const string meta =
                "ModelImporter:\n" +
                "  humanDescription:\n" +
                "    skeleton:\n" +
                "    - name: Root(Clone)\n" +
                "      parentName: \n" +
                "    - name: Scarf\n" +
                "      parentName: Root(Clone)\n" +
                "    - name: Chest\n" +
                "      parentName: Root(Clone)\n" +
                "    - name: Scarf\n" +
                "      parentName: Chest\n" +
                "    - name: Tip\n" +
                "      parentName: Scarf\n";
            ModelImporterSettings model = ModelImporterSettings.Parse(UnityYaml.ParseSingle(meta, UnityYamlLimits.Default));

            IReadOnlyDictionary<long, ModelObject> table = model.BuildObjectTable();

            Assert.That(table.ContainsKey(UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Scarf" }))), Is.True);
            Assert.That(table.ContainsKey(UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Chest", "Scarf" }))), Is.True);
            Assert.That(table.Values.Any(o => o.Name == "Tip"), Is.False);
        }

        [Test]
        public void Resolve_StrippedTransform_ReachesTheModelBone()
        {
            YamlNode component = _resolver.Prefab(BaseGuid)[504].Body;
            component["root"].TryGetObjectRef(out UnityObjectRef root);

            ResolvedObject resolved = _resolver.Resolve(BaseGuid, root);

            Assert.That(resolved.Kind, Is.EqualTo(ResolvedKind.Model));
            Assert.That(resolved.AssetGuid, Is.EqualTo(ModelGuid));
            Assert.That(_resolver.Describe(BaseGuid, resolved), Is.EqualTo("Armature/Hips/Hair"));
        }

        [Test]
        public void Resolve_StrippedRenderer_ReachesTheModelMesh()
        {
            _resolver.Prefab(BaseGuid)[504].Body["mesh"].TryGetObjectRef(out UnityObjectRef mesh);

            ResolvedObject resolved = _resolver.Resolve(BaseGuid, mesh);

            Assert.That(resolved.ModelObject.Type, Is.EqualTo("SkinnedMeshRenderer"));
            Assert.That(resolved.ModelObject.Name, Is.EqualTo("Body"));
        }

        [Test]
        public void Resolve_OtherKinds()
        {
            YamlNode component = _resolver.Prefab(BaseGuid)[504].Body;
            component["missing"].TryGetObjectRef(out UnityObjectRef missing);
            component["material"].TryGetObjectRef(out UnityObjectRef material);
            component["tool"].TryGetObjectRef(out UnityObjectRef tool);
            component["m_GameObject"].TryGetObjectRef(out UnityObjectRef owner);

            Assert.That(_resolver.Resolve(BaseGuid, missing).Kind, Is.EqualTo(ResolvedKind.Missing));
            Assert.That(_resolver.Resolve(BaseGuid, material).Kind, Is.EqualTo(ResolvedKind.Asset));
            Assert.That(_resolver.Resolve(BaseGuid, tool).Kind, Is.EqualTo(ResolvedKind.External));
            Assert.That(_resolver.Resolve(BaseGuid, new UnityObjectRef(0, null, 0)).Kind, Is.EqualTo(ResolvedKind.None));
            ResolvedObject helper = _resolver.Resolve(BaseGuid, owner);
            Assert.That(helper.Kind, Is.EqualTo(ResolvedKind.Prefab));
            Assert.That(_resolver.Describe(BaseGuid, helper), Is.EqualTo("Helper"));
        }

        [Test]
        public void Resolve_VariantPlaceholder_ReachesTheBasePrefabComponent()
        {
            ResolvedObject resolved = _resolver.Resolve(VariantGuid, new UnityObjectRef(601, null, 0));

            Assert.That(resolved.Kind, Is.EqualTo(ResolvedKind.Prefab));
            Assert.That(resolved.AssetGuid, Is.EqualTo(BaseGuid));
            Assert.That(resolved.FileId, Is.EqualTo(504));
        }

        [Test]
        public void DocumentsWithSources_IncludesSourcePrefabsButNotModels()
        {
            List<KeyValuePair<string, UnityYamlDocument>> documents = _resolver.DocumentsWithSources(VariantGuid).ToList();

            Assert.That(documents.Select(d => d.Key).Distinct(), Is.EquivalentTo(new[] { VariantGuid, BaseGuid }));
            Assert.That(documents.Any(d => d.Key == BaseGuid && d.Value.FileId == 504), Is.True);
        }
    }
}
