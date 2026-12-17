using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class FingerSmoothingTests
    {
        private const float Interval = 1f / 30f;

        [Test]
        public void AnAngleHeldStill_ShakesFarLess()
        {
            // 4° back and forth every other observation around 45°, as in a heart held still.
            float shown = 45f;
            float speed = 0f;
            float most = 0f;
            for (int i = 0; i < 90; i++)
            {
                float measured = 45f + ((i % 2 == 0) ? 4f : -4f);
                shown = FingerSmoothing.Step(shown, measured, Interval, ref speed);
                if (i > 30)
                {
                    most = Mathf.Max(most, Mathf.Abs(shown - 45f));
                }
            }

            Assert.That(most, Is.LessThan(1.5f), "The shake left of 4°.");
        }

        [Test]
        public void AFistClosing_IsFollowedClosely()
        {
            // From open to 90° in 0.2 s, then held.
            float shown = 0f;
            float speed = 0f;
            float measured = 0f;
            for (int i = 1; i <= 15; i++)
            {
                measured = Mathf.Min(90f, 90f * i * Interval / 0.2f);
                shown = FingerSmoothing.Step(shown, measured, Interval, ref speed);
            }

            Assert.That(shown, Is.GreaterThan(75f), "Within 0.3 s of starting to close, most of the way there.");
        }

        [Test]
        public void NoTimePassing_ChangesNothing()
        {
            float speed = 5f;
            Assert.That(FingerSmoothing.Step(30f, 60f, 0f, ref speed), Is.EqualTo(30f));
            Assert.That(speed, Is.EqualTo(5f));
        }

        [Test]
        public void APose_IsSteadied_ButTheThumbsFollowShareIsTakenAsMeasured()
        {
            var shown = new FingerPose();
            var measured = new FingerPose();
            var speeds = new FingerPose();
            measured.SetBend(Finger.Index, 0, 10f);
            measured.ThumbDirection = Vector3.forward;
            measured.ThumbAim = 80f;
            FingerSmoothing.Step(shown, measured, Interval, speeds);
            Assert.That(shown.Bend(Finger.Index, 0), Is.GreaterThan(0f).And.LessThan(10f), "Part of the way.");
            Assert.That(shown.ThumbDirection.z, Is.GreaterThan(0f).And.LessThan(1f), "Part of the way.");
            Assert.That(shown.ThumbAim, Is.EqualTo(80f));
        }
    }
}
