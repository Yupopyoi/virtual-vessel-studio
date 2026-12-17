using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class ShakeMeterTests
    {
        private const double Frame = 1.0 / 60.0;

        [Test]
        public void APointHeldStill_DoesNotShake()
        {
            (double[] times, Vector3[] points) = Samples(90, i => new Vector3(0.1f, 1f, 0.2f));
            Assert.That(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125), Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void APointMovingSlowly_DoesNotShake_AndOneMovingFastIsNotMeasured()
        {
            // 5 cm a second across, a hand drifting.
            (double[] times, Vector3[] points) = Samples(90, i => new Vector3(0.05f * (float)(i * Frame), 1f, 0f));
            Assert.That(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125), Is.LessThan(0.01f));

            // 0.5 m a second, a hand swinging: speeding up or turning would read as shake, so it is left out.
            (times, points) = Samples(90, i => new Vector3(0.5f * (float)(i * Frame), 1f, 0f));
            Assert.That(float.IsNaN(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125)), Is.True);
        }

        [Test]
        public void APointSpeedingUpSmoothly_DoesNotShake()
        {
            // From still to 8 cm a second over 1.5 s, steadily faster, staying under the still speed.
            (double[] times, Vector3[] points) = Samples(90, i => new Vector3(0.027f * (float)(i * Frame * i * Frame), 1f, 0f));
            Assert.That(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125), Is.LessThan(0.01f));
        }

        [Test]
        public void TheSmoothPath_IsTheQuadraticThroughThePoints()
        {
            var times = new[] { 0.0, 0.1, 0.2, 0.3, 0.4 };
            var points = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                float t = (float)times[i];
                points[i] = new Vector3(1f + (2f * t) + (3f * t * t), 0f, 0f);
            }

            Assert.That(ShakeMeter.Smooth(times, points, 0, 5, 0.25).Value.x, Is.EqualTo(1f + 0.5f + (3f * 0.0625f)).Within(1e-4f));
            Assert.That(ShakeMeter.Smooth(times, points, 0, 2, 0.05), Is.Null, "Under three samples.");
        }

        [Test]
        public void APointGoingBackAndForth_ShakesByAboutItsReach()
        {
            // 2 mm either way every other frame.
            (double[] times, Vector3[] points) = Samples(90, i => new Vector3(i % 2 == 0 ? 0.002f : -0.002f, 1f, 0f));
            // The quadratic takes up a little of it.
            Assert.That(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125), Is.InRange(1.6f, 2.05f));
        }

        [Test]
        public void TooFewSamples_OrAMissingPoint_AreNotMeasured()
        {
            (double[] times, Vector3[] points) = Samples(90, i => Vector3.zero);
            Assert.That(float.IsNaN(ShakeMeter.Shake(times, points, times.Length, 0.25, 0.3, 0.125)), Is.True, "Under the fewest samples.");
            points[40] = new Vector3(float.NaN, 0f, 0f);
            Assert.That(float.IsNaN(ShakeMeter.Shake(times, points, times.Length, 0.25, 1.25, 0.125)), Is.True, "A point missing.");
        }

        [Test]
        public void TheLargestPart_LeavesOutWhatWasNotMeasured()
        {
            var shake = new AvatarShake(0.4f, float.NaN, 0.1f, 1.2f, float.NaN);
            Assert.That(shake.Largest, Is.EqualTo(1.2f));
            Assert.That(float.IsNaN(AvatarShake.None.Largest), Is.True);
        }

        [Test]
        public void TheMeter_MeasuresEachPartOfTheBonesAsShown()
        {
            var root = new GameObject("root");
            var bones = new Bones(root.transform);
            try
            {
                var meter = new ShakeMeter(bones, root.transform);
                for (int i = 0; i < 120; i++)
                {
                    // The right index fingertip shakes 3 mm; the left wrist swings, left out; the feet are missing.
                    bones[AvatarBone.RightIndexDistal].localPosition = new Vector3(i % 2 == 0 ? 0.003f : -0.003f, 1f, 0f);
                    bones[AvatarBone.LeftHand].localPosition = new Vector3(0.3f * (float)(i * Frame), 1f, 0f);
                    meter.Sample(i * Frame);
                }

                AvatarShake shake = meter.Measure(119 * Frame);
                Assert.That(shake.Fingers, Is.InRange(2.4f, 3.05f));
                Assert.That(shake.Wrists, Is.EqualTo(0f).Within(1e-3f), "The right wrist, still; the left left out.");
                Assert.That(shake.Elbows, Is.EqualTo(0f).Within(1e-3f));
                Assert.That(float.IsNaN(shake.Feet), Is.True, "No feet.");
                meter.Clear();
                Assert.That(float.IsNaN(meter.Measure(119 * Frame).Fingers), Is.True, "Cleared.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static (double[] Times, Vector3[] Points) Samples(int count, System.Func<int, Vector3> at)
        {
            var times = new double[count];
            var points = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                times[i] = i * Frame;
                points[i] = at(i);
            }

            return (times, points);
        }

        // Every measured bone but the feet, under the root.
        private sealed class Bones : IAvatarBoneTransforms
        {
            private readonly Dictionary<AvatarBone, Transform> _bones = new Dictionary<AvatarBone, Transform>();

            public Bones(Transform root)
            {
                foreach (AvatarBone bone in ShakeMeter.Points)
                {
                    if (bone != AvatarBone.LeftFoot && bone != AvatarBone.RightFoot)
                    {
                        var go = new GameObject(bone.ToString());
                        go.transform.SetParent(root, false);
                        _bones[bone] = go.transform;
                    }
                }
            }

            public Transform this[AvatarBone bone] => _bones[bone];

            public Transform BoneTransform(AvatarBone bone)
            {
                return _bones.TryGetValue(bone, out Transform transform) ? transform : null;
            }
        }
    }
}
