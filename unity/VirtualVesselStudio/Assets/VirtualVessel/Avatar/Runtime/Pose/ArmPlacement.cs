using UnityEngine;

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
    /// the elbow on the side the tracked elbow is. Only near the torso: from
    /// <see cref="PersonArm.StartMeters"/> away from it the hand comes in to all of it at
    /// <see cref="PersonArm.FullMeters"/>; farther, the arm points as tracked, as before. Only with the elbow
    /// bent, too (<see cref="PersonArm.Bent"/>): a hand that rests against the body, as in folded arms or on
    /// the hips, bends it, while an arm hanging relaxed is straight and stays straight, where its hand would
    /// otherwise be pulled up to the person's share on an avatar with longer arms. Pure: only the caller's
    /// buffer is written, and nothing is allocated (CLAUDE.md 23).
    /// </summary>
    /// <remarks>
    /// The person's build and what it tells are <see cref="PersonArm"/>; the arms bend to the places by
    /// <see cref="ArmReach"/>, hands together are kept apart by <see cref="HandPair"/>, and the avatar's build is
    /// <see cref="ArmBuild"/>.
    /// </remarks>
    public static class ArmPlacement
    {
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

        // How many of the avatar's palms apart the parts nearest the nose of two hands by the face are kept,
        // at least, while a hand's fingers are not tracked (PartsNotNearer): a person's palms side by side are
        // a palm apart, but the avatar's hands follow the forearms, which point in, and at one palm the hands
        // still ran into the other forearm on an avatar whose hands are small for its face (the synthetic
        // heart before the mouth, 2026-12-26).
        private const float UntrackedApartPalms = 1.5f;

        // Half a hand's thickness, as a share of the palm's length (wrist to the middle finger's base), kept
        // between the hand's part and the face it is in front of.
        internal const float HandThicknessShare = 0.2f;

        /// <summary>
        /// How much each arm of <paramref name="pose"/> is folded or on the hips (<see cref="ArmContact"/>),
        /// each as far as its weight; none without a shape that has the hips and both upper arms. It reads
        /// where the arms point, not their twist, so the hands' turn does not change it. Arms are not folded as
        /// far as either hand is seen by the face (<see cref="FacePlacement.NearFaceShare(NearFace)"/>): hands held over
        /// the mouth, the forearms pointing in and the wrists below the shoulders, were read as folded, and
        /// folded arms are not put by the face (the user's recording "135925", 2026-12-25). None for a body
        /// tracked without depth (<see cref="ArmInput.DepthTracked"/>). Pure.
        /// </summary>
        public static ArmContacts Contacts(AvatarBodyShape shape, BodyTarget pose, ArmInput arms)
        {
            return Measure(shape, pose, arms) is Measured measured ? measured.Contacts(arms.LeftWeight, arms.RightWeight) : default;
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
        /// Writes <paramref name="pose"/> into <paramref name="into"/> (which may be it) with each arm's hand
        /// placed as far as its weight, from 0 (as tracked) to 1. Near the body the hand goes where the
        /// person's is for the avatar's build; folded arms and hands on the hips go where those poses put them
        /// (<see cref="ArmContact"/>): a folded wrist reaches past the middle toward the other elbow, and a hand
        /// on the hips goes to the side of the avatar's hips with the elbow out. A wrist seen in the camera's
        /// image goes to the same place across and up on the avatar's body as on the person's
        /// (<see cref="ImageWrist"/>), its depth as placed, and a palm by the face as far from the avatar's nose
        /// in its face's widths as the person's (<see cref="NearFace"/>, <see cref="FacePlacement.FacePalm"/>);
        /// not for folded arms or hands on the hips. Hands together are as far apart across and up as the camera
        /// saw them, when it saw both. Without a shape that has the hips and both upper arms, the pose is copied
        /// as it is. Returns how much each arm is folded or on the hips (<see cref="Contacts"/>), the forearm in
        /// front chosen from the last (<see cref="Front"/>), and where each hand's part nearest the nose was put
        /// by the face and how much, for <see cref="FacePlacement.Hold"/>.
        /// </summary>
        public static (ArmContacts Contacts, FaceHold Hold) Place(AvatarBodyShape shape, BodyTarget pose, ArmInput arms, BodyTarget into)
        {
            // Measured before anything is placed, the tracked hands' turn too (pose may be into).
            if (!(Measure(shape, pose, arms) is Measured m))
            {
                into.CopyFrom(pose);
                return default;
            }

            into.CopyFrom(pose);

            ArmAim? left = AimArm(shape, m.Build, ArmSide.Left, m.Torso, arms.LeftWeight, m.Folded, m.Front.Arm > 0, m.LeftHips, m.LeftArm, pose);
            ArmAim? right = AimArm(shape, m.Build, ArmSide.Right, m.Torso, arms.RightWeight, m.Folded, m.Front.Arm < 0, m.RightHips, m.RightArm, pose);
            ArmReach.ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, left, into, into);
            ArmReach.ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, right, into, into);

            // Where the camera saw the wrists, across and up, on the avatar's body, or by its face.
            SeenWrists seen = arms.Seen;
            AvatarFace? face = seen.LeftFace.Weight > 0f || seen.RightFace.Weight > 0f ? AvatarFace.Of(shape, pose, seen.Head) : null;
            (float leftFace, Vector3 leftPart) = ReachImage(shape, m, ArmSide.Left, seen, face, arms.LeftWeight * (1f - Mathf.Max(m.Folded, m.LeftHips)), into);
            (float rightFace, Vector3 rightPart) = ReachImage(shape, m, ArmSide.Right, seen, face, arms.RightWeight * (1f - Mathf.Max(m.Folded, m.RightHips)), into);
            FaceHold hold = PlaceTogether(shape, m, arms, new FaceHold(leftPart, leftFace, rightPart, rightFace), into);
            return (m.Contacts(arms.LeftWeight, arms.RightWeight), hold);
        }

        // Hands together, anywhere around the body: as many of the avatar's palms apart as the person's,
        // turned as tracked. Placed by the arms' directions or the build, the avatar's narrower shoulders and
        // larger hands overlapped them, and placing turned the hands with the forearms. Both put by the face
        // (hold), their middle stays where the face put them and they are as far apart as hands together
        // are (PairedByFace); and none put by it is held forward off it. Returns the hold, moved with the
        // hands.
        private static FaceHold PlaceTogether(AvatarBodyShape shape, Measured m, ArmInput arms, FaceHold hold, BodyTarget into)
        {
            float together = m.HandsTogether * Mathf.Clamp01(Mathf.Min(arms.LeftWeight, arms.RightWeight));
            if (together <= 0f || m.Build.Palm <= 0f || !shape.Has(ArmSide.Left.HandBone) || !shape.Has(ArmSide.Right.HandBone))
            {
                return hold;
            }

            Vector3 leftAt = ArmReach.WristIn(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, into);
            Vector3 rightAt = ArmReach.WristIn(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, into);
            Vector3 leftPlaced = leftAt;
            Vector3 rightPlaced = rightAt;
            (leftAt, rightAt) = HandPair.HandsApart(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Palm, 1f);
            if (arms.Seen.Gap is Vector2 gap)
            {
                (leftAt, rightAt) = HandPair.SeenApart(leftAt, rightAt, m.Torso, gap, m.Build.Palm);
            }

            float byFace = Mathf.Min(hold.LeftShare, hold.RightShare);
            (Vector3 leftByFace, Vector3 rightByFace) = HandPair.PairedByFace(leftPlaced, rightPlaced, rightAt - leftAt);
            if (byFace > 0f && (!arms.Seen.LeftFace.HandSeen || !arms.Seen.RightFace.HandSeen))
            {
                // The parts move with their wrists.
                Vector3 parts = (Quaternion.Inverse(m.Torso) * (hold.Right - hold.Left)) + (rightByFace - rightPlaced) - (leftByFace - leftPlaced);
                (leftByFace, rightByFace) = HandPair.PartsNotNearer(leftByFace, rightByFace, parts, m.Build.Palm * UntrackedApartPalms);
            }

            leftAt = Vector3.Lerp(leftAt, leftByFace, byFace);
            rightAt = Vector3.Lerp(rightAt, rightByFace, byFace);
            float forward = HandPair.HandsForward(leftAt, rightAt, m.LeftArm.Wrist, m.RightArm.Wrist, m.Build.Forearm) * (1f - Mathf.Max(hold.LeftShare, hold.RightShare));
            leftAt.z += forward;
            rightAt.z += forward;

            Vector3 leftHint = ArmReach.ElbowToward(m.LeftShoulder, m.Middle + (m.Torso * leftAt), m.Torso * m.LeftArm.Lower, ArmLimb.Rest(shape, ArmSide.Left).Lower.magnitude, into[UpperBodyBone.LeftUpperArm] * PoseRetargeting.RestDirection(true));
            Vector3 rightHint = ArmReach.ElbowToward(m.RightShoulder, m.Middle + (m.Torso * rightAt), m.Torso * m.RightArm.Lower, ArmLimb.Rest(shape, ArmSide.Right).Lower.magnitude, into[UpperBodyBone.RightUpperArm] * PoseRetargeting.RestDirection(false));
            ArmReach.ReachArm(shape, ArmSide.Left, m.LeftShoulder, m.Middle, m.Torso, new ArmAim(leftAt, leftHint, together), into, into);
            ArmReach.ReachArm(shape, ArmSide.Right, m.RightShoulder, m.Middle, m.Torso, new ArmAim(rightAt, rightHint, together), into, into);
            into[UpperBodyBone.LeftHand] = Quaternion.Slerp(into[UpperBodyBone.LeftHand], m.LeftHand, together);
            into[UpperBodyBone.RightHand] = Quaternion.Slerp(into[UpperBodyBone.RightHand], m.RightHand, together);

            // Held by the face as far apart as they were moved, not back into each other; a hand held by the
            // face beside one that is not goes back by it (FacePlacement.Hold).
            return new FaceHold(hold.Left + (m.Torso * (leftByFace - leftPlaced)), hold.LeftShare, hold.Right + (m.Torso * (rightByFace - rightPlaced)), hold.RightShare);
        }

        private static Measured? Measure(AvatarBodyShape shape, BodyTarget pose, ArmInput arms)
        {
            if (shape == null || !shape.Has(AvatarBone.Hips) || !shape.Has(AvatarBone.LeftUpperArm) || !shape.Has(AvatarBone.RightUpperArm))
            {
                return null;
            }

            ArmBuild build = ArmBuild.Of(shape);
            if (build.Width <= 0f || build.Torso <= 0f)
            {
                return null;
            }

            PoseChain top = PoseChain.TorsoTop(shape, pose);
            Vector3 left = ArmLimb.ShoulderAt(shape, top, ArmSide.Left, pose);
            Vector3 right = ArmLimb.ShoulderAt(shape, top, ArmSide.Right, pose);
            Quaternion torso = pose.TorsoTop;
            Seen leftArm = Seen.Of(ArmSide.Left, pose, torso);
            Seen rightArm = Seen.Of(ArmSide.Right, pose, torso);
            SeenWrists seen = arms.Seen;
            float byFace = Mathf.Max(seen.LeftFace.Weight * FacePlacement.NearFaceShare(seen.LeftFace), seen.RightFace.Weight * FacePlacement.NearFaceShare(seen.RightFace));

            // Folds and hands on the hips are told by how far the wrists are in front of the body, which a body
            // tracked without depth does not tell: in 2D hands on the hips were read as folded arms, and so was a
            // heart before the chest (the user's recordings "144054" and "164225", 2026-12-27).
            float folded = arms.DepthTracked ? (1f - byFace) * Mathf.Min(
                ArmContact.Folding(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist),
                ArmContact.Folding(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist)) : 0f;
            float leftHips = arms.DepthTracked && build.HasHips ? ArmContact.OnHips(true, leftArm.Upper, leftArm.Lower, leftArm.Wrist) : 0f;
            float rightHips = arms.DepthTracked && build.HasHips ? ArmContact.OnHips(false, rightArm.Upper, rightArm.Lower, rightArm.Wrist) : 0f;
            float together = PersonArm.Together(leftArm.Wrist, rightArm.Wrist) * (1f - Mathf.Max(folded, Mathf.Max(leftHips, rightHips))) * PersonArm.Held(pose);
            if (!arms.DepthTracked)
            {
                leftArm = leftArm.HeldAt(PersonArm.HeldDepth(leftArm.Wrist.z, together));
                rightArm = rightArm.HeldAt(PersonArm.HeldDepth(rightArm.Wrist.z, together));
            }

            float ahead = leftArm.Wrist.z - rightArm.Wrist.z;
            var hands = new Hands(pose[UpperBodyBone.LeftHand], pose[UpperBodyBone.RightHand], together);
            return new Measured(build, left, right, torso, leftArm, rightArm, folded, Front(folded, ahead, arms.Last), leftHips, rightHips, hands);
        }

        /// <summary>
        /// How far in front of the avatar's chest's middle a person's wrist <paramref name="z"/> in front of
        /// theirs goes: within the chest, the same share of its depth, so a hand on it is on the avatar's; in
        /// the room for folded forearms in front of it (<see cref="PersonArm.FoldedShare"/>), out to the forearm's
        /// thickness from its surface, so forearms folded on the person's chest lie on the avatar's; farther,
        /// the same distance from there for the avatar's build.
        /// </summary>
        private static float Depth(float z, ArmBuild build, float forearmRadius)
        {
            float inside = Mathf.Abs(z);
            if (inside <= PersonArm.ChestDepthShare)
            {
                return z * build.ChestDepth / PersonArm.ChestDepthShare;
            }

            if (z < 0f)
            {
                return -(build.ChestDepth + ((inside - PersonArm.ChestDepthShare) * build.Width));
            }

            return inside <= PersonArm.ChestDepthShare + PersonArm.FoldedShare
                ? build.ChestDepth + (forearmRadius * (inside - PersonArm.ChestDepthShare) / PersonArm.FoldedShare)
                : build.ChestDepth + forearmRadius + ((inside - PersonArm.ChestDepthShare - PersonArm.FoldedShare) * build.Width);
        }

        // Where an arm's wrist goes (meters, in the torso's frame from the shoulders' middle), the elbow's
        // hint, and how far the arm is placed; null when it is not.
        private static ArmAim? AimArm(AvatarBodyShape shape, ArmBuild build, ArmSide side, Quaternion torso, float weight, float folded, bool inFront, float hips, Seen seen, BodyTarget pose)
        {
            if (weight <= 0f || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return null;
            }

            Vector3 rest = PoseRetargeting.RestDirection(side.IsLeft);
            Vector3 tracked = pose[side.UpperArm] * rest;
            Vector3 wrist = seen.Wrist;
            float contact = Mathf.Max(folded, hips);
            float share = Mathf.Clamp01(weight) * Mathf.Max(PersonArm.Nearness(wrist) * PersonArm.Bent(seen.Upper, seen.Lower), contact);
            if (share <= 0f)
            {
                return null;
            }

            // Folded, the wrist reaches past the middle toward the other elbow.
            float crossed = side.IsLeft ? Mathf.Max(wrist.x, ArmContact.CrossShare) : Mathf.Min(wrist.x, -ArmContact.CrossShare);
            wrist.x = Mathf.Lerp(wrist.x, crossed, folded);
            float forearmRadius = shape.Arm(side.IsLeft).LowerRadius;
            var mapped = new Vector3(wrist.x * build.Width, wrist.y * build.Torso / PersonArm.TorsoShare, build.ChestZ + Depth(wrist.z, build, forearmRadius));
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

            return new ArmAim(mapped, hint, share);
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
            float body = m.Build.Nose > 0f ? Mathf.Clamp01(weight) * image.Weight * PersonArm.BelowFace(image.Up) * PersonArm.Bent(seen.Upper, seen.Lower) : 0f;
            float byFace = face.HasValue ? Mathf.Clamp01(weight) * near.Weight * FacePlacement.NearFaceShare(near) : 0f;
            if (Mathf.Max(body, byFace) <= 0f || !shape.Has(side.LowerArmBone) || !shape.Has(side.HandBone))
            {
                return (0f, Vector3.zero);
            }

            Vector3 shoulder = side.IsLeft ? m.LeftShoulder : m.RightShoulder;
            Vector3 at = ArmReach.WristIn(shape, side, shoulder, m.Middle, m.Torso, into);
            Vector3 target = body > 0f ? ImageTarget(image, side.IsLeft, m.Build.Width, m.Build.Nose, m.Build.Torso, at.z) : at;
            Vector3 byFaceTarget = at;
            Vector3 part = Vector3.zero;
            if (byFace > 0f)
            {
                float touching = FacePlacement.Touching(near.Front, seen.Upper, seen.Lower);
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
            ArmReach.ReachArm(shape, side, shoulder, m.Middle, m.Torso, new ArmAim(target, hint, share), into, into);
            return (byFace, part);
        }

        // Where the wrist goes (meters, in the torso's frame from the shoulders' middle) for the hand's part
        // nearest the nose to be by the face (FacePlacement.FacePalm), from the wrist now at at; that part is as far from
        // the palm's middle in the avatar's palms as the person's is in theirs. The hand turns with the
        // forearm as the arm reaches, and its palm with it, so the wrist is found again with the palm turned
        // as that reach turns it: the forearm turned 20-40 degrees, and the palm put that much off its place.
        // Hands together are turned back as tracked afterwards (Place), so theirs is turned so too.
        private static (Vector3 Wrist, float Share, Vector3 Part) FaceWrist(AvatarBodyShape shape, Measured m, ArmSide side, NearFace near, AvatarFace face, float touching, Vector3 at, BodyTarget pose)
        {
            Vector3 palmRest = FacePlacement.PalmRest(shape, side);
            Quaternion tracked = side.IsLeft ? m.LeftHand : m.RightHand;
            Vector3 palm = Quaternion.Slerp(pose[side.Hand], tracked, m.HandsTogether) * palmRest;
            Vector3 reach = near.Reach * m.Build.Palm;
            Vector3 wrist = m.Middle + (m.Torso * at);
            float margin = HandThicknessShare * m.Build.Palm;
            (Vector3 partTarget, float share) = FacePlacement.FacePalm(near, face, wrist + palm + reach, margin, touching);
            Vector3 palmTarget = partTarget - reach;
            Vector3 shoulder = side.IsLeft ? m.LeftShoulder : m.RightShoulder;
            (Vector3 upperRest, Vector3 lowerRest) = ArmLimb.Rest(shape, side);
            Vector3 hint = pose[side.UpperArm] * PoseRetargeting.RestDirection(side.IsLeft);
            if (ArmReach.Reach(shoulder, palmTarget - palm, upperRest.magnitude, lowerRest.magnitude, hint) is (Vector3 _, Vector3 lower))
            {
                Quaternion turned = Quaternion.FromToRotation(pose[side.LowerArm] * lowerRest.normalized, lower) * pose[side.Hand];
                palm = Quaternion.Slerp(turned, tracked, m.HandsTogether) * palmRest;
            }

            return (Quaternion.Inverse(m.Torso) * (palmTarget - palm - m.Middle), share, partTarget);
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
            float y = image.Up >= 0f ? image.Up * nose : image.Up * torso / PersonArm.TorsoShare;
            return new Vector3(x, y, z);
        }

        /// <summary>The body and arms as <see cref="Measure"/> read them, before any arm is placed.</summary>
        private readonly struct Measured
        {
            public Measured(ArmBuild build, Vector3 leftShoulder, Vector3 rightShoulder, Quaternion torso, Seen leftArm, Seen rightArm, float folded, FoldFront front, float leftHips, float rightHips, Hands hands)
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

            public ArmBuild Build { get; }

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

            /// <summary>How much the hands are together (<see cref="PersonArm.Together"/>), not folded nor on the hips, before the arms' weights.</summary>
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

            /// <summary>The same arm with its wrist <paramref name="z"/> in front of the shoulders (shares).</summary>
            public Seen HeldAt(float z)
            {
                return new Seen(Upper, Lower, new Vector3(Wrist.x, Wrist.y, z));
            }

            public static Seen Of(ArmSide side, BodyTarget pose, Quaternion torso)
            {
                Vector3 rest = PoseRetargeting.RestDirection(side.IsLeft);
                Quaternion fromTorso = Quaternion.Inverse(torso);
                Vector3 upper = fromTorso * (pose[side.UpperArm] * rest);
                Vector3 lower = fromTorso * (pose[side.LowerArm] * rest);
                return new Seen(upper, lower, PersonArm.PersonWrist(side.IsLeft, upper, lower));
            }
        }

    }
}
