using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>A body shape an outfit changes, as the user sees and switches it (avatar outfits detailed design 7).</summary>
    public sealed class OutfitShapeState
    {
        public OutfitShapeState(string shape, bool delete, bool applied)
        {
            Shape = shape;
            Delete = delete;
            Applied = applied;
        }

        public string Shape { get; }

        /// <summary>The outfit hides the skin the shape moves, rather than setting its weight.</summary>
        public bool Delete { get; }

        /// <summary>Whether it is applied: by the outfit's default, or the user's choice.</summary>
        public bool Applied { get; }
    }

    /// <summary>
    /// The avatar outfits are put on while it is built, shared by its outfits. Main thread only.
    /// </summary>
    public sealed class OutfitAvatar
    {
        /// <param name="humanBone">The avatar's transform of a human bone, or null.</param>
        /// <param name="created">Receives the meshes copied to delete triangles, destroyed with the avatar.</param>
        public OutfitAvatar(Transform root, Func<AvatarBone, Transform> humanBone, List<Object> created)
        {
            Root = root ? root : throw new ArgumentNullException(nameof(root));
            HumanBone = humanBone;
            Created = created;
            Own = new HashSet<Transform>(root.GetComponentsInChildren<Transform>(true));
        }

        public Transform Root { get; }

        public Func<AvatarBone, Transform> HumanBone { get; }

        /// <summary>The avatar's own objects, taken before any outfit; bones are matched only to them.</summary>
        public ISet<Transform> Own { get; }

        /// <summary>The avatar meshes already copied to delete triangles, so each is copied once.</summary>
        public Dictionary<SkinnedMeshRenderer, Mesh> MeshCopies { get; } = new Dictionary<SkinnedMeshRenderer, Mesh>();

        public List<Object> Created { get; }
    }

    /// <summary>What putting one outfit on did, for the log, the report, and the outfit's body shapes.</summary>
    public sealed class OutfitAssembly
    {
        public OutfitAssembly(int matched, int unmatched, int missing, IReadOnlyList<OutfitShapeState> shapes, OutfitShapeSyncs syncs)
        {
            Matched = matched;
            Unmatched = unmatched;
            Missing = missing;
            Shapes = shapes;
            Syncs = syncs;
        }

        /// <summary>Outfit bones fitted to an avatar bone of the same name.</summary>
        public int Matched { get; }

        /// <summary>Outfit bones with no avatar bone of their name, which move with their parent.</summary>
        public int Unmatched { get; }

        /// <summary>Paths of the plan that name nothing.</summary>
        public int Missing { get; }

        public IReadOnlyList<OutfitShapeState> Shapes { get; }

        public OutfitShapeSyncs Syncs { get; }
    }

    /// <summary>
    /// Puts an outfit's objects on an avatar by an <see cref="OutfitPlan"/> (avatar outfits detailed design 7),
    /// with the same result as Modular Avatar: each outfit bone matched by name becomes a child of the avatar
    /// bone, keeping where it is, so the outfit's meshes and their bind poses stay as made and follow the avatar;
    /// bones without a match stay under their outfit parent. Knows no file format. Main thread only.
    /// </summary>
    public static class OutfitAssembler
    {
        /// <param name="avatar">The avatar; the outfit is put under its root, in the pose the outfit was made for.</param>
        /// <param name="shapeChoices">The user's choice for each body shape (0 off, other values on); others as the outfit says.</param>
        public static OutfitAssembly Apply(OutfitAvatar avatar, Transform outfitRoot, OutfitPlan plan, IReadOnlyDictionary<string, float> shapeChoices)
        {
            if (avatar == null || outfitRoot == null || plan == null)
            {
                throw new ArgumentNullException(avatar == null ? nameof(avatar) : outfitRoot == null ? nameof(outfitRoot) : nameof(plan));
            }

            Transform avatarRoot = avatar.Root;
            outfitRoot.SetParent(avatarRoot, true);
            int missing = 0;

            // Every path is found before anything moves, as moving changes the paths.
            var merges = new List<(Transform Outfit, Transform Avatar, OutfitMerge Merge)>();
            foreach (OutfitMerge merge in plan.Merges)
            {
                Transform outfit = Find(outfitRoot, merge.OutfitPath);
                Transform bone = Find(avatarRoot, merge.AvatarPath);
                if (outfit == null || bone == null)
                {
                    missing++;
                    continue;
                }

                merges.Add((outfit, bone, merge));
            }

            var attachments = new List<(Transform Object, Transform Bone, OutfitAttachMode Mode)>();
            foreach (OutfitAttachment attachment in plan.Attachments)
            {
                Transform target = Find(outfitRoot, attachment.ObjectPath);
                Transform bone = attachment.AvatarPath != null ? Find(avatarRoot, attachment.AvatarPath) : avatar.HumanBone?.Invoke(attachment.Bone);
                bone = bone != null && attachment.SubPath.Length > 0 ? Find(bone, attachment.SubPath) : bone;
                if (target == null || bone == null)
                {
                    missing++;
                    continue;
                }

                attachments.Add((target, bone, attachment.Mode));
            }

            List<(Transform Object, bool Shown)> visibility = Resolve(outfitRoot, plan.Visibility.Select(v => (v.ObjectPath, v.Shown)), ref missing);
            List<(Transform Object, Vector3 Scale)> scales = Resolve(outfitRoot, plan.Scales.Select(s => (s.ObjectPath, s.Scale)), ref missing);
            List<(Transform Object, OutfitMeshSettings Settings)> meshSettings = Resolve(outfitRoot, plan.MeshSettings.Select(m => (m.ObjectPath, m)), ref missing);
            OutfitShapeSyncs syncs = OutfitShapeSyncs.Build(avatarRoot, outfitRoot, plan.ShapeSyncs, ref missing);

            foreach ((Transform o, bool shown) in visibility)
            {
                o.gameObject.SetActive(shown);
            }

            foreach ((Transform o, Vector3 scale) in scales)
            {
                o.localScale = Vector3.Scale(o.localScale, scale);
            }

            foreach ((Transform o, OutfitMeshSettings settings) in meshSettings)
            {
                ApplyMeshSettings(o, settings, avatarRoot);
            }

            int matched = 0;
            int unmatched = 0;
            foreach ((Transform outfit, Transform bone, OutfitMerge merge) in merges)
            {
                (int m, int u) = MergeChildren(outfit, bone, merge.Prefix, merge.Suffix, avatar.Own);
                matched += m;
                unmatched += u;
            }

            foreach ((Transform o, Transform bone, OutfitAttachMode mode) in attachments)
            {
                Attach(o, bone, mode);
            }

            IReadOnlyList<OutfitShapeState> shapes = ApplyShapes(avatarRoot, plan.ShapeChanges, shapeChoices, avatar.MeshCopies, avatar.Created, ref missing);
            return new OutfitAssembly(matched, unmatched, missing, shapes, syncs);
        }

        /// <summary>
        /// The name of an outfit bone with its prefix and suffix removed, or null when it lacks them, so it
        /// matches no avatar bone (as Modular Avatar's Merge Armature does). Pure.
        /// </summary>
        public static string StripName(string name, string prefix, string suffix)
        {
            if (name == null)
            {
                return null;
            }

            prefix ??= string.Empty;
            suffix ??= string.Empty;
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal) || name.Length < prefix.Length + suffix.Length)
            {
                return null;
            }

            return name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
        }

        /// <summary>
        /// Fits the children of <paramref name="outfit"/> to the children of <paramref name="avatar"/> with the
        /// same name, depth first: a match becomes a child of its avatar bone, keeping its world pose. Only the
        /// avatar's <paramref name="own"/> objects are matched, so an outfit never merges into another outfit's bones.
        /// Returns the counts of matched and unmatched bones.
        /// </summary>
        private static (int Matched, int Unmatched) MergeChildren(Transform outfit, Transform avatar, string prefix, string suffix, ISet<Transform> own)
        {
            int matched = 0;
            int unmatched = 0;
            var children = new List<Transform>();
            foreach (Transform child in outfit)
            {
                children.Add(child);
            }

            foreach (Transform child in children)
            {
                string name = StripName(child.name, prefix, suffix);
                Transform match = name != null ? DirectChild(avatar, name, own) : null;
                if (match == null)
                {
                    unmatched += CountBelow(child);
                    continue;
                }

                (int m, int u) = MergeChildren(child, match, prefix, suffix, own);
                matched += m + 1;
                unmatched += u;

                // The outfit's bone keeps its offset from the avatar's, so its meshes' bind poses still hold.
                child.SetParent(match, true);
            }

            return (matched, unmatched);
        }

        private static int CountBelow(Transform t)
        {
            int count = 1;
            foreach (Transform child in t)
            {
                count += CountBelow(child);
            }

            return count;
        }

        private static Transform DirectChild(Transform parent, string name, ISet<Transform> own)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name && own.Contains(child))
                {
                    return child;
                }
            }

            return null;
        }

        private static void Attach(Transform o, Transform bone, OutfitAttachMode mode)
        {
            Vector3 position = o.position;
            Quaternion rotation = o.rotation;
            o.SetParent(bone, false);
            switch (mode)
            {
                case OutfitAttachMode.AtBone:
                    o.localPosition = Vector3.zero;
                    o.localRotation = Quaternion.identity;
                    break;
                case OutfitAttachMode.KeepRotation:
                    o.localPosition = Vector3.zero;
                    o.rotation = rotation;
                    break;
                case OutfitAttachMode.KeepPosition:
                    o.position = position;
                    o.localRotation = Quaternion.identity;
                    break;
                default:
                    o.SetPositionAndRotation(position, rotation);
                    break;
            }
        }

        private static void ApplyMeshSettings(Transform owner, OutfitMeshSettings settings, Transform avatarRoot)
        {
            Transform anchor = settings.ProbeAnchorPath != null ? Find(avatarRoot, settings.ProbeAnchorPath) : null;
            Transform rootBone = settings.RootBonePath != null ? Find(avatarRoot, settings.RootBonePath) : null;
            foreach (Renderer renderer in owner.GetComponentsInChildren<Renderer>(true))
            {
                if (anchor != null)
                {
                    renderer.probeAnchor = anchor;
                }

                if (rootBone != null && renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.rootBone = rootBone;
                    if (settings.Bounds is Bounds bounds)
                    {
                        skinned.localBounds = bounds;
                    }
                }
            }
        }

        private static IReadOnlyList<OutfitShapeState> ApplyShapes(
            Transform avatarRoot,
            IReadOnlyList<OutfitShapeChange> changes,
            IReadOnlyDictionary<string, float> choices,
            Dictionary<SkinnedMeshRenderer, Mesh> meshCopies,
            List<Object> created,
            ref int missing)
        {
            var states = new List<OutfitShapeState>();
            foreach (OutfitShapeChange change in changes)
            {
                var renderer = Find(avatarRoot, change.RendererPath)?.GetComponent<SkinnedMeshRenderer>();
                int index = renderer != null && renderer.sharedMesh != null ? renderer.sharedMesh.GetBlendShapeIndex(change.Shape) : -1;
                if (index < 0)
                {
                    missing++;
                    continue;
                }

                bool applied = !(choices != null && choices.TryGetValue(change.Shape, out float choice) && choice == 0f);
                if (!states.Any(s => s.Shape == change.Shape))
                {
                    states.Add(new OutfitShapeState(change.Shape, change.Delete, applied));
                }

                if (!applied)
                {
                    continue;
                }

                if (!change.Delete)
                {
                    renderer.SetBlendShapeWeight(index, Mathf.Clamp(change.Value, 0f, 100f));
                    continue;
                }

                if (!meshCopies.TryGetValue(renderer, out Mesh copy))
                {
                    copy = Object.Instantiate(renderer.sharedMesh);
                    copy.name = renderer.sharedMesh.name;
                    created?.Add(copy);
                    meshCopies[renderer] = copy;
                    renderer.sharedMesh = copy;
                }

                var deltas = new Vector3[copy.vertexCount];
                copy.GetBlendShapeFrameVertices(index, copy.GetBlendShapeFrameCount(index) - 1, deltas, null, null);
                bool[] moved = OutfitShapes.Moved(deltas, change.Threshold);
                for (int s = 0; s < copy.subMeshCount; s++)
                {
                    copy.SetTriangles(OutfitShapes.WithoutMoved(copy.GetTriangles(s), moved), s, false);
                }
            }

            return states;
        }

        private static List<(Transform, T)> Resolve<T>(Transform root, IEnumerable<(string Path, T Value)> items, ref int missing)
        {
            var result = new List<(Transform, T)>();
            foreach ((string path, T value) in items)
            {
                Transform t = Find(root, path);
                if (t == null)
                {
                    missing++;
                    continue;
                }

                result.Add((t, value));
            }

            return result;
        }

        /// <summary>The object at <paramref name="path"/> below <paramref name="root"/> (empty for the root itself), or null.</summary>
        public static Transform Find(Transform root, string path)
        {
            if (root == null || path == null)
            {
                return null;
            }

            return path.Length == 0 ? root : root.Find(path);
        }
    }

    /// <summary>Hiding skin under clothes by the vertices a shape moves (avatar outfits detailed design 7). Pure.</summary>
    public static class OutfitShapes
    {
        /// <summary>Which vertices move farther than <paramref name="threshold"/>.</summary>
        public static bool[] Moved(IReadOnlyList<Vector3> deltas, float threshold)
        {
            var moved = new bool[deltas.Count];
            float limit = threshold * threshold;
            for (int i = 0; i < moved.Length; i++)
            {
                moved[i] = deltas[i].sqrMagnitude > limit;
            }

            return moved;
        }

        /// <summary>The triangles with no moved vertex, as Modular Avatar's Shape Changer deletes the rest.</summary>
        public static int[] WithoutMoved(int[] triangles, IReadOnlyList<bool> moved)
        {
            var kept = new List<int>(triangles.Length);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                if (!moved[triangles[i]] && !moved[triangles[i + 1]] && !moved[triangles[i + 2]])
                {
                    kept.Add(triangles[i]);
                    kept.Add(triangles[i + 1]);
                    kept.Add(triangles[i + 2]);
                }
            }

            return kept.ToArray();
        }
    }

    /// <summary>
    /// Face shapes of the avatar copied to outfit meshes every frame, after the face (avatar outfits detailed
    /// design 6.3, Blendshape Sync). Main thread only.
    /// </summary>
    public sealed class OutfitShapeSyncs
    {
        private readonly (SkinnedMeshRenderer From, int FromIndex, SkinnedMeshRenderer To, int ToIndex)[] _pairs;

        private OutfitShapeSyncs((SkinnedMeshRenderer, int, SkinnedMeshRenderer, int)[] pairs)
        {
            _pairs = pairs;
        }

        public int Count => _pairs.Length;

        public static OutfitShapeSyncs None { get; } = new OutfitShapeSyncs(Array.Empty<(SkinnedMeshRenderer, int, SkinnedMeshRenderer, int)>());

        /// <summary>Copies each weight; a renderer destroyed meanwhile is skipped.</summary>
        public void Apply()
        {
            foreach ((SkinnedMeshRenderer from, int fromIndex, SkinnedMeshRenderer to, int toIndex) in _pairs)
            {
                if (from != null && to != null)
                {
                    to.SetBlendShapeWeight(toIndex, from.GetBlendShapeWeight(fromIndex));
                }
            }
        }

        /// <summary>The pairs of <paramref name="syncs"/> that exist; the others count as missing.</summary>
        internal static OutfitShapeSyncs Build(Transform avatarRoot, Transform outfitRoot, IReadOnlyList<OutfitShapeSync> syncs, ref int missing)
        {
            var pairs = new List<(SkinnedMeshRenderer, int, SkinnedMeshRenderer, int)>();
            foreach (OutfitShapeSync sync in syncs)
            {
                var from = OutfitAssembler.Find(avatarRoot, sync.AvatarRendererPath)?.GetComponent<SkinnedMeshRenderer>();
                var to = OutfitAssembler.Find(outfitRoot, sync.OutfitRendererPath)?.GetComponent<SkinnedMeshRenderer>();
                int fromIndex = from != null && from.sharedMesh != null ? from.sharedMesh.GetBlendShapeIndex(sync.AvatarShape) : -1;
                int toIndex = to != null && to.sharedMesh != null ? to.sharedMesh.GetBlendShapeIndex(sync.OutfitShape) : -1;
                if (fromIndex < 0 || toIndex < 0)
                {
                    missing++;
                    continue;
                }

                pairs.Add((from, fromIndex, to, toIndex));
            }

            return pairs.Count == 0 ? None : new OutfitShapeSyncs(pairs.ToArray());
        }

        /// <summary>All of <paramref name="parts"/> as one.</summary>
        public static OutfitShapeSyncs Combine(IEnumerable<OutfitShapeSyncs> parts)
        {
            var pairs = parts.Where(p => p != null).SelectMany(p => p._pairs).ToArray();
            return pairs.Length == 0 ? None : new OutfitShapeSyncs(pairs);
        }
    }
}
