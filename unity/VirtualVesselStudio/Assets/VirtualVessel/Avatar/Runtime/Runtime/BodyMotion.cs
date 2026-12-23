using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The avatar's upper body over time (avatar detailed design 7.2, 7.3, 8.4), as <see cref="FaceMotion"/>
    /// is for the face: every render frame it moves toward the newest observation over one observation
    /// interval. The torso and each arm are found and lost on their own: a lost arm holds, then, by the shape
    /// it was last seen in (<see cref="Lost"/>), keeps it or goes back to hanging from the torso, and fades
    /// back in when seen again.
    /// </summary>
    /// <remarks>
    /// The state lives here; the rotations are the pure <see cref="PoseRetargeting"/>, the timing
    /// <see cref="ObservationClock"/>. Buffers are reused, so a frame allocates nothing (CLAUDE.md 23).
    /// </remarks>
    public sealed class BodyMotion
    {
        /// <summary>How far from pointing down a lost arm's upper arm may be to be lowered as before.</summary>
        public const float LowerDegrees = 45f;

        /// <summary>How long a lost arm out to the side, up, or forward holds before it lowers.</summary>
        public const double SlowHoldSeconds = 2.0;

        /// <summary>How long such an arm takes to lower.</summary>
        public const double SlowFadeOutSeconds = 2.0;

        /// <summary>
        /// How long an arm found again takes to come back to the tracked one, in seconds; it starts and stops
        /// gently (<see cref="Compose"/>). Taken straight over 0.2 s, an arm raised into the camera image
        /// started at once and stopped dead: on the user's recordings (2026-12-24) the wrist moved 4-7 cm a
        /// frame up to its last frame of coming back and under 1 cm in the next. Eased, its fastest is about
        /// the same, and it is half way back 25 ms later.
        /// </summary>
        public const double ArmFadeInSeconds = 0.25;

        // Where a lost, bent arm's wrist keeps its shape, as shares of the shoulder width from the middle of
        // the shoulders (ArmPlacement.PersonWrist): on the user's recording (2026-12-08) folded wrists were
        // tracked up to 0.96 in front and from 0.35 below, and hands on the hips up to 1.45 across, while
        // fists held up in front were at the shoulders' height.
        private const float KeepAcross = 1.5f;
        private const float KeepBelow = 0.25f;
        private const float KeepDown = 1.8f;
        private const float KeepFront = 1.2f;
        private const float KeepBack = 0.8f;

        private readonly bool _hasUpperChest;
        private readonly float _armDownDegrees;
        private readonly BodyTarget _observed = new BodyTarget();
        private readonly BodyTarget _from = new BodyTarget();
        private readonly BodyTarget _to = new BodyTarget();
        private readonly BodyTarget _shown = new BodyTarget();
        private readonly ObservationClock _clock = new ObservationClock();
        private double _torsoSeenAt = double.NaN;
        private ArmTimes _leftTimes = ArmTimes.Never;
        private ArmTimes _rightTimes = ArmTimes.Never;

        /// <param name="hasUpperChest">Whether the model has an UpperChest (avatar detailed design 7.2).</param>
        /// <param name="armDownDegrees">How far a resting arm hangs below level.</param>
        public BodyMotion(bool hasUpperChest, float armDownDegrees = AvatarRestPose.DefaultArmDownDegrees)
        {
            _hasUpperChest = hasUpperChest;
            _armDownDegrees = armDownDegrees;
            Rest(Quaternion.identity, Current);
        }

        /// <summary>What the avatar's upper body shows this frame.</summary>
        public BodyTarget Current { get; } = new BodyTarget();

        /// <summary>How much of the tracked torso is shown: 1 tracked, 0 straight.</summary>
        public float TorsoPresence { get; private set; }

        /// <summary>
        /// How much of the tracked arm is shown, per the avatar's own side: the arm, 1 tracked, 0 hanging; the
        /// forearm's bend, 1 as tracked or kept, 0 straight along the upper arm, where it goes while the wrist
        /// is out of the camera image.
        /// </summary>
        public ArmPresence LeftArmPresence { get; private set; }

        public ArmPresence RightArmPresence { get; private set; }

        /// <param name="body">The tracked body this frame; null when there is no tracking.</param>
        /// <param name="now">Seconds on the clock of the body's timestamps.</param>
        public void Update(BodyPose body, bool mirror, double now)
        {
            float elapsed = _clock.Tick(now);

            bool usable = body != null && body.IsUsable;
            if (usable && _clock.IsNew(body.Timestamp))
            {
                Observe(body, mirror, now);
            }

            BodyTarget.Lerp(_from, _to, _clock.Progress(now), _shown);
            TorsoPresence = MotionTiming.NextPresence(TorsoPresence, usable && _to.TorsoSeen, LostFor(_torsoSeenAt, now, body), elapsed);
            LeftArmPresence = NextPresence(LeftArmPresence, usable, _to.LeftArm, _leftTimes, usable ? Lost(_to, ArmSide.Left, _to.LeftArm.BelowImage) : LostArm.Lower, now, body, elapsed);
            RightArmPresence = NextPresence(RightArmPresence, usable, _to.RightArm, _rightTimes, usable ? Lost(_to, ArmSide.Right, _to.RightArm.BelowImage) : LostArm.Lower, now, body, elapsed);
            Compose(_shown, TorsoPresence, LeftArmPresence, RightArmPresence, _armDownDegrees, Current);
        }

        /// <summary>
        /// How an arm goes while it is lost, from the shape it was last seen in, <paramref name="held"/>
        /// (avatar detailed design 8.4). Bent, with the hand below the shoulders and around the torso, as
        /// folded arms or hands on the hips, it keeps that shape: folded arms dip out of the camera image at
        /// its bottom while still folded (elbows on 42% of the frames, wrists on 63%, the user's recording,
        /// 2026-12-08), and lowering them dropped them and brought them back every second or two. Otherwise,
        /// hanging within <see cref="LowerDegrees"/> of down, or gone below the image
        /// (<paramref name="belowImage"/>: its elbow or wrist there), it goes on down, as an arm lowered out
        /// of the image does; out to the side, up, or forward, it holds longer and lowers slowly. Pure.
        /// </summary>
        public static LostArm Lost(BodyTarget held, ArmSide side, bool belowImage)
        {
            Quaternion fromTorso = Quaternion.Inverse(held.TorsoTop);
            Vector3 rest = PoseRetargeting.RestDirection(side.IsLeft);
            Vector3 upper = fromTorso * (held[side.UpperArm] * rest);
            Vector3 lower = fromTorso * (held[side.LowerArm] * rest);
            Vector3 wrist = ArmPlacement.PersonWrist(side.IsLeft, upper, lower);
            bool aroundTorso = Mathf.Abs(wrist.x) <= KeepAcross && wrist.y <= -KeepBelow && wrist.y >= -KeepDown && wrist.z <= KeepFront && wrist.z >= -KeepBack;
            if (aroundTorso && ArmPlacement.Bent(upper, lower) >= 0.5f)
            {
                return LostArm.Keep;
            }

            return belowImage || Vector3.Angle(upper, Vector3.down) <= LowerDegrees ? LostArm.Lower : LostArm.LowerSlowly;
        }

        /// <summary>One arm's presence after <paramref name="elapsed"/> seconds, from what was last seen of it and when. Pure.</summary>
        private static ArmPresence NextPresence(ArmPresence current, bool usable, ArmView seen, ArmTimes times, LostArm lost, double now, BodyPose body, float elapsed)
        {
            (double hold, double fade) = lost == LostArm.Keep
                ? (double.PositiveInfinity, MotionTiming.FadeOutSeconds)
                : lost == LostArm.LowerSlowly
                    ? (SlowHoldSeconds, SlowFadeOutSeconds)
                    : (MotionTiming.HoldSeconds, MotionTiming.FadeOutSeconds);
            return new ArmPresence(
                MotionTiming.NextPresence(current.Arm, usable && seen.Seen, LostFor(times.SeenAt, now, body), elapsed, hold, fade, ArmFadeInSeconds),
                MotionTiming.NextPresence(current.Forearm, usable && seen.WristInView, LostFor(times.WristInViewAt, now, body), elapsed, hold, fade, ArmFadeInSeconds));
        }

        /// <summary>
        /// What is shown from <paramref name="shown"/> and each region's presence: the torso turned that
        /// share of the way from straight, each arm from hanging from the torso as it is now, and each
        /// forearm from straight along that upper arm, eased by its presence so it starts and stops gently
        /// (<see cref="Eased"/>). Pure apart from writing the caller's buffer.
        /// </summary>
        public static void Compose(BodyTarget shown, float torso, ArmPresence leftArm, ArmPresence rightArm, float armDownDegrees, BodyTarget into)
        {
            into[UpperBodyBone.Spine] = Quaternion.Slerp(Quaternion.identity, shown[UpperBodyBone.Spine], torso);
            into[UpperBodyBone.Chest] = Quaternion.Slerp(Quaternion.identity, shown[UpperBodyBone.Chest], torso);
            into[UpperBodyBone.UpperChest] = Quaternion.Slerp(Quaternion.identity, shown[UpperBodyBone.UpperChest], torso);
            ComposeArm(shown, ArmSide.Left, leftArm, armDownDegrees, into);
            ComposeArm(shown, ArmSide.Right, rightArm, armDownDegrees, into);
            BodyTarget.CopySeen(shown, into);
        }

        /// <summary>How far an arm is shown from hanging, or a forearm from straight, at <paramref name="presence"/>: eased in and out. Pure.</summary>
        public static float Eased(float presence)
        {
            return Mathf.SmoothStep(0f, 1f, presence);
        }

        private static void ComposeArm(BodyTarget shown, ArmSide side, ArmPresence presence, float armDownDegrees, BodyTarget into)
        {
            Quaternion top = into.TorsoTop;
            Quaternion hanging = top * AvatarRestPose.UpperArm(side.IsLeft, armDownDegrees);
            float arm = Eased(presence.Arm);
            float forearm = Eased(presence.Forearm);
            Quaternion upper = Quaternion.Slerp(hanging, shown[side.UpperArm], arm);
            into[side.Shoulder] = Quaternion.Slerp(top, shown[side.Shoulder], arm);
            into[side.UpperArm] = upper;
            into[side.LowerArm] = Quaternion.Slerp(upper, Quaternion.Slerp(hanging, shown[side.LowerArm], arm), forearm);
            into[side.Hand] = Quaternion.Slerp(upper, Quaternion.Slerp(hanging, shown[side.Hand], arm), forearm);
        }

        private static double LostFor(double seenAt, double now, BodyPose body)
        {
            return body == null || double.IsNaN(seenAt) ? double.PositiveInfinity : now - seenAt;
        }

        /// <summary>Copies into <paramref name="observed"/> the bones of the parts it did not see from <paramref name="previous"/>.</summary>
        private static void KeepUnseen(BodyTarget previous, BodyTarget observed)
        {
            if (!observed.TorsoSeen)
            {
                observed[UpperBodyBone.Spine] = previous[UpperBodyBone.Spine];
                observed[UpperBodyBone.Chest] = previous[UpperBodyBone.Chest];
                observed[UpperBodyBone.UpperChest] = previous[UpperBodyBone.UpperChest];
            }

            KeepUnseenArm(previous, observed, ArmSide.Left);
            KeepUnseenArm(previous, observed, ArmSide.Right);
        }

        private static void KeepUnseenArm(BodyTarget previous, BodyTarget observed, ArmSide side)
        {
            ArmView seen = observed.Arm(side);
            UpperBodyBone upper = side.UpperArm;
            UpperBodyBone lower = side.LowerArm;
            if (!seen.Seen)
            {
                observed[side.Shoulder] = previous[side.Shoulder];
                observed[upper] = previous[upper];
                observed[lower] = previous[lower];
                observed[side.Hand] = previous[side.Hand];
            }
            else if (!seen.ForearmSeen)
            {
                // The wrist hidden: the upper arm follows the elbow, the forearm keeps its last bend.
                (Quaternion followed, Quaternion bent) = PoseRetargeting.WithoutWrist(side.IsLeft, observed[upper], previous[upper], previous[lower]);
                observed[upper] = followed;
                observed[lower] = bent;
                observed[side.Hand] = bent;
            }
        }

        private void Rest(Quaternion torso, BodyTarget into)
        {
            for (int i = 0; i < into.Rotations.Length; i++)
            {
                into.Rotations[i] = torso;
            }

            Quaternion left = torso * AvatarRestPose.UpperArm(true, _armDownDegrees);
            Quaternion right = torso * AvatarRestPose.UpperArm(false, _armDownDegrees);
            into[UpperBodyBone.LeftUpperArm] = left;
            into[UpperBodyBone.LeftLowerArm] = left;
            into[UpperBodyBone.LeftHand] = left;
            into[UpperBodyBone.RightUpperArm] = right;
            into[UpperBodyBone.RightLowerArm] = right;
            into[UpperBodyBone.RightHand] = right;
        }

        private void Observe(BodyPose body, bool mirror, double now)
        {
            PoseRetargeting.Retarget(body, mirror, _hasUpperChest, _armDownDegrees, _observed);
            if (_observed.TorsoSeen)
            {
                _torsoSeenAt = body.Timestamp;
            }

            _leftTimes = _leftTimes.Next(_observed.LeftArm, body.Timestamp);
            _rightTimes = _rightTimes.Next(_observed.RightArm, body.Timestamp);

            // Starting from nothing shown, there is no earlier pose to move from: begin at the observation
            // and let the presences fade it in.
            bool fresh = !_clock.HasObserved || (TorsoPresence <= 0f && LeftArmPresence.Arm <= 0f && RightArmPresence.Arm <= 0f);

            // A part this observation did not see keeps where it was last seen, so it holds while lost
            // instead of moving to the rest at once; the presence takes it back after the hold.
            if (!fresh)
            {
                KeepUnseen(_to, _observed);
            }

            if (!fresh && body.Status == TrackingStatus.LowConfidence)
            {
                // An unsure observation moves the body only part of the way (avatar detailed design 8.4).
                BodyTarget.Lerp(_to, _observed, body.Confidence, _observed);
            }

            _from.CopyFrom(fresh ? _observed : _shown);
            _to.CopyFrom(_observed);
            _clock.Arrive(fresh, body.Timestamp, now);
        }

        /// <summary>How a lost arm goes (<see cref="Lost"/>).</summary>
        public enum LostArm
        {
            /// <summary>Holds, then goes down to hanging: lowered out of the camera image.</summary>
            Lower,

            /// <summary>Keeps its shape while the body is tracked: folded, or a hand on the hips.</summary>
            Keep,

            /// <summary>Holds longer, then lowers slowly: out to the side, up, or forward.</summary>
            LowerSlowly,
        }

        /// <summary>How much of one tracked arm is shown: the arm from hanging, the forearm's bend from straight.</summary>
        public readonly struct ArmPresence
        {
            public ArmPresence(float arm, float forearm)
            {
                Arm = arm;
                Forearm = forearm;
            }

            public float Arm { get; }

            public float Forearm { get; }
        }

        /// <summary>When one arm, and its wrist in the camera image, were last seen; NaN for never.</summary>
        public readonly struct ArmTimes
        {
            public ArmTimes(double seenAt, double wristInViewAt)
            {
                SeenAt = seenAt;
                WristInViewAt = wristInViewAt;
            }

            public static ArmTimes Never => new ArmTimes(double.NaN, double.NaN);

            public double SeenAt { get; }

            public double WristInViewAt { get; }

            /// <summary>The times after an observation at <paramref name="time"/> that saw <paramref name="seen"/>. Pure.</summary>
            public ArmTimes Next(ArmView seen, double time)
            {
                return new ArmTimes(seen.Seen ? time : SeenAt, seen.WristInView ? time : WristInViewAt);
            }
        }
    }
}
