using System;

namespace VirtualVessel.Tracking.Processing
{
    /// <summary>
    /// One Euro parameters for each kind of value at a <see cref="SmoothingLevel"/> (tracking detailed
    /// design 8.2). Beta depends on the unit, so angles, positions, and face values each have their own.
    /// </summary>
    /// <remarks>
    /// The angle values come from synthetic motion with 2° noise at 30 samples per second, averaged
    /// over 20 noise seeds (OneEuroComparisonTests): the balanced set is as steady as the prototype's
    /// 30-frame average when still (0.088° against 0.097° per frame) with 66 ms lag instead of 483 ms.
    /// The steady set is steadier with 99 ms, the quick one follows closer with 56 ms. Positions scale
    /// beta by 1 cm ≈ 2° at arm length; face values are kept fast so blinks survive. Positions and face
    /// values are provisional until they are tuned on recorded camera data (tracking detailed design 17).
    /// The levels step from the balanced set past the steady one by the same ratio per level, half the
    /// ratio between the two, so the steady set would be level 9 and the balanced one 11; the user chose
    /// stability over lag, and the standard 5 lags about 260 ms on recorded arms (2026-10-24). The face
    /// stops at the steady set, so blinks and the mouth keep up at every level.
    /// </remarks>
    public readonly struct SmoothingProfile
    {
        private SmoothingProfile(OneEuroParameters angle, OneEuroParameters position, OneEuroParameters face)
        {
            Angle = angle;
            Position = position;
            Face = face;
        }

        /// <summary>For rotations, in degrees.</summary>
        public OneEuroParameters Angle { get; }

        /// <summary>
        /// For the palm: <see cref="Angle"/>, but never steadier than <see cref="MinPalmCutoff"/> while still, its speed
        /// smoothed at <see cref="PalmSpeedCutoff"/>, catching up when it lags behind (<see cref="RotationFilter"/>). A
        /// wave turns the palm back and forth, so its signed speed cancels: on the user's recording of a wave
        /// (2026-12-20, about 2.7 waves a second, the palm turning about 93° as seen from the front) the standard
        /// level kept 38° of it and lagged 30° on average; catching up 0.5 Hz a degree from 15° to 60° kept 83°.
        /// The palm still lagged its observations by about 0.14 s on the user's 10 recordings, and the user asked for
        /// the hands to keep up (2026-12-24): catching up 1 Hz a degree from 8°, with the speed and the lag followed
        /// at 3 Hz, the palm lagged 0.08 s, and moved about its 0.5 s mean by 1.44° where the person held it, against
        /// 1.51° before (tracking detailed design 8.2).
        /// </summary>
        public OneEuroParameters Palm => new OneEuroParameters(Math.Max(Angle.MinCutoff, MinPalmCutoff), Angle.Beta, PalmSpeedCutoff, PalmCatchUp, PalmCatchUpFrom, PalmCatchUpMost);

        /// <summary>Hz per degree of lag, and the lags in degrees it counts from and up to (<see cref="Palm"/>).</summary>
        public const float PalmCatchUp = 1f;

        public const float PalmCatchUpFrom = 8f;

        public const float PalmCatchUpMost = 60f;

        /// <summary>
        /// Hz. The palm's cutoff while still: a palm held a little turned comes to it within a few seconds instead
        /// of staying up to <see cref="PalmCatchUpFrom"/> away.
        /// </summary>
        public const float MinPalmCutoff = 0.2f;

        /// <summary>Hz. How quickly the palm's speed and lag estimates follow it, so the catch-up starts within a tenth of a second.</summary>
        public const float PalmSpeedCutoff = 3f;

        /// <summary>For positions, in meters.</summary>
        public OneEuroParameters Position { get; }

        /// <summary>
        /// For the joints of the body and of each hand, smoothed together (<see cref="LinkedPositionFilter"/>):
        /// <see cref="Position"/> with <see cref="JointsBetaShare"/> of its beta.
        /// </summary>
        public OneEuroParameters Joints => new OneEuroParameters(Position.MinCutoff, Position.Beta * JointsBetaShare, Position.DerivativeCutoff);

        /// <summary>
        /// Joints smoothed together take the speed of the fastest one, in all three axes, which is faster
        /// than one joint's along one axis; half the beta keeps each level's lag on the user's recordings
        /// (383 ms at level 1 on "1024不自然解消用", as with a filter per joint and axis) and steadies the
        /// arms a little more (2026-10-24, tracking detailed design 8.2).
        /// </summary>
        public const float JointsBetaShare = 0.5f;

        /// <summary>
        /// For each hand's joints: <see cref="Joints"/>, but never steadier than <see cref="MinHandCutoff"/>
        /// while still. Fingers change shape by a few centimeters, too slowly to raise the cutoff, so at the
        /// steady levels the hand's shape barely followed: on the user's recording made for the hands, the
        /// thumb tucked into a rock-paper-scissors fist for over a second was never seen tucked at level 1
        /// (0.003 Hz while still), and fingers stayed bent in an open hand (2026-10-25). Only the fingers' angles
        /// come from these positions; the palm and the arm have their own filters.
        /// </summary>
        public OneEuroParameters Hands => new OneEuroParameters(Math.Max(Joints.MinCutoff, MinHandCutoff), Joints.Beta, Joints.DerivativeCutoff);

        /// <summary>
        /// Hz. On the same recording the tucked thumb was seen in 121 of 128 observations at 2 Hz (87 at 0.5,
        /// 108 at 1), 0.07 s late. At 2 Hz the fingers still lagged their observations by about 0.14 s on the
        /// user's 10 recordings, and the user asked for the hands to keep up (2026-12-24): at 12 Hz the joints
        /// are smoothed only lightly (the fingers lagged 0.04 s less), and the avatar steadies their angles where they
        /// hold still instead (avatar detailed design 7.5).
        /// </summary>
        public const float MinHandCutoff = 12f;

        /// <summary>For face values and gaze, 0 to 1.</summary>
        public OneEuroParameters Face { get; }

        private static readonly SmoothingProfile s_steady = new SmoothingProfile(
            new OneEuroParameters(0.05f, 0.003f),
            new OneEuroParameters(0.05f, 0.6f),
            new OneEuroParameters(0.5f, 0.5f));

        private static readonly SmoothingProfile s_balanced = new SmoothingProfile(
            new OneEuroParameters(0.1f, 0.005f),
            new OneEuroParameters(0.1f, 1f),
            new OneEuroParameters(1f, 1f));

        private static readonly SmoothingProfile s_quick = new SmoothingProfile(
            new OneEuroParameters(0.2f, 0.01f),
            new OneEuroParameters(0.2f, 2f),
            new OneEuroParameters(2f, 2f));

        // Where the measured sets would sit on the levels, past the quickest one.
        private const int SteadyLevel = 9;
        private const int BalancedLevel = 11;

        /// <summary>The measured sets, for tests of the filters themselves.</summary>
        public static SmoothingProfile Steady => s_steady;

        public static SmoothingProfile Balanced => s_balanced;

        public static SmoothingProfile Quick => s_quick;

        /// <summary>
        /// The parameters of <paramref name="level"/>, kept within the levels: geometric steps from the
        /// balanced set toward and past the steady one, two levels for the ratio between them; the face no
        /// further than the steady set. Pure.
        /// </summary>
        public static SmoothingProfile For(int level)
        {
            level = SmoothingLevel.Clamp(level);
            float steps = (BalancedLevel - level) / 2f;
            float faceSteps = Math.Min(steps, (BalancedLevel - SteadyLevel) / 2f);
            return new SmoothingProfile(
                Step(s_balanced.Angle, s_steady.Angle, steps),
                Step(s_balanced.Position, s_steady.Position, steps),
                Step(s_balanced.Face, s_steady.Face, faceSteps));
        }

        private static OneEuroParameters Step(OneEuroParameters from, OneEuroParameters to, float steps)
        {
            return new OneEuroParameters(
                from.MinCutoff * (float)Math.Pow(to.MinCutoff / from.MinCutoff, steps),
                from.Beta * (float)Math.Pow(to.Beta / from.Beta, steps),
                from.DerivativeCutoff);
        }
    }
}
