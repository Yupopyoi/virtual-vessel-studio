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

            (string modelGuid, string unpacked) = FindModel(resolver, documents);
            ModelImporterSettings model = resolver.Model(modelGuid);
            if (modelGuid == null || model == null || !assets.TryGetValue(modelGuid, out UnityAsset modelAsset) || modelAsset.BodyFile == null)
            {
                return null;
            }

            FbxScene scene = readScene(modelGuid);
            OutfitScenePaths paths = OutfitScenePaths.Of(scene);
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

        /// <summary>
        /// The model the outfit is built from: the first model instance of the prefab and its sources, or, for a
        /// prefab unpacked from its model, the model its renderers take meshes from (with that prefab's GUID).
        /// </summary>
        private static (string ModelGuid, string UnpackedPrefab) FindModel(PrefabResolver resolver, IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                if (document.Value.ClassId == 1001 && document.Value.Body["m_SourcePrefab"] != null
                    && document.Value.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source)
                    && resolver.Model(source.Guid) != null)
                {
                    return (source.Guid, null);
                }
            }

            string model = UnpackedPrefab.MeshModel(documents.Select(d => d.Value), guid => resolver.Model(guid) != null);
            if (model == null)
            {
                return (null, null);
            }

            // The prefab whose own renderers use the model is the one unpacked from it.
            string unpacked = documents
                .Where(d => (d.Value.ClassId == 137 || d.Value.ClassId == 33) && !d.Value.Stripped
                    && d.Value.Body["m_Mesh"] != null && d.Value.Body["m_Mesh"].TryGetObjectRef(out UnityObjectRef mesh) && mesh.Guid == model)
                .Select(d => d.Key)
                .FirstOrDefault();
            return (model, unpacked);
        }
    }

    /// <summary>The paths of a model's nodes below its root ("Armature/Hips"), and the file IDs Unity gives them. Pure.</summary>
    public sealed class OutfitScenePaths
    {
        private OutfitScenePaths(IReadOnlyList<string> paths, IReadOnlyDictionary<long, string> byFileId)
        {
            Paths = paths;
            ByFileId = byFileId;
        }

        public IReadOnlyList<string> Paths { get; }

        /// <summary>The path of each GameObject, Transform, and renderer by its file ID.</summary>
        public IReadOnlyDictionary<long, string> ByFileId { get; }

        public static OutfitScenePaths Of(FbxScene scene)
        {
            var paths = new string[scene.Nodes.Count];
            var byFileId = new Dictionary<long, string>();
            Add(byFileId, Array.Empty<string>(), string.Empty);
            for (int i = 0; i < paths.Length; i++)
            {
                var names = new List<string>();
                for (int n = i; n >= 0 && n < scene.Nodes.Count && names.Count <= scene.Nodes.Count; n = scene.Nodes[n].Parent)
                {
                    names.Insert(0, scene.Nodes[n].Name);
                }

                paths[i] = string.Join("/", names);
                Add(byFileId, names, paths[i]);
            }

            return new OutfitScenePaths(paths, byFileId);
        }

        /// <summary>The path of <paramref name="o"/> as read, before the prefab renames anything; null when unknown.</summary>
        public string PathOf(SpringObject o, VrchatMotionSetup motion)
        {
            if (o.Added >= 0)
            {
                if (o.Added >= motion.Added.Count)
                {
                    return null;
                }

                AddedObject added = motion.Added[o.Added];
                string parent = added.Parent.Added == o.Added ? null : PathOf(added.Parent, motion);
                return parent == null ? null : parent.Length == 0 ? added.Name : parent + "/" + added.Name;
            }

            return o.ModelFileId != 0 && ByFileId.TryGetValue(o.ModelFileId, out string path) ? path : null;
        }

        private static void Add(Dictionary<long, string> byFileId, IReadOnlyList<string> names, string path)
        {
            byFileId[UnityFileId.FromKey(UnityFileId.GameObjectKey(names))] = path;
            foreach (string type in new[] { "Transform", "SkinnedMeshRenderer", "MeshRenderer", "MeshFilter" })
            {
                byFileId[UnityFileId.FromKey(UnityFileId.ComponentKey(names, type))] = path;
            }
        }
    }
}
