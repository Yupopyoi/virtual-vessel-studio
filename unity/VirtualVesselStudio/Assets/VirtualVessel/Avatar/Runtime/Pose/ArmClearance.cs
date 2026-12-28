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
    /// The body is placed by <see cref="PlacedUpperBody"/> and <see cref="PlacedBody"/>, the turns found by
    /// <see cref="ArmTurn"/>; the hips are cleared by <see cref="HipsClearance"/>, and the crossing forearms
    /// by <see cref="ArmCrossing"/>.
    /// </remarks>
    public static partial class ArmClearance
    {
        /// <summary>The most an arm is turned; past it the arm stays where that turn puts it, so it never jumps.</summary>
        public const float MaxTurnDegrees = ArmTurn.MaxDegrees;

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
            PlacedUpperBody body = PlacedUpperBody.Of(shape, into, neck, head);
            PoseChain top = body.Top;
            bool apart = together < ApartFromTogether;
            (int leftUpper, int leftFore, bool leftRaised) = ClearArm(shape, body, ArmSide.Left, previous, frontOnly, hold.LeftShare, apart, into);
            (int rightUpper, int rightFore, bool rightRaised) = ClearArm(shape, body, ArmSide.Right, previous, frontOnly, hold.RightShare, apart, into);
            PlacedBody hips = PlacedBody.Hips(shape);
            int leftHips = HipsClearance.Clear(shape, hips, top, ArmSide.Left, previous.LeftHips, frontOnly, into);
            int rightHips = HipsClearance.Clear(shape, hips, top, ArmSide.Right, previous.RightHips, frontOnly, into);
            int crossing = ArmCrossing.Clear(shape, top, previous.Crossing, into);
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
                ArmReach.WristsMoved(shape, into, left - leftMoved, right - rightMoved, into);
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

            PlacedUpperBody body = PlacedUpperBody.Of(shape, pose, neck, head);
            return Touches(shape, body, ArmSide.Left, pose) || Touches(shape, body, ArmSide.Right, pose);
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

            PoseChain top = PlacedUpperBody.Of(shape, pose, neck, head).Top;
            PlacedBody hips = PlacedBody.Hips(shape);
            return HipsClearance.Touches(shape, hips, top, ArmSide.Left, pose) || HipsClearance.Touches(shape, hips, top, ArmSide.Right, pose);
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

            PoseChain top = PlacedUpperBody.Of(shape, pose, neck, head).Top;
            ArmLimb left = ArmLimb.Of(shape, top, ArmSide.Left, pose);
            ArmLimb right = ArmLimb.Of(shape, top, ArmSide.Right, pose);
            return ArmCrossing.Crosses(left.Shoulder + left.UpperArm, left.Forearm, left.Hand, shape.Arm(true), right.Shoulder + right.UpperArm, right.Forearm, right.Hand, shape.Arm(false), 0f);
        }

        private static (int UpperSide, int ForeSide, bool Raised) ClearArm(AvatarBodyShape shape, PlacedUpperBody placed, ArmSide side, ClearanceSides previous, bool frontOnly, float onFace, bool apart, BodyTarget into)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            ArmLimb arm = ArmLimb.Of(shape, placed.Top, side, into);
            int upperSide = side.IsLeft ? previous.LeftUpper : previous.RightUpper;
            int foreSide = side.IsLeft ? previous.LeftFore : previous.RightFore;
            PlacedBody body = placed.Parts;

            // A raised arm is kept out of the head without the hair that sways, as a person's raised arm lies
            // against the hair and the ears; and it goes out sideways from it first, whole about the shoulder,
            // so it keeps its bend.
            bool raised = onFace < HeldOnFace && apart && Raised(arm, side.IsLeft ? previous.LeftRaised : previous.RightRaised);
            if (raised)
            {
                body = body.WithHead(placed.Face);
                if (OutOfHead(placed.Face, arm, thickness, side) is Quaternion outward)
                {
                    into[side.UpperArm] = outward * into[side.UpperArm];
                    into[side.LowerArm] = outward * into[side.LowerArm];
                    into[side.Hand] = outward * into[side.Hand];
                    arm = ArmLimb.Of(shape, placed.Top, side, into);
                }
            }

            // The upper arm turns alone and the forearm keeps where it points, so both point where they
            // did on the camera's image, and the forearm moves with the elbow in depth.
            var whole = new UpperArmHit(body, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness);
            Quaternion turn = ArmTurn.InDepth(whole, frontOnly ? 1 : upperSide, frontOnly, out upperSide);
            into[side.UpperArm] = turn * into[side.UpperArm];

            var forearm = new ForearmHit(body, arm.Shoulder + (turn * arm.UpperArm), arm.Forearm, arm.Hand, thickness, leaveHead: onFace >= HeldOnFace);
            Quaternion foreTurn = ArmTurn.InDepth(forearm, frontOnly ? 1 : foreSide, frontOnly, out foreSide);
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
        private static bool Raised(ArmLimb arm, bool was)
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
        private static Quaternion? OutOfHead(PlacedPart head, ArmLimb arm, ArmShape thickness, ArmSide side)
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

            return ArmTurn.Toward(new RaisedArmHit(head, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness), toward, orNone: true);
        }

        private static bool Touches(AvatarBodyShape shape, PlacedUpperBody placed, ArmSide side, BodyTarget pose)
        {
            ArmShape thickness = shape.Arm(side.IsLeft);
            ArmLimb arm = ArmLimb.Of(shape, placed.Top, side, pose);
            return new UpperArmHit(placed.Parts, arm.Shoulder, arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _)
                || new ForearmHit(placed.Parts, arm.Shoulder + arm.UpperArm, arm.Forearm, arm.Hand, thickness).Hits(Quaternion.identity, out _);
        }
    }
}
