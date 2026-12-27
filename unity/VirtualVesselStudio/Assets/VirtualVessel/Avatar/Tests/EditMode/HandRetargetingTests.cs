using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The hands' turn and the forearms' twist from the tracked palms (avatar detailed design 7.1, 7.5).</summary>
    public sealed class HandRetargetingTests
    {
        // The right hand of an arm out sideways (+X): palm down is the reference pose, back of the hand up.
        private static readonly Quaternion s_palmDown = Quaternion.LookRotation(Vector3.right, Vector3.up);

        [Test]
        public void TouchingHands_LeanSoTheirFingertipsMeetInDepth_WhereTheArmsPutTheWrists()
        {
            // Half of a heart each, the fingers up and in, leaned alike; the left wrist placed 0.06 m nearer the camera.
            Quaternion left = Quaternion.FromToRotation(PoseRetargeting.RestDirection(true), new Vector3(0.5f, 0.85f, 0.1f).normalized);
            Quaternion right = Quaternion.FromToRotation(PoseRetargeting.RestDirection(false), new Vector3(-0.5f, 0.85f, 0.1f).normalized);
            var leftWrist = new Vector3(-0.09f, 1.1f, 0.26f);
            var rightWrist = new Vector3(0.09f, 1.1f, 0.2f);
            const float reach = 0.12f;

            (Quaternion l, Quaternion r) = HandRetargeting.FingertipsMeet(left, right, leftWrist, rightWrist, reach, 1f);
            Vector3 lf = l * PoseRetargeting.RestDirection(true);
            Vector3 rf = r * PoseRetargeting.RestDirection(false);
            Assert.That(leftWrist.z + (reach * lf.z), Is.EqualTo(rightWrist.z + (reach * rf.z)).Within(1e-4f), "The fingertips at one depth.");
            Assert.That(lf.z, Is.LessThan(0f), "The nearer hand leans back.");
            Assert.That(rf.z, Is.GreaterThan(0.1f), "The farther one forward.");
            Assert.That(Vector2.Angle(new Vector2(lf.x, lf.y), new Vector2(0.5f, 0.85f)), Is.LessThan(0.1f), "Across and up kept.");
            Assert.That(Quaternion.Angle(l, left), Is.EqualTo(Vector3.Angle(left * PoseRetargeting.RestDirection(true), lf)).Within(0.1f), "Turned only to lean.");

            (Quaternion half, _) = HandRetargeting.FingertipsMeet(left, right, leftWrist, rightWrist, reach, 0.5f);
            Assert.That(Quaternion.Angle(half, left), Is.EqualTo(Quaternion.Angle(l, left) * 0.5f).Within(0.1f), "As far as the weight.");
            Assert.That(HandRetargeting.FingertipsMeet(left, right, leftWrist, rightWrist, reach, 0f).Left, Is.EqualTo(left), "Not touching.");

            // Wrists far apart in depth: the lean is held to the limit.
            (l, _) = HandRetargeting.FingertipsMeet(left, right, leftWrist + new Vector3(0f, 0f, 0.5f), rightWrist, reach, 1f);
            Assert.That((l * PoseRetargeting.RestDirection(true)).z, Is.EqualTo(-HandRetargeting.MaxMeetingLean).Within(1e-4f));
        }

        [Test]
        public void TouchingFingertips_AreBroughtTogether_EachWristMovingHalfTheWay_AtMostSoFar()
        {
            var leftTip = new Vector3(-0.02f, 1.2f, 0.3f);
            var rightTip = new Vector3(0.02f, 1.21f, 0.33f);
            Vector3 by = HandRetargeting.TipsTogether(leftTip, rightTip, 0.1f, 1f);
            Assert.That(Vector3.Distance(leftTip + by, rightTip - by), Is.LessThan(1e-6f), "They meet.");

            Vector3 half = HandRetargeting.TipsTogether(leftTip, rightTip, 0.1f, 0.5f);
            Assert.That(Vector3.Distance(half, by * 0.5f), Is.LessThan(1e-6f), "As far as the weight.");
            Assert.That(HandRetargeting.TipsTogether(leftTip, rightTip, 0.01f, 1f).magnitude, Is.EqualTo(0.01f).Within(1e-6f), "At most so far.");
            Assert.That(HandRetargeting.TipsTogether(leftTip, rightTip, 0.1f, 0f), Is.EqualTo(Vector3.zero), "Not meeting.");
        }

        [Test]
        public void AHandTurnsForItsThumb_TheWayThePersonsIs_AtMostSoFar()
        {
            // The model's thumb tip straight below its index tip; the person's down and to the right.
            Vector2 apart = new Vector2(0f, -0.05f);
            float turn = HandRetargeting.ThumbTurn(apart, new Vector2(0.2f, -0.5f), 45f);
            Assert.That(turn, Is.EqualTo(Vector2.SignedAngle(Vector2.down, new Vector2(0.2f, -0.5f))).Within(0.01f));
            Assert.That(turn, Is.GreaterThan(0f), "Counterclockwise as the camera sees it.");
            Assert.That(HandRetargeting.ThumbTurn(apart, new Vector2(0.5f, -0.2f), 25f), Is.EqualTo(25f), "At most so far.");
            Assert.That(HandRetargeting.ThumbTurn(apart, new Vector2(0.1f, 0f), 25f), Is.EqualTo(0f), "The person's too near to tell.");
        }

        [Test]
        public void AHeldTurn_StaysWhileTheTargetShakes_AndFollowsItFurther()
        {
            Assert.That(HandRetargeting.Held(float.NaN, 12f, 4f), Is.EqualTo(12f), "Nothing held: the target.");
            Assert.That(HandRetargeting.Held(12f, 15f, 4f), Is.EqualTo(12f), "A shake within the band.");
            Assert.That(HandRetargeting.Held(12f, 9f, 4f), Is.EqualTo(12f), "Either way.");
            Assert.That(HandRetargeting.Held(12f, 20f, 4f), Is.EqualTo(16f), "Dragged along, the band behind.");
            Assert.That(HandRetargeting.Held(12f, 2f, 4f), Is.EqualTo(6f), "Back the other way.");
        }

        [Test]
        public void AHandsTurnForItsThumb_IsHeld_AndChangesAtALimitedRate()
        {
            float band = HandRetargeting.ThumbTurnHoldDegrees;
            float rate = HandRetargeting.ThumbTurnPerSecond;
            Assert.That(HandRetargeting.HeldTurn(float.NaN, 20f, 0.1f), Is.EqualTo(20f), "Nothing held: the target.");
            Assert.That(HandRetargeting.HeldTurn(10f, 10f + (band * 0.5f), 0.1f), Is.EqualTo(10f), "A shake within the band.");
            Assert.That(HandRetargeting.HeldTurn(0f, -25f, 0.1f), Is.EqualTo(-rate * 0.1f).Within(1e-4f), "A swing goes at the rate.");
            Assert.That(HandRetargeting.HeldTurn(0f, 25f, 10f), Is.EqualTo(25f - band).Within(1e-4f), "In time it reaches the band behind.");
        }

        [Test]
        public void AHandBentPastWhatAWristCan_IsHeldAtTheLimit()
        {
            // The forearm hanging, the palm read pointing forward and up: bent 117° as read.
            var body = new BodyTarget();
            body[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(PoseRetargeting.RestDirection(true), Vector3.down);
            Quaternion up = Quaternion.LookRotation(new Vector3(0.1f, 0.5f, 1f), Vector3.up);
            HandRetargeting.Apply(ArmSide.Left, up, 1f, body);
            Vector3 forearm = body[UpperBodyBone.LeftLowerArm] * PoseRetargeting.RestDirection(true);
            Vector3 fingers = body[UpperBodyBone.LeftHand] * PoseRetargeting.RestDirection(true);
            Assert.That(Vector3.Angle(forearm, fingers), Is.EqualTo(HandRetargeting.MaxWristBendDegrees).Within(0.5f));

            // Read bent back along it, the hand follows the forearm: which way it would lean cannot be told.
            var back = new BodyTarget();
            back[UpperBodyBone.LeftLowerArm] = body[UpperBodyBone.LeftLowerArm];
            HandRetargeting.Apply(ArmSide.Left, Quaternion.LookRotation(new Vector3(0.02f, 1f, 0.03f), Vector3.back), 1f, back);
            Vector3 backFingers = back[UpperBodyBone.LeftHand] * PoseRetargeting.RestDirection(true);
            Assert.That(Vector3.Angle(back[UpperBodyBone.LeftLowerArm] * PoseRetargeting.RestDirection(true), backFingers), Is.LessThan(1f));

            // Within the limit, as read.
            Quaternion hand = Quaternion.FromToRotation(Vector3.right, new Vector3(1f, 1f, 0f));
            Assert.That(HandRetargeting.WithinBend(hand, Vector3.right, Vector3.right, HandRetargeting.MaxWristBendDegrees), Is.EqualTo(hand));
            Quaternion far = Quaternion.FromToRotation(Vector3.right, new Vector3(-1f, 0.2f, 0f));
            Assert.That(Vector3.Angle(Vector3.right, HandRetargeting.WithinBend(far, Vector3.right, Vector3.right, 100f) * Vector3.right), Is.EqualTo(100f).Within(0.1f));
        }

        [Test]
        public void APalmDown_IsTheReferencePose()
        {
            var arm = new BodyTarget();

            HandRetargeting.Apply(ArmSide.Right, s_palmDown, 1f, arm);

            AssertSame(arm[UpperBodyBone.RightLowerArm], Quaternion.identity);
            AssertSame(arm[UpperBodyBone.RightHand], Quaternion.identity);
        }

        [Test]
        public void APalmTurnedUp_TurnsTheHandAQuarter_AndNotTheShoulder()
        {
            var arm = new BodyTarget();
            Quaternion palmUp = Quaternion.LookRotation(Vector3.right, Vector3.down);

            HandRetargeting.Apply(ArmSide.Right, palmUp, 1f, arm);

            // Turning the right palm up (supination) rolls the back of the hand from up, through back, to down.
            AssertSame(arm[UpperBodyBone.RightUpperArm], Quaternion.identity, "The shoulder is not turned.");
            AssertDirection(arm[UpperBodyBone.RightLowerArm] * Vector3.up, new Vector3(0f, 1f, -1f), "The forearm's bone half of the forearm's quarter.");
            AssertDirection(arm[UpperBodyBone.RightHand] * Vector3.up, Vector3.back, "The hand the forearm's reach, a quarter; the rest left out.");
            AssertDirection(arm[UpperBodyBone.RightHand] * Vector3.right, Vector3.right, "Still pointing along the arm.");
        }

        [Test]
        public void OnABentArm_ATwistPastTheForearmsReach_IsLeftOut()
        {
            // The right forearm bent forward from the arm out sideways; the palm reads as turned up, half a turn.
            var arm = new BodyTarget();
            arm[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, Vector3.forward);
            arm[UpperBodyBone.RightHand] = arm[UpperBodyBone.RightLowerArm];
            Quaternion lower = arm[UpperBodyBone.RightLowerArm];
            Quaternion palmUp = lower * Quaternion.LookRotation(Vector3.right, Vector3.down);

            HandRetargeting.Apply(ArmSide.Right, palmUp, 1f, arm);

            AssertSame(arm[UpperBodyBone.RightUpperArm], Quaternion.identity, "The bend sets the shoulder's twist.");
            float twisted = HandRetargeting.Twist(false, lower, arm[UpperBodyBone.RightHand] * Quaternion.LookRotation(Vector3.right, Vector3.up));
            Assert.That(twisted, Is.EqualTo(HandRetargeting.ForearmReachDegrees).Within(0.5f), "The hand a quarter turn, the forearm's reach.");
        }

        [Test]
        public void ATwistIsRead_WithinItsWrap_AndFollowedPastIt()
        {
            Quaternion lower = Quaternion.identity;
            Assert.That(HandRetargeting.Twist(false, lower, Quaternion.AngleAxis(-170f, Vector3.right) * s_palmDown), Is.EqualTo(170f).Within(0.1f), "Supination.");
            Assert.That(HandRetargeting.Twist(false, lower, Quaternion.AngleAxis(-190f, Vector3.right) * s_palmDown), Is.EqualTo(190f).Within(0.1f), "Past half a turn, still supination.");
            Assert.That(HandRetargeting.Twist(false, lower, Quaternion.AngleAxis(100f, Vector3.right) * s_palmDown), Is.EqualTo(-100f).Within(0.1f), "Pronation.");
            Assert.That(HandRetargeting.Twist(false, lower, Quaternion.AngleAxis(140f, Vector3.right) * s_palmDown), Is.EqualTo(-140f).Within(0.1f), "Palms folded down in front of the chest stay pronation.");

            // Read on from the last, a palm turning on past the wrap keeps turning the same way round.
            Assert.That(HandRetargeting.ReadTwist(false, lower, Quaternion.AngleAxis(160f, Vector3.right) * s_palmDown, -140f, out float seen), Is.EqualTo(-160f).Within(0.1f), "On down past the wrap.");
            Assert.That(seen, Is.EqualTo(1f));
            Assert.That(HandRetargeting.ReadOn(-170f, 200f), Is.EqualTo(190f).Within(0.01f), "Back from past the wrap.");
            Assert.That(HandRetargeting.ReadOn(-30f, 320f), Is.EqualTo(-30f).Within(0.01f), "Too far past it, the other way round.");
            Assert.That(HandRetargeting.ReadOn(-170f, float.NaN), Is.EqualTo(190f).Within(0.01f), "Afresh, from the wrap.");

            Assert.That(HandRetargeting.Split(60f), Is.EqualTo((60f, 0f)), "Within the reach, all on the forearm.");
            Assert.That(HandRetargeting.Split(150f), Is.EqualTo((90f, 60f)), "Past it, left out.");
            Assert.That(HandRetargeting.Split(-120f).Forearm, Is.EqualTo(-90f), "At the end of its reach right up to the wrap.");

            // Past the wrap the forearm's part folds back to where the reading is taken the other way round.
            float upper = 360f - HandRetargeting.WrapDegrees;
            float lowerWrap = -HandRetargeting.WrapDegrees;
            float far = HandRetargeting.FollowPastWrapDegrees;
            Assert.That(HandRetargeting.Split(upper + 0.01f).Forearm, Is.EqualTo(HandRetargeting.Split(upper - 0.01f).Forearm).Within(0.1f), "No jump at the wrap.");
            Assert.That(HandRetargeting.Split(lowerWrap - 0.01f).Forearm, Is.EqualTo(HandRetargeting.Split(lowerWrap + 0.01f).Forearm).Within(0.1f));
            Assert.That(HandRetargeting.Split(upper + far - 0.01f).Forearm, Is.EqualTo(HandRetargeting.Split(upper + far - 360f).Forearm).Within(0.1f), "Nor where it is read the other way round.");
            Assert.That(HandRetargeting.Split(lowerWrap - far + 0.01f).Forearm, Is.EqualTo(HandRetargeting.Split(lowerWrap - far + 360f).Forearm).Within(0.1f));
        }

        [Test]
        public void APalmTurningOnPastTheWrap_TurnsTheHandWithoutAJump()
        {
            // The right palm turned up and on, 5° a frame, to 100° past the wrap and back.
            var steps = new System.Collections.Generic.List<float>();
            for (int i = 0; i <= 44; i++)
            {
                steps.Add(150f + (i * 5f));
            }

            for (int i = 43; i >= 0; i--)
            {
                steps.Add(150f + (i * 5f));
            }

            float last = float.NaN;
            Quaternion before = Quaternion.identity;
            float most = 0f;
            for (int i = 0; i < steps.Count; i++)
            {
                var arm = new BodyTarget();
                last = HandRetargeting.Apply(ArmSide.Right, Quaternion.AngleAxis(-steps[i], Vector3.right) * s_palmDown, 1f, arm, last);
                if (i > 0)
                {
                    most = Mathf.Max(most, Quaternion.Angle(before, arm[UpperBodyBone.RightHand]));
                }

                before = arm[UpperBodyBone.RightHand];
            }

            Assert.That(most, Is.LessThan(10f), "Each frame's turn of the hand.");
        }

        [Test]
        public void BendingTheWristUpOrDown_DoesNotChangeTheTwist()
        {
            // The right forearm along +X; the palm turned up 60°, then the wrist bent about the line across
            // the palm (the palm's own X) up to 100° either way: only the twist turns the palm about the forearm.
            Quaternion lower = Quaternion.identity;
            Quaternion twisted = Quaternion.AngleAxis(-60f, Vector3.right) * s_palmDown;
            foreach (float bend in new[] { -100f, -60f, 0f, 60f, 100f })
            {
                Quaternion bent = twisted * Quaternion.AngleAxis(bend, Vector3.right);
                Assert.That(HandRetargeting.Twist(false, lower, bent), Is.EqualTo(60f).Within(0.1f), $"Bent {bend}°.");
            }

            // Turned sideways until the line across the palm lies along the forearm, there is no twist to read.
            Quaternion sideways = s_palmDown * Quaternion.AngleAxis(90f, Vector3.up);
            Assert.That(HandRetargeting.Twist(false, lower, sideways), Is.EqualTo(0f).Within(0.1f));
        }

        [Test]
        public void ThePresence_BlendsFromFollowingTheForearm_ToThePalm()
        {
            Quaternion palmUp = Quaternion.LookRotation(Vector3.right, Vector3.down);
            var hidden = new BodyTarget();
            var half = new BodyTarget();

            HandRetargeting.Apply(ArmSide.Right, palmUp, 0f, hidden);
            HandRetargeting.Apply(ArmSide.Right, palmUp, 0.5f, half);

            AssertSame(hidden[UpperBodyBone.RightLowerArm], Quaternion.identity, "Not seen: no twist.");
            AssertSame(hidden[UpperBodyBone.RightHand], Quaternion.identity, "The hand follows the forearm.");
            Assert.That(Quaternion.Angle(half[UpperBodyBone.RightLowerArm], Quaternion.identity), Is.EqualTo(22.5f).Within(0.1f), "Half of the forearm bone's eighth.");
        }

        [Test]
        public void InAMirror_ThePersonsOtherHand_MovesTheAvatarsHand_Reflected()
        {
            var frame = new TrackingFrame();
            Hand(frame.RightHand, Quaternion.LookRotation(Vector3.right, Vector3.down), 1.0);
            Hand(frame.LeftHand, Quaternion.LookRotation(Vector3.left, Vector3.up), 1.0);

            Assert.That(HandRetargeting.PersonHand(frame, ArmSide.Left, mirror: true), Is.SameAs(frame.RightHand));
            Assert.That(HandRetargeting.PersonHand(frame, ArmSide.Left, mirror: false), Is.SameAs(frame.LeftHand));
            Assert.That(HandRetargeting.TryPalm(frame.RightHand, mirror: true, out Quaternion palm), Is.True);
            AssertDirection(palm * Vector3.forward, Vector3.left, "The fingers reflected to the avatar's left.");
            AssertDirection(palm * Vector3.up, Vector3.down, "The palm still up.");

            frame.RightHand.Status = TrackingStatus.Lost;
            Assert.That(HandRetargeting.TryPalm(frame.RightHand, mirror: true, out _), Is.False);
        }

        [Test]
        public void ALostHand_Holds_ThenFollowsTheForearm_AndComesBack()
        {
            var frame = new TrackingFrame();
            var motion = new HandMotion();
            Quaternion palmUp = Quaternion.LookRotation(Vector3.right, Vector3.down);
            Hand(frame.RightHand, palmUp, 1.0);
            motion.Update(frame, mirror: false, now: 1.0);
            motion.Update(frame, mirror: false, now: 1.3);
            Assert.That(motion.RightPresence, Is.EqualTo(1f));
            AssertSame(motion.RightPalm, palmUp);

            frame.RightHand.Status = TrackingStatus.Lost;
            motion.Update(frame, mirror: false, now: 1.4);
            Assert.That(motion.RightPresence, Is.EqualTo(1f), "Held.");
            for (int tenths = 15; tenths <= 30; tenths++)
            {
                motion.Update(frame, mirror: false, now: tenths / 10.0);
            }

            Assert.That(motion.RightPresence, Is.EqualTo(0f), "Then the hand follows the forearm.");

            Hand(frame.RightHand, s_palmDown, 3.1);
            motion.Update(frame, mirror: false, now: 3.1);
            AssertSame(motion.RightPalm, s_palmDown, "Starts from the palm seen again.");
            motion.Update(frame, mirror: false, now: 3.4);
            Assert.That(motion.RightPresence, Is.EqualTo(1f), "Back in 0.2 s.");
        }

        [Test]
        public void ALostHand_IsCarriedByItsForearm_AndASeenOneIsNot()
        {
            var frame = new TrackingFrame();
            var motion = new HandMotion();
            var body = new BodyTarget();
            Quaternion palmUp = Quaternion.LookRotation(Vector3.right, Vector3.down);
            Hand(frame.RightHand, palmUp, 1.0);
            motion.Update(frame, mirror: false, now: 1.0);
            motion.FollowForearms(body);
            motion.Update(frame, mirror: false, now: 1.3);
            body[UpperBodyBone.RightLowerArm] = Quaternion.AngleAxis(30f, Vector3.forward);
            motion.FollowForearms(body);
            AssertSame(motion.RightPalm, palmUp, "Seen: as tracked.");

            frame.RightHand.Status = TrackingStatus.Lost;
            Quaternion swing = Quaternion.AngleAxis(-70f, Vector3.forward);
            motion.Update(frame, mirror: false, now: 1.35);
            body[UpperBodyBone.RightLowerArm] = swing * body[UpperBodyBone.RightLowerArm];
            motion.FollowForearms(body);
            AssertSame(motion.RightPalm, swing * palmUp, "Lost: turned with the forearm.");
            motion.Update(frame, mirror: false, now: 1.4);
            AssertSame(motion.RightPalm, swing * palmUp, "And held there.");
        }

        [Test]
        public void AShownPalm_TurnsAtMostItsSpeed()
        {
            var frame = new TrackingFrame();
            var motion = new HandMotion();
            Hand(frame.RightHand, s_palmDown, 1.0);
            motion.Update(frame, mirror: false, now: 1.0);
            motion.Update(frame, mirror: false, now: 1.5);

            // At 60 frames a second with 30 observations, a quarter turn arrives.
            const double Frame = 1.0 / 60.0;
            Hand(frame.RightHand, s_palmDown, 1.6 - (2 * Frame));
            motion.Update(frame, mirror: false, now: 1.6 - (2 * Frame));
            motion.Update(frame, mirror: false, now: 1.6 - Frame);
            Hand(frame.RightHand, Quaternion.LookRotation(Vector3.right, Vector3.down), 1.6);
            motion.Update(frame, mirror: false, now: 1.6);

            Assert.That(Quaternion.Angle(motion.RightPalm, s_palmDown), Is.EqualTo(HandMotion.MaxDegreesPerSecond / 60f).Within(0.5f), "A sixtieth of a second's turn, not half a turn.");
        }

        [Test]
        public void TheController_TurnsTheHand_AndTwistsTheForearm()
        {
            var model = new AvatarFaceTests.RecordingModel();
            var controller = new AvatarController(model, ExpressionMapping.Default);
            var frame = new TrackingFrame();
            SyntheticMotion.WriteArms(frame.Body, Vector3.down, Vector3.down, Vector3.right, Vector3.right, 1.0);
            Hand(frame.RightHand, Quaternion.LookRotation(Vector3.right, Vector3.down), 1.0);

            controller.Update(frame, mirror: false, now: 1.0);
            controller.Update(frame, mirror: false, now: 1.5);

            AssertDirection(model.Rotations[AvatarBone.RightHand] * Vector3.up, Vector3.back, "The hand a quarter turn.");
            AssertSame(model.Rotations[AvatarBone.RightUpperArm], Quaternion.identity, "Not the shoulder.");
            AssertSame(model.Rotations[AvatarBone.LeftHand], model.Rotations[AvatarBone.LeftLowerArm], "The unseen left hand follows its forearm.");
        }

        private static void Hand(HandPose hand, Quaternion palm, double time)
        {
            hand.Status = TrackingStatus.Tracked;
            hand.Confidence = 0.9f;
            hand.Timestamp = time;
            hand.PalmRotation = palm;
        }

        private static void AssertSame(Quaternion actual, Quaternion expected, string message = null)
        {
            Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(0.05f), $"{message} {actual.eulerAngles} vs {expected.eulerAngles}");
        }

        private static void AssertDirection(Vector3 actual, Vector3 expected, string message = null)
        {
            Assert.That(Vector3.Angle(actual, expected), Is.LessThan(0.5f), $"{message} {actual} vs {expected}");
        }
    }
}
