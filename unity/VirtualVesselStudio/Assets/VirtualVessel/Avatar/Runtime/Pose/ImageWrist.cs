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
    /// Where the part of a tracked hand nearest the nose is from the nose as the camera sees it, in the
    /// person's face widths (from one ear to the other), for the same part of the avatar's hand to be put at
    /// the same place by its own face (avatar detailed design 7.10): across, the avatar's right positive, and
    /// up. A hand near the face is placed by the face rather than the body: an avatar's head is two to five
    /// times as wide for its shoulders as a person's, so a hand put at the person's shares of the body went
    /// into the avatar's face, or stopped short of it (the measurements of 2026-12-25). The part nearest the
    /// nose is the one on or next to the face's features: with hands over the mouth, the fingertips were on
    /// it and the palm's middle below the chin, and an avatar's hand is a third to four fifths of a person's
    /// for its face, so the avatar's palm put at the person's place left its fingers below the mouth (the
    /// user's report and recording "135925", 2026-12-25). And how far in front of the ears that part is, for
    /// whether it is in front of the face or behind the head, and where it is from the palm's middle.
    /// </summary>
    public readonly struct NearFace
    {
        // A person's palm, from the wrist to the middle finger's base, in face widths, for a hand whose
        // fingers are not tracked: 0.093 m over ears 0.134-0.150 m apart on the user's recordings.
        private const float PalmShare = 0.65f;

        // How fast a hand joint's weight falls with its distance from the nose, in face widths: the part
        // nearest it is a mean of the joints, weighted so, which moves smoothly as the nearest joint changes.
        private const float NearestSpread = 0.15f;

        // How far apart across the camera's view, in meters, the ears and the shoulders together must be for
        // the image's scale to be read from them; a person turned side on shows them nearly on one line.
        private const float MinSpanMeters = 0.1f;

        // How far the hand's wrist may be from the body's in the image, in face widths, for the hand's image
        // to be taken where it is, and from where it is moved fully onto the body's wrist: they were within
        // 0.6 of each other on 95 percent of the frames with a hand by the face, 0.84 on 99 percent, and 2.8
        // apart where the hand found was the other one (the user's recordings, 2026-12-25).
        private const float TrustedApartShare = 0.8f;
        private const float UntrustedApartShare = 1.2f;

        public NearFace(Vector2 offset, float front, float weight)
            : this(offset, front, weight, Vector3.zero)
        {
        }

        public NearFace(Vector2 offset, float front, float weight, Vector3 reach, bool handSeen = false, Vector2? shoulder = null)
        {
            Offset = offset;
            Front = front;
            Weight = weight;
            Reach = reach;
            HandSeen = handSeen;
            Shoulder = shoulder;
        }

        /// <summary>From the nose to the hand's part nearest it, across (the avatar's right positive) and up, in face widths.</summary>
        public Vector2 Offset { get; }

        /// <summary>How far in front of the middle of the ears that part is, in face widths; behind negative.</summary>
        public float Front { get; }

        /// <summary>1 with the wrist, the nose, and both ears seen; 0 otherwise, and by default.</summary>
        public float Weight { get; }

        /// <summary>
        /// From the palm's middle (the middle finger's base) to that part, in the person's palms (from the
        /// wrist to the middle finger's base): the avatar's right, up, and toward the camera positive. Zero
        /// without the tracked hand.
        /// </summary>
        public Vector3 Reach { get; }

        /// <summary>
        /// Whether the part was read from the tracked hand's joints; without them it is the palm's middle
        /// along the forearm, and the avatar's hand follows its forearm.
        /// </summary>
        public bool HandSeen { get; }

        /// <summary>
        /// From the nose to the person's shoulder joint nearer the part, across (the avatar's right positive)
        /// and up, in face widths as <see cref="Offset"/>; null without both shoulders seen.
        /// </summary>
        public Vector2? Shoulder { get; }

        /// <summary>
        /// The hand of the avatar's <paramref name="side"/> (in a mirror the person's other one) of
        /// <paramref name="frame"/>; unweighted without the joints seen. Across and up are read in the camera's
        /// image, where the hand's joints, the nose, and the ears are found precisely: in person space the hand
        /// hangs on the body's wrist, which was 6-8 cm off the hand's own at the median and moved a hand held
        /// over the mouth down to the chin; the hand's own joints were still 0.3 face widths off the image's at
        /// the median (the user's recording "135925", 2026-12-25), and shook no less. The part nearest the nose
        /// is the hand joints' mean weighted by nearness to it there; its depth and its place on the hand come
        /// from the hand's joints in person space. A hand seen far from the body's wrist in the image is moved
        /// onto it (<see cref="OntoWrist"/>). Without the hand, or when the image's scale cannot be read
        /// (<see cref="ImagePerMeter"/>), the palm's middle, along the forearm by a person's palm. The shoulder
        /// nearer the part is read where the part is (<see cref="Shoulder"/>). Pure.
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
            Vector3 nose = body[BodyJoint.Nose];
            Vector3 leftEar = body[BodyJoint.LeftEar];
            Vector3 rightEar = body[BodyJoint.RightEar];
            float width = Vector3.Distance(leftEar, rightEar);
            bool shoulders = body.IsSeen(BodyJoint.LeftShoulder) && body.IsSeen(BodyJoint.RightShoulder);
            HandPose hand = HandRetargeting.PersonHand(frame, side, mirror);
            float perMeter = ImagePerMeter(body);
            if (hand == null || !hand.IsUsable || perMeter <= 0f || width < 1e-4f)
            {
                BodyJoint elbowJoint = mirror ? PoseRetargeting.Opposite(side.ElbowJoint) : side.ElbowJoint;
                Vector3 forearm = wrist - body[elbowJoint];
                Vector3 palm = forearm.sqrMagnitude > 1e-8f ? forearm.normalized * (PalmShare * width) : Vector3.zero;
                NearFace alongForearm = From(wrist + palm, nose, leftEar, rightEar, mirror);
                if (!shoulders || width < 1e-4f)
                {
                    return alongForearm;
                }

                Vector2 part = Across(wrist + palm - nose) / width;
                Vector2 shoulder = NearerShoulder(part, Across(body[BodyJoint.LeftShoulder] - nose) / width, Across(body[BodyJoint.RightShoulder] - nose) / width);
                return new NearFace(alongForearm.Offset, alongForearm.Front, alongForearm.Weight, Vector3.zero, shoulder: Mirrored(shoulder, mirror));
            }

            float seenWidth = width * perMeter;
            Vector2 shift = OntoWrist(InImage(hand.ImagePositions[(int)HandJoint.Wrist]), InImage(body.ImagePositions[(int)wristJoint]), seenWidth);

            // The hand's image moved by shift is the nose moved back by it.
            Vector2 noseImage = InImage(body.ImagePositions[(int)BodyJoint.Nose]);
            Vector2 seenNose = noseImage - shift;
            (Vector2 seen, Vector3 nearest) = Nearest(hand.ImagePositions, hand.Positions, seenNose, seenWidth);
            Vector2 offset = (seen - seenNose) / seenWidth;
            float front = (nearest.z - ((leftEar.z + rightEar.z) * 0.5f)) / width;
            float palmLength = Vector3.Distance(hand[HandJoint.MiddleMcp], hand[HandJoint.Wrist]);
            Vector3 reach = palmLength > 1e-4f ? (nearest - hand[HandJoint.MiddleMcp]) / palmLength : Vector3.zero;
            Vector2? nearer = shoulders
                ? Mirrored(NearerShoulder(offset, (InImage(body.ImagePositions[(int)BodyJoint.LeftShoulder]) - noseImage) / seenWidth, (InImage(body.ImagePositions[(int)BodyJoint.RightShoulder]) - noseImage) / seenWidth), mirror)
                : null;
            return mirror
                ? new NearFace(new Vector2(-offset.x, offset.y), front, 1f, new Vector3(-reach.x, reach.y, reach.z), handSeen: true, shoulder: nearer)
                : new NearFace(offset, front, 1f, reach, handSeen: true, shoulder: nearer);
        }

        /// <summary>
        /// Of the shoulders <paramref name="left"/> and <paramref name="right"/>, the one nearer the hand's
        /// <paramref name="part"/> (all from the nose, in the same units). Pure.
        /// </summary>
        public static Vector2 NearerShoulder(Vector2 part, Vector2 left, Vector2 right)
        {
            return (part - left).sqrMagnitude <= (part - right).sqrMagnitude ? left : right;
        }

        private static Vector2 Across(Vector3 offset)
        {
            return new Vector2(offset.x, offset.y);
        }

        private static Vector2 Mirrored(Vector2 offset, bool mirror)
        {
            return mirror ? new Vector2(-offset.x, offset.y) : offset;
        }

        /// <summary>
        /// The hand's part nearest the <paramref name="nose"/> (across and up in image heights, as
        /// <see cref="InImage"/>) as the camera saw it, from its joints' <paramref name="images"/> (0 to 1
        /// from the image's top left), and the same part of the hand's <paramref name="joints"/> in person
        /// space: their means, each joint weighted by how near it is to the nose in face widths
        /// (<paramref name="width"/> image heights), so the joint nearest it counts most and the means move
        /// smoothly as another becomes the nearest. Pure.
        /// </summary>
        public static (Vector2 Seen, Vector3 Joint) Nearest(Vector2[] images, Vector3[] joints, Vector2 nose, float width)
        {
            int count = Mathf.Min(images?.Length ?? 0, joints?.Length ?? 0);
            if (count == 0 || width < 1e-6f)
            {
                return (nose, Vector3.zero);
            }

            float least = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                least = Mathf.Min(least, Vector2.Distance(InImage(images[i]), nose) / width);
            }

            Vector2 seen = Vector2.zero;
            Vector3 joint = Vector3.zero;
            float weights = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector2 image = InImage(images[i]);
                float weight = Mathf.Exp(-((Vector2.Distance(image, nose) / width) - least) / NearestSpread);
                seen += image * weight;
                joint += joints[i] * weight;
                weights += weight;
            }

            return (seen / weights, joint / weights);
        }

        /// <summary>
        /// How far to move a hand seen with its wrist at <paramref name="handWrist"/> toward the body's wrist
        /// at <paramref name="bodyWrist"/> (both across and up in image heights, as <see cref="InImage"/>), for
        /// a face <paramref name="width"/> image heights wide: not at all while they are within 0.8 face widths
        /// of each other, fully onto it from 1.2, eased between. Far apart, the hand found is not the one on that
        /// wrist: the hand tracker took the other hand for it for a few frames, and the hand's part read there
        /// went across the face and back (the user's recording "160202"). Pure.
        /// </summary>
        public static Vector2 OntoWrist(Vector2 handWrist, Vector2 bodyWrist, float width)
        {
            if (width < 1e-6f)
            {
                return Vector2.zero;
            }

            Vector2 apart = bodyWrist - handWrist;
            float share = Mathf.Clamp01(((apart.magnitude / width) - TrustedApartShare) / (UntrustedApartShare - TrustedApartShare));
            return apart * (share * share * (3f - (2f * share)));
        }

        /// <summary>
        /// A position in the camera's image (0 to 1 from the top left) across and up in image heights, along
        /// person space's axes: +X the person's right, the image's left, as the camera faces the person; +Y
        /// up. The image is taken as <see cref="HandPose.ImageAspect"/> wide. Pure.
        /// </summary>
        public static Vector2 InImage(Vector2 image)
        {
            return new Vector2(-image.x * HandPose.ImageAspect, -image.y);
        }

        /// <summary>
        /// How many image heights a meter across the camera's view at the person is, from the ears and, when
        /// seen, the shoulders: as far apart in the image as across and up in person space. 0 when they are
        /// too near one line across to tell, as for a person turned side on. Pure.
        /// </summary>
        public static float ImagePerMeter(BodyPose body)
        {
            if (body == null || !body.IsUsable)
            {
                return 0f;
            }

            float image = Apart(body, BodyJoint.LeftEar, BodyJoint.RightEar, out float meters);
            if (body.IsSeen(BodyJoint.LeftShoulder) && body.IsSeen(BodyJoint.RightShoulder))
            {
                image += Apart(body, BodyJoint.LeftShoulder, BodyJoint.RightShoulder, out float shoulders);
                meters += shoulders;
            }

            return meters >= MinSpanMeters ? image / meters : 0f;
        }

        private static float Apart(BodyPose body, BodyJoint a, BodyJoint b, out float meters)
        {
            Vector3 across = body[a] - body[b];
            meters = new Vector2(across.x, across.y).magnitude;
            return Vector2.Distance(InImage(body.ImagePositions[(int)a]), InImage(body.ImagePositions[(int)b]));
        }

        /// <summary>
        /// A hand's part as seen from positions in person space (+X the person's right, +Y up, +Z toward
        /// the camera): the part, the nose, and the ears; across reflected in a mirror. The face's width is
        /// measured in all three axes so the head turning does not narrow it. Pure.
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
