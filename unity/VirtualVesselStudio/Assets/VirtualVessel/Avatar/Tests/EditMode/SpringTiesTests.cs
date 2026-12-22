using System.Collections.Generic;
using NUnit.Framework;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class SpringTiesTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
            {
                Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        [Test]
        public void Pull_BringsPartedTailsBackWithinTheSlack_BothHalfway_AndLeavesCloseOnesAlone()
        {
            using var tails = new NativeArray<float3>(new[] { new float3(0f, 0f, 0f), new float3(3f, 0f, 0f), new float3(3f, 0.5f, 0f) }, Allocator.Temp);
            var ties = new[] { new SpringTie(0, 1, 1f), new SpringTie(1, 2, 1f) };

            SpringTies.Pull(tails, ties, 1f);

            float most = 1f + SpringTies.Slack;
            Assert.That(math.distance(tails[0], tails[1]), Is.LessThanOrEqualTo(most + 0.05f), "parted tails come back, a second pass settling what the other tie pulled");
            Assert.That(tails[0].x, Is.GreaterThan(0.5f), "the first tail moved toward the second");
            Assert.That(tails[1].x, Is.LessThan(2.5f), "and the second toward the first");
            Assert.That(math.distance(tails[1], tails[2]), Is.LessThanOrEqualTo(most + 1e-4f));
        }

        [Test]
        public void Pull_LeavesTailsAtRest_AndWorksInTheRootsScale()
        {
            using var tails = new NativeArray<float3>(new[] { new float3(0f, 0f, 0f), new float3(2f, 0f, 0f) }, Allocator.Temp);
            var ties = new[] { new SpringTie(0, 1, 1f) };

            SpringTies.Pull(tails, ties, 2f);

            Assert.That(tails[0], Is.EqualTo(new float3(0f, 0f, 0f)), "two units apart is the rest length at scale 2");
            Assert.That(tails[1], Is.EqualTo(new float3(2f, 0f, 0f)));
        }

        [Test]
        public void Ties_IndexTheJointsAsTheJobsDo_AndMeasureTheTailsAtRest()
        {
            // Two chains of two joints and an end: the jobs number joints 0, 1 and 2, 3, without the ends.
            Transform[] left = Chain(new Vector3(-1f, 0f, 0f));
            Transform[] right = Chain(new Vector3(1f, 0f, 0f));
            var springs = new[] { Spring(left), Spring(right) };
            var pairs = new List<(Transform, Transform)> { (left[1], right[1]), (left[0], left[0]), (left[2], right[2]) };

            SpringTie[] ties = SpringBoneChains.Ties(springs, pairs, 1f);

            Assert.That(ties.Length, Is.EqualTo(1), "a joint with itself and chain ends are left out");
            Assert.That(ties[0].A, Is.EqualTo(1));
            Assert.That(ties[0].B, Is.EqualTo(3));
            Assert.That(ties[0].Length, Is.EqualTo(2f).Within(1e-5f), "the tails (the chains' ends) are two apart");
        }

        private Transform[] Chain(Vector3 at)
        {
            var chain = new Transform[3];
            for (int i = 0; i < chain.Length; i++)
            {
                var bone = new GameObject($"bone{i}");
                _created.Add(bone);
                bone.transform.position = at + (Vector3.down * i);
                if (i > 0)
                {
                    bone.transform.SetParent(chain[i - 1], true);
                }

                chain[i] = bone.transform;
            }

            return chain;
        }

        private static FastSpringBoneSpring Spring(Transform[] chain)
        {
            var joints = new FastSpringBoneJoint[chain.Length];
            for (int i = 0; i < chain.Length; i++)
            {
                joints[i] = new FastSpringBoneJoint { Transform = chain[i] };
            }

            return new FastSpringBoneSpring { joints = joints };
        }
    }
}
