using System;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// What every <see cref="IAvatarRig"/> works out from its bones once, when the model loads: the bone
    /// lengths and the order to apply rotations in. Shared by the rigs of each format. Reads the transforms
    /// it is given and changes nothing.
    /// </summary>
    public static class RigBones
    {
        /// <summary>
        /// Each bone's distance to its first present child candidate (<see cref="AvatarBones.ChildCandidates"/>),
        /// in the current pose; 0 for a bone without one. <paramref name="bones"/> is indexed by
        /// <see cref="AvatarBone"/>, null for a bone the model lacks.
        /// </summary>
        public static float[] Lengths(Transform[] bones)
        {
            var lengths = new float[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null)
                {
                    continue;
                }

                foreach (AvatarBone child in AvatarBones.ChildCandidates((AvatarBone)i))
                {
                    Transform childBone = (int)child < bones.Length ? bones[(int)child] : null;
                    if (childBone != null)
                    {
                        lengths[i] = Vector3.Distance(bones[i].position, childBone.position);
                        break;
                    }
                }
            }

            return lengths;
        }

        /// <summary>
        /// The indices of the bones present, parents first (by depth under <paramref name="root"/>, then by
        /// index), so setting a parent never moves a child already set.
        /// </summary>
        public static int[] ParentFirstOrder(Transform[] bones, Transform root)
        {
            var depths = new int[bones.Length];
            int count = 0;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    depths[i] = DepthOf(bones[i], root);
                    count++;
                }
            }

            var order = new int[count];
            int next = 0;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    order[next++] = i;
                }
            }

            Array.Sort(order, (a, b) => depths[a] != depths[b] ? depths[a].CompareTo(depths[b]) : a.CompareTo(b));
            return order;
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
