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
        private Transform _head;
        private Transform _upper;
        private Transform _lower;
        private FakeReader _reader;
        private MmdSwaySmoothing _smoothing;
        private Viewer _viewer;

        // A steady frame time, so a slow first frame is not taken for a pause.
        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = 1f / 60f;

            // A head that tracking moves, and a two-bone braid hanging from it that physics moves.
            _root = new GameObject("model");
            _head = new GameObject("head").transform;
            _head.SetParent(_root.transform, false);
            _upper = new GameObject("braid 1").transform;
            _upper.SetParent(_head, false);
            _lower = new GameObject("braid 2").transform;
            _lower.SetParent(_upper, false);
            _reader = _root.AddComponent<FakeReader>();
            _reader.Bones = new[] { _upper, _lower };
            _smoothing = _root.AddComponent<MmdSwaySmoothing>();
            _smoothing.TimeConstant = 0.5f;
            _smoothing.Watch(new[] { _lower, _upper });
            _viewer = _root.AddComponent<Viewer>();
            _viewer.Bones = new[] { _upper, _lower };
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
            for (int frame = 0; frame < 6; frame++)
            {
                _reader.Solve[0] = Quaternion.Euler(frame % 2 == 0 ? 20f : -20f, 0f, 0f);
                yield return null;
                if (frame > 0)
                {
                    Assert.That(Quaternion.Angle(_reader.Sampled[0], _reader.SolvedBefore[0]), Is.LessThan(0.01f), $"Frame {frame}: the reader samples what it solved last.");
                    Assert.That(Quaternion.Angle(_viewer.Local[0], _reader.Solve[0]), Is.GreaterThan(1f), $"Frame {frame}: what is shown is smoothed.");
                }
            }
        }

        [UnityTest]
        public IEnumerator ABraid_PhysicsHoldsToTheHead_TurnsWithTheHead_WithoutDelay()
        {
            for (int frame = 0; frame < 6; frame++)
            {
                // Tracking turns the head; physics keeps the braid as it hangs from the head.
                _head.localRotation = Quaternion.Euler(0f, frame * 10f, 0f);
                yield return null;
                Assert.That(Quaternion.Angle(_head.rotation, _viewer.World[0]), Is.LessThan(0.01f), $"Frame {frame}: the braid is not left behind by the head.");
                Assert.That(Quaternion.Angle(_head.rotation, _viewer.World[1]), Is.LessThan(0.01f), $"Frame {frame}: nor is its end.");
            }
        }

        [UnityTest]
        public IEnumerator ABraidsEnd_PhysicsHoldsStill_DoesNotSwingAfterTheBoneAboveIt()
        {
            // The end hangs bent forward from the start.
            Quaternion bent = Quaternion.Euler(40f, 0f, 0f);
            _reader.Solve[1] = bent;
            _smoothing.Watch(new[] { _lower, _upper });
            for (int frame = 0; frame < 6; frame++)
            {
                // Physics swings the upper bone and keeps the end where it was by turning it back.
                _reader.Solve[0] = Quaternion.Euler(0f, 0f, frame * 10f);
                _reader.Solve[1] = Quaternion.Inverse(_reader.Solve[0]) * bent;
                yield return null;
                Assert.That(Quaternion.Angle(_head.rotation * bent, _viewer.World[1]), Is.LessThan(0.01f), $"Frame {frame}: the end does not swing after the bone above it.");
            }
        }

        /// <summary>Stands in for the PMX reader's runtime: samples the bones, then writes what physics solved.</summary>
        [DefaultExecutionOrder(10000)]
        private sealed class FakeReader : MonoBehaviour
        {
            public Transform[] Bones;
            public Quaternion[] Solve = { Quaternion.identity, Quaternion.identity };
            public Quaternion[] Sampled = new Quaternion[2];
            public Quaternion[] SolvedBefore = new Quaternion[2];
            private readonly Quaternion[] _solved = { Quaternion.identity, Quaternion.identity };

            private void LateUpdate()
            {
                for (int i = 0; i < Bones.Length; i++)
                {
                    Sampled[i] = Bones[i].localRotation;
                    SolvedBefore[i] = _solved[i];
                    _solved[i] = Solve[i];
                    Bones[i].localRotation = Solve[i];
                }
            }
        }

        /// <summary>Takes the bones as they are shown, after the smoothing.</summary>
        [DefaultExecutionOrder(20000)]
        private sealed class Viewer : MonoBehaviour
        {
            public Transform[] Bones;
            public Quaternion[] Local = new Quaternion[2];
            public Quaternion[] World = new Quaternion[2];

            private void LateUpdate()
            {
                for (int i = 0; i < Bones.Length; i++)
                {
                    Local[i] = Bones[i].localRotation;
                    World[i] = Bones[i].rotation;
                }
            }
        }
    }
}
