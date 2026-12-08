using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// The T pose of an MMD model, which stands in an A pose with the arms down at about 30 to 45 degrees.
    /// <see cref="HumanoidRig"/> takes each bone's rotation in the T pose as its reference, so the arms,
    /// hands, and fingers are turned out to the sides; every other bone keeps the rotation it has, as MMD
    /// models stand straight and face +Z once read.
    /// </summary>
    internal static class MmdReferencePose
    {
        private static readonly AvatarBone[] s_leftFingers =
        {
            AvatarBone.LeftThumbProximal, AvatarBone.LeftThumbIntermediate, AvatarBone.LeftThumbDistal,
            AvatarBone.LeftIndexProximal, AvatarBone.LeftIndexIntermediate, AvatarBone.LeftIndexDistal,
            AvatarBone.LeftMiddleProximal, AvatarBone.LeftMiddleIntermediate, AvatarBone.LeftMiddleDistal,
            AvatarBone.LeftRingProximal, AvatarBone.LeftRingIntermediate, AvatarBone.LeftRingDistal,
            AvatarBone.LeftLittleProximal, AvatarBone.LeftLittleIntermediate, AvatarBone.LeftLittleDistal,
        };

        private static readonly AvatarBone[] s_rightFingers =
        {
            AvatarBone.RightThumbProximal, AvatarBone.RightThumbIntermediate, AvatarBone.RightThumbDistal,
            AvatarBone.RightIndexProximal, AvatarBone.RightIndexIntermediate, AvatarBone.RightIndexDistal,
            AvatarBone.RightMiddleProximal, AvatarBone.RightMiddleIntermediate, AvatarBone.RightMiddleDistal,
            AvatarBone.RightRingProximal, AvatarBone.RightRingIntermediate, AvatarBone.RightRingDistal,
            AvatarBone.RightLittleProximal, AvatarBone.RightLittleIntermediate, AvatarBone.RightLittleDistal,
        };

        /// <summary>
        /// The reference rotations of the arm bones: each bone's rotation in the root's space in the T pose.
        /// <paramref name="rotations"/> and <paramref name="positions"/> are the bones' rotations and positions
        /// in the root's space as the model stands. A side without its upper arm, lower arm, and hand is left
        /// out. Pure.
        /// </summary>
        public static Dictionary<AvatarBone, Quaternion> Arms(IReadOnlyDictionary<AvatarBone, Quaternion> rotations, IReadOnlyDictionary<AvatarBone, Vector3> positions)
        {
            var result = new Dictionary<AvatarBone, Quaternion>();
            Side(rotations, positions, AvatarBone.LeftUpperArm, AvatarBone.LeftLowerArm, AvatarBone.LeftHand, AvatarBone.LeftMiddleProximal, s_leftFingers, Vector3.left, result);
            Side(rotations, positions, AvatarBone.RightUpperArm, AvatarBone.RightLowerArm, AvatarBone.RightHand, AvatarBone.RightMiddleProximal, s_rightFingers, Vector3.right, result);
            return result;
        }

        private static void Side(
            IReadOnlyDictionary<AvatarBone, Quaternion> rotations,
            IReadOnlyDictionary<AvatarBone, Vector3> positions,
            AvatarBone upper,
            AvatarBone lower,
            AvatarBone hand,
            AvatarBone handTip,
            AvatarBone[] fingers,
            Vector3 outward,
            Dictionary<AvatarBone, Quaternion> result)
        {
            if (!positions.ContainsKey(upper) || !positions.ContainsKey(lower) || !positions.ContainsKey(hand))
            {
                return;
            }

            // Each bone turns its segment out to the side; the turn of a parent carries its children with it,
            // so a child's segment is measured after its parents' turns.
            Quaternion carried = Quaternion.identity;
            carried = Turn(carried, positions[lower] - positions[upper], outward);
            result[upper] = carried * RotationOf(rotations, upper);
            carried = Turn(carried, positions[hand] - positions[lower], outward);
            result[lower] = carried * RotationOf(rotations, lower);
            if (positions.TryGetValue(handTip, out Vector3 tip))
            {
                carried = Turn(carried, tip - positions[hand], outward);
            }

            result[hand] = carried * RotationOf(rotations, hand);

            // The fingers keep their shape against the hand.
            foreach (AvatarBone finger in fingers)
            {
                if (rotations.ContainsKey(finger))
                {
                    result[finger] = carried * rotations[finger];
                }
            }
        }

        private static Quaternion Turn(Quaternion carried, Vector3 segment, Vector3 outward)
        {
            Vector3 now = carried * segment;
            return now.sqrMagnitude < 1e-12f ? carried : Quaternion.FromToRotation(now.normalized, outward) * carried;
        }

        private static Quaternion RotationOf(IReadOnlyDictionary<AvatarBone, Quaternion> rotations, AvatarBone bone)
        {
            return rotations.TryGetValue(bone, out Quaternion rotation) ? rotation : Quaternion.identity;
        }
    }
}
