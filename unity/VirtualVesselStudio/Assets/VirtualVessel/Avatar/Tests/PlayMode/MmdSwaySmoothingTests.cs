using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Avatar.Mmd;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Smoothing what physics moves on MMD models (MMD model import detailed design, chapter 7).</summary>
    public sealed class MmdSwaySmoothingTests
    {
        private GameObject _root;

        // A steady frame time, so a slow first frame is not taken for a pause.
        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = 1f / 60f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            Object.Destroy(_root);
        }

        [UnityTest]
        public IEnumerator ThePhysics_SeesTheRotationsItSolved_NotTheSmoothedOnes()
        {
            Build(out FakeReader reader, out Viewer viewer, out _);
            for (int frame = 0; frame < 6; frame++)
            {
                reader.Solve = Quaternion.Euler(frame % 2 == 0 ? 20f : -20f, 0f, 0f);
                yield return null;
                if (frame > 0)
                {
                    Assert.That(Quaternion.Angle(reader.Sampled, reader.SolvedBefore), Is.LessThan(0.01f), $"Frame {frame}: the reader samples what it solved last.");
                    Assert.That(Quaternion.Angle(viewer.Local, reader.Solve), Is.GreaterThan(1f), $"Frame {frame}: what is shown is smoothed.");
                }
            }
        }

        [UnityTest]
        public IEnumerator ABone_PhysicsKeepsStillAsItsParentTurns_StaysStill()
        {
            Build(out FakeReader reader, out Viewer viewer, out Transform parent);
            for (int frame = 0; frame < 6; frame++)
            {
                // Tracking turns the parent; physics keeps the bone hanging by turning it back.
                parent.localRotation = Quaternion.Euler(0f, 0f, frame * 10f);
                reader.Solve = Quaternion.Inverse(parent.localRotation);
                yield return null;
                Assert.That(Quaternion.Angle(_root.transform.rotation, viewer.World), Is.LessThan(0.01f), $"Frame {frame}: the bone does not swing after its parent.");
            }
        }

        private void Build(out FakeReader reader, out Viewer viewer, out Transform parent)
        {
            _root = new GameObject("model");
            parent = new GameObject("head").transform;
            parent.SetParent(_root.transform, false);
            Transform bone = new GameObject("hair").transform;
            bone.SetParent(parent, false);
            reader = _root.AddComponent<FakeReader>();
            reader.Bone = bone;
            MmdSwaySmoothing smoothing = _root.AddComponent<MmdSwaySmoothing>();
            smoothing.TimeConstant = 0.5f;
            smoothing.Watch(new[] { bone });
            viewer = _root.AddComponent<Viewer>();
            viewer.Bone = bone;
        }

        /// <summary>Stands in for the PMX reader's runtime: samples the bone, then writes what physics solved.</summary>
        [DefaultExecutionOrder(10000)]
        private sealed class FakeReader : MonoBehaviour
        {
            public Transform Bone;
            public Quaternion Solve = Quaternion.identity;
            public Quaternion Sampled;
            public Quaternion SolvedBefore;
            private Quaternion _solved = Quaternion.identity;

            private void LateUpdate()
            {
                Sampled = Bone.localRotation;
                SolvedBefore = _solved;
                _solved = Solve;
                Bone.localRotation = Solve;
            }
        }

        /// <summary>Takes the bone as it is shown, after the smoothing.</summary>
        [DefaultExecutionOrder(20000)]
        private sealed class Viewer : MonoBehaviour
        {
            public Transform Bone;
            public Quaternion Local;
            public Quaternion World;

            private void LateUpdate()
            {
                Local = Bone.localRotation;
                World = Bone.rotation;
            }
        }
    }
}
