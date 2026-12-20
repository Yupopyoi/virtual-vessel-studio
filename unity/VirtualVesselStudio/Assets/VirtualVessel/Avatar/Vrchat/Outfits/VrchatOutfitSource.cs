using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// What an outfit prefab of a package is made of (avatar outfits detailed design 8.2): its model, the
    /// model's FBX scene, the prefab's changes to it, its PhysBones, and its Modular Avatar components. A
    /// prefab unpacked from its model (6.4) is read as an instance of the model. Reading only; no Unity objects.
    /// </summary>
    public sealed class VrchatOutfitSource
    {
        private VrchatOutfitSource(
            string prefabGuid,
            string name,
            string modelGuid,
            ModelImporterSettings model,
            FbxScene scene,
            IReadOnlyList<ModelModification> changes,
            VrchatMotionSetup motion,
            ModularAvatarReading modularAvatar,
            IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            PrefabGuid = prefabGuid;
            Name = name;
            ModelGuid = modelGuid;
            Model = model;
            Scene = scene;
            Changes = changes;
            Motion = motion;
            ModularAvatar = modularAvatar;
            Documents = documents;
        }

        public string PrefabGuid { get; }

        /// <summary>The prefab's file name, the outfit's name.</summary>
        public string Name { get; }

        public string ModelGuid { get; }

        public ModelImporterSettings Model { get; }

        public FbxScene Scene { get; }

        public IReadOnlyList<ModelModification> Changes { get; }

        public VrchatMotionSetup Motion { get; }

        public ModularAvatarReading ModularAvatar { get; }

        /// <summary>The documents of the prefab and its sources.</summary>
        public IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> Documents { get; }

        /// <summary>
        /// Reads the outfit of <paramref name="prefabGuid"/>; null when the prefab is an avatar or uses no model of
        /// the package. <paramref name="readScene"/> reads a model's FBX, so callers can share one read between prefabs.
        /// </summary>
        /// <exception cref="FbxReadException">The model's FBX cannot be read.</exception>
        /// <exception cref="UnityYamlException">An asset is not readable Unity text.</exception>
        public static VrchatOutfitSource Read(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            string prefabGuid,
            Func<string, FbxScene> readScene)
        {
            List<KeyValuePair<string, UnityYamlDocument>> documents = resolver.DocumentsWithSources(prefabGuid).ToList();
            if (documents.Count == 0 || documents.Any(d => VrchatComponents.Classify(d.Value, assets) == VrchatComponent.AvatarDescriptor))
            {
                return null;
            }

            (string modelGuid, string unpacked) = UnpackedPrefab.FindModel(documents, guid => resolver.Model(guid) != null);
            ModelImporterSettings model = resolver.Model(modelGuid);
            if (modelGuid == null || model == null || !assets.TryGetValue(modelGuid, out UnityAsset modelAsset) || modelAsset.BodyFile == null)
            {
                return null;
            }

            FbxScene scene = readScene(modelGuid);
            ModelScenePaths paths = ModelScenePaths.Of(scene);
            resolver.KnowModelObjects(modelGuid, paths.ByFileId.Keys);
            var changes = new List<ModelModification>();
            if (unpacked != null)
            {
                IReadOnlyDictionary<long, UnityYamlDocument> prefab = resolver.Prefab(unpacked);
                Dictionary<long, long> aliases = UnpackedPrefab.Aliases(prefab, new HashSet<string>(paths.Paths, StringComparer.Ordinal));
                resolver.Alias(unpacked, modelGuid, aliases);
                changes.AddRange(UnpackedPrefab.Modifications(prefab, aliases));
            }

            changes.AddRange(PrefabModifications.Collect(resolver, prefabGuid, modelGuid));
            VrchatMotionSetup motion = VrchatMotionSetup.Read(resolver, assets, documents, modelGuid);
            ModularAvatarReading modularAvatar = ModularAvatarReader.Read(resolver, assets, documents, modelGuid, motion);
            string name = System.IO.Path.GetFileNameWithoutExtension(assets.TryGetValue(prefabGuid, out UnityAsset asset) ? asset.PathName : prefabGuid);
            return new VrchatOutfitSource(prefabGuid, name, modelGuid, model, scene, changes, motion, modularAvatar, documents);
        }
    }
}
