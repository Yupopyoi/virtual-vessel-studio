using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Keeps the avatar's arms out of its head and torso (avatar detailed design 7.6). Only directions are
    /// retargeted, so on an avatar built differently from the person, an arm the person holds beside the
    /// head or across the chest passes through the avatar's. An arm that would is turned the least that
    /// clears it: first the whole arm about the shoulder, when the upper arm reaches the head or any of the
    /// arm below the elbow sinks into the torso, so folded arms come forward as a whole; then the forearm
    /// about the elbow, when the forearm or the hand still reaches either, so a forearm over the head
    /// bends up. Of the turns away from the part's center, up, down, and to either side, the smallest
    /// wins. Last, forearms crossing each other, as in folded arms, are kept apart: the arm in front comes
    /// further forward, first as a whole about its shoulder, then its forearm about its elbow, until it
    /// passes in front of the other. Pure: only the caller's buffer
    /// is written, and nothing is allocated (CLAUDE.md 23).
    /// </summary>
    /// <remarks>
    /// The upper arm itself is not kept out of the torso: it starts at the torso's edge, where the two
    /// always meet. Bending the elbow alone to take folded arms out of the chest would swing the forearm
    /// 50-60° on the sample models (2026-10-24), as the tracked elbow is already in the chest.
    /// </remarks>
    public static class ArmClearance
    {
        /// <summary>The most an arm is turned; past it the arm stays where that turn puts it, so it never jumps.</summary>
        public const float MaxTurnDegrees = 60f;

        // How close a limb may be turned to the camera's axis: past it, it would point the other way on the image.
        private const float AxisMarginDegrees = 5f;

        // How far a limb's end must be on the other side of a part's center before the limb changes the side it
        // is turned to. Without it, a hand behind the head at about the head's depth flipped between front and
        // back, and the arm jumped up to 90° in a frame on the recordings (2026-10-24).
        private const float SideMarginMeters = 0.05f;

        // The share of a forearm, from the elbow, tested against the other arm: hands clasped together bring the
        // wrists side by side, which is no crossing.
        private const float ForearmShare = 0.75f;

        // The gap kept between crossing forearms. The added turn eases in (ClearanceMotion), so it trails a
        // moving arm by a couple of degrees; cleared to just touching, the arms still met on 119 of 840 frames
        // of folded arms on the user's recording (2026-12-08), by 2.3° on average; with the gap, on 37. Arms
        // start crossing without it, so wrists side by side start nothing, and keep it while they cross.
        private const float CrossMarginMeters = 0.015f;

        // Halvings of the turn: 60° / 2^12 is about 0.015°.
        private const int Halvings = 12;

        /// <summary>
        /// Writes <paramref name="pose"/> into <paramref name="into"/> with the arms turned out of the head
        /// and torso; <paramref name="into"/> may be <paramref name="pose"/>. Without a shape the pose is
        /// copied as it is. Returns the side each limb was turned to, for the next frame's
        /// <paramref name="previous"/>: a limb keeps its side until its end is clearly on the other one.
        /// </summary>
        /// <param name="neck">The neck's rotation in the root's space; unused when the model has no neck.</param>
        /// <param name="head">The head's rotation in the root's space.</param>
        /// <param name="frontOnly">
        /// Only forward, never behind: for a body tracked without depth (2D, tracking detailed design 8.6),
        /// whose arms the user wants always in front of it.
        /// </param>
        public static ClearanceSides Apply(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, ClearanceSides previous, bool frontOnly, BodyTarget into)
        {
            into.CopyFrom(pose);
            if (shape == null)
            {
                return previous;
            }

            PlacedBody body = Place(shape, into, neck, head, out Chain top);
            (int leftUpper, int leftFore) = ClearArm(shape, body, top, ArmSide.Left, previous.LeftUpper, previous.LeftFore, frontOnly, into);
            (int rightUpper, int rightFore) = ClearArm(shape, body, top, ArmSide.Right, previous.RightUpper, previous.RightFore, frontOnly, into);
            int crossing = ClearCrossing(shape, top, previous.Crossing, into);
            return new ClearanceSides(leftUpper, leftFore, rightUpper, rightFore, crossing);
        }

        /// <summary>As the other, with no side remembered.</summary>
        public static void Apply(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, BodyTarget into)
        {
            Apply(shape, pose, neck, head, default, frontOnly: false, into);
        }

        /// <summary>
        /// Whether either arm of <paramref name="pose"/> reaches into the head or torso where
        /// <see cref="Apply"/> would turn it; false without a shape. Pure.
        /// </summary>
        public static bool Touches(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head)
        {
            if (shape == null)
            {
                return false;
            }

            PlacedBody body = Place(shape, pose, neck, head, out Chain top);
            return Touches(shape, body, top, ArmSide.Left, pose) || Touches(shape, body, top, ArmSide.Right, pose);
        }

        /// <summary>
        /// Whether the forearms of <paramref name="pose"/> pass through each other where <see cref="Apply"/>
        /// would move one; false without a shape. Pure.
        /// </summary>
        public static bool Crosses(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head)
        {
            if (shape == null)
            {
                return false;
            }

            Place(shape, pose, neck, head, out Chain top);
            Limb left = Reach(shape, top, ArmSide.Left, pose);
            Limb right = Reach(shape, top, ArmSide.Right, pose);
            return Crosses(left.Shoulder + left.UpperArm, left.Forearm, left.Hand, shape.Arm(true), right.Shoulder + right.UpperArm, right.Forearm, right.Hand, shape.Arm(false), 0f);
        }

        /// <summary>
        /// The head and torso where <paramref name="pose"/> puts them, and the top of the torso the shoulders
        /// hang from: forward along the chain from the hips, which do not move, each bone where its parent's
        /// rotation carries the rest offset between them.
        /// </summary>
        private static PlacedBody Place(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, out Chain top)
        {
            var chain = new Chain(shape.Rest(AvatarBone.Hips));
            chain = chain.Then(shape, AvatarBone.Spine, pose[UpperBodyBone.Spine]);
            PlacedPart spine = PlaceTorso(shape, 0, chain);
            chain = chain.Then(shape, AvatarBone.Chest, pose[UpperBodyBone.Chest]);
            PlacedPart chest = PlaceTorso(shape, 1, chain);
            chain = chain.Then(shape, AvatarBone.UpperChest, pose[UpperBodyBone.UpperChest]);
            PlacedPart upperChest = PlaceTorso(shape, 2, chain);
            top = chain;
            chain = chain.Then(shape, AvatarBone.Neck, neck);
            chain = chain.Then(shape, AvatarBone.Head, head);
            PartShape headShape = shape.Head;
            var placedHead = PlacedPart.Ellipsoid(chain.At + (head * headShape.Center), head, headShape.Radii);
            return new PlacedBody(placedHead, spine, chest, upperChest);
        }

        private static PlacedPart PlaceTorso(AvatarBodyShape shape, int index, Chain at)
        {
            // Only on the bone it was measured on; a missing bone's chain stops at its parent.
            AvatarBone bone = AvatarBodyShape.TorsoBones[index];
            return shape.Has(bone) && shape.Torso(index) is PartShape part
                ? PlacedPart.Cylinder(at.At + (at.Rotation * part.Center), at.Rotation, part.Radii)
                : default;
        }

        private static (int UpperSide, int ForeSide) ClearArm(AvatarBodyShape shape, PlacedBody body, Chain top, ArmSide side, int upperSide, int foreSide, bool frontOnly, BodyTarget into)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            Limb arm = Reach(shape, top, side, into);

            // The upper arm turns alone and the forearm keeps where it points, so both point where they
            // did on the camera's image, and the forearm moves with the elbow in depth.
            var whole = new UpperArmTest(body, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            Quaternion turn = Turn(whole, frontOnly ? 1 : upperSide, frontOnly, out upperSide);
            into[side.UpperArm] = turn * into[side.UpperArm];

            var forearm = new ForearmTest(body, arm.Shoulder + (turn * arm.UpperArm), arm.Forearm, arm.Hand, thickness);
            Quaternion foreTurn = Turn(forearm, frontOnly ? 1 : foreSide, frontOnly, out foreSide);
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];
            return (upperSide, foreSide);
        }

        /// <summary>
        /// Keeps the forearms from passing through each other: when the forearms cross, or a hand crosses the
        /// other's forearm, the arm in front where they meet comes forward until it is clear (<see cref="Turn{T}"/>,
        /// forward only): its upper arm about the shoulder, carrying the forearm unturned, as folded arms meet
        /// near the elbows where no turn at the elbow would clear; then, if still needed, its forearm about the
        /// elbow. On the camera's image both arms point where they did. The hands are not tested against each
        /// other, nor against the end of the other forearm by the wrist: hands clasped together do meet. The arm in front is
        /// kept from <paramref name="previous"/> (1 left, -1 right, 0 none) until the other is clearly ahead.
        /// Returns the arm in front, or 0 when the arms do not meet.
        /// </summary>
        private static int ClearCrossing(AvatarBodyShape shape, Chain top, int previous, BodyTarget into)
        {
            Limb left = Reach(shape, top, ArmSide.Left, into);
            Limb right = Reach(shape, top, ArmSide.Right, into);
            ArmShape leftThickness = shape.Arm(true);
            ArmShape rightThickness = shape.Arm(false);
            Vector3 leftElbow = left.Shoulder + left.UpperArm;
            Vector3 rightElbow = right.Shoulder + right.UpperArm;
            // The gap counts only once the arms have met: touching alone, as wrists side by side, starts nothing.
            float margin = previous != 0 ? CrossMarginMeters : 0f;
            if (!Crosses(leftElbow, left.Forearm, left.Hand, leftThickness, rightElbow, right.Forearm, right.Hand, rightThickness, margin))
            {
                return 0;
            }

            // Which is in front where the two arms, elbow to fingertip, come closest.
            (Vector3 onLeft, Vector3 onRight) = Closest(leftElbow, leftElbow + left.Forearm + left.Hand, rightElbow, rightElbow + right.Forearm + right.Hand);
            float ahead = onLeft.z - onRight.z;
            int front = previous != 0 && ahead * previous > -SideMarginMeters ? previous : (ahead >= 0f ? 1 : -1);

            ArmSide side = front > 0 ? ArmSide.Left : ArmSide.Right;
            Limb moving = front > 0 ? left : right;
            Limb other = front > 0 ? right : left;
            ArmShape movingThickness = front > 0 ? leftThickness : rightThickness;
            ArmShape otherThickness = front > 0 ? rightThickness : leftThickness;
            Vector3 otherElbow = other.Shoulder + other.UpperArm;

            var whole = new CrossTest(moving.Shoulder, moving.UpperArm, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion turn = Turn(whole, 1, frontOnly: true, out _);
            into[side.UpperArm] = turn * into[side.UpperArm];

            var forearm = new CrossTest(moving.Shoulder + (turn * moving.UpperArm), Vector3.zero, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion foreTurn = Turn(forearm, 1, frontOnly: true, out _);
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];
            return front;
        }

        /// <summary>
        /// Whether the forearms come within <paramref name="margin"/> of each other, or one arm's hand of the
        /// other's forearm, each forearm short of its wrist: two hands meeting, or wrists side by side, do not
        /// count (hands clasped together), while folded arms cross well before the wrists.
        /// </summary>
        private static bool Crosses(Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness, Vector3 otherElbow, Vector3 otherForearm, Vector3 otherHand, ArmShape otherThickness, float margin)
        {
            Vector3 wrist = elbow + forearm;
            Vector3 otherWrist = otherElbow + otherForearm;
            Vector3 shortWrist = elbow + (forearm * ForearmShare);
            Vector3 otherShortWrist = otherElbow + (otherForearm * ForearmShare);
            return Meet(elbow, shortWrist, thickness.LowerRadius + margin, otherElbow, otherShortWrist, otherThickness.LowerRadius)
                || Meet(wrist, wrist + hand, thickness.HandRadius + margin, otherElbow, otherShortWrist, otherThickness.LowerRadius)
                || Meet(elbow, shortWrist, thickness.LowerRadius + margin, otherWrist, otherWrist + otherHand, otherThickness.HandRadius);
        }

        /// <summary>Whether two capsules, each a segment and a radius, overlap. Pure.</summary>
        internal static bool Meet(Vector3 a0, Vector3 a1, float aRadius, Vector3 b0, Vector3 b1, float bRadius)
        {
            (Vector3 onA, Vector3 onB) = Closest(a0, a1, b0, b1);
            float reach = aRadius + bRadius;
            return (onA - onB).sqrMagnitude < reach * reach;
        }

        /// <summary>The closest points between the segments a0-a1 and b0-b1. Pure.</summary>
        internal static (Vector3 OnA, Vector3 OnB) Closest(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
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

        private static bool Touches(AvatarBodyShape shape, PlacedBody body, Chain top, ArmSide side, BodyTarget pose)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            Limb arm = Reach(shape, top, side, pose);
            return new UpperArmTest(body, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _)
                || new ForearmTest(body, arm.Shoulder + arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _);
        }

        /// <summary>Where an arm starts and the vectors along its upper arm, forearm, and hand.</summary>
        private static Limb Reach(AvatarBodyShape shape, Chain top, ArmSide side, BodyTarget pose)
        {
            Quaternion upper = pose[side.UpperArm];
            Quaternion lower = pose[side.LowerArm];
            Chain shoulder = top.Then(shape, side.ShoulderBone, pose[side.Shoulder]);
            Vector3 forearmRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);

            return new Limb(
                shoulder.Then(shape, side.UpperArmBone, upper).At,
                upper * (shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone)),
                lower * forearmRest,
                pose[side.Hand] * (forearmRest.normalized * shape.Arm(side.IsLeft).HandLength));
        }

        /// <summary>
        /// The least turn about the test's pivot that takes the limb out of every part it reaches, within
        /// the plane of the limb and the camera's axis (+Z), so the limb points where it did on the camera's
        /// image and only its depth changes. It goes toward the side of the part the limb's end is on, kept
        /// from <paramref name="previous"/> (1 front, -1 back, 0 none yet) until the end is clearly on the
        /// other; to the other side only when that one cannot clear; and never across the camera's axis,
        /// where the limb would point the other way on the image. When neither side clears, the most toward
        /// the first. With <paramref name="frontOnly"/>, forward alone. None when the limb is clear or points
        /// along the camera's axis.
        /// </summary>
        /// <remarks>
        /// The camera sees across and up well and depth poorly: tracking places a limb in front of the body
        /// too close to it and one behind it too close as well (tracking detailed design 8.4). So a limb
        /// tracked through the head or chest belongs further toward the side it is on. Turning by the least
        /// angle in any direction turned forearms folded in front of the face up across it, and ones in
        /// front of the chest down (the user's screen recording, 2026-10-24); choosing the side by the least
        /// angle flipped between front and back, and the arm jumped up to 69° in a frame on the recordings.
        /// </remarks>
        private static Quaternion Turn<T>(T test, int previous, bool frontOnly, out int side)
            where T : struct, ITurnTest
        {
            side = previous;
            if (!test.Hits(Quaternion.identity, out Vector3 center))
            {
                return Quaternion.identity;
            }

            Vector3 limb = test.Direction;
            Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, limb);
            if (limb.sqrMagnitude < 1e-12f || front.sqrMagnitude < 1e-6f)
            {
                return Quaternion.identity;
            }

            float ahead = (test.Pivot + limb).z - center.z;
            side = frontOnly ? 1 : previous != 0 && ahead * previous > -SideMarginMeters ? previous : (ahead >= 0f ? 1 : -1);

            // Turning forward about this axis brings the limb toward +Z, reaching it after the angle between them.
            Vector3 forward = Vector3.Cross(limb, front).normalized;
            bool inFront = side > 0;
            Vector3 first = inFront ? forward : -forward;
            float firstLimit = Mathf.Min(MaxTurnDegrees, Vector3.Angle(limb, inFront ? Vector3.forward : Vector3.back) - AxisMarginDegrees);
            float secondLimit = Mathf.Min(MaxTurnDegrees, Vector3.Angle(limb, inFront ? Vector3.back : Vector3.forward) - AxisMarginDegrees);
            float angle = firstLimit > 0f ? Clearing(test, first, firstLimit) : float.PositiveInfinity;
            if (!float.IsPositiveInfinity(angle))
            {
                return Quaternion.AngleAxis(angle, first);
            }

            angle = secondLimit > 0f && !frontOnly ? Clearing(test, -first, secondLimit) : float.PositiveInfinity;
            if (!float.IsPositiveInfinity(angle))
            {
                // Remembered, so the limb stays on this side while the first cannot clear either.
                side = -side;
                return Quaternion.AngleAxis(angle, -first);
            }

            return Quaternion.AngleAxis(Mathf.Max(0f, firstLimit), first);
        }

        /// <summary>
        /// The least turn about <paramref name="axis"/> (a unit vector) up to <paramref name="limit"/> that
        /// clears, by halving; infinity when even the limit does not.
        /// </summary>
        private static float Clearing<T>(T test, Vector3 axis, float limit)
            where T : struct, ITurnTest
        {
            if (test.Hits(Quaternion.AngleAxis(limit, axis), out _))
            {
                return float.PositiveInfinity;
            }

            float hitting = 0f;
            float clear = limit;
            for (int i = 0; i < Halvings; i++)
            {
                float middle = (hitting + clear) * 0.5f;
                if (test.Hits(Quaternion.AngleAxis(middle, axis), out _))
                {
                    hitting = middle;
                }
                else
                {
                    clear = middle;
                }
            }

            return clear;
        }

        /// <summary>
        /// The side, in depth, each limb was last turned to: 1 front, -1 back, 0 none yet. Kept by the caller
        /// from frame to frame (<see cref="Apply(AvatarBodyShape, BodyTarget, Quaternion, Quaternion, ClearanceSides, BodyTarget)"/>).
        /// </summary>
        public readonly struct ClearanceSides
        {
            public ClearanceSides(int leftUpper, int leftFore, int rightUpper, int rightFore, int crossing = 0)
            {
                LeftUpper = leftUpper;
                LeftFore = leftFore;
                RightUpper = rightUpper;
                RightFore = rightFore;
                Crossing = crossing;
            }

            public int LeftUpper { get; }

            public int LeftFore { get; }

            public int RightUpper { get; }

            public int RightFore { get; }

            /// <summary>Which forearm passes in front where the arms cross: 1 left, -1 right, 0 they do not meet.</summary>
            public int Crossing { get; }
        }

        /// <summary>A limb turned about a pivot, and whether it then reaches into a part of the body.</summary>
        private interface ITurnTest
        {
            Vector3 Pivot { get; }

            /// <summary>Where the limb points from the pivot.</summary>
            Vector3 Direction { get; }

            /// <summary>Whether the limb turned by <paramref name="turn"/> reaches into a part, and that part's center.</summary>
            bool Hits(Quaternion turn, out Vector3 center);
        }

        /// <summary>
        /// The upper arm about the shoulder, carrying the forearm and hand without turning them: the upper arm
        /// against the head, and the forearm and hand against the torso. A head the shoulder is already in is
        /// left out, as no turn about it would help.
        /// </summary>
        private readonly struct UpperArmTest : ITurnTest
        {
            private readonly PlacedBody _body;
            private readonly Vector3 _upperArm;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;
            private readonly int _parts;

            public UpperArmTest(PlacedBody body, Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
            {
                _body = body;
                Pivot = shoulder;
                _upperArm = upperArm;
                _forearm = forearm;
                _hand = hand;
                _thickness = thickness;
                _parts = 0;
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = body[i];
                    if (part.Exists && !(part.Round && part.Hits(shoulder, shoulder, thickness.UpperRadius)))
                    {
                        _parts |= 1 << i;
                    }
                }
            }

            public Vector3 Pivot { get; }

            public Vector3 Direction => _upperArm;

            public bool Hits(Quaternion turn, out Vector3 center)
            {
                Vector3 elbow = Pivot + (turn * _upperArm);
                Vector3 wrist = elbow + _forearm;
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = _body[i];
                    bool hit = (_parts & (1 << i)) != 0
                        && (part.Round
                            ? part.Hits(Pivot, elbow, _thickness.UpperRadius)
                            : part.Hits(elbow, elbow, _thickness.LowerRadius));
                    if (hit)
                    {
                        center = part.Center;
                        return true;
                    }
                }

                center = default;
                return false;
            }
        }

        /// <summary>The forearm and hand about the elbow, against the head and torso. A part the elbow is in is left out.</summary>
        private readonly struct ForearmTest : ITurnTest
        {
            private readonly PlacedBody _body;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;
            private readonly int _parts;

            public ForearmTest(PlacedBody body, Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness)
            {
                _body = body;
                Pivot = elbow;
                _forearm = forearm;
                _hand = hand;
                _thickness = thickness;
                _parts = 0;
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = body[i];
                    if (part.Exists && !part.Hits(elbow, elbow, thickness.LowerRadius))
                    {
                        _parts |= 1 << i;
                    }
                }
            }

            public Vector3 Pivot { get; }

            public Vector3 Direction => _forearm;

            public bool Hits(Quaternion turn, out Vector3 center)
            {
                Vector3 wrist = Pivot + (turn * _forearm);
                Vector3 tip = wrist + (turn * _hand);
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = _body[i];
                    if ((_parts & (1 << i)) != 0 && (part.Hits(Pivot, wrist, _thickness.LowerRadius) || part.Hits(wrist, tip, _thickness.HandRadius)))
                    {
                        center = part.Center;
                        return true;
                    }
                }

                center = default;
                return false;
            }
        }

        /// <summary>
        /// One arm against the other's forearm and hand (not hand against hand): turned about the shoulder, the
        /// upper arm carries the forearm and hand without turning them; with no upper arm, the forearm and hand
        /// turn about the elbow.
        /// </summary>
        private readonly struct CrossTest : ITurnTest
        {
            private readonly Vector3 _upperArm;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;
            private readonly Vector3 _otherElbow;
            private readonly Vector3 _otherForearm;
            private readonly Vector3 _otherHand;
            private readonly ArmShape _otherThickness;

            public CrossTest(Vector3 pivot, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness, Vector3 otherElbow, Vector3 otherForearm, Vector3 otherHand, ArmShape otherThickness)
            {
                Pivot = pivot;
                _upperArm = upperArm;
                _forearm = forearm;
                _hand = hand;
                _thickness = thickness;
                _otherElbow = otherElbow;
                _otherForearm = otherForearm;
                _otherHand = otherHand;
                _otherThickness = otherThickness;
            }

            public Vector3 Pivot { get; }

            public Vector3 Direction => _upperArm.sqrMagnitude > 0f ? _upperArm : _forearm;

            public bool Hits(Quaternion turn, out Vector3 center)
            {
                center = _otherElbow + (_otherForearm * 0.5f);
                return _upperArm.sqrMagnitude > 0f
                    ? Crosses(Pivot + (turn * _upperArm), _forearm, _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, CrossMarginMeters)
                    : Crosses(Pivot, turn * _forearm, turn * _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, CrossMarginMeters);
            }
        }

        /// <summary>The head and the torso's parts this frame.</summary>
        private readonly struct PlacedBody
        {
            public const int Count = 4;

            private readonly PlacedPart _head;
            private readonly PlacedPart _spine;
            private readonly PlacedPart _chest;
            private readonly PlacedPart _upperChest;

            public PlacedBody(PlacedPart head, PlacedPart spine, PlacedPart chest, PlacedPart upperChest)
            {
                _head = head;
                _spine = spine;
                _chest = chest;
                _upperChest = upperChest;
            }

            public PlacedPart this[int index]
            {
                get
                {
                    switch (index)
                    {
                        case 0: return _head;
                        case 1: return _spine;
                        case 2: return _chest;
                        default: return _upperChest;
                    }
                }
            }
        }

        private readonly struct Limb
        {
            public Limb(Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand)
            {
                Shoulder = shoulder;
                UpperArm = upperArm;
                Forearm = forearm;
                Hand = hand;
            }

            public Vector3 Shoulder { get; }

            public Vector3 UpperArm { get; }

            public Vector3 Forearm { get; }

            public Vector3 Hand { get; }
        }

        /// <summary>Where the chain has reached: a bone's position, its rest position, and its rotation.</summary>
        private readonly struct Chain
        {
            private readonly Vector3 _rest;

            public Chain(Vector3 hips)
                : this(hips, hips, Quaternion.identity)
            {
            }

            private Chain(Vector3 at, Vector3 rest, Quaternion rotation)
            {
                At = at;
                _rest = rest;
                Rotation = rotation;
            }

            public Vector3 At { get; }

            public Quaternion Rotation { get; }

            /// <summary>The next bone on <paramref name="rotation"/>; the same place when the model lacks it.</summary>
            public Chain Then(AvatarBodyShape shape, AvatarBone bone, Quaternion rotation)
            {
                if (!shape.Has(bone))
                {
                    return this;
                }

                Vector3 rest = shape.Rest(bone);
                return new Chain(At + (Rotation * (rest - _rest)), rest, rotation);
            }
        }
    }
}
