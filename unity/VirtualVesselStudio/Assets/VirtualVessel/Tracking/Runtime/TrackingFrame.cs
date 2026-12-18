using System;
using UnityEngine;

namespace VirtualVessel.Tracking
{
    /// <summary>
    /// What every part carries (tracking detailed design 6.1): whether its values can be used, how
    /// confident they are, and when the image they came from was taken.
    /// </summary>
    public abstract class TrackedPart
    {
        public TrackingStatus Status { get; set; }

        /// <summary>0 to 1.</summary>
        public float Confidence { get; set; }

        /// <summary>
        /// Seconds on the application's monotonic clock when the source image of the values was taken.
        /// While the part is lost, the time of the last usable values.
        /// </summary>
        public double Timestamp { get; set; }

        /// <summary>Whether the values can be used: tracked, possibly with low confidence.</summary>
        public bool IsUsable => Status == TrackingStatus.Tracked || Status == TrackingStatus.LowConfidence;

        protected void CopyHeader(TrackedPart other)
        {
            Status = other.Status;
            Confidence = other.Confidence;
            Timestamp = other.Timestamp;
        }
    }

    /// <summary>
    /// The body in person space: origin at the midpoint of the hips, +Y up, +Z the person's front,
    /// +X the person's right, meters (tracking detailed design 6.1, 6.2).
    /// </summary>
    public sealed class BodyPose : TrackedPart
    {
        public const int JointCount = 20;

        /// <summary>
        /// A joint seen less than this (MediaPipe's visibility, as <see cref="JointConfidence"/>) is not used to
        /// move anything; the one threshold for Tracking's corrections and the avatar alike.
        /// </summary>
        public const float MinVisibility = 0.5f;

        public Vector3[] Positions { get; } = new Vector3[JointCount];

        /// <summary>Positions in the image, 0 to 1 from the top left; used to estimate depth.</summary>
        public Vector2[] ImagePositions { get; } = new Vector2[JointCount];

        public float[] JointConfidence { get; } = new float[JointCount];

        public Vector3 this[BodyJoint joint]
        {
            get => Positions[(int)joint];
            set => Positions[(int)joint] = value;
        }

        /// <summary>
        /// Whether <paramref name="joint"/> is seen, so its position may move something: visible enough and
        /// inside the camera image (<see cref="IsSeen(float, Vector2)"/>).
        /// </summary>
        public bool IsSeen(BodyJoint joint)
        {
            return IsSeen(JointConfidence[(int)joint], ImagePositions[(int)joint]);
        }

        /// <summary>
        /// Whether an arm can be shown: its shoulder is seen, and its elbow or wrist. With the shoulder and the
        /// wrist seen, MediaPipe's guess of an elbow out of the image is good enough to place the arm by,
        /// and a camera that frames the upper body often cuts the elbow off while the hand is up.
        /// </summary>
        public bool IsArmSeen(BodyJoint shoulder, BodyJoint elbow, BodyJoint wrist)
        {
            return IsSeen(shoulder) && (IsSeen(elbow) || IsSeen(wrist));
        }

        /// <summary>Whether <paramref name="joint"/> is inside the camera image, seen or hidden there.</summary>
        public bool IsInImage(BodyJoint joint)
        {
            return IsInImage(ImagePositions[(int)joint]);
        }

        /// <summary>
        /// Whether a joint of <paramref name="visibility"/> at <paramref name="image"/> (0 to 1 from the top
        /// left) is seen. A joint outside the image is a guess even when MediaPipe calls it visible: on the
        /// user's recordings, a wrist out of the image was visible past <see cref="MinVisibility"/> in up to
        /// 100% of those frames, and moved the avatar's arm where the person's was not (tracking detailed
        /// design 8.4). Pure.
        /// </summary>
        public static bool IsSeen(float visibility, Vector2 image)
        {
            return visibility >= MinVisibility && IsInImage(image);
        }

        /// <summary>Whether <paramref name="image"/> (0 to 1 from the top left) is inside the image, its edges included. Pure.</summary>
        public static bool IsInImage(Vector2 image)
        {
            return image.x >= 0f && image.x <= 1f && image.y >= 0f && image.y <= 1f;
        }

        public void CopyFrom(BodyPose other)
        {
            CopyHeader(other);
            Array.Copy(other.Positions, Positions, JointCount);
            Array.Copy(other.ImagePositions, ImagePositions, JointCount);
            Array.Copy(other.JointConfidence, JointConfidence, JointCount);
        }
    }

    /// <summary>One hand in person space (tracking detailed design 6.4).</summary>
    public sealed class HandPose : TrackedPart
    {
        public const int JointCount = 21;

        /// <summary>
        /// How near across and up, in palms (wrist to the middle finger's base), the hands' nearest fingertips
        /// are for the hands to touch fully (<see cref="Touching"/>), and from where not at all.
        /// </summary>
        public const float TouchingPalms = 1f;
        public const float ApartPalms = 1.5f;

        /// <summary>
        /// The camera image's width over its height, for reading shapes from <see cref="ImagePositions"/>.
        /// Image positions are shares of each, and the observation does not carry the image's size; on the
        /// user's recordings a hand's shape fitted 1.7 at the median, near 16:9. A 4:3 image would tilt a line
        /// across the palm at 45° in the image by 8°.
        /// </summary>
        public const float ImageAspect = 16f / 9f;

        public Vector3[] Positions { get; } = new Vector3[JointCount];

