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
        /// (<see cref="Front"/>). Arms are not crossed the other way round without unfolding them, but the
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

        // How many of the avatar's palms apart the parts nearest the nose of two hands by the face are kept,
        // at least, while a hand's fingers are not tracked (PartsNotNearer): a person's palms side by side are
        // a palm apart, but the avatar's hands follow the forearms, which point in, and at one palm the hands
        // still ran into the other forearm on an avatar whose hands are small for its face (the synthetic
        // heart before the mouth, 2026-12-26).
        private const float UntrackedApartPalms = 1.5f;

        // Where a wrist seen begins and ends being put at the place seen, as shares of the nose's height over
        // the shoulders: a two-handed heart's wrists were at -0.35 to 0.1 of it on the recordings.
        private const float FaceFromShare = 0.5f;
        private const float FaceFullShare = 1f;

        // The distance between a person's shoulder joints, in meters, to read the distances above in meters.
        private const float ShoulderMeters = 0.33f;

        /// <summary>
        /// How near the nose, in the person's face widths (<see cref="NearFace"/>), a hand's part nearest it is
        /// put by the face fully, and from where not at all: a palm on a cheek is 0.5-0.7 of them from the nose,
        /// one beside the face holding a sign up about 1.
        /// </summary>
        public const float FaceNearShare = 1.2f;
        public const float FaceFarShare = 2f;

        /// <summary>
        /// How far below the nose, in face widths, a hand's part nearest it is put by the face fully, and from
        /// where not at all: the chin is about 0.5 below it and the shoulders 0.7-1.0, where the body places the
        /// hand. Down to 1.0, hands at the neck went by the face, which put those of avatars with large heads on
        /// the chest (the user's recordings, 2026-12-25).
        /// </summary>
        public const float FaceLowShare = 0.5f;
        public const float FaceBelowShare = 0.8f;

        // How far in front of the ears, in face widths, a hand's part is put in front of the face fully, from
        // none at the ears: behind them it is behind the head, as hands held behind it, and is left to the arms.
        private const float FaceFrontShare = 0.3f;

        /// <summary>
        /// How far in front of the ears, in face widths, a hand's part seen within the face's outline is on
        /// the face fully, and from where not at all. The camera reads depth poorly: hands on the mouth were
        /// 1.1-1.9 face widths in front of the ears on the user's recordings, 2.1 at most, where the face is
        /// 0.75 in front of them, and a hand reached out toward the camera in front of the face 2.2-2.5.
        /// </summary>
        public const float TouchNearShare = 2.2f;
        public const float TouchFarShare = 3f;

        // How far in from the head's outline, as 1 less the outline's squared share there (0 on it, 1 at the
        // middle), a hand's part is put on the face fully: easing from the outline keeps the depth from
        // jumping as the hand crosses it.
        private const float FaceRimShare = 0.3f;

        // Half a hand's thickness, as a share of the palm's length (wrist to the middle finger's base), kept
        // between the hand's part and the face it is in front of.
        private const float HandThicknessShare = 0.2f;

        // How deep in the head's part, as a share of its depth, a palm not seen in front of the face is for it
        // not to be put by the face at all.
        private const float InHeadShare = 0.3f;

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
        public static ArmContacts Contacts(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, FoldFront last = default)
        {
            return Contacts(shape, pose, leftWeight, rightWeight, default, last);
        }

        /// <summary>
        /// <see cref="Contacts(AvatarBodyShape, BodyTarget, float, float, FoldFront)"/>, with arms not folded
        /// as far as either hand is <paramref name="seen"/> by the face (<see cref="NearFaceShare"/>): hands
        /// held over the mouth, the forearms pointing in and the wrists below the shoulders, were read as
        /// folded, and folded arms are not put by the face (the user's recording "135925", 2026-12-25). Pure.
        /// </summary>
        public static ArmContacts Contacts(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, SeenWrists seen, FoldFront last)
        {
            return Measure(shape, pose, seen, last) is Measured measured ? measured.Contacts(leftWeight, rightWeight) : default;
        }

        /// <summary>
        /// Which forearm of arms <paramref name="folded"/> this far is in front, from how far the left wrist
        /// is <paramref name="ahead"/> of the right (shares of the shoulder width) and the <paramref name="last"/>
        /// choice: while the arms are folding, the one further forward, kept until the other is clearly ahead;
        /// once they have been folded fully (<see cref="FrontHeldFolded"/>), held until they unfold. None for
        /// arms not folded. Pure.
        /// </summary>
        public static FoldFront Front(float folded, float ahead, FoldFront last)
        {
            int arm = FrontArm(folded, ahead, last);
            return new FoldFront(arm, arm != 0 && ((last.Held && arm == last.Arm) || folded >= FrontHeldFolded));
        }

        private static int FrontArm(float folded, float ahead, FoldFront last)
        {
            if (folded <= 0f)
            {
                return 0;
            }

            if (last.Arm != 0 && (last.Held || ahead * last.Arm > -FrontMarginShare))
            {
                return last.Arm;
            }

            return ahead >= 0f ? 1 : -1;
        }

        /// <summary>
        /// <see cref="Apply"/>, with folded arms and hands on the hips placed as those poses put them
        /// (<see cref="ArmContact"/>): a folded wrist reaches past the middle toward the other elbow, and a
        /// hand on the hips goes to the side of the avatar's hips with the elbow out. Returns how much each arm
        /// is folded or on the hips (<see cref="Contacts"/>), the forearm in front chosen from the
        /// <paramref name="last"/> (<see cref="Front"/>).
        /// </summary>
        public static ArmContacts Place(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into, FoldFront last = default)
        {
            return Place(shape, pose, leftWeight, rightWeight, into, default, last);
        }

        /// <summary>
        /// <see cref="Place"/>, with each wrist <paramref name="seen"/> in the camera's image put at the same
        /// place across and up on the avatar's body as on the person's (<see cref="ImageWrist"/>), its depth as
        /// placed, and a palm by the face as far from the avatar's nose in its face's widths as the person's
        /// (<see cref="NearFace"/>, <see cref="FacePalm"/>); not for folded arms or hands on the hips, which are
        /// put where those poses put them. Hands together are as far apart across and up as the camera saw
        /// them, when it saw both.
        /// </summary>
        public static ArmContacts Place(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into, SeenWrists seen, FoldFront last)
        {
            return Place(shape, pose, leftWeight, rightWeight, into, seen, last, out _);
        }

        /// <summary>
        /// <see cref="Place(AvatarBodyShape, BodyTarget, float, float, BodyTarget, SeenWrists, FoldFront)"/>,
        /// giving where each hand's part nearest the nose was put by the face and how much
        /// (<paramref name="hold"/>), for <see cref="Hold"/>.
        /// </summary>
        public static ArmContacts Place(AvatarBodyShape shape, BodyTarget pose, float leftWeight, float rightWeight, BodyTarget into, SeenWrists seen, FoldFront last, out FaceHold hold)
        {
            hold = default;

            // Measured before anything is placed, the tracked hands' turn too (pose may be into).
            if (!(Measure(shape, pose, seen, last) is Measured m))
            {
                into.CopyFrom(pose);
                return default;
            }

            into.CopyFrom(pose);

            Aim? left = AimArm(shape, m.Build, ArmSide.Left, m.Torso, leftWeight, m.Folded, m.Front.Arm > 0, m.LeftHips, m.LeftArm, pose);
            Aim? right = AimArm(shape, m.Build, ArmSide.Right, m.Torso, rightWeight, m.Folded, m.Front.Arm < 0, m.RightHips, m.RightArm, pose);
            ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, left, into, into);
            ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, right, into, into);

            // Where the camera saw the wrists, across and up, on the avatar's body, or by its face.
            AvatarFace? face = seen.LeftFace.Weight > 0f || seen.RightFace.Weight > 0f ? AvatarFace.Of(shape, pose, seen.Head) : null;
            (float leftFace, Vector3 leftPart) = ReachImage(shape, m, ArmSide.Left, seen, face, leftWeight * (1f - Mathf.Max(m.Folded, m.LeftHips)), into);
            (float rightFace, Vector3 rightPart) = ReachImage(shape, m, ArmSide.Right, seen, face, rightWeight * (1f - Mathf.Max(m.Folded, m.RightHips)), into);
            hold = new FaceHold(leftPart, leftFace, rightPart, rightFace);

            // Hands together, anywhere around the body: as many of the avatar's palms apart as the person's,
            // turned as tracked. Placed by the arms' directions or the build, the avatar's narrower shoulders
            // and larger hands overlapped them, and placing turned the hands with the forearms. Both put by the
            // face, they are already apart as their parts nearest the nose and their palms are, but no nearer
            // than that (NotNearer); and none put by it is held forward off it.
            float together = m.HandsTogether * Mathf.Clamp01(Mathf.Min(leftWeight, rightWeight));
            if (together > 0f && m.Build.Palm > 0f && shape.Has(ArmSide.Left.HandBone) && shape.Has(ArmSide.Right.HandBone))
            {
                Vector3 leftAt = WristAt(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, into);
                Vector3 rightAt = WristAt(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, into);
                Vector3 leftPlaced = leftAt;
                Vector3 rightPlaced = rightAt;
                (leftAt, rightAt) = HandsApart(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Palm, 1f);
                if (seen.Gap is Vector2 gap)
                {
                    (leftAt, rightAt) = SeenApart(leftAt, rightAt, m.Torso, gap, m.Build.Palm);
                }

                float byFace = Mathf.Min(leftFace, rightFace);
                (Vector3 leftByFace, Vector3 rightByFace) = NotNearer(leftPlaced, rightPlaced, rightAt - leftAt);
                if (byFace > 0f && (!seen.LeftFace.HandSeen || !seen.RightFace.HandSeen))
                {
                    // The parts move with their wrists.
                    Vector3 parts = (Quaternion.Inverse(m.Torso) * (hold.Right - hold.Left)) + (rightByFace - rightPlaced) - (leftByFace - leftPlaced);
                    (leftByFace, rightByFace) = PartsNotNearer(leftByFace, rightByFace, parts, m.Build.Palm * UntrackedApartPalms);
                }

                leftAt = Vector3.Lerp(leftAt, leftByFace, byFace);
                rightAt = Vector3.Lerp(rightAt, rightByFace, byFace);
                float forward = HandsForward(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Forearm) * (1f - Mathf.Max(leftFace, rightFace));
                leftAt.z += forward;
                rightAt.z += forward;

                // Held by the face as far apart as they were moved, not back into each other; a hand held by
                // the face beside one that is not goes back by it (Hold).
                hold = new FaceHold(hold.Left + (m.Torso * (leftByFace - leftPlaced)), hold.LeftShare, hold.Right + (m.Torso * (rightByFace - rightPlaced)), hold.RightShare);
                Vector3 leftHint = ElbowToward(m.LeftShoulder, m.Middle + (m.Torso * leftAt), m.Torso * m.LeftArm.Lower, ForearmOf(shape, ArmSide.Left), into[UpperBodyBone.LeftUpperArm] * PoseRetargeting.RestDirection(true));
                Vector3 rightHint = ElbowToward(m.RightShoulder, m.Middle + (m.Torso * rightAt), m.Torso * m.RightArm.Lower, ForearmOf(shape, ArmSide.Right), into[UpperBodyBone.RightUpperArm] * PoseRetargeting.RestDirection(false));
                ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, new Aim(leftAt, leftHint, together), into, into);
                ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, new Aim(rightAt, rightHint, together), into, into);
                into[UpperBodyBone.LeftHand] = Quaternion.Slerp(into[UpperBodyBone.LeftHand], m.LeftHand, together);
                into[UpperBodyBone.RightHand] = Quaternion.Slerp(into[UpperBodyBone.RightHand], m.RightHand, together);
            }

            return m.Contacts(leftWeight, rightWeight);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> <paramref name="pose"/> (which may be it) with each hand moved,
        /// as far as it is held by the face (<paramref name="hold"/>, from <see cref="Place"/>), so its part
        /// nearest the nose is where <see cref="Place"/> put it: the hands, turned afterwards for their
        /// fingertips to meet (7.10) and back to their tracked turn, took that part a third of the face's
        /// width off it (the user's recording "135925", 2026-12-25). The arms reach as
        /// <see cref="WristsMoved"/> does. Pure but for <paramref name="into"/>.
        /// </summary>
        public static void Hold(AvatarBodyShape shape, BodyTarget pose, SeenWrists seen, FaceHold hold, BodyTarget into)
        {
            if (shape == null || (hold.LeftShare <= 0f && hold.RightShare <= 0f))
            {
                into.CopyFrom(pose);
                return;
            }

            float palm = Build.Of(shape).Palm;
            Vector3 leftBy = HoldBy(shape, pose, ArmSide.Left, seen.LeftFace.Reach * palm, hold.Left, hold.LeftShare);
            Vector3 rightBy = HoldBy(shape, pose, ArmSide.Right, seen.RightFace.Reach * palm, hold.Right, hold.RightShare);
            WristsMoved(shape, pose, leftBy, rightBy, into);
        }

        private static Vector3 HoldBy(AvatarBodyShape shape, BodyTarget pose, ArmSide side, Vector3 reach, Vector3 target, float share)
        {
            if (share <= 0f || !(HandRetargeting.WristAt(shape, pose, side) is Vector3 wrist))
            {
                return Vector3.zero;
            }

            Vector3 part = wrist + (pose[side.Hand] * PalmRest(shape, side)) + reach;
            return (target - part) * Mathf.Clamp01(share);
        }

        private static Vector3 PalmRest(AvatarBodyShape shape, ArmSide side)
        {
            AvatarBone finger = side.IsLeft ? AvatarBone.LeftMiddleProximal : AvatarBone.RightMiddleProximal;
            return shape.Has(finger) ? shape.Rest(finger) - shape.Rest(side.HandBone) : Vector3.zero;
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

        private static Measured? Measure(AvatarBodyShape shape, BodyTarget pose, SeenWrists seen, FoldFront last)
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
            float byFace = Mathf.Max(seen.LeftFace.Weight * NearFaceShare(seen.LeftFace.Offset), seen.RightFace.Weight * NearFaceShare(seen.RightFace.Offset));
            float folded = (1f - byFace) * Mathf.Min(
                ArmContact.Folding(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist),
                ArmContact.Folding(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist));
            float leftHips = build.HasHips ? ArmContact.OnHips(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist) : 0f;
            float rightHips = build.HasHips ? ArmContact.OnHips(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist) : 0f;
            float ahead = leftArm.Wrist.z - rightArm.Wrist.z;
            float together = Together(leftArm.Wrist, rightArm.Wrist) * (1f - Mathf.Max(folded, Mathf.Max(leftHips, rightHips)));
            var hands = new Hands(pose[UpperBodyBone.LeftHand], pose[UpperBodyBone.RightHand], together);
            return new Measured(build, left, right, torso, leftArm, rightArm, folded, Front(folded, ahead, last), leftHips, rightHips, hands);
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
        /// The wrists <paramref name="left"/> and <paramref name="right"/> put by the face moved apart about
        /// their middle where they are nearer each other than <paramref name="gap"/> (from the left wrist to
        /// the right one, as hands together are kept apart by the hands' size), toward it as far as they are
        /// nearer: each put by the face, hands together came nearer than the hands' size keeps them, and
        /// keeping the forearms from passing through each other moved a palm more than 3 cm on 3,622 of
        /// 51,040 frames with both hands by the face (3,171 after; the user's recordings, 2026-12-26). Pure.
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

        // Places an arm's wrist where the camera saw it on the body or by the face, and returns how much it
        // was put by the face and where its part nearest the nose was put there.
        private static (float Share, Vector3 Part) ReachImage(AvatarBodyShape shape, Measured m, ArmSide side, SeenWrists wrists, AvatarFace? face, float weight, BodyTarget into)
        {
            // A straight arm, hanging or reaching, stays as it points (as in Place): put at the person's
            // shares, the longer arms of an avatar would be bent up into its body. By the face, the hand
            // goes by the face whether the arm is bent or not.
            Seen seen = side.IsLeft ? m.LeftArm : m.RightArm;
            ImageWrist image = side.IsLeft ? wrists.Left : wrists.Right;
            NearFace near = side.IsLeft ? wrists.LeftFace : wrists.RightFace;
            float body = m.Build.Nose > 0f ? Mathf.Clamp01(weight) * image.Weight * BelowFace(image.Up) * Bent(seen.Upper, seen.Lower) : 0f;
            float byFace = face.HasValue ? Mathf.Clamp01(weight) * near.Weight * NearFaceShare(near.Offset) : 0f;
            if (Mathf.Max(body, byFace) <= 0f || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return (0f, Vector3.zero);
            }

            Vector3 shoulder = side.IsLeft ? m.LeftShoulder : m.RightShoulder;
            Vector3 at = WristAt(shape, side, shoulder, m.Middle, m.Torso, into);
            Vector3 target = body > 0f ? ImageTarget(image, side.IsLeft, m.Build.Width, m.Build.Nose, m.Build.Torso, at.z) : at;
            Vector3 byFaceTarget = at;
            Vector3 part = Vector3.zero;
            if (byFace > 0f)
            {
                float touching = Touching(near.Front, seen.Upper, seen.Lower);
                (Vector3 wrist, float kept, Vector3 partTarget) = FaceWrist(shape, m, side, near, face.Value, touching, at, into);
                byFaceTarget = wrist;
                part = partTarget;
                byFace *= kept;
            }

            // Near the face, its place by the face wins over the body's: the nearer part decides.
            float share = Mathf.Max(body, byFace);
            if (share <= 0f)
            {
                return (0f, Vector3.zero);
            }

            target = Vector3.Lerp(target, byFaceTarget, byFace / share);

            Vector3 hint = into[side.UpperArm] * PoseRetargeting.RestDirection(side.IsLeft);
            ReachArm(shape, side, shoulder, m.Middle, m.Torso, new Aim(target, hint, share), into, into);
            return (byFace, part);
        }

        // Where the wrist goes (meters, in the torso's frame from the shoulders' middle) for the hand's part
        // nearest the nose to be by the face (FacePalm), from the wrist now at at; that part is as far from
        // the palm's middle in the avatar's palms as the person's is in theirs. The hand turns with the
        // forearm as the arm reaches, and its palm with it, so the wrist is found again with the palm turned
        // as that reach turns it: the forearm turned 20-40 degrees, and the palm put that much off its place.
        // Hands together are turned back as tracked afterwards (Place), so theirs is turned so too.
        private static (Vector3 Wrist, float Share, Vector3 Part) FaceWrist(AvatarBodyShape shape, Measured m, ArmSide side, NearFace near, AvatarFace face, float touching, Vector3 at, BodyTarget pose)
        {
            Vector3 palmRest = PalmRest(shape, side);
            Quaternion tracked = side.IsLeft ? m.LeftHand : m.RightHand;
            Vector3 palm = Quaternion.Slerp(pose[side.Hand], tracked, m.HandsTogether) * palmRest;
            Vector3 reach = near.Reach * m.Build.Palm;
            Vector3 wrist = m.Middle + (m.Torso * at);
            float margin = HandThicknessShare * m.Build.Palm;
            (Vector3 partTarget, float share) = FacePalm(near, face, wrist + palm + reach, margin, touching);
            Vector3 palmTarget = partTarget - reach;
            Vector3 shoulder = side.IsLeft ? m.LeftShoulder : m.RightShoulder;
            Vector3 upperRest = shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone);
            Vector3 lowerRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);
            Vector3 hint = pose[side.UpperArm] * PoseRetargeting.RestDirection(side.IsLeft);
            if (Reach(shoulder, palmTarget - palm, upperRest.magnitude, lowerRest.magnitude, hint) is (Vector3 _, Vector3 lower))
            {
                Quaternion turned = Quaternion.FromToRotation(pose[side.LowerArm] * lowerRest.normalized, lower) * pose[side.Hand];
                palm = Quaternion.Slerp(turned, tracked, m.HandsTogether) * palmRest;
            }

            return (Quaternion.Inverse(m.Torso) * (palmTarget - palm - m.Middle), share, partTarget);
        }

        /// <summary>
        /// How much a palm <paramref name="offset"/> from the nose (face widths, as <see cref="NearFace.Offset"/>)
        /// is put by the face: fully within <see cref="FaceNearShare"/> of the nose and down to
        /// <see cref="FaceLowShare"/> below it, not from <see cref="FaceFarShare"/> or
        /// <see cref="FaceBelowShare"/> below, eased between. Pure.
        /// </summary>
        public static float NearFaceShare(Vector2 offset)
        {
            float near = Mathf.Clamp01((FaceFarShare - offset.magnitude) / (FaceFarShare - FaceNearShare));
            float above = Mathf.Clamp01((offset.y + FaceBelowShare) / (FaceBelowShare - FaceLowShare));
            return Smooth(near) * Smooth(above);
        }

        /// <summary>
        /// How much a hand's part seen by the face <paramref name="front"/> face widths in front of the ears
        /// (as <see cref="NearFace.Front"/>), on an arm bent between <paramref name="upperArm"/> and
        /// <paramref name="forearm"/>, is on the face where it is within its outline: fully in front of the
        /// ears up to <see cref="TouchNearShare"/>, not from <see cref="TouchFarShare"/>, nor on a straight
        /// arm (<see cref="Bent"/>), which reaches out toward the camera. Pure.
        /// </summary>
        public static float Touching(float front, Vector3 upperArm, Vector3 forearm)
        {
            float near = Mathf.Clamp01((TouchFarShare - front) / (TouchFarShare - TouchNearShare));
            return Smooth(near) * Smooth(Mathf.Clamp01(front / FaceFrontShare)) * Bent(upperArm, forearm);
        }

        /// <summary>
        /// Where a hand's part seen <paramref name="near"/> the person's face goes by the avatar's
        /// <paramref name="face"/> (the root's space, +Z toward the camera), and how much it is put there:
        /// across and up from its nose by as many of its face's widths, at the depth of <paramref name="part"/>,
        /// where the part is now. Where the line along the camera's axis there passes through the head's part
        /// as the head faces, it is put on the part's front, as far as it is <paramref name="touching"/>
        /// (<see cref="Touching"/>), eased in from the outline, and pushed out in front of it as far as the
        /// person's hand is in front of their ears; <paramref name="margin"/> off the part either way. Only
        /// the depth changes, so the part stays where the camera saw it: moved along the head's own front, a
        /// hand on the mouth of a head bent down went up to the eyes. The camera saw hands on the mouth in
        /// front of the face (the user's recording "135925", 2026-12-25), and the avatar's hands stayed at the
        /// depth the arms gave. A part that would still be in the head's part, not seen in front of the face,
        /// is not put there, as far as it is in: the arms and the clearance (7.6) take a hand above or behind
        /// the head out of it, and a hand by the face at the ears' depth went into the head and stayed there.
        /// Pure.
        /// </summary>
        public static (Vector3 Part, float Share) FacePalm(NearFace near, AvatarFace face, Vector3 part, float margin, float touching = 0f)
        {
            var target = new Vector3(face.Nose.x + (near.Offset.x * face.Width), face.Nose.y + (near.Offset.y * face.Width), part.z);
            if (!(Chord(face, target) is (float middle, float half, float inside, float depth)))
            {
                return (target, 1f);
            }

            float on = Mathf.Clamp01(touching) * Smooth(Mathf.Clamp01(inside / FaceRimShare));
            if (on <= 0f && Mathf.Abs(target.z - middle) >= half + margin)
            {
                return (target, 1f);
            }

            float surface = middle + half + margin;
            float front = Smooth(Mathf.Clamp01(near.Front / FaceFrontShare));
            target.z = Mathf.Lerp(target.z, Mathf.Max(target.z, surface), front);
            target.z = Mathf.Lerp(target.z, surface, on);
            float kept = 1f - Smooth(Mathf.Clamp01((half - Mathf.Abs(target.z - middle)) / (InHeadShare * depth)));
            return (target, Mathf.Lerp(kept, 1f, front));
        }

        /// <summary>
        /// Where the line along the root's Z through <paramref name="at"/> passes through the head's part of
        /// <paramref name="face"/>: the middle of the chord there and half its length (meters along Z), how
        /// far within the part's outline as seen along Z the line is (1 at the middle, 0 at the edge, as
        /// 1 less the squared share of the way out), and half the part's depth along Z through its middle.
        /// Null when the line misses it or the part has no size. Pure.
        /// </summary>
        public static (float Middle, float Half, float Inside, float Depth)? Chord(AvatarFace face, Vector3 at)
        {
            Vector3 radii = face.Radii;
            if (radii.x <= 0f || radii.y <= 0f || radii.z <= 0f)
            {
                return null;
            }

            // In the part's own space scaled to a unit sphere, the line is q0 + t qd for t along the root's Z:
            // a t^2 + 2 b t + c = 0 where it meets the sphere.
            Quaternion toPart = Quaternion.Inverse(face.Head);
            Vector3 q0 = Divide(toPart * (new Vector3(at.x, at.y, 0f) - face.Center), radii);
            Vector3 qd = Divide(toPart * Vector3.forward, radii);
            float a = Vector3.Dot(qd, qd);
            float b = Vector3.Dot(q0, qd);
            float c = Vector3.Dot(q0, q0) - 1f;
            float inside = ((b * b) - (a * c)) / a;
            if (inside <= 0f)
            {
                return null;
            }

            return (-b / a, Mathf.Sqrt(inside / a), inside, 1f / Mathf.Sqrt(a));
        }

        private static Vector3 Divide(Vector3 v, Vector3 by)
        {
            return new Vector3(v.x / by.x, v.y / by.y, v.z / by.z);
        }

        private static float Smooth(float share)
        {
            return share * share * (3f - (2f * share));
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
            public Measured(Build build, Vector3 leftShoulder, Vector3 rightShoulder, Quaternion torso, Seen leftArm, Seen rightArm, float folded, FoldFront front, float leftHips, float rightHips, Hands hands)
            {
                LeftHand = hands.Left;
                RightHand = hands.Right;
                HandsTogether = hands.Together;
                Build = build;
                LeftShoulder = leftShoulder;
                RightShoulder = rightShoulder;
                Middle = (leftShoulder + rightShoulder) * 0.5f;
                Torso = torso;
                LeftArm = leftArm;
                RightArm = rightArm;
                Folded = folded;
                Front = front;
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

            public FoldFront Front { get; }

            public float LeftHips { get; }

            public float RightHips { get; }

            /// <summary>The left hand's turn as tracked, before any arm is placed.</summary>
            public Quaternion LeftHand { get; }

            public Quaternion RightHand { get; }

            /// <summary>How much the hands are together (<see cref="Together"/>), not folded nor on the hips, before the arms' weights.</summary>
            public float HandsTogether { get; }

            public ArmContacts Contacts(float leftWeight, float rightWeight)
            {
                float left = Mathf.Clamp01(leftWeight);
                float right = Mathf.Clamp01(rightWeight);
                return new ArmContacts(Folded * left, Folded * right, LeftHips * left, RightHips * right, Front);
            }
        }

        /// <summary>Both hands' turns as tracked and how much they are together, for <see cref="Measured"/>.</summary>
        private readonly struct Hands
        {
            public Hands(Quaternion left, Quaternion right, float together)
            {
                Left = left;
                Right = right;
                Together = together;
            }

            public Quaternion Left { get; }

            public Quaternion Right { get; }

            public float Together { get; }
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

            /// <summary>
            /// The palm, from the wrist to the middle finger's base, averaged over the hands; without the
            /// fingers, a person's share of the width (<see cref="PalmShare"/>). Without it, a model with no
            /// fingers had its hands by the face as far apart as its face is wide for its shoulders, up to
            /// five times the person's, and never put together again (2026-12-25).
            /// </summary>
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

                return new Build(width, middle.y - hips, depth, chestZ, front, hasHips, band.x, band.z, halfWidth, PalmOf(shape, width), shape.Has(AvatarBone.LeftLowerArm) && shape.Has(AvatarBone.LeftHand) ? Vector3.Distance(shape.Rest(AvatarBone.LeftLowerArm), shape.Rest(AvatarBone.LeftHand)) : 0f, AvatarFace.NoseHeight(shape) - middle.y);
            }

            private static float PalmOf(AvatarBodyShape shape, float width)
            {
                float palm = HandRetargeting.Palm(shape);
                return palm > 0f ? palm : PalmShare * width;
            }
        }
    }
}
