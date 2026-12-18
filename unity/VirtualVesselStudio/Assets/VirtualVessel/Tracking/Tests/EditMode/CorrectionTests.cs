using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Tracking.Processing;
using VirtualVessel.Tracking.Recording;

namespace VirtualVessel.Tracking.Tests
{
    /// <summary>Corrections of raw observations by the kind of input (tracking detailed design 8.4).</summary>
    public sealed class CorrectionTests
    {
        private static readonly Vector3 s_shoulder = new Vector3(0.18f, 0.45f, 0f);

        [Test]
        public void AnArmPointingAtTheCamera_IsStraightened_WithTheHandKept()
        {
            // Thrust forward, bent about 35 degrees at the elbow, as MediaPipe saw the user's arms.
            Vector3 elbow = s_shoulder + new Vector3(0f, -0.08f, 0.26f);
            Vector3 wrist = elbow + new Vector3(0f, 0.08f, 0.24f);

            Vector3 straightened = CameraAxisArmStraightening.Straightened(s_shoulder, elbow, wrist, Vector3.forward, CameraAxisArmStraightening.Start, CameraAxisArmStraightening.Full);

            Assert.That(Vector3.Angle(straightened - s_shoulder, wrist - straightened), Is.LessThan(0.5f), "Straight.");
            Assert.That(Vector3.Angle(elbow - s_shoulder, wrist - elbow), Is.GreaterThan(30f), "It was bent.");
        }

        [Test]
        public void AnArmNotPointingAtTheCamera_KeepsItsBend()
        {
            // Out sideways with the forearm bent forward, and hands clasped in front of the chest.
            Vector3 elbow = s_shoulder + new Vector3(0.28f, 0f, 0f);
            Vector3 wrist = elbow + new Vector3(0f, 0f, 0.25f);
            Assert.That(CameraAxisArmStraightening.Straightened(s_shoulder, elbow, wrist, Vector3.forward, 0.5f, 0.8f), Is.EqualTo(elbow));

            elbow = s_shoulder + new Vector3(0f, -0.25f, 0.12f);
            wrist = elbow + new Vector3(-0.2f, 0.02f, 0.14f);
            Assert.That(CameraAxisArmStraightening.Straightened(s_shoulder, elbow, wrist, Vector3.forward, 0.5f, 0.8f), Is.EqualTo(elbow));
        }

        [Test]
        public void HalfwayToTheCamera_StraightensPartly()
        {
            // Both parts at about 0.65 toward the camera: between the start (0.5) and full (0.8).
            Vector3 elbow = s_shoulder + new Vector3(0f, -0.21f, 0.2f);
            Vector3 wrist = elbow + new Vector3(0f, 0.19f, 0.19f);
            Vector3 straightened = CameraAxisArmStraightening.Straightened(s_shoulder, elbow, wrist, Vector3.forward, 0.5f, 0.8f);

            float before = Vector3.Angle(elbow - s_shoulder, wrist - elbow);
            float after = Vector3.Angle(straightened - s_shoulder, wrist - straightened);
            Assert.That(after, Is.GreaterThan(1f).And.LessThan(before));
        }

        [Test]
        public void AHandBentInDepth_LiesAlongTheForearm_KeepingItsTurnAcrossAndUp()
        {
            // The forearm out sideways and level; the hand straight on as seen from the front, but 50° toward the camera.
            Vector3 forearm = Vector3.right;
            Quaternion palm = Quaternion.LookRotation(Quaternion.AngleAxis(-50f, Vector3.up) * Vector3.right, Vector3.up);

            Quaternion aligned = HandDepthFromForearm.Aligned(forearm, palm);

            Assert.That(Vector3.Angle(aligned * Vector3.forward, forearm), Is.LessThan(0.1f), "Along the forearm.");
            Assert.That(Vector3.Angle(aligned * Vector3.up, Vector3.up), Is.LessThan(0.1f), "The back of the hand kept.");

            // Turned 30° up from the forearm as seen from the front: kept, the depth still the forearm's.
            Vector3 tilted = new Vector3(1f, 0f, 1f).normalized;
            Quaternion raised = Quaternion.LookRotation(Quaternion.AngleAxis(30f, Vector3.forward) * Vector3.right + (Vector3.forward * 0.3f), Vector3.up);
            Vector3 fingers = HandDepthFromForearm.Aligned(tilted, raised) * Vector3.forward;
            Assert.That(Vector2.SignedAngle(new Vector2(tilted.x, tilted.y), new Vector2(fingers.x, fingers.y)), Is.EqualTo(30f).Within(0.5f), "The turn across and up.");
            Assert.That(fingers.z, Is.EqualTo(tilted.z).Within(0.01f), "The forearm's lean toward the camera.");
        }

