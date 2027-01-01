using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The fingers from the tracked hand (avatar detailed design 7.5).</summary>
    public sealed class FingerTests
    {
        private const float Tolerance = 1.5f;

        [Test]
        public void TheThumbsBendInTheImage_ShowsWhileTheHandsTouch()
        {
            // A straight thumb in depth, bent 30° at its middle and 45° at its end joint in the image (16:9).
            HandPose hand = Hand(bends: 0f, middleBends: 0f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            Vector2 Image(float x, float y) => new Vector2(x / HandPose.ImageAspect, y);
            Vector2 cmc = new Vector2(0.4f, 0.5f);
            Vector2 mcp = cmc + new Vector2(0.03f, 0f);
            Vector2 ip = mcp + (Vector2)(Quaternion.Euler(0f, 0f, -30f) * new Vector2(0.03f, 0f));
            Vector2 tip = ip + (Vector2)(Quaternion.Euler(0f, 0f, -75f) * new Vector2(0.02f, 0f));
            hand.ImagePositions[(int)HandJoint.ThumbCmc] = Image(cmc.x, cmc.y);
            hand.ImagePositions[(int)HandJoint.ThumbMcp] = Image(mcp.x, mcp.y);
            hand.ImagePositions[(int)HandJoint.ThumbIp] = Image(ip.x, ip.y);
            hand.ImagePositions[(int)HandJoint.ThumbTip] = Image(tip.x, tip.y);

            (float middle, float end) = FingerRetargeting.SeenThumbBends(hand.ImagePositions, HandPose.ImageAspect);
            Assert.That(middle, Is.EqualTo(30f).Within(0.1f));
            Assert.That(end, Is.EqualTo(45f).Within(0.1f));

            var apart = new FingerPose();
            var touching = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, apart);
            FingerRetargeting.TryMeasure(hand, left: false, touching, touching: 1f);
            Assert.That(apart.Bend(Finger.Thumb, 1), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(apart.Bend(Finger.Thumb, 2), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(touching.Bend(Finger.Thumb, 1), Is.EqualTo(30f).Within(Tolerance));
            Assert.That(touching.Bend(Finger.Thumb, 2), Is.EqualTo(45f).Within(Tolerance));
        }

        [Test]
        public void AThumbsCurl_IsAcrossAndUpAsSeen_Mirrored_AndNoneWhileStraight()
        {
            // The thumb runs to the image's right, and its tip turns down.
            Vector3 mirrored = FingerRetargeting.ThumbCurl(SeenThumb(45f), HandPose.ImageAspect, mirror: true);
            Assert.That(mirrored.magnitude, Is.EqualTo(1f).Within(0.001f), "Bent far enough to tell.");
            Assert.That(mirrored.y, Is.LessThan(-0.8f), "Down as seen.");
            Assert.That(mirrored.z, Is.EqualTo(0f));

            Vector3 same = FingerRetargeting.ThumbCurl(SeenThumb(45f), HandPose.ImageAspect, mirror: false);
            Assert.That(Vector3.Distance(same, new Vector3(-mirrored.x, mirrored.y, 0f)), Is.LessThan(0.001f), "Reflected without a mirror.");
            Assert.That(FingerRetargeting.ThumbCurl(SeenThumb(-45f), HandPose.ImageAspect, mirror: true).y, Is.GreaterThan(0.8f), "A tip turned up curls up.");

            Assert.That(FingerRetargeting.ThumbCurl(SeenThumb(FingerRetargeting.CurlFrom - 1f), HandPose.ImageAspect, mirror: true), Is.EqualTo(Vector3.zero), "Too straight to tell.");
            float between = (FingerRetargeting.CurlFrom + FingerRetargeting.CurlFully) / 2f;
            Assert.That(FingerRetargeting.ThumbCurl(SeenThumb(between), HandPose.ImageAspect, mirror: true).magnitude, Is.EqualTo(0.5f).Within(0.01f), "Counting gradually.");
        }

        [Test]
        public void AThumbsCurl_IsMeasured_OnlyWhileTheHandsTouch()
        {
            HandPose hand = Hand(bends: 0f, middleBends: 0f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            SeenThumb(45f).CopyTo(hand.ImagePositions, 0);
            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.ThumbCurl, Is.EqualTo(Vector3.zero));
            FingerRetargeting.TryMeasure(hand, left: false, pose, touching: 1f);
            Assert.That(pose.ThumbCurl.magnitude, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void AThumbsJoints_BendTheWayItCurls_HoweverTheHandIsTurned()
        {
            foreach (ArmSide side in new[] { ArmSide.Left, ArmSide.Right })
            {
                FingerRest rest = FingerRest.Of(null, side);
                foreach (float turned in new[] { 0f, 90f, 200f })
                {
                    Quaternion hand = Quaternion.Euler(turned, 20f, 10f);
                    var pose = new FingerPose { ThumbDirection = Vector3.right, ThumbAim = 100f, ThumbCurl = Vector3.down };
                    pose.SetBend(Finger.Thumb, 1, 30f);
                    pose.SetBend(Finger.Thumb, 2, 40f);
                    var rotations = new Quaternion[15];
                    FingerRetargeting.Rotations(rest, hand, pose, rotations);
                    Vector3 Pointing(int joint) => rotations[((int)Finger.Thumb * 3) + joint] * rest.Direction(Finger.Thumb, joint);

                    Assert.That(Pointing(1).y, Is.LessThan(Pointing(0).y - 0.2f), $"Turned {turned}: the middle joint bends down.");
                    Assert.That(Pointing(2).y, Is.LessThan(Pointing(1).y - 0.2f), $"Turned {turned}: and the end joint further.");
                }
            }
        }

        [Test]
        public void TheLittleFingersBendInTheImage_ShowsWhileTheHandsTouch_AsFarAsTheRingFinger()
        {
            // The other fingers bent 60° at the middle joint; the little finger straight in depth and bent
            // 60° at its middle joint in the image (16:9).
            HandPose hand = Hand(bends: 0f, middleBends: 60f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            int first = (int)HandJoint.LittleMcp;
            Vector3 along = hand.Positions[first].normalized;
            for (int joint = 1; joint <= 3; joint++)
            {
                hand.Positions[first + joint] = hand.Positions[first] + (along * 0.03f * joint);
            }

            Vector2 knuckle = new Vector2(0.5f, 0.5f);
            Vector2 middle = knuckle + new Vector2(0f, -0.04f);
            Vector2 end = middle + (Vector2)(Quaternion.Euler(0f, 0f, 60f) * new Vector2(0f, -0.03f));
            hand.ImagePositions[first] = new Vector2(knuckle.x / HandPose.ImageAspect, knuckle.y);
            hand.ImagePositions[first + 1] = new Vector2(middle.x / HandPose.ImageAspect, middle.y);
            hand.ImagePositions[first + 2] = new Vector2(end.x / HandPose.ImageAspect, end.y);

            Assert.That(FingerRetargeting.SeenBend(hand.ImagePositions, HandPose.ImageAspect, first, first + 1, first + 2), Is.EqualTo(60f).Within(0.1f));

            var apart = new FingerPose();
            var touching = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, apart);
            FingerRetargeting.TryMeasure(hand, left: false, touching, touching: 1f);
            float Total(FingerPose pose, Finger finger) => pose.Bend(finger, 0) + pose.Bend(finger, 1);

            // Seen, the little finger would bend past the ring finger (75 against 59); it stops there.
            Assert.That(Total(apart, Finger.Little), Is.LessThan(Total(apart, Finger.Ring) - 30f));
            Assert.That(Total(touching, Finger.Little), Is.EqualTo(Total(touching, Finger.Ring)).Within(Tolerance));
            Assert.That(Total(touching, Finger.Ring), Is.EqualTo(Total(apart, Finger.Ring)).Within(0.01f));
            Assert.That(touching.Bend(Finger.Index, 1), Is.EqualTo(apart.Bend(Finger.Index, 1)).Within(0.01f));
        }

        [Test]
        public void AnOpenHand_IsStraight()
        {
            HandPose hand = Hand(bends: 0f, middleBends: 0f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);

            var pose = new FingerPose();
            Assert.That(FingerRetargeting.TryMeasure(hand, left: false, pose), Is.True);

            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    Assert.That(pose.Bend(finger, joint), Is.EqualTo(0f).Within(Tolerance), $"{finger} {joint}");
                }

            }

            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(0f), "An open thumb does not fold.");
            Assert.That(pose.Bend(Finger.Thumb, 1), Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void Arc_SharesTheTotalBend_SoAHookAndItsOppositeMatch()
        {
            (float hookBase, float hookMiddle) = FingerRetargeting.Arc(26f, 48f);
            (float bentBase, float bentMiddle) = FingerRetargeting.Arc(48f, 26f);

            Assert.That((hookBase, hookMiddle), Is.EqualTo((bentBase, bentMiddle)));
            Assert.That(hookBase + hookMiddle, Is.EqualTo(74f).Within(0.01f));
            Assert.That(FingerRetargeting.Arc(0f, 0f), Is.EqualTo((0f, 0f)), "An open hand.");
            (float fistBase, float fistMiddle) = FingerRetargeting.Arc(FingerRetargeting.MaxBaseBend, FingerRetargeting.MaxMiddleBend);
            Assert.That(fistBase, Is.EqualTo(FingerRetargeting.MaxBaseBend).Within(0.01f), "A fist.");
            Assert.That(fistMiddle, Is.EqualTo(FingerRetargeting.MaxMiddleBend).Within(0.01f));
        }

        [Test]
        public void ThumbDirection_IsInRootSpace_AndMirrored()
        {
            Assert.That(Vector3.Distance(FingerRetargeting.ThumbDirection(new Vector3(2f, -1f, 2f), false), new Vector3(2f, -1f, 2f) / 3f), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(FingerRetargeting.ThumbDirection(new Vector3(2f, -1f, 2f), true), new Vector3(-2f, -1f, 2f) / 3f), Is.LessThan(0.001f));
        }

        [Test]
        public void TheThumb_PointsThatWay_WhateverTheHandShownDoes()
        {
            FingerRest rest = FingerRest.Of(null, ArmSide.Right);
            var rotations = new Quaternion[FingerPose.FingerCount * FingerPose.JointCount];
            Vector3 down = new Vector3(0.6f, -0.8f, 0f);
            var pose = new FingerPose { ThumbDirection = down, ThumbAim = 100f };
            Quaternion hand = Quaternion.Euler(20f, 40f, -30f);

            FingerRetargeting.Rotations(rest, hand, pose, rotations);
            Assert.That(Vector3.Angle(rotations[0] * rest.Direction(Finger.Thumb, 0), down), Is.LessThan(0.1f));

            pose.ThumbAim = 0f;
            FingerRetargeting.Rotations(rest, hand, pose, rotations);
            Assert.That(Quaternion.Angle(rotations[0], hand), Is.LessThan(0.1f), "Without aim the thumb keeps the model's direction.");
        }
        [Test]
        public void AnUntuckedThumb_FollowsTheHand_AndAHandNotSeenDoesNot()
        {
            var pose = new FingerPose();
            HandPose open = Hand(bends: 0f, middleBends: 0f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);

            FingerRetargeting.TryMeasure(open, left: false, pose);

            Assert.That(pose.ThumbAim, Is.EqualTo(100f));
            Assert.That(FingerPose.Relaxed.ThumbAim, Is.EqualTo(0f));
        }

        [Test]
        public void HiddenFingers_FollowTheNearSeenOnes_AsFarAsHidden_AndNoneSeenKeepTheirOwn()
        {
            var pose = new FingerPose();
            SetMiddleBends(pose, 10f, 20f, 30f, 40f);
            FingerRetargeting.FollowSeenFingers(new Vector4(1f, 1f, 1f, 0f), pose);
            Assert.That(pose.Bend(Finger.Index, 1), Is.EqualTo(40f).Within(Tolerance), "Only the little finger is seen.");
            Assert.That(pose.Bend(Finger.Ring, 1), Is.EqualTo(40f).Within(Tolerance));
            Assert.That(pose.Bend(Finger.Little, 1), Is.EqualTo(40f), "A finger seen keeps its own.");

            SetMiddleBends(pose, 10f, 20f, 30f, 40f);
            FingerRetargeting.FollowSeenFingers(new Vector4(0f, 1f, 0f, 0f), pose);
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo(((10f + 30f) + (40f * 0.25f)) / 2.25f).Within(Tolerance), "Its neighbors on both sides, the next one a quarter as much.");

            SetMiddleBends(pose, 10f, 20f, 30f, 40f);
            FingerRetargeting.FollowSeenFingers(new Vector4(0f, 0.5f, 0f, 0f), pose);
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo((20f + (((10f + 30f) + (40f * 0.25f)) / 2.25f)) * 0.5f).Within(Tolerance), "Half hidden: halfway.");

            SetMiddleBends(pose, 10f, 20f, 30f, 40f);
            FingerRetargeting.FollowSeenFingers(Vector4.one, pose);
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo(20f));
        }

        [Test]
        public void AFingerHalfHidden_MovesItsFollowersGradually_NotByJumps()
        {
            // The middle and index fingers hidden, the ring finger becoming hidden behind the little finger:
            // as it goes, the other two move steadily from the ring finger's bend toward the little finger's.
            float previous = float.NaN;
            for (float ring = 0f; ring <= 1.001f; ring += 0.1f)
            {
                var pose = new FingerPose();
                SetMiddleBends(pose, 60f, 60f, 43f, 27f);
                FingerRetargeting.FollowSeenFingers(new Vector4(1f, 1f, ring, 0f), pose);
                float middle = pose.Bend(Finger.Middle, 1);
                if (!float.IsNaN(previous))
                {
                    Assert.That(Mathf.Abs(middle - previous), Is.LessThan(5f), $"At {ring:F1} hidden: steadily, not in a jump.");
                }

                previous = middle;
            }

            Assert.That(previous, Is.EqualTo(27f).Within(Tolerance));
        }

        private static void SetMiddleBends(FingerPose pose, float index, float middle, float ring, float little)
        {
            pose.SetBend(Finger.Index, 1, index);
            pose.SetBend(Finger.Middle, 1, middle);
            pose.SetBend(Finger.Ring, 1, ring);
            pose.SetBend(Finger.Little, 1, little);
        }

        [Test]
        public void HiddenFingers_AreThoseBehindOthers_InAHandSeenEdgeOn()
        {
            HandPose hand = EdgeOnHand(new[] { 0.2f, 0.4f, 0.6f, 0.8f });
            Assert.That(FingerRetargeting.HiddenFingers(hand), Is.EqualTo(new Vector4(1f, 1f, 1f, 0f)), "The little finger is the nearest, and hides the rest.");

            hand = EdgeOnHand(new[] { 0.8f, 0.6f, 0.4f, 0.2f });
            Assert.That(FingerRetargeting.HiddenFingers(hand), Is.EqualTo(new Vector4(0f, 1f, 1f, 1f)));
        }

        [Test]
        public void AJointReadRightAtTheReach_HidesItsFingerHalfway()
        {
            // The little finger in front; the ring finger's joints at the reach from it in the image, the
            // others' far off. Read at the reach on one observation and just inside it on the next, the
            // finger was hidden and then not; now it goes gradually.
            HandPose hand = EdgeOnHand(new[] { 0.2f, 0.4f, 0.6f, 0.8f });
            float reach = 0.1f * FingerRetargeting.HiddenReach;
            for (int finger = 0; finger < 3; finger++)
            {
                for (int joint = 1; joint < 4; joint++)
                {
                    int at = (int)HandJoint.IndexMcp + (finger * 4) + joint;
                    float off = finger == 2 ? reach : reach * 3f * (finger + 1);
                    hand.ImagePositions[at] += new Vector2(off, 0f);
                }
            }

            Vector4 atReach = FingerRetargeting.HiddenFingers(hand);
            Assert.That(atReach.z, Is.EqualTo(0.5f).Within(0.01f), "Each joint half covered: one and a half of two.");
            Assert.That(atReach.x, Is.EqualTo(0f));

            for (int joint = 1; joint < 4; joint++)
            {
                hand.ImagePositions[(int)HandJoint.RingMcp + joint] -= new Vector2(reach * 0.02f, 0f);
            }

            Assert.That(FingerRetargeting.HiddenFingers(hand).z, Is.EqualTo(atReach.z).Within(0.1f), "Just inside the reach: about the same.");
        }

        [Test]
        public void HiddenFingers_NeedAHandSeenEdgeOn()
        {
            HandPose hand = EdgeOnHand(new[] { 0.2f, 0.4f, 0.6f, 0.8f });
            hand[HandJoint.IndexMcp] = new Vector3(0.05f, 0.1f, 0f);
            hand[HandJoint.LittleMcp] = new Vector3(-0.05f, 0.1f, 0f);

            Assert.That(FingerRetargeting.HiddenFingers(hand), Is.EqualTo(Vector4.zero), "A hand facing the camera shows its fingers; one folded behind the palm is folded.");
        }

        private static HandPose EdgeOnHand(float[] depths)
        {
            var hand = new HandPose();
            hand.ImagePositions[(int)HandJoint.Wrist] = new Vector2(0.5f, 0.5f);
            hand.ImagePositions[(int)HandJoint.MiddleMcp] = new Vector2(0.5f, 0.4f);
            hand[HandJoint.Wrist] = Vector3.zero;
            hand[HandJoint.IndexMcp] = new Vector3(0f, 0.1f, depths[0] * 0.1f);
            hand[HandJoint.LittleMcp] = new Vector3(0f, 0.1f, depths[3] * 0.1f);
            for (int finger = 0; finger < 4; finger++)
            {
                int first = (int)HandJoint.IndexMcp + (finger * 4);
                for (int joint = 1; joint < 4; joint++)
                {
                    hand.ImagePositions[first + joint] = new Vector2(0.5f, 0.38f - (joint * 0.02f));
                    hand.Positions[first + joint] = new Vector3(0f, 0.1f + (joint * 0.02f), depths[finger]);
                }
            }

            return hand;
        }

        [Test]
        public void Tuning_OfOneIsTheSameAsNone()
        {
            HandPose hand = Hand(bends: 50f, middleBends: 50f, endBends: 5f, spread: 5f, thumbOpen: 10f, thumbBends: 50f);
            var plain = new FingerPose();
            var tuned = new FingerPose();

            FingerRetargeting.TryMeasure(hand, left: false, plain);
            FingerRetargeting.TryMeasure(hand, left: false, tuned, new FingerTuning());

            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    Assert.That(tuned.Bend(finger, joint), Is.EqualTo(plain.Bend(finger, joint)), $"{finger} {joint}");
                }
            }
        }

        [Test]
        public void Tuning_ScalesTheBend_WithinTheLimits()
        {
            HandPose hand = Hand(bends: 30f, middleBends: 50f, endBends: 5f, spread: 0f, thumbOpen: 10f, thumbBends: 40f);
            var plain = new FingerPose();
            var strong = new FingerPose();
            var weak = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, plain);
            FingerRetargeting.TryMeasure(hand, left: false, strong, new FingerTuning { Bend = 1.5f, Thumb = 1.5f });
            FingerRetargeting.TryMeasure(hand, left: false, weak, new FingerTuning { Bend = 0.5f, Thumb = 0.5f });

            Assert.That(strong.Bend(Finger.Middle, 0), Is.EqualTo(plain.Bend(Finger.Middle, 0) * 1.5f).Within(0.01f));
            Assert.That(strong.Bend(Finger.Middle, 1), Is.EqualTo(plain.Bend(Finger.Middle, 1) * 1.5f).Within(0.01f));
            Assert.That(weak.Bend(Finger.Middle, 1), Is.EqualTo(plain.Bend(Finger.Middle, 1) * 0.5f).Within(0.01f));
            Assert.That(strong.Bend(Finger.Thumb, 2), Is.EqualTo(plain.Bend(Finger.Thumb, 2) * 1.5f).Within(0.01f));

            FingerRetargeting.TryMeasure(Hand(bends: 80f, middleBends: 120f, endBends: 60f, spread: 0f, thumbOpen: 10f, thumbBends: 50f), left: false, strong, new FingerTuning { Bend = 2f });
            Assert.That(strong.Bend(Finger.Middle, 0), Is.LessThanOrEqualTo(FingerRetargeting.MaxBaseBend));
            Assert.That(strong.Bend(Finger.Middle, 1), Is.LessThanOrEqualTo(FingerRetargeting.MaxMiddleBend));
        }

        [Test]
        public void Tuning_KeepsAnOpenHandOpen()
        {
            HandPose hand = Hand(bends: 0f, middleBends: 0f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            var pose = new FingerPose();

            FingerRetargeting.TryMeasure(hand, left: false, pose, new FingerTuning { Bend = 2f, Thumb = 2f });

            Assert.That(pose.Bend(Finger.Middle, 0), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(pose.Bend(Finger.Thumb, 1), Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void Tuning_FromAFile_IsKeptInRange()
        {
            Assert.That(FingerTuning.Normalized(null), Is.EqualTo(new FingerTuning()));
            Assert.That(FingerTuning.Normalized(new FingerTuning { Bend = 9f, Thumb = float.NaN }), Is.EqualTo(new FingerTuning { Bend = FingerTuning.Max, Thumb = 1f }));
            Assert.That(new FingerTuning().WithBend(0f).Bend, Is.EqualTo(FingerTuning.Min));
            Assert.That(new FingerTuning { Bend = 1.5f }.WithThumb(0.7f).Bend, Is.EqualTo(1.5f));
        }

        [Test]
        public void ABentHand_IsShownBentFurtherThanRead_WithinTheLimits()
        {
            // The tracked hand reads its bends small; past what an open hand reads, they are scaled up.
            HandPose hand = Hand(bends: 50f, middleBends: 50f, endBends: 5f, spread: 0f, thumbOpen: 10f, thumbBends: 50f);

            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, pose);

            (float shownBase, float middle) = FingerRetargeting.Arc((50f - FingerRetargeting.OpenBend) * FingerRetargeting.BaseGain, FingerRetargeting.ShownMiddle(Finger.Middle, 50f));
            Assert.That(pose.Bend(Finger.Middle, 0), Is.EqualTo(shownBase).Within(Tolerance * 2f), "Into the palm at the base.");
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo(middle).Within(Tolerance * 2f));
            Assert.That(pose.Bend(Finger.Middle, 2), Is.EqualTo(middle * FingerRetargeting.EndShare).Within(Tolerance * 2f), "The end joint goes with the middle one, whatever it reads.");
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(0f), "A thumb standing out of the fist does not fold.");
            Assert.That(pose.Bend(Finger.Thumb, 2), Is.EqualTo((50f - FingerRetargeting.ThumbOpenBend) * FingerRetargeting.ThumbGain).Within(Tolerance * 2f));

            FingerRetargeting.TryMeasure(Hand(bends: 80f, middleBends: 120f, endBends: 60f, spread: 0f, thumbOpen: 10f, thumbBends: 50f), left: false, pose);
            Assert.That(pose.Bend(Finger.Middle, 0), Is.EqualTo(FingerRetargeting.MaxBaseBend), "Held to the limit.");
            Assert.That(pose.Bend(Finger.Middle, 1), Is.EqualTo(FingerRetargeting.MaxMiddleBend));
            Assert.That(pose.Bend(Finger.Middle, 2), Is.EqualTo(Mathf.Max(FingerRetargeting.MaxMiddleBend * FingerRetargeting.EndShare, FingerRetargeting.ShownEnd(Finger.Middle, 60f))).Within(0.01f));
        }

        [Test]
        public void AFingerCurledAtItsEnd_ShowsTheEndBent_ButAnOpenOnesEndReadingIsLeftOut()
        {
            // Half of a heart: the middle joints bent 55°, the ends 65°, more than a share of the middle.
            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(Hand(bends: 30f, middleBends: 55f, endBends: 65f, spread: 0f, thumbOpen: 45f, thumbBends: 0f), left: false, pose);
            Assert.That(pose.Bend(Finger.Index, 2), Is.EqualTo(FingerRetargeting.ShownEnd(Finger.Index, 65f)).Within(Tolerance), "The end as read.");
            Assert.That(pose.Bend(Finger.Index, 2), Is.GreaterThan(pose.Bend(Finger.Index, 1) * FingerRetargeting.EndShare + 10f), "More than a share of the middle joint.");

            // Open, the end joint reading 60° by chance: straight.
            FingerRetargeting.TryMeasure(Hand(bends: 0f, middleBends: 0f, endBends: 60f, spread: 0f, thumbOpen: 45f, thumbBends: 0f), left: false, pose);
            Assert.That(pose.Bend(Finger.Index, 2), Is.EqualTo(0f).Within(Tolerance));

            Assert.That(FingerRetargeting.ShownEnd(Finger.Index, 40f), Is.EqualTo(0f), "An open index finger's reading.");
            Assert.That(FingerRetargeting.ShownEnd(Finger.Index, 80f), Is.EqualTo(FingerRetargeting.MaxEndBend));
        }

        [Test]
        public void ARaisedThumb_StaysStraight_AndAWrappedOrTuckedOne_FoldsAcrossThePalm()
        {
            // A fist with the thumb up, its end joint reading a little bent, as the user's raised thumbs did.
            HandPose hand = Hand(bends: 80f, middleBends: 90f, endBends: 60f, spread: 0f, thumbOpen: 10f, thumbBends: 18f);
            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(0f), "Raised: no fold.");
            Assert.That(pose.Bend(Finger.Thumb, 1), Is.EqualTo(0f).Within(Tolerance), "Straight at the middle.");
            Assert.That(pose.Bend(Finger.Thumb, 2), Is.EqualTo(0f).Within(Tolerance), "Straight at the end.");

            // The tip over the middle finger, across the palm.
            hand[HandJoint.ThumbTip] = new Vector3(0.01f, -0.02f, 0.06f);
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(FingerRetargeting.MaxThumbFold), "Tucked: folded across.");
            Assert.That(pose.Bend(Finger.Thumb, 1), Is.GreaterThanOrEqualTo(FingerRetargeting.ThumbTuckBend));

            FingerRetargeting.TryMeasure(Mirrored(hand), left: true, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(FingerRetargeting.MaxThumbFold), "The same on the left hand.");

            // Wrapped over the curled fingers, as in rock-paper-scissors: the tip only a tenth of the palm across.
            hand = Hand(bends: 80f, middleBends: 90f, endBends: 60f, spread: 0f, thumbOpen: 10f, thumbBends: 18f);
            hand[HandJoint.ThumbTip] = new Vector3(-0.02f, -0.02f, 0.07f);
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.GreaterThan(FingerRetargeting.MaxThumbFold * 0.8f), "Wrapped: folded across too.");

            // Laid along the side of the index finger: not across the palm.
            hand[HandJoint.ThumbTip] = new Vector3(-0.044f, -0.01f, 0.07f);
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(0f), "Beside the index finger: no fold.");
        }

        [Test]
        public void AThumbHeldAwayFromTheCurledFingers_IsNotTucked_HoweverFarAcrossItsTipReaches()
        {
            // Half of a two-handed heart: the fingers curled, the tip as far across as the index finger's
            // base, but well out in front of the palm, away from the fingers, toward the other thumb.
            HandPose hand = Hand(bends: 60f, middleBends: 60f, endBends: 40f, spread: 0f, thumbOpen: 10f, thumbBends: 18f);
            hand[HandJoint.ThumbTip] = new Vector3(-0.025f, -0.08f, 0.03f);
            Assert.That(FingerRetargeting.OnTheFingers(hand), Is.EqualTo(0f));

            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, pose);
            Assert.That(pose.Bend(Finger.Thumb, 0), Is.EqualTo(0f), "Not folded across the palm.");
            Assert.That(pose.ThumbAim, Is.EqualTo(100f), "It points where the person's does.");
        }

        [Test]
        public void ThumbsOfTouchingHands_MeetBetweenWhereTheirTipsWouldBe()
        {
            // Pointing in, level, but a palm short of each other, as the avatar's hands were placed.
            var leftBase = new Vector3(-0.06f, 1.15f, 0.25f);
            var rightBase = new Vector3(0.06f, 1.15f, 0.25f);
            (Vector3 left, Vector3 right) = FingerRetargeting.Meeting(leftBase, new Vector3(1f, -0.3f, 0f), rightBase, new Vector3(-1f, 0f, 0f), 0.04f, 1f);
            Vector3 leftTip = leftBase + (left.normalized * 0.04f);
            Vector3 rightTip = rightBase + (right.normalized * 0.04f);
            Vector3 middle = (leftBase + (new Vector3(1f, -0.3f, 0f).normalized * 0.04f) + rightBase + (Vector3.left * 0.04f)) * 0.5f;
            Assert.That(Vector3.Angle(leftTip - leftBase, middle - leftBase), Is.LessThan(0.1f), "Both point at the middle of where their tips were.");
            Assert.That(Vector3.Angle(rightTip - rightBase, middle - rightBase), Is.LessThan(0.1f));

            (Vector3 keptLeft, _) = FingerRetargeting.Meeting(leftBase, Vector3.right, rightBase, Vector3.left, 0.04f, 0f);
            Assert.That(keptLeft, Is.EqualTo(Vector3.right), "Not meeting: as tracked.");
        }

        [Test]
        public void ThumbsMeet_OnlyWithTheHandsTouching_AndTheirTipsNear()
        {
            HandPose left = Hand(bends: 60f, middleBends: 60f, endBends: 40f, spread: 0f, thumbOpen: 30f, thumbBends: 10f);
            HandPose right = Mirrored(Hand(bends: 60f, middleBends: 60f, endBends: 40f, spread: 0f, thumbOpen: 30f, thumbBends: 10f));
            Vector3 shift = new Vector3(0.025f, 0f, 0f);
            for (int i = 0; i < HandPose.JointCount; i++)
            {
                left.Positions[i] += shift;
                right.Positions[i] -= shift;
            }

            Assert.That(HandPose.Touching(left, right), Is.EqualTo(1f), "The hands touch.");
            Assert.That(FingerRetargeting.ThumbsMeet(left, right), Is.EqualTo(1f));

            right[HandJoint.ThumbTip] += new Vector3(0f, -0.3f, 0f);
            Assert.That(FingerRetargeting.ThumbsMeet(left, right), Is.EqualTo(0f), "One thumb far off.");
            Assert.That(FingerRetargeting.ThumbsMeet(left, null), Is.EqualTo(0f));
        }

        [Test]
        public void TipsMeet_WhenTheNearerOfTheIndexAndMiddleTipsAreNear()
        {
            HandPose left = Hand(bends: 30f, middleBends: 20f, endBends: 10f, spread: 0f, thumbOpen: 30f, thumbBends: 10f);
            HandPose right = Mirrored(Hand(bends: 30f, middleBends: 20f, endBends: 10f, spread: 0f, thumbOpen: 30f, thumbBends: 10f));
            float palm = Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]);

            // The index tips a third of a palm apart across, and farther in depth, which is not counted.
            right[HandJoint.IndexTip] = left[HandJoint.IndexTip] + new Vector3(0.3f * palm, 0f, 0.05f);
            right[HandJoint.MiddleTip] = left[HandJoint.MiddleTip] + new Vector3(0f, 0.9f * palm, 0f);
            Assert.That(HandPose.Touching(left, right), Is.EqualTo(1f), "The hands touch.");
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.EqualTo(1f));

            right[HandJoint.IndexTip] = left[HandJoint.IndexTip] + new Vector3(1.1f * palm, 0f, 0f);
            right[HandJoint.MiddleTip] = left[HandJoint.MiddleTip] + new Vector3(0.8f * palm, 0f, 0f);
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.InRange(0.01f, 0.99f), "The middle tips are the nearer; eased between.");

            right[HandJoint.MiddleTip] = left[HandJoint.MiddleTip] + new Vector3(1.1f * palm, 0f, 0f);
            Assert.That(HandPose.Touching(left, right), Is.GreaterThan(0f), "Still touching.");
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.EqualTo(0f), "Neither pair near.");
            Assert.That(FingerRetargeting.TipsMeet(left, null), Is.EqualTo(0f));
        }

        [Test]
        public void TipsMeet_WhereTheImageHasThemTogether_ThoughTheTrackedPositionsDoNot()
        {
            HandPose left = Hand(bends: 30f, middleBends: 20f, endBends: 10f, spread: 0f, thumbOpen: 30f, thumbBends: 10f);
            HandPose right = Mirrored(Hand(bends: 30f, middleBends: 20f, endBends: 10f, spread: 0f, thumbOpen: 30f, thumbBends: 10f));
            float palm = Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]);
            right[HandJoint.IndexTip] = left[HandJoint.IndexTip] + new Vector3(1.1f * palm, 0f, 0f);
            right[HandJoint.MiddleTip] = left[HandJoint.MiddleTip] + new Vector3(1.1f * palm, 0f, 0f);
            float touching = HandPose.Touching(left, right);
            Assert.That(touching, Is.GreaterThan(0f), "The hands touch.");

            // The palms are 0.1 of the image's height long.
            void Tips(float palmsApart)
            {
                foreach (HandPose hand in new[] { left, right })
                {
                    float x = hand == left ? 0f : palmsApart * 0.1f;
                    SeenAt(hand, HandJoint.Wrist, x, 0.6f);
                    SeenAt(hand, HandJoint.MiddleMcp, x, 0.5f);
                    SeenAt(hand, HandJoint.IndexTip, x, 0.4f);
                    SeenAt(hand, HandJoint.MiddleTip, x * 3f, 0.4f);
                }
            }

            Tips(0.2f);
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.EqualTo(touching).Within(1e-5f), "Together in the image.");
            Tips(0.45f);
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.EqualTo(touching * 0.5f).Within(1e-3f), "Eased between.");
            Tips(0.7f);
            Assert.That(FingerRetargeting.TipsMeet(left, right), Is.EqualTo(0f), "Apart in the image too.");
        }

        [Test]
        public void ThumbsReach_IsWhereBothThumbsEnd_AwayFromTheIndexTips_AndNeverJumps()
        {
            var left = new Vector3(-0.03f, 1f, 0.2f);
            var right = new Vector3(0.03f, 1f, 0.2f);
            var index = new Vector3(0f, 1.05f, 0.2f);
            Vector3 below = FingerRetargeting.ThumbsReach(left, 0.05f, right, 0.05f, new Vector3(0.01f, 0.95f, 0.2f), index);
            Assert.That(Vector3.Distance(below, new Vector3(0f, 0.96f, 0.2f)), Is.LessThan(1e-4f), "Down to where thumbs of 5 cm from bases 6 cm apart meet.");

            Vector3 flat = FingerRetargeting.ThumbsReach(left, 0.05f, right, 0.05f, new Vector3(0f, 0.98f, 0.2f), index);
            Assert.That(flat.z, Is.EqualTo(0.2f + (0.05f * FingerRetargeting.ThumbsReachFront)).Within(1e-4f), "Wanted higher: the length left over goes toward the viewer, up to its limit.");
            Assert.That(flat.y, Is.GreaterThan(below.y + 0.004f));
            Assert.That(Vector3.Distance(flat, left), Is.EqualTo(0.05f).Within(1e-4f), "Still where the thumbs end.");

            Vector3 uneven = FingerRetargeting.ThumbsReach(left, 0.04f, right, 0.05f, new Vector3(0f, 0.98f, 0.2f), index);
            Assert.That(Vector3.Distance(uneven, left), Is.EqualTo(0.04f).Within(1e-4f), "Each thumb ends there, though one is shorter.");
            Assert.That(Vector3.Distance(uneven, right), Is.EqualTo(0.05f).Within(1e-4f));

            Vector3 far = FingerRetargeting.ThumbsReach(left, 0.02f, right, 0.02f, new Vector3(0f, 0.98f, 0.2f), index);
            Assert.That(far.y, Is.EqualTo(1f).Within(1e-4f), "Out of reach: between the bases, for both to point at.");

            Vector3 level = FingerRetargeting.ThumbsReach(left, 0.05f, right, 0.05f, new Vector3(0f, 1f, 0.2f), index);
            Assert.That(level.y, Is.EqualTo(flat.y).Within(1e-4f), "On the line between the bases: away from the index tips.");
            Vector3 above = FingerRetargeting.ThumbsReach(left, 0.05f, right, 0.05f, new Vector3(0f, 1.04f, 0.2f), index);
            Assert.That(above.y, Is.EqualTo(1.04f).Within(1e-4f), "Thumbs held up stay up.");

            Vector3 last = below;
            for (float y = 0.96f; y <= 1.05f; y += 0.0005f)
            {
                Vector3 at = FingerRetargeting.ThumbsReach(left, 0.05f, right, 0.05f, new Vector3(0f, y, 0.2f), index);
                Assert.That(Vector3.Distance(at, last), Is.LessThan(0.005f), $"No jump at {y}.");
                last = at;
            }
        }

        [Test]
        public void MeetBend_MovesTheTipAsAsked_WithinItsLimit_AndNotWhereBendingDoesNotMoveIt()
        {
            const float palm = 0.08f;
            Assert.That(FingerRetargeting.MeetBend(0.003f, 0.001f, palm), Is.EqualTo(3f).Within(0.2f));
            Assert.That(FingerRetargeting.MeetBend(0.003f, -0.001f, palm), Is.EqualTo(-3f).Within(0.2f), "The other way where bending moves it back.");
            Assert.That(FingerRetargeting.MeetBend(1f, 0.001f, palm), Is.EqualTo(FingerRetargeting.MostMeetBend).Within(1e-3f));
            Assert.That(FingerRetargeting.MeetBend(0.003f, 0f, palm), Is.EqualTo(0f));
            Assert.That(Mathf.Abs(FingerRetargeting.MeetBend(0.003f, 0.00001f, palm)), Is.LessThan(2f), "Hardly moving it: hardly bent.");
        }

        [Test]
        public void Near_KeepsSmallMoves_AndNeverPassesItsLimit()
        {
            Vector3 from = Vector3.one;
            Assert.That(Vector3.Distance(FingerRetargeting.Near(from, from + (Vector3.up * 0.1f), 0.6f), from), Is.EqualTo(0.1f).Within(0.002f), "A small move as asked.");
            Vector3 far = FingerRetargeting.Near(from, from + (Vector3.up * 5f), 0.6f);
            Assert.That(Vector3.Distance(far, from + (Vector3.up * 0.6f)), Is.LessThan(1e-3f), "A large one the same way, up to the limit.");
            Assert.That(FingerRetargeting.Near(from, from, 0.6f), Is.EqualTo(from));
            Assert.That(FingerRetargeting.Near(from, Vector3.zero, 0f), Is.EqualTo(from));
        }

        [Test]
        public void FollowedBend_ComesGradually_WhateverTheFrameTime_AndSettles()
        {
            float once = FingerRetargeting.FollowedBend(0f, 8f, 0.3f, 0.3f);
            Assert.That(once, Is.EqualTo(8f * 0.632f).Within(0.01f), "About two thirds of the way.");
            float twice = FingerRetargeting.FollowedBend(FingerRetargeting.FollowedBend(0f, 8f, 0.15f, 0.3f), 8f, 0.15f, 0.3f);
            Assert.That(twice, Is.EqualTo(once).Within(1e-4f));
            Assert.That(FingerRetargeting.FollowedBend(3f, 8f, 0f, 0.3f), Is.EqualTo(3f), "No time passed.");
            Assert.That(FingerRetargeting.FollowedBend(0.005f, 0f, 0.016f, 0.3f), Is.EqualTo(0f), "Settled: nothing left to add.");
        }

        [Test]
        public void AFingersTip_IsPastItsLastJoint_OnTheBonesAsTheyAreTurned()
        {
            AvatarBodyShape shape = FingerShape();
            FingerRest rest = FingerRest.Of(shape, ArmSide.Left);
            var wrist = new Vector3(0.1f, 1.2f, 0.3f);
            var pose = new FingerPose();
            Vector3 proximal = shape.Rest(AvatarBone.LeftIndexProximal);
            Vector3 intermediate = shape.Rest(AvatarBone.LeftIndexIntermediate);
            Vector3 distal = shape.Rest(AvatarBone.LeftIndexDistal);
            Vector3 expected = wrist + (distal - shape.Rest(AvatarBone.LeftHand)) + ((distal - intermediate) * FingerRetargeting.LastBoneShare);
            Vector3? straight = FingerRetargeting.Tip(shape, rest, ArmSide.Left, wrist, Quaternion.identity, pose, Finger.Index);
            Assert.That(Vector3.Distance(straight.Value, expected), Is.LessThan(1e-5f), "Straight: along the bones.");

            // Bent and the hand turned: where the rotations the rig is given put it.
            Quaternion hand = Quaternion.Euler(10f, 40f, -20f);
            pose.SetBend(Finger.Index, 0, 40f);
            pose.SetBend(Finger.Index, 1, 50f);
            pose.SetBend(Finger.Index, 2, 30f);
            pose.SetSpread(Finger.Index, 8f);
            var rotations = new Quaternion[FingerPose.FingerCount * FingerPose.JointCount];
            FingerRetargeting.Rotations(rest, hand, pose, rotations);
            int first = (int)Finger.Index * FingerPose.JointCount;
            Vector3 bent = wrist + (hand * (proximal - shape.Rest(AvatarBone.LeftHand)))
                + (rotations[first] * (intermediate - proximal))
                + (rotations[first + 1] * (distal - intermediate))
                + (rotations[first + 2] * ((distal - intermediate) * FingerRetargeting.LastBoneShare));
            Vector3? tip = FingerRetargeting.Tip(shape, rest, ArmSide.Left, wrist, hand, pose, Finger.Index);
            Assert.That(Vector3.Distance(tip.Value, bent), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(tip.Value, wrist), Is.LessThan(Vector3.Distance(straight.Value, wrist)), "Bent in, nearer the wrist.");

            Assert.That(FingerRetargeting.Tip(shape, rest, ArmSide.Left, wrist, hand, pose, Finger.Ring), Is.Null, "A finger the model lacks.");
            Assert.That(FingerRetargeting.Tips(shape, rest, ArmSide.Left, wrist, hand, pose), Is.Null, "Both are needed to meet.");
        }

        [Test]
        public void ThePersonsThumbFromTheirIndexTip_IsAcrossAndUpInPalms_ReflectedInAMirror()
        {
            HandPose hand = Hand(bends: 30f, middleBends: 20f, endBends: 10f, spread: 0f, thumbOpen: 30f, thumbBends: 10f);
            float palm = Vector3.Distance(hand[HandJoint.Wrist], hand[HandJoint.MiddleMcp]);
            hand[HandJoint.ThumbTip] = hand[HandJoint.IndexTip] + new Vector3(0.2f * palm, -0.5f * palm, 0.3f);
            Vector2 apart = FingerRetargeting.ThumbFromIndex(hand, mirror: false).Value;
            Assert.That(Vector2.Distance(apart, new Vector2(0.2f, -0.5f)), Is.LessThan(1e-4f), "Depth left out.");
            Assert.That(Vector2.Distance(FingerRetargeting.ThumbFromIndex(hand, mirror: true).Value, new Vector2(-0.2f, -0.5f)), Is.LessThan(1e-4f));
            Assert.That(FingerRetargeting.ThumbFromIndex(null, false), Is.Null);

            // In the image the palm is 0.1 of its height long, and the thumb's tip 0.03 to the left of and 0.07 below the index finger's.
            SeenAt(hand, HandJoint.Wrist, 0.5f, 0.6f);
            SeenAt(hand, HandJoint.MiddleMcp, 0.5f, 0.5f);
            SeenAt(hand, HandJoint.IndexTip, 0.6f, 0.4f);
            SeenAt(hand, HandJoint.ThumbTip, 0.57f, 0.47f);
            Assert.That(Vector2.Distance(FingerRetargeting.ThumbFromIndex(hand, mirror: true, seen: 1f).Value, new Vector2(-0.3f, -0.7f)), Is.LessThan(1e-4f), "As the camera sees it.");
            Assert.That(Vector2.Distance(FingerRetargeting.ThumbFromIndex(hand, mirror: false, seen: 1f).Value, new Vector2(0.3f, -0.7f)), Is.LessThan(1e-4f));
            Assert.That(Vector2.Distance(FingerRetargeting.ThumbFromIndex(hand, mirror: true, seen: 0.5f).Value, new Vector2(-0.25f, -0.6f)), Is.LessThan(1e-4f), "Halfway between.");
        }

        [Test]
        public void TheBasesShareOfTheBends_IsReadInTheImage_OnEitherSide_AndNotWhileStraight()
        {
            foreach (float side in new[] { 1f, -1f })
            {
                Assert.That(FingerRetargeting.SeenBaseShare(SeenFingers(30f * side, 60f * side), HandPose.ImageAspect).Value, Is.EqualTo(1f / 3f).Within(0.001f));
                Assert.That(FingerRetargeting.SeenBaseShare(SeenFingers(-10f * side, 90f * side), HandPose.ImageAspect).Value, Is.EqualTo(0f), "Bent back at the base.");
            }

            Assert.That(FingerRetargeting.SeenBaseShare(SeenFingers(5f, 10f), HandPose.ImageAspect), Is.Null, "Too straight to tell.");
        }

        [Test]
        public void SharingTheBendsAnew_KeepsTheirTotalAndTheEndJoints_WithinTheMiddleJointsLimit()
        {
            var pose = new FingerPose();
            pose.SetBend(Finger.Index, 0, 50f);
            pose.SetBend(Finger.Index, 1, 40f);
            pose.SetBend(Finger.Index, 2, 30f);
            pose.SetBend(Finger.Ring, 0, 80f);
            pose.SetBend(Finger.Ring, 1, 70f);
            FingerRetargeting.ShareBends(0f, 0.5f, pose);
            Assert.That(pose.Bend(Finger.Index, 0), Is.EqualTo(25f).Within(Tolerance), "Halfway.");
            Assert.That(pose.Bend(Finger.Index, 1), Is.EqualTo(65f).Within(Tolerance));

            FingerRetargeting.ShareBends(0f, 1f, pose);
            Assert.That(pose.Bend(Finger.Index, 0), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(pose.Bend(Finger.Index, 1), Is.EqualTo(90f).Within(Tolerance));
            Assert.That(pose.Bend(Finger.Index, 2), Is.EqualTo(30f));
            Assert.That(pose.Bend(Finger.Ring, 1), Is.EqualTo(FingerRetargeting.MaxMiddleBend).Within(Tolerance), "The rest stays at the base.");
            Assert.That(pose.Bend(Finger.Ring, 0), Is.EqualTo(50f).Within(Tolerance));

            FingerRetargeting.ShareBends(null, 1f, pose);
            FingerRetargeting.ShareBends(1f, 0f, pose);
            Assert.That(pose.Bend(Finger.Index, 1), Is.EqualTo(90f).Within(Tolerance), "Not read, or not counted: as it was.");
        }

        [Test]
        public void TheImagesShare_Counts_OnlyForTouchingHandsSeenFromTheirSide()
        {
            // The hand faces up or down with its fingers along the camera's axis, so its knuckles lie across the view until turned.
            HandPose across = Hand(bends: 40f, middleBends: 60f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            HandPose sideOn = Hand(bends: 40f, middleBends: 60f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f);
            for (int i = 0; i < HandPose.JointCount; i++)
            {
                sideOn.Positions[i] = Quaternion.Euler(0f, 90f, 0f) * sideOn.Positions[i];
            }

            SeenFingers(0f, 90f).CopyTo(across.ImagePositions, 0);
            SeenFingers(0f, 90f).CopyTo(sideOn.ImagePositions, 0);
            float BaseBend(HandPose hand, float touching)
            {
                var pose = new FingerPose();
                FingerRetargeting.TryMeasure(hand, left: false, pose, touching: touching);
                return pose.Bend(Finger.Index, 0);
            }

            Assert.That(BaseBend(sideOn, 0f), Is.GreaterThan(30f), "Apart: shared as in a fist.");
            Assert.That(BaseBend(across, 1f), Is.EqualTo(BaseBend(across, 0f)).Within(Tolerance), "Its bends are not seen truly.");
            Assert.That(BaseBend(sideOn, 1f), Is.LessThan(BaseBend(sideOn, 0f) - 25f), "Touching and seen from its side: as the camera sees it.");
        }

        [Test]
        public void AThumbsTarget_IsAlongTheLineFromTheIndexTip_WithinTheThumbsReach()
        {
            var thumbBase = new Vector3(-0.1f, 1f, 0f);
            var index = new Vector3(0f, 1.05f, 0f);
            var apart = new Vector3(0f, -0.1f, 0f);
            Vector3 target = FingerRetargeting.ThumbTarget(thumbBase, 0.11f, index, apart);
            Assert.That(Vector3.Distance(target, thumbBase), Is.EqualTo(0.11f).Within(1e-4f), "As far as the thumb reaches.");
            Assert.That(Vector3.Cross(target - index, apart).magnitude, Is.LessThan(1e-5f), "On the line from the index tip.");
            Assert.That(Vector3.Dot(target - index, apart), Is.GreaterThan(0f), "The person's way from it.");

            Vector3 further = FingerRetargeting.ThumbTarget(thumbBase, 0.13f, index, apart);
            Assert.That(Vector3.Distance(further, thumbBase), Is.EqualTo(0.13f).Within(1e-4f), "A longer thumb ends further along the line instead of running past it.");
            Assert.That(Vector3.Distance(further, index), Is.GreaterThan(apart.magnitude));
            Assert.That(Vector3.Distance(FingerRetargeting.ThumbTarget(thumbBase, 0.5f, index, apart), index + (apart * (1f + FingerRetargeting.ThumbTargetStretch))), Is.LessThan(1e-6f), "But not much further than the person's.");
            Assert.That(Vector3.Distance(FingerRetargeting.ThumbTarget(thumbBase, 0.13f, index, apart * 0.01f), index), Is.LessThan(0.002f), "Pinching the index finger, it stays on it.");
            Assert.That(Vector3.Distance(FingerRetargeting.ThumbTarget(thumbBase, 0.05f, index, apart), index + (apart * (1f - FingerRetargeting.ThumbTargetShrink))), Is.LessThan(1e-6f), "Out of reach: toward where the line passes nearest.");

            // As the person's thumb moves, the target never jumps, in and out of reach.
            Vector3 last = FingerRetargeting.ThumbTarget(thumbBase, 0.09f, index, new Vector3(-0.1f, -0.02f, 0f));
            for (int i = 1; i <= 400; i++)
            {
                Vector3 next = FingerRetargeting.ThumbTarget(thumbBase, 0.09f, index, new Vector3(-0.1f + (i * 0.0005f), -0.02f - (i * 0.0002f), 0f));
                Assert.That(Vector3.Distance(next, last), Is.LessThan(0.01f), $"Step {i}.");
                last = next;
            }

            (Vector3 left, Vector3 right) = FingerRetargeting.TargetsMeeting(Vector3.zero, Vector3.right, 0.5f);
            Assert.That(left.x, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(right.x, Is.EqualTo(0.75f).Within(1e-6f), "Drawn to their middle as far as they meet.");
        }

        [Test]
        public void AThumbAimed_PutsItsTip_TowardTheTarget_ItsJointsBendsAndAll()
        {
            AvatarBodyShape shape = FingerShape();
            FingerRest rest = FingerRest.Of(shape, ArmSide.Left);
            var wrist = new Vector3(0.1f, 1.2f, 0.3f);
            Quaternion hand = Quaternion.Euler(0f, 0f, 30f);
            var pose = new FingerPose { ThumbAim = 100f };
            pose.SetBend(Finger.Thumb, 1, 25f);
            pose.SetBend(Finger.Thumb, 2, 20f);
            Vector3 thumbBase = wrist + (hand * (shape.Rest(AvatarBone.LeftThumbProximal) - shape.Rest(AvatarBone.LeftHand)));
            Vector3 target = thumbBase + new Vector3(0.03f, -0.05f, 0.01f);

            Vector3 aimed = FingerRetargeting.ThumbToward(shape, rest, ArmSide.Left, wrist, hand, pose, Vector3.left, target, 1f);
            pose.ThumbDirection = aimed;
            Vector3 tip = FingerRetargeting.Tip(shape, rest, ArmSide.Left, wrist, hand, pose, Finger.Thumb).Value;
            Assert.That(Vector3.Angle(tip - thumbBase, target - thumbBase), Is.LessThan(1f));

            pose.ThumbCurl = Vector3.down;
            pose.ThumbDirection = FingerRetargeting.ThumbToward(shape, rest, ArmSide.Left, wrist, hand, pose, Vector3.left, target, 1f);
            tip = FingerRetargeting.Tip(shape, rest, ArmSide.Left, wrist, hand, pose, Finger.Thumb).Value;
            Assert.That(Vector3.Angle(tip - thumbBase, target - thumbBase), Is.LessThan(2f), "Curled another way, the tip is there all the same; the four turns onto it leave a little more.");

            Assert.That(FingerRetargeting.ThumbToward(shape, rest, ArmSide.Left, wrist, hand, pose, Vector3.left, target, 0f), Is.EqualTo(Vector3.left), "Not aimed: as tracked.");
        }

        [Test]
        public void TouchingHands_ShowTheirThumbs_AsTheCameraSawThem_AcrossAndUp()
        {
            // Read pointing in and back into the body, as the heart's thumbs were guessed behind the fingers.
            var thumb = new Vector3(0.6f, 0.2f, -0.8f);
            Vector3 apart = FingerRetargeting.ThumbDirection(thumb, mirror: false, touching: 0f);
            Assert.That(apart.z, Is.LessThan(-0.7f), "Apart: as read.");

            Vector3 touching = FingerRetargeting.ThumbDirection(thumb, mirror: true, touching: 1f);
            Assert.That(touching.z, Is.EqualTo(0f).Within(0.001f), "Touching: no depth.");
            Assert.That(Vector3.Distance(touching, new Vector3(-0.6f, 0.2f, 0f).normalized), Is.LessThan(0.001f), "Across and up as seen, mirrored.");

            Assert.That(FingerRetargeting.ThumbDirection(Vector3.forward, mirror: false, touching: 1f), Is.EqualTo(Vector3.forward), "Pointing straight at the camera, it keeps that.");
        }

        [Test]
        public void TheMiddleJoint_IsStraightAtAnOpenHandsReading_AndFullyBentAtAFists()
        {
            // A straight middle finger reads about 36° at its middle joint (the user's recordings).
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Middle, 36f), Is.EqualTo(0f));
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Middle, 30f), Is.EqualTo(0f), "Never bent back.");
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Middle, 90f), Is.EqualTo(FingerRetargeting.MaxMiddleBend));
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Index, 18f), Is.EqualTo(0f));
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Little, 72f), Is.EqualTo(FingerRetargeting.MaxMiddleBend));
            Assert.That(FingerRetargeting.ShownMiddle(Finger.Ring, 55f), Is.InRange(40f, 60f), "In proportion between.");
        }

        [Test]
        public void ASpread_IsFromThePalmsLine_TowardTheThumb_OnEitherHand_WithinItsLimit()
        {
            // The middle finger's metacarpal is the line. The index finger's own points 10.5° toward the thumb from it.
            float own = MetacarpalFan(Hand(0f, 0f, 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f));
            Assert.That(own, Is.EqualTo(10.5f).Within(0.1f));

            var pose = new FingerPose();
            FingerRetargeting.TryMeasure(Hand(0f, 0f, 0f, spread: 10f, thumbOpen: 45f, thumbBends: 0f), left: false, pose);
            Assert.That(pose.Spread(Finger.Index), Is.EqualTo(own + 10f).Within(Tolerance));
            Assert.That(pose.Spread(Finger.Middle), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(pose.Spread(Finger.Little), Is.LessThan(-20f), "Away from the thumb.");

            FingerRetargeting.TryMeasure(Mirrored(Hand(0f, 0f, 0f, spread: 10f, thumbOpen: 45f, thumbBends: 0f)), left: true, pose);
            Assert.That(pose.Spread(Finger.Index), Is.EqualTo(own + 10f).Within(Tolerance), "The left hand's thumb is on its other side.");
            Assert.That(pose.Bend(Finger.Index, 0), Is.EqualTo(0f).Within(Tolerance));

            FingerRetargeting.TryMeasure(Hand(0f, 0f, 0f, spread: 60f, thumbOpen: 45f, thumbBends: 0f), left: false, pose);
            Assert.That(pose.Spread(Finger.Index), Is.EqualTo(own + FingerRetargeting.MaxSpread).Within(Tolerance));
        }

        [Test]
        public void AnOpenHandsFingers_PointWhereThePersonsDo_HoweverTheModelsRest()
        {
            // A model whose index finger rests 12° toward the thumb of the line, and its little finger 12° away.
            var restFans = new Vector4(12f, 0f, 0f, -12f);
            HandPose hand = Hand(0f, 0f, 0f, spread: 5f, thumbOpen: 45f, thumbBends: 0f);
            var straight = new FingerPose();
            var resting = new FingerPose();
            FingerRetargeting.TryMeasure(hand, left: false, straight);
            FingerRetargeting.TryMeasure(hand, left: false, resting, restFans: restFans);

            Assert.That(resting.Spread(Finger.Index) + restFans[0], Is.EqualTo(straight.Spread(Finger.Index)).Within(Tolerance));
            Assert.That(resting.Spread(Finger.Little) + restFans[3], Is.EqualTo(straight.Spread(Finger.Little)).Within(Tolerance));

            FingerRetargeting.TryMeasure(Hand(bends: 90f, middleBends: 90f, endBends: 0f, spread: 0f, thumbOpen: 45f, thumbBends: 0f), left: false, resting, restFans: restFans);
            Assert.That(resting.Spread(Finger.Index), Is.EqualTo(0f).Within(Tolerance), "A fist's fingers keep the model's own line.");
        }

        [Test]
        public void ASpread_IsReadInTheImage_AsFarAsThePalmFacesTheCamera()
        {
            // The fingers fan as tracked, and lie along the palm's line in the image (16:9).
            HandPose hand = Hand(0f, 0f, 0f, spread: 10f, thumbOpen: 45f, thumbBends: 0f);
            hand.ImagePositions[(int)HandJoint.Wrist] = new Vector2(0.5f, 0.8f);
            for (int f = 0; f < 4; f++)
            {
                int first = (int)HandJoint.IndexMcp + (f * 4);
                float x = 0.5f + ((-0.03f + (0.02f * f)) / HandPose.ImageAspect);
                hand.ImagePositions[first] = new Vector2(x, 0.7f);
                hand.ImagePositions[first + 1] = new Vector2(x, 0.65f);
            }

            Vector4 facing = FingerRetargeting.Fans(Turned(hand, Quaternion.Euler(-90f, 0f, 0f), out Vector3 back), back);
            Assert.That(facing[0] - facing[3], Is.EqualTo(0f).Within(0.01f), "Parallel, as seen.");
            Vector4 away = FingerRetargeting.Fans(hand, Vector3.up);
            Assert.That(away[0] - away[3], Is.GreaterThan(40f), "Seen from its edge, as tracked.");
            Assert.That(FingerRetargeting.FacesCamera(new Vector3(0f, 0.76f, -0.65f)), Is.InRange(0.01f, 0.99f));
        }

        [Test]
        public void AModelsFans_AreWhereItsFingersPoint_OnEitherHand()
        {
            Assert.That(FingerRest.Of(null, ArmSide.Left).Fans, Is.EqualTo(Vector4.zero));
            FingerRest rest = FingerRest.Of(FingerShape(), ArmSide.Left);
            var hand = new Quaternion[FingerPose.FingerCount * FingerPose.JointCount];
            var pose = new FingerPose();
            pose.SetSpread(Finger.Index, 20f - rest.Fans[0]);
            FingerRetargeting.Rotations(rest, Quaternion.identity, pose, hand);
            Vector3 index = hand[(int)Finger.Index * FingerPose.JointCount] * rest.Direction(Finger.Index, 0);
            Assert.That(FingerRetargeting.Fan(Vector3.left, rest.Thumbward, rest.Back, index), Is.EqualTo(20f).Within(0.1f));
        }

        private static float MetacarpalFan(HandPose hand)
        {
            Vector3 thumbward = hand[HandJoint.IndexMcp] - hand[HandJoint.LittleMcp];
            return FingerRetargeting.Fan(hand[HandJoint.MiddleMcp], thumbward, Vector3.up, hand[HandJoint.IndexMcp]);
        }

        private static HandPose Turned(HandPose hand, Quaternion turn, out Vector3 back)
        {
            var turned = new HandPose { Status = hand.Status, Confidence = hand.Confidence, Timestamp = hand.Timestamp };
            for (int joint = 0; joint < HandPose.JointCount; joint++)
            {
                turned.Positions[joint] = turn * hand.Positions[joint];
                turned.ImagePositions[joint] = hand.ImagePositions[joint];
            }

            back = turn * Vector3.up;
            return turned;
        }

        [Test]
        public void AHandNotSeen_IsNotMeasured()
        {
            var pose = new FingerPose();
            HandPose hand = Hand(30f, 30f, 30f, 0f, 45f, 0f);
            hand.Status = TrackingStatus.Lost;
            Assert.That(FingerRetargeting.TryMeasure(hand, left: false, pose), Is.False);
            Assert.That(FingerRetargeting.TryMeasure(null, left: false, pose), Is.False);
        }

        [Test]
        public void TheFingers_BendIntoThePalm_AndTheThumbAcrossIt_OnEitherHand()
        {
            foreach (ArmSide side in new[] { ArmSide.Left, ArmSide.Right })
            {
                FingerRest rest = FingerRest.Of(null, side);
                Assert.That(Vector3.Angle(rest.Back, Vector3.up), Is.LessThan(1f), "In the reference pose the palm is down.");
                Assert.That(Vector3.Angle(rest.Thumbward, Vector3.forward), Is.LessThan(1f), "The thumb in front.");

                var pose = new FingerPose();
                pose.SetBend(Finger.Index, 0, 90f);
                pose.SetBend(Finger.Thumb, 1, 45f);
                var rotations = new Quaternion[15];
                FingerRetargeting.Rotations(rest, Quaternion.identity, pose, rotations);

                Vector3 index = rotations[(int)Finger.Index * 3] * rest.Direction(Finger.Index, 0);
                Assert.That(Vector3.Angle(index, Vector3.down), Is.LessThan(1f), $"{(side.IsLeft ? "Left" : "Right")}: the index finger points into the palm.");
                Vector3 thumb = rotations[((int)Finger.Thumb * 3) + 1] * rest.Direction(Finger.Thumb, 1);
                Assert.That(Vector3.Dot(thumb, rest.Thumbward), Is.LessThan(Vector3.Dot(rest.Direction(Finger.Thumb, 1), rest.Thumbward) - 0.5f), "The thumb's middle joint curls it across the palm.");

                // Tucked in: every joint across, along the palm, so the curled fingers wrap the thumb; not out in
                // front of the palm over them, nor back into it toward the wrist, which a thumb cannot do.
                var tucked = new FingerPose();
                tucked.SetBend(Finger.Thumb, 0, FingerRetargeting.MaxThumbFold);
                tucked.SetBend(Finger.Thumb, 1, FingerRetargeting.ThumbTuckBend);
                tucked.SetBend(Finger.Thumb, 2, FingerRetargeting.ThumbTuckEndBend);
                FingerRetargeting.Rotations(rest, Quaternion.identity, tucked, rotations);
                // Where each joint ends, with bones of unit length, from the thumb's base.
                Vector3 joint = Vector3.zero;
                for (int k = 0; k < FingerPose.JointCount; k++)
                {
                    joint += rotations[((int)Finger.Thumb * 3) + k] * rest.Direction(Finger.Thumb, k);
                    Assert.That(Vector3.Dot(joint, -rest.Back), Is.InRange(0f, 0.5f), $"Joint {k}: on the palm, not out in front of it over the curled fingers, nor through it.");
                }

                Assert.That(Vector3.Dot(joint, rest.Thumbward), Is.LessThan(-1f), "The tip reaches across, toward the little finger.");
                Assert.That(Vector3.Dot(joint, rest.Direction(Finger.Middle, 0)), Is.GreaterThan(0f), "Not back past its base toward the wrist.");
                Assert.That(rotations[((int)Finger.Index * 3) + 1], Is.EqualTo(rotations[(int)Finger.Index * 3]), "A joint carries its parent's turn.");

                Quaternion hand = Quaternion.AngleAxis(90f, Vector3.right);
                FingerRetargeting.Rotations(rest, hand, pose, rotations);
                Assert.That(Vector3.Angle(rotations[(int)Finger.Index * 3] * rest.Direction(Finger.Index, 0), hand * Vector3.down), Is.LessThan(1f), "The fingers turn with the hand.");
            }
        }

        [Test]
        public void ALostHand_HoldsItsFingers_ThenClosesThemLoosely()
        {
            var motion = new HandMotion();
            var frame = new TrackingFrame();
            motion.Update(frame, false, 1.0);
            Assert.That(motion.RightFingers.Values, Is.EqualTo(FingerPose.Relaxed.Values), "Before a hand is seen, loosely closed.");

            HandPose fist = Hand(80f, 90f, 60f, 0f, 10f, 40f);
            frame.RightHand.CopyFrom(fist);
            for (int tenths = 10; tenths <= 15; tenths++)
            {
                frame.RightHand.Timestamp = tenths / 10.0;
                motion.Update(frame, false, tenths / 10.0);
            }

            Assert.That(motion.RightPresence, Is.EqualTo(1f));
            Assert.That(motion.RightFingers.Bend(Finger.Middle, 0), Is.EqualTo(FingerRetargeting.MaxBaseBend).Within(Tolerance), "As tracked.");

            frame.RightHand.Status = TrackingStatus.Lost;
            motion.Update(frame, false, 1.8);
            Assert.That(motion.RightFingers.Bend(Finger.Middle, 0), Is.EqualTo(FingerRetargeting.MaxBaseBend).Within(Tolerance), "Held for 0.5 s.");
            for (int tenths = 19; tenths <= 32; tenths++)
            {
                motion.Update(frame, false, tenths / 10.0);
            }

            Assert.That(motion.RightFingers.Values, Is.EqualTo(FingerPose.Relaxed.Values), "Then loosely closed.");
        }

        /// <summary>
        /// The person's right hand, palm down, fingers forward (+Z), the thumb to the left (-X): every
        /// finger bent by the same angles, the index spread toward the thumb and the little finger away by
        /// <paramref name="spread"/>, and the thumb <paramref name="thumbOpen"/> degrees from the index metacarpal.
        /// </summary>
        private static HandPose Hand(float bends, float middleBends, float endBends, float spread, float thumbOpen, float thumbBends)
        {
            var hand = new HandPose { Status = TrackingStatus.Tracked, Confidence = 0.9f, Timestamp = 1.0 };
            hand[HandJoint.Wrist] = Vector3.zero;
            float[] lateral = { -0.025f, -0.008f, 0.008f, 0.025f };
            for (int f = 0; f < 4; f++)
            {
                Vector3 knuckle = new Vector3(lateral[f], 0f, 0.09f);
                Vector3 metacarpal = knuckle.normalized;
                float spreadHere = f == 0 ? spread : f == 3 ? -spread : 0f;

                // Toward the thumb (-X) about the back (+Y); into the palm (-Y) about the side.
                Quaternion spreadTurn = Quaternion.AngleAxis(-spreadHere, Vector3.up);
                int first = (int)HandJoint.IndexMcp + (f * 4);
                hand.Positions[first] = knuckle;
                Vector3 direction = spreadTurn * metacarpal;
                Vector3 at = knuckle;
                float[] angles = { bends, middleBends, endBends };
                float total = 0f;
                for (int joint = 0; joint < 3; joint++)
                {
                    total += angles[joint];
                    Vector3 segment = Quaternion.AngleAxis(total, Vector3.Cross(direction, Vector3.down).normalized) * direction;
                    at += segment * 0.03f;
                    hand.Positions[first + joint + 1] = at;
                }
            }

            // The thumb from its base beside the wrist, turned from the index metacarpal toward the left.
            Vector3 thumbBase = new Vector3(-0.02f, 0f, 0.02f);
            Vector3 indexMetacarpal = hand[HandJoint.IndexMcp].normalized;
            Vector3 thumbDirection = Quaternion.AngleAxis(-thumbOpen, Vector3.up) * indexMetacarpal;
            hand[HandJoint.ThumbCmc] = thumbBase;
            hand[HandJoint.ThumbMcp] = thumbBase + (thumbDirection * 0.04f);
            Vector3 bent = Quaternion.AngleAxis(thumbBends, Vector3.Cross(thumbDirection, Vector3.down).normalized) * thumbDirection;
            hand[HandJoint.ThumbIp] = hand[HandJoint.ThumbMcp] + (thumbDirection * 0.03f);
            hand[HandJoint.ThumbTip] = hand[HandJoint.ThumbIp] + (bent * 0.025f);
            return hand;
        }

        /// <summary>A model's left hand along -X with an index finger 0.08, 0.04, and 0.025 m long to its last joint, and a thumb forward of it.</summary>
        private static AvatarBodyShape FingerShape()
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            void Bone(AvatarBone bone, Vector3 at)
            {
                rest[(int)bone] = at;
                has[(int)bone] = true;
            }

            Bone(AvatarBone.LeftHand, new Vector3(-0.5f, 1.38f, 0f));
            Bone(AvatarBone.LeftIndexProximal, new Vector3(-0.58f, 1.38f, 0.02f));
            Bone(AvatarBone.LeftIndexIntermediate, new Vector3(-0.62f, 1.38f, 0.02f));
            Bone(AvatarBone.LeftIndexDistal, new Vector3(-0.645f, 1.38f, 0.02f));
            Bone(AvatarBone.LeftThumbProximal, new Vector3(-0.52f, 1.37f, 0.03f));
            Bone(AvatarBone.LeftThumbIntermediate, new Vector3(-0.55f, 1.37f, 0.05f));
            Bone(AvatarBone.LeftThumbDistal, new Vector3(-0.575f, 1.37f, 0.06f));
            var arm = new ArmShape(0.045f, 0.04f, 0.15f, 0.03f);
            return new AvatarBodyShape(rest, has, new PartShape(Vector3.zero, Vector3.one * 0.1f), arm, arm, new PartShape?[3]);
        }

        /// <summary>A hand's image positions (16:9) with only a thumb, running to the right, its end joint turned down by <paramref name="down"/> degrees.</summary>
        private static Vector2[] SeenThumb(float down)
        {
            var image = new Vector2[HandPose.JointCount];
            float radians = down * Mathf.Deg2Rad;
            Vector2[] thumb =
            {
                new Vector2(0.4f, 0.5f),
                new Vector2(0.43f, 0.5f),
                new Vector2(0.46f, 0.5f),
                new Vector2(0.46f + (0.02f * Mathf.Cos(radians)), 0.5f + (0.02f * Mathf.Sin(radians))),
            };
            for (int i = 0; i < thumb.Length; i++)
            {
                image[(int)HandJoint.ThumbCmc + i] = new Vector2(thumb[i].x / HandPose.ImageAspect, thumb[i].y);
            }

            return image;
        }

        /// <summary>Image positions (16:9) of a palm and four fingers to the right, turned by <paramref name="atBase"/> and then <paramref name="atMiddle"/> degrees at the joints.</summary>
        private static Vector2[] SeenFingers(float atBase, float atMiddle)
        {
            var image = new Vector2[HandPose.JointCount];
            Vector2 Along(float degrees) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad)) * 0.05f;
            for (int first = (int)HandJoint.IndexMcp; first <= (int)HandJoint.LittleMcp; first += 4)
            {
                image[first] = Along(0f);
                image[first + 1] = image[first] + Along(atBase);
                image[first + 2] = image[first + 1] + Along(atBase + atMiddle);
                image[first + 3] = image[first + 2] + Along(atBase + atMiddle);
            }

            for (int i = 0; i < image.Length; i++)
            {
                image[i] = new Vector2(image[i].x / HandPose.ImageAspect, image[i].y);
            }

            return image;
        }

        // Puts the joint in the image at x and y, both in the image's heights.
        private static void SeenAt(HandPose hand, HandJoint joint, float x, float y)
        {
            hand.ImagePositions[(int)joint] = new Vector2(x / HandPose.ImageAspect, y);
        }

        /// <summary>The same hand reflected through X = 0: the person's left hand.</summary>
        private static HandPose Mirrored(HandPose hand)
        {
            for (int i = 0; i < HandPose.JointCount; i++)
            {
                Vector3 p = hand.Positions[i];
                hand.Positions[i] = new Vector3(-p.x, p.y, p.z);
            }

            return hand;
        }
    }
}
