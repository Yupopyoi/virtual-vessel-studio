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
    /// Both wrists as the camera saw them (<see cref="ImageWrist"/>) and the gap between them
    /// (<see cref="ArmPlacement.SeenGap"/>), for placing the arms (avatar detailed design 7.10); none seen by
    /// default.
    /// </summary>
    public readonly struct SeenWrists
    {
        public SeenWrists(ImageWrist left, ImageWrist right, Vector2? gap)
        {
            Left = left;
            Right = right;
            Gap = gap;
        }

        public ImageWrist Left { get; }

        public ImageWrist Right { get; }

        /// <summary>From the avatar's left wrist to its right one across and up, in shoulder widths; null unless both are seen.</summary>
        public Vector2? Gap { get; }

        /// <summary>The wrists of the person's <paramref name="body"/>, reflected in a mirror. Pure.</summary>
        public static SeenWrists Of(BodyPose body, bool mirror)
        {
            return new SeenWrists(ImageWrist.Of(body, ArmSide.Left, mirror), ImageWrist.Of(body, ArmSide.Right, mirror), ArmPlacement.SeenGap(body, mirror));
        }
    }
}
