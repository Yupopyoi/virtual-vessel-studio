using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>One leg in the reference pose: where its joints are in the avatar root's space.</summary>
    public readonly struct LegRest
    {
        public LegRest(Vector3 hip, Vector3 knee, Vector3 ankle)
        {
            Hip = hip;
            Knee = knee;
            Ankle = ankle;
        }

        /// <summary>The upper leg's joint.</summary>
        public Vector3 Hip { get; }

        /// <summary>The lower leg's joint.</summary>
        public Vector3 Knee { get; }

        /// <summary>The foot's joint, which stays where it is on the floor.</summary>
        public Vector3 Ankle { get; }

        /// <summary>How far the hip may be from the ankle: the rest distance, a nearly straight leg.</summary>
        public float Reach => Vector3.Distance(Hip, Ankle);

        /// <summary>The rest of <paramref name="left"/>'s leg, or null when the model lacks one of its bones. Pure.</summary>
        public static LegRest? Of(AvatarBodyShape shape, bool left)
        {
            AvatarBone upper = left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg;
            AvatarBone lower = left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg;
            AvatarBone foot = left ? AvatarBone.LeftFoot : AvatarBone.RightFoot;
            if (shape == null || !shape.Has(upper) || !shape.Has(lower) || !shape.Has(foot))
            {
                return null;
            }

            return new LegRest(shape.Rest(upper), shape.Rest(lower), shape.Rest(foot));
        }
    }

    /// <summary>The upper and lower leg's rotations from the reference pose, in the avatar root's space.</summary>
    public readonly struct LegTurn
    {
        public LegTurn(Quaternion upper, Quaternion lower)
        {
            Upper = upper;
            Lower = lower;
        }

        public Quaternion Upper { get; }

        public Quaternion Lower { get; }
    }

    /// <summary>
    /// Keeps the feet where they stand while the hips move (avatar detailed design 7.9): how far the hips
    /// sink so both legs reach the floor, and the two-bone turn of each leg that puts its ankle back on
    /// its rest place with the knee forward. Pure.
    /// </summary>
    public static class LegReach
    {
        // A straight leg has no plane to bend in; a hair short of it keeps the knee's direction defined.
        private const float StraightShare = 0.9999f;

        /// <summary>Where <paramref name="rest"/>'s hip joint is with the hips at <paramref name="hips"/>, turned by <paramref name="hipsTurn"/>.</summary>
        /// <param name="restHips">The hips' own position in the reference pose.</param>
        public static Vector3 Hip(in LegRest rest, Vector3 restHips, Vector3 hips, Quaternion hipsTurn)
        {
            return hips + (hipsTurn * (rest.Hip - restHips));
        }

        /// <summary>
        /// How far the hips must sink, 0 or more, so a leg whose hip joint is at <paramref name="hip"/>
        /// still reaches its ankle: a raised or shifted hip joint would otherwise lift the foot.
        /// </summary>
        public static float Sink(in LegRest rest, Vector3 hip)
        {
            return Sink(rest, hip, rest.Ankle);
        }

        /// <summary>How far the hips must sink, 0 or more, so the leg still reaches an ankle at <paramref name="ankle"/>.</summary>
        public static float Sink(in LegRest rest, Vector3 hip, Vector3 ankle)
        {
            Vector3 toHip = hip - ankle;
            float across = new Vector2(toHip.x, toHip.z).sqrMagnitude;
            float reach = rest.Reach;
            float height = Mathf.Sqrt(Mathf.Max(0f, (reach * reach) - across));
            return Mathf.Max(0f, toHip.y - height);
        }

        /// <summary>
        /// The leg's turn that puts its ankle on its rest place, with the hip joint at <paramref name="hip"/>
        /// and the knee bending toward <paramref name="forward"/>.
        /// </summary>
        public static LegTurn Turn(in LegRest rest, Vector3 hip, Vector3 forward)
        {
            return Turn(rest, hip, rest.Ankle, forward);
        }

        /// <summary>
        /// The leg's turn that puts its ankle at <paramref name="ankle"/>, with the hip joint at
        /// <paramref name="hip"/> and the knee bending toward <paramref name="forward"/>; an ankle out of reach
        /// is reached toward.
        /// </summary>
        public static LegTurn Turn(in LegRest rest, Vector3 hip, Vector3 ankle, Vector3 forward)
        {
            float upperLength = Vector3.Distance(rest.Hip, rest.Knee);
            float lowerLength = Vector3.Distance(rest.Knee, rest.Ankle);
            Vector3 toAnkle = ankle - hip;
            float longest = (upperLength + lowerLength) * StraightShare;
            float shortest = Mathf.Abs(upperLength - lowerLength) + 1e-4f;
            float distance = Mathf.Clamp(toAnkle.magnitude, shortest, longest);
            Vector3 down = toAnkle.sqrMagnitude > 1e-12f ? toAnkle.normalized : Vector3.down;
            Vector3 bend = Across(forward, down);

            // The law of cosines places the knee off the hip-to-ankle line, toward the front.
            float cos = ((upperLength * upperLength) + (distance * distance) - (lowerLength * lowerLength)) / (2f * upperLength * distance);
            float sin = Mathf.Sqrt(Mathf.Max(0f, 1f - (cos * cos)));
            Vector3 knee = hip + (down * (upperLength * cos)) + (bend * (upperLength * sin));
            Vector3 reached = hip + (down * distance);

            // The knee's hinge, square to the plane the leg bends in, which holds the forward. Each bone faces square
            // to the hinge rather than toward the forward: a bone pointing along the forward, a thigh raised level as
            // the hips sink to the ankles, had no side of it to face, and the thigh flipped over about itself in a
            // frame (the rabbit avatar and the sheep avatar in two of the registered motions, 2026-12-23).
            Vector3 hinge = Vector3.Cross(down, bend);
            return new LegTurn(
                Between(rest.Knee - rest.Hip, knee - hip, hinge),
                Between(rest.Ankle - rest.Knee, reached - knee, hinge));
        }

        /// <summary>
        /// The turn taking a bone along <paramref name="from"/> to <paramref name="to"/>, with the side that faced
        /// forward before facing square to the knee's <paramref name="hinge"/> after (where the forward is, while the
        /// bone does not point past it), so the leg does not twist about itself.
        /// </summary>
        private static Quaternion Between(Vector3 from, Vector3 to, Vector3 hinge)
        {
            if (from.sqrMagnitude < 1e-12f || to.sqrMagnitude < 1e-12f)
            {
                return Quaternion.identity;
            }

            Quaternion before = Quaternion.LookRotation(Across(Vector3.forward, from.normalized), -from);
            Quaternion after = Quaternion.LookRotation(Vector3.Cross(hinge, to.normalized), -to);
            return after * Quaternion.Inverse(before);
        }

        /// <summary><paramref name="forward"/> made square to <paramref name="axis"/> (a unit vector), as a unit vector.</summary>
        private static Vector3 Across(Vector3 forward, Vector3 axis)
        {
            Vector3 across = forward - (axis * Vector3.Dot(forward, axis));
            return across.sqrMagnitude > 1e-12f ? across.normalized : Vector3.Cross(axis, Vector3.right).normalized;
        }
    }
}
