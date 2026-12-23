using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// Widens a SpringBone joint's swing after the springs have run (<see cref="SwayTuning.SwingOf"/>): the
    /// joint turns further from where it rests by the same rhythm. Only what is drawn changes: before the
    /// springs run again, each joint goes back to where they left it (<see cref="Restore"/>). UniVRM keeps
    /// each joint's state in its own tails, but writes back every bone it reads as it read it, so a tail or a
    /// collider below a joint left widened would turn further every frame.
    /// </summary>
    internal static class SwayWidening
    {
        /// <summary>
        /// The furthest the widening turns a joint from where it rests; a swing already wider stays as it is.
        /// Unlimited, a jump swung a joint up to 140° from its rest, and four times that turns it over.
        /// </summary>
        public const float MaxDegrees = 40f;

        /// <summary>
        /// Turns <paramref name="joint"/> as <see cref="Widened"/> gives, under its parent as it is now, and adds
        /// where the springs left it to <paramref name="left"/> for <see cref="Restore"/>.
        /// </summary>
        public static void Widen(
            Transform joint, Quaternion restLocalRotation, Vector3 axis, float stiffness, float gravity, Vector3 gravityDir, float gain,
            List<(Transform Joint, Quaternion Local)> left)
        {
            if (joint == null)
            {
                return;
            }

            left.Add((joint, joint.localRotation));
            Quaternion parent = joint.parent != null ? joint.parent.rotation : Quaternion.identity;
            joint.rotation = Widened(joint.rotation, parent, restLocalRotation, axis, stiffness, gravity, gravityDir, gain);
        }

        /// <summary>
        /// Turns the joints <see cref="Widen"/> widened back to where the springs left them, and empties
        /// <paramref name="left"/>. A joint's own rotation is local, so the order does not matter.
        /// </summary>
        public static void Restore(List<(Transform Joint, Quaternion Local)> left)
        {
            foreach ((Transform joint, Quaternion local) in left)
            {
                if (joint != null)
                {
                    joint.localRotation = local;
                }
            }

            left.Clear();
        }

        /// <summary>
        /// The world rotation of a joint with its swing from where it rests made <paramref name="gain"/> times as
        /// wide, no further than <see cref="MaxDegrees"/>, its twist kept. It rests where UniVRM's pulls
        /// balance: back toward its rest pose under its parent by the stiffness, down by the gravity, both per
        /// second alike. Pure.
        /// </summary>
        /// <param name="rotation">The joint's world rotation as the springs left it.</param>
        /// <param name="parentRotation">Its parent's world rotation.</param>
        /// <param name="restLocalRotation">Its local rotation in the rest pose.</param>
        /// <param name="axis">The direction to its tail in its own space.</param>
        public static Quaternion Widened(
            Quaternion rotation, Quaternion parentRotation, Quaternion restLocalRotation, Vector3 axis,
            float stiffness, float gravity, Vector3 gravityDir, float gain)
        {
            if (gain <= 1f || axis.sqrMagnitude < 1e-12f)
            {
                return rotation;
            }

            Vector3 pull = (parentRotation * restLocalRotation * axis.normalized * stiffness) + (gravityDir * gravity);
            if (pull.sqrMagnitude < 1e-12f)
            {
                return rotation;
            }

            Vector3 rest = pull.normalized;
            Vector3 now = rotation * axis.normalized;
            Vector3 across = Vector3.Cross(rest, now);
            float angle = Vector3.Angle(rest, now);
            if (across.sqrMagnitude < 1e-12f || angle < 1e-4f)
            {
                return rotation;
            }

            float widened = Mathf.Min(angle * gain, Mathf.Max(angle, MaxDegrees));
            return Quaternion.AngleAxis(widened - angle, across.normalized) * rotation;
        }
    }
}