        [Test]
        public void AHandPointingAtTheCamera_TurnsLittle_AndAnUnseenForearmLeavesItAlone()
        {
            Quaternion atCamera = Quaternion.LookRotation(new Vector3(0f, 0.05f, 1f), Vector3.up);
            Vector3 fingers = HandDepthFromForearm.Aligned(Vector3.right, atCamera) * Vector3.forward;
            Assert.That(Vector3.Angle(fingers, Vector3.right), Is.LessThan(1f), "Shows almost nothing across and up: along the forearm.");

            var frame = new TrackingFrame();
            SyntheticMotion.WriteBody(frame.Body, 90f, 1.0);
            frame.RightHand.Status = TrackingStatus.Tracked;
            frame.RightHand.PalmRotation = atCamera;
            frame.Body.JointConfidence[(int)BodyJoint.RightWrist] = 0.1f;
            new HandDepthFromForearm().Apply(frame);
            Assert.That(frame.RightHand.PalmRotation, Is.EqualTo(atCamera), "Without the wrist, the hand is left as observed.");

            frame.Body.JointConfidence[(int)BodyJoint.RightWrist] = 0.9f;
            frame.Body.ImagePositions[(int)BodyJoint.RightWrist] = new Vector2(0.5f, 1.3f);
            new HandDepthFromForearm().Apply(frame);
            Assert.That(frame.RightHand.PalmRotation, Is.EqualTo(atCamera), "A wrist below the image is a guess, however visible.");
        }

        [Test]
        public void HandsTouchingEachOther_KeepTheirOwnDepth_LeanedSoTheirFingertipsMeet()
        {
            // A two-handed heart: the wrists 0.2 m apart, the hands up and bent back from forearms leaning
            // toward the camera, the index fingertips and the thumbs meeting.
            var frame = new TrackingFrame();
            SyntheticMotion.WriteBody(frame.Body, 90f, 1.0);
            Quaternion up = Quaternion.LookRotation(Vector3.up, Vector3.back);
            foreach (bool left in new[] { true, false })
            {
                HandPose hand = left ? frame.LeftHand : frame.RightHand;
                float side = left ? 1f : -1f;
                hand.Status = TrackingStatus.Tracked;
                hand.PalmRotation = up;
                hand[HandJoint.Wrist] = new Vector3(side * 0.1f, 0.3f, 0.2f);
                hand[HandJoint.MiddleMcp] = new Vector3(side * 0.1f, 0.39f, 0.2f);
                hand[HandJoint.IndexTip] = new Vector3(side * 0.01f, 0.45f, 0.2f);
                hand[HandJoint.MiddleTip] = new Vector3(side * 0.05f, 0.47f, 0.2f);
                hand[HandJoint.ThumbTip] = new Vector3(side * 0.01f, 0.3f, 0.2f);
            }

            Assert.That(HandPose.Touching(frame.LeftHand, frame.RightHand), Is.EqualTo(1f));
            new HandDepthFromForearm().Apply(frame);
            Assert.That(Quaternion.Angle(frame.LeftHand.PalmRotation, up), Is.LessThan(0.1f), "Touching, the hand's own depth.");

            // Fingertips apart only in depth still touch, as seen from the front.
            frame.RightHand[HandJoint.IndexTip] += new Vector3(0f, 0f, 0.2f);
            Assert.That(HandPose.Touching(frame.LeftHand, frame.RightHand), Is.EqualTo(1f), "Apart only in depth.");

            // Guessed leaning opposite ways in depth from wrists at the same depth, they lean alike,
            // keeping their turn across and up.
            Quaternion toward = Quaternion.LookRotation(new Vector3(0.3f, 0.8f, 0.5f), Vector3.back);
            Quaternion away = Quaternion.LookRotation(new Vector3(-0.3f, 0.8f, -0.3f), Vector3.back);
            (Quaternion l, Quaternion r) = HandDepthFromForearm.MeetInDepth(toward, away, 0.2f, 0.2f, 0.12f, 0.12f);
            Vector3 lf = l * Vector3.forward;
            Vector3 rf = r * Vector3.forward;
            float mean = ((toward * Vector3.forward).z + (away * Vector3.forward).z) * 0.5f;
            Assert.That(lf.z, Is.EqualTo(mean).Within(1e-3f));
            Assert.That(rf.z, Is.EqualTo(mean).Within(1e-3f));
            Assert.That(Vector2.Angle(new Vector2(lf.x, lf.y), new Vector2(0.3f, 0.8f)), Is.LessThan(0.1f), "Across and up kept.");

            // A heart held turned: the left wrist 0.1 m nearer the camera, the hands guessed leaning the
            // wrong way, their fingertips 0.1 m apart in depth. They lean so the fingertips meet between.
            Quaternion back = Quaternion.LookRotation(new Vector3(-0.4f, 0.8f, -0.2f), Vector3.back);
            Quaternion front = Quaternion.LookRotation(new Vector3(0.4f, 0.8f, 0.3f), Vector3.back);
            (l, r) = HandDepthFromForearm.MeetInDepth(back, front, 0.3f, 0.2f, 0.12f, 0.12f);
            lf = l * Vector3.forward;
            rf = r * Vector3.forward;
            Assert.That(0.3f + (0.12f * lf.z), Is.EqualTo(0.2f + (0.12f * rf.z)).Within(1e-3f), "The fingertips at one depth.");
            Assert.That(lf.z, Is.LessThan(0f), "The nearer hand leans away from the camera.");
            Assert.That(rf.z, Is.GreaterThan(0f), "The farther one toward it.");
            Assert.That(Vector2.Angle(new Vector2(lf.x, lf.y), new Vector2(-0.4f, 0.8f)), Is.LessThan(0.1f), "Across and up kept.");
            Assert.That(Quaternion.Angle(l, back) - Vector3.Angle(back * Vector3.forward, lf), Is.LessThan(0.1f), "Turned only as far as the fingers lean.");

            frame.RightHand[HandJoint.IndexTip] = new Vector3(-0.3f, 0.45f, 0.2f);
            frame.RightHand[HandJoint.MiddleTip] = new Vector3(-0.3f, 0.47f, 0.2f);
            frame.RightHand[HandJoint.ThumbTip] = new Vector3(-0.3f, 0.3f, 0.2f);
            Assert.That(HandPose.Touching(frame.LeftHand, frame.RightHand), Is.EqualTo(0f), "Fingertips over 1.5 palms apart.");
            frame.RightHand.Status = TrackingStatus.Lost;
            Assert.That(HandPose.Touching(frame.LeftHand, frame.RightHand), Is.EqualTo(0f), "One hand not usable.");
        }

