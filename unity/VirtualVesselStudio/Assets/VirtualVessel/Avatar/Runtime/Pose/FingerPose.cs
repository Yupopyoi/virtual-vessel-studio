using System;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>The fingers, in the order of the model's bones (thumb first).</summary>
    public enum Finger
    {
        Thumb,
        Index,
        Middle,
        Ring,
        Little,
    }

    /// <summary>
    /// One hand's finger angles, in degrees (avatar detailed design 7.5): per finger, the bend at its three
    /// joints from the hand out, toward the palm, and how far it is spread toward the thumb. For the thumb
    /// the first joint is the base (CMC), folding it across the palm. Reused every frame (CLAUDE.md 23).
    /// </summary>
    public sealed class FingerPose
    {
        public const int FingerCount = 5;
        public const int JointCount = 3;

        // Per finger: the three bends, then the spread.
        private const int Stride = JointCount + 1;

        /// <summary>A loosely closed hand, the rest when no hand is seen. Not to be written.</summary>
        public static readonly FingerPose Relaxed = CreateRelaxed();

        /// <summary>How many of <see cref="Values"/> are the fingers' angles, in degrees: the bends and spreads first.</summary>
        public const int AngleCount = FingerCount * Stride;

        // After the fingers: where the thumb points and which way it curls, x, y, z each, then how far it follows the first.
        private const int ThumbAt = AngleCount;
        private const int CurlAt = ThumbAt + 3;

        /// <summary>Where in <see cref="Values"/> <see cref="ThumbAim"/> is, the last.</summary>
        public const int AimAt = CurlAt + 3;

        public float[] Values { get; } = new float[AimAt + 1];

        /// <summary>Where the whole thumb points, in the avatar root's space; blended over time, so not always of unit length.</summary>
        public Vector3 ThumbDirection
        {
            get => new Vector3(Values[ThumbAt], Values[ThumbAt + 1], Values[ThumbAt + 2]);
            set
            {
                Values[ThumbAt] = value.x;
                Values[ThumbAt + 1] = value.y;
                Values[ThumbAt + 2] = value.z;
            }
        }

        /// <summary>
        /// Which way the thumb's middle and end joints bend, in the avatar root's space, its length how far they follow
        /// that, 0 to 1; zero bends them across the palm, as the model's own thumb does.
        /// </summary>
        public Vector3 ThumbCurl
        {
            get => new Vector3(Values[CurlAt], Values[CurlAt + 1], Values[CurlAt + 2]);
            set
            {
                Values[CurlAt] = value.x;
                Values[CurlAt + 1] = value.y;
                Values[CurlAt + 2] = value.z;
            }
        }

        /// <summary>How far the thumb's base follows that direction, in percent; 0 keeps the model's own direction.</summary>
        public float ThumbAim
        {
            get => Values[AimAt];
            set => Values[AimAt] = value;
        }

        public float Bend(Finger finger, int joint)
        {
            return Values[((int)finger * Stride) + joint];
        }

        public void SetBend(Finger finger, int joint, float degrees)
        {
            Values[((int)finger * Stride) + joint] = degrees;
        }

        public float Spread(Finger finger)
        {
            return Values[((int)finger * Stride) + JointCount];
        }

        public void SetSpread(Finger finger, float degrees)
        {
            Values[((int)finger * Stride) + JointCount] = degrees;
        }

        public void CopyFrom(FingerPose other)
        {
            Array.Copy(other.Values, Values, Values.Length);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> the pose <paramref name="t"/> of the way from
        /// <paramref name="from"/> to <paramref name="to"/>. <paramref name="into"/> may be either input. Pure
        /// apart from writing the caller's buffer.
        /// </summary>
        public static void Lerp(FingerPose from, FingerPose to, float t, FingerPose into)
        {
            t = Mathf.Clamp01(t);
            for (int i = 0; i < into.Values.Length; i++)
            {
                into.Values[i] = Mathf.Lerp(from.Values[i], to.Values[i], t);
            }
        }

        /// <summary>
        /// Writes into <paramref name="into"/> each angle of <paramref name="from"/> moved toward
        /// <paramref name="to"/> by at most <paramref name="maxDegrees"/>. <paramref name="into"/> may be
        /// either input. Pure apart from writing the caller's buffer.
        /// </summary>
        public static void MoveTowards(FingerPose from, FingerPose to, float maxDegrees, FingerPose into)
        {
            for (int i = 0; i < into.Values.Length; i++)
            {
                into.Values[i] = Mathf.MoveTowards(from.Values[i], to.Values[i], maxDegrees);
            }
        }

        private static FingerPose CreateRelaxed()
        {
            var pose = new FingerPose();
            pose.SetBend(Finger.Thumb, 0, 5f);
            pose.SetBend(Finger.Thumb, 1, 10f);
            pose.SetBend(Finger.Thumb, 2, 10f);
            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                pose.SetBend(finger, 0, 15f);
                pose.SetBend(finger, 1, 20f);
                pose.SetBend(finger, 2, 10f);
            }

            return pose;
        }
    }
}
