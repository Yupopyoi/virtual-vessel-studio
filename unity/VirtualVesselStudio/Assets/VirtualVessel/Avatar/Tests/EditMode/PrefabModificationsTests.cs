using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using static VirtualVessel.Avatar.Tests.TestPackages;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// A prefab's changes to its model (VRChat avatar import detailed design 8.2): collected through
    /// variants innermost first, and applied to a model built from a test FBX.
    /// </summary>
    public sealed class PrefabModificationsTests
    {
        private const string ModelGuid = "11111111111111111111111111111111";
        private const string BaseGuid = "22222222222222222222222222222222";
        private const string VariantGuid = "33333333333333333333333333333333";
        private const string MaterialGuid = "44444444444444444444444444444444";

        private static readonly long s_rootObject = UnityFileId.FromKey(UnityFileId.GameObjectKey(Array.Empty<string>()));
        private static readonly long s_hipsTransform = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Armature", "Hips" }, "Transform"));
        private static readonly long s_propObject = UnityFileId.FromKey(UnityFileId.GameObjectKey(new[] { "Armature", "Hips", "Spine", "Chest", "Neck", "Head", "Prop" }));
        private static readonly long s_bodyRenderer = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Body" }, "SkinnedMeshRenderer"));

        private string _folder;
        private PrefabResolver _resolver;

        private static string Modification(long target, string guid, string path, string value, string reference = "{fileID: 0}")
        {
            return $"    - target: {{fileID: {target}, guid: {guid}, type: 3}}\n      propertyPath: {path}\n      value: {value}\n      objectReference: {reference}\n";
        }

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-modification-tests-" + Guid.NewGuid().ToString("N"));

            // The base prefab instantiates the model and changes it directly; the variant changes the base's
            // placeholder of Hips (which stands for the model's Hips) and an object of the base's own.
            string basePrefab =
                "--- !u!1001 &500\n" +
                "PrefabInstance:\n" +
                "  m_Modification:\n" +
                "    m_Modifications:\n" +
                Modification(s_rootObject, ModelGuid, "m_Name", "Avatar") +
                Modification(s_hipsTransform, ModelGuid, "m_LocalScale.x", "1.5") +
                Modification(s_propObject, ModelGuid, "m_IsActive", "0") +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + ModelGuid + ", type: 3}\n" +
                "--- !u!4 &501 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + s_hipsTransform + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!1 &503\n" +
                "GameObject:\n" +
                "  m_Name: Helper\n";
            string variant =
                "--- !u!1001 &600\n" +
                "PrefabInstance:\n" +
                "  m_Modification:\n" +
                "    m_Modifications:\n" +
                Modification(501, BaseGuid, "m_LocalScale.x", "2") +
                Modification(503, BaseGuid, "m_Name", "Renamed helper") +
                Modification(s_bodyRenderer, ModelGuid, "m_BlendShapeWeights.Array.data[1]", "75") +
                Modification(s_bodyRenderer, ModelGuid, "m_Materials.Array.data[0]", "", "{fileID: 2100000, guid: " + MaterialGuid + ", type: 2}") +
                Modification(s_bodyRenderer, ModelGuid, "m_UpdateWhenOffscreen", "1") +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + BaseGuid + ", type: 3}\n";
            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Avatar.fbx", "guid: " + ModelGuid + "\nModelImporter:\n  animationType: 3\n", "Kaydara FBX Binary"));
            entries.AddRange(Asset(BaseGuid, "Assets/Avatar.prefab", "guid: " + BaseGuid, basePrefab));
            entries.AddRange(Asset(VariantGuid, "Assets/Avatar Variant.prefab", "guid: " + VariantGuid, variant));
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
        public void Collect_GoesFromTheInnermostPrefabOutward()
        {
            IReadOnlyList<ModelModification> changes = PrefabModifications.Collect(_resolver, VariantGuid, ModelGuid);

            Assert.That(changes.Select(c => (c.FileId, c.PropertyPath, c.Value)), Is.EqualTo(new[]
            {
                (s_rootObject, "m_Name", "Avatar"),
                (s_hipsTransform, "m_LocalScale.x", "1.5"),
                (s_propObject, "m_IsActive", "0"),
                (s_hipsTransform, "m_LocalScale.x", "2"),
                (s_bodyRenderer, "m_BlendShapeWeights.Array.data[1]", "75"),
                (s_bodyRenderer, "m_Materials.Array.data[0]", string.Empty),
                (s_bodyRenderer, "m_UpdateWhenOffscreen", "1"),
            }), "the base's own Helper is left out");
            Assert.That(changes[5].ObjectReference.Guid, Is.EqualTo(MaterialGuid));
        }

        [TestCase("m_LocalRotation.w", ModelProperty.RotationW, -1)]
        [TestCase("m_IsActive", ModelProperty.Active, -1)]
        [TestCase("m_BlendShapeWeights.Array.data[12]", ModelProperty.BlendShapeWeight, 12)]
        [TestCase("m_Materials.Array.data[0]", ModelProperty.Material, 0)]
        [TestCase("m_Materials.Array.size", ModelProperty.Unsupported, -1)]
        [TestCase("m_BlendShapeWeights.Array.data[x]", ModelProperty.Unsupported, -1)]
        [TestCase("m_LocalEulerAnglesHint.x", ModelProperty.Unsupported, -1)]
        public void Parse_NamesTheProperty(string path, ModelProperty property, int index)
        {
            Assert.That(VrchatModelOverrides.Parse(path, out int parsedIndex), Is.EqualTo(property));
            Assert.That(parsedIndex, Is.EqualTo(index));
        }

        [Test]
        public void Apply_ChangesTheBuiltModelAsUnityWould()
        {
            string fbx = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx"));
            FbxScene scene = FbxReader.Read(fbx, FbxReadOptions.Default);
            using FbxSceneObjects model = FbxSceneLoader.Build(scene, "test-rig", true, _ => null);
            IReadOnlyList<ModelModification> changes = PrefabModifications.Collect(_resolver, VariantGuid, ModelGuid);

            ModelOverrideResult result = VrchatModelOverrides.Apply(changes, model);

            Transform hips = model.Root.transform.Find("Armature/Hips");
            var body = model.Root.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
            Assert.That(model.Root.name, Is.EqualTo("Avatar"));
            Assert.That(hips.localScale, Is.EqualTo(new Vector3(2f, 1f, 1f)), "the variant's value wins");
            Assert.That(model.Root.transform.Find("Armature/Hips/Spine/Chest/Neck/Head/Prop").gameObject.activeSelf, Is.False);
            Assert.That(body.GetBlendShapeWeight(1), Is.EqualTo(75f));
            Assert.That(result.Materials[(body, 0)].Guid, Is.EqualTo(MaterialGuid));
            Assert.That((result.Applied, result.Unsupported, result.Missing.Count), Is.EqualTo((6, 1, 0)), "m_UpdateWhenOffscreen is not used");
        }

        [Test]
        public void Apply_SkipsChangesToObjectsTheModelDoesNotHave()
        {
            string fbx = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx"));
            using FbxSceneObjects model = FbxSceneLoader.Build(FbxReader.Read(fbx, FbxReadOptions.Default), "test-rig", true, _ => null);
            var changes = new[] { new ModelModification(12345, "m_IsActive", "0", default) };

            ModelOverrideResult result = VrchatModelOverrides.Apply(changes, model);

            Assert.That((result.Applied, result.Unsupported, result.Missing.Count), Is.EqualTo((0, 0, 1)));
            Assert.That(model.Root.activeSelf, Is.True);
        }
    }
}