        [Test]
        public void AHandPointingAtTheCamera_TakesTheLineAcrossItsPalmFromTheImage()
        {
            // The person's right hand reaching toward the camera, palm down: the index finger's base on the
            // person's left (-X), which is the image's right.
            Vector3 wrist = Vector3.zero;
            var index = new Vector3(-0.04f, 0f, 0.08f);
            var middle = new Vector3(0f, 0f, 0.09f);
            var little = new Vector3(0.04f, 0f, 0.08f);
            Quaternion truth = MediaPipe.MediaPipeConversion.PalmRotation(wrist, index, middle, little, left: false);
            Vector2 seen = PalmAcrossFromImage.SeenAcross(new Vector2(0.54f, 0.5f), new Vector2(0.46f, 0.5f), PalmAcrossFromImage.ImageAspect);
            Assert.That(seen.x, Is.LessThan(0f), "Toward the person's left.");
            Assert.That(seen.y, Is.EqualTo(0f).Within(1e-6f), "Level.");

            // The hand's own depth guess rolled it 100° about its fingers; the image puts it back.
            Quaternion rolled = Quaternion.AngleAxis(100f, truth * Vector3.forward) * truth;
            Quaternion corrected = PalmAcrossFromImage.Corrected(rolled, seen, left: false);
            Assert.That(Quaternion.Angle(corrected, truth), Is.LessThan(0.5f));

            // The same hand as the person's left: the back is the other way round, as the hand's points take it.
            Quaternion leftTruth = MediaPipe.MediaPipeConversion.PalmRotation(wrist, index, middle, little, left: true);
            Assert.That(Quaternion.Angle(PalmAcrossFromImage.Corrected(rolled, seen, left: true), leftTruth), Is.LessThan(0.5f));

            // Fingers up in the image's plane: the hand's own guess of its depth is kept.
            Quaternion upright = Quaternion.LookRotation(new Vector3(0.2f, 1f, 0.3f), Vector3.back);
            Assert.That(PalmAcrossFromImage.Corrected(upright, new Vector2(0f, 1f), left: false), Is.EqualTo(upright));

            // Partly toward the camera: partly turned, the fingers kept.
            Quaternion slanted = Quaternion.LookRotation(new Vector3(0f, 0.6f, 0.73f), Vector3.up);
            Quaternion partly = PalmAcrossFromImage.Corrected(slanted, new Vector2(0f, -1f), left: false);
            Assert.That(Vector3.Angle(partly * Vector3.forward, slanted * Vector3.forward), Is.LessThan(0.01f), "The fingers kept.");
            Vector3 fingers = slanted * Vector3.forward;
            var across = new Vector3(0f, -1f, fingers.y / fingers.z);
            Quaternion fully = Quaternion.LookRotation(fingers, Vector3.Cross(across, fingers));
            Assert.That(Quaternion.Angle(partly, slanted), Is.GreaterThan(1f).And.LessThan(Quaternion.Angle(fully, slanted) - 1f), "Part of the way.");
        }