        /// <summary>Positions in the image, 0 to 1 from the top left; for showing the points over the camera image.</summary>
        public Vector2[] ImagePositions { get; } = new Vector2[JointCount];

        /// <summary>From the wrist and the bases of the index and little fingers.</summary>
        public Quaternion PalmRotation { get; set; } = Quaternion.identity;

        public Vector3 this[HandJoint joint]
        {
            get => Positions[(int)joint];
            set => Positions[(int)joint] = value;
        }

        /// <summary>
        /// How much two hands touch each other (tracking detailed design 6.4): 1 with the nearest of their
        /// thumb, index, and middle fingertips within <see cref="TouchingPalms"/> of a palm of each other
        /// across and up, 0 from <see cref="ApartPalms"/>, eased between; 0 unless both are usable. Across and
        /// up only: the depth is the poorly seen part. Used by Tracking's corrections and by Avatar alike. Pure.
        /// </summary>
        public static float Touching(HandPose left, HandPose right)
        {
            if (left == null || right == null || !left.IsUsable || !right.IsUsable)
            {
                return 0f;
            }

            float palm = (Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]) + Vector3.Distance(right[HandJoint.Wrist], right[HandJoint.MiddleMcp])) * 0.5f;
            if (palm <= 1e-6f)
            {
                return 0f;
            }

            float nearest = Mathf.Min(Across(left, right, HandJoint.ThumbTip), Mathf.Min(Across(left, right, HandJoint.IndexTip), Across(left, right, HandJoint.MiddleTip)));
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ApartPalms, TouchingPalms, nearest / palm));
        }

        public void CopyFrom(HandPose other)
        {
            CopyHeader(other);
            Array.Copy(other.Positions, Positions, JointCount);
            Array.Copy(other.ImagePositions, ImagePositions, JointCount);
            PalmRotation = other.PalmRotation;
        }

        private static float Across(HandPose left, HandPose right, HandJoint joint)
        {
            Vector3 apart = left[joint] - right[joint];
            return new Vector2(apart.x, apart.y).magnitude;
        }
    }

    /// <summary>The head and face movement (tracking detailed design 6.3).</summary>
    public sealed class FacePose : TrackedPart
    {
        public const int ShapeCount = 52;

        /// <summary>In person space.</summary>
        public Quaternion HeadRotation { get; set; } = Quaternion.identity;

        /// <summary>Relative to the camera, meters; for leaning and moving closer.</summary>
        public Vector3 HeadPosition { get; set; }

        /// <summary>0 to 1 per <see cref="FaceShape"/>.</summary>
        public float[] Shapes { get; } = new float[ShapeCount];

        /// <summary>One bit per <see cref="FaceShape"/> the provider can track. A mask avoids an array of flags.</summary>
        public ulong SupportedShapes { get; set; }

        /// <summary>Yaw and pitch of the left eye, degrees; positive yaw toward the person's right, positive pitch up.</summary>
        public Vector2 LeftEyeGaze { get; set; }

        public Vector2 RightEyeGaze { get; set; }

        public float this[FaceShape shape]
        {
            get => Shapes[(int)shape];
            set => Shapes[(int)shape] = value;
        }

        public bool Supports(FaceShape shape)
        {
            return (SupportedShapes & (1UL << (int)shape)) != 0;
        }

        public static ulong AllShapesExcept(params FaceShape[] unsupported)
        {
            ulong mask = (1UL << ShapeCount) - 1;
            foreach (FaceShape shape in unsupported)
            {
                mask &= ~(1UL << (int)shape);
            }

            return mask;
        }

        public void CopyFrom(FacePose other)
        {
            CopyHeader(other);
            HeadRotation = other.HeadRotation;
            HeadPosition = other.HeadPosition;
            Array.Copy(other.Shapes, Shapes, ShapeCount);
            SupportedShapes = other.SupportedShapes;
            LeftEyeGaze = other.LeftEyeGaze;
            RightEyeGaze = other.RightEyeGaze;
        }
    }

    /// <summary>
    /// One observation of a person (tracking detailed design 6.1). Providers fill it raw; the tracking
    /// source publishes a smoothed one. Objects are reused, never allocated per observation.
    /// </summary>
    public sealed class TrackingFrame
    {
        public long Sequence { get; set; }

        /// <summary>When this frame was produced, on the same clock as the part timestamps.</summary>
        public double Time { get; set; }

        public BodyPose Body { get; } = new BodyPose();

        /// <summary>The person's own left hand.</summary>
        public HandPose LeftHand { get; } = new HandPose();

        public HandPose RightHand { get; } = new HandPose();

        public FacePose Face { get; } = new FacePose();

        public HandPose Hand(bool left)
        {
            return left ? LeftHand : RightHand;
        }

        public void CopyFrom(TrackingFrame other)
        {
            Sequence = other.Sequence;
            Time = other.Time;
            Body.CopyFrom(other.Body);
            LeftHand.CopyFrom(other.LeftHand);
            RightHand.CopyFrom(other.RightHand);
            Face.CopyFrom(other.Face);
        }

        /// <summary>Moves every time by <paramref name="offset"/> seconds, as when replaying a recording.</summary>
        public void ShiftTime(double offset)
        {
            Time += offset;
            Body.Timestamp += offset;
            LeftHand.Timestamp += offset;
            RightHand.Timestamp += offset;
            Face.Timestamp += offset;
        }
    }
}
