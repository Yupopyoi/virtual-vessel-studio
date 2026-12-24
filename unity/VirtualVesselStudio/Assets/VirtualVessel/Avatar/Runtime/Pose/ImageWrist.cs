using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Where a tracked wrist is across and up as the camera sees it, as shares of the person's body, for the
    /// avatar's wrist to be put at the same place on its own (avatar detailed design 7.10): across, of the
    /// shoulder width from the shoulders' middle, outward positive; up, above the shoulders, of the height of
    /// the nose over them, and below, of the shoulder width (negative). The camera sees across and up well
    /// and depth poorly (tracking detailed design 8.4), so the depth is left to the arms.
    /// </summary>
    public readonly struct ImageWrist
    {
        public ImageWrist(float across, float up, float weight)
        {
            Across = across;
            Up = up;
            Weight = weight;
        }

        public float Across { get; }

        public float Up { get; }

        /// <summary>1 with the wrist, both shoulders, and the nose seen; 0 otherwise, and by default.</summary>
        public float Weight { get; }

        /// <summary>
        /// The wrist of the avatar's <paramref name="side"/> (in a mirror the person's other one) as shares;
        /// unweighted without the joints seen. Read from the smoothed positions in person space, whose X and Y
        /// lie across the camera's view: the image positions are not smoothed, and moved the hands 40% more
        /// on the recordings. Pure.
        /// </summary>
        public static ImageWrist Of(BodyPose body, ArmSide side, bool mirror)
        {
            if (body == null || !body.IsUsable)
            {
                return default;
            }

            BodyJoint wristJoint = mirror ? PoseRetargeting.Opposite(side.WristJoint) : side.WristJoint;
            BodyJoint shoulderJoint = mirror ? PoseRetargeting.Opposite(side.ShoulderJoint) : side.ShoulderJoint;
            if (!body.IsSeen(wristJoint) || !body.IsSeen(BodyJoint.LeftShoulder) || !body.IsSeen(BodyJoint.RightShoulder) || !body.IsSeen(BodyJoint.Nose))
            {
                return default;
            }

            return From(body[wristJoint], body[shoulderJoint], body[BodyJoint.LeftShoulder], body[BodyJoint.RightShoulder], body[BodyJoint.Nose]);
        }

        /// <summary>
        /// The shares from positions in person space (+Y up, X and Y across the camera's view): the wrist,
        /// its own side's shoulder, both shoulders, and the nose. Pure.
        /// </summary>
        public static ImageWrist From(Vector3 wrist, Vector3 ownShoulder, Vector3 leftShoulder, Vector3 rightShoulder, Vector3 nose)
        {
            Vector3 middle = (leftShoulder + rightShoulder) * 0.5f;
            float width = Mathf.Abs(leftShoulder.x - rightShoulder.x);
            float noseUp = nose.y - middle.y;
            if (width < 1e-4f || noseUp < 1e-4f)
            {
                return default;
            }

            float across = (wrist.x - middle.x) * Mathf.Sign(ownShoulder.x - middle.x) / width;
            float up = wrist.y - middle.y;
            return new ImageWrist(across, up >= 0f ? up / noseUp : up / width, 1f);
        }
    }

    /// <summary>
    /// Where a tracked hand's palm is from the nose as the camera sees it, in the person's face widths (from
    /// one ear to the other), for the avatar's palm to be put at the same place by its own face (avatar
    /// detailed design 7.10): across, the avatar's right positive, and up. A hand near the face is placed
    /// by the face rather than the body: an avatar's head is two to five times as wide for its shoulders as
    /// a person's, so a hand put at the person's shares of the body went into the avatar's face, or stopped
    /// short of it (the measurements of 2026-12-25). And how far in front of the ears the palm is, for
    /// whether it is in front of the face or behind the head.
    /// </summary>
    public readonly struct NearFace
    {
        // A person's palm, from the wrist to the middle finger's base, in face widths, for a hand whose
        // fingers are not tracked: 0.093 m over ears 0.134-0.150 m apart on the user's recordings.
        private const float PalmShare = 0.65f;

        public NearFace(Vector2 offset, float front, float weight)
        {
            Offset = offset;
            Front = front;
            Weight = weight;
        }

        /// <summary>From the nose to the palm's middle, across (the avatar's right positive) and up, in face widths.</summary>
        public Vector2 Offset { get; }

        /// <summary>How far in front of the middle of the ears the palm's middle is, in face widths; behind negative.</summary>
        public float Front { get; }

        /// <summary>1 with the wrist, the nose, and both ears seen; 0 otherwise, and by default.</summary>
        public float Weight { get; }

        /// <summary>
        /// The hand of the avatar's <paramref name="side"/> (in a mirror the person's other one) of
        /// <paramref name="frame"/>; unweighted without the joints seen. The palm's middle is the body's wrist
        /// moved by the tracked hand's wrist to its middle finger's base, as the hand's wrist is a few
        /// centimeters off the body's (4 cm at the median on the user's recordings); without the hand, along
        /// the forearm by a person's palm. Pure.
        /// </summary>
        public static NearFace Of(TrackingFrame frame, ArmSide side, bool mirror)
        {
            BodyPose body = frame?.Body;
            if (body == null || !body.IsUsable)
            {
                return default;
            }

            BodyJoint wristJoint = mirror ? PoseRetargeting.Opposite(side.WristJoint) : side.WristJoint;
            if (!body.IsSeen(wristJoint) || !body.IsSeen(BodyJoint.Nose) || !body.IsSeen(BodyJoint.LeftEar) || !body.IsSeen(BodyJoint.RightEar))
            {
                return default;
            }

            Vector3 wrist = body[wristJoint];
            HandPose hand = HandRetargeting.PersonHand(frame, side, mirror);
            Vector3? palm = hand != null && hand.IsUsable ? hand[HandJoint.MiddleMcp] - hand[HandJoint.Wrist] : (Vector3?)null;
            if (palm == null)
            {
                BodyJoint elbowJoint = mirror ? PoseRetargeting.Opposite(side.ElbowJoint) : side.ElbowJoint;
                Vector3 forearm = wrist - body[elbowJoint];
                float width = Vector3.Distance(body[BodyJoint.LeftEar], body[BodyJoint.RightEar]);
                palm = forearm.sqrMagnitude > 1e-8f ? forearm.normalized * (PalmShare * width) : Vector3.zero;
            }

            return From(wrist + palm.Value, body[BodyJoint.Nose], body[BodyJoint.LeftEar], body[BodyJoint.RightEar], mirror);
        }

        /// <summary>
        /// The palm's middle as seen from positions in person space (+X the person's right, +Y up, +Z toward
        /// the camera): the palm's middle, the nose, and the ears; across reflected in a mirror. The face's
        /// width is measured in all three axes so the head turning does not narrow it. Pure.
        /// </summary>
        public static NearFace From(Vector3 palm, Vector3 nose, Vector3 leftEar, Vector3 rightEar, bool mirror)
        {
            float width = Vector3.Distance(leftEar, rightEar);
            if (width < 1e-4f)
            {
                return default;
            }

            Vector3 offset = (palm - nose) / width;
            float front = (palm.z - ((leftEar.z + rightEar.z) * 0.5f)) / width;
            return new NearFace(new Vector2(mirror ? -offset.x : offset.x, offset.y), front, 1f);
        }
    }

    /// <summary>
    /// Both wrists as the camera saw them (<see cref="ImageWrist"/>), the gap between them
    /// (<see cref="ArmPlacement.SeenGap"/>), and the palms by the face (<see cref="NearFace"/>) with the
    /// avatar's head turn the face's tracking gave, for placing the arms (avatar detailed design 7.10); none
    /// seen by default.
    /// </summary>
    public readonly struct SeenWrists
    {
        public SeenWrists(ImageWrist left, ImageWrist right, Vector2? gap)
            : this(left, right, gap, default, default, Quaternion.identity)
        {
        }

        public SeenWrists(ImageWrist left, ImageWrist right, Vector2? gap, NearFace leftFace, NearFace rightFace, Quaternion head)
        {
            Left = left;
            Right = right;
            Gap = gap;
            LeftFace = leftFace;
            RightFace = rightFace;
            Head = head;
        }

        public ImageWrist Left { get; }

        public ImageWrist Right { get; }

        /// <summary>From the avatar's left wrist to its right one across and up, in shoulder widths; null unless both are seen.</summary>
        public Vector2? Gap { get; }

        public NearFace LeftFace { get; }

        public NearFace RightFace { get; }

        /// <summary>The avatar's head in the root's space, as the face's tracking turned it, for where its face is.</summary>
        public Quaternion Head { get; }

        /// <summary>The wrists of the person's <paramref name="body"/>, reflected in a mirror; no palms by the face. Pure.</summary>
        public static SeenWrists Of(BodyPose body, bool mirror)
        {
            return new SeenWrists(ImageWrist.Of(body, ArmSide.Left, mirror), ImageWrist.Of(body, ArmSide.Right, mirror), ArmPlacement.SeenGap(body, mirror));
        }

        /// <summary>
        /// The wrists and the palms by the face of the person in <paramref name="frame"/>, reflected in a
        /// mirror, with the avatar's <paramref name="head"/> turn. Pure.
        /// </summary>
        public static SeenWrists Of(TrackingFrame frame, bool mirror, Quaternion head)
        {
            BodyPose body = frame?.Body;
            return new SeenWrists(
                ImageWrist.Of(body, ArmSide.Left, mirror),
                ImageWrist.Of(body, ArmSide.Right, mirror),
                ArmPlacement.SeenGap(body, mirror),
                NearFace.Of(frame, ArmSide.Left, mirror),
                NearFace.Of(frame, ArmSide.Right, mirror),
                head);
        }
    }
}
