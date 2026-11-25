using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>One PhysBone chain: where it starts and its main values (detailed design 6.6).</summary>
    public sealed class PhysBoneInfo
    {
        public PhysBoneInfo(string rootPath, bool rootInModel, float pull, float spring, float stiffness, float gravity, float immobile, float radius)
        {
            RootPath = rootPath;
            RootInModel = rootInModel;
            Pull = pull;
            Spring = spring;
            Stiffness = stiffness;
            Gravity = gravity;
            Immobile = immobile;
            Radius = radius;
        }

        /// <summary>The node path of the chain's root, or the GameObject name for prefab objects.</summary>
        public string RootPath { get; }

        public bool RootInModel { get; }

        public float Pull { get; }

        public float Spring { get; }

        public float Stiffness { get; }

        public float Gravity { get; }

        public float Immobile { get; }

        public float Radius { get; }
    }

    /// <summary>
    /// The VRChat avatar of one prefab in this system's terms ([2] of VRChat avatar import detailed
    /// design 4). Only what step 1 reads; later steps add what loading needs.
    /// </summary>
    public sealed class VrchatAvatarDescription
    {
        public VrchatAvatarDescription(
            string prefabGuid,
            string modelGuid,
            IReadOnlyDictionary<AvatarBone, string> humanBones,
            IReadOnlyDictionary<AvatarExpression, string> mouthShapes,
            string mouthMeshPath,
            IReadOnlyList<int> blinkShapeIndices,
            IReadOnlyList<PhysBoneInfo> physBones,
            IReadOnlyDictionary<ShaderFamily, int> materialFamilies)
        {
            PrefabGuid = prefabGuid;
            ModelGuid = modelGuid;
            HumanBones = humanBones;
            MouthShapes = mouthShapes;
            MouthMeshPath = mouthMeshPath;
            BlinkShapeIndices = blinkShapeIndices;
            PhysBones = physBones;
            MaterialFamilies = materialFamilies;
        }

        public string PrefabGuid { get; }

        /// <summary>The FBX the avatar is built from, or null when it could not be found.</summary>
        public string ModelGuid { get; }

        /// <summary>Model node names by standard bone (the jaw is left out).</summary>
        public IReadOnlyDictionary<AvatarBone, string> HumanBones { get; }

        /// <summary>BlendShape names of the mouth shapes used for speech (Aa, Ih, Ou, Ee, Oh).</summary>
        public IReadOnlyDictionary<AvatarExpression, string> MouthShapes { get; }

        public string MouthMeshPath { get; }

        /// <summary>BlendShape indices on the mouth mesh for closing both eyes, then left and right when given.</summary>
        public IReadOnlyList<int> BlinkShapeIndices { get; }

        public IReadOnlyList<PhysBoneInfo> PhysBones { get; }

        /// <summary>How many of the avatar's materials use each shader family.</summary>
        public IReadOnlyDictionary<ShaderFamily, int> MaterialFamilies { get; }
    }

    /// <summary>
    /// Reads the VRChat avatar of a prefab: the descriptor, its model, PhysBones, constraints, and the
    /// materials it uses, and reports what can and cannot be read ([2] of VRChat avatar import detailed
    /// design; 6.2, 11). Works on a <see cref="PrefabResolver"/> and creates no Unity objects.
    /// </summary>
    public static class VrchatAvatarReader
    {
        // VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape.
        private const int LipSyncVisemeShapes = 3;

        // VRCAvatarDescriptor.EyelidType.Blendshapes.
        private const int EyelidShapes = 2;

        // The descriptor's 15 visemes are in a fixed order; these are the vowels this application uses.
        private static readonly KeyValuePair<int, AvatarExpression>[] s_vowels =
        {
            new KeyValuePair<int, AvatarExpression>(10, AvatarExpression.Aa),
            new KeyValuePair<int, AvatarExpression>(12, AvatarExpression.Ih),
            new KeyValuePair<int, AvatarExpression>(14, AvatarExpression.Ou),
            new KeyValuePair<int, AvatarExpression>(11, AvatarExpression.Ee),
            new KeyValuePair<int, AvatarExpression>(13, AvatarExpression.Oh),
        };

        private static readonly string[] s_readableTextureExtensions = { ".png", ".jpg", ".jpeg" };

        /// <summary>
        /// Reads the avatar of <paramref name="prefabGuid"/>. Null when neither the prefab nor its source
        /// prefabs carry a VRChat avatar descriptor.
        /// </summary>
        public static (VrchatAvatarDescription Description, AvatarImportReport Report) Read(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            string prefabGuid,
            long maxTextBytes)
        {
            if (resolver == null)
            {
                throw new ArgumentNullException(nameof(resolver));
            }

            if (assets == null)
            {
                throw new ArgumentNullException(nameof(assets));
            }

            List<KeyValuePair<string, UnityYamlDocument>> documents = resolver.DocumentsWithSources(prefabGuid).ToList();
            KeyValuePair<string, UnityYamlDocument> descriptor = documents.FirstOrDefault(d => Classify(d.Value, assets) == VrchatComponent.AvatarDescriptor);
            if (descriptor.Value == null)
            {
                return (null, null);
            }

            var readable = new List<AvatarImportFinding>();
            var unreadable = new List<AvatarImportFinding>();
            int missingReferences = 0;
            var missingDetail = new List<string>();

            // The mouth mesh tells which model the avatar is made of; otherwise the first model instance.
            YamlNode body = descriptor.Value.Body;
            ResolvedObject mouthMesh = ResolveField(resolver, descriptor.Key, body, "VisemeSkinnedMesh");
            string modelGuid = mouthMesh.Kind == ResolvedKind.Model ? mouthMesh.AssetGuid : FirstModel(resolver, documents);
            ModelImporterSettings model = resolver.Model(modelGuid);

            Dictionary<AvatarBone, string> humanBones = ReadHumanBones(model, readable, unreadable);
            Dictionary<AvatarExpression, string> mouthShapes = ReadMouth(body, readable, unreadable);
            string mouthMeshPath = mouthMesh.Kind == ResolvedKind.Model && mouthMesh.ModelObject != null ? string.Join("/", mouthMesh.ModelObject.Path) : null;
            if (mouthShapes.Count > 0 && mouthMeshPath == null)
            {
                missingReferences++;
                missingDetail.Add("mouth mesh");
            }

            List<int> blink = ReadBlink(body, readable);
            ReadEyes(resolver, descriptor.Key, body, humanBones, readable);
            CountExpressionClips(assets, maxTextBytes, readable);
            List<PhysBoneInfo> physBones = ReadComponents(resolver, assets, documents, readable, unreadable, ref missingReferences, missingDetail);
            Dictionary<ShaderFamily, int> families = ReadMaterials(resolver, assets, documents, model, maxTextBytes, readable, unreadable);

            if (missingReferences > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MissingReferences, missingReferences, string.Join(", ", missingDetail)));
            }

            var description = new VrchatAvatarDescription(prefabGuid, modelGuid, humanBones, mouthShapes, mouthMeshPath, blink, physBones, families);
            return (description, new AvatarImportReport(readable, unreadable));
        }

        /// <summary>
        /// Converts a Unity Humanoid bone name ("Left Thumb Proximal", "LeftUpperArm") to
        /// <see cref="AvatarBone"/>, whose names match without spaces. Pure.
        /// </summary>
        public static bool TryParseHumanName(string humanName, out AvatarBone bone)
        {
            bone = default;
            if (string.IsNullOrEmpty(humanName))
            {
                return false;
            }

            string compact = humanName.Replace(" ", string.Empty);
            return Enum.TryParse(compact, false, out bone) && Enum.IsDefined(typeof(AvatarBone), bone) && bone.ToString() == compact;
        }

        /// <summary>
        /// Decodes the descriptor's hexadecimal int array (little-endian 32-bit values, such as
        /// "07000000ffffffff" for 7 and -1). Pure.
        /// </summary>
        public static IReadOnlyList<int> DecodeIntArray(string hex)
        {
            var values = new List<int>();
            if (string.IsNullOrEmpty(hex))
            {
                return values;
            }

            for (int i = 0; i + 8 <= hex.Length; i += 8)
            {
                if (!uint.TryParse(hex.Substring(i, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint bigEndian))
                {
                    break;
                }

                uint value = ((bigEndian & 0xFF) << 24) | ((bigEndian & 0xFF00) << 8) | ((bigEndian >> 8) & 0xFF00) | (bigEndian >> 24);
                values.Add(unchecked((int)value));
            }

            return values;
        }

        /// <summary>Whether a prefab name or path looks like a Quest, mobile, or fallback version. Pure.</summary>
        public static bool IsLightweightVariant(string name)
        {
            string lower = (name ?? string.Empty).ToLowerInvariant();
            return lower.Contains("quest") || lower.Contains("fallback") || lower.Contains("mobile") || lower.Contains("android");
        }

        private static VrchatComponent Classify(UnityYamlDocument document, IReadOnlyDictionary<string, UnityAsset> assets)
        {
            bool inPackage = document.Body["m_Script"] != null && document.Body["m_Script"].TryGetObjectRef(out UnityObjectRef script)
                && script.Guid != null && assets.ContainsKey(script.Guid);
            return VrchatScripts.Classify(document, inPackage);
        }

        private static ResolvedObject ResolveField(PrefabResolver resolver, string prefabGuid, YamlNode body, string field)
        {
            YamlNode node = body?[field];
            return node != null && node.TryGetObjectRef(out UnityObjectRef reference) ? resolver.Resolve(prefabGuid, reference) : ResolvedObject.None;
        }

        private static string FirstModel(PrefabResolver resolver, List<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                if (document.Value.ClassId == 1001 && document.Value.Body["m_SourcePrefab"] != null
                    && document.Value.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source)
                    && resolver.Model(source.Guid) != null)
                {
                    return source.Guid;
                }
            }

            return null;
        }

        private static Dictionary<AvatarBone, string> ReadHumanBones(ModelImporterSettings model, List<AvatarImportFinding> readable, List<AvatarImportFinding> unreadable)
        {
            var bones = new Dictionary<AvatarBone, string>();
            if (model == null || !model.IsHumanoid)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.NotHumanoid, 1, model == null ? "no model" : "animationType " + model.AnimationType));
                return bones;
            }

            foreach (HumanBoneMapping mapping in model.HumanBones)
            {
                // Authors often assign hair to the jaw by mistake, so the jaw is never used (detailed design 6.3).
                if (TryParseHumanName(mapping.HumanName, out AvatarBone bone) && bone != AvatarBone.Jaw)
                {
                    bones[bone] = mapping.BoneName;
                }
            }

            readable.Add(new AvatarImportFinding(AvatarImportTopic.HumanBones, bones.Count, string.Empty));
            IReadOnlyList<AvatarBone> missing = AvatarBones.MissingRequired(bones.ContainsKey);
            if (missing.Count > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MissingRequiredBones, missing.Count, string.Join(", ", missing)));
            }

            return bones;
        }

        private static Dictionary<AvatarExpression, string> ReadMouth(YamlNode body, List<AvatarImportFinding> readable, List<AvatarImportFinding> unreadable)
        {
            var shapes = new Dictionary<AvatarExpression, string>();
            if (!(body["lipSync"] != null && body["lipSync"].TryGetLong(out long style) && style == LipSyncVisemeShapes))
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MouthNotShapes, 1, "lipSync " + body["lipSync"]?.AsString()));
                return shapes;
            }

            IReadOnlyList<YamlNode> visemes = body["VisemeBlendShapes"]?.Items ?? new YamlNode[0];
            foreach (KeyValuePair<int, AvatarExpression> vowel in s_vowels)
            {
                string name = vowel.Key < visemes.Count ? visemes[vowel.Key].AsString() : null;
                if (!string.IsNullOrEmpty(name) && name != "-none-")
                {
                    shapes[vowel.Value] = name;
                }
            }

            if (shapes.Count > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.MouthShapes, shapes.Count, string.Join(", ", shapes.Values)));
            }
            else
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MouthNotShapes, 1, "no vowel shapes"));
            }

            return shapes;
        }

        private static List<int> ReadBlink(YamlNode body, List<AvatarImportFinding> readable)
        {
            var indices = new List<int>();
            YamlNode settings = body["customEyeLookSettings"];
            if (settings?["eyelidType"] != null && settings["eyelidType"].TryGetLong(out long type) && type == EyelidShapes)
            {
                foreach (int index in DecodeIntArray(settings["eyelidsBlendshapes"]?.AsString()))
                {
                    indices.Add(index);
                }
            }

            if (indices.Count > 0 && indices[0] >= 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.Blink, 1, "shape " + indices[0]));
            }

            return indices;
        }

        private static void ReadEyes(PrefabResolver resolver, string prefabGuid, YamlNode body, Dictionary<AvatarBone, string> humanBones, List<AvatarImportFinding> readable)
        {
            YamlNode settings = body["customEyeLookSettings"];
            bool custom = ResolveField(resolver, prefabGuid, settings, "leftEye").Kind == ResolvedKind.Model
                && ResolveField(resolver, prefabGuid, settings, "rightEye").Kind == ResolvedKind.Model;
            if (custom || (humanBones.ContainsKey(AvatarBone.LeftEye) && humanBones.ContainsKey(AvatarBone.RightEye)))
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.EyeBones, 2, custom ? "descriptor" : "humanoid"));
            }
        }

        private static void CountExpressionClips(IReadOnlyDictionary<string, UnityAsset> assets, long maxTextBytes, List<AvatarImportFinding> readable)
        {
            int clips = 0;
            foreach (UnityAsset asset in assets.Values)
            {
                if (asset.Extension == ".anim" && asset.BodyFile != null && asset.BodyLength <= maxTextBytes
                    && UnityPackageReader.ReadText(asset, maxTextBytes).Contains("attribute: blendShape."))
                {
                    clips++;
                }
            }

            if (clips > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.ExpressionClips, clips, string.Empty));
            }
        }

        private static List<PhysBoneInfo> ReadComponents(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            List<KeyValuePair<string, UnityYamlDocument>> documents,
            List<AvatarImportFinding> readable,
            List<AvatarImportFinding> unreadable,
            ref int missingReferences,
            List<string> missingDetail)
        {
            var physBones = new List<PhysBoneInfo>();
            int colliders = 0;
            int contacts = 0;
            int constraints = 0;
            var unsupported = new List<string>();
            var otherTools = new HashSet<string>();
            int otherToolCount = 0;
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                YamlNode body = document.Value.Body;
                switch (Classify(document.Value, assets))
                {
                    case VrchatComponent.PhysBone:
                        ResolvedObject root = ResolveField(resolver, document.Key, body, "rootTransform");
                        if (root.Kind == ResolvedKind.None)
                        {
                            root = ResolveField(resolver, document.Key, body, "m_GameObject");
                        }

                        bool inModel = root.Kind == ResolvedKind.Model && root.ModelObject != null;
                        if (!inModel && root.Kind != ResolvedKind.Prefab)
                        {
                            missingReferences++;
                            missingDetail.Add("PhysBone root");
                            break;
                        }

                        physBones.Add(new PhysBoneInfo(
                            resolver.Describe(document.Key, root),
                            inModel,
                            Float(body, "pull"),
                            Float(body, "spring"),
                            Float(body, "stiffness"),
                            Float(body, "gravity"),
                            Float(body, "immobile"),
                            Float(body, "radius")));
                        break;
                    case VrchatComponent.PhysBoneCollider:
                        colliders++;
                        break;
                    case VrchatComponent.Contact:
                        contacts++;
                        break;
                    case VrchatComponent.Constraint:
                        VrchatConstraintKind kind = VrchatScripts.ConstraintKind(body);
                        if (VrchatScripts.IsSupported(kind))
                        {
                            constraints++;
                        }
                        else
                        {
                            unsupported.Add(kind.ToString());
                        }

                        break;
                    case VrchatComponent.OtherTool:
                        body["m_Script"].TryGetObjectRef(out UnityObjectRef script);
                        otherTools.Add(script.Guid);
                        otherToolCount++;
                        break;
                }
            }

            if (physBones.Count > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.SecondaryMotion, physBones.Count, string.Join(", ", physBones.Select(p => p.RootPath))));
            }

            if (colliders > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.SecondaryMotionColliders, colliders, string.Empty));
            }

            if (constraints > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.Constraints, constraints, string.Empty));
            }

            if (unsupported.Count > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.UnsupportedConstraints, unsupported.Count, string.Join(", ", unsupported.Distinct())));
            }

            if (contacts > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.Contacts, contacts, string.Empty));
            }

            if (otherToolCount > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.OtherToolComponents, otherToolCount, "scripts " + string.Join(", ", otherTools)));
            }

            return physBones;
        }

        private static Dictionary<ShaderFamily, int> ReadMaterials(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            List<KeyValuePair<string, UnityYamlDocument>> documents,
            ModelImporterSettings model,
            long maxTextBytes,
            List<AvatarImportFinding> readable,
            List<AvatarImportFinding> unreadable)
        {
            var materials = new HashSet<string>();
            if (model != null)
            {
                foreach (UnityObjectRef remap in model.MaterialRemaps.Values)
                {
                    AddIfMaterial(assets, remap.Guid, materials);
                }
            }

            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                CollectMaterials(document.Value.Body, assets, materials);
            }

            var families = new Dictionary<ShaderFamily, List<string>>();
            var unreadableTextures = new HashSet<string>();
            foreach (string guid in materials)
            {
                UnityAsset asset = assets[guid];
                if (asset.BodyFile == null || asset.BodyLength > maxTextBytes)
                {
                    continue;
                }

                UnityYamlDocument material = UnityYaml.Parse(UnityPackageReader.ReadText(asset, maxTextBytes), UnityYamlLimits.Default)
                    .FirstOrDefault(d => d.ClassId == 21);
                if (material == null)
                {
                    continue;
                }

                ShaderFamily family = ShaderFamilies.Classify(material, ShaderName(material, assets, maxTextBytes));
                if (!families.TryGetValue(family, out List<string> names))
                {
                    names = new List<string>();
                    families[family] = names;
                }

                names.Add(System.IO.Path.GetFileNameWithoutExtension(asset.PathName ?? guid));
                foreach (YamlNode item in material.Body.Path("m_SavedProperties/m_TexEnvs")?.Items ?? new YamlNode[0])
                {
                    if (item.Entries.Count > 0 && item.Entries[0].Value["m_Texture"] != null
                        && item.Entries[0].Value["m_Texture"].TryGetObjectRef(out UnityObjectRef texture)
                        && texture.Guid != null && assets.TryGetValue(texture.Guid, out UnityAsset image)
                        && image.BodyFile != null && !s_readableTextureExtensions.Contains(image.Extension))
                    {
                        unreadableTextures.Add(image.PathName);
                    }
                }
            }

            AddFamily(families, readable, AvatarImportTopic.MaterialsAsMade, ShaderFamily.LilToon, ShaderFamily.MToon);
            AddFamily(families, readable, AvatarImportTopic.MaterialsClose, ShaderFamily.VrchatStandard, ShaderFamily.UnityStandard);
            AddFamily(families, readable, AvatarImportTopic.MaterialsApproximate, ShaderFamily.Poiyomi);
            AddFamily(families, unreadable, AvatarImportTopic.MaterialsUnknown, ShaderFamily.Unknown);
            if (unreadableTextures.Count > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.UnreadableTextures, unreadableTextures.Count, string.Join(", ", unreadableTextures)));
            }

            return families.ToDictionary(f => f.Key, f => f.Value.Count);
        }

        private static void AddFamily(Dictionary<ShaderFamily, List<string>> families, List<AvatarImportFinding> findings, AvatarImportTopic topic, params ShaderFamily[] members)
        {
            var names = new List<string>();
            foreach (ShaderFamily member in members)
            {
                if (families.TryGetValue(member, out List<string> list))
                {
                    names.AddRange(list.Select(n => n + " (" + member + ")"));
                }
            }

            if (names.Count > 0)
            {
                findings.Add(new AvatarImportFinding(topic, names.Count, string.Join(", ", names)));
            }
        }

        private static string ShaderName(UnityYamlDocument material, IReadOnlyDictionary<string, UnityAsset> assets, long maxTextBytes)
        {
            if (material.Body["m_Shader"] != null && material.Body["m_Shader"].TryGetObjectRef(out UnityObjectRef shader)
                && shader.Guid != null && assets.TryGetValue(shader.Guid, out UnityAsset asset)
                && asset.Extension == ".shader" && asset.BodyFile != null && asset.BodyLength <= maxTextBytes)
            {
                // Only the declared name is read; shader code is never compiled or run (detailed design 13).
                return ShaderFamilies.DeclaredName(UnityPackageReader.ReadText(asset, maxTextBytes));
            }

            return null;
        }

        // Walks every value of a document for references to material assets of the package.
        private static void CollectMaterials(YamlNode node, IReadOnlyDictionary<string, UnityAsset> assets, HashSet<string> materials)
        {
            if (node == null)
            {
                return;
            }

            if (node.Kind == YamlNodeKind.Map)
            {
                if (node.TryGetObjectRef(out UnityObjectRef reference))
                {
                    AddIfMaterial(assets, reference.Guid, materials);
                    return;
                }

                foreach (KeyValuePair<string, YamlNode> entry in node.Entries)
                {
                    CollectMaterials(entry.Value, assets, materials);
                }
            }
            else if (node.Kind == YamlNodeKind.List)
            {
                foreach (YamlNode item in node.Items)
                {
                    CollectMaterials(item, assets, materials);
                }
            }
        }

        private static void AddIfMaterial(IReadOnlyDictionary<string, UnityAsset> assets, string guid, HashSet<string> materials)
        {
            if (guid != null && assets.TryGetValue(guid, out UnityAsset asset) && asset.Extension == ".mat")
            {
                materials.Add(guid);
            }
        }

        private static float Float(YamlNode body, string field)
        {
            return body[field] != null && body[field].TryGetFloat(out float value) ? value : 0f;
        }
    }
}
