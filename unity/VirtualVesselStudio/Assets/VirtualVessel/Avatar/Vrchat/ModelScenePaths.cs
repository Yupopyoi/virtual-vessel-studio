using System;
using System.Collections.Generic;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// The paths of a model's nodes below its root ("Armature/Hips"), and the file IDs Unity gives them, for avatars
    /// and outfits built from a model. Pure.
    /// </summary>
    public sealed class ModelScenePaths
    {
        private ModelScenePaths(IReadOnlyList<string> paths, IReadOnlyDictionary<long, string> byFileId)
        {
            Paths = paths;
            ByFileId = byFileId;
        }

        public IReadOnlyList<string> Paths { get; }

        /// <summary>The path of each GameObject, Transform, and renderer by its file ID.</summary>
        public IReadOnlyDictionary<long, string> ByFileId { get; }

        public static ModelScenePaths Of(FbxScene scene)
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

            return new ModelScenePaths(paths, byFileId);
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
