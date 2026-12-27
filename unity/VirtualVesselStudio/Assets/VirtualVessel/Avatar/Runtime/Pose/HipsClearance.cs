using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Keeps an arm's forearm and hand out of the hips, thighs, and skirt, from every side (avatar detailed
    /// design 7.6). Pure: only the caller's buffer is written.
    /// </summary>
    internal static class HipsClearance
    {
        // How clearly, in the hips' unit space, a hand must be at another side of them before the arm is moved
        // the other way: around the corner between the front and a side both ways take it out.
        private const float WayMargin = 0.2f;

        // How near pointing down a forearm must be to go out sideways from the hips: one across the front,
        // as in folded arms low on the belly, would only swing about in front of them. Wider once going
        // sideways, so a forearm about the limit does not switch ways and jump.
        private const float HangingDegrees = 45f;
        private const float StillHangingDegrees = 60f;

        /// <summary>
        /// First the forearm about the elbow, as a hand set on the hip moves from the elbow, which swung the arm
        /// half as far as turning it whole on the user's recording (2026-12-08); then, if still needed, the
        /// whole arm about the shoulder, the forearm carried unturned. Each is turned the least that clears
        /// toward the way out: forward or back when the arm reaches in across the front or the back, and out to
        /// that side when it reaches in at the side. Unlike the torso's sides, which a sleeve may lie against, a
        /// hand beside a skirt shows sunk in it, and only going out sideways takes it out. The way is kept
        /// from <paramref name="previous"/> (1 front, -1 back, 2 sideways, 0 none) until the arm is clearly at
        /// another side. Returns the way taken, or 0 when the arm is clear.
        /// </summary>
        public static int Clear(AvatarBodyShape shape, PlacedBody hips, PoseChain top, ArmSide side, int previous, bool frontOnly, BodyTarget into)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            ArmLimb arm = ArmLimb.Of(shape, top, side, into);
            var whole = new HipsHit(hips, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            if (!whole.Nearest(out Vector2 nearest))
            {
                return 0;
            }

            bool hanging = Vector3.Angle(arm.Forearm, Vector3.down) < (previous == 2 ? StillHangingDegrees : HangingDegrees);
            int way = Way(nearest, previous, hanging, frontOnly);
            Vector3 toward = way == 2 ? new Vector3(nearest.x >= 0f ? 1f : -1f, 0f, 0f) : new Vector3(0f, 0f, way);
            Vector3 elbow = arm.Shoulder + arm.UpperArm;
            var forearm = new HipsHit(hips, elbow, Vector3.zero, arm.Forearm, arm.Hand, thickness);
            Quaternion foreTurn = ArmTurn.Toward(forearm, toward).Value;
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];

            var turned = new HipsHit(hips, arm.Shoulder, arm.UpperArm, foreTurn * arm.Forearm, foreTurn * arm.Hand, thickness);
            Quaternion turn = ArmTurn.Toward(turned, toward).Value;
            into[side.UpperArm] = turn * into[side.UpperArm];
            return way;
        }

        /// <summary>Whether <paramref name="side"/>'s forearm or hand of <paramref name="pose"/> reaches into <paramref name="hips"/>.</summary>
        public static bool Touches(AvatarBodyShape shape, PlacedBody hips, PoseChain top, ArmSide side, BodyTarget pose)
        {
            ArmLimb arm = ArmLimb.Of(shape, top, side, pose);
            return new HipsHit(hips, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, shape.Arm(side.IsLeft)).Hits(Quaternion.identity, out _);
        }

        /// <summary>
        /// The way out of the hips for a limb nearest their axis at <paramref name="nearest"/> (unit space, +Y
        /// the front): 1 forward, -1 back, 2 sideways, only for a <paramref name="hanging"/> forearm;
        /// <paramref name="previous"/> is kept until another side is clearly nearer. Pure.
        /// </summary>
        public static int Way(Vector2 nearest, int previous, bool hanging, bool frontOnly)
        {
            float front = nearest.y - Mathf.Abs(nearest.x);
            float back = -nearest.y - Mathf.Abs(nearest.x);
            int way;
            if (previous == 1 && front > -WayMargin)
            {
                way = 1;
            }
            else if (previous == -1 && back > -WayMargin)
            {
                way = -1;
            }
            else if (previous == 2 && front < WayMargin && back < WayMargin)
            {
                way = 2;
            }
            else
            {
                way = front >= 0f ? 1 : back >= 0f ? -1 : 2;
            }

            if (way == 2 && !hanging)
            {
                way = previous == 1 || previous == -1 ? previous : nearest.y >= 0f ? 1 : -1;
            }

            return frontOnly && way == -1 ? 1 : way;
        }
    }
}
