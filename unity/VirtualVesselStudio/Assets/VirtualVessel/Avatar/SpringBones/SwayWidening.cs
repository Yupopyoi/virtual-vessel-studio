using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// The swing of a SpringBone joint as drawn (<see cref="SwayTuning.SwingOf"/>, <see cref="SwayTuning.RingOf"/>):
    /// after the springs have run, the joint turns from where it rests as its swing ringing like a spring
    /// (<see cref="Rung"/>) and widened (<see cref="WidenedAngle"/>). Only what is drawn changes: before the
    /// springs run again, each joint goes back to where they left it (<see cref="Restore"/>). UniVRM keeps
    /// each joint's state in its own tails, but writes back every bone it reads as it read it, so a tail or a
    /// collider below a joint left widened would turn further every frame.
    /// </summary>
    internal static class SwayWidening
    {
        /// <summary>
        /// The most the widening adds to a joint's swing from where it rests. It grows smoothly toward this,
        /// so a joint never sticks at a limit and then drops (2026-12-24: a hard limit of 40° held the MMD model's
        /// breasts there while their own swing ran from 10° to 40° and back).
        /// </summary>
        public const float MaxExtraDegrees = 24f;

        /// <summary>
        /// The most a ringing swing lags behind the springs' own: a jump throws a joint far within a few
        /// frames, and a ring as wide would turn it over.
        /// </summary>
        public const float MaxRingDegrees = 20f;

        // The widening fades out between these swings from rest: a jump swings a joint up to 140°, and more on
        // top would turn it over.
        private const float FadeFromDegrees = 30f;
        private const float FadeToDegrees = 110f;

        // A ring dies to a tenth (ln 10) in its seconds, at its pace in radians a second.
        private const float RingDecay = 2.3025851f / SwayTuning.RingSeconds;
        private const float RingPace = 2f * Mathf.PI * SwayTuning.RingHertz;

        /// <summary>
        /// Turns the joints drawn widened back to where the springs left them, and empties
        /// <paramref name="left"/>. A joint's own rotation is local, so the order does not matter.
        /// </summary>
        public static void Restore(List<(Transform Joint, Quaternion Local)> left)
        {
            foreach ((Transform joint, Quaternion local) in left)
            {
                if (joint != null)
                {
                    joint.localRotation = local;
                }
            }

            left.Clear();
        }

        /// <summary>
        /// A joint's swing from where it rests: the axis it turned about, in its parent's space, times how far
        /// in degrees; zero at rest. Pure.
        /// </summary>
        /// <param name="rotation">The joint's world rotation.</param>
        /// <param name="parentRotation">Its parent's world rotation.</param>
        public static Vector3 SwingOf(Quaternion rotation, Quaternion parentRotation, SwayRest rest)
        {
            Vector3 resting = rest.Direction(parentRotation);
            if (resting == Vector3.zero)
            {
                return Vector3.zero;
            }

            Vector3 now = rotation * rest.Axis;
            Vector3 across = Vector3.Cross(resting, now);
            float angle = Vector3.Angle(resting, now);
            if (across.sqrMagnitude < 1e-12f || angle < 1e-4f)
            {
                return Vector3.zero;
            }

            return Quaternion.Inverse(parentRotation) * (across.normalized * angle);
        }

        /// <summary>
        /// The world rotation of a joint turned to swing <paramref name="swing"/> from where it rests (as
        /// <see cref="SwingOf"/> gives), widened by <see cref="WidenedAngle"/>, its twist kept. Pure.
        /// </summary>
        /// <param name="rotation">The joint's world rotation as the springs left it.</param>
        /// <param name="parentRotation">Its parent's world rotation.</param>
        public static Quaternion Shown(Quaternion rotation, Quaternion parentRotation, SwayRest rest, Vector3 swing, float gain)
        {
            Vector3 resting = rest.Direction(parentRotation);
            if (resting == Vector3.zero)
            {
                return rotation;
            }

            float angle = swing.magnitude;
            Vector3 shown = angle < 1e-4f
                ? resting
                : Quaternion.AngleAxis(WidenedAngle(angle, gain), parentRotation * (swing / angle)) * resting;
            return Quaternion.FromToRotation(rotation * rest.Axis, shown) * rotation;
        }

        /// <summary>The world rotation of a joint with its swing from where it rests widened, not ringing. Pure.</summary>
        public static Quaternion Widened(Quaternion rotation, Quaternion parentRotation, SwayRest rest, float gain)
        {
            return Shown(rotation, parentRotation, rest, SwingOf(rotation, parentRotation, rest), gain);
        }

        /// <summary>
        /// A ringing swing <paramref name="deltaTime"/> seconds on, from <paramref name="swing"/> moving at
        /// <paramref name="velocity"/> degrees a second. It follows <paramref name="target"/>, the springs' own
        /// swing, like a spring that rings <see cref="SwayTuning.RingHertz"/> times a second and dies to a tenth
        /// in <see cref="SwayTuning.RingSeconds"/>, lagging no more than <see cref="MaxRingDegrees"/>. Exact for
        /// a target that holds over the step, so it rings alike at any frame rate. Pure.
        /// </summary>
        public static (Vector3 Swing, Vector3 Velocity) Rung(Vector3 swing, Vector3 velocity, Vector3 target, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return (swing, velocity);
            }

            // The lag behind the target dies as e^(-d t) (a cos(p t) + b sin(p t)), d the decay and p the pace.
            Vector3 lag = swing - target;
            Vector3 b = (velocity + (RingDecay * lag)) / RingPace;
            float fade = Mathf.Exp(-RingDecay * deltaTime);
            float cos = Mathf.Cos(RingPace * deltaTime);
            float sin = Mathf.Sin(RingPace * deltaTime);
            Vector3 nextLag = fade * ((lag * cos) + (b * sin));
            Vector3 nextVelocity = fade * ((((b * RingPace) - (RingDecay * lag)) * cos) - (((lag * RingPace) + (RingDecay * b)) * sin));
            float lagging = nextLag.magnitude;
            if (lagging > MaxRingDegrees)
            {
                Vector3 outward = nextLag / lagging;
                nextLag = outward * MaxRingDegrees;
                nextVelocity -= outward * Mathf.Max(0f, Vector3.Dot(nextVelocity, outward));
            }

            return (target + nextLag, nextVelocity);
        }

        /// <summary>
        /// A swing of <paramref name="angle"/> degrees from rest, <paramref name="gain"/> times as wide while small;
        /// what it adds grows smoothly to no more than <see cref="MaxExtraDegrees"/> and fades out for wide swings.
        /// Rises with the angle, so the joint keeps the swing's rhythm. Pure.
        /// </summary>
        public static float WidenedAngle(float angle, float gain)
        {
            if (gain <= 1f || angle <= 0f)
            {
                return angle;
            }

            float extra = MaxExtraDegrees * (float)Math.Tanh((gain - 1f) * angle / MaxExtraDegrees);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FadeFromDegrees, FadeToDegrees, angle));
            return angle + (extra * fade);
        }
    }

    /// <summary>
    /// Where a SpringBone joint rests, as UniVRM pulls it: back toward its rest pose under its parent by the
    /// stiffness, down by the gravity, both per second alike.
    /// </summary>
    internal readonly struct SwayRest
    {
        /// <param name="local">Its local rotation in the rest pose.</param>
        /// <param name="axis">The direction to its tail in its own space.</param>
        public SwayRest(Quaternion local, Vector3 axis, float stiffness, float gravity, Vector3 gravityDir)
        {
            Local = local;
            Axis = axis.sqrMagnitude > 1e-12f ? axis.normalized : Vector3.zero;
            Stiffness = stiffness;
            Gravity = gravity;
            GravityDir = gravityDir;
        }

        public Quaternion Local { get; }

        /// <summary>The direction to its tail in its own space, of length 1; zero for a joint without one.</summary>
        public Vector3 Axis { get; }

        public float Stiffness { get; }

        public float Gravity { get; }

        public Vector3 GravityDir { get; }

        /// <summary>The direction it rests in, in the world, under its parent turned <paramref name="parentRotation"/>; zero when nothing pulls it. Pure.</summary>
        public Vector3 Direction(Quaternion parentRotation)
        {
            if (Axis == Vector3.zero)
            {
                return Vector3.zero;
            }

            Vector3 pull = (parentRotation * Local * Axis * Stiffness) + (GravityDir * Gravity);
            return pull.sqrMagnitude < 1e-12f ? Vector3.zero : pull.normalized;
        }
    }
}
