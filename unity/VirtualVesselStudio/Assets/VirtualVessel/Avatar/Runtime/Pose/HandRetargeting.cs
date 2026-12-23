using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The hand's turn and the forearm's twist from the tracked palm (avatar detailed design 7.1, 7.7). The
    /// palm's twist about the forearm is measured from neutral, as with the thumb up when the forearm
    /// points forward from an arm at the side, by the line across the palm (from the little finger's side
    /// to the thumb's): bending the wrist up and down turns the hand about that line, so only the twist
    /// turns it about the forearm. The
    /// forearm and wrist turn at most a quarter turn either way from there, and a twist past that is left
    /// out. The shoulder is not turned: turning it for the rest on straight arms twisted the upper arm's
    /// sleeve far more than it looked like the person's (the user's screen recording, 2026-10-24). Pure.
    /// </summary>
    public static class HandRetargeting
    {
        /// <summary>
        /// The share of the forearm's twist its bone takes; the hand takes the rest at the wrist. Models
        /// without twist bones turn the whole forearm mesh with its bone, so all of it at the forearm wrings
        /// the elbow, and all of it at the hand wrings the wrist.
        /// </summary>
        public const float ForearmTwistShare = 0.5f;

        /// <summary>How far the forearm turns either way from neutral, in degrees.</summary>
        public const float ForearmReachDegrees = 90f;

        /// <summary>
        /// Where a reading of the twist wraps, in degrees from neutral toward pronation: a palm turned
        /// further is read as turned the other way (supination). Turning the palm up on an arm held out is
        /// common; turning it far down is not, and palms folded in front of the chest read up to about
        /// 115° of pronation on the user's recordings.
        /// </summary>
        public const float WrapDegrees = 150f;

        /// <summary>
        /// How much of the line across the palm must lie across the forearm (the sine of the angle between
        /// them) for its twist to be read at all, and fully. Only a wrist bent sideways far past what it can
        /// moves that line toward the forearm. Read from the back of the hand, bending the wrist up and down
        /// moved the reading: on the user's recording of wrist snaps (2026-12-13) it jumped by more than 10°
        /// in a frame 27 times where the wrist was bent 60-90°, against 7 times read across the palm, and
        /// twisted the forearm by up to 81° in a frame.
        /// </summary>
        public const float TwistSeenFrom = 0.2f;
        public const float TwistSeenFully = 0.5f;

        /// <summary>
        /// How far past the wrap a twist read on from the last frame's is still taken the same way round, in
        /// degrees (<see cref="ReadOn"/>); over it the twist the forearm takes folds back to the one the
        /// reading has taken the other way round, so the hand does not jump where it is (<see cref="Split"/>).
        /// Read afresh each frame and faded toward neutral before the wrap, a palm turning near the wrap moved
        /// the hand three times as far: on the user's recordings (2026-12-24) palms turned down past 120°
        /// and back, and their hands jumped by more than 30° in a frame 64 times. Simulated on the same
        /// recordings, the twist moved by 15° more than the palm in a frame 107 times read afresh, 29 held to
        /// the ends of the reach past a wrap 60° on, and 22 folded back over 120°.
        /// </summary>
        public const float FollowPastWrapDegrees = 120f;

        /// <summary>
        /// The most a hand bends from its forearm, in degrees. A wrist bends about 80° down and 70° up; past
        /// that the forearm is placed wrong or late: a hand found again as the person raised their hands
        /// pointed up while the forearm still hung, bent 145° for a quarter of a second (the user's recording,
        /// 2026-12-16). Bends past 100° were 0.1% of the frames on the user's recordings, and the recording
        /// of wrist snaps bent 97° at its 99th percentile.
        /// </summary>
        public const float MaxWristBendDegrees = 100f;

        /// <summary>
        /// From what bend of the palm from its forearm, in degrees, the hand follows the forearm instead, and
        /// fully from what bend. Which way a hand bent back along its forearm leans cannot be told from its
        /// direction, so held to <see cref="MaxWristBendDegrees"/> it leaned one way in a frame and the other
        /// in the next: hands found again before their hanging forearms jumped by up to 175° in a frame 13
        /// times on the user's recordings (2026-12-24), bent 150-178° as read.
        /// </summary>
        public const float FollowForearmFromDegrees = 130f;
        public const float FollowForearmFullyDegrees = 170f;

        /// <summary>
        /// <paramref name="hand"/> (a root-space rotation whose fingers point along it times
        /// <paramref name="rest"/>) turned toward <paramref name="forearm"/> as far as it bends from it past
        /// <paramref name="max"/> degrees. Pure.
        /// </summary>
        public static Quaternion WithinBend(Quaternion hand, Vector3 forearm, Vector3 rest, float max)
        {
            Vector3 fingers = hand * rest;
            float bend = Vector3.Angle(forearm, fingers);
            if (bend <= max || bend < 1e-3f)
            {
                return hand;
            }

            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fingers, forearm), (bend - max) / bend) * hand;
        }

        /// <summary>
        /// The most the fingers of touching hands lean toward or away from the camera to meet
        /// (<see cref="FingertipsMeet"/>): the sine of the angle, 64°.
        /// </summary>
        public const float MaxMeetingLean = 0.9f;

        /// <summary>
        /// Where <paramref name="side"/>'s wrist (its hand bone) is on the model posed by <paramref name="body"/>,
        /// in the root's space; null when the model lacks the bones. Pure.
        /// </summary>
        public static Vector3? WristAt(AvatarBodyShape shape, BodyTarget body, ArmSide side)
        {
            if (shape == null || !shape.Has(AvatarBone.Hips) || !shape.Has(side.HandBone))
            {
                return null;
            }

            return new PoseChain(shape.Rest(AvatarBone.Hips))
                .Then(shape, AvatarBone.Spine, body[UpperBodyBone.Spine])
                .Then(shape, AvatarBone.Chest, body[UpperBodyBone.Chest])
                .Then(shape, AvatarBone.UpperChest, body[UpperBodyBone.UpperChest])
                .Then(shape, side.ShoulderBone, body[side.Shoulder])
                .Then(shape, side.UpperArmBone, body[side.UpperArm])
                .Then(shape, side.LowerArmBone, body[side.LowerArm])
                .Then(shape, side.HandBone, body[side.Hand])
                .At;
        }

        /// <summary>
        /// How far the model's hands reach to where touching hands meet: from the wrist to the index finger's
        /// end joint, on the left hand, or the right without it; 0 when the model has neither. Pure.
        /// </summary>
        public static float FingerReach(AvatarBodyShape shape)
        {
            foreach (ArmSide side in new[] { ArmSide.Left, ArmSide.Right })
            {
                AvatarBone end = FingerRetargeting.Bone(side, Finger.Index, FingerPose.JointCount - 1);
                if (shape != null && shape.Has(side.HandBone) && shape.Has(end))
                {
                    return Vector3.Distance(shape.Rest(side.HandBone), shape.Rest(end));
                }
            }

            return 0f;
        }

        /// <summary>
        /// The model's palm: from the hand bone to the middle finger's base, the mean of the hands that have
        /// them; 0 when neither does. Pure.
        /// </summary>
        public static float Palm(AvatarBodyShape shape)
        {
            float sum = 0f;
            int count = 0;
            foreach (ArmSide side in new[] { ArmSide.Left, ArmSide.Right })
            {
                AvatarBone middle = FingerRetargeting.Bone(side, Finger.Middle, 0);
                if (shape != null && shape.Has(side.HandBone) && shape.Has(middle))
                {
                    sum += Vector3.Distance(shape.Rest(side.HandBone), shape.Rest(middle));
                    count++;
                }
            }

            return count > 0 ? sum / count : 0f;
        }

        /// <summary>
        /// The two hands (root-space rotations, as <see cref="Apply"/> sets them) turned, as far as
        /// <paramref name="weight"/>, so their fingertips, <paramref name="reach"/> out from the wrists at
        /// <paramref name="leftWrist"/> and <paramref name="rightWrist"/>, come to the same depth (the
        /// root's Z, toward the camera), the mean of where the hands' own lean takes them; each keeps its
        /// direction across and up and its turn about the fingers. The model's wrists are placed by its arms,
        /// whose proportions differ from the person's: in a heart held turned they came out up to 7 cm apart
        /// in depth, and in one the other way round from the person's, so the hands, leaned as tracked,
        /// crossed instead of meeting (2026-12-16). Pure.
        /// </summary>
        public static (Quaternion Left, Quaternion Right) FingertipsMeet(Quaternion left, Quaternion right, Vector3 leftWrist, Vector3 rightWrist, float reach, float weight)
        {
            if (weight <= 0f || reach <= 1e-4f)
            {
                return (left, right);
            }

            Vector3 leftFingers = left * PoseRetargeting.RestDirection(true);
            Vector3 rightFingers = right * PoseRetargeting.RestDirection(false);
            float meet = (leftWrist.z + rightWrist.z + (reach * (leftFingers.z + rightFingers.z))) * 0.5f;
            Quaternion leftMet = Leaned(left, leftFingers, Mathf.Clamp((meet - leftWrist.z) / reach, -MaxMeetingLean, MaxMeetingLean));
            Quaternion rightMet = Leaned(right, rightFingers, Mathf.Clamp((meet - rightWrist.z) / reach, -MaxMeetingLean, MaxMeetingLean));
            return (Quaternion.Slerp(left, leftMet, weight), Quaternion.Slerp(right, rightMet, weight));
        }

        /// <summary>
        /// How far to move the left wrist (the right one moves the other way) so the fingertips at
        /// <paramref name="leftTip"/> and <paramref name="rightTip"/> (the root's space) meet, as far as
        /// <paramref name="weight"/>; each wrist moves at most <paramref name="most"/>. The model's wrists are
        /// placed by the arms and its fingers bent as tracked, and in front hearts its fingertips came out
        /// 1.5–4 cm apart, in turned ones 5–11 cm, where the person's touched (the user's report and
        /// recordings "1215" and "1216", 2026-12-16). Pure.
        /// </summary>
        public static Vector3 TipsTogether(Vector3 leftTip, Vector3 rightTip, float most, float weight)
        {
            if (weight <= 0f || most <= 0f)
            {
                return Vector3.zero;
            }

            return Vector3.ClampMagnitude((rightTip - leftTip) * (0.5f * Mathf.Min(weight, 1f)), most);
        }

        /// <summary>
        /// The most each wrist moves for touching fingertips to meet (<see cref="TipsTogether"/>), as a share of
        /// the reach from the wrist to the index finger's end joint.
        /// </summary>
        public const float MostTipsMove = 0.5f;

        /// <summary>
        /// How fast touching fingertips come to meet and part, in their weight (<see cref="TipsTogether"/>) per
        /// second. The person's tips in turned hearts went in and out of reach of meeting from one frame to
        /// the next, and met as read, the wrists went back and forth by up to 0.3 m more a second
        /// (recording "1216", 2026-12-17).
        /// </summary>
        public const float TipsMeetPerSecond = 4f;

        /// <summary>
        /// How far to turn a hand about the camera's axis (degrees, the root's Z, counterclockwise as the camera
        /// sees it), about its index fingertip, so its thumb tip lies the way from the index fingertip the
        /// person's does: from <paramref name="apart"/> (the model's, across and up) to
        /// <paramref name="person"/>, at most <paramref name="most"/> either way. 0 when either is too short to
        /// tell a direction (under <see cref="ThumbTurnFrom"/> of a palm for the person's). Pure.
        /// </summary>
        public static float ThumbTurn(Vector2 apart, Vector2 person, float most)
        {
            if (apart.sqrMagnitude < 1e-8f || person.magnitude < ThumbTurnFrom)
            {
                return 0f;
            }

            return Mathf.Clamp(Vector2.SignedAngle(apart, person), -most, most);
        }

        /// <summary>
        /// The most a hand of touching hands turns for its thumb (<see cref="ThumbTurn"/>), in degrees. The
        /// model's index fingers are long for its thumbs: with the index tips met in the user's hearts, the
        /// thumbs could not reach where the person's were from them, 20–50° off, and the user chose to turn
        /// the hands as far as they do not look unnatural (2026-12-17).
        /// </summary>
        public const float MaxThumbTurnDegrees = 25f;

        /// <summary>How far the person's thumb tip must be from their index fingertip, in palms, for its direction to count (<see cref="ThumbTurn"/>).</summary>
        public const float ThumbTurnFrom = 0.2f;

        /// <summary>
        /// A turn kept at <paramref name="held"/> while <paramref name="target"/> stays within
        /// <paramref name="band"/> of it, and dragged along by the target once it goes further, so it is that
        /// far behind; <paramref name="target"/> itself when nothing is held (NaN). Pure.
        /// </summary>
        public static float Held(float held, float target, float band)
        {
            if (float.IsNaN(held))
            {
                return target;
            }

            return Mathf.Clamp(held, target - band, target + band);
        }

        /// <summary>
        /// How far a hand's turn for its thumb (<see cref="ThumbTurn"/>) may come and go before the hand turns
        /// (<see cref="Held"/>), in degrees. The turn follows the shown thumb and the person's, which shake by a
        /// few degrees: turned as read, the hands moved while the person held a heart still (the user's report,
        /// 2026-12-17). Measuring the turn another way to steady it lost the heart's shape instead.
        /// </summary>
        public const float ThumbTurnHoldDegrees = 4f;

        /// <summary>
        /// How fast a hand's turn for its thumb may change, in degrees a second. The thumbs of touching hands
        /// are tracked poorly: in a heart the person held still, both thumbs' directions from the index tips
        /// went 60° the other way within 0.3 s and back (recording "1215", 2026-12-17). A heart is a held pose,
        /// so the turn may lag.
        /// </summary>
        public const float ThumbTurnPerSecond = 20f;

        /// <summary>
        /// A hand's turn for its thumb this frame, from the last (<paramref name="held"/>, NaN for none:
        /// <paramref name="target"/> itself) toward <paramref name="target"/>, held within
        /// <see cref="ThumbTurnHoldDegrees"/> (<see cref="Held"/>) and changed at most
        /// <see cref="ThumbTurnPerSecond"/> over <paramref name="elapsed"/> seconds. Pure.
        /// </summary>
        public static float HeldTurn(float held, float target, float elapsed)
        {
            if (float.IsNaN(held))
            {
                return target;
            }

            return Mathf.MoveTowards(held, Held(held, target, ThumbTurnHoldDegrees), ThumbTurnPerSecond * elapsed);
        }

        // The hand turned so its fingers lean by z along the root's Z, keeping their direction across and up.
        private static Quaternion Leaned(Quaternion hand, Vector3 fingers, float z)
        {
            var seen = new Vector2(fingers.x, fingers.y);
            if (seen.sqrMagnitude < 1e-12f)
            {
                return hand;
            }

            Vector2 across = seen.normalized * Mathf.Sqrt(Mathf.Max(0f, 1f - (z * z)));
            return Quaternion.FromToRotation(fingers, new Vector3(across.x, across.y, z)) * hand;
        }

        /// <summary>The person's hand that moves the avatar's <paramref name="side"/>: the other one in a mirror.</summary>
        public static HandPose PersonHand(TrackingFrame frame, ArmSide side, bool mirror)
        {
            return side.IsLeft != mirror ? frame.LeftHand : frame.RightHand;
        }

        /// <summary>
        /// The palm in the avatar root's space, fingers forward and the back of the hand up, from the
        /// person's <paramref name="hand"/>; reflected through X = 0 in a mirror. False when the hand is not seen.
        /// </summary>
        public static bool TryPalm(HandPose hand, bool mirror, out Quaternion palm)
        {
            palm = Quaternion.identity;
            if (hand == null || !hand.IsUsable)
            {
                return false;
            }

            Vector3 fingers = hand.PalmRotation * Vector3.forward;
            Vector3 back = hand.PalmRotation * Vector3.up;
            if (mirror)
            {
                fingers.x = -fingers.x;
                back.x = -back.x;
            }

            palm = Quaternion.LookRotation(fingers, back);
            return true;
        }

        /// <summary>
        /// <paramref name="palm"/> turned with a forearm going from <paramref name="forearmBefore"/> to
        /// <paramref name="forearmNow"/>, keeping its turn relative to the forearm. Pure.
        /// </summary>
        public static Quaternion Carried(Quaternion palm, Quaternion forearmBefore, Quaternion forearmNow)
        {
            return forearmNow * Quaternion.Inverse(forearmBefore) * palm;
        }

        /// <summary>
        /// Twists the forearm of <paramref name="side"/> in <paramref name="into"/> and turns its hand toward
        /// <paramref name="palm"/>, <paramref name="presence"/> of the way from following the forearm (0). The
        /// palm's twist is read on from <paramref name="lastTwist"/>, what this returned for the side last
        /// (NaN for none), so a palm turning on past the wrap keeps turning the same way round
        /// (<see cref="ReadTwist"/>). Returns this frame's reading; NaN when the hand is not shown, so it is
        /// read afresh when found again.
        /// </summary>
        public static float Apply(ArmSide side, Quaternion palm, float presence, BodyTarget into, float lastTwist = float.NaN)
        {
            bool left = side.IsLeft;
            Vector3 rest = PoseRetargeting.RestDirection(left);
            Quaternion lower = into[side.LowerArm];
            Vector3 lowerAxis = lower * rest;
            if (presence <= 0f)
            {
                into[side.Hand] = lower;
                return float.NaN;
            }

            // A twist that cannot be read fully is taken only as far as it can, and the hand left as the palm is.
            float read = ReadTwist(left, lower, palm, lastTwist, out float seen);
            (float forearm, float impossible) = seen > 0f ? Split(read) : (0f, 0f);
            forearm *= seen;
            impossible *= seen;

            // Supination turns the right arm (toward +X) negatively about it, and the left one positively.
            float sign = left ? 1f : -1f;
            Quaternion twisted = Quaternion.AngleAxis(forearm * ForearmTwistShare * presence * sign, lowerAxis) * lower;
            into[side.LowerArm] = twisted;

            Quaternion hand = Quaternion.AngleAxis(-impossible * sign, lowerAxis) * palm * Quaternion.Inverse(Quaternion.LookRotation(rest, Vector3.up));
            float bend = Vector3.Angle(lowerAxis, hand * rest);
            hand = WithinBend(hand, lowerAxis, rest, MaxWristBendDegrees);
            float shown = presence * Mathf.InverseLerp(FollowForearmFullyDegrees, FollowForearmFromDegrees, bend);
            into[side.Hand] = Quaternion.Slerp(twisted, hand, shown);
            return read;
        }

        /// <summary>
        /// The palm's twist about the forearm from neutral, in degrees, supination positive, read from
        /// <see cref="WrapDegrees"/> of pronation to 360° less that of supination, by the line across the
        /// palm, which the wrist's bend up and down leaves where it is. A hand turned until that line lies
        /// along the forearm has no twist to read, so the reading fades to neutral toward there
        /// (<see cref="TwistSeenFrom"/>, <see cref="TwistSeenFully"/>). Pure.
        /// </summary>
        public static float Twist(bool left, Quaternion lower, Quaternion palm)
        {
            float read = ReadTwist(left, lower, palm, float.NaN, out float seen);
            return seen > 0f ? read * seen : 0f;
        }

        /// <summary>
        /// The palm's twist as <see cref="Twist"/> reads it, before it fades, read on from
        /// <paramref name="last"/> (NaN for none, <see cref="ReadOn"/>); <paramref name="seen"/> is the share
        /// of it that can be read. With none of it, the last reading stays. Pure.
        /// </summary>
        public static float ReadTwist(bool left, Quaternion lower, Quaternion palm, float last, out float seen)
        {
            Vector3 rest = PoseRetargeting.RestDirection(left);
            Vector3 axis = lower * rest;

            // The palm's across (its X: fingers forward, back up) and the forearm's in the same frame, the
            // reference pose's palm laid along the forearm.
            Vector3 forearmAcross = Vector3.ProjectOnPlane(lower * (Quaternion.LookRotation(rest, Vector3.up) * Vector3.right), axis);
            Vector3 handAcross = Vector3.ProjectOnPlane(palm * Vector3.right, axis);
            seen = forearmAcross.sqrMagnitude < 1e-8f || handAcross.sqrMagnitude < 1e-8f
                ? 0f
                : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TwistSeenFrom, TwistSeenFully, handAcross.magnitude));
            if (seen <= 0f)
            {
                return last;
            }

            return ReadOn(Vector3.SignedAngle(forearmAcross, handAcross, axis) * (left ? 1f : -1f), last);
        }

        /// <summary>
        /// Which of the twists a whole turn apart a <paramref name="reading"/> (-180° to 180°) is: the one
        /// nearest <paramref name="last"/>, so a palm turning on past the wrap keeps turning the same way
        /// round, while that is within <see cref="FollowPastWrapDegrees"/> past the wrap; otherwise, and with
        /// no last (NaN), the one from <see cref="WrapDegrees"/> of pronation to 360° less that of supination.
        /// Pure.
        /// </summary>
        public static float ReadOn(float reading, float last)
        {
            float fromWrap = reading < -WrapDegrees ? reading + 360f : reading;
            if (float.IsNaN(last))
            {
                return fromWrap;
            }

            float near = last + Mathf.DeltaAngle(last, reading);
            return near >= -WrapDegrees - FollowPastWrapDegrees && near < 360f - WrapDegrees + FollowPastWrapDegrees ? near : fromWrap;
        }

        /// <summary>
        /// How a <paramref name="twist"/> (supination positive, as <see cref="ReadOn"/> reads it) is taken:
        /// the forearm's part within its reach, and the part past it, left out of the hand. Past the wrap the
        /// forearm's part folds back over <see cref="FollowPastWrapDegrees"/> to the one of the twist a whole
        /// turn the other way, where the reading is taken that way round, so it does not jump. Pure.
        /// </summary>
        public static (float Forearm, float Impossible) Split(float twist)
        {
            float reach = ForearmReachDegrees;
            float upper = 360f - WrapDegrees;
            float lower = -WrapDegrees;
            float forearm;
            if (twist >= upper)
            {
                float to = Mathf.Clamp(upper + FollowPastWrapDegrees - 360f, -reach, reach);
                forearm = Mathf.Lerp(reach, to, (twist - upper) / FollowPastWrapDegrees);
            }
            else if (twist < lower)
            {
                float to = Mathf.Clamp(lower - FollowPastWrapDegrees + 360f, -reach, reach);
                forearm = Mathf.Lerp(-reach, to, (lower - twist) / FollowPastWrapDegrees);
            }
            else
            {
                forearm = Mathf.Clamp(twist, -reach, reach);
            }

            return (forearm, twist - forearm);
        }
    }
}
