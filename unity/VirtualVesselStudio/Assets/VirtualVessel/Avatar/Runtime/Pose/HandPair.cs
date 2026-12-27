using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// How two hands placed near each other are kept apart and moved together (avatar detailed design 7.10):
    /// by the avatar's palms rather than its build, as far apart as the camera saw them, and by the face. Pure.
    /// </summary>
    public static class HandPair
    {
        /// <summary>
        /// The placed wrists <paramref name="left"/> and <paramref name="right"/> (meters, in the torso's
        /// frame) moved about their middle, as far as <paramref name="together"/>, to as many of the avatar's
        /// palms (<paramref name="palm"/> meters) apart as the person's wrists <paramref name="personLeft"/>
        /// and <paramref name="personRight"/> (shares) are of a person's: hands that meet in front of the body
        /// meet by the hands' size, not the body's, so an avatar with large hands for its build does not
        /// overlap them, nor one with small hands leave them apart. Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) HandsApart(Vector3 left, Vector3 right, Vector3 personLeft, Vector3 personRight, float palm, float together)
        {
            if (together <= 0f || palm <= 0f)
            {
                return (left, right);
            }

            Vector3 middle = (left + right) * 0.5f;
            Vector3 apart = Vector3.Lerp(right - left, (personRight - personLeft) * (palm / PersonArm.PalmShare), together);
            return (middle - (apart * 0.5f), middle + (apart * 0.5f));
        }

        /// <summary>
        /// The wrists <paramref name="left"/> and <paramref name="right"/> of hands together, each put by the
        /// face, moved about their middle to <paramref name="gap"/> apart (from the left wrist to the right one,
        /// as hands together are kept apart by the hands' size): the face says where the hands are, and the
        /// hands how far apart, as the relation nearest them decides first (user's decision, 2026-12-24). Kept
        /// only no nearer than the gap (<see cref="NotNearer"/>), hands put farther apart by the face stayed so:
        /// of the frames of a heart before the face in the user's recording "1215", 3% had the fingertips over
        /// a palm apart, 2% with this, and in "1218" 1% rather than none (2026-12-26). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) PairedByFace(Vector3 left, Vector3 right, Vector3 gap)
        {
            Vector3 middle = (left + right) * 0.5f;
            return (middle - (gap * 0.5f), middle + (gap * 0.5f));
        }

        /// <summary>
        /// The points <paramref name="left"/> and <paramref name="right"/> moved apart about their middle where
        /// they are nearer each other than <paramref name="gap"/> (from the left one to the right one), toward
        /// it as far as they are nearer; further apart, as they are. Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) NotNearer(Vector3 left, Vector3 right, Vector3 gap)
        {
            float apart = gap.magnitude;
            if (apart <= 1e-6f)
            {
                return (left, right);
            }

            Vector3 placed = right - left;
            float share = Mathf.Clamp01((apart - placed.magnitude) / apart);
            Vector3 middle = (left + right) * 0.5f;
            Vector3 half = Vector3.Lerp(placed, gap, share) * 0.5f;
            return (middle - half, middle + half);
        }

        /// <summary>
        /// The wrists <paramref name="left"/> and <paramref name="right"/> (the torso's frame) moved apart,
        /// each as far as its hand's part nearest the nose moves, so the parts, <paramref name="parts"/> apart
        /// (from the left one to the right one, the torso's frame), are no nearer than
        /// <paramref name="apart"/> side by side (<see cref="NotNearer"/>), for hands by the face whose fingers
        /// are not tracked. Such a hand follows its forearm, and the part is its palm's middle there: in a
        /// heart before the mouth the forearms point in, the two palms were a centimeter apart, each hand ran
        /// into the other forearm, and keeping the forearms from passing through each other turned one arm
        /// forward until its hand was at the forehead (3 of 11 avatars, the synthetic poses, 2026-12-26). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) PartsNotNearer(Vector3 left, Vector3 right, Vector3 parts, float apart)
        {
            (Vector3 leftPart, Vector3 rightPart) = NotNearer(Vector3.zero, parts, new Vector3(apart, 0f, 0f));
            return (left + leftPart, right + (rightPart - parts));
        }

        /// <summary>
        /// The placed wrists <paramref name="left"/> and <paramref name="right"/> (meters, in the torso's
        /// frame, <paramref name="torso"/> in the root's) moved about their middle so that, across and up in
        /// the root's space, they are as far apart as the wrists the camera saw (<paramref name="gap"/>, from
        /// the avatar's left to its right, in shoulder widths, as <see cref="SeenGap"/> gives), in the avatar's
        /// palms (<paramref name="palm"/> meters) for the person's; the depth between them is kept. The arms'
        /// directions give the person's wrists only roughly: in hearts held beside the face, the wrists they
        /// gave were 1.3 palms apart in height where the person's were 0.4 (the user's report and recording
        /// "134128", 2026-12-16). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) SeenApart(Vector3 left, Vector3 right, Quaternion torso, Vector2 gap, float palm)
        {
            if (palm <= 0f)
            {
                return (left, right);
            }

            Vector3 middle = (left + right) * 0.5f;
            Vector3 apart = torso * (right - left);
            Vector2 seen = gap * (palm / PersonArm.PalmShare);
            apart = Quaternion.Inverse(torso) * new Vector3(seen.x, seen.y, apart.z);
            return (middle - (apart * 0.5f), middle + (apart * 0.5f));
        }

        /// <summary>
        /// From the avatar's left wrist to its right one across and up as the camera saw them, in shoulder
        /// widths, from the person's <paramref name="body"/> (reflected in a mirror, where the avatar's left is
        /// the person's right); null unless both wrists and both shoulders are seen. Pure.
        /// </summary>
        public static Vector2? SeenGap(BodyPose body, bool mirror)
        {
            if (body == null || !body.IsUsable || !body.IsSeen(BodyJoint.LeftWrist) || !body.IsSeen(BodyJoint.RightWrist)
                || !body.IsSeen(BodyJoint.LeftShoulder) || !body.IsSeen(BodyJoint.RightShoulder))
            {
                return null;
            }

            float width = Vector3.Distance(body[BodyJoint.LeftShoulder], body[BodyJoint.RightShoulder]);
            if (width < 1e-4f)
            {
                return null;
            }

            Vector3 apart = mirror ? body[BodyJoint.LeftWrist] - body[BodyJoint.RightWrist] : body[BodyJoint.RightWrist] - body[BodyJoint.LeftWrist];
            return new Vector2(mirror ? -apart.x : apart.x, apart.y) / width;
        }

        /// <summary>
        /// How much further forward placed hands together at <paramref name="left"/> and
        /// <paramref name="right"/> (meters, in the torso's frame) go for their middle to be as many of the
        /// avatar's forearms (<paramref name="forearm"/> meters) in front of the shoulders as the person's
        /// (shares) are of a person's; never back. Hands held out together are held by the arms: mapped by
        /// the build, an avatar's large hands held near its chest reached into its chin (2026-12-13). Pure.
        /// </summary>
        public static float HandsForward(Vector3 left, Vector3 right, Vector3 personLeft, Vector3 personRight, float forearm)
        {
            float person = (personLeft.z + personRight.z) * 0.5f;
            float target = person / PersonArm.ForearmShare * forearm;
            return Mathf.Max(0f, target - ((left.z + right.z) * 0.5f));
        }
    }
}
