using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Puts a hand near the body where the person's is, for the avatar's build (avatar detailed design 7.10).
    /// Pointing the bones alone (7.1) puts the hand of an avatar with shorter arms and a longer torso than the
    /// person's elsewhere: folded arms sat at the belly instead of the chest (the user's recording,
    /// 2026-12-08). Here the person's wrist is found from the tracked directions and a person's build, as
    /// shares of the shoulder width across, of the shoulders-to-hips length up and down, and of the chest's
    /// depth front to back, from the middle of the shoulders in the torso's frame; the same shares of the
    /// avatar's body give where its wrist goes, and the upper arm and forearm bend to reach it (two-bone IK),
    /// the elbow on the side the tracked elbow is. Only near the torso: from <see cref="StartMeters"/> away
    /// from it the hand comes in to all of it at <see cref="FullMeters"/>; farther, the arm points as tracked,
    /// as before. Only with the elbow bent, too (<see cref="Bent"/>): a hand that rests against the body, as
    /// in folded arms or on the hips, bends it, while an arm hanging relaxed is straight and stays straight,
    /// where its hand would otherwise be pulled up to the person's share on an avatar with longer arms. Pure: only the caller's buffer is written, and nothing is allocated (CLAUDE.md 23).
    /// </summary>
    /// <remarks>
    /// The person's build is a typical one, as shares of the distance between the shoulder joints, close to
    /// the user's on the recording (upper arm 0.63-0.69, forearm 0.63-0.70): the hips were out of the camera
    /// on the whole recording, so their height is a typical share, and the limbs' measured lengths spread by
    /// about a fifth with the tracked depth. The scale drops out, as only shares are mapped.
    /// </remarks>
    public static class ArmPlacement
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
        private const float ForearmShare = 0.68f;

        // From the shoulders down to the hip joints: MediaPipe's own guess of the user's hips, out of the
        // image, was 1.41 on the recording.
        private const float TorsoShare = 1.4f;

        // Half the chest's depth.
        private const float ChestDepthShare = 0.33f;

        // Half the width counted as the torso's for the distance to it, out to the upper arms beside it:
        // folded hands hold the other arm, out past the chest's sides.
        private const float TorsoWidthShare = 0.6f;

        // The torso's top, above the shoulder line, for the distance to it.
        private const float TorsoTopShare = 0.15f;

        // Room in front of the chest, for the distance to the torso, for forearms folded on it: on the user's
        // recording the folded wrists were 0.64-1.0 of the shoulder width in front of the shoulder line.
        private const float FoldedShare = 0.3f;

        // How much further back, as a share of the shoulder width, a folded wrist must be than the other's
        // before its forearm goes behind the other, once one is in front, while the arms are folding.
        private const float FrontMarginShare = 0.1f;

        /// <summary>
        /// How far folded the arms must be for the forearm in front to stay until they unfold
        /// (<see cref="FrontArm"/>). Arms are not crossed the other way round without unfolding them, but the
        /// camera's depth put the other wrist 0.2-0.4 shoulder widths ahead for seconds in folds the user held
        /// (2026-12-24), and the forearms changed places in the middle of three folds of about 80 s.
        /// </summary>
        public const float FrontHeldFolded = 0.95f;

        // The gap between folded forearms, and between the one behind and the chest, in meters on the avatar.
        private const float FoldedGapMeters = 0.005f;

        // A person's palm, from the wrist to the middle finger's base: 0.29 of the shoulder width on the
        // recording of 2026-12-13 (0.092 m over 0.32 m).
        private const float PalmShare = 0.29f;

        // How many palms apart a person's wrists are for the hands to be placed apart by the avatar's palms
        // rather than its build, fully within the first and not from the second: in a two-handed heart the
        // user's wrists were 2.0-2.8 palms apart.
        private const float TogetherPalms = 3f;
        private const float ApartPalms = 6f;

        // Where a wrist seen begins and ends being put at the place seen, as shares of the nose's height over
        // the shoulders: a two-handed heart's wrists were at -0.35 to 0.1 of it on the recordings.
        private const float FaceFromShare = 0.5f;
        private const float FaceFullShare = 1f;

        // The distance between a person's shoulder joints, in meters, to read the distances above in meters.
        private const float ShoulderMeters = 0.33f;

        /// <summary>
        /// Writes <paramref name="pose"/> into <paramref name="into"/> with each arm's hand placed as far as its
        /// weight, from 0 (as tracked) to 1; <paramref name="into"/> may be <paramref name="pose"/>. Without a
        /// shape that has the hips and both upper arms, the pose is copied as it is.
        /// </summary>
        /// <param name="leftWeight">How much of the left arm is tracked: its presence, the arm's times the forearm's.</param>
        public static void Apply(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into)
        {
            Place(shape, pose, leftWeight, rightWeight, into);
        }

        /// <summary>
        /// How much each arm of <paramref name="pose"/> is folded or on the hips (<see cref="ArmContact"/>),
        /// each as far as its weight; none without a shape that has the hips and both upper arms. It reads
        /// where the arms point, not their twist, so the hands' turn does not change it. Pure.
        /// </summary>
        public static ArmContacts Contacts(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, int previousFront = 0, bool frontHeld = false)
        {
            return Measure(shape, pose, previousFront, frontHeld) is Measured measured ? measured.Contacts(leftWeight, rightWeight) : default;
        }

        /// <summary>
        /// Which folded forearm is in front, 1 left, -1 right, 0 for arms not <paramref name="folded"/>, from
        /// how far the left wrist is <paramref name="ahead"/> of the right (shares of the shoulder width) and
        /// the last choice: while the arms are folding, the one further forward, kept until the other is
        /// clearly ahead; once they have been folded fully (<paramref name="held"/>), the last until they
        /// unfold. Pure.
        /// </summary>
        public static int FrontArm(float folded, float ahead, int previousFront, bool held)
        {
            if (folded <= 0f)
            {
                return 0;
            }

            if (previousFront != 0 && (held || ahead * previousFront > -FrontMarginShare))
            {
                return previousFront;
            }

            return ahead >= 0f ? 1 : -1;
        }

        /// <summary>Whether the <paramref name="front"/> arm chosen at <paramref name="folded"/> stays until the arms unfold. Pure.</summary>
        public static bool FrontStays(float folded, int front, int previousFront, bool held)
        {
            return front != 0 && ((held && front == previousFront) || folded >= FrontHeldFolded);
        }

        /// <summary>
        /// <see cref="Apply"/>, with folded arms and hands on the hips placed as those poses put them
        /// (<see cref="ArmContact"/>): a folded wrist reaches past the middle toward the other elbow, and a
        /// hand on the hips goes to the side of the avatar's hips with the elbow out. Returns how much each arm
        /// is folded or on the hips (<see cref="Contacts"/>).
        /// </summary>
        public static ArmContacts Place(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into, int previousFront = 0, Vector2? seenGap = null, bool frontHeld = false)
        {
            return Place(shape, pose, leftWeight, rightWeight, into, default, default, previousFront, seenGap, frontHeld);
        }

        /// <summary>
        /// <see cref="Place"/>, with each wrist seen in the camera's image put at the same place across and up
        /// on the avatar's body as on the person's (<see cref="ImageWrist"/>), its depth as placed; not for
        /// folded arms or hands on the hips, which are put where those poses put them.
        /// </summary>
        public static ArmContacts Place(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into, ImageWrist leftImage, ImageWrist rightImage, int previousFront, Vector2? seenGap = null, bool frontHeld = false)
        {
            // The tracked hands' turn, before placing moves them with the forearms (pose may be into).
            Quaternion leftHand = pose[UpperBodyBone.LeftHand];
            Quaternion rightHand = pose[UpperBodyBone.RightHand];
            into.CopyFrom(pose);
            if (!(Measure(shape, pose, previousFront, frontHeld) is Measured m))
            {
                return default;
            }

            Aim? left = AimArm(shape, m.Build, ArmSide.Left, m.Torso, leftWeight, m.Folded, m.Front > 0, m.LeftHips, m.LeftArm, pose);
            Aim? right = AimArm(shape, m.Build, ArmSide.Right, m.Torso, rightWeight, m.Folded, m.Front < 0, m.RightHips, m.RightArm, pose);
            ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, left, into, into);
            ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, right, into, into);

            // Where the camera saw the wrists, across and up, on the avatar's body.
            ReachImage(shape, m, ArmSide.Left, leftImage, leftWeight * (1f - Mathf.Max(m.Folded, m.LeftHips)), into);
            ReachImage(shape, m, ArmSide.Right, rightImage, rightWeight * (1f - Mathf.Max(m.Folded, m.RightHips)), into);

            // Hands together, anywhere around the body: as many of the avatar's palms apart as the person's,
            // turned as tracked. Placed by the arms' directions or the build, the avatar's narrower shoulders
            // and larger hands overlapped them, and placing turned the hands with the forearms.
            float together = Together(m.LeftArm.Wrist, m.RightArm.Wrist)
                * (1f - Mathf.Max(m.Folded, Mathf.Max(m.LeftHips, m.RightHips)))
                * Mathf.Clamp01(Mathf.Min(leftWeight, rightWeight));
            if (together > 0f && m.Build.Palm > 0f && shape.Has(ArmSide.Left.HandBone) && shape.Has(ArmSide.Right.HandBone))
            {
                Vector3 leftAt = WristAt(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, into);
                Vector3 rightAt = WristAt(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, into);
                (leftAt, rightAt) = HandsApart(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Palm, 1f);
                if (seenGap is Vector2 gap)
                {
                    (leftAt, rightAt) = SeenApart(leftAt, rightAt, m.Torso, gap, m.Build.Palm);
                }

                float forward = HandsForward(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Forearm);
                leftAt.z += forward;
                rightAt.z += forward;
                Vector3 leftHint = ElbowToward(m.LeftShoulder, m.Middle + (m.Torso * leftAt), m.Torso * m.LeftArm.Lower, ForearmOf(shape, ArmSide.Left), into[UpperBodyBone.LeftUpperArm] * PoseRetargeting.RestDirection(true));
                Vector3 rightHint = ElbowToward(m.RightShoulder, m.Middle + (m.Torso * rightAt), m.Torso * m.RightArm.Lower, ForearmOf(shape, ArmSide.Right), into[UpperBodyBone.RightUpperArm] * PoseRetargeting.RestDirection(false));
                ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, new Aim(leftAt, leftHint, together), into, into);
                ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, new Aim(rightAt, rightHint, together), into, into);
                into[UpperBodyBone.LeftHand] = Quaternion.Slerp(into[UpperBodyBone.LeftHand], leftHand, together);
                into[UpperBodyBone.RightHand] = Quaternion.Slerp(into[UpperBodyBone.RightHand], rightHand, together);
            }

            return m.Contacts(leftWeight, rightWeight);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> <paramref name="pose"/> (which may be it) with each arm reaching
        /// so its wrist moves by <paramref name="leftBy"/> and <paramref name="rightBy"/> (meters, the root's
        /// space), the elbow bent the way it is; the hands keep their turn. Arms the model lacks stay. Pure but
        /// for <paramref name="into"/>.
        /// </summary>
        public static void WristsMoved(AvatarBodyShape shape, BodyTarget pose, Vector3 leftBy, Vector3 rightBy, BodyTarget into)
        {
            into.CopyFrom(pose);
            if (shape == null || !shape.Has(AvatarBone.Hips))
            {
                return;
            }

            var top = new PoseChain(shape.Rest(AvatarBone.Hips));
            top = top.Then(shape, AvatarBone.Spine, pose[UpperBodyBone.Spine]);
            top = top.Then(shape, AvatarBone.Chest, pose[UpperBodyBone.Chest]);
            top = top.Then(shape, AvatarBone.UpperChest, pose[UpperBodyBone.UpperChest]);
            MoveWrist(shape, top, ArmSide.Left, leftBy, into);
            MoveWrist(shape, top, ArmSide.Right, rightBy, into);
        }

        private static void MoveWrist(AvatarBodyShape shape, PoseChain top, ArmSide side, Vector3 by, BodyTarget into)
        {
            if (by.sqrMagnitude < 1e-12f || !shape.Has(side.UpperArmBone) || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return;
            }

            Vector3 shoulder = Shoulder(shape, top, side, into);
            Vector3 upperRest = shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone);
            Vector3 lowerRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);
            Vector3 upperNow = into[side.UpperArm] * upperRest;
            Vector3 lowerNow = into[side.LowerArm] * lowerRest;
            Vector3 wrist = shoulder + upperNow + lowerNow;
            if (!(Reach(shoulder, wrist + by, upperRest.magnitude, lowerRest.magnitude, upperNow) is (Vector3 upper, Vector3 lower)))
            {
                return;
            }

            into[side.UpperArm] = Quaternion.FromToRotation(upperNow, upper) * into[side.UpperArm];
            into[side.LowerArm] = Quaternion.FromToRotation(lowerNow, lower) * into[side.LowerArm];
        }

        private static Measured? Measure(AvatarBodyShape shape, BodyTarget pose, int previousFront, bool frontHeld)
        {
            if (shape == null || !shape.Has(AvatarBone.Hips) || !shape.Has(AvatarBone.LeftUpperArm) || !shape.Has(AvatarBone.RightUpperArm))
            {
                return null;
            }

            Build build = Build.Of(shape);
            if (build.Width <= 0f || build.Torso <= 0f)
            {
                return null;
            }

            var top = new PoseChain(shape.Rest(AvatarBone.Hips));
            top = top.Then(shape, AvatarBone.Spine, pose[UpperBodyBone.Spine]);
            top = top.Then(shape, AvatarBone.Chest, pose[UpperBodyBone.Chest]);
            top = top.Then(shape, AvatarBone.UpperChest, pose[UpperBodyBone.UpperChest]);
            Vector3 left = Shoulder(shape, top, ArmSide.Left, pose);
            Vector3 right = Shoulder(shape, top, ArmSide.Right, pose);
            Quaternion torso = pose.TorsoTop;
            Seen leftArm = Seen.Of(ArmSide.Left, pose, torso);
            Seen rightArm = Seen.Of(ArmSide.Right, pose, torso);
            float folded = Mathf.Min(
                ArmContact.Folding(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist),
                ArmContact.Folding(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist));
            float leftHips = build.HasHips ? ArmContact.OnHips(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist) : 0f;
            float rightHips = build.HasHips ? ArmContact.OnHips(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist) : 0f;
            float ahead = leftArm.Wrist.z - rightArm.Wrist.z;
            int front = FrontArm(folded, ahead, previousFront, frontHeld);
            bool held = FrontStays(folded, front, previousFront, frontHeld);
            return new Measured(build, left, right, torso, leftArm, rightArm, folded, front, held, leftHips, rightHips);
        }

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
            Vector3 apart = Vector3.Lerp(right - left, (personRight - personLeft) * (palm / PalmShare), together);
            return (middle - (apart * 0.5f), middle + (apart * 0.5f));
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
            Vector2 seen = gap * (palm / PalmShare);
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
            float target = person / ForearmShare * forearm;
            return Mathf.Max(0f, target - ((left.z + right.z) * 0.5f));
        }

        /// <summary>
        /// Which way the elbow goes (a hint for <see cref="Reach"/>) for a wrist at <paramref name="target"/>
        /// whose forearm, <paramref name="lower"/> long, points as close to <paramref name="forearm"/> (the
        /// tracked one) as the arm allows: toward where the elbow would be with the forearm exactly so. The
        /// wrist's place fixes the elbow only to a circle about the line from the shoulder, and following the
        /// placed upper arm there left the forearms 10–20° off the person's as seen from the front in hearts
        /// held beside the body or the face, where they were 6–7° off in front of the chest, so the wrists
        /// bent unlike the person's (the user's report and recording "134128", 2026-12-16).
        /// <paramref name="fallback"/> is used when the forearm says nothing (pointing along the reach). Pure.
        /// </summary>
        public static Vector3 ElbowToward(Vector3 shoulder, Vector3 target, Vector3 forearm, float lower, Vector3 fallback)
        {
            if (forearm.sqrMagnitude < 1e-10f || lower <= 0f)
            {
                return fallback;
            }

            Vector3 hint = target - (forearm.normalized * lower) - shoulder;
            Vector3 along = target - shoulder;
            return along.sqrMagnitude < 1e-10f || Vector3.Cross(hint, along).sqrMagnitude < 1e-6f * hint.sqrMagnitude * along.sqrMagnitude ? fallback : hint;
        }

        private static float ForearmOf(AvatarBodyShape shape, ArmSide side)
        {
            return (shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone)).magnitude;
        }

        /// <summary>
        /// The upper arm's and forearm's directions that reach from <paramref name="shoulder"/> to
        /// <paramref name="target"/> with an upper arm <paramref name="upper"/> and forearm
        /// <paramref name="lower"/> long, the elbow bent toward <paramref name="hint"/>; a target out of
        /// reach is reached for straight, or with the arm folded as far as it goes. Null when the target is at
        /// the shoulder or the hint points at it. Pure.
        /// </summary>
        public static (Vector3 Upper, Vector3 Lower)? Reach(Vector3 shoulder, Vector3 target, float upper, float lower, Vector3 hint)
        {
            Vector3 toTarget = target - shoulder;
            float distance = toTarget.magnitude;
            if (distance < 1e-5f || upper <= 0f || lower <= 0f)
            {
                return null;
            }

            Vector3 along = toTarget / distance;
            Vector3 side = hint - (along * Vector3.Dot(hint, along));
            if (side.sqrMagnitude < 1e-8f)
            {
                return null;
            }

            side.Normalize();
            distance = Mathf.Clamp(distance, Mathf.Abs(upper - lower) + 1e-4f, upper + lower - 1e-4f);

            // The law of cosines gives the shoulder's angle between the target and the upper arm.
            float cosine = Mathf.Clamp(((upper * upper) + (distance * distance) - (lower * lower)) / (2f * upper * distance), -1f, 1f);
            float sine = Mathf.Sqrt(1f - (cosine * cosine));
            Vector3 upperDirection = (along * cosine) + (side * sine);
            Vector3 elbow = upperDirection * upper;
            return (upperDirection, ((along * distance) - elbow).normalized);
        }

        /// <summary>
        /// How far in front of the avatar's chest's middle a person's wrist <paramref name="z"/> in front of
        /// theirs goes: within the chest, the same share of its depth, so a hand on it is on the avatar's; in
        /// the room for folded forearms in front of it (<see cref="FoldedShare"/>), out to the forearm's
        /// thickness from its surface, so forearms folded on the person's chest lie on the avatar's; farther,
        /// the same distance from there for the avatar's build.
        /// </summary>
        private static float Depth(float z, Build build, float forearmRadius)
        {
            float inside = Mathf.Abs(z);
            if (inside <= ChestDepthShare)
            {
                return z * build.ChestDepth / ChestDepthShare;
            }

            if (z < 0f)
            {
                return -(build.ChestDepth + ((inside - ChestDepthShare) * build.Width));
            }

            return inside <= ChestDepthShare + FoldedShare
                ? build.ChestDepth + (forearmRadius * (inside - ChestDepthShare) / FoldedShare)
                : build.ChestDepth + forearmRadius + ((inside - ChestDepthShare - FoldedShare) * build.Width);
        }

        private static Vector3 Shoulder(AvatarBodyShape shape, PoseChain top, ArmSide side, BodyTarget pose)
        {
            return top.Then(shape, side.ShoulderBone, pose[side.Shoulder]).Then(shape, side.UpperArmBone, pose[side.UpperArm]).At;
        }

        // Where an arm's wrist goes (meters, in the torso's frame from the shoulders' middle), the elbow's
        // hint, and how far the arm is placed; null when it is not.
        private static Aim? AimArm(AvatarBodyShape shape, Build build, ArmSide side, Quaternion torso, float weight, float folded, bool inFront, float hips, Seen seen, BodyTarget pose)
        {
            if (weight <= 0f || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return null;
            }

            Vector3 rest = PoseRetargeting.RestDirection(side.IsLeft);
            Vector3 tracked = pose[side.UpperArm] * rest;
            Vector3 wrist = seen.Wrist;
            float contact = Mathf.Max(folded, hips);
            float share = Mathf.Clamp01(weight) * Mathf.Max(Nearness(wrist) * Bent(seen.Upper, seen.Lower), contact);
            if (share <= 0f)
            {
                return null;
            }

            // Folded, the wrist reaches past the middle toward the other elbow.
            float crossed = side.IsLeft ? Mathf.Max(wrist.x, ArmContact.CrossShare) : Mathf.Min(wrist.x, -ArmContact.CrossShare);
            wrist.x = Mathf.Lerp(wrist.x, crossed, folded);
            float forearmRadius = shape.Arm(side.IsLeft).LowerRadius;
            var mapped = new Vector3(wrist.x * build.Width, wrist.y * build.Torso / TorsoShare, build.ChestZ + Depth(wrist.z, build, forearmRadius));
            Vector3 hint = tracked;
            if (folded > 0f)
            {
                // Folded, the forearm lies across in front of the chest's most forward part, the one in front
                // three forearms' thickness further, and the elbow forward of the side, so the forearm is clear of
                // the chest and the other forearm without being turned (7.6), which drew the wrist back
                // across to its own side.
                float across = build.ChestFront + forearmRadius + FoldedGapMeters + (inFront ? (3f * forearmRadius) + FoldedGapMeters : 0f);
                mapped.z = Mathf.Lerp(mapped.z, Mathf.Max(mapped.z, across), folded);
                Vector3 forward = torso * new Vector3(side.IsLeft ? -0.5f : 0.5f, -0.5f, 0.7f).normalized;
                hint = Vector3.Slerp(tracked, forward, folded);
            }

            if (hips > 0f)
            {
                // On the hips, the wrist at the side of the hips' top band, out by the wrist's thickness, and
                // the elbow out to the side and a little back.
                float sideX = (side.IsLeft ? -1f : 1f) * (build.HipsHalfWidth + forearmRadius);
                mapped.x = Mathf.Lerp(mapped.x, build.HipsX + sideX, hips);
                mapped.z = Mathf.Lerp(mapped.z, build.HipsZ, hips);
                Vector3 outward = torso * new Vector3(side.IsLeft ? -1f : 1f, 0f, -0.4f).normalized;
                hint = Vector3.Slerp(tracked, outward, hips);
            }

            return new Aim(mapped, hint, share);
        }

        private static void ReachImage(AvatarBodyShape shape, Measured m, ArmSide side, ImageWrist image, float weight, BodyTarget into)
        {
            // A straight arm, hanging or reaching, stays as it points (as in Place): put at the person's
            // shares, the longer arms of an avatar would be bent up into its body.
            Seen seen = side.IsLeft ? m.LeftArm : m.RightArm;
            float share = Mathf.Clamp01(weight) * image.Weight * BelowFace(image.Up) * Bent(seen.Upper, seen.Lower);
            if (share <= 0f || m.Build.Nose <= 0f || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return;
            }

            Vector3 shoulder = side.IsLeft ? m.LeftShoulder : m.RightShoulder;
            Vector3 at = WristAt(shape, side, shoulder, m.Middle, m.Torso, into);
            Vector3 target = ImageTarget(image, side.IsLeft, m.Build.Width, m.Build.Nose, m.Build.Torso, at.z);
            Vector3 hint = into[side.UpperArm] * PoseRetargeting.RestDirection(side.IsLeft);
            ReachArm(shape, side, shoulder, m.Middle, m.Torso, new Aim(target, hint, share), into, into);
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

        /// <summary>
        /// Where a wrist seen at <paramref name="image"/> goes on the avatar (meters, in the torso's frame from
        /// the shoulders' middle, +X the avatar's right): across by its shoulder width
        /// (<paramref name="width"/>), up by its nose's height over the shoulders (<paramref name="nose"/>),
        /// down as a person's torso is to its shoulder width, for the avatar's torso
        /// (<paramref name="torso"/>), at depth <paramref name="z"/>. Pure.
        /// </summary>
        public static Vector3 ImageTarget(ImageWrist image, bool left, float width, float nose, float torso, float z)
        {
            float x = (left ? -1f : 1f) * image.Across * width;
            float y = image.Up >= 0f ? image.Up * nose : image.Up * torso / TorsoShare;
            return new Vector3(x, y, z);
        }

        // Where the avatar's wrist is in pose (meters, in the torso's frame from the shoulders' middle).
        private static Vector3 WristAt(AvatarBodyShape shape, ArmSide side, Vector3 shoulder, Vector3 middle, Quaternion torso, BodyTarget pose)
        {
            Vector3 upperRest = shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone);
            Vector3 lowerRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);
            Vector3 wrist = shoulder + (pose[side.UpperArm] * upperRest) + (pose[side.LowerArm] * lowerRest);
            return Quaternion.Inverse(torso) * (wrist - middle);
        }

        private static void ReachArm(AvatarBodyShape shape, ArmSide side, Vector3 shoulder, Vector3 middle, Quaternion torso, Aim? aim, BodyTarget pose, BodyTarget into)
        {
            if (!(aim is Aim a))
            {
                return;
            }

            float share = a.Share;
            Vector3 upperRest = shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone);
            Vector3 lowerRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);
            if (!(Reach(shoulder, middle + (torso * a.Mapped), upperRest.magnitude, lowerRest.magnitude, a.Hint) is (Vector3 upper, Vector3 lower) reached))
            {
                return;
            }

            Vector3 upperNow = pose[side.UpperArm] * upperRest.normalized;
            Vector3 lowerNow = pose[side.LowerArm] * lowerRest.normalized;
            Quaternion upperTurn = Quaternion.FromToRotation(upperNow, Vector3.Slerp(upperNow, reached.Upper, share));
            Quaternion lowerTurn = Quaternion.FromToRotation(lowerNow, Vector3.Slerp(lowerNow, reached.Lower, share));
            into[side.UpperArm] = upperTurn * pose[side.UpperArm];
            into[side.LowerArm] = lowerTurn * pose[side.LowerArm];
            into[side.Hand] = lowerTurn * pose[side.Hand];
        }

        /// <summary>Where one arm is placed, before it is reached for.</summary>
        private readonly struct Aim
        {
            public Aim(Vector3 mapped, Vector3 hint, float share)
            {
                Mapped = mapped;
                Hint = hint;
                Share = share;
            }

            public Vector3 Mapped { get; }

            public Vector3 Hint { get; }

            public float Share { get; }
        }

        /// <summary>The body and arms as <see cref="Measure"/> read them, before any arm is placed.</summary>
        private readonly struct Measured
        {
            public Measured(Build build, Vector3 leftShoulder, Vector3 rightShoulder, Quaternion torso, Seen leftArm, Seen rightArm, float folded, int front, bool frontHeld, float leftHips, float rightHips)
            {
                Build = build;
                LeftShoulder = leftShoulder;
                RightShoulder = rightShoulder;
                Middle = (leftShoulder + rightShoulder) * 0.5f;
                Torso = torso;
                LeftArm = leftArm;
                RightArm = rightArm;
                Folded = folded;
                Front = front;
                FrontHeld = frontHeld;
                LeftHips = leftHips;
                RightHips = rightHips;
            }

            public Build Build { get; }

            public Vector3 LeftShoulder { get; }

            public Vector3 RightShoulder { get; }

            public Vector3 Middle { get; }

            public Quaternion Torso { get; }

            public Seen LeftArm { get; }

            public Seen RightArm { get; }

            public float Folded { get; }

            public int Front { get; }

            public bool FrontHeld { get; }

            public float LeftHips { get; }

            public float RightHips { get; }

            public ArmContacts Contacts(float leftWeight, float rightWeight)
            {
                float left = Mathf.Clamp01(leftWeight);
                float right = Mathf.Clamp01(rightWeight);
                return new ArmContacts(Folded * left, Folded * right, LeftHips * left, RightHips * right, Front, FrontHeld);
            }
        }

        /// <summary>One tracked arm in the torso's frame: its upper arm, forearm, and the person's wrist.</summary>
        private readonly struct Seen
        {
            private Seen(Vector3 upper, Vector3 lower, Vector3 wrist)
            {
                Upper = upper;
                Lower = lower;
                Wrist = wrist;
            }

            public Vector3 Upper { get; }

            public Vector3 Lower { get; }

            public Vector3 Wrist { get; }

            public static Seen Of(ArmSide side, BodyTarget pose, Quaternion torso)
            {
                Vector3 rest = PoseRetargeting.RestDirection(side.IsLeft);
                Quaternion fromTorso = Quaternion.Inverse(torso);
                Vector3 upper = fromTorso * (pose[side.UpperArm] * rest);
                Vector3 lower = fromTorso * (pose[side.LowerArm] * rest);
                return new Seen(upper, lower, PersonWrist(side.IsLeft, upper, lower));
            }
        }

        /// <summary>The avatar's body as the placement maps onto it, from the reference pose.</summary>
        private readonly struct Build
        {
            private Build(float width, float torso, float chestDepth, float chestZ, float chestFront, bool hasHips, float hipsX, float hipsZ, float hipsHalfWidth, float palm, float forearm, float nose)
            {
                Palm = palm;
                Forearm = forearm;
                Nose = nose;
                Width = width;
                Torso = torso;
                ChestDepth = chestDepth;
                ChestZ = chestZ;
                ChestFront = chestFront;
                HasHips = hasHips;
                HipsX = hipsX;
                HipsZ = hipsZ;
                HipsHalfWidth = hipsHalfWidth;
            }

            /// <summary>The distance between the upper arms' bones.</summary>
            public float Width { get; }

            /// <summary>From the middle of the upper arms' bones down to the thighs' (the hips' without them).</summary>
            public float Torso { get; }

            /// <summary>Half the chest's depth.</summary>
            public float ChestDepth { get; }

            /// <summary>How far the chest's middle is in front of the shoulders'.</summary>
            public float ChestZ { get; }

            /// <summary>How far the most forward part of the chest is in front of the shoulders.</summary>
            public float ChestFront { get; }

            /// <summary>Whether the hips' top band was measured, for hands on the hips.</summary>
            public bool HasHips { get; }

            /// <summary>The middle of the hips' top band across, from the shoulders' middle.</summary>
            public float HipsX { get; }

            /// <summary>The middle of the hips' top band front to back, from the shoulders' middle.</summary>
            public float HipsZ { get; }

            /// <summary>Half the width of the hips' top band.</summary>
            public float HipsHalfWidth { get; }

            /// <summary>The palm, from the wrist to the middle finger's base, averaged over the hands; 0 without them.</summary>
            public float Palm { get; }

            /// <summary>The left forearm's length, from the elbow to the wrist; 0 without them.</summary>
            public float Forearm { get; }

            /// <summary>How far the nose is above the middle of the upper arms' bones; 0 when not known.</summary>
            public float Nose { get; }

            public static Build Of(AvatarBodyShape shape)
            {
                Vector3 left = shape.Rest(AvatarBone.LeftUpperArm);
                Vector3 right = shape.Rest(AvatarBone.RightUpperArm);
                Vector3 middle = (left + right) * 0.5f;
                float width = Vector3.Distance(left, right);
                float hips = shape.Has(AvatarBone.LeftUpperLeg) && shape.Has(AvatarBone.RightUpperLeg)
                    ? (shape.Rest(AvatarBone.LeftUpperLeg).y + shape.Rest(AvatarBone.RightUpperLeg).y) * 0.5f
                    : shape.Rest(AvatarBone.Hips).y;
                float depth = width * ChestDepthShare;
                float chestZ = 0f;
                for (int i = AvatarBodyShape.TorsoBones.Count - 1; i >= 1; i--)
                {
                    // The upper chest, else the chest: the part the arms fold in front of.
                    AvatarBone bone = AvatarBodyShape.TorsoBones[i];
                    if (shape.Has(bone) && shape.Torso(i) is PartShape part)
                    {
                        depth = part.Radii.z;
                        chestZ = shape.Rest(bone).z + part.Center.z - middle.z;
                        break;
                    }
                }

                // The top band of the hips: the waist and hips the hands rest on.
                bool hasHips = shape.Hips(0) is PartShape;
                Vector3 band = hasHips ? shape.Rest(AvatarBone.Hips) + shape.Hips(0).Value.Center - middle : Vector3.zero;
                float halfWidth = hasHips ? shape.Hips(0).Value.Radii.x : 0f;
                // The chest's front, over the torso's parts above the spine: a bust can reach further than the
                // upper chest the depth is taken from.
                float front = chestZ + depth;
                for (int i = 1; i < AvatarBodyShape.TorsoBones.Count; i++)
                {
                    AvatarBone bone = AvatarBodyShape.TorsoBones[i];
                    if (shape.Has(bone) && shape.Torso(i) is PartShape part)
                    {
                        front = Mathf.Max(front, shape.Rest(bone).z + part.Center.z + part.Radii.z - middle.z);
                    }
                }

                return new Build(width, middle.y - hips, depth, chestZ, front, hasHips, band.x, band.z, halfWidth, PalmOf(shape), shape.Has(AvatarBone.LeftLowerArm) && shape.Has(AvatarBone.LeftHand) ? Vector3.Distance(shape.Rest(AvatarBone.LeftLowerArm), shape.Rest(AvatarBone.LeftHand)) : 0f, NoseOf(shape) - middle.y);
            }

            // The nose's height: a third of the way from the eyes down to the head's bone, as on the user's model
            // (eyes 1.33 m, head bone 1.25 m, nose about 1.30 m); without eyes, a bit over half the head's
            // part down from its middle.
            private static float NoseOf(AvatarBodyShape shape)
            {
                if (shape.Has(AvatarBone.LeftEye) && shape.Has(AvatarBone.RightEye) && shape.Has(AvatarBone.Head))
                {
                    float eyes = (shape.Rest(AvatarBone.LeftEye).y + shape.Rest(AvatarBone.RightEye).y) * 0.5f;
                    return eyes - ((eyes - shape.Rest(AvatarBone.Head).y) / 3f);
                }

                return shape.Has(AvatarBone.Head)
                    ? shape.Rest(AvatarBone.Head).y + shape.Head.Center.y - (shape.Head.Radii.y * 0.6f)
                    : 0f;
            }

            private static float PalmOf(AvatarBodyShape shape)
            {
                return HandRetargeting.Palm(shape);
            }
        }
    }
}
