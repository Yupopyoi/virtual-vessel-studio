using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Wide panels kept out of their colliders across their width (MMD model import detailed design chapter 7).</summary>
    public sealed class SpringPanelsTests
    {
        private const float Radius = 0.02f;

        // A panel hanging from its joint's head at the origin to its tail 0.2 m below.
        private static readonly Vector3 s_head = Vector3.zero;
        private static readonly Vector3 s_tail = new Vector3(0f, -0.2f, 0f);

        [Test]
        public void Push_TakesASideOutOfACollider_ThatTheMiddleNeverTouches()
        {
            // Points at the panel's sides at the tail's height; a thigh stands upright in front of the right one.
            Vector3[] points = { new Vector3(-0.1f, -0.2f, 0f), new Vector3(0.1f, -0.2f, 0f) };
            SpringCapsule[] rest = { Thigh(0.12f) };
            float[] allowed = SpringPanels.Allowed(points, Radius, rest);

            Assert.That(allowed, Is.All.EqualTo(0f), "clear at rest");
            Assert.That(SpringPanels.Push(s_head, s_tail, points, Radius, rest, allowed), Is.EqualTo(Vector3.zero));

            // The thigh comes 0.05 m closer: the right side is 0.02 m into it, the middle still clear of it.
            SpringCapsule[] near = { Thigh(0.07f) };
            Vector3 push = SpringPanels.Push(s_head, s_tail, points, Radius, near, allowed);

            Assert.That(SpringPanels.Depth(s_tail, Radius, near[0], out _), Is.LessThan(0f), "the joint's own sphere touches nothing");
            Assert.That(push.z, Is.EqualTo(-0.02f).Within(1e-5f), "back out of the thigh");
            Assert.That(push.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(push.y, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void Push_LeavesTheOverlapAtRest_AndMovesTheTailNoFartherThanThePointMustGo()
        {
            // A point halfway down, lying 0.01 m into a ball at rest, as a hem made to rest on the thigh.
            Vector3[] points = { new Vector3(0.1f, -0.1f, 0f) };
            SpringCapsule[] rest = { Ball(0.07f) };
            float[] allowed = SpringPanels.Allowed(points, Radius, rest);

            Assert.That(allowed[0], Is.EqualTo(0.01f).Within(1e-5f));
            Assert.That(SpringPanels.Push(s_head, s_tail, points, Radius, rest, allowed), Is.EqualTo(Vector3.zero), "no deeper than at rest");

            // 0.02 m deeper than at rest. The point moves half as far as the tail as the joint turns, so this takes it
            // halfway out; another pass, the rest of the way.
            Vector3 push = SpringPanels.Push(s_head, s_tail, points, Radius, new[] { Ball(0.05f) }, allowed);

            Assert.That(push.z, Is.EqualTo(-0.02f).Within(1e-5f));
        }

        [Test]
        public void Push_LeavesOutAPointNearTheHead_WhichTurningTheJointHardlyMoves()
        {
            // A quarter of the way down, 0.02 m into a ball: the tail would have to go 0.08 m for it.
            Vector3[] points = { new Vector3(0.1f, -0.05f, 0f) };
            var rest = new SpringCapsule(new Vector3(0.1f, -0.05f, 0.5f), new Vector3(0.1f, -0.05f, 0.5f), 0.06f);
            var near = new SpringCapsule(new Vector3(0.1f, -0.05f, 0.06f), new Vector3(0.1f, -0.05f, 0.06f), 0.06f);
            float[] allowed = SpringPanels.Allowed(points, Radius, new[] { rest });

            Assert.That(SpringPanels.Depth(points[0], Radius, near, out _), Is.EqualTo(0.02f).Within(1e-5f));
            Assert.That(SpringPanels.Push(s_head, s_tail, points, Radius, new[] { near }, allowed), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Push_KeepsAPanelBetweenTwoColliders_ThatPressItFromEitherSide()
        {
            // As a skirt between a thigh and the hand hanging beside it: each presses 0.01 m into the panel's right side.
            Vector3[] points = { new Vector3(0.1f, -0.2f, 0f) };
            SpringCapsule[] rest = { Thigh(0.5f), Thigh(-0.5f) };
            float[] allowed = SpringPanels.Allowed(points, Radius, rest);

            Vector3 push = SpringPanels.Push(s_head, s_tail, points, Radius, new[] { Thigh(0.08f), Thigh(-0.08f) }, allowed);

            Assert.That(push.magnitude, Is.LessThan(1e-5f), "neither throws it into the other");
        }

        [Test]
        public void Push_IsZero_WithoutALength()
        {
            Vector3[] points = { new Vector3(0.1f, 0f, 0f) };
            SpringCapsule[] colliders = { Ball(0f) };

            Assert.That(SpringPanels.Push(s_head, s_head, points, Radius, colliders, new float[1]), Is.EqualTo(Vector3.zero));
        }

        // An upright capsule of radius 0.07 m at the panel's right side, <paramref name="front"/> in front of it.
        private static SpringCapsule Thigh(float front)
        {
            return new SpringCapsule(new Vector3(0.1f, 0f, front), new Vector3(0.1f, -0.4f, front), 0.07f);
        }

        // A ball of radius 0.06 m beside the point halfway down the panel, <paramref name="front"/> in front of it.
        private static SpringCapsule Ball(float front)
        {
            var centre = new Vector3(0.1f, -0.1f, front);
            return new SpringCapsule(centre, centre, 0.06f);
        }
    }
}
