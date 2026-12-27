using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Keeps the forearms from passing through each other, as in folded arms (avatar detailed design 7.6), and
    /// the segment geometry it is told by. Pure: only the caller's buffer is written.
    /// </summary>
    internal static class ArmCrossing
    {
        // The gap kept between crossing forearms. The added turn eases in (ClearanceMotion), so it trails a
        // moving arm by a couple of degrees; cleared to just touching, the arms still met on 119 of 840 frames
        // of folded arms on the user's recording (2026-12-08), by 2.3° on average; with the gap, on 37. Arms
        // start crossing without it, so wrists side by side start nothing, and keep it while they cross.
        public const float MarginMeters = 0.015f;

        // The share of a forearm, from the elbow, tested against the other arm: hands clasped together bring the
        // wrists side by side, which is no crossing.
        private const float ForearmShare = 0.75f;

        /// <summary>
        /// When the forearms cross, or a hand crosses the other's forearm, the arm in front where they meet
        /// comes forward until it is clear (<see cref="ArmTurn.InDepth{T}"/>, forward only): its forearm about
        /// the elbow, or, when that alone does not clear, its upper arm about the shoulder, carrying the forearm
        /// unturned, then the forearm for what is left. On the camera's image both arms point where they did.
        /// The hands are not tested against each other, nor against the end of the other forearm by the wrist:
        /// hands clasped together do meet. The hand of the arm behind does not move the arm in front: in folded
        /// arms it is tucked under it. The arm in front is kept from <paramref name="previous"/> (1 left,
        /// -1 right, 0 none) until the other is clearly ahead. Returns the arm in front, or 0 when the arms do
        /// not meet.
        /// </summary>
        public static int Clear(AvatarBodyShape shape, PoseChain top, int previous, BodyTarget into)
        {
            ArmLimb left = ArmLimb.Of(shape, top, ArmSide.Left, into);
            ArmLimb right = ArmLimb.Of(shape, top, ArmSide.Right, into);
            ArmShape leftThickness = shape.Arm(true);
            ArmShape rightThickness = shape.Arm(false);
            Vector3 leftElbow = left.Shoulder + left.UpperArm;
            Vector3 rightElbow = right.Shoulder + right.UpperArm;
            // The gap counts only once the arms have met: touching alone, as wrists side by side, starts nothing.
            float margin = previous != 0 ? MarginMeters : 0f;
            if (!Crosses(leftElbow, left.Forearm, left.Hand, leftThickness, rightElbow, right.Forearm, right.Hand, rightThickness, margin))
            {
                return 0;
            }

            // Which is in front where the two arms, elbow to fingertip, come closest.
            (Vector3 onLeft, Vector3 onRight) = Closest(leftElbow, leftElbow + left.Forearm + left.Hand, rightElbow, rightElbow + right.Forearm + right.Hand);
            float ahead = onLeft.z - onRight.z;
            int front = previous != 0 && ahead * previous > -ArmTurn.SideMarginMeters ? previous : (ahead >= 0f ? 1 : -1);

            ArmSide side = front > 0 ? ArmSide.Left : ArmSide.Right;
            ArmLimb moving = front > 0 ? left : right;
            ArmLimb other = front > 0 ? right : left;
            ArmShape movingThickness = front > 0 ? leftThickness : rightThickness;
            ArmShape otherThickness = front > 0 ? rightThickness : leftThickness;
            Vector3 otherElbow = other.Shoulder + other.UpperArm;

            // The upper arm first, about the shoulder, carrying the forearm unturned, as a person's folded
            // arm in front comes forward from the shoulder with its forearm still across; then the forearm,
            // about the elbow, for what is left. Turning the forearm in depth keeps where it points on the
            // camera's image but shortens it there, so a forearm turned first drew its wrist back across to
            // its own side: on the user's recording of folded arms (2026-12-13) by two thirds of the
            // shoulder width, the folded arms looking like hands laid over each other.
            var whole = new CrossHit(moving.Shoulder, moving.UpperArm, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion turn = ArmTurn.InDepth(whole, 1, frontOnly: true, out _);
            var forearm = new CrossHit(moving.Shoulder + (turn * moving.UpperArm), Vector3.zero, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion foreTurn = ArmTurn.InDepth(forearm, 1, frontOnly: true, out _);

            into[side.UpperArm] = turn * into[side.UpperArm];
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];
            return front;
        }

        /// <summary>
        /// Whether the forearms come within <paramref name="margin"/> of each other, or one arm's hand of the
        /// other's forearm, each forearm short of its wrist: two hands meeting, or wrists side by side, do not
        /// count (hands clasped together), while folded arms cross well before the wrists.
        /// </summary>
        public static bool Crosses(Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness, Vector3 otherElbow, Vector3 otherForearm, Vector3 otherHand, ArmShape otherThickness, float margin, bool otherHandTucked = false)
        {
            Vector3 wrist = elbow + forearm;
            Vector3 otherWrist = otherElbow + otherForearm;
            Vector3 shortWrist = elbow + (forearm * ForearmShare);
            Vector3 otherShortWrist = otherElbow + (otherForearm * ForearmShare);
            return Meet(elbow, shortWrist, thickness.LowerRadius + margin, otherElbow, otherShortWrist, otherThickness.LowerRadius)
                || Meet(wrist, wrist + hand, thickness.HandRadius + margin, otherElbow, otherShortWrist, otherThickness.LowerRadius)
                || (!otherHandTucked && Meet(elbow, shortWrist, thickness.LowerRadius + margin, otherWrist, otherWrist + otherHand, otherThickness.HandRadius));
        }

        /// <summary>Whether two capsules, each a segment and a radius, overlap. Pure.</summary>
        public static bool Meet(Vector3 a0, Vector3 a1, float aRadius, Vector3 b0, Vector3 b1, float bRadius)
        {
            (Vector3 onA, Vector3 onB) = Closest(a0, a1, b0, b1);
            float reach = aRadius + bRadius;
            return (onA - onB).sqrMagnitude < reach * reach;
        }

        /// <summary>The closest points between the segments a0-a1 and b0-b1. Pure.</summary>
        public static (Vector3 OnA, Vector3 OnB) Closest(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            Vector3 d1 = a1 - a0;
            Vector3 d2 = b1 - b0;
            Vector3 r = a0 - b0;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float s;
            float t;
            if (a < 1e-12f && e < 1e-12f)
            {
                return (a0, b0);
            }

            if (a < 1e-12f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e < 1e-12f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denominator = (a * e) - (b * b);
                    s = denominator > 1e-12f ? Mathf.Clamp01(((b * f) - (c * e)) / denominator) : 0f;
                    t = ((b * s) + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            return (a0 + (d1 * s), b0 + (d2 * t));
        }
    }
}