        [Test]
        public void AJoint_IsSeen_OnlyVisibleAndInsideTheImage()
        {
            Assert.That(BodyPose.IsSeen(0.9f, new Vector2(0.5f, 0.5f)), Is.True);
            Assert.That(BodyPose.IsSeen(0.9f, new Vector2(0f, 1f)), Is.True, "The edge is in the image.");
            Assert.That(BodyPose.IsSeen(0.3f, new Vector2(0.5f, 0.5f)), Is.False, "Not visible enough.");
            foreach (Vector2 outside in new[] { new Vector2(-0.01f, 0.5f), new Vector2(1.01f, 0.5f), new Vector2(0.5f, -0.01f), new Vector2(0.5f, 1.2f) })
            {
                Assert.That(BodyPose.IsSeen(0.9f, outside), Is.False, $"{outside} is outside the image.");
            }
        }

        [Test]
        public void Corrections_AreChosenByWhatTheInputObserves()
        {
            ObservationCorrections camera = ObservationCorrections.For(ObservationTraits.MonocularDepth, ObservationCorrections.Catalog);
            Assert.That(camera.Corrections.OfType<CameraAxisArmStraightening>().Count(), Is.EqualTo(1));
            Assert.That(camera.Corrections.OfType<PalmAcrossFromImage>().Count(), Is.EqualTo(1));

            // Sensors on the body (mocopi, for example) have no camera axis to correct for.
            Assert.That(ObservationCorrections.For(ObservationTraits.None, ObservationCorrections.Catalog).Any, Is.False);
            Assert.That(ObservationCorrections.For(ObservationTraits.MonocularDepth, null).Any, Is.False);
        }

        [Test]
        public void Tracking_CorrectsTheCameraButRecordsWhatItObserved()
        {
            Vector3 bentElbow = AssertCorrected(ObservationTraits.MonocularDepth, out Vector3 recordedElbow, out Vector3 current, out Vector3 wrist);
            Assert.That(Vector3.Angle(current - s_shoulder, wrist - current), Is.LessThan(3f), "The arm is straightened.");
            Assert.That(recordedElbow, Is.EqualTo(bentElbow), "Recordings keep the raw observation, so a replay is corrected again.");

            AssertCorrected(ObservationTraits.None, out _, out current, out wrist);
            Assert.That(Vector3.Angle(current - s_shoulder, wrist - current), Is.GreaterThan(30f), "Another kind of input keeps what it observed.");
        }

        /// <summary>Runs tracking on a forward arm bent 35 degrees from a provider of <paramref name="traits"/>; returns the raw elbow.</summary>
        private static Vector3 AssertCorrected(ObservationTraits traits, out Vector3 recordedElbow, out Vector3 currentElbow, out Vector3 wrist)
        {
            var clock = new TrackingServiceTests.SecondsClock();
            var loop = new FrameLoop();
            TrackingFrame[] frames = SyntheticMotion.RaiseAndWaveFrames(1, 30, 0f, seed: 0);
            Vector3 elbow = s_shoulder + new Vector3(0f, -0.08f, 0.26f);
            Vector3 hand = elbow + new Vector3(0f, 0.08f, 0.24f);
            foreach (TrackingFrame frame in frames)
            {
                frame.Body[BodyJoint.RightShoulder] = s_shoulder;
                frame.Body[BodyJoint.RightElbow] = elbow;
                frame.Body[BodyJoint.RightWrist] = hand;
            }

            var provider = new TrackingReplayProvider(frames, TrackingRegions.Body, () => clock.Seconds, loop: true, traits);
            using var service = new TrackingService(provider, null, loop, clock, new TrackingSettings(), null, null, null);
            service.InitializeAsync(CancellationToken.None).Wait();
            Vector3 recorded = Vector3.zero;
            service.Observed = raw => recorded = raw.Body[BodyJoint.RightElbow];
            service.Start();
            for (int i = 0; i < 40; i++)
            {
                clock.Seconds += 1.0 / 60;
                loop.Tick(null);
            }

            recordedElbow = recorded;
            currentElbow = service.Current.Body[BodyJoint.RightElbow];
            wrist = service.Current.Body[BodyJoint.RightWrist];
            return elbow;
        }
    }
}
