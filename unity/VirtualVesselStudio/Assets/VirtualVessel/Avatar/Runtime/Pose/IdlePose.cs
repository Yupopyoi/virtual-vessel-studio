using System;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The small movements of a person standing still that the avatar makes itself (avatar detailed design
    /// 7.9): breathing, the weight moving from foot to foot, and the hips following part of the torso's
    /// turn. Each is a function of the time alone, varied by smooth noise rather than random state, so the
    /// same time always gives the same pose. Pure.
    /// </summary>
    public static class IdlePose
    {
        /// <summary>The default amount of each movement; 0 stops it, and all at 0 hold the body still, as before this existed.</summary>
        public const float DefaultAmount = 1f;

        /// <summary>The largest amount the user may set.</summary>
        public const float MaxAmount = 2f;

        /// <summary>How far the chest leans back at the top of a breath, in degrees, at amount 1.</summary>
        public const float BreathChestDegrees = 1f;

        /// <summary>How far each shoulder rises at the top of a breath, in degrees, at amount 1.</summary>
        public const float BreathShoulderDegrees = 0.8f;

        /// <summary>How far the hips move sideways onto the standing foot, in meters for a typical avatar, at amount 1.</summary>
        public const float ShiftMeters = 0.01f;

        /// <summary>How far the hips tilt up on the standing side, in degrees, at amount 1.</summary>
        public const float ShiftTiltDegrees = 1.5f;

        /// <summary>How far the hips turn toward the standing side, in degrees, at amount 1.</summary>
        public const float ShiftTurnDegrees = 1f;

        /// <summary>The share of the torso's turn the hips follow at amount 1.</summary>
        public const float FollowShare = 0.1f;

        // About 15 breaths a minute, at rest; the rate drifts between about 3.4 and 4.8 seconds a breath.
        private const double BreathSeconds = 4.0;
        private const double BreathDriftSeconds = 23.0;
        private const double BreathDrift = 0.15;
        private const double BreathDepthSeconds = 31.0;

        // The weight moves once a slot, at a varying point in it, so moves are 6 to 12 seconds apart.
        private const double ShiftSlotSeconds = 9.0;
        private const double ShiftLatestStart = 3.0;
        private const double ShiftSeconds = 1.5;

        /// <summary>The amount within 0 to <see cref="MaxAmount"/>; a value that is not a number counts as the default.</summary>
        public static float Clamp(float amount)
        {
            return float.IsNaN(amount) ? DefaultAmount : Mathf.Clamp(amount, 0f, MaxAmount);
        }

        /// <summary>How far into a breath the chest is at <paramref name="seconds"/>, from 0 (out) to 1 (in).</summary>
        public static float Breath(double seconds)
        {
            // The phase only grows (its rate stays positive), so the drift never runs a breath backward.
            double phase = (seconds / BreathSeconds) + (BreathDrift * Math.Sin(2.0 * Math.PI * seconds / BreathDriftSeconds));
            double depth = 0.85 + (0.15 * Math.Sin(2.0 * Math.PI * seconds / BreathDepthSeconds));
            return (float)(depth * 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * phase)));
        }

        /// <summary>
        /// Which foot the weight is on at <paramref name="seconds"/>: toward 1 on the avatar's own right,
        /// toward -1 on its left, moving smoothly between them.
        /// </summary>
        public static float Weight(double seconds)
        {
            long slot = (long)Math.Floor(seconds / ShiftSlotSeconds);
            double start = (slot * ShiftSlotSeconds) + (ShiftLatestStart * Noise(slot, 1));
            double progress = Math.Min(1.0, Math.Max(0.0, (seconds - start) / ShiftSeconds));
            double eased = progress * progress * (3.0 - (2.0 * progress));
            return (float)(WeightOf(slot - 1) + ((WeightOf(slot) - WeightOf(slot - 1)) * eased));
        }

        /// <summary>
        /// The local turn breathing adds to <paramref name="bone"/>, on top of its tracked rotation;
        /// identity for a bone breathing leaves alone.
        /// </summary>
        /// <param name="hasUpperChest">Without the upper chest, the chest leans the whole way.</param>
        public static Quaternion Breathing(UpperBodyBone bone, float breath, float amount, bool hasUpperChest)
        {
            float chest = BreathChestDegrees * breath * amount;
            switch (bone)
            {
                // Turning about +X leans the bone forward, so leaning back on the breath in is negative.
                case UpperBodyBone.Chest:
                    return Quaternion.AngleAxis(-(hasUpperChest ? chest * 0.5f : chest), Vector3.right);
                case UpperBodyBone.UpperChest:
                    return Quaternion.AngleAxis(-chest * 0.5f, Vector3.right);

                // The left shoulder points to -X, so turning it about +Z lowers it; the right one mirrors it.
                case UpperBodyBone.LeftShoulder:
                    return Quaternion.AngleAxis(-BreathShoulderDegrees * breath * amount, Vector3.forward);
                case UpperBodyBone.RightShoulder:
                    return Quaternion.AngleAxis(BreathShoulderDegrees * breath * amount, Vector3.forward);
                default:
                    return Quaternion.identity;
            }
        }

        /// <summary>
        /// The hips' turn: the <paramref name="follow"/> amount of a share of <paramref name="torso"/> (the top of
        /// the torso's rotation), and the <paramref name="shift"/> amount of tilt and turn toward the foot
        /// <paramref name="weight"/> stands on.
        /// </summary>
        public static Quaternion HipsTurn(Quaternion torso, float weight, float shift, float follow)
        {
            Quaternion followed = Quaternion.Slerp(Quaternion.identity, torso, Mathf.Clamp01(FollowShare * follow));

            // Turning about +Z raises +X, the avatar's own right; turning about +Y turns its front to the right.
            Quaternion tilt = Quaternion.AngleAxis(ShiftTiltDegrees * weight * shift, Vector3.forward);
            Quaternion turn = Quaternion.AngleAxis(ShiftTurnDegrees * weight * shift, Vector3.up);
            return followed * turn * tilt;
        }

        /// <summary>How far the hips move sideways for an avatar <paramref name="height"/> meters tall.</summary>
        public static Vector3 HipsShift(float weight, float amount, float height)
        {
            return new Vector3(ShiftMeters * (height / AvatarBodyShape.TypicalHeight) * weight * amount, 0f, 0f);
        }

        /// <summary>The weight a slot ends on: sides take turns, each 60% to 100% of the way out.</summary>
        private static double WeightOf(long slot)
        {
            double side = (slot & 1) == 0 ? 1.0 : -1.0;
            return side * (0.6 + (0.4 * Noise(slot, 2)));
        }

        /// <summary>A value in [0, 1) that depends only on <paramref name="slot"/> and <paramref name="channel"/>.</summary>
        internal static double Noise(long slot, int channel)
        {
            unchecked
            {
                ulong x = ((ulong)slot * 0x9E3779B97F4A7C15UL) ^ ((ulong)channel * 0xBF58476D1CE4E5B9UL);
                x ^= x >> 30;
                x *= 0xBF58476D1CE4E5B9UL;
                x ^= x >> 27;
                x *= 0x94D049BB133111EBUL;
                x ^= x >> 31;
                return (x >> 11) * (1.0 / (1UL << 53));
            }
        }
    }
}
