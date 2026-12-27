using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// A typical person's build, and where the person's hands are by it (avatar detailed design 7.10): the
    /// person's wrist found from the tracked directions, as shares of the shoulder width across, of the
    /// shoulders-to-hips length up and down, and of the chest's depth front to back, from the middle of the
    /// shoulders in the torso's frame; how near it is to the torso, how bent the arm is, and how near the hands
    /// are to each other. <see cref="ArmPlacement"/> maps the same shares onto the avatar's body. Pure.
    /// </summary>
    /// <remarks>
    /// The person's build is a typical one, as shares of the distance between the shoulder joints, close to
    /// the user's on the recording (upper arm 0.63-0.69, forearm 0.63-0.70): the hips were out of the camera
    /// on the whole recording, so their height is a typical share, and the limbs' measured lengths spread by
    /// about a fifth with the tracked depth. The scale drops out, as only shares are mapped.
    /// </remarks>
    public static class PersonArm
    {
        /// <summary>How far from the torso, in meters on the person, a hand begins to be placed.</summary>
        public const float StartMeters = 0.15f;

        /// <summary>How near the torso, in meters on the person, a hand is placed fully.</summary>
        public const float FullMeters = 0.05f;

        /// <summary>How far the elbow bends, between the upper arm and the forearm, before a hand begins to be placed.</summary>
        public const float StraightDegrees = 30f;

        /// <summary>How far the elbow bends for a hand to be placed fully.</summary>
        public const float BentDegrees = 60f;

        // A person's build, as shares of the distance between the shoulder joints.
        private const float UpperArmShare = 0.65f;

        internal const float ForearmShare = 0.68f;

        // From the shoulders down to the hip joints: MediaPipe's own guess of the user's hips, out of the
        // image, was 1.41 on the recording.
        internal const float TorsoShare = 1.4f;

        // Half the chest's depth.
        internal const float ChestDepthShare = 0.33f;

        // Half the width counted as the torso's for the distance to it, out to the upper arms beside it:
        // folded hands hold the other arm, out past the chest's sides.
        private const float TorsoWidthShare = 0.6f;

        // The torso's top, above the shoulder line, for the distance to it.
        private const float TorsoTopShare = 0.15f;

        // Room in front of the chest, for the distance to the torso, for forearms folded on it: on the user's
        // recording the folded wrists were 0.64-1.0 of the shoulder width in front of the shoulder line.
        internal const float FoldedShare = 0.3f;

        // A person's palm, from the wrist to the middle finger's base: 0.29 of the shoulder width on the
        // recording of 2026-12-13 (0.092 m over 0.32 m).
        internal const float PalmShare = 0.29f;

        // How many palms apart a person's wrists are for the hands to be placed apart by the avatar's palms
        // rather than its build, fully within the first and not from the second: in a two-handed heart the
        // user's wrists were 2.0-2.8 palms apart.
        private const float TogetherPalms = 3f;

        private const float ApartPalms = 6f;

        // Where a wrist seen begins and ends being put at the place seen, as shares of the nose's height over
        // the shoulders: a two-handed heart's wrists were at -0.35 to 0.1 of it on the recordings.
        private const float FaceFromShare = 0.5f;

        private const float FaceFullShare = 1f;

        // How far in front of the shoulders, in shoulder widths, hands together are held at least when the body
        // was tracked without depth (HeldDepth): the wrists of hearts and clasped hands were 0.54-1.0 in front
        // on the user's recordings in 3D, 0.7 in the middle (2026-12-27).
        private const float TogetherFrontShare = 0.7f;

        // The distance between a person's shoulder joints, in meters, to read the distances above in meters.
        private const float ShoulderMeters = 0.33f;

        /// <summary>
        /// Where a person's wrist is, as shares of the shoulder width from the middle of the shoulders, in the
        /// torso's frame (+X the avatar's right, +Y up, +Z front), from the arm's directions in it. Pure.
        /// </summary>
        public static Vector3 PersonWrist(bool left, Vector3 upperArm, Vector3 forearm)
        {
            return new Vector3(left ? -0.5f : 0.5f, 0f, 0f) + (upperArm.normalized * UpperArmShare) + (forearm.normalized * ForearmShare);
        }

        /// <summary>
        /// How much a hand at <paramref name="wrist"/> (shares, as <see cref="PersonWrist"/> gives) is placed:
        /// 0 from <see cref="StartMeters"/> away from the person's torso, 1 within <see cref="FullMeters"/>,
        /// eased between. Pure.
        /// </summary>
        public static float Nearness(Vector3 wrist)
        {
            float x = Mathf.Max(0f, Mathf.Abs(wrist.x) - TorsoWidthShare);
            float y = Mathf.Max(0f, Mathf.Max(wrist.y - TorsoTopShare, -TorsoShare - wrist.y));
            float z = Mathf.Max(0f, wrist.z > 0f ? wrist.z - ChestDepthShare - FoldedShare : -wrist.z - ChestDepthShare);
            float meters = new Vector3(x, y, z).magnitude * ShoulderMeters;
            float share = Mathf.Clamp01((StartMeters - meters) / (StartMeters - FullMeters));
            return share * share * (3f - (2f * share));
        }

        /// <summary>
        /// How much an arm is bent for its hand to be placed: 0 to <see cref="StraightDegrees"/> between the
        /// upper arm and the forearm, 1 from <see cref="BentDegrees"/>, eased between. Pure.
        /// </summary>
        public static float Bent(Vector3 upperArm, Vector3 forearm)
        {
            float share = Mathf.Clamp01((Vector3.Angle(upperArm, forearm) - StraightDegrees) / (BentDegrees - StraightDegrees));
            return share * share * (3f - (2f * share));
        }

        /// <summary>
        /// How much hands together in <paramref name="pose"/> are held by the arms: as much as the more bent
        /// arm is <see cref="Bent"/>. Hands together are brought together, and their fingertips met, only as far
        /// as they are held so. Straight arms stay as they point, as a straight arm does when placed alone: the
        /// person's straight arms raised with the hands touching above the head, brought together by the
        /// avatar's, which are short for its head, bent onto it (the user's recording "131338", 2026-12-27).
        /// On the user's other recordings, the more bent arm was bent past 60° on 96–100% of the frames
        /// with the hands together, and on "131338" 20–25°. Pure.
        /// </summary>
        public static float Held(BodyTarget pose)
        {
            Vector3 leftRest = PoseRetargeting.RestDirection(true);
            Vector3 rightRest = PoseRetargeting.RestDirection(false);
            return Mathf.Max(
                Bent(pose[UpperBodyBone.LeftUpperArm] * leftRest, pose[UpperBodyBone.LeftLowerArm] * leftRest),
                Bent(pose[UpperBodyBone.RightUpperArm] * rightRest, pose[UpperBodyBone.RightLowerArm] * rightRest));
        }

        /// <summary>
        /// How much two hands at <paramref name="left"/> and <paramref name="right"/> (shares, as
        /// <see cref="PersonWrist"/> gives) are together: 1 within <see cref="TogetherPalms"/> of a person's
        /// palm of each other, 0 from <see cref="ApartPalms"/>, eased between. Pure.
        /// </summary>
        public static float Together(Vector3 left, Vector3 right)
        {
            float palms = Vector3.Distance(left, right) / PalmShare;
            float share = Mathf.Clamp01((ApartPalms - palms) / (ApartPalms - TogetherPalms));
            return share * share * (3f - (2f * share));
        }

        /// <summary>
        /// How far in front of the shoulders, in shoulder widths (as <see cref="PersonWrist"/>), a wrist
        /// <paramref name="z"/> of hands this far <paramref name="together"/> (<see cref="Together"/>) is held
        /// when the body was tracked without depth (2D): at least <see cref="TogetherFrontShare"/> as far as
        /// they are together. Flattened, the wrists are always 0.45 in front (tracking detailed design 8.6),
        /// where the hands of a heart before the chest ran into an avatar's deep chest and keeping each out of
        /// it pushed them apart. Pure.
        /// </summary>
        public static float HeldDepth(float z, float together)
        {
            return Mathf.Lerp(z, Mathf.Max(z, TogetherFrontShare), Mathf.Clamp01(together));
        }

        /// <summary>
        /// How much a wrist <paramref name="up"/> (shares, as <see cref="ImageWrist.Up"/>) is put where it was
        /// seen: fully up to <see cref="FaceFromShare"/> of the nose's height, not from
        /// <see cref="FaceFullShare"/>, eased between. Around the head the avatar's proportions differ most:
        /// a large head took wrists put at the person's shares into it, which keeping out of it could not
        /// undo (2026-12-15). Pure.
        /// </summary>
        public static float BelowFace(float up)
        {
            float share = Mathf.Clamp01((FaceFullShare - up) / (FaceFullShare - FaceFromShare));
            return share * share * (3f - (2f * share));
        }
    }
}
