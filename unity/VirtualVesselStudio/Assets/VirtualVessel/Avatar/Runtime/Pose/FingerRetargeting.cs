using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The fingers from a tracked hand (avatar detailed design 7.5; tracking detailed design 8.4): the
    /// angles between neighboring finger bones, which depend on neither the hand's size nor its distance and
    /// suffer less from misread depth than positions, then the avatar's finger bones turned by those angles
    /// about the model's own axes. Pure: everything comes from the arguments, and only the caller's buffers
    /// are written.
    /// </summary>
    public static class FingerRetargeting
    {
        /// <summary>How far a finger bends at its base: from straight up to a right angle.</summary>
        public const float MaxBaseBend = 90f;

        /// <summary>How far a finger bends at its middle and end joints.</summary>
        public const float MaxMiddleBend = 100f;
        public const float MaxEndBend = 80f;

        /// <summary>
        /// The tracked hand reads its bends small: MediaPipe flattens depth, and fingers curled toward the
        /// camera lose most of their bend. On the user's recordings the most curled hands read 60–84° at the
        /// base and 54–78° at the middle joint (medians per finger), where a fist bends about 90° and 100°,
        /// and the most open hands still read 15–36° and 8–36° (2026-10-24). So the bend shown is the bend
        /// read past <see cref="OpenBend"/>, scaled by <see cref="BaseGain"/> at the base, and mapped from an
        /// open hand's reading to a fist's at the middle joint (<see cref="ShownMiddle"/>).
        /// </summary>
        public const float OpenBend = 10f;
        public const float BaseGain = 1.5f;

        // The middle joint's reading of an open hand and of a fist, per finger from the index: a straight
        // middle finger reads about 36°, and read past 10° and scaled, it stayed bent in an open hand (the
        // user's report). Medians on the user's recording made for the hands (2026-10-25): open 17-18, 34-37,
        // 23-26, and 22-25; a fist 81-88, 80-94, 73-92, and 68-76. The older recordings agree on the middle
        // finger (36° in the most open hands).
        private static readonly float[] s_middleOpen = { 18f, 36f, 25f, 23f };
        private static readonly float[] s_middleFist = { 85f, 90f, 84f, 72f };

        /// <summary>
        /// The end joint's share of the middle one's bend. A finger's end joint bends with its middle one,
        /// and the end joint read on its own was noise: an open index finger read a median of 42° there.
        /// </summary>
        public const float EndShare = 2f / 3f;

        /// <summary>
        /// How bent the middle joint is shown before the end joint's own reading starts to count, and from
        /// where it counts fully (<see cref="ShownEnd"/>). In a two-handed heart the person's index fingers
        /// read 44–63° at the middle joint and 51–68° at the end, more than in a fist (41–48°), and shown as
        /// a share of the middle joint they stayed straight, the heart a peaked roof (2026-12-16); an open
        /// hand's end joint reads by chance and its middle joint is straight.
        /// </summary>
        public const float EndReadFrom = 10f;
        public const float EndReadFully = 30f;

        /// <summary>How far past an open hand's reading the end joint reads when fully bent (<see cref="MaxEndBend"/>).</summary>
        public const float EndReadRange = 40f;

        // The end joint's reading of an open hand, per finger from the index: about the 90th percentile on
        // the user's recordings of 2026-12-05 to 2026-12-16 (medians 32, 12, 9, 23).
        private static readonly float[] s_endOpen = { 40f, 25f, 22f, 42f };

        /// <summary>How close in the image a nearer finger hides a joint, as a share of the palm's length there (<see cref="HiddenFingers"/>).</summary>
        public const float HiddenReach = 0.2f;

        /// <summary>How many of a finger's three joints must be hidden.</summary>
        public const int HiddenJoints = 2;

        /// <summary>
        /// How gradually a joint counts as hidden, as a share of <see cref="HiddenReach"/> either side of it,
        /// and how gradually a hand counts as edge-on, either side of <see cref="MaxEdgeOnFacing"/>. Counted at
        /// once, a joint read right at the reach hid its finger on one observation and not the next, and the
        /// hidden fingers took their bends from another finger each time: in half of a heart the ring finger's
        /// end joint lay 0.97-1.06 of the reach from the little finger's, and the index and middle fingers
        /// went between its 43° and the little finger's 27° several times a second (the user's report of
        /// fingers jumping fast and recording "1215ハート", 2026-12-15).
        /// </summary>
        public const float HiddenSoftness = 0.5f;
        public const float EdgeOnSoftness = 0.1f;

        /// <summary>How far a hand may face the camera and still count as edge-on: the palm's normal along the camera's axis.</summary>
        public const float MaxEdgeOnFacing = 0.7f;

        /// <summary>The base's share of a finger's bend (<see cref="Arc"/>): its share in a fist.</summary>
        public const float ArcShare = MaxBaseBend / (MaxBaseBend + MaxMiddleBend);

        /// <summary>
        /// How far a finger spreads either way from its own metacarpal, so a misread finger does not lie across
        /// the hand. In the user's recording "てのひら" (2027-01-01) a hand opened wide read 33° on the little
        /// finger, and held closed 20° on the index finger.
        /// </summary>
        public const float MaxSpread = 35f;

        /// <summary>How far the palm faces the camera, as its normal's share along the camera's axis, for the fingers' spread to be read in the image, and fully (<see cref="FacesCamera"/>).</summary>
        public const float FacesCameraFrom = 0.55f;
        public const float FacesCameraFully = 0.75f;

        /// <summary>
        /// How far across the palm, as a share of its width from the index finger's base toward the little
        /// finger's, the thumb's tip reaches as it tucks in: from <see cref="TuckFrom"/> (beside the index
        /// finger) to <see cref="TuckFull"/>, where the thumb folds across the palm at its base by
        /// <see cref="MaxThumbFold"/> and bends at least <see cref="ThumbTuckBend"/> at its middle joint. The
        /// tip tells a tucked thumb from one standing out of a fist, where the angle between the thumb's and
        /// the index finger's metacarpals barely differed (25° and 30°) and folded a raised thumb. On the
        /// user's recordings (2026-10-24, 25), the tip was -0.87 with the thumb raised out of a fist, -0.75 in
        /// an open hand, -0.38 laid along the index finger, 0.03–0.23 wrapped over the curled fingers (a fist in
        /// rock-paper-scissors), and 0.36 tucked inside them. Reaching full only at 0.4, a wrapped thumb had
        /// folded halfway (the user's report); from -0.2 to 0.15, it went between half and fully folded as the
        /// tip moved in a fist (-0.42 to 0.31 over one), which looked unsteady (the user's report).
        /// </summary>
        public const float TuckFrom = -0.3f;
        public const float TuckFull = 0f;

        /// <summary>
        /// How near the curled fingers the thumb's tip must be to count as tucked or wrapped, as a share of
        /// the palm's length (from the wrist to the middle finger's base), to their nearest middle or end
        /// joint: fully within <see cref="OnFingers"/>, not at all from <see cref="OffFingers"/>. A thumb
        /// tucked in or wrapped over the fingers lies against them, and one held away from them is not tucked
        /// however far across its tip reaches. In a two-handed heart the tip reached as far across as in a
        /// wrapped fist (-0.17 to 0.13), so the thumb folded into the palm and the heart lost its point (the
        /// user's report, 2026-12-15); there the tip stayed 0.55 or more from those joints (0.69 at the median),
        /// and tips across the palm (0.3 or more, a peace sign holding the ring finger) were 0.19 at the
        /// median, 0.38 at the 95th percentile (the user's recording "1215ハート").
        /// </summary>
        public const float OnFingers = 0.4f;
        public const float OffFingers = 0.55f;

        /// <summary>
        /// The thumb tucked in: folded across the palm at its base, and bent at least this far at its middle
        /// and end joints, so it lies on the palm under the curled fingers, which wrap it. In a fist in
        /// rock-paper-scissors the user wants the thumb hidden like that (2026-10-25). Every joint turns it
        /// across, along the palm: bending every joint into the palm, the thumb folded back toward the wrist,
        /// which a thumb cannot do, and bringing the base in front of the palm (40°, with 60° and 50° past it)
        /// laid the thumb over the curled fingers, 5.6 cm in front of the palm's knuckles where the fingers'
        /// middle joints were 3 cm (the user's videos). With these, on the sample model replaying the user's
        /// recording made for the hands, the thumb's tip lay 1.7 cm in front of the knuckles, under the middle
        /// and ring fingers, behind their middle joints.
        /// </summary>
        public const float MaxThumbFold = 30f;
        public const float ThumbTuckBend = 85f;
        public const float ThumbTuckEndBend = 60f;

        /// <summary>How far the thumb bends at its middle and end joints.</summary>
        public const float MaxThumbBend = 60f;
        public const float MaxThumbEndBend = 80f;

        /// <summary>
        /// What a straight thumb reads at its middle and end joints, and the gain past it, as for the other
        /// fingers. On the user's recordings a thumb out of a fist read medians of 26° and 21°, and in an open
        /// hand 22° and 18°; shown past 10°, a raised thumb stayed bent (the user's screen recording).
        /// </summary>
        public const float ThumbOpenBend = 20f;
        public const float ThumbGain = 1.5f;

        /// <summary>The model's bone of <paramref name="finger"/>'s <paramref name="joint"/>th joint (0 nearest the hand) on <paramref name="side"/>.</summary>
        public static AvatarBone Bone(ArmSide side, Finger finger, int joint)
        {
            AvatarBone first = side.IsLeft ? AvatarBone.LeftThumbProximal : AvatarBone.RightThumbProximal;
            return first + ((int)finger * FingerPose.JointCount) + joint;
        }

        /// <summary>
        /// Writes the finger angles of <paramref name="hand"/> into <paramref name="into"/>, within the limits;
        /// false, writing nothing, when the hand is not seen. <paramref name="left"/> is whether it is the
        /// person's left hand, whose thumb is on the other side. <paramref name="tuning"/> is the user's
        /// strength; null is the default. <paramref name="mirror"/> is whether the avatar mirrors the user.
        /// <paramref name="touching"/> is how far the two hands touch each other, 0 to 1 (<see cref="ThumbDirection"/>).
        /// <paramref name="restFans"/> is where the model's own fingers point in its palm (<see cref="FingerRest.Fans"/>),
        /// from which they are turned to where the person's point; zero is straight on from the palm.
        /// </summary>
        public static bool TryMeasure(HandPose hand, bool left, FingerPose into, FingerTuning tuning = null, bool mirror = false, float touching = 0f, Vector4 restFans = default)
        {
            tuning ??= FingerTuning.Default;
            float baseGain = BaseGain * tuning.Bend;
            float thumbGain = ThumbGain * tuning.Thumb;

            if (hand == null || !hand.IsUsable)
            {
                return false;
            }

            Vector3 wrist = hand[HandJoint.Wrist];
            Vector3 indexBase = hand[HandJoint.IndexMcp];
            Vector3 littleBase = hand[HandJoint.LittleMcp];

            // The back of the hand as the palm's rotation takes it (tracking detailed design 6.4).
            Vector3 back = Vector3.Cross(indexBase - wrist, littleBase - wrist);
            if (left)
            {
                back = -back;
            }

            Vector3 thumbward = indexBase - littleBase;
            if (back.sqrMagnitude < 1e-12f || thumbward.sqrMagnitude < 1e-12f)
            {
                return false;
            }

            Vector4 fans = Fans(hand, back);
            (float Base, float Middle)? littleSeen = null;
            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                int first = (int)HandJoint.IndexMcp + (((int)finger - 1) * 4);
                Vector3 knuckle = hand.Positions[first];
                Vector3 proximal = hand.Positions[first + 1] - knuckle;
                Vector3 middle = hand.Positions[first + 2] - hand.Positions[first + 1];
                float bend = BaseBend(knuckle - wrist, proximal, back);
                float middleRead = Vector3.Angle(proximal, middle);
                if (finger == Finger.Little && touching > 0f)
                {
                    float seenRead = Mathf.Max(middleRead, Mathf.Lerp(middleRead, SeenBend(hand.ImagePositions, HandPose.ImageAspect, first, first + 1, first + 2), touching));
                    littleSeen = Arc(Shown(bend, OpenBend, baseGain, MaxBaseBend), Mathf.Min(ShownMiddle(finger, seenRead) * tuning.Bend, MaxMiddleBend));
                }

                (float baseBend, float middleBend) = Arc(Shown(bend, OpenBend, baseGain, MaxBaseBend), Mathf.Min(ShownMiddle(finger, middleRead) * tuning.Bend, MaxMiddleBend));
                into.SetBend(finger, 0, baseBend);
                into.SetBend(finger, 1, middleBend);
                Vector3 end = hand.Positions[first + 3] - hand.Positions[first + 2];
                float endRead = ShownEnd(finger, Vector3.Angle(middle, end)) * tuning.Bend * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(EndReadFrom, EndReadFully, middleBend));
                into.SetBend(finger, 2, Mathf.Min(Mathf.Max(middleBend * EndShare, endRead), MaxEndBend));

                // Fades as the finger bends: one pointing into the palm shows no side to spread to.
                into.SetSpread(finger, (fans[(int)finger - 1] - restFans[(int)finger - 1]) * Mathf.Clamp01(Mathf.Cos(bend * Mathf.Deg2Rad)));
            }

            FollowSeenFingers(HiddenFingers(hand), into);

            // After the others follow the fingers seen, so only the little finger itself bends further, and
            // no further than the ring finger beside it.
            if (littleSeen is (float seenLittleBase, float seenLittleMiddle))
            {
                float shown = into.Bend(Finger.Little, 0) + into.Bend(Finger.Little, 1);
                float ring = into.Bend(Finger.Ring, 0) + into.Bend(Finger.Ring, 1);
                float total = Mathf.Max(shown, Mathf.Min(seenLittleBase + seenLittleMiddle, ring));
                if (total > shown)
                {
                    (float littleBend, float littleMiddle) = Arc(total, 0f);
                    into.SetBend(Finger.Little, 0, littleBend);
                    into.SetBend(Finger.Little, 1, littleMiddle);
                    into.SetBend(Finger.Little, 2, Mathf.Max(into.Bend(Finger.Little, 2), Mathf.Min(littleMiddle * EndShare, MaxEndBend)));
                }
            }

            // Last, so it shares out the bends shown, whichever finger they came from.
            ShareBends(SeenBaseShare(hand.ImagePositions, HandPose.ImageAspect), touching * SideOn(thumbward), into);

            Vector3 thumbBase = hand[HandJoint.ThumbMcp] - hand[HandJoint.ThumbCmc];
            Vector3 thumbMiddle = hand[HandJoint.ThumbIp] - hand[HandJoint.ThumbMcp];
            Vector3 thumbEnd = hand[HandJoint.ThumbTip] - hand[HandJoint.ThumbIp];
            float tuck = Tuck(hand[HandJoint.ThumbTip] - indexBase, thumbward) * OnTheFingers(hand);
            (float seenMiddle, float seenEnd) = SeenThumbBends(hand.ImagePositions, HandPose.ImageAspect);
            float seenShare = touching * tuning.Thumb;
            into.SetBend(Finger.Thumb, 0, MaxThumbFold * tuck);
            into.SetBend(Finger.Thumb, 1, Mathf.Max(Shown(Vector3.Angle(thumbBase, thumbMiddle), ThumbOpenBend, thumbGain, MaxThumbBend), ThumbTuckBend * tuck, Mathf.Min(seenMiddle * seenShare, MaxThumbBend)));
            into.SetBend(Finger.Thumb, 2, Mathf.Max(Shown(Vector3.Angle(thumbMiddle, thumbEnd), ThumbOpenBend, thumbGain, MaxThumbEndBend), ThumbTuckEndBend * tuck, Mathf.Min(seenEnd * seenShare, MaxThumbEndBend)));
            into.SetSpread(Finger.Thumb, 0f);
            into.ThumbDirection = ThumbDirection(hand[HandJoint.ThumbTip] - hand[HandJoint.ThumbCmc], mirror, touching);
            into.ThumbCurl = ThumbCurl(hand.ImagePositions, HandPose.ImageAspect, mirror) * (touching * (1f - tuck));
            into.ThumbAim = (1f - tuck) * 100f;
            return true;
        }

        /// <summary>
        /// The middle joint's bend shown for <paramref name="read"/> on <paramref name="finger"/> (not the
        /// thumb): straight at an open hand's reading, <see cref="MaxMiddleBend"/> at a fist's, and in
        /// proportion between. Pure.
        /// </summary>
        public static float ShownMiddle(Finger finger, float read)
        {
            int i = (int)finger - 1;
            return Mathf.InverseLerp(s_middleOpen[i], s_middleFist[i], read) * MaxMiddleBend;
        }

        /// <summary>
        /// The end joint's bend shown for <paramref name="read"/> on <paramref name="finger"/> (not the
        /// thumb): none up to an open hand's reading, <see cref="MaxEndBend"/> <see cref="EndReadRange"/>
        /// past it, and in proportion between. Pure.
        /// </summary>
        public static float ShownEnd(Finger finger, float read)
        {
            float open = s_endOpen[(int)finger - 1];
            return Mathf.InverseLerp(open, open + EndReadRange, read) * MaxEndBend;
        }

        /// <summary>
        /// The base and middle joints with their total bend shared as in a fist (<see cref="ArcShare"/>), so a
        /// finger curves as a whole. The total reads steadily and the split does not: half of a heart read
        /// 26° and 48° on the left hand and 46° and 24° on the right, 74° and 70° in all, and a split followed
        /// as read showed a straight finger hooked at the end (the user's recordings, 2026-10-30). A finger
        /// bent only at its base, straight beyond, shows curved. Pure.
        /// </summary>
        public static (float Base, float Middle) Arc(float baseBend, float middleBend)
        {
            float total = baseBend + middleBend;
            return (total * ArcShare, total * (1f - ArcShare));
        }

        /// <summary>
        /// The base joints' share of the four fingers' bends at the base and middle joints, as the camera sees
        /// them (<paramref name="image"/>, shares of the image's width and height, <paramref name="aspect"/> its
        /// width over its height); null when they bend less than <see cref="LeastSeenBend"/> each at the mean,
        /// too little to tell. In the hearts of the user's recording "ハート２" (2027-01-01) the fingers
        /// went on straight from the palm and bent 77–97° at the middle joint, which makes the heart's height,
        /// and shared as in a fist (<see cref="Arc"/>) the avatar's bent 48° and 45°: the same in all, but the heart
        /// was flat and its inside nearly closed. One share for the hand, as the fingers behind are guessed. Pure.
        /// </summary>
        public static float? SeenBaseShare(IReadOnlyList<Vector2> image, float aspect)
        {
            float atBase = 0f;
            float atMiddle = 0f;
            for (int first = (int)HandJoint.IndexMcp; first <= (int)HandJoint.LittleMcp; first += 4)
            {
                atBase += SeenTurn(image, aspect, (int)HandJoint.Wrist, first, first + 1);
                atMiddle += SeenTurn(image, aspect, first, first + 1, first + 2);
            }

            // The middle joints bend only into the palm, so they tell which way that is in the image.
            float bent = Mathf.Max(0f, atBase * Mathf.Sign(atMiddle));
            float total = bent + Mathf.Abs(atMiddle);
            return total < LeastSeenBend * 4f ? (float?)null : bent / total;
        }

        /// <summary>How far the fingers bend in the image at the base and middle joints together, in degrees at the mean, for their share to be read (<see cref="SeenBaseShare"/>).</summary>
        public const float LeastSeenBend = 20f;

        /// <summary>
        /// How far a hand is seen from its side, 0 to 1, where the image shows its fingers' bends truly: the
        /// line across its knuckles (<paramref name="across"/>) runs along the camera's axis, from
        /// <see cref="SideOnFrom"/> to <see cref="SideOnFully"/> of it. In the user's hearts 0.81–0.99 of it did.
        /// Pure.
        /// </summary>
        public static float SideOn(Vector3 across)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SideOnFrom, SideOnFully, Mathf.Abs(across.normalized.z)));
        }

        public const float SideOnFrom = 0.55f;
        public const float SideOnFully = 0.75f;

        /// <summary>
        /// Shares each of the four fingers' bend at the base and middle joints in <paramref name="pose"/> anew, the
        /// base's share <paramref name="baseShare"/>, as far as <paramref name="weight"/>; the total stays, and so
        /// does the end joint. Null leaves them. Writes the caller's buffer.
        /// </summary>
        public static void ShareBends(float? baseShare, float weight, FingerPose pose)
        {
            if (!(baseShare is float share) || weight <= 0f)
            {
                return;
            }

            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                float atBase = pose.Bend(finger, 0);
                float total = atBase + pose.Bend(finger, 1);
                float shared = Mathf.Lerp(atBase, Mathf.Max(total * share, total - MaxMiddleBend), weight);
                pose.SetBend(finger, 0, shared);
                pose.SetBend(finger, 1, total - shared);
            }
        }

        /// <summary>
        /// How hidden each of the four fingers is behind others, 0 to 1, x the index finger to w the little
        /// finger. A hand seen edge-on lines its fingers up, and MediaPipe only guesses those behind: in half
        /// of a heart the little finger was in front and the other three read unlike it and each other (the
        /// user's recordings, 2026-10-30). A finger counts as its joints lie close to a nearer finger in the
        /// image, two of its three joints making it fully hidden, and gradually around the reach and around
        /// edge-on (<see cref="HiddenSoftness"/>, <see cref="EdgeOnSoftness"/>). Only fingers hide it, and only
        /// edge-on: a finger folded behind the palm is seen as folded, and following a raised one would open
        /// it. Pure.
        /// </summary>
        public static Vector4 HiddenFingers(HandPose hand)
        {
            Vector2[] image = hand.ImagePositions;
            float reach = Vector2.Distance(image[(int)HandJoint.Wrist], image[(int)HandJoint.MiddleMcp]) * HiddenReach;
            Vector3 normal = Vector3.Cross(hand[HandJoint.IndexMcp] - hand[HandJoint.Wrist], hand[HandJoint.LittleMcp] - hand[HandJoint.Wrist]).normalized;
            float edgeOn = Mathf.InverseLerp(MaxEdgeOnFacing + EdgeOnSoftness, MaxEdgeOnFacing - EdgeOnSoftness, Mathf.Abs(normal.z));
            var hidden = Vector4.zero;
            if (reach <= 0f || edgeOn <= 0f)
            {
                return hidden;
            }

            for (int finger = 0; finger < 4; finger++)
            {
                int first = (int)HandJoint.IndexMcp + (finger * 4);
                float covered = 0f;
                for (int joint = first + 1; joint < first + 4; joint++)
                {
                    covered += Covered(hand, joint, finger, reach);
                }

                hidden[finger] = Mathf.InverseLerp(HiddenJoints - 1, HiddenJoints, covered) * edgeOn;
            }

            return hidden;
        }

        /// <summary>
        /// Moves each finger's bends in <paramref name="pose"/> toward those of the fingers seen, as far as it
        /// is hidden (<see cref="HiddenFingers"/>): the nearer a finger and the more it is seen, the more it
        /// counts, each step away a quarter as much. With none seen, each keeps its own. Writes the caller's
        /// buffer.
        /// </summary>
        public static void FollowSeenFingers(Vector4 hidden, FingerPose pose)
        {
            if (hidden == Vector4.zero)
            {
                return;
            }

            // The bends as read, before any finger takes another's: 4 fingers by 3 joints.
            Span<float> read = stackalloc float[4 * FingerPose.JointCount];
            for (int finger = 0; finger < 4; finger++)
            {
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    read[(finger * FingerPose.JointCount) + joint] = pose.Bend(Finger.Index + finger, joint);
                }
            }

            for (int finger = 0; finger < 4; finger++)
            {
                if (hidden[finger] <= 0f)
                {
                    continue;
                }

                float total = 0f;
                for (int other = 0; other < 4; other++)
                {
                    total += other == finger ? 0f : (1f - hidden[other]) * Nearness(finger, other);
                }

                if (total < 1e-4f)
                {
                    continue;
                }

                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    float seen = 0f;
                    for (int other = 0; other < 4; other++)
                    {
                        seen += other == finger ? 0f : (1f - hidden[other]) * Nearness(finger, other) * read[(other * FingerPose.JointCount) + joint];
                    }

                    pose.SetBend(Finger.Index + finger, joint, Mathf.Lerp(read[(finger * FingerPose.JointCount) + joint], seen / total, hidden[finger]));
                }
            }
        }

        private static float Nearness(int finger, int other)
        {
            int apart = Mathf.Abs(finger - other);
            return apart == 1 ? 1f : apart == 2 ? 0.25f : 0.0625f;
        }

        // How far a nearer finger hides the joint: fully within half the reach, not from one and a half.
        private static float Covered(HandPose hand, int joint, int finger, float reach)
        {
            float covered = 0f;
            for (int other = 0; other < 4; other++)
            {
                int first = (int)HandJoint.IndexMcp + (other * 4);
                for (int near = first + 1; other != finger && near < first + 4; near++)
                {
                    if (hand.Positions[near].z > hand.Positions[joint].z)
                    {
                        float apart = Vector2.Distance(hand.ImagePositions[joint], hand.ImagePositions[near]);
                        covered = Mathf.Max(covered, Mathf.InverseLerp(reach * (1f + HiddenSoftness), reach * (1f - HiddenSoftness), apart));
                    }
                }
            }

            return covered;
        }

        /// <summary>
        /// Where the whole thumb (<paramref name="thumb"/>, from its base to its tip) points in the avatar
        /// root's space. A model's thumb rests in its own direction, and only following its bend pointed it at
        /// the face in half of a heart, where the user's points down (the user's report, 2026-10-30). In root
        /// space and not in the palm, because the shown palm can differ from the tracked one: 30° on those
        /// recordings, which kept the thumb above level while the tracked one was below. With the hands
        /// touching each other (<paramref name="touching"/>, 0 to 1), the thumb keeps only its direction
        /// across and up, as the camera saw it: in a two-handed heart the thumbs are guessed behind the
        /// fingers, and read pointing back into the body by 0.3 to 0.8 (unlike each other), which hid them
        /// behind the hands where the heart's point should be (the user's report and recording "1215ハート",
        /// 2026-12-15). Pure.
        /// </summary>
        public static Vector3 ThumbDirection(Vector3 thumb, bool mirror, float touching = 0f)
        {
            Vector3 direction = thumb.normalized;
            var seen = new Vector3(direction.x, direction.y, direction.z * (1f - Mathf.Clamp01(touching)));
            direction = seen.sqrMagnitude > 1e-8f ? seen.normalized : direction;
            return mirror ? new Vector3(-direction.x, direction.y, direction.z) : direction;
        }

        /// <summary>
        /// Which way the thumb curls as the camera sees it, across and up in the avatar root's space: from where its
        /// first bone points to where its last one does, at right angles to the whole thumb. Its length is how far
        /// that can be told, none while the thumb is straight within <see cref="CurlFrom"/> and fully from
        /// <see cref="CurlFully"/>. The joints bend across the model's palm otherwise, which depends on how the thumb
        /// was turned to point: in the hearts of the user's recording "ハート_親指" (2026-12-31) the person's thumbs went
        /// from 10° above level at the base to 45° below at the tip, and the avatar's from 25° below to 15° above,
        /// so the heart had a flat bottom instead of a point. Used for touching hands, whose thumbs lie across the
        /// view. Pure.
        /// </summary>
        public static Vector3 ThumbCurl(IReadOnlyList<Vector2> image, float aspect, bool mirror)
        {
            int cmc = (int)HandJoint.ThumbCmc;

            // The image's x runs the way a mirroring avatar's root does, and its y runs down.
            var scale = new Vector2(mirror ? aspect : -aspect, -1f);
            Vector2 first = Vector2.Scale(image[cmc + 1] - image[cmc], scale).normalized;
            Vector2 last = Vector2.Scale(image[cmc + 3] - image[cmc + 2], scale).normalized;
            Vector2 whole = Vector2.Scale(image[cmc + 3] - image[cmc], scale).normalized;
            Vector2 turn = last - first;
            Vector2 across = turn - (whole * Vector2.Dot(turn, whole));
            float share = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CurlFrom, CurlFully, Vector2.Angle(first, last)));
            return across.sqrMagnitude < 1e-8f ? Vector3.zero : (Vector3)(across.normalized * share);
        }

        /// <summary>How far a thumb bends in the image, in degrees from its first bone to its last, before its curl counts, and from where it counts fully (<see cref="ThumbCurl"/>).</summary>
        public const float CurlFrom = 10f;
        public const float CurlFully = 25f;

        /// <summary>
        /// How far the person's thumbs meet, 0 to 1: the hands touch each other (<see cref="HandPose.Touching"/>)
        /// and the thumbs' tips are within <see cref="ThumbsMeetPalms"/> of a palm of each other across and up,
        /// not from <see cref="ThumbsApartPalms"/>. In the hearts of the user's recordings the tracked thumb
        /// tips stayed 0.8–1.6 palms apart while the person's touched (the user's report, 2026-12-16). Pure.
        /// </summary>
        public static float ThumbsMeet(HandPose left, HandPose right)
        {
            float touching = HandPose.Touching(left, right);
            if (touching <= 0f)
            {
                return 0f;
            }

            float palm = (Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]) + Vector3.Distance(right[HandJoint.Wrist], right[HandJoint.MiddleMcp])) * 0.5f;
            Vector3 apart = left[HandJoint.ThumbTip] - right[HandJoint.ThumbTip];
            float palms = new Vector2(apart.x, apart.y).magnitude / palm;
            return touching * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ThumbsApartPalms, ThumbsMeetPalms, palms));
        }

        /// <summary>How near the thumb tips are, in palms across and up, for the thumbs to meet fully, and from where not at all (<see cref="ThumbsMeet"/>).</summary>
        public const float ThumbsMeetPalms = 1.6f;
        public const float ThumbsApartPalms = 2.5f;

        /// <summary>
        /// How far the person's index and middle fingertips meet, 0 to 1: the hands touch each other
        /// (<see cref="HandPose.Touching"/>) and the nearer of those pairs is within <see cref="TipsMeetPalms"/>
        /// of a palm across and up, not from <see cref="TipsApartPalms"/>. In the hearts of the user's
        /// recordings the tracked index tips stayed 0.2–0.6 palms apart while the person's touched ("1215" and
        /// "1216", 2026-12-16). The two pairs are met together (<see cref="Tips"/>): they were as near as each
        /// other, and meeting whichever was nearer switched between them 20–40 times in a recording. In the camera's
        /// image they meet within <see cref="ImageTipsMeetPalms"/>, not from <see cref="ImageTipsApartPalms"/>, and the
        /// larger counts: in hearts beside the face the tracked tips were more than a palm apart while the image
        /// had them 0.1 of one apart, so the avatar's fingers did not reach each other (recording "ハート２",
        /// 2027-01-01). Pure.
        /// </summary>
        public static float TipsMeet(HandPose left, HandPose right)
        {
            float touching = HandPose.Touching(left, right);
            if (touching <= 0f)
            {
                return 0f;
            }

            float palm = (Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]) + Vector3.Distance(right[HandJoint.Wrist], right[HandJoint.MiddleMcp])) * 0.5f;
            float index = Across(left[HandJoint.IndexTip] - right[HandJoint.IndexTip]);
            float middle = Across(left[HandJoint.MiddleTip] - right[HandJoint.MiddleTip]);
            float palms = Mathf.Min(index, middle) / palm;
            float tracked = Mathf.InverseLerp(TipsApartPalms, TipsMeetPalms, palms);
            float seen = ImageTipsApart(left.ImagePositions, right.ImagePositions, HandPose.ImageAspect) is float image
                ? Mathf.InverseLerp(ImageTipsApartPalms, ImageTipsMeetPalms, image)
                : 0f;
            return touching * Mathf.SmoothStep(0f, 1f, Mathf.Max(tracked, seen));
        }

        /// <summary>
        /// How far apart the nearer of the index and the middle fingertips are in the camera's image, in the hands'
        /// palms there; null when the palms have no length there. Pure.
        /// </summary>
        private static float? ImageTipsApart(IReadOnlyList<Vector2> left, IReadOnlyList<Vector2> right, float aspect)
        {
            float Length(Vector2 a, Vector2 b) => Vector2.Scale(a - b, new Vector2(aspect, 1f)).magnitude;
            float palm = (Length(left[(int)HandJoint.MiddleMcp], left[(int)HandJoint.Wrist]) + Length(right[(int)HandJoint.MiddleMcp], right[(int)HandJoint.Wrist])) * 0.5f;
            return palm < 1e-6f
                ? (float?)null
                : Mathf.Min(Length(left[(int)HandJoint.IndexTip], right[(int)HandJoint.IndexTip]), Length(left[(int)HandJoint.MiddleTip], right[(int)HandJoint.MiddleTip])) / palm;
        }

        /// <summary>As <see cref="TipsMeetPalms"/> and <see cref="TipsApartPalms"/>, in the camera's image, which reads the tips' distance better.</summary>
        public const float ImageTipsMeetPalms = 0.3f;
        public const float ImageTipsApartPalms = 0.6f;

        /// <summary>
        /// The middle of the index and middle fingertips of <paramref name="side"/>'s hand (<see cref="Tip"/>),
        /// where touching hands meet; null when the model lacks the bones. Pure.
        /// </summary>
        public static Vector3? Tips(AvatarBodyShape shape, in FingerRest rest, ArmSide side, Vector3 wrist, Quaternion hand, FingerPose pose)
        {
            return Tip(shape, rest, side, wrist, hand, pose, Finger.Index) is Vector3 index
                && Tip(shape, rest, side, wrist, hand, pose, Finger.Middle) is Vector3 middle
                ? (index + middle) * 0.5f
                : (Vector3?)null;
        }

        /// <summary>How near the index or middle fingertips are, in palms across and up, to meet fully, and from where not at all (<see cref="TipsMeet"/>).</summary>
        public const float TipsMeetPalms = 0.6f;
        public const float TipsApartPalms = 1f;

        private static float Across(Vector3 apart)
        {
            return new Vector2(apart.x, apart.y).magnitude;
        }

        /// <summary>
        /// Where the person's thumb tip is from their index fingertip, across and up in the avatar root's
        /// space (reflected in a mirror), in palms (the wrist to the middle finger's base); null when
        /// <paramref name="hand"/> is not usable. The depth is left out: it is the poorly seen part. As far as
        /// <paramref name="seen"/> (0 to 1) it is read in the camera's image instead, in the palm's length there: in the
        /// user's hearts the tips were 0.65–0.73 palms apart in the image and 0.46–0.51 in the tracked positions,
        /// which closed the hearts (recording "ハート２", 2027-01-01). Pure.
        /// </summary>
        public static Vector2? ThumbFromIndex(HandPose hand, bool mirror, float seen = 0f)
        {
            if (hand == null || !hand.IsUsable)
            {
                return null;
            }

            float palm = Vector3.Distance(hand[HandJoint.Wrist], hand[HandJoint.MiddleMcp]);
            if (palm < 1e-6f)
            {
                return null;
            }

            Vector3 apart = (hand[HandJoint.ThumbTip] - hand[HandJoint.IndexTip]) / palm;
            var tracked = new Vector2(mirror ? -apart.x : apart.x, apart.y);
            var scale = new Vector2(mirror ? HandPose.ImageAspect : -HandPose.ImageAspect, -1f);
            Vector2[] image = hand.ImagePositions;
            float imagePalm = Vector2.Scale(image[(int)HandJoint.MiddleMcp] - image[(int)HandJoint.Wrist], scale).magnitude;
            return seen <= 0f || imagePalm < 1e-6f
                ? tracked
                : Vector2.Lerp(tracked, Vector2.Scale(image[(int)HandJoint.ThumbTip] - image[(int)HandJoint.IndexTip], scale) / imagePalm, seen);
        }

        /// <summary>
        /// Where the two thumbs' tips go: <paramref name="left"/> and <paramref name="right"/>, drawn to their
        /// middle as far as <paramref name="meet"/>. The targets are where the person's thumb tips are from
        /// their index fingertips (<see cref="ThumbFromIndex"/>, <see cref="ThumbTarget"/>): pointed as tracked
        /// from the model's own hands, the thumbs of the user's hearts came out 20–50° off where the person's
        /// were, seen from the index fingertips, and a heart tilted to one side came out upright (recording
        /// "1216", 2026-12-17). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) TargetsMeeting(Vector3 left, Vector3 right, float meet)
        {
            Vector3 middle = (left + right) * 0.5f;
            float share = Mathf.Clamp01(meet);
            return (Vector3.Lerp(left, middle, share), Vector3.Lerp(right, middle, share));
        }

        /// <summary>
        /// The place both thumbs' tips reach at once: thumbs from <paramref name="leftBase"/> and
        /// <paramref name="rightBase"/>, <paramref name="leftLength"/> and <paramref name="rightLength"/> long, of all
        /// the places where they can meet the one about as high as <paramref name="wanted"/>. Sent to a place at another
        /// distance than their length, two thumbs ran past it and crossed, or fell short of it and stayed apart (the
        /// user's report, 2027-01-01). Length left over at that height goes toward the viewer (+Z of the root), as far
        /// as <see cref="ThumbsReachFront"/>: turned down instead, it drew the heart out long and pointed (the user's
        /// report, 2027-01-01). Bases too far apart give the place between them that both are pointed at. Near the line
        /// between the bases either side is about as near, and the side away from <paramref name="index"/>, the index
        /// fingertips, is taken, as in a heart; from one side to the other the place passes over the line, so the
        /// thumbs do not jump. Pure.
        /// </summary>
        public static Vector3 ThumbsReach(Vector3 leftBase, float leftLength, Vector3 rightBase, float rightLength, Vector3 wanted, Vector3 index)
        {
            Vector3 between = rightBase - leftBase;
            float apart = between.magnitude;
            if (apart < 1e-6f || leftLength <= 0f || rightLength <= 0f)
            {
                return wanted;
            }

            // Two spheres about the bases cut each other in a circle about the line between them.
            Vector3 along = between / apart;
            float at = Mathf.Clamp(((apart * apart) + (leftLength * leftLength) - (rightLength * rightLength)) / (2f * apart), -leftLength, leftLength);
            float radius = Mathf.Sqrt((leftLength * leftLength) - (at * at));
            Vector3 center = leftBase + (along * at);
            float length = (leftLength + rightLength) * 0.5f;
            Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
            Vector3 down = Vector3.Cross(along, front);
            float side = Vector3.Dot(Vector3.ProjectOnPlane(center - index, along).normalized, down) * length * ThumbsReachAway;
            float height = Vector3.Dot(wanted - center, down);
            float toSide = Mathf.Clamp((height + side) / (length * ThumbsReachClear), -1f, 1f);
            float most = Mathf.Min(radius, length * ThumbsReachFront);
            float least = Mathf.Sqrt((radius * radius) - (most * most));

            // Turned about the line evenly with the height: at the height itself, the tips would dash to the front as
            // the wanted place comes up from the lowest one.
            float turned = Mathf.Lerp(Mathf.Atan2(least, most), Mathf.PI * 0.5f, Mathf.InverseLerp(least, radius, Mathf.Abs(height)));
            float off = Mathf.Sign(toSide) * Mathf.SmoothStep(0f, 1f, Mathf.Abs(toSide)) * radius * Mathf.Sin(turned);
            return center + (down * off) + (front * Mathf.Min(most, Mathf.Sqrt(Mathf.Max(0f, (radius * radius) - (off * off)))));
        }

        /// <summary>How far toward the viewer two thumbs meet from the line between their bases at most, in thumb lengths (<see cref="ThumbsReach"/>): thumbs turned about 25° from across.</summary>
        public const float ThumbsReachFront = 0.4f;

        /// <summary>How far past the line between the thumbs' bases toward the index fingertips, in thumb lengths, the wanted place is where <see cref="ThumbsReach"/> changes sides.</summary>
        public const float ThumbsReachAway = 0.4f;

        /// <summary>How far from there, in thumb lengths, it goes fully to its side.</summary>
        public const float ThumbsReachClear = 0.25f;

        /// <summary>
        /// How much more to bend a finger's middle joint, in degrees, for its tip to move <paramref name="by"/>, when a
        /// degree more moves it <paramref name="perDegree"/> (both along the same line): at most
        /// <see cref="MostMeetBend"/> either way, and little where bending hardly moves the tip that way, so it never
        /// swings. Pure.
        /// </summary>
        public static float MeetBend(float by, float perDegree, float palm)
        {
            float least = palm * LeastMeetMove;
            float bend = by * perDegree / ((perDegree * perDegree) + (least * least));
            return MostMeetBend * (float)System.Math.Tanh(bend / MostMeetBend);
        }

        /// <summary>The most a finger bends or straightens to meet the other hand's (<see cref="MeetBend"/>), in degrees.</summary>
        public const float MostMeetBend = 8f;

        /// <summary>
        /// <paramref name="to"/>, but never further from <paramref name="from"/> than <paramref name="most"/>: a place
        /// much nearer is kept, and further ones come ever closer to the limit, so nothing switches there. Pure.
        /// </summary>
        public static Vector3 Near(Vector3 from, Vector3 to, float most)
        {
            float far = Vector3.Distance(from, to);
            return far < 1e-6f || most <= 0f ? from : from + ((to - from) * (most * (float)System.Math.Tanh(far / most) / far));
        }

        /// <summary>
        /// The most a touching thumb's tip goes from where the person's is (<see cref="ThumbTarget"/>) to meet the
        /// other, in palms (<see cref="Near"/>).
        /// </summary>
        public const float MostThumbMove = 0.6f;

        /// <summary>
        /// <paramref name="from"/> after <paramref name="elapsed"/> seconds of following <paramref name="to"/>, about
        /// two thirds of the way in <paramref name="seconds"/>, and there once within <see cref="SettledBend"/>. Pure.
        /// </summary>
        public static float FollowedBend(float from, float to, float elapsed, float seconds)
        {
            float at = Mathf.Lerp(to, from, Mathf.Exp(-elapsed / seconds));
            return Mathf.Abs(at - to) < SettledBend ? to : at;
        }

        /// <summary>Closer than this, in degrees, a followed bend is where it is going (<see cref="FollowedBend"/>).</summary>
        public const float SettledBend = 0.01f;

        /// <summary>Below about this much movement of the tip per degree, in palms, a bend is not used to meet (<see cref="MeetBend"/>).</summary>
        public const float LeastMeetMove = 0.002f;

        /// <summary>
        /// Where a thumb's tip goes, from the index fingertip at <paramref name="index"/> toward
        /// <paramref name="apart"/> (where the person's is, scaled to the model): on that line, as far along as a
        /// thumb from <paramref name="thumbBase"/>, <paramref name="length"/> long, ends, or passes nearest where the
        /// line is out of reach, but at most <see cref="ThumbTargetShrink"/> nearer or <see cref="ThumbTargetStretch"/>
        /// further, as shares of the person's distance. The model's index fingers are long for its thumbs, so at the person's distance the thumb tips
        /// of the user's hearts fell 1–3 cm short (recording "1216", 2026-12-17). A thumb keeps its length, so sent to
        /// a target nearer than its end it ran past: the thumbs of the user's hearts crossed below, and the
        /// hearts had flat bottoms (recording "ハート２", 2027-01-01). Along the line the thumb keeps the person's
        /// direction from the index fingertip, and nothing switches, so the thumb does not jump. Pure.
        /// </summary>
        public static Vector3 ThumbTarget(Vector3 thumbBase, float length, Vector3 index, Vector3 apart)
        {
            float far = apart.magnitude;
            if (far < 1e-6f || length <= 0f)
            {
                return index + apart;
            }

            // |index + s * along - thumbBase| = length, for the further s along the line from the index fingertip.
            Vector3 along = apart / far;
            Vector3 from = index - thumbBase;
            float b = Vector3.Dot(from, along);
            float s = Mathf.Sqrt(Mathf.Max(0f, (b * b) - from.sqrMagnitude + (length * length))) - b;
            return index + (along * Mathf.Clamp(s, far * (1f - ThumbTargetShrink), far * (1f + ThumbTargetStretch)));
        }

        /// <summary>How much further from the index fingertip than the person's a thumb's tip may go, as a share of the person's distance (<see cref="ThumbTarget"/>); a thumb pinching the index finger stays on it.</summary>
        public const float ThumbTargetStretch = 0.4f;

        /// <summary>How much nearer it may go: little, as a short thumb drawn up to where it reaches closed the heart of an avatar with small hands.</summary>
        public const float ThumbTargetShrink = 0.1f;

        /// <summary>
        /// The two thumbs' directions turned toward each other by <paramref name="weight"/>: each from its
        /// base (<paramref name="leftBase"/>, <paramref name="rightBase"/>) toward the middle of where their
        /// tips, <paramref name="length"/> out, would be. The model's hands are placed by the arms, so their
        /// thumbs, pointing as tracked, came out a palm apart at the bottom of a heart. Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) Meeting(Vector3 leftBase, Vector3 leftDirection, Vector3 rightBase, Vector3 rightDirection, float length, float weight)
        {
            if (weight <= 0f || leftDirection.sqrMagnitude < 1e-8f || rightDirection.sqrMagnitude < 1e-8f)
            {
                return (leftDirection, rightDirection);
            }

            Vector3 middle = (leftBase + (leftDirection.normalized * length) + rightBase + (rightDirection.normalized * length)) * 0.5f;
            Vector3 left = middle - leftBase;
            Vector3 right = middle - rightBase;
            return (
                left.sqrMagnitude < 1e-8f ? leftDirection : Vector3.Slerp(leftDirection.normalized, left.normalized, weight),
                right.sqrMagnitude < 1e-8f ? rightDirection : Vector3.Slerp(rightDirection.normalized, right.normalized, weight));
        }

        /// <summary>
        /// Where <paramref name="side"/>'s thumb starts on the model posed by <paramref name="body"/>, in the
        /// root's space, and how far its tip reaches from there (its bones' length and a third more for the
        /// last bone's end); null when the model lacks the bones. Pure.
        /// </summary>
        public static (Vector3 Base, float Length)? Thumb(AvatarBodyShape shape, BodyTarget body, ArmSide side)
        {
            AvatarBone first = Bone(side, Finger.Thumb, 0);
            AvatarBone last = Bone(side, Finger.Thumb, FingerPose.JointCount - 1);
            if (shape == null || !shape.Has(first) || !shape.Has(last) || !(HandRetargeting.WristAt(shape, body, side) is Vector3 wrist))
            {
                return null;
            }

            Vector3 at = wrist + (body[side.Hand] * (shape.Rest(first) - shape.Rest(side.HandBone)));
            float length = Vector3.Distance(shape.Rest(first), shape.Rest(last)) * 4f / 3f;
            return (at, length);
        }

        /// <summary>
        /// The thumb's bends at its middle and end joints as the camera sees them, in degrees: the angles
        /// between its bones in the image (<paramref name="image"/>, shares of the image's width and height,
        /// <paramref name="aspect"/> its width over its height). With the hands touching each other the thumbs
        /// are shown at least this bent: in a two-handed heart the thumbs lie across the camera's view, and
        /// tracking read them nearly straight in depth (6–14° and 12–28°) while they bent 25–40° and 12–42°
        /// in the image, their tips turning down to the heart's point (recording "1218", 2026-12-18), so the
        /// thumbs showed straight and the user found the hearts hard to see. Pure.
        /// </summary>
        public static (float Middle, float End) SeenThumbBends(IReadOnlyList<Vector2> image, float aspect)
        {
            int cmc = (int)HandJoint.ThumbCmc;
            return (SeenBend(image, aspect, cmc, cmc + 1, cmc + 2), SeenBend(image, aspect, cmc + 1, cmc + 2, cmc + 3));
        }

        /// <summary>
        /// The bend at joint <paramref name="at"/> between the bones from <paramref name="from"/> and to
        /// <paramref name="to"/>, in degrees, as the camera sees it (<paramref name="image"/>, shares of the
        /// image's width and height, <paramref name="aspect"/> its width over its height). While the hands
        /// touch each other the little finger's middle joint reads at least this (weighed by how far they
        /// touch): in the hearts of recording "1218" (2026-12-18) one hand's little finger read 19–26° there
        /// in depth, its end joint 40–72°, while it bent 38–59° in the image, and it showed 7–20° where the
        /// ring and middle fingers showed 25–30°; the user found the little finger not bending enough. The
        /// other fingers read alike in depth and in the image there. They follow the little finger where it
        /// is seen and they are not (<see cref="FollowSeenFingers"/>), so it bends further only after that:
        /// before it did, the index and middle fingers of the still heart on "1215" curled 30–40° more. It bends
        /// no further than the ring finger: the image read it up to 60° past the ring finger there. Pure.
        /// </summary>
        public static float SeenBend(IReadOnlyList<Vector2> image, float aspect, int from, int at, int to)
        {
            Vector2 a = image[from];
            Vector2 b = image[at];
            Vector2 c = image[to];
            var scale = new Vector2(aspect, 1f);
            return Vector2.Angle(Vector2.Scale(b - a, scale), Vector2.Scale(c - b, scale));
        }

        // The turn in the image at joint `at`, in degrees, signed by its side (as SeenBend, which is its size).
        private static float SeenTurn(IReadOnlyList<Vector2> image, float aspect, int from, int at, int to)
        {
            var scale = new Vector2(aspect, 1f);
            return Vector2.SignedAngle(Vector2.Scale(image[at] - image[from], scale), Vector2.Scale(image[to] - image[at], scale));
        }

        /// <summary>The bend shown for a bend read: past <paramref name="open"/>, scaled by <paramref name="gain"/>, from 0 to <paramref name="max"/>. Pure.</summary>
        public static float Shown(float read, float open, float gain, float max)
        {
            return Mathf.Clamp((read - open) * gain, 0f, max);
        }

        /// <summary>
        /// How tucked in the thumb is, 0 to 1: how far its tip (<paramref name="tipFromIndexBase"/>) reaches
        /// across the palm from the index finger's base, from <see cref="TuckFrom"/> to <see cref="TuckFull"/>
        /// of the palm's width (<paramref name="thumbward"/>, from the little finger's base to the index
        /// finger's). Pure.
        /// </summary>
        public static float Tuck(Vector3 tipFromIndexBase, Vector3 thumbward)
        {
            float width = thumbward.magnitude;
            return width < 1e-6f ? 0f : Mathf.InverseLerp(TuckFrom, TuckFull, -Vector3.Dot(tipFromIndexBase, thumbward) / (width * width));
        }

        /// <summary>
        /// How much the thumb's tip lies against the curled fingers, 0 to 1: its distance to the nearest
        /// middle or end joint of the four fingers, from <see cref="OffFingers"/> to <see cref="OnFingers"/>
        /// of the palm's length. Pure.
        /// </summary>
        public static float OnTheFingers(HandPose hand)
        {
            float palm = Vector3.Distance(hand[HandJoint.Wrist], hand[HandJoint.MiddleMcp]);
            if (palm < 1e-6f)
            {
                return 1f;
            }

            Vector3 tip = hand[HandJoint.ThumbTip];
            float nearest = float.MaxValue;
            for (int finger = 0; finger < 4; finger++)
            {
                int first = (int)HandJoint.IndexMcp + (finger * 4);
                nearest = Mathf.Min(nearest, Mathf.Min(Vector3.Distance(tip, hand.Positions[first + 1]), Vector3.Distance(tip, hand.Positions[first + 2])));
            }

            return Mathf.InverseLerp(OffFingers, OnFingers, nearest / palm);
        }

        /// <summary>How far a finger's first bone (<paramref name="proximal"/>) bends from its metacarpal toward the palm, in degrees. Pure.</summary>
        public static float BaseBend(Vector3 metacarpal, Vector3 proximal, Vector3 back)
        {
            Vector3 along = metacarpal.normalized;
            Vector3 up = Vector3.ProjectOnPlane(back, along).normalized;
            return Mathf.Atan2(-Vector3.Dot(proximal, up), Vector3.Dot(proximal, along)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// How far <paramref name="finger"/> points toward the thumb from <paramref name="palm"/>, the line from
        /// the wrist to the middle finger's knuckle, in degrees within the plane of <paramref name="normal"/>. One
        /// line for all four fingers, so the angles between them are those seen; from each finger's own
        /// metacarpal, which already fan out 40°, they say nothing without that fan, and a model's fingers rest
        /// differently from its metacarpals. Pure.
        /// </summary>
        public static float Fan(Vector3 palm, Vector3 thumbward, Vector3 normal, Vector3 finger)
        {
            Vector3 along = Vector3.ProjectOnPlane(palm, normal).normalized;
            Vector3 side = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(thumbward, normal), along).normalized;
            return Mathf.Atan2(Vector3.Dot(finger, side), Mathf.Abs(Vector3.Dot(finger, along))) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Where the person's four fingers point in the palm (<see cref="Fan"/>), index to little, each within
        /// <see cref="MaxSpread"/> of its own metacarpal: as the camera sees them as far as the palm faces it,
        /// as depth misreads turned the index finger of a flat hand 10–15° toward the little finger in the
        /// user's recording "てのひら" (2027-01-01), and in the tracked positions otherwise. Pure.
        /// </summary>
        public static Vector4 Fans(HandPose hand, Vector3 back)
        {
            Vector2 palm = InImage(hand, (int)HandJoint.MiddleMcp) - InImage(hand, (int)HandJoint.Wrist);
            float seen = palm.sqrMagnitude < 1e-8f ? 0f : FacesCamera(back);
            Vector4 fans = Vector4.zero;
            for (int finger = 0; finger < 4; finger++)
            {
                int first = (int)HandJoint.IndexMcp + (finger * 4);
                float tracked = FanWithin(hand[HandJoint.Wrist], hand[HandJoint.IndexMcp], hand[HandJoint.MiddleMcp], hand[HandJoint.LittleMcp], back, hand.Positions[first], hand.Positions[first + 1]);
                float image = seen <= 0f
                    ? tracked
                    : FanWithin(InImage(hand, (int)HandJoint.Wrist), InImage(hand, (int)HandJoint.IndexMcp), InImage(hand, (int)HandJoint.MiddleMcp), InImage(hand, (int)HandJoint.LittleMcp), Vector3.forward, InImage(hand, first), InImage(hand, first + 1));
                fans[finger] = Mathf.Lerp(tracked, image, seen);
            }

            return fans;
        }

        /// <summary>How far the palm or the back of a hand, whose normal is <paramref name="back"/>, faces the camera, 0 to 1. Pure.</summary>
        public static float FacesCamera(Vector3 back)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FacesCameraFrom, FacesCameraFully, Mathf.Abs(back.normalized.z)));
        }

        private static Vector2 InImage(HandPose hand, int joint)
        {
            return Vector2.Scale(hand.ImagePositions[joint], new Vector2(HandPose.ImageAspect, 1f));
        }

        // Where the finger from knuckle to next points in the palm, within MaxSpread of its metacarpal.
        private static float FanWithin(Vector3 wrist, Vector3 index, Vector3 middle, Vector3 little, Vector3 normal, Vector3 knuckle, Vector3 next)
        {
            Vector3 palm = middle - wrist;
            Vector3 thumbward = index - little;
            float metacarpal = Fan(palm, thumbward, normal, knuckle - wrist);
            return Mathf.Clamp(Fan(palm, thumbward, normal, next - knuckle), metacarpal - MaxSpread, metacarpal + MaxSpread);
        }

        /// <summary>
        /// Writes the root-space rotations of one hand's 15 finger bones into <paramref name="into"/>, in
        /// the order of <see cref="Bone"/> (finger, then joint): each joint turned by <paramref name="pose"/>'s
        /// angles about <paramref name="rest"/>'s axes, on <paramref name="hand"/>, the hand's root-space rotation.
        /// </summary>
        public static void Rotations(in FingerRest rest, Quaternion hand, FingerPose pose, Quaternion[] into)
        {
            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                Quaternion chain = hand;
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    // In the reference pose every bone's rotation is identity, so a joint's turn about an axis
                    // of the reference pose follows its parent's.
                    chain *= Turn(rest, chain, pose, pose.ThumbDirection, finger, joint);
                    into[((int)finger * FingerPose.JointCount) + joint] = chain;
                }
            }
        }

        /// <summary>
        /// Where the tip of <paramref name="side"/>'s <paramref name="finger"/> is, in the root's space, on
        /// the hand at <paramref name="wrist"/> turned by <paramref name="hand"/> with its fingers posed by
        /// <paramref name="pose"/> as <see cref="Rotations"/> turns them: the last bone reaches past its joint
        /// as far as <see cref="LastBoneShare"/> of the bone before; null when the model lacks the bones. Pure.
        /// </summary>
        public static Vector3? Tip(AvatarBodyShape shape, in FingerRest rest, ArmSide side, Vector3 wrist, Quaternion hand, FingerPose pose, Finger finger)
        {
            return Tip(shape, rest, side, wrist, hand, pose, pose.ThumbDirection, finger);
        }

        /// <summary>
        /// The thumb's direction (<see cref="FingerPose.ThumbDirection"/>, the root's space) turned from
        /// <paramref name="direction"/>, as far as <paramref name="aim"/>, so the tip of <paramref name="side"/>'s
        /// thumb, posed by <paramref name="pose"/> on the hand at <paramref name="wrist"/> turned by
        /// <paramref name="hand"/>, points at <paramref name="target"/> from the thumb's base. The direction
        /// turns the thumb's first bone, and its joints bent 20–30° beyond took the tip that far off where the
        /// bone pointed, so the tip found is turned onto the target <see cref="ThumbTowardSteps"/> times. Pure.
        /// </summary>
        public static Vector3 ThumbToward(AvatarBodyShape shape, in FingerRest rest, ArmSide side, Vector3 wrist, Quaternion hand, FingerPose pose, Vector3 direction, Vector3 target, float aim)
        {
            if (aim <= 0f || direction.sqrMagnitude < 1e-8f || shape == null || !shape.Has(side.HandBone) || !shape.Has(Bone(side, Finger.Thumb, 0)))
            {
                return direction;
            }

            Vector3 thumbBase = wrist + (hand * (shape.Rest(Bone(side, Finger.Thumb, 0)) - shape.Rest(side.HandBone)));
            Vector3 toward = target - thumbBase;
            Vector3 aimed = direction.normalized;
            for (int i = 0; i < ThumbTowardSteps; i++)
            {
                if (!(Tip(shape, rest, side, wrist, hand, pose, aimed, Finger.Thumb) is Vector3 tip) || toward.sqrMagnitude < 1e-8f || (tip - thumbBase).sqrMagnitude < 1e-8f)
                {
                    return direction;
                }

                aimed = Quaternion.FromToRotation(tip - thumbBase, toward) * aimed;
            }

            return Vector3.Slerp(direction.normalized, aimed, Mathf.Clamp01(aim));
        }

        /// <summary>
        /// How many times <see cref="ThumbToward"/> turns the tip it finds onto the target: turning the first
        /// bone also rolls the bent joints beyond it, so each turn leaves part of the error.
        /// </summary>
        public const int ThumbTowardSteps = 4;

        private static Vector3? Tip(AvatarBodyShape shape, in FingerRest rest, ArmSide side, Vector3 wrist, Quaternion hand, FingerPose pose, Vector3 thumbDirection, Finger finger)
        {
            if (shape == null || !shape.Has(side.HandBone))
            {
                return null;
            }

            for (int joint = 0; joint < FingerPose.JointCount; joint++)
            {
                if (!shape.Has(Bone(side, finger, joint)))
                {
                    return null;
                }
            }

            Vector3 at = wrist + (hand * (shape.Rest(Bone(side, finger, 0)) - shape.Rest(side.HandBone)));
            Quaternion chain = hand;
            Vector3 bone = Vector3.zero;
            for (int joint = 0; joint < FingerPose.JointCount; joint++)
            {
                chain *= Turn(rest, chain, pose, thumbDirection, finger, joint);
                bone = joint < FingerPose.JointCount - 1
                    ? shape.Rest(Bone(side, finger, joint + 1)) - shape.Rest(Bone(side, finger, joint))
                    : bone * LastBoneShare;
                at += chain * bone;
            }

            return at;
        }

        /// <summary>How far a finger's last bone reaches past its joint, as a share of the bone before it (<see cref="Tip"/>).</summary>
        public const float LastBoneShare = 0.8f;

        // One joint's turn in its parent's frame: the fingers bend into the palm, and the thumb across it,
        // toward the little finger, or the way the person's curls. parent is the root-space rotation of the bone before,
        // which is the hand for the first joint.
        private static Quaternion Turn(in FingerRest rest, Quaternion parent, FingerPose pose, Vector3 thumbDirection, Finger finger, int joint)
        {
            Vector3 direction = rest.Direction(finger, joint);
            Vector3 toward = finger == Finger.Thumb ? -rest.Thumbward : -rest.Back;
            Quaternion turn = Quaternion.AngleAxis(pose.Bend(finger, joint), Axis(direction, toward));
            if (joint == 0 && finger == Finger.Thumb && thumbDirection.sqrMagnitude > 1e-4f)
            {
                // The turn is in the hand's frame, and the direction is in the root's.
                Quaternion aim = Quaternion.FromToRotation(direction, Quaternion.Inverse(parent) * thumbDirection);
                turn = Quaternion.Slerp(Quaternion.identity, aim, pose.ThumbAim / 100f) * turn;
            }

            Vector3 curl = pose.ThumbCurl;
            if (joint > 0 && finger == Finger.Thumb && curl.sqrMagnitude > 1e-6f)
            {
                // The joints bend another way instead of the base rolling, which would twist the skin around it.
                Quaternion curled = Quaternion.AngleAxis(pose.Bend(finger, joint), Axis(direction, Quaternion.Inverse(parent) * curl));
                turn = Quaternion.Slerp(turn, curled, curl.magnitude);
            }

            if (joint == 0 && finger != Finger.Thumb)
            {
                turn = Quaternion.AngleAxis(pose.Spread(finger), Axis(direction, rest.Thumbward)) * turn;
            }

            return turn;
        }

        /// <summary>The axis about which a positive angle turns <paramref name="direction"/> toward <paramref name="toward"/>.</summary>
        private static Vector3 Axis(Vector3 direction, Vector3 toward)
        {
            Vector3 axis = Vector3.Cross(direction, toward);
            return axis.sqrMagnitude < 1e-12f ? Vector3.up : axis.normalized;
        }
    }

    /// <summary>
    /// One hand of the model in the reference pose (avatar detailed design 7.5): where each finger bone
    /// points, which way the back of the hand faces, and which way is toward the thumb, in the avatar root's
    /// space. From the bone positions measured at load; a typical hand for what the model lacks.
    /// </summary>
    public readonly struct FingerRest
    {
        private readonly Vector3[] _directions;

        private FingerRest(Vector3[] directions, Vector3 back, Vector3 thumbward, Vector4 fans)
        {
            _directions = directions;
            Back = back;
            Thumbward = thumbward;
            Fans = fans;
        }

        /// <summary>Out of the back of the hand.</summary>
        public Vector3 Back { get; }

        /// <summary>Across the hand toward the thumb, at right angles to <see cref="Back"/>.</summary>
        public Vector3 Thumbward { get; }

        /// <summary>Where the four fingers point in the palm, index to little, in degrees toward the thumb (<see cref="FingerRetargeting.Fan"/>).</summary>
        public Vector4 Fans { get; }

        /// <summary>Where the bone of <paramref name="finger"/>'s <paramref name="joint"/>th joint points.</summary>
        public Vector3 Direction(Finger finger, int joint)
        {
            return _directions[((int)finger * FingerPose.JointCount) + joint];
        }

        /// <summary>
        /// <paramref name="side"/>'s hand of the model measured in <paramref name="shape"/>; a typical hand
        /// (palm down, fingers out to the side, the thumb forward) where it is null or lacks the bones. Pure.
        /// </summary>
        public static FingerRest Of(AvatarBodyShape shape, ArmSide side)
        {
            bool left = side.IsLeft;
            Vector3 along = left ? Vector3.left : Vector3.right;
            Vector3 thumbward = Vector3.forward;
            if (Has(shape, side.HandBone) && Has(shape, Bone(side, Finger.Middle)) && Has(shape, Bone(side, Finger.Index)) && Has(shape, Bone(side, Finger.Little)))
            {
                along = (shape.Rest(Bone(side, Finger.Middle)) - shape.Rest(side.HandBone)).normalized;
                thumbward = shape.Rest(Bone(side, Finger.Index)) - shape.Rest(Bone(side, Finger.Little));
            }

            // The thumb is in front on both hands, so their backs are on opposite sides of along × thumbward.
            Vector3 back = (left ? Vector3.Cross(along, thumbward) : Vector3.Cross(thumbward, along)).normalized;
            thumbward = Vector3.ProjectOnPlane(thumbward, back).normalized;
            Vector3 thumb = (along + thumbward - (back * 0.3f)).normalized;

            var directions = new Vector3[FingerPose.FingerCount * FingerPose.JointCount];
            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                Vector3 typical = finger == Finger.Thumb ? thumb : along;
                Vector3 previous = typical;
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    // A bone points to the next joint; the last, without one, keeps the one before's direction.
                    AvatarBone bone = FingerRetargeting.Bone(side, finger, joint);
                    Vector3 direction = previous;
                    if (joint < FingerPose.JointCount - 1 && Has(shape, bone) && Has(shape, bone + 1))
                    {
                        Vector3 toNext = shape.Rest(bone + 1) - shape.Rest(bone);
                        direction = toNext.sqrMagnitude > 1e-10f ? toNext.normalized : previous;
                    }

                    directions[((int)finger * FingerPose.JointCount) + joint] = direction;
                    previous = direction;
                }
            }

            Vector4 fans = Vector4.zero;
            for (int finger = 0; finger < 4; finger++)
            {
                fans[finger] = FingerRetargeting.Fan(along, thumbward, back, directions[(finger + 1) * FingerPose.JointCount]);
            }

            return new FingerRest(directions, back, thumbward, fans);
        }

        private static AvatarBone Bone(ArmSide side, Finger finger)
        {
            return FingerRetargeting.Bone(side, finger, 0);
        }

        private static bool Has(AvatarBodyShape shape, AvatarBone bone)
        {
            return shape != null && shape.Has(bone);
        }
    }
}
