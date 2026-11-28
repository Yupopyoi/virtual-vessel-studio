using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// <see cref="IAvatarRig"/> on a model's own bones, normalized by its reference pose (VRChat avatar import
    /// detailed design 6.3): a rotation R set for a bone puts it at root × R × reference, where reference is
    /// the bone's rotation in the root's space in the T pose. So R is identity in the T pose for every model,
    /// whatever its bone axes, as UniVRM's control rig gives for VRM. Used for FBX-based models.
    /// Main thread only.
    /// </summary>
    public sealed class HumanoidRig : IAvatarRig
    {
        private readonly Transform _root;
        private readonly Transform[] _bones = new Transform[AvatarBones.Count];
        private readonly Quaternion[] _reference = new Quaternion[AvatarBones.Count];
        private readonly float[] _lengths = new float[AvatarBones.Count];
        private readonly Quaternion[] _rotations = new Quaternion[AvatarBones.Count];
        private readonly bool[] _set = new bool[AvatarBones.Count];

        // Bones the model has, parents first, so setting a parent never moves a child already set.
        private readonly int[] _order;
        private Vector3? _rootPosition;

        /// <param name="bones">The model's transform for each standard bone it has.</param>
        /// <param name="reference">
        /// Each bone's rotation in the root's space in the T pose; a bone left out keeps the rotation it has
        /// now as its reference.
        /// </param>
        public HumanoidRig(Transform root, IReadOnlyDictionary<AvatarBone, Transform> bones, IReadOnlyDictionary<AvatarBone, Quaternion> reference)
        {
            _root = root != null ? root : throw new ArgumentNullException(nameof(root));
            if (bones == null)
            {
                throw new ArgumentNullException(nameof(bones));
            }

            var depths = new int[AvatarBones.Count];
            int count = 0;
            foreach (KeyValuePair<AvatarBone, Transform> pair in bones)
            {
                int i = (int)pair.Key;
                if (pair.Value == null || i < 0 || i >= AvatarBones.Count)
                {
                    continue;
                }

                _bones[i] = pair.Value;
                _reference[i] = reference != null && reference.TryGetValue(pair.Key, out Quaternion r)
                    ? r
                    : Quaternion.Inverse(root.rotation) * pair.Value.rotation;
                depths[i] = DepthOf(pair.Value, root);
                count++;
            }

            for (int i = 0; i < AvatarBones.Count; i++)
            {
                if (_bones[i] == null)
                {
                    continue;
                }

                foreach (AvatarBone child in AvatarBones.ChildCandidates((AvatarBone)i))
                {
                    Transform childBone = _bones[(int)child];
                    if (childBone != null)
                    {
                        _lengths[i] = Vector3.Distance(_bones[i].position, childBone.position);
                        break;
                    }
                }
            }

            _order = new int[count];
            int next = 0;
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                if (_bones[i] != null)
                {
                    _order[next++] = i;
                }
            }

            Array.Sort(_order, (a, b) => depths[a] != depths[b] ? depths[a].CompareTo(depths[b]) : a.CompareTo(b));
        }

        public bool Has(AvatarBone bone)
        {
            return _bones[(int)bone] != null;
        }

        public float BoneLength(AvatarBone bone)
        {
            return _lengths[(int)bone];
        }

        /// <summary>The model's transform for <paramref name="bone"/>, or null.</summary>
        public Transform BoneTransform(AvatarBone bone)
        {
            return _bones[(int)bone];
        }

        public void SetRotation(AvatarBone bone, Quaternion rotation)
        {
            _rotations[(int)bone] = rotation;
            _set[(int)bone] = true;
        }

        public void SetRootPosition(Vector3 position)
        {
            _rootPosition = position;
        }

        /// <summary>Puts every bone in the T pose.</summary>
        public void ResetPose()
        {
            Quaternion root = _root.rotation;
            foreach (int i in _order)
            {
                _set[i] = false;
                _bones[i].rotation = root * _reference[i];
            }
        }

        /// <summary>Puts the values set since the last call on the bones.</summary>
        public void Apply()
        {
            Quaternion root = _root.rotation;
            if (_rootPosition is Vector3 position && _bones[(int)AvatarBone.Hips] != null)
            {
                _bones[(int)AvatarBone.Hips].position = _root.TransformPoint(position);
                _rootPosition = null;
            }

            foreach (int i in _order)
            {
                if (_set[i])
                {
                    _bones[i].rotation = Pose(root, _rotations[i], _reference[i]);
                    _set[i] = false;
                }
            }
        }

        /// <summary>A bone's world rotation for the normalized rotation <paramref name="rotation"/>. Pure.</summary>
        public static Quaternion Pose(Quaternion root, Quaternion rotation, Quaternion reference)
        {
            return root * rotation * reference;
        }

        /// <summary>
        /// Rotations in the root's space from local ones: <paramref name="parents"/> gives each node's parent
        /// index (-1 for a child of the root), parents before children. Pure.
        /// </summary>
        public static Quaternion[] RootSpaceRotations(IReadOnlyList<int> parents, IReadOnlyList<Quaternion> local)
        {
            var result = new Quaternion[local.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int parent = parents[i];
                result[i] = parent >= 0 && parent < i ? result[parent] * local[i] : local[i];
            }

            return result;
        }

        private static int DepthOf(Transform bone, Transform root)
        {
            int depth = 0;
            for (Transform current = bone; current != null && current != root; current = current.parent)
            {
                depth++;
            }

            return depth;
        }
    }
}
