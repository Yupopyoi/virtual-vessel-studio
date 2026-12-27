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
    /// passes in front of the other. Between the two, the forearm and hand are kept out of the hips and
    /// what hangs from them, a skirt, from every side: a hand that would sink into the front or back comes
    /// forward or back, and one at the side, as an arm hanging down beside a skirt wider than the person,
    /// goes out sideways. Pure: only the caller's buffer is written, and nothing is allocated (CLAUDE.md 23).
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

        // How clearly, in the hips' unit space, a hand must be at another side of them before the arm is moved
        // the other way: around the corner between the front and a side both ways take it out.
        private const float WayMargin = 0.2f;

        // How near pointing down a forearm must be to go out sideways from the hips: one across the front,
        // as in folded arms low on the belly, would only swing about in front of them. Wider once going
        // sideways, so a forearm about the limit does not switch ways and jump.
        private const float HangingDegrees = 45f;
        private const float StillHangingDegrees = 60f;

        // How near pointing up a forearm must be for its arm to go out sideways from the head, wider once going
        // so, as for the hips. Turned in depth, a forearm raised beside a head large for the arms tipped forward
        // or back and looked shorter on the image, so the hands came down onto the head and the elbows looked
        // bent where the person's arms were straight (the user's recording "131338", 2026-12-27).
        private const float RaisedDegrees = 45f;
        private const float StillRaisedDegrees = 60f;

        // How near pointing up the upper arm must be as well. A hand at the cheek or the chin has its forearm
        // up but its upper arm down; gone out sideways, the short arms of an avatar with a large head for them
        // put the hand beside the face, in its hair, rather than in front of it (the user's recordings
        // "164225" and "135925"). The person's raised upper arms were 11–36° from up on "131338".
        private const float UpperRaisedDegrees = 60f;
        private const float StillUpperRaisedDegrees = 75f;

        // How far hands together (touching, as far as the arms hold them) may be for each arm to go out to its
        // own side: hands held together above the head are kept out as one, in depth, as they were, since
        // each going out its own way would part them.
        private const float ApartFromTogether = 0.5f;

        // How much a hand must be held on the face (FaceHold) for its forearm and hand to be left free of the
        // head: placing it there keeps it in front of the face already, and kept out of the head's part,
        // which spans the hair and reaches down past the chin, a hand put on the mouth was turned off the
        // face, up to the eyes or out past the cheek (the user's recording "135925", 2026-12-25). The turn
        // that changes then is followed over time (ClearanceMotion), so it does not jump.
        private const float HeldOnFace = 0.5f;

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
        /// <param name="hold">
        /// How much each hand is held on the face (<see cref="FacePlacement.Hold"/>): from half, its forearm and
        /// hand are not kept out of the head, so the hand may lie on the face.
        /// </param>
        /// <param name="together">How much the hands touch each other, 0 to 1: such hands are kept out as one (<see cref="AsOne"/>).</param>
        public static ClearanceSides Apply(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, ClearanceSides previous, bool frontOnly, BodyTarget into, FaceHold hold = default, float together = 0f)
        {
            into.CopyFrom(pose);
            if (shape == null)
            {
                return previous;
            }

            Vector3? leftBefore = together > 0f ? HandRetargeting.WristAt(shape, into, ArmSide.Left) : null;
            Vector3? rightBefore = together > 0f ? HandRetargeting.WristAt(shape, into, ArmSide.Right) : null;
            PlacedBody body = Place(shape, into, neck, head, out PoseChain top, out PlacedPart face);
            bool apart = together < ApartFromTogether;
            (int leftUpper, int leftFore, bool leftRaised) = ClearArm(shape, body, face, top, ArmSide.Left, previous, frontOnly, hold.LeftShare, apart, into);
            (int rightUpper, int rightFore, bool rightRaised) = ClearArm(shape, body, face, top, ArmSide.Right, previous, frontOnly, hold.RightShare, apart, into);
            PlacedBody hips = PlaceHips(shape);
            int leftHips = ClearHips(shape, hips, top, ArmSide.Left, previous.LeftHips, frontOnly, into);
            int rightHips = ClearHips(shape, hips, top, ArmSide.Right, previous.RightHips, frontOnly, into);
            int crossing = ClearCrossing(shape, top, previous.Crossing, into);
            if (leftBefore is Vector3 leftFrom && rightBefore is Vector3 rightFrom
                && HandRetargeting.WristAt(shape, into, ArmSide.Left) is Vector3 leftTo
                && HandRetargeting.WristAt(shape, into, ArmSide.Right) is Vector3 rightTo)
            {
                // Kept out each on its own, the arm reaching across to a heart beside the face of an avatar with
                // a large head for its arms went back 5 cm and the other stayed, and the fingertips that had met
                // were two palms apart (the user's recordings "1216" and "1218", 2026-12-26).
                Vector3 leftMoved = leftTo - leftFrom;
                Vector3 rightMoved = rightTo - rightFrom;
                (Vector3 left, Vector3 right) = AsOne(leftMoved, rightMoved, together);
                ArmPlacement.WristsMoved(shape, into, left - leftMoved, right - rightMoved, into);
            }

            return new ClearanceSides(leftUpper, leftFore, rightUpper, rightFore, crossing, leftHips, rightHips, leftRaised, rightRaised);
        }

        /// <summary>
        /// How far each wrist of hands that touch each other (<paramref name="together"/>, 0 to 1) moves, after
        /// keeping the arms out of the body moved them by <paramref name="left"/> and <paramref name="right"/>: as
        /// far as they touch, both alike, nearly as the one moved more (each weighed by its length to the
        /// fourth, so the hands do not jump where the two are as long), so a hand kept out carries the other
        /// with it. Moves the other way, each hand kept out on its own side, are left as they are, as far as
        /// they oppose. Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) AsOne(Vector3 left, Vector3 right, float together)
        {
            float leftLength = left.sqrMagnitude;
            float rightLength = right.sqrMagnitude;
            float longer = Mathf.Max(leftLength, rightLength);
            if (together <= 0f || longer < 1e-12f)
            {
                return (left, right);
            }

            // How much they oppose, in the longer one's length: a tiny move the other way opposes little.
            float opposed = Mathf.Clamp01(-Vector3.Dot(left, right) / longer);
            float share = Mathf.Clamp01(together) * (1f - opposed);
            float leftWeight = leftLength * leftLength;
            float rightWeight = rightLength * rightLength;
            Vector3 both = ((left * leftWeight) + (right * rightWeight)) / (leftWeight + rightWeight);
            return (Vector3.Lerp(left, both, share), Vector3.Lerp(right, both, share));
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

            PlacedBody body = Place(shape, pose, neck, head, out PoseChain top);
            return Touches(shape, body, top, ArmSide.Left, pose) || Touches(shape, body, top, ArmSide.Right, pose);
        }

        /// <summary>
        /// Whether either forearm or hand of <paramref name="pose"/> reaches into the hips or what hangs from
        /// them, from any side, where <see cref="Apply"/> would move it; false without a shape. Pure.
        /// </summary>
        public static bool TouchesHips(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head)
        {
            if (shape == null)
            {
                return false;
            }

            Place(shape, pose, neck, head, out PoseChain top);
            PlacedBody hips = PlaceHips(shape);
            return TouchesHips(shape, hips, top, ArmSide.Left, pose) || TouchesHips(shape, hips, top, ArmSide.Right, pose);
        }

        private static bool TouchesHips(AvatarBodyShape shape, PlacedBody hips, PoseChain top, ArmSide side, BodyTarget pose)
        {
            Limb arm = Reach(shape, top, side, pose);
            return new HipsTest(hips, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, shape.Arm(side.IsLeft)).Hits(Quaternion.identity, out _);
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

            Place(shape, pose, neck, head, out PoseChain top);
            Limb left = Reach(shape, top, ArmSide.Left, pose);
            Limb right = Reach(shape, top, ArmSide.Right, pose);
            return Crosses(left.Shoulder + left.UpperArm, left.Forearm, left.Hand, shape.Arm(true), right.Shoulder + right.UpperArm, right.Forearm, right.Hand, shape.Arm(false), 0f);
        }

        /// <summary>
        /// The head and torso where <paramref name="pose"/> puts them, and the top of the torso the shoulders
        /// hang from: forward along the chain from the hips, which do not move, each bone where its parent's
        /// rotation carries the rest offset between them.
        /// </summary>
        private static PlacedBody Place(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, out PoseChain top)
        {
            return Place(shape, pose, neck, head, out top, out _);
        }

        /// <param name="face">The head without the hair that sways (<see cref="AvatarBodyShape.Face"/>), placed as the head.</param>
        private static PlacedBody Place(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head, out PoseChain top, out PlacedPart face)
        {
            var chain = new PoseChain(shape.Rest(AvatarBone.Hips));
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
            face = PlacedPart.Ellipsoid(chain.At + (head * shape.Face.Center), head, shape.Face.Radii);
            return new PlacedBody(placedHead, spine, chest, upperChest);
        }

        /// <summary>
        /// The bands of the hips, the thighs, and the skirt, from the top. On the hips where they rest: the hips
        /// turn and shift only a little while standing (7.9).
        /// </summary>
        private static PlacedBody PlaceHips(AvatarBodyShape shape)
        {
            if (!shape.Has(AvatarBone.Hips))
            {
                return default;
            }

            Vector3 at = shape.Rest(AvatarBone.Hips);
            return new PlacedBody(PlaceBand(shape, 0, at), PlaceBand(shape, 1, at), PlaceBand(shape, 2, at), PlaceBand(shape, 3, at));
        }

        private static PlacedPart PlaceBand(AvatarBodyShape shape, int band, Vector3 hips)
        {
            return shape.Hips(band) is PartShape part ? PlacedPart.Cylinder(hips + part.Center, Quaternion.identity, part.Radii) : default;
        }

        private static PlacedPart PlaceTorso(AvatarBodyShape shape, int index, PoseChain at)
        {
            // Only on the bone it was measured on; a missing bone's chain stops at its parent.
            AvatarBone bone = AvatarBodyShape.TorsoBones[index];
            return shape.Has(bone) && shape.Torso(index) is PartShape part
                ? PlacedPart.Cylinder(at.At + (at.Rotation * part.Center), at.Rotation, part.Radii)
                : default;
        }

        private static (int UpperSide, int ForeSide, bool Raised) ClearArm(AvatarBodyShape shape, PlacedBody body, PlacedPart face, PoseChain top, ArmSide side, ClearanceSides previous, bool frontOnly, float onFace, bool apart, BodyTarget into)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            Limb arm = Reach(shape, top, side, into);
            int upperSide = side.IsLeft ? previous.LeftUpper : previous.RightUpper;
            int foreSide = side.IsLeft ? previous.LeftFore : previous.RightFore;

            // A raised arm is kept out of the head without the hair that sways, as a person's raised arm lies
            // against the hair and the ears; and it goes out sideways from it first, whole about the shoulder,
            // so it keeps its bend.
            bool raised = onFace < HeldOnFace && apart && Raised(arm, side.IsLeft ? previous.LeftRaised : previous.RightRaised);
            if (raised)
            {
                body = body.WithHead(face);
                if (OutOfHead(face, arm, thickness, side) is Quaternion outward)
                {
                    into[side.UpperArm] = outward * into[side.UpperArm];
                    into[side.LowerArm] = outward * into[side.LowerArm];
                    into[side.Hand] = outward * into[side.Hand];
                    arm = Reach(shape, top, side, into);
                }
            }

            // The upper arm turns alone and the forearm keeps where it points, so both point where they
            // did on the camera's image, and the forearm moves with the elbow in depth.
            var whole = new UpperArmTest(body, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            Quaternion turn = Turn(whole, frontOnly ? 1 : upperSide, frontOnly, out upperSide);
            into[side.UpperArm] = turn * into[side.UpperArm];

            var forearm = new ForearmTest(body, arm.Shoulder + (turn * arm.UpperArm), arm.Forearm, arm.Hand, thickness, leaveHead: onFace >= HeldOnFace);
            Quaternion foreTurn = Turn(forearm, frontOnly ? 1 : foreSide, frontOnly, out foreSide);
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];
            return (upperSide, foreSide, raised);
        }

        /// <summary>
        /// Whether <paramref name="arm"/> is raised beside the head: its forearm within
        /// <see cref="RaisedDegrees"/> of pointing up and its upper arm within <see cref="UpperRaisedDegrees"/>, or
        /// <see cref="StillRaisedDegrees"/> and <see cref="StillUpperRaisedDegrees"/> while it
        /// <paramref name="was"/>. Pure.
        /// </summary>
        private static bool Raised(Limb arm, bool was)
        {
            return Vector3.Angle(arm.Forearm, Vector3.up) < (was ? StillRaisedDegrees : RaisedDegrees)
                && Vector3.Angle(arm.UpperArm, Vector3.up) < (was ? StillUpperRaisedDegrees : UpperRaisedDegrees);
        }

        /// <summary>
        /// The least turn of a raised <paramref name="arm"/> about its shoulder, out toward its own side, that
        /// takes it whole (upper arm, forearm, and hand) out of the <paramref name="head"/>; null when it does
        /// not reach into the head, has its elbow across the head's middle, starts in it, or cannot clear it
        /// within <see cref="MaxTurnDegrees"/>: there it is turned in depth, as before. A person raises an arm
        /// beside the head; an avatar's head is large for its arms, and only going out to the side takes a
        /// raised arm out of it without folding it. Pure.
        /// </summary>
        private static Quaternion? OutOfHead(PlacedPart head, Limb arm, ArmShape thickness, ArmSide side)
        {
            if (!head.Exists)
            {
                return null;
            }

            var toward = new Vector3(side.IsLeft ? -1f : 1f, 0f, 0f);
            Vector3 elbow = arm.Shoulder + arm.UpperArm;
            if ((elbow.x - head.Center.x) * toward.x <= 0f || head.Hits(arm.Shoulder, arm.Shoulder, thickness.UpperRadius))
            {
                return null;
            }

            var test = new RaisedArmTest(head, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            Vector3 limb = test.Direction;
            Vector3 plane = Vector3.ProjectOnPlane(toward, limb);
            if (limb.sqrMagnitude < 1e-12f || plane.sqrMagnitude < 1e-6f || !test.Hits(Quaternion.identity, out _))
            {
                return null;
            }

            Vector3 axis = Vector3.Cross(limb, plane).normalized;
            float limit = Mathf.Min(MaxTurnDegrees, Vector3.Angle(limb, toward) - AxisMarginDegrees);
            float angle = limit > 0f ? Clearing(test, axis, limit) : float.PositiveInfinity;
            return float.IsPositiveInfinity(angle) ? (Quaternion?)null : Quaternion.AngleAxis(angle, axis);
        }

        /// <summary>
        /// Keeps an arm's forearm and hand out of the hips, thighs, and skirt: first the forearm about the elbow,
        /// as a hand set on the hip moves from the elbow, which swung the arm half as far as turning it whole
        /// on the user's recording (2026-12-08); then, if still needed, the whole arm about the shoulder, the
        /// forearm carried unturned. Each is turned the least that clears toward the way out: forward or back
        /// when the arm reaches in across the front or the back, and out to that side when it reaches in at
        /// the side. Unlike the torso's sides, which a sleeve may lie against, a
        /// hand beside a skirt shows sunk in it, and only going out sideways takes it out. The way is kept
        /// from <paramref name="previous"/> (1 front, -1 back, 2 sideways, 0 none) until the arm is clearly at
        /// another side. Returns the way taken, or 0 when the arm is clear.
        /// </summary>
        private static int ClearHips(AvatarBodyShape shape, PlacedBody hips, PoseChain top, ArmSide side, int previous, bool frontOnly, BodyTarget into)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            Limb arm = Reach(shape, top, side, into);
            var whole = new HipsTest(hips, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            if (!whole.Nearest(out Vector2 nearest))
            {
                return 0;
            }

            bool hanging = Vector3.Angle(arm.Forearm, Vector3.down) < (previous == 2 ? StillHangingDegrees : HangingDegrees);
            int way = Way(nearest, previous, hanging, frontOnly);
            Vector3 toward = way == 2 ? new Vector3(nearest.x >= 0f ? 1f : -1f, 0f, 0f) : new Vector3(0f, 0f, way);
            Vector3 elbow = arm.Shoulder + arm.UpperArm;
            var forearm = new HipsTest(hips, elbow, Vector3.zero, arm.Forearm, arm.Hand, thickness);
            Quaternion foreTurn = TurnToward(forearm, toward);
            into[side.LowerArm] = foreTurn * into[side.LowerArm];
            into[side.Hand] = foreTurn * into[side.Hand];

            var turned = new HipsTest(hips, arm.Shoulder, arm.UpperArm, foreTurn * arm.Forearm, foreTurn * arm.Hand, thickness);
            Quaternion turn = TurnToward(turned, toward);
            into[side.UpperArm] = turn * into[side.UpperArm];
            return way;
        }

        /// <summary>
        /// The way out of the hips for a limb nearest their axis at <paramref name="nearest"/> (unit space, +Y
        /// the front): 1 forward, -1 back, 2 sideways, only for a <paramref name="hanging"/> forearm;
        /// <paramref name="previous"/> is kept until another side is clearly nearer. Pure.
        /// </summary>
        internal static int Way(Vector2 nearest, int previous, bool hanging, bool frontOnly)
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

        /// <summary>
        /// The least turn about the test's pivot that clears, in the plane of the limb and
        /// <paramref name="toward"/>, never past <see cref="MaxTurnDegrees"/> or nearer
        /// <paramref name="toward"/> than <see cref="AxisMarginDegrees"/>; the most when none clears.
        /// </summary>
        private static Quaternion TurnToward<T>(T test, Vector3 toward)
            where T : struct, ITurnTest
        {
            Vector3 limb = test.Direction;
            Vector3 plane = Vector3.ProjectOnPlane(toward, limb);
            if (limb.sqrMagnitude < 1e-12f || plane.sqrMagnitude < 1e-6f || !test.Hits(Quaternion.identity, out _))
            {
                return Quaternion.identity;
            }

            Vector3 axis = Vector3.Cross(limb, plane).normalized;
            float limit = Mathf.Min(MaxTurnDegrees, Vector3.Angle(limb, toward) - AxisMarginDegrees);
            if (limit <= 0f)
            {
                return Quaternion.identity;
            }

            float angle = Clearing(test, axis, limit);
            return Quaternion.AngleAxis(float.IsPositiveInfinity(angle) ? limit : angle, axis);
        }

        /// <summary>
        /// Keeps the forearms from passing through each other: when the forearms cross, or a hand crosses the
        /// other's forearm, the arm in front where they meet comes forward until it is clear (<see cref="Turn{T}"/>,
        /// forward only): its forearm about the elbow, or, when that alone does not clear, its upper arm about
        /// the shoulder, carrying the forearm unturned, then the forearm for what is left. On the camera's
        /// image both arms point where they did. The hands are not tested against each other, nor against the
        /// end of the other forearm by the wrist: hands clasped together do meet. The hand of the arm behind
        /// does not move the arm in front: in folded arms it is tucked under it. The arm in front is
        /// kept from <paramref name="previous"/> (1 left, -1 right, 0 none) until the other is clearly ahead.
        /// Returns the arm in front, or 0 when the arms do not meet.
        /// </summary>
        private static int ClearCrossing(AvatarBodyShape shape, PoseChain top, int previous, BodyTarget into)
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

            // The upper arm first, about the shoulder, carrying the forearm unturned, as a person's folded
            // arm in front comes forward from the shoulder with its forearm still across; then the forearm,
            // about the elbow, for what is left. Turning the forearm in depth keeps where it points on the
            // camera's image but shortens it there, so a forearm turned first drew its wrist back across to
            // its own side: on the user's recording of folded arms (2026-12-13) by two thirds of the
            // shoulder width, the folded arms looking like hands laid over each other.
            var whole = new CrossTest(moving.Shoulder, moving.UpperArm, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion turn = Turn(whole, 1, frontOnly: true, out _);
            var forearm = new CrossTest(moving.Shoulder + (turn * moving.UpperArm), Vector3.zero, moving.Forearm, moving.Hand, movingThickness, otherElbow, other.Forearm, other.Hand, otherThickness);
            Quaternion foreTurn = Turn(forearm, 1, frontOnly: true, out _);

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
        private static bool Crosses(Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness, Vector3 otherElbow, Vector3 otherForearm, Vector3 otherHand, ArmShape otherThickness, float margin, bool otherHandTucked = false)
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

        private static bool Touches(AvatarBodyShape shape, PlacedBody body, PoseChain top, ArmSide side, BodyTarget pose)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            Limb arm = Reach(shape, top, side, pose);
            return new UpperArmTest(body, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _)
                || new ForearmTest(body, arm.Shoulder + arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _);
        }

        /// <summary>Where an arm starts and the vectors along its upper arm, forearm, and hand.</summary>
        private static Limb Reach(AvatarBodyShape shape, PoseChain top, ArmSide side, BodyTarget pose)
        {
            Quaternion upper = pose[side.UpperArm];
            Quaternion lower = pose[side.LowerArm];
            PoseChain shoulder = top.Then(shape, side.ShoulderBone, pose[side.Shoulder]);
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
            public ClearanceSides(int leftUpper, int leftFore, int rightUpper, int rightFore, int crossing = 0, int leftHips = 0, int rightHips = 0, bool leftRaised = false, bool rightRaised = false)
            {
                LeftRaised = leftRaised;
                RightRaised = rightRaised;
                LeftHips = leftHips;
                RightHips = rightHips;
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

            /// <summary>The way each arm was moved out of the hips: 1 forward, -1 back, 2 sideways, 0 not at all.</summary>
            public int LeftHips { get; }

            public int RightHips { get; }

            /// <summary>
            /// Whether each arm was raised beside the head: kept out of the head without the hair that sways,
            /// going out sideways first.
            /// </summary>
            public bool LeftRaised { get; }

            public bool RightRaised { get; }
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

        /// <summary>
        /// The forearm and hand about the elbow, against the head and torso. A part the elbow is in is left
        /// out, and the head when <c>leaveHead</c> (a hand held on the face).
        /// </summary>
        private readonly struct ForearmTest : ITurnTest
        {
            private readonly PlacedBody _body;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;
            private readonly int _parts;

            public ForearmTest(PlacedBody body, Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness, bool leaveHead = false)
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
                    if (part.Exists && !(leaveHead && part.Round) && !part.Hits(elbow, elbow, thickness.LowerRadius))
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

        /// <summary>The whole arm about the shoulder, the forearm and hand carried unturned, against the head alone.</summary>
        private readonly struct RaisedArmTest : ITurnTest
        {
            private readonly PlacedPart _head;
            private readonly Vector3 _upperArm;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;

            public RaisedArmTest(PlacedPart head, Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
            {
                _head = head;
                Pivot = shoulder;
                _upperArm = upperArm;
                _forearm = forearm;
                _hand = hand;
                _thickness = thickness;
            }

            public Vector3 Pivot { get; }

            public Vector3 Direction => _upperArm + _forearm;

            public bool Hits(Quaternion turn, out Vector3 center)
            {
                Vector3 elbow = Pivot + (turn * _upperArm);
                Vector3 wrist = elbow + (turn * _forearm);
                Vector3 tip = wrist + (turn * _hand);
                center = _head.Center;
                return _head.Hits(Pivot, elbow, _thickness.UpperRadius) || _head.Hits(elbow, wrist, _thickness.LowerRadius) || _head.Hits(wrist, tip, _thickness.HandRadius);
            }
        }

        /// <summary>
        /// An arm's forearm and hand against the hips and skirt from every side: turned about the shoulder, the
        /// upper arm carries them without turning them; with no upper arm, they turn about the elbow, and a
        /// band the elbow is in is left out, as no turn about it would help.
        /// </summary>
        private readonly struct HipsTest : ITurnTest
        {
            private readonly PlacedBody _hips;
            private readonly Vector3 _upperArm;
            private readonly Vector3 _forearm;
            private readonly Vector3 _hand;
            private readonly ArmShape _thickness;
            private readonly int _parts;

            public HipsTest(PlacedBody hips, Vector3 pivot, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
            {
                _hips = hips;
                Pivot = pivot;
                _upperArm = upperArm;
                _forearm = forearm;
                _hand = hand;
                _thickness = thickness;
                _parts = 0;
                bool aboutElbow = upperArm.sqrMagnitude <= 0f;
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = hips[i];
                    if (part.Exists && !(aboutElbow && part.HitsAnySide(pivot, pivot, thickness.LowerRadius, out _)))
                    {
                        _parts |= 1 << i;
                    }
                }
            }

            public Vector3 Pivot { get; }

            public Vector3 Direction => _upperArm.sqrMagnitude > 0f ? _upperArm : _forearm;

            public bool Hits(Quaternion turn, out Vector3 center)
            {
                return Reaches(turn, out center, out _);
            }

            /// <summary>Whether the limb reaches in as it is, and where across the first band it comes nearest the axis.</summary>
            public bool Nearest(out Vector2 nearest)
            {
                return Reaches(Quaternion.identity, out _, out nearest);
            }

            private bool Reaches(Quaternion turn, out Vector3 center, out Vector2 nearest)
            {
                bool whole = _upperArm.sqrMagnitude > 0f;
                Vector3 elbow = Pivot + (turn * _upperArm);
                Vector3 wrist = elbow + (whole ? _forearm : turn * _forearm);
                Vector3 tip = wrist + (whole ? _hand : turn * _hand);
                for (int i = 0; i < PlacedBody.Count; i++)
                {
                    PlacedPart part = _hips[i];
                    if ((_parts & (1 << i)) != 0
                        && (part.HitsAnySide(elbow, wrist, _thickness.LowerRadius, out nearest) || part.HitsAnySide(wrist, tip, _thickness.HandRadius, out nearest)))
                    {
                        center = part.Center;
                        return true;
                    }
                }

                center = default;
                nearest = default;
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
                    ? Crosses(Pivot + (turn * _upperArm), _forearm, _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, CrossMarginMeters, otherHandTucked: true)
                    : Crosses(Pivot, turn * _forearm, turn * _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, CrossMarginMeters, otherHandTucked: true);
            }
        }

        /// <summary>
        /// Up to four parts of the body this frame: the head and the torso's parts (spine, chest, upper chest),
        /// or the bands of the hips. A part the model lacks is the default.
        /// </summary>
        private readonly struct PlacedBody
        {
            public const int Count = 4;

            private readonly PlacedPart _first;
            private readonly PlacedPart _second;
            private readonly PlacedPart _third;
            private readonly PlacedPart _fourth;

            public PlacedBody(PlacedPart first, PlacedPart second, PlacedPart third, PlacedPart fourth)
            {
                _first = first;
                _second = second;
                _third = third;
                _fourth = fourth;
            }

            /// <summary>The same body with <paramref name="head"/> as its first part, the head.</summary>
            public PlacedBody WithHead(PlacedPart head)
            {
                return new PlacedBody(head, _second, _third, _fourth);
            }

            public PlacedPart this[int index]
            {
                get
                {
                    switch (index)
                    {
                        case 0: return _first;
                        case 1: return _second;
                        case 2: return _third;
                        default: return _fourth;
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
    }
}
