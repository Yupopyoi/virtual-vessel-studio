using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// Reads the VRChat avatar of a prefab and reports what can and cannot be read ([2] of VRChat avatar
    /// import detailed design; 6.2, 11). It combines <see cref="VrchatDescriptor"/>,
    /// <see cref="VrchatComponents"/>, and <see cref="VrchatMaterials"/>, then turns their readings into
    /// findings in a fixed order. Works on a <see cref="PrefabResolver"/> and creates no Unity objects.
    /// </summary>
    public static class VrchatAvatarReader
    {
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
            KeyValuePair<string, UnityYamlDocument> descriptor = documents.FirstOrDefault(d => VrchatComponents.Classify(d.Value, assets) == VrchatComponent.AvatarDescriptor);
            if (descriptor.Value == null)
            {
                return (null, null);
            }

            // The mouth mesh tells which model the avatar is made of; otherwise the first model instance.
            YamlNode body = descriptor.Value.Body;
            ResolvedObject mouthMesh = VrchatDescriptor.Resolve(resolver, descriptor.Key, body, "VisemeSkinnedMesh");
            string modelGuid = mouthMesh.Kind == ResolvedKind.Model ? mouthMesh.AssetGuid : FirstModel(resolver, documents);
            ModelImporterSettings model = resolver.Model(modelGuid);
            string mouthMeshPath = mouthMesh.Kind == ResolvedKind.Model && mouthMesh.ModelObject != null ? string.Join("/", mouthMesh.ModelObject.Path) : null;

            var face = new FaceReading(
                VrchatDescriptor.ReadHumanoid(model),
                VrchatDescriptor.ReadMouth(body),
                mouthMeshPath,
                VrchatDescriptor.ReadBlink(body),
                VrchatDescriptor.CountExpressionClips(assets, maxTextBytes));
            string eyes = VrchatDescriptor.EyeSource(resolver, descriptor.Key, body, face.Humanoid.Bones);
            ComponentReading components = VrchatComponents.Read(resolver, assets, documents);
            MaterialReading materials = VrchatMaterials.Read(assets, documents, model, maxTextBytes);

            var description = new VrchatAvatarDescription(
                prefabGuid,
                modelGuid,
                face.Humanoid.Bones,
                face.Mouth.Shapes,
                mouthMeshPath,
                face.Blink,
                components.PhysBones,
                materials.Counts,
                VrchatFaceSetup.Read(resolver, descriptor.Key, body, face.Mouth));
            return (description, BuildReport(face, eyes, components, materials));
        }

        /// <summary>
        /// Reads the avatar of a prefab without the avatar descriptor that shows a model set up as a Unity Humanoid
        /// (<see cref="ModelPrefab"/>). The mouth and blink are guessed from the names of the BlendShapes of
        /// <paramref name="scene"/>, the model's file as read; null reads it here, and a file that cannot be read
        /// gives no face. Null when the prefab carries a descriptor (<see cref="Read"/> reads it) or shows no
        /// humanoid model.
        /// </summary>
        public static (VrchatAvatarDescription Description, AvatarImportReport Report) ReadModelPrefab(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            string prefabGuid,
            long maxTextBytes,
            FbxScene scene = null)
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
            if (documents.Any(d => VrchatComponents.Classify(d.Value, assets) == VrchatComponent.AvatarDescriptor))
            {
                return (null, null);
            }

            string modelGuid = ModelPrefab.ModelOf(resolver, documents).ModelGuid;
            ModelImporterSettings model = resolver.Model(modelGuid);
            if (model == null || !assets.TryGetValue(modelGuid, out UnityAsset modelAsset))
            {
                return (null, null);
            }

            FbxScene shown = scene ?? TryReadScene(modelAsset, model);
            FaceGuess guess = FaceShapeGuess.Guess(shown != null ? ModelPrefab.ShapesOf(shown) : Array.Empty<MeshShapes>());
            string mouthMeshPath = guess.MouthPath != null ? string.Join("/", guess.MouthPath) : null;
            IReadOnlyList<int> blink = guess.Blinks.Count > 0 ? new[] { guess.Blinks[0].Shape } : Array.Empty<int>();
            var face = new FaceReading(
                VrchatDescriptor.ReadHumanoid(model),
                new MouthReading(guess.MouthShapes, null),
                mouthMeshPath,
                blink,
                VrchatDescriptor.CountExpressionClips(assets, maxTextBytes));
            HumanoidReading humanoid = face.Humanoid;
            string eyes = humanoid.Bones.ContainsKey(AvatarBone.LeftEye) && humanoid.Bones.ContainsKey(AvatarBone.RightEye) ? "humanoid" : null;
            ComponentReading components = VrchatComponents.Read(resolver, assets, documents);
            MaterialReading materials = VrchatMaterials.Read(assets, documents, model, maxTextBytes);
            var description = new VrchatAvatarDescription(
                prefabGuid,
                modelGuid,
                humanoid.Bones,
                guess.MouthShapes,
                mouthMeshPath,
                blink,
                components.PhysBones,
                materials.Counts,
                ModelPrefab.FaceOf(guess));
            return (description, BuildReport(face, eyes, components, materials));
        }

        /// <summary>The model's file as the loader reads it, or null when it cannot be read.</summary>
        public static FbxScene TryReadScene(UnityAsset modelAsset, ModelImporterSettings model)
        {
            if (modelAsset?.BodyFile == null || model == null)
            {
                return null;
            }

            try
            {
                return FbxReader.Read(modelAsset.BodyFile, new FbxReadOptions(model.Meshes.GlobalScale, model.Meshes.UseFileScale));
            }
            catch (FbxReadException)
            {
                return null;
            }
        }

        /// <summary>What the descriptor and the Humanoid mapping gave.</summary>
        public sealed class FaceReading
        {
            public FaceReading(HumanoidReading humanoid, MouthReading mouth, string mouthMeshPath, IReadOnlyList<int> blink, int expressionClips)
            {
                Humanoid = humanoid;
                Mouth = mouth;
                MouthMeshPath = mouthMeshPath;
                Blink = blink;
                ExpressionClips = expressionClips;
            }

            public HumanoidReading Humanoid { get; }

            public MouthReading Mouth { get; }

            public string MouthMeshPath { get; }

            public IReadOnlyList<int> Blink { get; }

            public int ExpressionClips { get; }
        }

        /// <summary>
        /// The findings for the readings, readable and unreadable each in a fixed order (body, face,
        /// components, materials, then missing references). Pure.
        /// </summary>
        public static AvatarImportReport BuildReport(FaceReading face, string eyes, ComponentReading components, MaterialReading materials)
        {
            var readable = new List<AvatarImportFinding>();
            var unreadable = new List<AvatarImportFinding>();

            HumanoidReading humanoid = face.Humanoid;
            if (humanoid.NotHumanoid != null)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.NotHumanoid, 1, humanoid.NotHumanoid));
            }
            else
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.HumanBones, humanoid.Bones.Count, string.Empty));
                if (humanoid.MissingRequired.Count > 0)
                {
                    unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MissingRequiredBones, humanoid.MissingRequired.Count, string.Join(", ", humanoid.MissingRequired)));
                }
            }

            if (face.Mouth.NotShapes != null)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MouthNotShapes, 1, face.Mouth.NotShapes));
            }
            else
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.MouthShapes, face.Mouth.Shapes.Count, string.Join(", ", face.Mouth.Shapes.Values)));
            }

            if (face.Blink.Count > 0 && face.Blink[0] >= 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.Blink, 1, "shape " + face.Blink[0]));
            }

            if (eyes != null)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.EyeBones, 2, eyes));
            }

            if (face.ExpressionClips > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.ExpressionClips, face.ExpressionClips, string.Empty));
            }

            AddCount(readable, AvatarImportTopic.SecondaryMotion, components.PhysBones.Count, string.Join(", ", components.PhysBones.Select(p => p.RootPath)));
            AddCount(readable, AvatarImportTopic.SecondaryMotionColliders, components.Colliders, string.Empty);
            AddCount(readable, AvatarImportTopic.Constraints, components.Constraints, string.Empty);
            AddCount(unreadable, AvatarImportTopic.UnsupportedConstraints, components.UnsupportedConstraints.Count, string.Join(", ", components.UnsupportedConstraints.Select(k => k.ToString()).Distinct()));
            AddCount(unreadable, AvatarImportTopic.Contacts, components.Contacts, string.Empty);
            AddCount(unreadable, AvatarImportTopic.OtherToolComponents, components.OtherToolComponents, "scripts " + string.Join(", ", components.OtherToolScripts));

            AddFamilies(readable, AvatarImportTopic.MaterialsAsMade, materials);
            AddFamilies(readable, AvatarImportTopic.MaterialsClose, materials);
            AddFamilies(readable, AvatarImportTopic.MaterialsApproximate, materials);
            AddFamilies(unreadable, AvatarImportTopic.MaterialsUnknown, materials);
            AddCount(unreadable, AvatarImportTopic.UnreadableTextures, materials.UnreadableTextures.Count, string.Join(", ", materials.UnreadableTextures));

            var missing = new List<string>();
            if (face.Mouth.Shapes.Count > 0 && face.MouthMeshPath == null)
            {
                missing.Add("mouth mesh");
            }

            missing.AddRange(Enumerable.Repeat("PhysBone root", components.UnresolvedPhysBoneRoots));
            AddCount(unreadable, AvatarImportTopic.MissingReferences, missing.Count, string.Join(", ", missing));
            return new AvatarImportReport(readable, unreadable);
        }

        private static void AddCount(List<AvatarImportFinding> findings, AvatarImportTopic topic, int count, string detail)
        {
            if (count > 0)
            {
                findings.Add(new AvatarImportFinding(topic, count, detail));
            }
        }

        private static void AddFamilies(List<AvatarImportFinding> findings, AvatarImportTopic topic, MaterialReading materials)
        {
            var names = new List<string>();
            foreach (ShaderFamily member in ShaderFamilies.Reported(topic))
            {
                if (materials.NamesByFamily.TryGetValue(member, out IReadOnlyList<string> list))
                {
                    names.AddRange(list.Select(n => n + " (" + member + ")"));
                }
            }

            AddCount(findings, topic, names.Count, string.Join(", ", names));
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
    }
}
