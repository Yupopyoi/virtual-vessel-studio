using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Bends an avatar's arm to reach a place for its wrist (two-bone IK), the elbow toward a hint, and moves
    /// the wrists of a pose by given amounts (avatar detailed design 7.10). Pure: only the caller's buffer is
    /// written, and nothing is allocated (CLAUDE.md 23).
    /// </summary>
    public static class ArmReach
    {
        /// <summary>
        /// Writes into <paramref name="into"/> <paramref name="pose"/> (which may be it) with each arm reaching
        /// so its wrist moves by <paramref name="leftBy"/> and <paramref name="rightBy"/> (meters, the root's
        /// space), the elbow bent the way it is; the hands keep their turn. Arms the model lacks stay. Pure but
        /// for <paramref name="into"/>.
        /// </summary>
        public static void WristsMoved(AvatarBodyShape shape, BodyTarget pose, Vector3 leftBy, Vector3 rightBy, BodyTarget into)
        {
            into.CopyFrom(pose);
            if (shape == null || !shape.Has(AvatarBone.Hips))
            {
                return;
            }

            PoseChain top = PoseChain.TorsoTop(shape, pose);
            MoveWrist(shape, top, ArmSide.Left, leftBy, into);
            MoveWrist(shape, top, ArmSide.Right, rightBy, into);
        }

        private static void MoveWrist(AvatarBodyShape shape, PoseChain top, ArmSide side, Vector3 by, BodyTarget into)
        {
            if (by.sqrMagnitude < 1e-12f || !shape.Has(side.UpperArmBone) || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return;
            }

            Vector3 shoulder = ArmLimb.ShoulderAt(shape, top, side, into);
            (Vector3 upperRest, Vector3 lowerRest) = ArmLimb.Rest(shape, side);
            Vector3 upperNow = into[side.UpperArm] * upperRest;
            Vector3 lowerNow = into[side.LowerArm] * lowerRest;
            Vector3 wrist = shoulder + upperNow + lowerNow;
            if (!(Reach(shoulder, wrist + by, upperRest.magnitude, lowerRest.magnitude, upperNow) is (Vector3 upper, Vector3 lower)))
            {
                return;
            }

            into[side.UpperArm] = Quaternion.FromToRotation(upperNow, upper) * into[side.UpperArm];
            into[side.LowerArm] = Quaternion.FromToRotation(lowerNow, lower) * into[side.LowerArm];
        }

        /// <summary>
        /// The wrists' moves <paramref name="leftBy"/> and <paramref name="rightBy"/> (meters, the root's space)
        /// of hands that touch each other (<paramref name="together"/>, 0 to 1), shortened alike, as far as they
        /// touch, to as far as both arms of <paramref name="pose"/> reach, so the hands move as one
        /// (<see cref="WristsMoved"/> stops an arm where it is straight): held by the face of an avatar with a
        /// large head for its arms, the arm reaching across for a heart beside the face went no farther, the
        /// other went on, and the fingertips met before were half a palm apart again (the user's recordings
        /// "1216" and "1218", 2026-12-26). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) BothReach(AvatarBodyShape shape, BodyTarget pose, Vector3 leftBy, Vector3 rightBy, float together)
        {
            if (together <= 0f || shape == null || !shape.Has(AvatarBone.Hips))
            {
                return (leftBy, rightBy);
            }

            float reached = Mathf.Min(Reached(shape, ArmSide.Left, leftBy, pose), Reached(shape, ArmSide.Right, rightBy, pose));
            float scale = Mathf.Lerp(1f, reached, Mathf.Clamp01(together));
            return (leftBy * scale, rightBy * scale);
        }

        /// <summary>
        /// How much of the move <paramref name="by"/> from <paramref name="from"/> (from the shoulder) stays within
        /// <paramref name="length"/> of the shoulder: 1 when all of it does, 0 when <paramref name="from"/> is
        /// already beyond it. Pure.
        /// </summary>
        public static float ShareWithin(Vector3 from, Vector3 by, float length)
        {
            float squared = by.sqrMagnitude;
            float outside = from.sqrMagnitude - (length * length);
            if (squared < 1e-12f || (from + by).sqrMagnitude <= length * length)
            {
                return 1f;
            }

            if (outside >= 0f)
            {
                return 0f;
            }

            // Where along the move it leaves the sphere: squared t² + 2 along t + outside = 0, the root ahead.
            float along = Vector3.Dot(from, by);
            return Mathf.Clamp01((-along + Mathf.Sqrt((along * along) - (squared * outside))) / squared);
        }

        // How much of the move an arm reaches, as MoveWrist reaches for it: from the shoulder, which the move
        // leaves where it is.
        private static float Reached(AvatarBodyShape shape, ArmSide side, Vector3 by, BodyTarget pose)
        {
            if (by.sqrMagnitude < 1e-12f || !shape.Has(side.UpperArmBone) || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return 1f;
            }

            (Vector3 upperRest, Vector3 lowerRest) = ArmLimb.Rest(shape, side);
            Vector3 wrist = (pose[side.UpperArm] * upperRest) + (pose[side.LowerArm] * lowerRest);
            return ShareWithin(wrist, by, upperRest.magnitude + lowerRest.magnitude - 1e-4f);
        }

        /// <summary>
        /// The upper arm's and forearm's directions that reach from <paramref name="shoulder"/> to
        /// <paramref name="target"/> with an upper arm <paramref name="upper"/> and forearm
        /// <paramref name="lower"/> long, the elbow bent toward <paramref name="hint"/>; a target out of
        /// reach is reached for straight, or with the arm folded as far as it goes. Null when the target is at
        /// the shoulder or the hint points at it. Pure.
        /// </summary>
        public static (Vector3 Upper, Vector3 Lower)? Reach(Vector3 shoulder, Vector3 target, float upper, float lower, Vector3 hint)
        {
            Vector3 toTarget = target - shoulder;
            float distance = toTarget.magnitude;
            if (distance < 1e-5f || upper <= 0f || lower <= 0f)
            {
                return null;
            }

            Vector3 along = toTarget / distance;
            Vector3 side = hint - (along * Vector3.Dot(hint, along));
            if (side.sqrMagnitude < 1e-8f)
            {
                return null;
            }

            side.Normalize();
            distance = Mathf.Clamp(distance, Mathf.Abs(upper - lower) + 1e-4f, upper + lower - 1e-4f);

            // The law of cosines gives the shoulder's angle between the target and the upper arm.
            float cosine = Mathf.Clamp(((upper * upper) + (distance * distance) - (lower * lower)) / (2f * upper * distance), -1f, 1f);
            float sine = Mathf.Sqrt(1f - (cosine * cosine));
            Vector3 upperDirection = (along * cosine) + (side * sine);
            Vector3 elbow = upperDirection * upper;
            return (upperDirection, ((along * distance) - elbow).normalized);
        }

        /// <summary>
        /// Which way the elbow goes (a hint for <see cref="Reach"/>) for a wrist at <paramref name="target"/>
        /// whose forearm, <paramref name="lower"/> long, points as close to <paramref name="forearm"/> (the
        /// tracked one) as the arm allows: toward where the elbow would be with the forearm exactly so. The
        /// wrist's place fixes the elbow only to a circle about the line from the shoulder, and following the
        /// placed upper arm there left the forearms 10–20° off the person's as seen from the front in hearts
        /// held beside the body or the face, where they were 6–7° off in front of the chest, so the wrists
        /// bent unlike the person's (the user's report and recording "134128", 2026-12-16).
        /// <paramref name="fallback"/> is used when the forearm says nothing (pointing along the reach). Pure.
        /// </summary>
        public static Vector3 ElbowToward(Vector3 shoulder, Vector3 target, Vector3 forearm, float lower, Vector3 fallback)
        {
            if (forearm.sqrMagnitude < 1e-10f || lower <= 0f)
            {
                return fallback;
            }

            Vector3 hint = target - (forearm.normalized * lower) - shoulder;
            Vector3 along = target - shoulder;
            return along.sqrMagnitude < 1e-10f || Vector3.Cross(hint, along).sqrMagnitude < 1e-6f * hint.sqrMagnitude * along.sqrMagnitude ? fallback : hint;
        }

        // Where the avatar's wrist is in pose (meters, in the torso's frame from the shoulders' middle).
        internal static Vector3 WristIn(AvatarBodyShape shape, ArmSide side, Vector3 shoulder, Vector3 middle, Quaternion torso, BodyTarget pose)
        {
            (Vector3 upperRest, Vector3 lowerRest) = ArmLimb.Rest(shape, side);
            Vector3 wrist = shoulder + (pose[side.UpperArm] * upperRest) + (pose[side.LowerArm] * lowerRest);
            return Quaternion.Inverse(torso) * (wrist - middle);
        }

        internal static void ReachArm(AvatarBodyShape shape, ArmSide side, Vector3 shoulder, Vector3 middle, Quaternion torso, ArmAim? aim, BodyTarget pose, BodyTarget into)
        {
            if (!(aim is ArmAim a))
            {
                return;
            }

            float share = a.Share;
            (Vector3 upperRest, Vector3 lowerRest) = ArmLimb.Rest(shape, side);
            if (!(Reach(shoulder, middle + (torso * a.Mapped), upperRest.magnitude, lowerRest.magnitude, a.Hint) is (Vector3 upper, Vector3 lower) reached))
            {
                return;
            }

            Vector3 upperNow = pose[side.UpperArm] * upperRest.normalized;
            Vector3 lowerNow = pose[side.LowerArm] * lowerRest.normalized;
            Quaternion upperTurn = Quaternion.FromToRotation(upperNow, Vector3.Slerp(upperNow, reached.Upper, share));
            Quaternion lowerTurn = Quaternion.FromToRotation(lowerNow, Vector3.Slerp(lowerNow, reached.Lower, share));
            into[side.UpperArm] = upperTurn * pose[side.UpperArm];
            into[side.LowerArm] = lowerTurn * pose[side.LowerArm];
            into[side.Hand] = lowerTurn * pose[side.Hand];
        }
    }

    /// <summary>Where one arm is placed, before it is reached for (<see cref="ArmReach.ReachArm"/>): the wrist (meters, in the torso's frame from the shoulders' middle), the elbow's hint, and how far.</summary>
    internal readonly struct ArmAim
    {
        public ArmAim(Vector3 mapped, Vector3 hint, float share)
        {
            Mapped = mapped;
            Hint = hint;
            Share = share;
        }

        public Vector3 Mapped { get; }

        public Vector3 Hint { get; }

        public float Share { get; }
    }
}
