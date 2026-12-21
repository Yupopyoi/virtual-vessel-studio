using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// The T pose of a VRChat avatar's model from the reference skeleton Unity stores in its .meta (VRChat
    /// avatar import detailed design 6.3): each standard bone's rotation in the root's space, for
    /// <see cref="HumanoidRig"/>. Pure.
    /// </summary>
    public static class VrchatReferencePose
    {
        /// <summary>
        /// The rotations of the bones in <paramref name="bones"/> (node names by standard bone). A bone
        /// whose node is not in the skeleton is left out, so the rig takes its current rotation instead.
        /// The skeleton's first node is the model's root, which the avatar root stands for. Older .meta files leave
        /// the parents' names empty; <paramref name="parentOf"/> then names a node's parent from the model file's
        /// own tree (null for a node at the top), so the tree is the file's and the turns the skeleton's.
        /// </summary>
        public static Dictionary<AvatarBone, Quaternion> Rotations(
            IReadOnlyList<SkeletonNode> skeleton, IReadOnlyDictionary<AvatarBone, string> bones, Func<string, string> parentOf = null)
        {
            var result = new Dictionary<AvatarBone, Quaternion>();
            if (skeleton == null || skeleton.Count < 2 || bones == null)
            {
                return result;
            }

            // The skeleton names parents by name; the first node of a name is taken, as Unity's Avatar does.
            var index = new Dictionary<string, int>();
            var parents = new int[skeleton.Count - 1];
            var local = new Quaternion[skeleton.Count - 1];
            for (int i = 1; i < skeleton.Count; i++)
            {
                SkeletonNode node = skeleton[i];
                string parentName = string.IsNullOrEmpty(node.ParentName) && parentOf != null ? parentOf(node.Name) : node.ParentName;
                parents[i - 1] = index.TryGetValue(parentName ?? string.Empty, out int parent) ? parent : -1;
                local[i - 1] = Normalized(new Quaternion(node.RotationX, node.RotationY, node.RotationZ, node.RotationW));
                if (!index.ContainsKey(node.Name))
                {
                    index.Add(node.Name, i - 1);
                }
            }

            Quaternion[] rootSpace = HumanoidRig.RootSpaceRotations(parents, local);
            foreach (KeyValuePair<AvatarBone, string> bone in bones)
            {
                if (bone.Value != null && index.TryGetValue(bone.Value, out int i))
                {
                    result[bone.Key] = rootSpace[i];
                }
            }

            return result;
        }

        /// <summary>A unit quaternion from one read as text, identity for a zero one. Pure.</summary>
        internal static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return length > 1e-6f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }
    }
}
