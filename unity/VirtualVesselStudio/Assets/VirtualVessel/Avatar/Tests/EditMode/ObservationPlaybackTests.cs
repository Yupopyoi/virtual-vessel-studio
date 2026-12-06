using System;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Playing observations back on the clock their images were taken on (avatar detailed design 7.3).</summary>
    public sealed class ObservationPlaybackTests
    {
        private const double Frame = 1.0 / 60.0;
        private const double Observation = 1.0 / 30.0;

        [Test]
        public void TargetDelay_WaitsForMostOfTheRecentObservations_WithinTheLongest()
        {
            var at = new double[100];
            var waits = new double[100];
            var scratch = new double[100];
            for (int i = 0; i < 100; i++)
            {
                at[i] = 10.0 + (i * 0.01);
                waits[i] = 0.040 + (i * 0.0005);
            }

            // The first 40 are older than the window; of the 60 left, 95% wait at most the 57th.
            Assert.That(ObservationPlayback.TargetDelay(at, waits, 100, 10.395, scratch), Is.EqualTo(0.040 + (96 * 0.0005)).Within(1e-9));
            Assert.That(ObservationPlayback.TargetDelay(at, waits, 100, 20.0, scratch), Is.NaN, "None within the window.");

            waits[99] = 3.0;
            Assert.That(ObservationPlayback.TargetDelay(at, waits, 100, 10.985, scratch), Is.EqualTo(ObservationPlayback.MaxDelay), "A stalled source holds the avatar no further behind.");
        }

        [Test]
        public void NextDelay_FollowsTheTarget_AtMostItsSpeed()
        {
            Assert.That(ObservationPlayback.NextDelay(0.050, 0.080, 0.1), Is.EqualTo(0.055).Within(1e-9));
            Assert.That(ObservationPlayback.NextDelay(0.050, 0.020, 0.1), Is.EqualTo(0.045).Within(1e-9));
            Assert.That(ObservationPlayback.NextDelay(0.050, 0.052, 0.1), Is.EqualTo(0.052).Within(1e-9));
            Assert.That(ObservationPlayback.NextDelay(0.050, double.NaN, 0.1), Is.EqualTo(0.050), "Kept without observations.");
        }

        [Test]
        public void HandOverAt_IsWhenTheMoveTowardTheObservationStarts()
        {
            Assert.That(ObservationPlayback.HandOverAt(2.0, 2.0 - Observation), Is.EqualTo(2.0 - Observation).Within(1e-9), "At the observation before.");
            Assert.That(ObservationPlayback.HandOverAt(2.0, 1.0), Is.EqualTo(2.0 - MotionTiming.MaxInterval).Within(1e-9), "After a pause, the longest move before it.");
            Assert.That(ObservationPlayback.HandOverAt(2.0, double.NaN), Is.EqualTo(2.0 - MotionTiming.MinInterval).Within(1e-9), "The first at once.");
        }

        [Test]
        public void Head_TakenEvenly_ArrivingUnevenly_TurnsEvenlyEveryFrame()
        {
            // The head turns at 10° a second, seen 30 times a second; each observation arrives 0 to 35 ms
            // after its image was taken, as measured on the user's camera (2026-12-06).
            double[] lateness = { 0.005, 0.030, 0.012, 0.000, 0.035, 0.018, 0.026, 0.002, 0.033, 0.010 };
            var playback = new ObservationPlayback();
            var motion = new FaceMotion(ExpressionMapping.Default);
            var onArrival = new FaceMotion(ExpressionMapping.Default);
            var live = new TrackingFrame();
            live.Face.Status = TrackingStatus.Tracked;
            live.Face.Confidence = 1f;
            int taken = 0;
            float before = float.NaN;
            float slowest = float.MaxValue;
            float fastest = 0f;
            float beforeOnArrival = float.NaN;
            float slowestOnArrival = float.MaxValue;
            float fastestOnArrival = 0f;
            for (int frame = 0; frame < 300; frame++)
            {
                double now = 1.0 + (frame * Frame);
                for (int next = taken; ; next++)
                {
                    double takenAt = 1.0 + (next * Observation);
                    if (takenAt + lateness[next % lateness.Length] > now)
                    {
                        break;
                    }

                    live.Face.Timestamp = takenAt;
                    live.Face.HeadRotation = Quaternion.AngleAxis((float)(takenAt - 1.0) * 10f, Vector3.up);
                    taken = next + 1;
                }

                if (taken == 0)
                {
                    continue;
                }

                double played = playback.Update(live, now);
                motion.Update(playback.Current.Face, false, played);
                motion.Current.Head.ToAngleAxis(out float angle, out _);
                onArrival.Update(live.Face, false, now);
                onArrival.Current.Head.ToAngleAxis(out float angleOnArrival, out _);
                if (frame >= 120)
                {
                    slowest = Mathf.Min(slowest, angle - before);
                    fastest = Mathf.Max(fastest, angle - before);
                    slowestOnArrival = Mathf.Min(slowestOnArrival, angleOnArrival - beforeOnArrival);
                    fastestOnArrival = Mathf.Max(fastestOnArrival, angleOnArrival - beforeOnArrival);
                }

                before = angle;
                beforeOnArrival = angleOnArrival;
            }

            // A frame's share is 1/6°.
            Assert.That(slowestOnArrival < 0.1f && fastestOnArrival > 0.25f, Is.True, $"Moved as they arrive, frames turn from {slowestOnArrival}° to {fastestOnArrival}°.");
            Assert.That(slowest, Is.GreaterThan(0.15f), "No frame stops or slows down.");
            Assert.That(fastest, Is.LessThan(0.183f), "No frame catches up.");
            Assert.That(playback.Delay, Is.LessThan(0.1), "The delay waits for the latest arrivals, not more.");
        }

        [Test]
        public void ALostFace_IsHandedOverAtOnce()
        {
            var playback = new ObservationPlayback();
            var live = new TrackingFrame();
            live.Face.Status = TrackingStatus.Tracked;
            live.Face.Confidence = 1f;
            for (int i = 0; i < 30; i++)
            {
                // Every observation arrives 60 ms late, so the playback runs well behind.
                live.Face.Timestamp = 1.0 + (i * Observation);
                playback.Update(live, live.Face.Timestamp + 0.06);
            }

            Assert.That(playback.Delay, Is.GreaterThan(0.06));
            live.Face.Status = TrackingStatus.Lost;
            playback.Update(live, 2.1);
            Assert.That(playback.Current.Face.Status, Is.EqualTo(TrackingStatus.Lost), "Lost at once, so the avatar holds instead of playing on.");
        }

        [Test]
        public void Update_TakesNoFrame()
        {
            Assert.Throws<ArgumentNullException>(() => new ObservationPlayback().Update(null, 1.0));
        }
    }
}
