using System;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// A swaying part much wider than its joint's sphere, as an MMD coat's hem panel (MMD model import detailed
    /// design chapter 7). SpringBones collide only a sphere at each joint's tail, so the thighs passed through the
    /// sides of the rabbit avatar's front hem, one panel across both legs, while its sphere, in the slit between them,
    /// touched nothing. Points across the panel, in the space of an object that turns with the joint, are kept out
    /// of the chain's colliders as far as they were out at rest.
    /// </summary>
    internal readonly struct SpringPanelSource
    {
        public SpringPanelSource(Transform bone, Transform body, Vector3[] points, float radius)
        {
            Bone = bone;
            Body = body;
            Points = points;
            Radius = radius;
        }

        /// <summary>The moving joint whose tail the panel hangs to.</summary>
        public Transform Bone { get; }

        /// <summary>An object that turns with <see cref="Bone"/>; the points are in its space.</summary>
        public Transform Body { get; }

        public Vector3[] Points { get; }

        /// <summary>The radius of a sphere around each point, in <see cref="Body"/>'s space: the panel's half thickness.</summary>
        public float Radius { get; }
    }

    /// <summary>A collider in world space: a capsule from <see cref="A"/> to <see cref="B"/>, a sphere when they meet.</summary>
    internal readonly struct SpringCapsule
    {
        public SpringCapsule(Vector3 a, Vector3 b, float radius)
        {
            A = a;
            B = b;
            Radius = radius;
        }

        public Vector3 A { get; }

        public Vector3 B { get; }

        public float Radius { get; }
    }

    internal static class SpringPanels
    {
        /// <summary>
        /// The smallest share of a tail's move that a point on the panel makes as the joint turns for the point to
        /// count. Turning the joint hardly moves a point near its head: pushing the tail far for one shook
        /// the sheep avatar's skirt at several metres a second while it stood still.
        /// </summary>
        public const float MinLever = 0.5f;

        /// <summary>
        /// How far a sphere of <paramref name="radius"/> at <paramref name="point"/> reaches into
        /// <paramref name="collider"/>, positive when they overlap, and the way out of it. Pure.
        /// </summary>
        public static float Depth(Vector3 point, float radius, SpringCapsule collider, out Vector3 outward)
        {
            Vector3 axis = collider.B - collider.A;
            float length = axis.sqrMagnitude;
            float along = length > 0f ? Mathf.Clamp01(Vector3.Dot(point - collider.A, axis) / length) : 0f;
            Vector3 away = point - (collider.A + (along * axis));
            float distance = away.magnitude;
            outward = distance > 1e-6f ? away / distance : Vector3.zero;
            return collider.Radius + radius - distance;
        }

        /// <summary>
        /// The overlap of each point with each collider at rest, no less than zero, points by colliders: how deep
        /// the panel may lie in a collider without being pushed, as it was made to. Pure.
        /// </summary>
        public static float[] Allowed(ReadOnlySpan<Vector3> points, float radius, ReadOnlySpan<SpringCapsule> colliders)
        {
            var allowed = new float[points.Length * colliders.Length];
            for (int p = 0; p < points.Length; p++)
            {
                for (int c = 0; c < colliders.Length; c++)
                {
                    allowed[(p * colliders.Length) + c] = Mathf.Max(0f, Depth(points[p], radius, colliders[c], out _));
                }
            }

            return allowed;
        }

        /// <summary>
        /// A move of a joint's tail toward taking the panel's points out of the colliders as far as they were at rest.
        /// For each collider, the point that goes deepest past its rest overlap (<see cref="Allowed"/>) asks for its
        /// excess along the way out; points that make less than <see cref="MinLever"/> of the tail's move as the joint
        /// turns about its head are left out. The colliders' asks add up, so a panel caught between two, as a skirt
        /// between a thigh and the hand hanging beside it, stays between them. A point moves no farther than the tail,
        /// so the move never overshoots; repeated, it takes the point out. Asking for more, to make up for the point
        /// moving less than the tail, threw the sheep avatar's skirt from the thigh into the hand and back every frame.
        /// Zero when no point goes deeper than at rest. Pure.
        /// </summary>
        public static Vector3 Push(Vector3 head, Vector3 tail, ReadOnlySpan<Vector3> points, float radius, ReadOnlySpan<SpringCapsule> colliders, ReadOnlySpan<float> allowed)
        {
            Vector3 axis = tail - head;
            float length = axis.sqrMagnitude;
            if (length <= 0f || allowed.Length < points.Length * colliders.Length)
            {
                return Vector3.zero;
            }

            Vector3 push = Vector3.zero;
            for (int c = 0; c < colliders.Length; c++)
            {
                Vector3 ask = Vector3.zero;
                for (int p = 0; p < points.Length; p++)
                {
                    float lever = Vector3.Dot(points[p] - head, axis) / length;
                    if (lever < MinLever)
                    {
                        continue;
                    }

                    float excess = Depth(points[p], radius, colliders[c], out Vector3 outward) - allowed[(p * colliders.Length) + c];
                    Vector3 move = outward * excess;
                    if (excess > 0f && move.sqrMagnitude > ask.sqrMagnitude)
                    {
                        ask = move;
                    }
                }

                push += ask;
            }

            return push;
        }
    }
}
