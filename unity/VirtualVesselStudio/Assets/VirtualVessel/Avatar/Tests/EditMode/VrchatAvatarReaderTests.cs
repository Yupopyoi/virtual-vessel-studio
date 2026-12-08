using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using static VirtualVessel.Avatar.Tests.TestPackages;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class VrchatAvatarReaderTests
    {
        private const string ModelGuid = "11111111111111111111111111111111";
        private const string PrefabGuid = "22222222222222222222222222222222";
        private const string QuestGuid = "33333333333333333333333333333333";
        private const string LilMaterialGuid = "44444444444444444444444444444444";
        private const string MobileMaterialGuid = "55555555555555555555555555555555";
        private const string PsdGuid = "66666666666666666666666666666666";
        private const string ClipGuid = "77777777777777777777777777777777";
        private const string LilShaderGuid = "efa77a80ca0344749b4f19fdd5891cbe";
        private const string ToonLitGuid = "affc81f3d164d734d8f13053effb1c5c";
        private const string ToolGuid = "99999999999999999999999999999999";

        private static readonly string[][] s_bones =
        {
            new[] { "Hips", "Hips", "Armature" },
            new[] { "Spine", "Spine", "Hips" },
            new[] { "Head", "Head", "Spine" },
            new[] { "Hair", "Jaw", "Head" },
            new[] { "UpperArm.L", "LeftUpperArm", "Spine" },
            new[] { "LowerArm.L", "LeftLowerArm", "UpperArm.L" },
            new[] { "Hand.L", "LeftHand", "LowerArm.L" },
            new[] { "Thumb1.L", "Left Thumb Proximal", "Hand.L" },
            new[] { "UpperArm.R", "RightUpperArm", "Spine" },
            new[] { "LowerArm.R", "RightLowerArm", "UpperArm.R" },
            new[] { "Hand.R", "RightHand", "LowerArm.R" },
        };

        private string _folder;
        private IReadOnlyList<AvatarCandidate> _candidates;
        private VrchatAvatarDescription _description;

        [OneTimeSetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-vrchat-tests-" + Guid.NewGuid().ToString("N"));
            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Avatar/Avatar.fbx", ModelMeta(), "Kaydara FBX Binary"));
            entries.AddRange(Asset(PrefabGuid, "Assets/Avatar/Avatar.prefab", "guid: " + PrefabGuid, AvatarPrefab(LilMaterialGuid)));
            entries.AddRange(Asset(QuestGuid, "Assets/Avatar/Avatar Light.prefab", "guid: " + QuestGuid, AvatarPrefab(MobileMaterialGuid)));
            entries.AddRange(Asset(LilMaterialGuid, "Assets/Avatar/Body.mat", "guid: " + LilMaterialGuid, Material(LilShaderGuid, true)));
            entries.AddRange(Asset(MobileMaterialGuid, "Assets/Avatar/Body Quest.mat", "guid: " + MobileMaterialGuid, Material(ToonLitGuid, true)));
            entries.AddRange(Asset(PsdGuid, "Assets/Avatar/Body.psd", "guid: " + PsdGuid, "8BPS"));
            entries.AddRange(Asset(ClipGuid, "Assets/Avatar/Smile.anim", "guid: " + ClipGuid,
                "--- !u!74 &7400000\nAnimationClip:\n  m_FloatCurves:\n  - curve: {}\n    attribute: blendShape.Smile\n    path: Body\n"));
            Directory.CreateDirectory(_folder);
            string package = Path.Combine(_folder, "avatar.unitypackage");
            File.WriteAllBytes(package, Package(entries));

            _candidates = VrchatPackageScanner.Scan(package, Path.Combine(_folder, "cache"), UnityPackageLimits.Default);
            UnityPackageReader reader = UnityPackageReader.Extract(package, Path.Combine(_folder, "cache2"), UnityPackageLimits.Default);
            var resolver = new PrefabResolver(reader.Assets, UnityYamlLimits.Default, 1 << 20);
            _description = VrchatAvatarReader.Read(resolver, reader.Assets, PrefabGuid, 1 << 20).Description;
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void Scan_FindsBothAvatars_FullVersionFirst()
        {
            Assert.That(_candidates.Select(c => c.Name), Is.EqualTo(new[] { "Avatar", "Avatar Light" }));
            Assert.That(_candidates[0].LightweightVariant, Is.False);
            Assert.That(_candidates[1].LightweightVariant, Is.True, "Only mobile shaders mark a lightweight version.");
            Assert.That(_candidates[0].Id, Is.EqualTo(PrefabGuid));
        }

        [Test]
        public void Read_HumanBones_SkipsTheJawAndParsesFingerNames()
        {
            Assert.That(_description.HumanBones.ContainsKey(AvatarBone.Jaw), Is.False);
            Assert.That(_description.HumanBones[AvatarBone.LeftThumbProximal], Is.EqualTo("Thumb1.L"));
            Assert.That(_description.HumanBones, Has.Count.EqualTo(10));
            Assert.That(Finding(true, AvatarImportTopic.HumanBones).Count, Is.EqualTo(10));
            Assert.That(_candidates[0].Report.Usable, Is.True);
        }

        [Test]
        public void Read_MouthBlinkAndEyes()
        {
            Assert.That(_description.MouthShapes[AvatarExpression.Aa], Is.EqualTo("v_aa"));
            Assert.That(_description.MouthShapes[AvatarExpression.Oh], Is.EqualTo("v_oh"));
            Assert.That(_description.MouthShapes, Has.Count.EqualTo(5));
            Assert.That(_description.MouthMeshPath, Is.EqualTo("Body"));
            Assert.That(_description.BlinkShapeIndices, Is.EqualTo(new[] { 7, -1 }));
            Assert.That(Finding(true, AvatarImportTopic.Blink), Is.Not.Null);
            Assert.That(Finding(true, AvatarImportTopic.ExpressionClips).Count, Is.EqualTo(1));
        }

        [Test]
        public void Read_PhysBoneRootResolvesToTheModelBone()
        {
            PhysBoneInfo hair = _description.PhysBones.Single();

            Assert.That(hair.RootPath, Is.EqualTo("Armature/Hips/Spine/Head/Hair"));
            Assert.That(hair.RootInModel, Is.True);
            Assert.That(hair.Pull, Is.EqualTo(0.2f));
            Assert.That(Finding(true, AvatarImportTopic.SecondaryMotionColliders).Count, Is.EqualTo(1));
        }

        [Test]
        public void Read_ReportsWhatCannotBeRead()
        {
            Assert.That(Finding(true, AvatarImportTopic.Constraints).Count, Is.EqualTo(1), "Unity's rotation constraint");
            Assert.That(Finding(false, AvatarImportTopic.UnsupportedConstraints).Detail, Is.EqualTo("Rotation, Aim"), "VRChat's, not applied yet");
            Assert.That(Finding(false, AvatarImportTopic.Contacts).Count, Is.EqualTo(1));
            Assert.That(Finding(false, AvatarImportTopic.OtherToolComponents).Count, Is.EqualTo(1));
            Assert.That(Finding(false, AvatarImportTopic.UnreadableTextures).Detail, Does.Contain("Body.psd"));
            Assert.That(Finding(true, AvatarImportTopic.MaterialsAsMade).Count, Is.EqualTo(1));
            Assert.That(_description.MaterialFamilies[ShaderFamily.LilToon], Is.EqualTo(1));
        }

        [Test]
        public void Read_PrefabWithoutDescriptor_ReturnsNull()
        {
            var assets = new Dictionary<string, UnityAsset>();
            var resolver = new PrefabResolver(assets, UnityYamlLimits.Default, 1 << 20);

            Assert.That(VrchatAvatarReader.Read(resolver, assets, PrefabGuid, 1 << 20).Description, Is.Null);
        }

        [Test]
        public void BuildReport_NotHumanoid_IsNotUsableAndListsOnlyWhatWasRead()
        {
            var face = new VrchatAvatarReader.FaceReading(
                new HumanoidReading(new Dictionary<AvatarBone, string>(), "animationType 2", new AvatarBone[0]),
                new MouthReading(new Dictionary<AvatarExpression, string> { [AvatarExpression.Aa] = "v_aa" }, null),
                null,
                new int[0],
                0);
            var components = new ComponentReading(new PhysBoneInfo[0], 1, 0, 0, new VrchatConstraintKind[0], 0, 0, new string[0]);
            var materials = new MaterialReading(new Dictionary<ShaderFamily, IReadOnlyList<string>>(), new string[0]);

            AvatarImportReport report = VrchatAvatarReader.BuildReport(face, null, components, materials);

            Assert.That(report.Usable, Is.False);
            Assert.That(report.Readable.Select(f => f.Topic), Is.EqualTo(new[] { AvatarImportTopic.MouthShapes }));
            Assert.That(report.Unreadable.Select(f => f.Topic), Is.EqualTo(new[] { AvatarImportTopic.NotHumanoid, AvatarImportTopic.MissingReferences }));
            Assert.That(report.Unreadable[1].Detail, Is.EqualTo("mouth mesh, PhysBone root"));
        }

        [TestCase("Left Thumb Proximal", AvatarBone.LeftThumbProximal)]
        [TestCase("LeftUpperArm", AvatarBone.LeftUpperArm)]
        [TestCase("UpperChest", AvatarBone.UpperChest)]
        public void TryParseHumanName_KnownNames(string name, AvatarBone expected)
        {
            Assert.That(VrchatDescriptor.TryParseHumanName(name, out AvatarBone bone), Is.True);
            Assert.That(bone, Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase("Tail")]
        [TestCase("3")]
        public void TryParseHumanName_OtherNames_Fail(string name)
        {
            Assert.That(VrchatDescriptor.TryParseHumanName(name, out _), Is.False);
        }

        [Test]
        public void DecodeIntArray_ReadsLittleEndianValues()
        {
            Assert.That(VrchatDescriptor.DecodeIntArray("07000000ffffffff2c010000"), Is.EqualTo(new[] { 7, -1, 300 }));
            Assert.That(VrchatDescriptor.DecodeIntArray(null), Is.Empty);
        }

        [TestCase("Assets/A/Avatar_Quest.prefab", true)]
        [TestCase("Assets/A/fallback_avatar.prefab", true)]
        [TestCase("Assets/A/Avatar.prefab", false)]
        public void IsLightweightVariant_ByName(string path, bool expected)
        {
            Assert.That(VrchatPackageScanner.IsLightweightVariant(path), Is.EqualTo(expected));
        }

        [Test]
        public void ShaderFamilies_TheShaderDecidesBeforeLeftoverProperties()
        {
            UnityYamlDocument material = UnityYaml.Parse(Material(ToonLitGuid, true), UnityYamlLimits.Default)[0];

            Assert.That(ShaderFamilies.Classify(material, null), Is.EqualTo(ShaderFamily.VrchatStandard));
        }

        [Test]
        public void ShaderFamilies_ShaderNameAndProperties()
        {
            UnityYamlDocument unknownShader = UnityYaml.Parse(Material("12121212121212121212121212121212", false), UnityYamlLimits.Default)[0];
            UnityYamlDocument lilProperties = UnityYaml.Parse(Material("12121212121212121212121212121212", true), UnityYamlLimits.Default)[0];

            Assert.That(ShaderFamilies.Classify(unknownShader, "Hidden/Locked/.poiyomi/Poiyomi Pro/abc"), Is.EqualTo(ShaderFamily.Poiyomi));
            Assert.That(ShaderFamilies.Classify(unknownShader, null), Is.EqualTo(ShaderFamily.Unknown));
            Assert.That(ShaderFamilies.Classify(lilProperties, null), Is.EqualTo(ShaderFamily.LilToon));
            Assert.That(ShaderFamilies.DeclaredName("// x\nShader \"Hidden/Locked/Poiyomi\" {\n"), Is.EqualTo("Hidden/Locked/Poiyomi"));
        }

        [Test]
        public void ConstraintKind_ByFields()
        {
            Assert.That(VrchatScripts.ConstraintKind(Body("RotationAtRest: {x: 0}\n")), Is.EqualTo(VrchatConstraintKind.Rotation));
            Assert.That(VrchatScripts.ConstraintKind(Body("PositionAtRest: {x: 0}\nRotationAtRest: {x: 0}\n")), Is.EqualTo(VrchatConstraintKind.Parent));
            Assert.That(VrchatScripts.ConstraintKind(Body("RotationAtRest: {x: 0}\nAimAxis: {x: 0}\n")), Is.EqualTo(VrchatConstraintKind.Aim));
            Assert.That(VrchatScripts.ConstraintKind(Body("ScaleAtRest: {x: 1}\n")), Is.EqualTo(VrchatConstraintKind.Scale));
        }

        private AvatarImportFinding Finding(bool readable, AvatarImportTopic topic)
        {
            AvatarImportReport report = _candidates[0].Report;
            return (readable ? report.Readable : report.Unreadable).FirstOrDefault(f => f.Topic == topic);
        }

        private static YamlNode Body(string fields)
        {
            string indented = string.Join("\n", fields.TrimEnd('\n').Split('\n').Select(l => "  " + l)) + "\n";
            return UnityYaml.Parse("--- !u!114 &1\nMonoBehaviour:\n" + indented, UnityYamlLimits.Default)[0].Body;
        }

        private static string ModelMeta()
        {
            var text = new System.Text.StringBuilder();
            text.Append("guid: ").Append(ModelGuid).Append('\n');
            text.Append("ModelImporter:\n  humanDescription:\n    human:\n");
            foreach (string[] bone in s_bones)
            {
                text.Append("    - boneName: ").Append(bone[0]).Append("\n      humanName: ").Append(bone[1]).Append('\n');
            }

            text.Append("    skeleton:\n    - name: Avatar(Clone)\n      parentName: \n");
            text.Append("    - name: Armature\n      parentName: Avatar(Clone)\n");
            text.Append("    - name: Body\n      parentName: Avatar(Clone)\n");
            foreach (string[] bone in s_bones)
            {
                text.Append("    - name: ").Append(bone[0]).Append("\n      parentName: ").Append(bone[2]).Append('\n');
            }

            text.Append("  animationType: 3\n");
            return text.ToString();
        }

        private static string AvatarPrefab(string materialGuid)
        {
            long hair = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Armature", "Hips", "Spine", "Head", "Hair" }, "Transform"));
            long body = UnityFileId.FromKey(UnityFileId.ComponentKey(new[] { "Body" }, "SkinnedMeshRenderer"));
            long root = UnityFileId.FromKey(UnityFileId.GameObjectKey(new string[0]));
            const string Dynamics = VrchatScripts.DynamicsDllGuid;
            return
                "--- !u!1001 &500\n" +
                "PrefabInstance:\n" +
                "  m_Modification:\n" +
                "    m_Modifications:\n" +
                "    - target: {fileID: " + body + ", guid: " + ModelGuid + ", type: 3}\n" +
                "      propertyPath: m_Materials.Array.data[0]\n" +
                "      value: \n" +
                "      objectReference: {fileID: 2100000, guid: " + materialGuid + ", type: 2}\n" +
                "  m_SourcePrefab: {fileID: 100100000, guid: " + ModelGuid + ", type: 3}\n" +
                "--- !u!1 &501 stripped\n" +
                "GameObject:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + root + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!4 &502 stripped\n" +
                "Transform:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + hair + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!137 &503 stripped\n" +
                "SkinnedMeshRenderer:\n" +
                "  m_CorrespondingSourceObject: {fileID: " + body + ", guid: " + ModelGuid + ", type: 3}\n" +
                "  m_PrefabInstance: {fileID: 500}\n" +
                "--- !u!114 &510\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: 542108242, guid: " + VrchatScripts.AvatarsDllGuid + ", type: 3}\n" +
                "  lipSync: 3\n" +
                "  VisemeSkinnedMesh: {fileID: 503}\n" +
                "  VisemeBlendShapes:\n" +
                "  - v_sil\n  - v_pp\n  - v_ff\n  - v_th\n  - v_dd\n  - v_kk\n  - v_ch\n  - v_ss\n  - v_nn\n  - v_rr\n" +
                "  - v_aa\n  - v_e\n  - v_ih\n  - v_oh\n  - v_ou\n" +
                "  customEyeLookSettings:\n" +
                "    eyelidType: 2\n" +
                "    eyelidsBlendshapes: 07000000ffffffff\n" +
                "--- !u!114 &511\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: 1661641543, guid: " + Dynamics + ", type: 3}\n" +
                "  rootTransform: {fileID: 502}\n" +
                "  pull: 0.2\n" +
                "  spring: 0.2\n" +
                "--- !u!114 &512\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: -1631200402, guid: " + Dynamics + ", type: 3}\n" +
                "  shapeType: 1\n" +
                "--- !u!114 &513\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: 1788371120, guid: " + VrchatScripts.ConstraintsDllGuid + ", type: 3}\n" +
                "  RotationAtRest: {x: 0, y: 0, z: 0}\n" +
                "--- !u!114 &514\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: -926596935, guid: " + VrchatScripts.ConstraintsDllGuid + ", type: 3}\n" +
                "  RotationAtRest: {x: 0, y: 0, z: 0}\n" +
                "  AimAxis: {x: 0, y: 0, z: 1}\n" +
                "--- !u!1818360609 &517\n" +
                "RotationConstraint:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Weight: 1\n" +
                "  m_Sources:\n" +
                "  - sourceTransform: {fileID: 0}\n" +
                "    weight: 1\n" +
                "--- !u!114 &515\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: -802764141, guid: " + VrchatScripts.ContactsDllGuid + ", type: 3}\n" +
                "--- !u!114 &516\n" +
                "MonoBehaviour:\n" +
                "  m_GameObject: {fileID: 501}\n" +
                "  m_Script: {fileID: 11500000, guid: " + ToolGuid + ", type: 3}\n";
        }

        private static string Material(string shaderGuid, bool lilProperties)
        {
            return
                "--- !u!21 &2100000\n" +
                "Material:\n" +
                "  m_Name: Body\n" +
                "  m_Shader: {fileID: 4800000, guid: " + shaderGuid + ", type: 3}\n" +
                "  m_SavedProperties:\n" +
                "    m_TexEnvs:\n" +
                "    - _MainTex:\n" +
                "        m_Texture: {fileID: 2800000, guid: " + PsdGuid + ", type: 3}\n" +
                "    m_Floats:\n" +
                (lilProperties ? "    - _lilToonVersion: 44\n" : "    - _Cutoff: 0.5\n");
        }
    }
}
