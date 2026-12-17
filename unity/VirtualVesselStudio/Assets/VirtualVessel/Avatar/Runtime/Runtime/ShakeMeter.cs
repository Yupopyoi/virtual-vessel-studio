using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// How much the shown avatar shakes while nearly still, per part, in millimeters (avatar detailed design
    /// 11): for each point, the RMS of its distance from the smooth path (a quadratic) through it over
    /// <see cref="ShakeMeter.HalfSpan"/> either side, over the last <see cref="ShakeMeter.Span"/>, where it moved under
    /// <see cref="ShakeMeter.StillSpeed"/> over that quarter of a second; NaN where the part could not be
    /// measured, or moved all the while.
    /// </summary>
    public readonly struct AvatarShake
    {
        public AvatarShake(float fingers, float wrists, float elbows, float feet, float head)
        {
            Fingers = fingers;
            Wrists = wrists;
            Elbows = elbows;
            Feet = feet;
            Head = head;
        }

        /// <summary>Nothing measured: no avatar on the stream, or not for long enough.</summary>
        public static AvatarShake None => new AvatarShake(float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);

        /// <summary>The ends of the thumbs, index, and middle fingers, the most of either hand.</summary>
        public float Fingers { get; }

        public float Wrists { get; }

        public float Elbows { get; }

        public float Feet { get; }

        public float Head { get; }

        /// <summary>The most of the parts measured; NaN when none was.</summary>
        public float Largest => MaxOf(MaxOf(MaxOf(MaxOf(Fingers, Wrists), Elbows), Feet), Head);

        /// <summary>The larger of two measures, one of them NaN for not measured. Pure.</summary>
        public static float MaxOf(float a, float b)
        {
            return float.IsNaN(a) ? b : float.IsNaN(b) ? a : Math.Max(a, b);
        }
    }

    /// <summary>
    /// Measures <see cref="AvatarShake"/> from the bones as shown, after the model is applied, so what the
    /// model adds by itself (secondary motion, its own constraints) counts too. Nothing is allocated per
    /// frame (CLAUDE.md 23): a sample copies a few positions into preallocated arrays, and the measure,
    /// taken about once a second, runs over them.
    /// </summary>
    public sealed class ShakeMeter
    {
        /// <summary>How long the measure covers, in seconds.</summary>
        public const double Span = 1.0;

        /// <summary>
        /// How far either side of a sample its smooth path reaches, in seconds. A finger held in a heart went
        /// back and forth every 0.1–0.2 s (recording "1215", 2026-12-18); a quarter of a second spans that,
        /// while a hand's movement over it is close to a quadratic, so it is left out.
        /// </summary>
        public const double HalfSpan = 0.125;

        /// <summary>
        /// How fast a point may move over its quarter of a second, in meters a second, and still count. Large
        /// movements do not fit the quadratic and read as shake: on recording "1215" the fingertips read 3.2–4.4
        /// mm over the whole of it, 0.35–0.68 mm counting only under this, and 0.28–0.50 mm in a heart held
        /// still, every frame of which counted (2026-12-18).
        /// </summary>
        public const float StillSpeed = 0.1f;

        /// <summary>The fewest samples a measure takes; fewer give NaN.</summary>
        public const int MinSamples = 8;

        // Enough for the span and the half spans either side at up to 360 frames a second.
        private const int Capacity = 512;

        private static readonly AvatarBone[] s_points =
        {
            AvatarBone.LeftThumbDistal, AvatarBone.RightThumbDistal,
            AvatarBone.LeftIndexDistal, AvatarBone.RightIndexDistal,
            AvatarBone.LeftMiddleDistal, AvatarBone.RightMiddleDistal,
            AvatarBone.LeftHand, AvatarBone.RightHand,
            AvatarBone.LeftLowerArm, AvatarBone.RightLowerArm,
            AvatarBone.LeftFoot, AvatarBone.RightFoot,
            AvatarBone.Head,
        };

        // Where each part's points start in s_points, and the end.
        private const int FingersAt = 0;
        private const int WristsAt = 6;
        private const int ElbowsAt = 8;
        private const int FeetAt = 10;
        private const int HeadAt = 12;

        private readonly Transform _root;
        private readonly Transform[] _bones = new Transform[s_points.Length];
        private readonly double[] _times = new double[Capacity];
        private readonly Vector3[] _positions = new Vector3[Capacity * s_points.Length];
        private readonly double[] _orderedTimes = new double[Capacity];
        private readonly Vector3[] _orderedPoints = new Vector3[Capacity];
        private int _next;
        private int _count;

        /// <param name="bones">The bones as shown; a missing one leaves its point out.</param>
        public ShakeMeter(IAvatarBoneTransforms bones, Transform root)
        {
            if (bones == null)
            {
                throw new ArgumentNullException(nameof(bones));
            }

            _root = root != null ? root : throw new ArgumentNullException(nameof(root));
            for (int i = 0; i < s_points.Length; i++)
            {
                _bones[i] = bones.BoneTransform(s_points[i]);
            }
        }

        /// <summary>The bones measured, each once, in the order of the parts: fingers, wrists, elbows, feet, head.</summary>
        public static IReadOnlyList<AvatarBone> Points => s_points;

        /// <summary>Records where the bones are now, in the root's space; called once a frame after the model is applied.</summary>
        public void Sample(double now)
        {
            int at = _next * s_points.Length;
            for (int i = 0; i < s_points.Length; i++)
            {
                Transform bone = _bones[i];
                _positions[at + i] = bone != null ? _root.InverseTransformPoint(bone.position) : new Vector3(float.NaN, 0f, 0f);
            }

            _times[_next] = now;
            _next = (_next + 1) % Capacity;
            _count = Math.Min(_count + 1, Capacity);
        }

        /// <summary>Forgets the samples, as when the avatar is replaced.</summary>
        public void Clear()
        {
            _count = 0;
            _next = 0;
        }

        /// <summary>The shake over the last <see cref="Span"/> up to <see cref="HalfSpan"/> before <paramref name="now"/>.</summary>
        public AvatarShake Measure(double now)
        {
            int first = (_next - _count + Capacity) % Capacity;
            for (int k = 0; k < _count; k++)
            {
                _orderedTimes[k] = _times[(first + k) % Capacity];
            }

            float fingers = Part(FingersAt, WristsAt, first, now);
            float wrists = Part(WristsAt, ElbowsAt, first, now);
            float elbows = Part(ElbowsAt, FeetAt, first, now);
            float feet = Part(FeetAt, HeadAt, first, now);
            float head = Part(HeadAt, s_points.Length, first, now);
            return new AvatarShake(fingers, wrists, elbows, feet, head);
        }

        /// <summary>
        /// The RMS distance, in millimeters, of the samples from <paramref name="from"/> to <paramref name="to"/>
        /// from the quadratic fitted through those within <paramref name="half"/> seconds of each, at its time,
        /// so moving, speeding up, and slowing down smoothly are left out, counting only samples
        /// whose point moved under <paramref name="still"/> meters a second from the first to the last of those;
        /// NaN under <see cref="MinSamples"/> such samples or with a point missing (NaN). <paramref name="times"/>
        /// rise. Pure.
        /// </summary>
        public static float Shake(IReadOnlyList<double> times, IReadOnlyList<Vector3> points, int count, double from, double to, double half, float still = StillSpeed)
        {
            double total = 0;
            int measured = 0;
            int low = 0;
            int high = 0;
            for (int i = 0; i < count; i++)
            {
                double t = times[i];
                if (t < from || t > to)
                {
                    continue;
                }

                if (float.IsNaN(points[i].x))
                {
                    return float.NaN;
                }

                while (low < count && times[low] < t - half)
                {
                    low++;
                }

                high = Math.Max(high, low);
                while (high < count && times[high] <= t + half)
                {
                    high++;
                }

                double across = times[high - 1] - times[low];
                if (across > 0 && (points[high - 1] - points[low]).magnitude / across > still)
                {
                    continue;
                }

                if (!(Smooth(times, points, low, high, t) is Vector3 smooth))
                {
                    continue;
                }

                total += (points[i] - smooth).sqrMagnitude;
                measured++;
            }

            return measured < MinSamples ? float.NaN : (float)(Math.Sqrt(total / measured) * 1000.0);
        }

        /// <summary>
        /// Where the least-squares quadratic through the samples from <paramref name="low"/> to before
        /// <paramref name="high"/> puts the point at <paramref name="at"/>; null under three samples or when they
        /// do not tell a quadratic. Pure.
        /// </summary>
        public static Vector3? Smooth(IReadOnlyList<double> times, IReadOnlyList<Vector3> points, int low, int high, double at)
        {
            if (high - low < 3)
            {
                return null;
            }

            // Times from the one asked about, so the quadratic's constant term is the answer.
            double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0;
            Vector3 b0 = Vector3.zero;
            Vector3 b1 = Vector3.zero;
            Vector3 b2 = Vector3.zero;
            for (int k = low; k < high; k++)
            {
                double x = times[k] - at;
                double x2 = x * x;
                s0 += 1;
                s1 += x;
                s2 += x2;
                s3 += x2 * x;
                s4 += x2 * x2;
                b0 += points[k];
                b1 += points[k] * (float)x;
                b2 += points[k] * (float)x2;
            }

            // The constant term of the normal equations by Cramer's rule.
            double det = (s0 * ((s2 * s4) - (s3 * s3))) - (s1 * ((s1 * s4) - (s3 * s2))) + (s2 * ((s1 * s3) - (s2 * s2)));
            if (Math.Abs(det) < 1e-18)
            {
                return null;
            }

            float a = (float)(((s2 * s4) - (s3 * s3)) / det);
            float b = (float)(-((s1 * s4) - (s2 * s3)) / det);
            float c = (float)(((s1 * s3) - (s2 * s2)) / det);
            return (b0 * a) + (b1 * b) + (b2 * c);
        }

        // The most of the points from start to end, each measured over the span.
        private float Part(int start, int end, int first, double now)
        {
            float most = float.NaN;
            for (int p = start; p < end; p++)
            {
                for (int k = 0; k < _count; k++)
                {
                    _orderedPoints[k] = _positions[(((first + k) % Capacity) * s_points.Length) + p];
                }

                most = AvatarShake.MaxOf(most, Shake(_orderedTimes, _orderedPoints, _count, now - Span - HalfSpan, now - HalfSpan, HalfSpan));
            }

            return most;
        }
    }
}
