using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The face on the avatar: expressions, gaze, the head's turn, and timing (avatar detailed design 7.1, 7.3, 7.4, 8.4).</summary>
    public sealed class AvatarFaceTests
    {
        private const float Tolerance = 1e-4f;

        [Test]
        public void Curve_IsZeroBelow_FullAbove_AndSmoothBetween()
        {
            var curve = new ExpressionCurve(0.2f, 0.6f, 0.5f);

            Assert.That(curve.Evaluate(0.1f), Is.EqualTo(0f));
            Assert.That(curve.Evaluate(0.4f), Is.EqualTo(0.25f).Within(Tolerance), "Half way gives half the gain.");
            Assert.That(curve.Evaluate(0.9f), Is.EqualTo(0.5f));
            Assert.That(curve.Evaluate(0.25f), Is.LessThan(0.125f * 0.5f), "Slow to start, so noise near the lower end hardly shows.");
            Assert.Throws<ArgumentException>(() => new ExpressionCurve(0.5f, 0.5f));
        }

        [TestCase(1f, 0.8f, true, 0.9f, 0.9f, true)]
        [TestCase(1f, 0.2f, true, 1f, 0f, false)]
        [TestCase(0.4f, 1f, true, 0f, 1f, false)]
        [TestCase(1f, 0.8f, false, 1f, 0.8f, false)]
        public void Eyes_CloseTogether_UnlessOneClearlyWinks(float left, float right, bool sync, float expectedLeft, float expectedRight, bool together)
        {
            (float l, float r, bool t) = ExpressionMapping.Eyes(left, right, sync, 0.5f);

            Assert.That(l, Is.EqualTo(expectedLeft).Within(Tolerance));
            Assert.That(r, Is.EqualTo(expectedRight).Within(Tolerance));
            Assert.That(t, Is.EqualTo(together));
        }

        [Test]
        public void AWink_IsToldBeforeTheBlinkCurveTopsOut_AndTheOtherEyeStaysOpen()
        {
            // Both eyes show fully closed after the curve, but the tracked closing differs clearly.
            (float l, float r, bool t) = ExpressionMapping.Eyes(1f, 1f, 0.95f, 0.6f, true, 0.3f);
            Assert.That(t, Is.False);
            Assert.That(l, Is.EqualTo(1f));
            Assert.That(r, Is.EqualTo(0f), "The squint a wink brings to the other eye does not close it.");

            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.EyeBlinkLeft] = 0.95f;
            face[FaceShape.EyeBlinkRight] = 0.6f;
            ExpressionMapping.For(new FaceTuning().WithWinks(true)).Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(target[AvatarExpression.BlinkRight], Is.EqualTo(0f).Within(Tolerance));
            Assert.That(target[AvatarExpression.Blink], Is.EqualTo(0f), "Not a blink of both eyes.");

            ExpressionMapping.For(new FaceTuning()).Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Blink], Is.EqualTo(1f).Within(Tolerance), "Winks not allowed: both eyes close alike.");
        }

        [Test]
        public void AWinkAsTheUsersCameraReadsIt_IsTold_AndHeldWhileItFlickers()
        {
            // From the user's recording (2026-12-30): a closed eye read about 0.65 and the open one about 0.4.
            float wink = ExpressionMapping.Default.WinkDifference;
            (_, float open, bool together) = ExpressionMapping.Eyes(1f, 0.6f, 0.65f, 0.42f, true, wink, 0, out int side);
            Assert.That(together, Is.False);
            Assert.That(side, Is.EqualTo(-1));
            Assert.That(open, Is.EqualTo(0f), "The open eye stays open.");

            // The difference dips below it for a frame: the wink is held.
            (_, _, together) = ExpressionMapping.Eyes(1f, 1f, 0.66f, 0.55f, true, wink, side, out int held);
            Assert.That(together, Is.False);
            Assert.That(held, Is.EqualTo(-1));

            // A blink with the eyes a little apart, before and after the curve, is no wink.
            (_, _, together) = ExpressionMapping.Eyes(0.7f, 1f, 0.45f, 0.55f, true, wink, 0, out int none);
            Assert.That(together, Is.True);
            Assert.That(none, Is.Zero);

            // Nor is it held for the other eye.
            (_, _, together) = ExpressionMapping.Eyes(1f, 1f, 0.5f, 0.6f, true, wink, -1, out _);
            Assert.That(together, Is.True);
        }

        [Test]
        public void TheGazeCenter_NeedsNoLookAtTheScreenFirst_AndALookAwayMovesItLittle()
        {
            var screen = new Vector2(-0.15f, -0.5f);
            var aside = new Vector2(-0.6f, -0.3f);
            Vector2 center = FaceMemory.Start.GazeCenter;
            float learned = 0f;
            Assert.That(Vector2.Distance(center, screen), Is.LessThan(0.2f), "It starts near the tracker's usual offset.");

            // Ten seconds looking aside right at the start: the center stays within the tracker's possible offset.
            for (int i = 0; i < 300; i++)
            {
                (center, learned) = ExpressionMapping.NextGazeCenter(center, learned, aside, 1f / 30f);
            }

            Assert.That(center.x, Is.GreaterThanOrEqualTo(-ExpressionMapping.GazeCenterMaxYaw), "Never beyond the tracker's offset.");

            // Then looking at the screen brings it back within ten seconds.
            for (int i = 0; i < 300; i++)
            {
                (center, learned) = ExpressionMapping.NextGazeCenter(center, learned, screen, 1f / 30f);
            }

            Assert.That(Vector2.Distance(center, screen), Is.LessThan(0.03f), "Back at the screen.");

            // Later, a glance of ten seconds moves it only by the slowest step.
            for (int i = 0; i < 3000; i++)
            {
                (center, learned) = ExpressionMapping.NextGazeCenter(center, learned, screen, 1f / 30f);
            }

            // The other way, so the limit does not cut the step short.
            Vector2 before = center;
            for (int i = 0; i < 300; i++)
            {
                (center, learned) = ExpressionMapping.NextGazeCenter(center, learned, new Vector2(0.6f, -0.5f), 1f / 30f);
            }

            Assert.That(center.x - before.x, Is.EqualTo(ExpressionMapping.GazeCenterRate * 10f).Within(1e-3f), "A glance of ten seconds moves it this far.");
            Assert.That(ExpressionMapping.NextGazeCenter(center, learned, screen, 0f).Center, Is.EqualTo(center), "No time, no change.");
        }

        [Test]
        public void LookingAtTheScreen_KeepsTheEyesAtRest_WhateverTheGazeSetting()
        {
            var face = new FacePose();
            face[FaceShape.EyeLookDownLeft] = 0.5f;
            face[FaceShape.EyeLookDownRight] = 0.5f;
            var target = new FaceTarget();
            foreach (float gaze in new[] { 0.5f, 1f, 3f })
            {
                ExpressionMapping mapping = ExpressionMapping.For(new FaceTuning { Gaze = gaze });
                FaceMemory memory = FaceMemory.Start;
                for (int i = 0; i < 90; i++)
                {
                    memory = mapping.Evaluate(face, false, memory, 1f / 30f, target);
                }

                Assert.That(target.LookPitch, Is.EqualTo(0f).Within(0.02f), $"Gaze {gaze}: at rest looking at the screen.");

                face[FaceShape.EyeLookDownLeft] = 0.3f;
                face[FaceShape.EyeLookDownRight] = 0.3f;
                mapping.Evaluate(face, false, memory, 1f / 30f, target);
                Assert.That(target.LookPitch, Is.GreaterThan(0f), $"Gaze {gaze}: looking up from there.");
                face[FaceShape.EyeLookDownLeft] = 0.5f;
                face[FaceShape.EyeLookDownRight] = 0.5f;
            }

            ExpressionMapping.Motion.Evaluate(face, false, FaceMemory.None, 1f, target);
            Assert.That(target.LookPitch, Is.LessThan(-0.5f), "The automatic motion's gaze is taken as it is.");
        }

        [Test]
        public void ClosedEyes_Blink_AndAWink_ClosesTheMirroredEye()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.EyeBlinkLeft] = 0.95f;
            face[FaceShape.EyeBlinkRight] = 0.9f;
            ExpressionMapping.Default.Evaluate(face, mirror: true, target);
            Assert.That(target[AvatarExpression.Blink], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(0f));

            face[FaceShape.EyeBlinkRight] = 0f;
            ExpressionMapping.Default.Evaluate(face, mirror: false, target);
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(1f).Within(Tolerance), "Unmirrored, the person's left eye is the avatar's left.");
            Assert.That(target[AvatarExpression.BlinkRight], Is.EqualTo(0f));

            ExpressionMapping.Default.Evaluate(face, mirror: true, target);
            Assert.That(target[AvatarExpression.BlinkRight], Is.EqualTo(1f).Within(Tolerance), "Mirrored, it is the avatar's right, as in a mirror.");
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(0f));
        }

        [Test]
        public void TheMouthShapes_ShareOneOpening()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.JawOpen] = 0.8f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Aa], Is.EqualTo(1f).Within(Tolerance), "An open jaw alone is \"a\".");

            face[FaceShape.MouthFunnel] = 1f;
            face[FaceShape.MouthPucker] = 1f;
            face[FaceShape.MouthStretchLeft] = 1f;
            face[FaceShape.MouthStretchRight] = 1f;
            face[FaceShape.MouthSmileLeft] = 1f;
            face[FaceShape.MouthSmileRight] = 1f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            float total = target[AvatarExpression.Aa] + target[AvatarExpression.Ih] + target[AvatarExpression.Ou] + target[AvatarExpression.Ee] + target[AvatarExpression.Oh];
            Assert.That(total, Is.EqualTo(1f).Within(Tolerance), "Every shape at once is still one fully open mouth.");
            Assert.That(target[AvatarExpression.Oh], Is.GreaterThan(target[AvatarExpression.Aa]), "A rounded open mouth is \"o\".");
        }

        [Test]
        public void AClosedMouth_ShowsNoShape_WhateverTheLipsDo()
        {
            var face = new FacePose();
            var target = new FaceTarget();

            // Lips at rest give pucker and smile values well above 0 (2026-10-21).
            face[FaceShape.MouthPucker] = 0.4f;
            face[FaceShape.MouthSmileLeft] = 0.5f;
            face[FaceShape.MouthSmileRight] = 0.5f;
            face[FaceShape.MouthStretchLeft] = 0.3f;
            face[FaceShape.MouthStretchRight] = 0.3f;
            face[FaceShape.JawOpen] = 0.02f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            float total = target[AvatarExpression.Aa] + target[AvatarExpression.Ih] + target[AvatarExpression.Ou] + target[AvatarExpression.Ee] + target[AvatarExpression.Oh];
            Assert.That(total, Is.EqualTo(0f), "A closed mouth stays closed.");
            Assert.That(target[AvatarExpression.Happy], Is.GreaterThan(0f), "A closed-mouth smile still smiles.");

            face[FaceShape.JawOpen] = 0.3f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Ou], Is.GreaterThan(0f), "Once the lips part, the rounded mouth shows.");
        }

        [Test]
        public void TheIMouth_IsNotASmile_ButRaisedCheeksAre()
        {
            var face = new FacePose();
            var target = new FaceTarget();

            // Saying "i": the lips pulled sideways, the corners raised a little (2026-10-21).
            face[FaceShape.MouthStretchLeft] = 0.4f;
            face[FaceShape.MouthStretchRight] = 0.4f;
            face[FaceShape.MouthSmileLeft] = 0.35f;
            face[FaceShape.MouthSmileRight] = 0.35f;
            face[FaceShape.JawOpen] = 0.15f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Happy], Is.EqualTo(0f), "No smile, so a model's smiling eyes stay open.");
            Assert.That(target[AvatarExpression.Ee] + target[AvatarExpression.Ih], Is.GreaterThan(0f), "The mouth still shows the shape.");

            face[FaceShape.MouthStretchLeft] = 0.1f;
            face[FaceShape.MouthStretchRight] = 0.1f;
            face[FaceShape.MouthSmileLeft] = 0.8f;
            face[FaceShape.MouthSmileRight] = 0.8f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Happy], Is.GreaterThan(0.5f), "Corners raised beyond the stretch are a smile.");

            face[FaceShape.MouthStretchLeft] = 0.8f;
            face[FaceShape.MouthStretchRight] = 0.8f;
            face[FaceShape.CheekSquintLeft] = 0.6f;
            face[FaceShape.CheekSquintRight] = 0.6f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Happy], Is.EqualTo(0.8f).Within(Tolerance), "A wide grin with raised cheeks is still a smile.");
        }

        [Test]
        public void TheBrows_ShowThroughFeelings_WhichStayBelowFull()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.BrowInnerUp] = 1f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Surprised], Is.EqualTo(0.4f).Within(Tolerance), "Raised brows alone are half a surprise.");
            Assert.That(target[AvatarExpression.Sad], Is.EqualTo(0f), "Sadness also needs the frown.");

            face[FaceShape.EyeWideLeft] = 1f;
            face[FaceShape.EyeWideRight] = 1f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Surprised], Is.EqualTo(0.8f).Within(Tolerance), "Wide eyes add the rest.");

            face[FaceShape.BrowDownLeft] = 0.5f;
            face[FaceShape.BrowDownRight] = 0.5f;
            face[FaceShape.MouthSmileLeft] = 1f;
            face[FaceShape.MouthSmileRight] = 1f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Angry], Is.EqualTo(0.8f).Within(Tolerance));
            Assert.That(target[AvatarExpression.Happy], Is.EqualTo(0.8f).Within(Tolerance));
        }

        [Test]
        public void Tuning_MakesAPartAsManyTimesAsSensitive()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.EyeBlinkLeft] = 0.28f;
            face[FaceShape.EyeBlinkRight] = 0.28f;
            face[FaceShape.JawOpen] = 0.2f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            float blink = target[AvatarExpression.Blink];
            float mouth = target[AvatarExpression.Aa];

            var tuning = new FaceTuning().With(FaceTuningPart.Eyes, 2f).With(FaceTuningPart.Mouth, 2f);
            ExpressionMapping.For(tuning).Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Blink], Is.EqualTo(1f).Within(Tolerance), "Twice as sensitive: half the closing closes the eyes.");
            Assert.That(blink, Is.LessThan(0.1f));
            Assert.That(target[AvatarExpression.Aa], Is.GreaterThan(mouth));

            // A small difference between the eyes becomes a wink once winking is made easier.
            face[FaceShape.EyeBlinkLeft] = 0.5f;
            face[FaceShape.EyeBlinkRight] = 0.45f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(0f), "Both eyes alike by default.");
            ExpressionMapping.For(new FaceTuning().WithWinks(true).With(FaceTuningPart.Wink, 3f)).Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.BlinkLeft], Is.GreaterThan(target[AvatarExpression.BlinkRight]));
        }

        [Test]
        public void Winks_AreOff_UntilTheUserAllowsThem()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.EyeBlinkLeft] = 0.95f;
            face[FaceShape.EyeBlinkRight] = 0f;

            ExpressionMapping.For(new FaceTuning()).Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Blink], Is.EqualTo(0.5f).Within(Tolerance), "Off by default: both eyes close alike.");
            Assert.That(target[FacePart.EyeCloseLeft], Is.EqualTo(target[FacePart.EyeCloseRight]));

            ExpressionMapping.For(new FaceTuning().WithWinks(true)).Evaluate(face, false, target);
            Assert.That(target[FacePart.EyeCloseLeft], Is.EqualTo(1f).Within(Tolerance), "Allowed, one eye closes alone.");
            Assert.That(target[FacePart.EyeCloseRight], Is.EqualTo(0f));

            Assert.That(AvatarService.Normalized(new FaceTuning().WithWinks(true)).Winks, Is.True, "Kept when read back.");
            Assert.That(new FaceTuning().WithWinks(true), Is.Not.EqualTo(new FaceTuning()));
        }

        [Test]
        public void Tuning_StaysWithinItsRange()
        {
            var tuning = new FaceTuning().With(FaceTuningPart.Gaze, 10f).With(FaceTuningPart.Smile, 0f);

            Assert.That(tuning.Get(FaceTuningPart.Gaze), Is.EqualTo(FaceTuning.Max));
            Assert.That(tuning.Get(FaceTuningPart.Smile), Is.EqualTo(FaceTuning.Min));
            Assert.That(new FaceTuning().With(FaceTuningPart.Gaze, 0.2f).Gaze, Is.EqualTo(0.2f).Within(Tolerance), "The gaze goes below the other parts' lowest.");
            Assert.That(new FaceTuning().With(FaceTuningPart.Gaze, 0f).Gaze, Is.EqualTo(FaceTuning.GazeMin));
            Assert.That(new FaceTuning().With(FaceTuningPart.Mouth, 0.2f).Mouth, Is.EqualTo(FaceTuning.Min));
            Assert.That(new FaceTuning { Eyes = float.NaN }.Get(FaceTuningPart.Eyes), Is.EqualTo(1f));
            Assert.That(AvatarService.Normalized(null), Is.EqualTo(new FaceTuning()), "A file from before tuning reads the defaults.");
            Assert.That(AvatarService.Normalized(new FaceTuning { Mouth = 9f }).Mouth, Is.EqualTo(FaceTuning.Max));
        }

        [Test]
        public void TheEyesLook_TheSameWay_MirroredLikeTheHead_AndNotDownWhileClosing()
        {
            var face = new FacePose();
            var target = new FaceTarget();

            // Looking to the person's right: the left eye looks in, the right eye looks out.
            face[FaceShape.EyeLookInLeft] = 0.5f;
            face[FaceShape.EyeLookOutRight] = 0.5f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target.LookYaw, Is.EqualTo(1f).Within(Tolerance), "The whole of the model's eye range.");
            ExpressionMapping.Default.Evaluate(face, true, target);
            Assert.That(target.LookYaw, Is.EqualTo(-1f).Within(Tolerance));

            face[FaceShape.EyeLookDownLeft] = 0.5f;
            face[FaceShape.EyeLookDownRight] = 0.5f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target.LookPitch, Is.EqualTo(-1f).Within(Tolerance));
            face[FaceShape.EyeBlinkLeft] = 0.9f;
            face[FaceShape.EyeBlinkRight] = 0.9f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target.LookPitch, Is.EqualTo(0f).Within(Tolerance), "A closed lid is not a look down.");
        }

        [Test]
        public void TheHead_TurnsTheOtherWayInAMirror_NodsTheSame_AndStopsAtItsLimit()
        {
            Quaternion right = Quaternion.AngleAxis(30f, Vector3.up);
            Quaternion nod = Quaternion.AngleAxis(20f, Vector3.right);
            Quaternion tilt = Quaternion.AngleAxis(15f, Vector3.forward);

            AssertSame(HeadPose.FromTracking(right, false), right);
            AssertSame(HeadPose.FromTracking(right, true), Quaternion.AngleAxis(-30f, Vector3.up));
            AssertSame(HeadPose.FromTracking(nod, true), nod);
            AssertSame(HeadPose.FromTracking(tilt, true), Quaternion.AngleAxis(-15f, Vector3.forward));
            AssertSame(HeadPose.FromTracking(Quaternion.AngleAxis(120f, Vector3.up), false), Quaternion.AngleAxis(HeadPose.MaxDegrees, Vector3.up));
            AssertSame(HeadPose.FromTracking(Quaternion.AngleAxis(-120f, Vector3.up), false), Quaternion.AngleAxis(-HeadPose.MaxDegrees, Vector3.up));
            AssertSame(HeadPose.Neck(Quaternion.identity, right), Quaternion.AngleAxis(12f, Vector3.up)); // The neck takes 40% of the turn.
        }

        [Test]
        public void Presence_HoldsALostFace_ThenGoesBack_AndComesBackQuickly()
        {
            Assert.That(MotionTiming.NextPresence(0f, true, 0, 0.1f), Is.EqualTo(0.5f).Within(Tolerance), "Back in 0.2 s.");
            Assert.That(MotionTiming.NextPresence(1f, false, 0.4, 0.1f), Is.EqualTo(1f), "Held for 0.5 s.");
            Assert.That(MotionTiming.NextPresence(1f, false, 0.6, 0.1f), Is.EqualTo(0.9f).Within(Tolerance), "Then gone in 1 s.");
            Assert.That(MotionTiming.NextPresence(0.05f, false, 2, 0.1f), Is.EqualTo(0f));
            Assert.That(MotionTiming.Progress(10.0, 10.0, 0.033), Is.EqualTo(0f));
            Assert.That(MotionTiming.Progress(10.0165, 10.0, 0.033), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(MotionTiming.Progress(10.5, 10.0, 0.033), Is.EqualTo(1f), "A late observation holds the last one.");
        }

        [Test]
        public void Interval_IsTheStretchedAverageOfTheLatestOnes_WithinTheBounds()
        {
            Assert.That(MotionTiming.Interval(false, 10.2, 10.0, 4), Is.EqualTo(0.05 * MotionTiming.IntervalStretch).Within(1e-9));
            Assert.That(MotionTiming.Interval(true, 10.2, 10.0, 4), Is.EqualTo(MotionTiming.MinInterval), "Nothing to move from.");
            Assert.That(MotionTiming.Interval(false, 10.0, 10.0, 0), Is.EqualTo(MotionTiming.MinInterval));
            Assert.That(MotionTiming.Interval(false, 12.0, 10.0, 1), Is.EqualTo(MotionTiming.MaxInterval), "A long pause does not drag.");
        }

        [Test]
        public void Clock_OnObservationsUnevenlyTimed_MovesAsFastAfterAShortGapAsAfterALongOne()
        {
            // Times 70 and 25 ms apart in turn, as on the user's recording of 2026-12-09.
            var clock = new ObservationClock();
            double observed = 0.0;
            double now = 0.0;
            float afterShort = 0f;
            float afterLong = 0f;
            for (int i = 0; i < 12; i++)
            {
                observed += i % 2 == 0 ? 0.07 : 0.025;
                now += 0.05;
                clock.Tick(now);
                clock.Arrive(i == 0, observed, now);
                float progress = clock.Progress(now);
                if (i % 2 == 0)
                {
                    afterLong = progress;
                }
                else
                {
                    afterShort = progress;
                }
            }

            Assert.That(afterShort, Is.EqualTo(afterLong).Within(0.01f));
            Assert.That(afterShort, Is.LessThan(0.9f), "the move lasts about one average interval, not the 25 ms since the one before");
        }

        [Test]
        public void Motion_At60Frames_On30ObservationsASecond_TurnsTheHeadEveryFrame_Evenly()
        {
            var motion = new FaceMotion(ExpressionMapping.Default);
            var face = new FacePose { Status = TrackingStatus.Tracked, Confidence = 1f };
            const double Frame = 1.0 / 60.0;
            float before = 0f;
            for (int frame = 0; frame < 40; frame++)
            {
                // The head turns at 30° a second; an observation arrives every other frame.
                double now = 1.0 + (frame * Frame);
                if (frame % 2 == 0)
                {
                    face.Timestamp = now;
                    face.HeadRotation = Quaternion.AngleAxis((float)(now - 1.0) * 30f, Vector3.up);
                }

                motion.Update(face, false, now);
                motion.Current.Head.ToAngleAxis(out float angle, out _);
                if (frame >= 20)
                {
                    Assert.That(angle - before, Is.EqualTo(0.5f).Within(0.01f), $"Frame {frame}: a frame's share of the turn, also when an observation arrives.");
                }

                before = angle;
            }
        }

        [Test]
        public void Motion_FadesInAFoundFace_MovesBetweenObservations_AndGoesBackWhenLost()
        {
            var motion = new FaceMotion(ExpressionMapping.Default);
            var face = new FacePose();
            face.Status = TrackingStatus.Tracked;
            face.Confidence = 1f;
            face[FaceShape.JawOpen] = 1f;
            face.HeadRotation = Quaternion.AngleAxis(20f, Vector3.up);
            face.Timestamp = 1.0;

            motion.Update(face, false, 1.0);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(0f), "Nothing shown until it fades in.");
            motion.Update(face, false, 1.1);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(0.5f).Within(Tolerance));
            motion.Update(face, false, 1.2);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(1f).Within(Tolerance));
            AssertSame(motion.Current.Head, Quaternion.AngleAxis(20f, Vector3.up));

            // The next observation, 0.1 s later, is reached over that interval stretched, timed from the last frame.
            face[FaceShape.JawOpen] = 0f;
            face.Timestamp = 1.1;
            float move = (float)(0.1 * MotionTiming.IntervalStretch);
            motion.Update(face, false, 1.25);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(1f - (0.05f / move)).Within(Tolerance), "Already a frame's share when it arrives.");
            motion.Update(face, false, 1.2 + move);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(0f).Within(Tolerance));

            // Lost: held for 0.5 s after the last observation, then back to neutral over 1 s.
            face[FaceShape.JawOpen] = 1f;
            face.Timestamp = 1.4;
            motion.Update(face, false, 1.4);
            motion.Update(face, false, 1.6);
            face.Status = TrackingStatus.Lost;
            motion.Update(face, false, 1.8);
            Assert.That(motion.Presence, Is.EqualTo(1f));
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(1f).Within(Tolerance));
            motion.Update(face, false, 2.4);
            Assert.That(motion.Presence, Is.EqualTo(0.4f).Within(Tolerance));
            motion.Update(face, false, 3.0);
            Assert.That(motion.Current[AvatarExpression.Aa], Is.EqualTo(0f));
            AssertSame(motion.Current.Head, Quaternion.identity);
        }

        [Test]
        public void WithoutTracking_TheFaceIsNeutral()
        {
            var motion = new FaceMotion(ExpressionMapping.Default);

            motion.Update(null, true, 5.0);
            motion.Update(null, true, 5.1);

            Assert.That(motion.Presence, Is.EqualTo(0f));
            Assert.That(motion.Current.Weights, Has.All.EqualTo(0f));
            Assert.That(motion.Current[ExpressionSignal.EyeOpenLeft], Is.EqualTo(1f));
            Assert.That(motion.Current[ExpressionSignal.Smile], Is.EqualTo(0f));
        }

        [Test]
        public void Blinks_MoveToWhatTheModelHas()
        {
            var weights = new float[FaceTarget.ExpressionCount];
            var into = new float[FaceTarget.ExpressionCount];
            weights[(int)AvatarExpression.Blink] = 0.8f;
            Substitute(weights, into, hasBoth: false, hasEach: true);
            Assert.That(into[(int)AvatarExpression.BlinkLeft], Is.EqualTo(0.8f));
            Assert.That(into[(int)AvatarExpression.BlinkRight], Is.EqualTo(0.8f));
            Assert.That(into[(int)AvatarExpression.Blink], Is.EqualTo(0f));

            Array.Clear(weights, 0, weights.Length);
            weights[(int)AvatarExpression.BlinkLeft] = 1f;
            weights[(int)AvatarExpression.BlinkRight] = 0.1f;
            Substitute(weights, into, hasBoth: true, hasEach: false);
            Assert.That(into[(int)AvatarExpression.Blink], Is.EqualTo(0.1f), "A wink does not close both eyes.");
            Assert.That(into[(int)AvatarExpression.BlinkLeft], Is.EqualTo(0f));

            Substitute(weights, into, hasBoth: true, hasEach: true);
            Assert.That(into[(int)AvatarExpression.BlinkLeft], Is.EqualTo(1f), "A model with both kinds gets the values as they are.");
        }

        private static readonly string[] s_vroidShapes =
        {
            "Fcl_ALL_Joy", "Fcl_BRW_Angry", "Fcl_BRW_Sorrow", "Fcl_BRW_Surprised", "Fcl_EYE_Angry", "Fcl_EYE_Close",
            "Fcl_EYE_Close_R", "Fcl_EYE_Close_L", "Fcl_EYE_Joy_R", "Fcl_EYE_Joy_L", "Fcl_EYE_Spread",
            "Fcl_MTH_Fun", "Fcl_MTH_Joy", "Fcl_MTH_Sorrow", "Fcl_MTH_A", "Fcl_MTH_I", "Fcl_MTH_U", "Fcl_MTH_E", "Fcl_MTH_O",
        };

        [Test]
        public void AProfile_FitsAModelWithItsEssentialShapes_Only()
        {
            int[] indices = FacePartProfile.VRoid.Resolve(s_vroidShapes);
            Assert.That(indices[(int)FacePart.MouthSmile], Is.EqualTo(Array.IndexOf(s_vroidShapes, "Fcl_MTH_Fun")));
            Assert.That(indices[(int)FacePart.EyeCloseLeft], Is.EqualTo(Array.IndexOf(s_vroidShapes, "Fcl_EYE_Close_L")));

            string[] withoutI = Array.FindAll(s_vroidShapes, name => name != "Fcl_MTH_I");
            Assert.That(FacePartProfile.VRoid.Resolve(withoutI), Is.Null, "Without a vowel, the model keeps whole-face expressions.");
            Assert.That(FacePartProfile.Find(new[] { "Blink", "A" }), Is.Null);
            Assert.That(FacePartProfile.Find(s_vroidShapes)?.Profile, Is.SameAs(FacePartProfile.VRoid));

            string[] withoutBrows = Array.FindAll(s_vroidShapes, name => !name.StartsWith("Fcl_BRW", StringComparison.Ordinal));
            Assert.That(FacePartProfile.VRoid.Resolve(withoutBrows)[(int)FacePart.BrowUp], Is.EqualTo(-1), "Parts the model lacks are left out.");
        }

        [Test]
        public void Parts_SmileWithAClosedMouth_WithoutClosingTheEyes()
        {
            var face = new FacePose();
            var target = new FaceTarget();

            // The corners raised with the lips together, as for a closed "i" (2026-10-21).
            face[FaceShape.MouthStretchLeft] = 0.4f;
            face[FaceShape.MouthStretchRight] = 0.4f;
            face[FaceShape.MouthSmileLeft] = 0.5f;
            face[FaceShape.MouthSmileRight] = 0.5f;
            face[FaceShape.JawOpen] = 0.02f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.MouthSmile], Is.GreaterThan(0.5f), "A closed smile.");
            float open = target[FacePart.MouthA] + target[FacePart.MouthI] + target[FacePart.MouthU] + target[FacePart.MouthE] + target[FacePart.MouthO] + target[FacePart.MouthOpenSmile];
            Assert.That(open, Is.EqualTo(0f), "The mouth stays closed.");
            Assert.That(target[FacePart.EyeCloseLeft], Is.EqualTo(0f), "The eyes stay open: a smile does not close them.");

            face[FaceShape.JawOpen] = 0.5f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.MouthOpenSmile], Is.GreaterThan(target[FacePart.MouthSmile]), "Opened, it is an open smile.");
        }

        [Test]
        public void Parts_TellIFromE_ByHowFarTheMouthOpens()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.MouthStretchLeft] = 0.5f;
            face[FaceShape.MouthStretchRight] = 0.5f;

            face[FaceShape.JawOpen] = 0.1f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.MouthI], Is.GreaterThan(target[FacePart.MouthE]), "A little apart: i.");

            face[FaceShape.JawOpen] = 0.4f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.MouthE], Is.GreaterThan(target[FacePart.MouthI]), "More open: e.");
        }

        [Test]
        public void Parts_EyesCloseOnTheirOwn_AndBrowsMoveAlone()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            face[FaceShape.EyeBlinkLeft] = 0.95f;
            face[FaceShape.EyeBlinkRight] = 0.95f;
            face[FaceShape.CheekSquintLeft] = 0.6f;
            face[FaceShape.CheekSquintRight] = 0.6f;
            face[FaceShape.MouthSmileLeft] = 0.8f;
            face[FaceShape.MouthSmileRight] = 0.8f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.EyeCloseLeft], Is.EqualTo(1f).Within(Tolerance), "Closed eyes close, smiling or not.");
            Assert.That(target[FacePart.MouthSmile], Is.GreaterThan(0.5f), "The mouth smiles alone.");

            face = new FacePose();
            face[FaceShape.BrowInnerUp] = 0.5f;
            face[FaceShape.BrowOuterUpLeft] = 0.5f;
            face[FaceShape.BrowOuterUpRight] = 0.5f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.BrowUp], Is.EqualTo(1f).Within(Tolerance), "Raised brows alone.");
            Assert.That(target[FacePart.MouthSmile] + target[FacePart.EyeCloseLeft], Is.EqualTo(0f), "Nothing else moves.");

            face[FaceShape.MouthFrownLeft] = 0.3f;
            face[FaceShape.MouthFrownRight] = 0.3f;
            ExpressionMapping.Default.Evaluate(face, false, target);
            Assert.That(target[FacePart.BrowSad], Is.EqualTo(1f).Within(Tolerance), "With a frown, the brows are sad.");
            Assert.That(target[FacePart.BrowUp], Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void TheController_MovesAPartFace_ByItsShapes_WithTheExpressionsOff()
        {
            var model = new RecordingModel(s_vroidShapes);
            var controller = new AvatarController(model, ExpressionMapping.Default);
            var frame = new TrackingFrame();
            frame.Face.Status = TrackingStatus.Tracked;
            frame.Face.Timestamp = 1.0;
            frame.Face[FaceShape.JawOpen] = 1f;
            frame.Face[FaceShape.EyeBlinkLeft] = 0.95f;
            frame.Face[FaceShape.EyeBlinkRight] = 0f;

            controller.Update(frame, mirror: true, now: 1.0);
            controller.Update(frame, mirror: true, now: 1.5);

            Assert.That(controller.Expressions.Profile, Is.SameAs(FacePartProfile.VRoid));
            Assert.That(model.Shapes["Fcl_MTH_A"], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(model.Shapes["Fcl_EYE_Close_R"], Is.EqualTo(1f).Within(Tolerance), "A wink of the person's left eye closes the avatar's right, mirrored.");
            Assert.That(model.Shapes["Fcl_EYE_Close_L"], Is.EqualTo(0f));
            Assert.That(model.Weights[AvatarExpression.Aa], Is.EqualTo(0f), "Whole-face expressions stay off.");
            Assert.That(model.Weights[AvatarExpression.BlinkRight], Is.EqualTo(0f));
            Assert.That(model.Shapes.ContainsKey("Fcl_ALL_Joy"), Is.False, "Shapes outside the profile are left alone.");
        }

        [Test]
        public void TheController_TurnsTheNeckAndHead_AndSetsTheExpressionsAndGaze()
        {
            var model = new RecordingModel();
            var controller = new AvatarController(model, ExpressionMapping.Default);
            var frame = new TrackingFrame();
            frame.Face.Status = TrackingStatus.Tracked;
            frame.Face.Timestamp = 1.0;
            frame.Face.HeadRotation = Quaternion.AngleAxis(30f, Vector3.up);
            frame.Face[FaceShape.JawOpen] = 1f;
            frame.Face[FaceShape.EyeLookInLeft] = 0.5f;
            frame.Face[FaceShape.EyeLookOutRight] = 0.5f;

            controller.Update(frame, mirror: true, now: 1.0);
            controller.Update(frame, mirror: true, now: 1.5);

            AssertSame(model.Rotations[AvatarBone.Head], Quaternion.AngleAxis(-30f, Vector3.up));
            AssertSame(model.Rotations[AvatarBone.Neck], Quaternion.AngleAxis(-12f, Vector3.up));
            Assert.That(model.Weights[AvatarExpression.Aa], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(model.Yaw, Is.EqualTo(-1f).Within(Tolerance));
            Assert.That(controller.Face[ExpressionSignal.MouthOpen], Is.EqualTo(1f).Within(Tolerance), "The open mouth is in the Expression Signal.");
        }

        [Test]
        public void TheExpressionSignal_HoldsFeelingsEyesAndMouth_InTheAvatarsOwnSides()
        {
            var face = new FacePose();
            var target = new FaceTarget();
            Assert.That(target[ExpressionSignal.EyeOpenLeft], Is.EqualTo(1f), "A new face has its eyes open.");
            Assert.That(target[ExpressionSignal.MouthOpen], Is.EqualTo(0f));

            face[FaceShape.EyeBlinkLeft] = 0.95f;
            face[FaceShape.JawOpen] = 1f;
            face[FaceShape.BrowDownLeft] = 1f;
            face[FaceShape.BrowDownRight] = 1f;
            face[FaceShape.CheekSquintLeft] = 1f;
            face[FaceShape.CheekSquintRight] = 1f;
            ExpressionMapping.Default.Evaluate(face, mirror: true, target);

            Assert.That(target[ExpressionSignal.EyeOpenRight], Is.EqualTo(0f).Within(Tolerance), "Mirrored, the person's closed left eye is the avatar's right.");
            Assert.That(target[ExpressionSignal.EyeOpenLeft], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(target[ExpressionSignal.MouthOpen], Is.EqualTo(1f).Within(Tolerance));
            Assert.That(target[ExpressionSignal.Angry], Is.EqualTo(target[AvatarExpression.Angry]).And.GreaterThan(0f));
            Assert.That(target[ExpressionSignal.Smile], Is.EqualTo(target[AvatarExpression.Happy]).And.GreaterThan(0f));
            Assert.That(target[ExpressionSignal.Sad], Is.EqualTo(0f));
            Assert.That(target.Signals, Has.All.InRange(0f, 1f));

            target.SetNeutral();
            Assert.That(target[ExpressionSignal.EyeOpenRight], Is.EqualTo(1f), "A neutral face has its eyes open.");
            Assert.That(target[ExpressionSignal.Angry], Is.EqualTo(0f));
        }

        [Test]
        public void OneReadingOfTheFace_FeedsTheExpressions_TheParts_AndTheSignal()
        {
            var features = new FaceFeatures { CloseLeft = 0.2f, CloseRight = 0.6f, Jaw = 0.5f, Corners = 0.4f, BrowUp = 0.6f, BrowRaised = 0.8f, Frown = 0.4f, BrowDown = 0.3f, Sad = 0.32f };
            var target = new FaceTarget();

            ExpressionMapping.WriteExpressions(features, 0.5f, target);
            ExpressionMapping.WriteParts(features, 0.5f, target);
            ExpressionMapping.WriteSignals(features, target);

            Assert.That(target[AvatarExpression.BlinkRight], Is.EqualTo(0.6f), "Apart, each eye on its own.");
            Assert.That(target[AvatarExpression.Sad], Is.EqualTo(0.32f), "The feeling as read.");
            Assert.That(target[FacePart.BrowSad], Is.EqualTo(0.4f), "Raised inner brows with a frown.");
            Assert.That(target[FacePart.BrowUp], Is.EqualTo(0.4f).Within(Tolerance), "The rest of the raise.");
            Assert.That(target[FacePart.EyeAngry], Is.EqualTo(0.15f).Within(Tolerance));
            Assert.That(target[FacePart.MouthOpenSmile], Is.GreaterThan(0f), "Corners raised with the jaw open.");
            Assert.That(target[ExpressionSignal.EyeOpenRight], Is.EqualTo(0.4f).Within(Tolerance));
            Assert.That(target[ExpressionSignal.Sad], Is.EqualTo(0.32f));
        }

        [Test]
        public void TheExpressionSignal_IsTheSame_WhicheverWayTheModelMovesItsFace()
        {
            var parts = new AvatarController(new RecordingModel(s_vroidShapes), ExpressionMapping.Default);
            var whole = new AvatarController(new RecordingModel(), ExpressionMapping.Default);
            var frame = new TrackingFrame();
            frame.Face.Status = TrackingStatus.Tracked;
            frame.Face.Timestamp = 1.0;
            frame.Face[FaceShape.JawOpen] = 0.4f;
            frame.Face[FaceShape.EyeBlinkLeft] = 0.95f;
            frame.Face[FaceShape.EyeBlinkRight] = 0.9f;
            frame.Face[FaceShape.MouthSmileLeft] = 0.7f;
            frame.Face[FaceShape.MouthSmileRight] = 0.7f;

            foreach (AvatarController controller in new[] { parts, whole })
            {
                controller.Update(frame, mirror: false, now: 1.0);
                controller.Update(frame, mirror: false, now: 1.5);
            }

            Assert.That(parts.Expressions.Profile, Is.Not.Null);
            Assert.That(whole.Expressions.Profile, Is.Null);
            Assert.That(parts.Face.Signals, Is.EqualTo(whole.Face.Signals));
            Assert.That(parts.Face[ExpressionSignal.EyeOpenLeft], Is.EqualTo(0f).Within(Tolerance), "Both eyes closed, before any blink is moved to what the model has.");
            Assert.That(parts.Face[ExpressionSignal.Smile], Is.GreaterThan(0f));
        }

        private static void Substitute(float[] weights, float[] into, bool hasBoth, bool hasEach)
        {
            var has = new bool[FaceTarget.ExpressionCount];
            has[(int)AvatarExpression.Blink] = hasBoth;
            has[(int)AvatarExpression.BlinkLeft] = hasEach;
            has[(int)AvatarExpression.BlinkRight] = hasEach;
            ExpressionController.Substitute(weights, has, into);
        }

        private static void AssertSame(Quaternion actual, Quaternion expected)
        {
            Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(0.01f), $"{actual.eulerAngles} vs {expected.eulerAngles}");
        }

        internal sealed class RecordingModel : IAvatarModel, IAvatarRig, IAvatarExpressions, IAvatarFaceShapes
        {
            private readonly IReadOnlyList<string> _shapeNames;

            /// <param name="shapeNames">The model's face shapes; null for a model without any.</param>
            public RecordingModel(IReadOnlyList<string> shapeNames = null)
            {
                _shapeNames = shapeNames;
            }

            public Dictionary<AvatarBone, Quaternion> Rotations { get; } = new Dictionary<AvatarBone, Quaternion>();

            public Dictionary<string, float> Shapes { get; } = new Dictionary<string, float>();

            public IAvatarFaceShapes FaceShapes => _shapeNames == null ? null : this;

            public AvatarBodyShape BodyShape { get; set; }

            IReadOnlyList<string> IAvatarFaceShapes.Names => _shapeNames;

            void IAvatarFaceShapes.SetWeight(int index, float weight)
            {
                Shapes[_shapeNames[index]] = weight;
            }

            public Dictionary<AvatarExpression, float> Weights { get; } = new Dictionary<AvatarExpression, float>();

            public float Yaw { get; private set; }

            public Transform Root => null;

            public IAvatarRig Rig => this;

            public IAvatarExpressions Expressions => this;

            public AvatarModelInfo Info => null;

            public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

            public bool Has(AvatarBone bone)
            {
                return true;
            }

            public float BoneLength(AvatarBone bone)
            {
                return 0.1f;
            }

            public void SetRotation(AvatarBone bone, Quaternion rotation)
            {
                Rotations[bone] = rotation;
            }

            public bool TryGetRotation(AvatarBone bone, out Quaternion rotation)
            {
                return Rotations.TryGetValue(bone, out rotation);
            }

            public void SetRootPosition(Vector3 position)
            {
            }

            public void ResetPose()
            {
                Rotations.Clear();
            }

            public bool Has(AvatarExpression expression)
            {
                return true;
            }

            public void SetWeight(AvatarExpression expression, float weight)
            {
                Weights[expression] = weight;
            }

            public void SetLook(float yaw, float pitch)
            {
                Yaw = yaw;
            }

            public void SetVisible(bool visible)
            {
            }

            public void Apply()
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
