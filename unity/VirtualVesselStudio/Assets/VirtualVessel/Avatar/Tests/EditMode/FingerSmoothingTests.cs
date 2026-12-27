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
            FingerSmoothing.Track track = FingerSmoothing.Track.From(45f);
            float most = 0f;
            for (int i = 0; i < 90; i++)
            {
                float measured = 45f + ((i % 2 == 0) ? 4f : -4f);
                shown = FingerSmoothing.Step(shown, measured, Interval, ref track);
                if (i > 30)
                {
                    most = Mathf.Max(most, Mathf.Abs(shown - 45f));
                }
            }

            Assert.That(most, Is.LessThan(0.5f), "The shake left of 4°.");
        }

        [Test]
        public void AFistClosing_IsFollowedClosely()
        {
            // From open to 90° in 0.2 s, then held.
            float shown = 0f;
            FingerSmoothing.Track track = FingerSmoothing.Track.From(0f);
            for (int i = 1; i <= 7; i++)
            {
                float measured = Mathf.Min(90f, 90f * i * Interval / 0.2f);
                shown = FingerSmoothing.Step(shown, measured, Interval, ref track);
                Assert.That(measured - shown, Is.LessThan(FingerSmoothing.MinBand + 1f), $"Observation {i}: no further behind than the band.");
            }

            Assert.That(shown, Is.GreaterThan(87f), "Closed one observation after the fist is.");
        }

        [Test]
        public void AFingerReadErratically_HoldsStill()
        {
            // A thumb hidden in a fist, read anywhere from 5° to 80° from one observation to the next.
            var random = new System.Random(3);
            float shown = 40f;
            FingerSmoothing.Track track = FingerSmoothing.Track.From(40f);
            float measuredPath = 0f, shownPath = 0f, before = 40f;
            for (int i = 0; i < 60; i++)
            {
                float measured = 5f + ((float)random.NextDouble() * 75f);
                float next = FingerSmoothing.Step(shown, measured, Interval, ref track);
                if (i >= 15)
                {
                    measuredPath += Mathf.Abs(measured - before);
                    shownPath += Mathf.Abs(next - shown);
                }

                before = measured;
                shown = next;
            }

            Assert.That(track.Noise, Is.GreaterThan(FingerSmoothing.MaxBand / FingerSmoothing.NoiseBands), "Its noise is known.");
            Assert.That(shownPath, Is.LessThan(measuredPath / 3f), "Once the noise is known, the finger moves far less than its readings.");
        }

        [Test]
        public void TheBand_FollowsTheNoise_WithinItsBounds()
        {
            Assert.That(FingerSmoothing.Band(0f), Is.EqualTo(FingerSmoothing.MinBand));
            Assert.That(FingerSmoothing.Band(4f), Is.EqualTo(4f * FingerSmoothing.NoiseBands));
            Assert.That(FingerSmoothing.Band(100f), Is.EqualTo(FingerSmoothing.MaxBand));
        }

        [Test]
        public void Follow_MovesWithTheMeasurementPastTheBand_AndDriftsWithinIt()
        {
            float drift = FingerSmoothing.Follow(10f, 12f, 4f, Interval) - 10f;
            Assert.That(drift, Is.GreaterThan(0f).And.LessThan(0.2f), "Within the band, a little of the way.");

            float past = FingerSmoothing.Follow(10f, 30f, 4f, Interval);
            Assert.That(past, Is.EqualTo(26f + (4f * (drift / 2f))).Within(1e-4f), "Past it, the whole way past the band at once.");
            Assert.That(FingerSmoothing.Follow(10f, -10f, 4f, Interval), Is.EqualTo(-6f - (4f * (drift / 2f))).Within(1e-4f), "Either way.");
        }

        [Test]
        public void NoTimePassing_ChangesNothing()
        {
            FingerSmoothing.Track track = FingerSmoothing.Track.From(30f);
            Assert.That(FingerSmoothing.Step(30f, 60f, 0f, ref track), Is.EqualTo(30f));
            Assert.That(track.Last, Is.EqualTo(30f));
        }

        [Test]
        public void AMeasurementReadAgain_LeavesTheNoiseAsItWas()
        {
            FingerSmoothing.Track track = FingerSmoothing.Track.From(30f);
            FingerSmoothing.Step(30f, 40f, Interval, ref track);
            FingerSmoothing.Step(30f, 20f, Interval, ref track);
            FingerSmoothing.Track before = track;

            FingerSmoothing.Step(30f, 20f, Interval / 2f, ref track);
            Assert.That(track.Noise, Is.EqualTo(before.Noise));
            Assert.That(track.BeforeLast, Is.EqualTo(before.BeforeLast));
        }

        [Test]
        public void APose_IsSteadied_ButTheThumbsFollowShareIsTakenAsMeasured()
        {
            var shown = new FingerPose();
            var measured = new FingerPose();
            var tracks = new FingerSmoothing.Tracks();
            tracks.StartFrom(shown);
            measured.SetBend(Finger.Index, 0, 10f);
            measured.ThumbDirection = Vector3.forward;
            measured.ThumbAim = 80f;
            FingerSmoothing.Step(shown, measured, Interval, tracks);
            Assert.That(shown.Bend(Finger.Index, 0), Is.GreaterThan(0f).And.LessThan(10f), "Part of the way.");
            Assert.That(shown.ThumbDirection.z, Is.GreaterThan(0f).And.LessThan(1f), "Part of the way.");
            Assert.That(1f - shown.ThumbDirection.z, Is.LessThan(FingerSmoothing.MinBand * 1.1f / FingerSmoothing.DegreesPerPalm), "The thumb's direction weighed in degrees.");
            Assert.That(shown.ThumbAim, Is.EqualTo(80f));
        }
    }
}
