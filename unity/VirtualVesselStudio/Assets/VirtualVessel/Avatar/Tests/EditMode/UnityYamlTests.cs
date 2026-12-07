using System.Collections.Generic;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class UnityYamlTests
    {
        // Written in the layout Unity uses for prefabs; the values are made up.
        private const string Prefab =
            "%YAML 1.1\n" +
            "%TAG !u! tag:unity3d.com,2011:\n" +
            "--- !u!1 &100\n" +
            "GameObject:\n" +
            "  m_ObjectHideFlags: 0\n" +
            "  m_Component:\n" +
            "  - component: {fileID: 101}\n" +
            "  - component: {fileID: 102}\n" +
            "  m_Name: Avatar Root\n" +
            "--- !u!4 &101 stripped\n" +
            "Transform:\n" +
            "  m_CorrespondingSourceObject: {fileID: 2634419584593543479, guid: dd68f59aed6c6164d9b67bba498f5c1a, type: 3}\n" +
            "  m_PrefabInstance: {fileID: 200}\n" +
            "--- !u!114 &102\n" +
            "MonoBehaviour:\n" +
            "  m_Script: {fileID: 542108242, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}\n" +
            "  VisemeBlendShapes:\n" +
            "  - v_sil\n" +
            "  - v_aa\n" +
            "  customEyeLookSettings:\n" +
            "    eyelidType: 2\n" +
            "    eyelidsBlendshapes: 07000000ffffffff\n" +
            "  networkIDs: []\n";

        [Test]
        public void Parse_ReadsDocumentHeaders()
        {
            IReadOnlyList<UnityYamlDocument> documents = UnityYaml.Parse(Prefab, UnityYamlLimits.Default);

            Assert.That(documents, Has.Count.EqualTo(3));
            Assert.That(documents[0].ClassId, Is.EqualTo(1));
            Assert.That(documents[0].FileId, Is.EqualTo(100));
            Assert.That(documents[0].TypeName, Is.EqualTo("GameObject"));
            Assert.That(documents[1].Stripped, Is.True);
            Assert.That(documents[2].ClassId, Is.EqualTo(114));
        }

        [Test]
        public void Parse_ListAtTheKeyColumn_ReadsItems()
        {
            YamlNode body = UnityYaml.Parse(Prefab, UnityYamlLimits.Default)[0].Body;

            YamlNode components = body["m_Component"];
            Assert.That(components.Kind, Is.EqualTo(YamlNodeKind.List));
            Assert.That(components.Items, Has.Count.EqualTo(2));
            Assert.That(components.Items[1]["component"].TryGetObjectRef(out UnityObjectRef reference), Is.True);
            Assert.That(reference.FileId, Is.EqualTo(102));
            Assert.That(reference.Guid, Is.Null);
            Assert.That(body["m_Name"].AsString(), Is.EqualTo("Avatar Root"));
        }

        [Test]
        public void Parse_FlowReference_ReadsGuidAndType()
        {
            YamlNode body = UnityYaml.Parse(Prefab, UnityYamlLimits.Default)[1].Body;

            Assert.That(body["m_CorrespondingSourceObject"].TryGetObjectRef(out UnityObjectRef reference), Is.True);
            Assert.That(reference.FileId, Is.EqualTo(2634419584593543479L));
            Assert.That(reference.Guid, Is.EqualTo("dd68f59aed6c6164d9b67bba498f5c1a"));
            Assert.That(reference.Type, Is.EqualTo(3));
        }

        [Test]
        public void Parse_NestedMapsScalarListsAndEmptyFlow()
        {
            YamlNode body = UnityYaml.Parse(Prefab, UnityYamlLimits.Default)[2].Body;

            Assert.That(body["VisemeBlendShapes"].Items[1].AsString(), Is.EqualTo("v_aa"));
            Assert.That(body.Path("customEyeLookSettings/eyelidType").TryGetLong(out long type), Is.True);
            Assert.That(type, Is.EqualTo(2));
            Assert.That(body.Path("customEyeLookSettings/eyelidsBlendshapes").AsString(), Is.EqualTo("07000000ffffffff"));
            Assert.That(body["networkIDs"].Kind, Is.EqualTo(YamlNodeKind.List));
            Assert.That(body["networkIDs"].Items, Is.Empty);
        }

        [Test]
        public void ParseSingle_MetaWithListOfMaps()
        {
            const string meta =
                "fileFormatVersion: 2\n" +
                "guid: dd68f59aed6c6164d9b67bba498f5c1a\n" +
                "ModelImporter:\n" +
                "  humanDescription:\n" +
                "    human:\n" +
                "    - boneName: Hips\n" +
                "      humanName: Hips\n" +
                "      limit:\n" +
                "        min: {x: 0, y: 0, z: 0}\n" +
                "        modified: 0\n" +
                "    - boneName: Front hair2\n" +
                "      humanName: Jaw\n" +
                "    skeleton: []\n";

            YamlNode root = UnityYaml.ParseSingle(meta, UnityYamlLimits.Default);

            YamlNode human = root.Path("ModelImporter/humanDescription/human");
            Assert.That(human.Items, Has.Count.EqualTo(2));
            Assert.That(human.Items[0].Path("limit/modified").AsString(), Is.EqualTo("0"));
            Assert.That(human.Items[1]["boneName"].AsString(), Is.EqualTo("Front hair2"));
            Assert.That(root["guid"].AsString(), Is.EqualTo("dd68f59aed6c6164d9b67bba498f5c1a"));
        }

        [Test]
        public void Parse_QuotedAndFoldedScalars()
        {
            const string text =
                "--- !u!21 &1\n" +
                "Material:\n" +
                "  m_Name: \"Body \\u3042\\\"x\\\"\"\n" +
                "  single: 'it''s'\n" +
                "  folded: \"first part\n" +
                "    second part\"\n" +
                "  plain: a long value\n" +
                "    continued here\n" +
                "  colon: http://example.com/a\n";

            YamlNode body = UnityYaml.Parse(text, UnityYamlLimits.Default)[0].Body;

            Assert.That(body["m_Name"].AsString(), Is.EqualTo("Body あ\"x\""));
            Assert.That(body["single"].AsString(), Is.EqualTo("it's"));
            Assert.That(body["folded"].AsString(), Is.EqualTo("first part second part"));
            Assert.That(body["plain"].AsString(), Is.EqualTo("a long value continued here"));
            Assert.That(body["colon"].AsString(), Is.EqualTo("http://example.com/a"));
        }

        [Test]
        public void Parse_MaterialPropertyLists()
        {
            const string text =
                "--- !u!21 &2100000\n" +
                "Material:\n" +
                "  m_SavedProperties:\n" +
                "    m_Floats:\n" +
                "    - _ShadowStrength: 0.263\n" +
                "    m_Colors:\n" +
                "    - _Color: {r: 0.97, g: 0.97, b: 0.97, a: 1}\n";

            YamlNode properties = UnityYaml.Parse(text, UnityYamlLimits.Default)[0].Body["m_SavedProperties"];

            KeyValuePair<string, YamlNode> shadow = properties["m_Floats"].Items[0].Entries[0];
            Assert.That(shadow.Key, Is.EqualTo("_ShadowStrength"));
            Assert.That(shadow.Value.TryGetFloat(out float strength), Is.True);
            Assert.That(strength, Is.EqualTo(0.263f));
            Assert.That(properties["m_Colors"].Items[0]["_Color"]["a"].AsString(), Is.EqualTo("1"));
        }

        [Test]
        public void Parse_OverSizeLimit_Throws()
        {
            var limits = new UnityYamlLimits(10, 64, 1000);

            Assert.Throws<UnityYamlException>(() => UnityYaml.Parse(Prefab, limits));
        }

        [Test]
        public void Parse_OverDepthLimit_Throws()
        {
            const string text = "--- !u!1 &1\nA:\n  b:\n    c:\n      d:\n        e: 1\n";
            var limits = new UnityYamlLimits(1000, 3, 1000);

            Assert.Throws<UnityYamlException>(() => UnityYaml.Parse(text, limits));
        }

        [Test]
        public void Parse_OverNodeLimit_Throws()
        {
            var limits = new UnityYamlLimits(100000, 64, 5);

            Assert.Throws<UnityYamlException>(() => UnityYaml.Parse(Prefab, limits));
        }

        [Test]
        public void Parse_AnchorsAndAliasesAreNotExpanded()
        {
            const string text = "--- !u!1 &1\nA:\n  b: &x value\n  c: *x\n";

            YamlNode body = UnityYaml.Parse(text, UnityYamlLimits.Default)[0].Body;

            // Unity does not write anchors inside documents; they stay plain text instead of being resolved.
            Assert.That(body["c"].AsString(), Is.EqualTo("*x"));
        }

        [Test]
        public void Parse_UnexpectedIndentation_Throws()
        {
            const string text = "--- !u!1 &1\nA:\n  b: 1\n      c: 2\n   d: 3\n";

            Assert.Throws<UnityYamlException>(() => UnityYaml.Parse(text, UnityYamlLimits.Default));
        }
    }
}
