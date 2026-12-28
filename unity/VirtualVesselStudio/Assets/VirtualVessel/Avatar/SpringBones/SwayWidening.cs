using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// The swing of a SpringBone joint as drawn (<see cref="SwayTuning.SwingOf"/>, <see cref="SwayTuning.RingOf"/>):
    /// after the springs have run, the joint turns from where it rests as a spring of its own swings it, thrown
    /// by the body's movement (<see cref="Thrown"/>, <see cref="Rung"/>), widened by how far it swings
    /// (<see cref="Envelope"/>, <see cref="Widening"/>, <see cref="ShownAngle"/>).
    /// Only what is drawn changes: before the springs run again, each joint goes back to where they left it
    /// (<see cref="Restore"/>). UniVRM keeps each joint's state in its own tails, but writes back every bone it
    /// reads as it read it, so a tail or a collider below a joint left turned would turn further every frame.
    /// </summary>
    /// <remarks>
    /// A breast lags behind as the body speeds up, rests while it moves on steadily, and swings on as it
    /// stops. The springs' own swing did not do that on the MMD model tried: its drag of 0.6 a frame holds a
    /// tail back as long as the body moves, as water would, so the swing followed the body's speed, and rung
    /// after it, the swing came a quarter of a swing (140-260 ms) after the body's movement, while it moved
    /// and as it stopped (2026-12-24; the user found the movement and the rebounds after it did not join).
    /// The VRoid model tried, with a drag of 0.05, swung with the acceleration already.
    /// A swing is widened by how far it reaches over its rings, not by its angle at each moment: widened by its
    /// angle, four times while small and toward a limit, a dance's swing sat at the limit and crossed over in a
    /// tenth of a second, faster than a spring that rings 1.5 times a second can move. Widened by its reach,
    /// each ring keeps its round shape and pace, small swings are widened most, and wide ones gain little
    /// (2026-12-24).
    /// </remarks>
    internal static class SwayWidening
    {
        /// <summary>
        /// The widest a joint swings as drawn: it grows toward this and never past it, so the widest moves of a
        /// dance or a jump do not turn it over. Thrown by the body, the MMD model tried swung its breasts up to
        /// 45° in a dance before widening, against 48° drawn before.
        /// </summary>
        public const float MaxDegrees = 50f;

        /// <summary>
        /// The most widening adds to a wide swing: a small one is widened by the gain, a wide one by up to this,
        /// so a dance's swing grows little past the body's own.
        /// </summary>
        public const float MaxExtraDegrees = 20f;

        /// <summary>
        /// The widest a ringing swing goes before it is drawn: a joint does not swing past where its tail would
        /// point across. A body moved far in a frame (a teleport not reset) throws it as far.
        /// </summary>
        public const float MaxSwingDegrees = 90f;

        // A ring dies to a tenth (ln 10) in its seconds, at its pace in radians a second.
        private const float RingDecay = 2.3025851f / SwayTuning.RingSeconds;
        private const float RingPace = 2f * Mathf.PI * SwayTuning.RingHertz;

        // How hard the spring pulls back per radian of swing, over the lever's length (its natural angular
        // frequency squared): it rings at RingPace and dies at RingDecay.
        private const float RingStiffness = (RingPace * RingPace) + (RingDecay * RingDecay);

        // How fast a swing's reach is followed, in seconds to come about two thirds of the way: soon as it
        // grows, so a swing thrown wide is not widened as a small one first; more slowly as it falls, as a
        // ring dies, so the widening of one ring holds through it. Both smooth the reach a frame's movement
        // read unevenly would give.
        private const float EnvelopeRiseSeconds = 0.05f;
        private const float EnvelopeFallSeconds = 0.5f;

        /// <summary>
        /// Turns the joints drawn back to where the springs left them, and empties <paramref name="left"/>.
        /// A joint's own rotation is local, so the order does not matter.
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
        /// How fast a point moved from <paramref name="from"/> to <paramref name="to"/> in
        /// <paramref name="deltaTime"/> seconds, and how fast that changed from <paramref name="velocity"/>. Pure.
        /// </summary>
        public static (Vector3 Velocity, Vector3 Acceleration) Moved(Vector3 from, Vector3 to, Vector3 velocity, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return (velocity, Vector3.zero);
            }

            Vector3 now = (to - from) / deltaTime;
            return (now, (now - velocity) / deltaTime);
        }

        /// <summary>
        /// The swing the spring settles at while the end of a <paramref name="lever"/> meters long, resting
        /// toward <paramref name="resting"/>, speeds up by <paramref name="acceleration"/> (m/s², the world): back
        /// against it, as a weight on a spring is left behind. An axis in the world times degrees. Pure.
        /// </summary>
        public static Vector3 Thrown(Vector3 resting, Vector3 acceleration, float lever)
        {
            return lever > 0f ? Vector3.Cross(resting, acceleration) * (-Mathf.Rad2Deg / (RingStiffness * lever)) : Vector3.zero;
        }

        /// <summary>
        /// A ringing swing <paramref name="deltaTime"/> seconds on, from <paramref name="swing"/> moving at
        /// <paramref name="velocity"/> degrees a second, pulled toward <paramref name="target"/> like a spring
        /// that rings <see cref="SwayTuning.RingHertz"/> times a second and dies to a tenth in
        /// <see cref="SwayTuning.RingSeconds"/>, no wider than <see cref="MaxSwingDegrees"/>. Exact for a target
        /// that holds over the step, so it rings alike at any frame rate. Pure.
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
            Vector3 next = target + (fade * ((lag * cos) + (b * sin)));
            Vector3 nextVelocity = fade * ((((b * RingPace) - (RingDecay * lag)) * cos) - (((lag * RingPace) + (RingDecay * b)) * sin));
            float wide = next.magnitude;
            if (wide > MaxSwingDegrees)
            {
                Vector3 outward = next / wide;
                next = outward * MaxSwingDegrees;
                nextVelocity -= outward * Mathf.Max(0f, Vector3.Dot(nextVelocity, outward));
            }

            return (next, nextVelocity);
        }

        /// <summary>
        /// How far a swing of <paramref name="swing"/> moving at <paramref name="velocity"/> degrees a second
        /// reaches, in degrees: the angle it would ring out to with all it moves by, as a spring's energy gives
        /// it. The same over one ring as it swings to and fro. Pure.
        /// </summary>
        public static float Reach(Vector3 swing, Vector3 velocity)
        {
            return Mathf.Sqrt(swing.sqrMagnitude + (velocity.sqrMagnitude / RingStiffness));
        }

        /// <summary>
        /// The reach followed (<paramref name="envelope"/>) <paramref name="deltaTime"/> seconds on toward
        /// <paramref name="reach"/>: soon as it grows, slowly as it falls. Pure.
        /// </summary>
        public static float Envelope(float envelope, float reach, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return envelope;
            }

            float seconds = reach > envelope ? EnvelopeRiseSeconds : EnvelopeFallSeconds;
            return envelope + ((reach - envelope) * (1f - Mathf.Exp(-deltaTime / seconds)));
        }

        /// <summary>
        /// How many times as wide a swing reaching <paramref name="envelope"/> degrees is drawn:
        /// <paramref name="gain"/> while it is small, adding no more than <see cref="MaxExtraDegrees"/> to a
        /// wide one. 1 for a gain of 1 or less. Pure.
        /// </summary>
        public static float Widening(float envelope, float gain)
        {
            float extra = Mathf.Max(1f, gain) - 1f;
            if (envelope * extra < 1e-4f)
            {
                return 1f + extra;
            }

            return 1f + (MaxExtraDegrees * (float)Math.Tanh(extra * envelope / MaxExtraDegrees) / envelope);
        }

        /// <summary>
        /// A swing of <paramref name="angle"/> degrees <paramref name="widening"/> times as wide, growing
        /// smoothly toward <see cref="MaxDegrees"/> and never past it. Rises with the angle. Pure.
        /// </summary>
        public static float ShownAngle(float angle, float widening)
        {
            return angle <= 0f ? 0f : MaxDegrees * (float)Math.Tanh(Mathf.Max(1f, widening) * angle / MaxDegrees);
        }

        /// <summary>
        /// The world rotation of a joint turned from where it rests (<paramref name="resting"/>) by
        /// <paramref name="swing"/> (an axis in the world times degrees) widened <paramref name="widening"/>
        /// times (<see cref="ShownAngle"/>), <paramref name="share"/> of the way from where the springs left it,
        /// its twist kept. Pure.
        /// </summary>
        /// <param name="rotation">The joint's world rotation as the springs left it.</param>
        /// <param name="axis">The direction to its tail in its own space, of length 1.</param>
        public static Quaternion Shown(Quaternion rotation, Vector3 axis, Vector3 resting, Vector3 swing, float widening, float share)
        {
            Vector3 springs = rotation * axis;
            float angle = swing.magnitude;
            Vector3 ringing = angle < 1e-4f ? resting : Quaternion.AngleAxis(ShownAngle(angle, widening), swing / angle) * resting;
            return Quaternion.FromToRotation(springs, Vector3.Slerp(springs, ringing, Mathf.Clamp01(share))) * rotation;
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
