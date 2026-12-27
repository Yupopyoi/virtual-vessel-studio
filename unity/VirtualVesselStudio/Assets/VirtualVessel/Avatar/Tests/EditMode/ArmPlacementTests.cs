using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Putting a hand near the body where the person's is, for the avatar's build (avatar detailed design 7.10).</summary>
    public sealed class ArmPlacementTests
    {
        // An anime-like avatar: shoulders 0.2 m apart and a torso 0.43 m from them to the thighs, more than
        // twice that, where a person's is 1.4 times; a chest 0.09 m deep to each side.
        private const float Width = 0.2f;
        private const float Torso = 0.43f;
        private const float ChestDepth = 0.09f;
        private const float ForearmRadius = 0.04f;

        [Test]
        public void FoldedArms_PutTheHand_AtTheSameShareOfTheAvatarsBody()
        {
            AvatarBodyShape shape = Shape();
            Vector3 upper = new Vector3(0f, -0.9f, 0.44f).normalized;
            Vector3 fore = new Vector3(-1f, 0.1f, 0.3f).normalized;
            BodyTarget pose = Pose(upper, fore);
            Vector3 person = ArmPlacement.PersonWrist(false, upper, fore);
            Assert.That(ArmPlacement.Nearness(person), Is.EqualTo(1f), "In front of the chest.");
            var placed = new BodyTarget();

            ArmPlacement.Place(shape, pose, new ArmInput(0f, 1f), placed);

            // Across and up and down, the same shares of the width and the torso; in front, in the room for
            // folded forearms, out to the forearm's thickness from the chest's surface.
            Assert.That(person.z, Is.InRange(0.33f, 0.63f), "In the room for folded forearms.");
            var expected = new Vector3(person.x * Width, 1.38f + (person.y * Torso / 1.4f), ChestDepth + (ForearmRadius * (person.z - 0.33f) / 0.3f));
            Assert.That(Vector3.Distance(Wrist(placed), expected), Is.LessThan(0.001f), $"{Wrist(placed)} vs {expected}");
            Assert.That(Wrist(placed).y, Is.LessThan(Wrist(pose).y + 0.05f).And.GreaterThan(Wrist(pose).y), "Higher than pointing alone puts it on the longer torso.");
            AssertSame(placed[UpperBodyBone.LeftUpperArm], pose[UpperBodyBone.LeftUpperArm], "The other arm, weight 0, as it was.");
        }

        [Test]
        public void FoldedForearms_LieInFrontOfTheChest_TheOneInFrontFurther_AndItStaysInFront()
        {
            AvatarBodyShape shape = Shape();
            BodyTarget pose = Folded(leftForward: 0.4f, rightForward: 0.3f);
            var placed = new BodyTarget();

            ArmContacts contacts = ArmPlacement.Place(shape, pose, new ArmInput(1f, 1f), placed).Contacts;

            // The chest's front is its depth in front of the shoulders here; behind, the forearm's thickness
            // and a gap out from it; in front, two forearms' thickness and a gap further, as its forearm rises from an elbow nearly as far back.
            Assert.That(contacts.LeftFolded, Is.GreaterThan(0.99f));
            Assert.That(contacts.Front.Arm, Is.EqualTo(1), "The left wrist is further forward.");
            Assert.That(LeftWrist(placed).z, Is.EqualTo(ChestDepth + (4f * ForearmRadius) + 0.01f).Within(0.002f));
            Assert.That(Wrist(placed).z, Is.EqualTo(ChestDepth + ForearmRadius + 0.005f).Within(0.002f));

            // Nearly level, the arm in front stays in front.
            BodyTarget level = Folded(leftForward: 0.3f, rightForward: 0.32f);
            Assert.That(ArmPlacement.Contacts(shape, level, new ArmInput(1f, 1f, last: new FoldFront(1, false))).Front.Arm, Is.EqualTo(1));
            Assert.That(ArmPlacement.Contacts(shape, level, new ArmInput(1f, 1f, last: new FoldFront(-1, false))).Front.Arm, Is.EqualTo(-1));
            Assert.That(ArmPlacement.Contacts(shape, Folded(leftForward: 0.1f, rightForward: 0.6f), new ArmInput(1f, 1f, last: new FoldFront(1, false))).Front.Arm, Is.EqualTo(-1), "Clearly behind while folding, it goes behind.");
            Assert.That(contacts.Front.Held, Is.True, "Folded fully.");
            ArmContacts held = ArmPlacement.Contacts(shape, Folded(leftForward: 0.1f, rightForward: 0.6f), new ArmInput(1f, 1f, last: contacts.Front));
            Assert.That(held.Front.Arm, Is.EqualTo(1), "Folded, it stays in front however the depth reads.");
            Assert.That(held.Front.Held, Is.True);
        }

        [Test]
        public void TheForearmInFront_ChangesWhileTheArmsFold_AndStaysUntilTheyUnfold()
        {
            var rightInFront = new FoldFront(-1, false);
            var rightHeld = new FoldFront(-1, true);
            Assert.That(ArmPlacement.Front(0.5f, -0.05f, default).Arm, Is.EqualTo(-1), "The one further forward.");
            Assert.That(ArmPlacement.Front(0.5f, 0.05f, rightInFront).Arm, Is.EqualTo(-1), "Kept while the two are level.");
            FoldFront changed = ArmPlacement.Front(0.5f, 0.3f, rightInFront);
            Assert.That(changed.Arm, Is.EqualTo(1), "Folding, the other clearly ahead.");
            Assert.That(changed.Held, Is.False, "Not folded fully yet.");
            Assert.That(ArmPlacement.Front(ArmPlacement.FrontHeldFolded, 0.3f, rightInFront).Held, Is.True);
            FoldFront kept = ArmPlacement.Front(0.6f, 0.4f, rightHeld);
            Assert.That(kept.Arm, Is.EqualTo(-1), "Held, even half unfolded.");
            Assert.That(kept.Held, Is.True);
            FoldFront unfolded = ArmPlacement.Front(0f, 0.4f, rightHeld);
            Assert.That(unfolded.Arm, Is.EqualTo(0), "Unfolded, none.");
            Assert.That(unfolded.Held, Is.False, "And chosen afresh next time.");
        }

        [Test]
        public void AnArmAwayFromTheBody_OrNotTracked_IsLeftAsItIs()
        {
            AvatarBodyShape shape = Shape();
            BodyTarget sideways = Pose(Vector3.right, new Vector3(1f, 0.5f, 0f).normalized);
            var placed = new BodyTarget();
            ArmPlacement.Place(shape, sideways, new ArmInput(1f, 1f), placed);
            AssertSame(placed[UpperBodyBone.RightUpperArm], sideways[UpperBodyBone.RightUpperArm]);
            AssertSame(placed[UpperBodyBone.RightLowerArm], sideways[UpperBodyBone.RightLowerArm]);

            BodyTarget folded = Pose(new Vector3(0f, -0.9f, 0.44f).normalized, new Vector3(-1f, 0.1f, 0.3f).normalized);
            ArmPlacement.Place(shape, folded, new ArmInput(1f, 0f), placed);
            AssertSame(placed[UpperBodyBone.RightLowerArm], folded[UpperBodyBone.RightLowerArm], "Weight 0: the wrist out of the image.");
            ArmPlacement.Place(null, folded, new ArmInput(1f, 1f), placed);
            AssertSame(placed[UpperBodyBone.RightLowerArm], folded[UpperBodyBone.RightLowerArm], "No shape.");
        }

        [Test]
        public void AnArmHangingStraightBesideTheBody_StaysStraight()
        {
            AvatarBodyShape shape = Shape();
            BodyTarget hanging = Pose(Vector3.down, new Vector3(-0.1f, -1f, 0.05f).normalized);
            Assert.That(ArmPlacement.Nearness(ArmPlacement.PersonWrist(false, Vector3.down, Vector3.down)), Is.EqualTo(1f), "Beside the body.");
            var placed = new BodyTarget();

            ArmPlacement.Place(shape, hanging, new ArmInput(1f, 1f), placed);

            AssertSame(placed[UpperBodyBone.RightLowerArm], hanging[UpperBodyBone.RightLowerArm], "Not bent up to the person's share.");
            Assert.That(ArmPlacement.Bent(Vector3.down, Vector3.down), Is.EqualTo(0f));
            Assert.That(ArmPlacement.Bent(Vector3.down, new Vector3(1f, -1f, 0f)), Is.EqualTo(0.5f).Within(1e-3f), "45°, halfway.");
            Assert.That(ArmPlacement.Bent(Vector3.down, Vector3.forward), Is.EqualTo(1f));
        }

        [Test]
        public void Nearness_EasesIn_From15To5CentimetersOffTheTorso()
        {
            // Beside the torso, out past the upper arms (0.6 of the shoulder width), in meters for 0.33 m shoulders.
            float Near(float meters) => ArmPlacement.Nearness(new Vector3(0.6f + (meters / 0.33f), -0.5f, 0f));
            Assert.That(Near(0.2f), Is.EqualTo(0f));
            Assert.That(Near(0.15f), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(Near(0.10f), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(Near(0.05f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(Near(0f), Is.EqualTo(1f));
            Assert.That(ArmPlacement.Nearness(new Vector3(0f, -0.5f, 0.5f)), Is.EqualTo(1f), "Folded in front of the chest.");
            Assert.That(ArmPlacement.Nearness(new Vector3(0f, 1.2f, 0f)), Is.EqualTo(0f), "Raised overhead.");
        }

        [Test]
        public void HandsTogether_InFrontOfTheChest_AreAsManyPalmsApartAsThePersons()
        {
            // Both hands up in front of the chest, the wrists well under three palms of a
            // person's (0.29 of the shoulder width) apart. The avatar's palm is half its shoulder width, far larger for its build.
            BodyTarget pose = Heart();
            Vector3 left = ArmPlacement.PersonWrist(true, new Vector3(0f, -0.9f, 0.44f), new Vector3(0.35f, 0.75f, 0.55f));
            Vector3 right = ArmPlacement.PersonWrist(false, new Vector3(0f, -0.9f, 0.44f), new Vector3(-0.35f, 0.75f, 0.55f));
            Assert.That(ArmPlacement.Together(left, right), Is.EqualTo(1f));
            Assert.That(ArmPlacement.Contacts(Shape(), pose, new ArmInput(1f, 1f)).LeftFolded, Is.EqualTo(0f), "Not folded arms.");

            var byWidth = new BodyTarget();
            ArmPlacement.Place(Shape(), pose, new ArmInput(1f, 1f), byWidth);
            var byPalms = new BodyTarget();
            ArmPlacement.Place(Shape(palm: 0.1f), pose, new ArmInput(1f, 1f), byPalms);

            float expected = Vector3.Distance(left, right) * 0.1f / 0.29f;
            Assert.That(Vector3.Distance(LeftWrist(byPalms), Wrist(byPalms)), Is.EqualTo(expected).Within(0.005f));
            Assert.That(Vector3.Distance(LeftWrist(byWidth), Wrist(byWidth)), Is.EqualTo(Vector3.Distance(left, right) * Width).Within(0.005f), "Without fingers, a person's palm for the avatar's width.");
            Vector3 middle = (LeftWrist(byPalms) + Wrist(byPalms)) * 0.5f;
            Vector3 middleByWidth = (LeftWrist(byWidth) + Wrist(byWidth)) * 0.5f;
            Assert.That(Vector3.Distance(middle, middleByWidth), Is.LessThan(0.005f), "Moved apart about the same middle.");

            // Held out as far in forearms as the person's (0.68 of the shoulder width; the avatar's 0.23 m).
            float forward = (left.z + right.z) * 0.5f / 0.68f * 0.23f;
            Assert.That(middle.z, Is.GreaterThanOrEqualTo(forward - 0.005f));
            Assert.That(ArmPlacement.HandsForward(new Vector3(0f, 0f, 0.3f), new Vector3(0f, 0f, 0.3f), new Vector3(0f, 0f, 0.68f), new Vector3(0f, 0f, 0.68f), 0.2f), Is.EqualTo(0f), "Never back.");
        }

        [Test]
        public void HandsTogether_AreHeldAsFarAsTheMoreBentArmIsBent()
        {
            Assert.That(ArmPlacement.Held(Overhead(bend: 0f)), Is.EqualTo(0f), "Both straight.");
            Assert.That(ArmPlacement.Held(Overhead(bend: 45f)), Is.EqualTo(0.5f).Within(1e-3f), "Halfway from 30° to 60°.");
            Assert.That(ArmPlacement.Held(Heart()), Is.EqualTo(1f), "A heart before the chest.");

            BodyTarget one = Overhead(bend: 0f);
            one[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(1f, 0f, 0f));
            Assert.That(ArmPlacement.Held(one), Is.EqualTo(1f), "One arm bent is enough.");
        }

        [Test]
        public void HandsTogether_OnStraightArmsRaisedOverhead_StayAsTheArmsPoint()
        {
            // The person's straight arms raised with the hands touching above the head: brought together by
            // the avatar's, which are short for its head, they bent onto it.
            AvatarBodyShape shape = Shape(palm: 0.1f);
            BodyTarget straight = Overhead(bend: 0f);
            Assert.That(Vector3.Distance(LeftWrist(straight), Wrist(straight)), Is.LessThan(0.03f), "The wrists together.");
            var placed = new BodyTarget();

            ArmPlacement.Place(shape, straight, new ArmInput(1f, 1f), placed);

            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                AssertSame(placed.Rotations[i], straight.Rotations[i], ((UpperBodyBone)i).ToString());
            }
        }

        [Test]
        public void AWristSeen_IsReadAsSharesOfTheBody_AndPutAtTheSameSharesOnTheAvatar()
        {
            // Shoulders 0.32 m apart at 1.4 m, the nose 0.16 m above them; the left wrist 0.08 m past the
            // middle toward the right shoulder (across, inward) and halfway up to the nose.
            var left = new Vector3(0.16f, 1.4f, 0f);
            var right = new Vector3(-0.16f, 1.4f, 0f);
            var nose = new Vector3(0f, 1.56f, 0.05f);
            ImageWrist up = ImageWrist.From(new Vector3(-0.08f, 1.48f, 0.3f), left, left, right, nose);
            Assert.That(up.Across, Is.EqualTo(-0.25f).Within(1e-4f), "Inward of the middle, negative.");
            Assert.That(up.Up, Is.EqualTo(0.5f).Within(1e-4f), "Above the shoulders, of the nose's height.");
            Assert.That(up.Weight, Is.EqualTo(1f));
            ImageWrist down = ImageWrist.From(new Vector3(0.32f, 1.24f, 0f), left, left, right, nose);
            Assert.That(down.Across, Is.EqualTo(1f).Within(1e-4f), "Outward, a shoulder width from the middle.");
            Assert.That(down.Up, Is.EqualTo(-0.5f).Within(1e-4f), "Below, of the shoulder width.");
            Assert.That(ImageWrist.From(Vector3.zero, left, left, right, new Vector3(0f, 1.3f, 0f)).Weight, Is.EqualTo(0f), "No nose above the shoulders.");

            // On an avatar 0.2 m wide with the nose 0.14 m up and a torso of 0.43 m.
            Vector3 placed = ArmPlacement.ImageTarget(up, true, 0.2f, 0.14f, 0.43f, 0.12f);
            Assert.That(Vector3.Distance(placed, new Vector3(0.05f, 0.07f, 0.12f)), Is.LessThan(1e-4f), "The left arm's outward is -X.");
            Vector3 below = ArmPlacement.ImageTarget(down, false, 0.2f, 0.14f, 0.43f, 0f);
            Assert.That(below.y, Is.EqualTo(-0.5f * 0.43f / 1.4f).Within(1e-4f), "Down as a person's torso is to the avatar's.");
            Assert.That(ArmPlacement.BelowFace(0.5f), Is.EqualTo(1f).Within(1e-4f), "Up to the chin, fully.");
            Assert.That(ArmPlacement.BelowFace(0.75f), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(ArmPlacement.BelowFace(1f), Is.EqualTo(0f).Within(1e-4f), "At the nose and above, as the arms point.");
        }

        [Test]
        public void Together_EasesOut_From3To6PalmsApart_AndHandsApartKeepsTheMiddle()
        {
            Assert.That(ArmPlacement.Together(Vector3.zero, new Vector3(0.29f * 3f, 0f, 0f)), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ArmPlacement.Together(Vector3.zero, new Vector3(0.29f * 4.5f, 0f, 0f)), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(ArmPlacement.Together(Vector3.zero, new Vector3(0.29f * 6f, 0f, 0f)), Is.EqualTo(0f).Within(1e-4f));

            (Vector3 l, Vector3 r) = ArmPlacement.HandsApart(new Vector3(-0.05f, 0f, 0.1f), new Vector3(0.05f, 0f, 0.1f), new Vector3(-0.29f, 0f, 0f), new Vector3(0.29f, 0f, 0f), 0.08f, 1f);
            Assert.That(Vector3.Distance(l, r), Is.EqualTo(0.16f).Within(1e-5f), "Two palms apart.");
            Assert.That(Vector3.Distance((l + r) * 0.5f, new Vector3(0f, 0f, 0.1f)), Is.LessThan(1e-5f));
            (Vector3 l0, Vector3 r0) = ArmPlacement.HandsApart(new Vector3(-0.05f, 0f, 0.1f), new Vector3(0.05f, 0f, 0.1f), new Vector3(-0.29f, 0f, 0f), new Vector3(0.29f, 0f, 0f), 0.08f, 0f);
            Assert.That(Vector3.Distance(r0 - l0, new Vector3(0.1f, 0f, 0f)), Is.LessThan(1e-5f), "Apart, as placed.");
        }

        [Test]
        public void Reach_KeepsTheBonesLengths_BendsTowardTheHint_AndReachesStraightPastItsLength()
        {
            var shoulder = new Vector3(0.1f, 1.4f, 0f);
            var target = new Vector3(0.05f, 1.2f, 0.2f);
            (Vector3 Upper, Vector3 Lower)? reached = ArmPlacement.Reach(shoulder, target, 0.25f, 0.23f, Vector3.right);
            Assert.That(reached.HasValue, Is.True);
            Vector3 elbow = shoulder + (reached.Value.Upper * 0.25f);
            Assert.That(Vector3.Distance(elbow + (reached.Value.Lower * 0.23f), target), Is.LessThan(1e-4f));
            Assert.That(elbow.x, Is.GreaterThan(shoulder.x), "The elbow out to the hint's side.");

            (Vector3 Upper, Vector3 Lower)? far = ArmPlacement.Reach(shoulder, shoulder + new Vector3(0f, -1f, 0f), 0.25f, 0.23f, Vector3.right);
            Assert.That(Vector3.Angle(far.Value.Upper, Vector3.down), Is.LessThan(2f), "Straight toward it.");
            Assert.That(ArmPlacement.Reach(shoulder, shoulder, 0.25f, 0.23f, Vector3.right).HasValue, Is.False);
            Assert.That(ArmPlacement.Reach(shoulder, target, 0.25f, 0.23f, target - shoulder).HasValue, Is.False, "The hint along the reach says no side.");
        }

        [Test]
        public void TheElbow_GoesWhereTheForearmPointsAsTracked_ForTheSameWrist()
        {
            var shoulder = new Vector3(0.1f, 1.4f, 0f);
            var target = new Vector3(-0.02f, 1.3f, 0.25f);
            Vector3 tracked = new Vector3(-0.6f, 0.5f, 0.6f).normalized;
            Vector3 hint = ArmPlacement.ElbowToward(shoulder, target, tracked, 0.23f, Vector3.down);
            (Vector3 Upper, Vector3 Lower)? toward = ArmPlacement.Reach(shoulder, target, 0.25f, 0.23f, hint);
            (Vector3 Upper, Vector3 Lower)? down = ArmPlacement.Reach(shoulder, target, 0.25f, 0.23f, Vector3.down);
            Assert.That(Vector3.Distance(shoulder + (toward.Value.Upper * 0.25f) + (toward.Value.Lower * 0.23f), target), Is.LessThan(1e-4f), "The same wrist.");
            Assert.That(Vector3.Angle(toward.Value.Lower, tracked), Is.LessThan(Vector3.Angle(down.Value.Lower, tracked)), "The forearm nearer the tracked one.");

            foreach (Vector3 swivel in new[] { Vector3.down, Vector3.right, Vector3.back, new Vector3(0f, -1f, 1f) })
            {
                (Vector3 Upper, Vector3 Lower)? other = ArmPlacement.Reach(shoulder, target, 0.25f, 0.23f, swivel);
                Assert.That(Vector3.Angle(toward.Value.Lower, tracked), Is.LessThanOrEqualTo(Vector3.Angle(other.Value.Lower, tracked) + 0.01f), "No other elbow on the circle does better.");
            }

            Assert.That(ArmPlacement.ElbowToward(shoulder, target, Vector3.zero, 0.23f, Vector3.down), Is.EqualTo(Vector3.down), "No tracked forearm: the fallback.");
        }

        [Test]
        public void HandsTogether_AreApartAcrossAndUp_AsTheCameraSawTheWrists_InTheAvatarsPalms()
        {
            // Placed level, where the person's wrists were seen a tenth of a shoulder width apart in height.
            Quaternion torso = Quaternion.AngleAxis(10f, Vector3.forward);
            var left = new Vector3(-0.08f, 0f, 0.2f);
            var right = new Vector3(0.08f, 0f, 0.25f);
            (Vector3 l, Vector3 r) = ArmPlacement.SeenApart(left, right, torso, new Vector2(0.58f, 0.1f), 0.08f);
            Vector3 apart = torso * (r - l);
            Assert.That(apart.x, Is.EqualTo(0.58f / 0.29f * 0.08f).Within(1e-4f), "Two palms across.");
            Assert.That(apart.y, Is.EqualTo(0.1f / 0.29f * 0.08f).Within(1e-4f));
            Assert.That(apart.z, Is.EqualTo((torso * (right - left)).z).Within(1e-4f), "The depth between them kept.");
            Assert.That(Vector3.Distance((l + r) * 0.5f, (left + right) * 0.5f), Is.LessThan(1e-5f), "About their middle.");

            var body = new VirtualVessel.Tracking.BodyPose { Status = VirtualVessel.Tracking.TrackingStatus.Tracked, Confidence = 1f };
            foreach (VirtualVessel.Tracking.BodyJoint j in new[] { VirtualVessel.Tracking.BodyJoint.LeftShoulder, VirtualVessel.Tracking.BodyJoint.RightShoulder, VirtualVessel.Tracking.BodyJoint.LeftWrist, VirtualVessel.Tracking.BodyJoint.RightWrist })
            {
                body.JointConfidence[(int)j] = 1f;
                body.ImagePositions[(int)j] = new Vector2(0.5f, 0.5f);
            }

            body[VirtualVessel.Tracking.BodyJoint.LeftShoulder] = new Vector3(-0.2f, 0.5f, 0f);
            body[VirtualVessel.Tracking.BodyJoint.RightShoulder] = new Vector3(0.2f, 0.5f, 0f);
            body[VirtualVessel.Tracking.BodyJoint.LeftWrist] = new Vector3(-0.1f, 0.4f, 0.3f);
            body[VirtualVessel.Tracking.BodyJoint.RightWrist] = new Vector3(0.1f, 0.44f, 0.3f);
            Vector2 seen = ArmPlacement.SeenGap(body, mirror: false).Value;
            Assert.That(seen.x, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(seen.y, Is.EqualTo(0.1f).Within(1e-4f));
            Vector2 mirrored = ArmPlacement.SeenGap(body, mirror: true).Value;
            Assert.That(mirrored.x, Is.EqualTo(0.5f).Within(1e-4f), "In a mirror the avatar's left is the person's right, shown on the left.");
            Assert.That(mirrored.y, Is.EqualTo(-0.1f).Within(1e-4f), "The person's right wrist is the higher, and is the avatar's left.");

            body.JointConfidence[(int)VirtualVessel.Tracking.BodyJoint.LeftWrist] = 0f;
            Assert.That(ArmPlacement.SeenGap(body, mirror: false).HasValue, Is.False, "A wrist not seen.");
        }

        [Test]
        public void ThePalm_IsFromTheHandToTheMiddleFingersBase()
        {
            Assert.That(HandRetargeting.Palm(Shape(palm: 0.08f)), Is.EqualTo(0.08f).Within(1e-5f));
            Assert.That(HandRetargeting.Palm(Shape()), Is.EqualTo(0f), "Without fingers.");
        }

        [Test]
        public void MovingTheWrists_ReachesTheArmsThere_ElbowsBentAsTheyWere_HandsKeepingTheirTurn()
        {
            AvatarBodyShape shape = Shape();
            BodyTarget heart = Heart();
            Vector3 leftBefore = HandRetargeting.WristAt(shape, heart, ArmSide.Left).Value;
            Vector3 rightBefore = HandRetargeting.WristAt(shape, heart, ArmSide.Right).Value;
            var by = new Vector3(0.02f, -0.01f, 0.03f);
            var moved = new BodyTarget();
            ArmPlacement.WristsMoved(shape, heart, by, -by, moved);

            Assert.That(Vector3.Distance(HandRetargeting.WristAt(shape, moved, ArmSide.Left).Value, leftBefore + by), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(HandRetargeting.WristAt(shape, moved, ArmSide.Right).Value, rightBefore - by), Is.LessThan(1e-4f));
            AssertSame(moved[UpperBodyBone.LeftHand], heart[UpperBodyBone.LeftHand], "The hand keeps its turn.");
            Vector3 elbowBefore = heart[UpperBodyBone.LeftUpperArm] * Vector3.left;
            Vector3 elbowAfter = moved[UpperBodyBone.LeftUpperArm] * Vector3.left;
            Assert.That(Vector3.Angle(elbowBefore, elbowAfter), Is.LessThan(15f), "The elbow stays about where it was.");

            ArmPlacement.WristsMoved(shape, heart, Vector3.zero, Vector3.zero, moved);
            AssertSame(moved[UpperBodyBone.LeftUpperArm], heart[UpperBodyBone.LeftUpperArm], "Not moved.");
        }

        [Test]
        public void APalmByTheFace_IsReadInFaceWidthsFromTheNose_ReflectedInAMirror()
        {
            // Ears 0.14 m apart, 0.1 m behind the nose; the person's right palm on the right cheek.
            var nose = new Vector3(0f, 1.6f, 0.1f);
            var leftEar = new Vector3(-0.07f, 1.6f, 0f);
            var rightEar = new Vector3(0.07f, 1.6f, 0f);
            var palm = new Vector3(0.07f, 1.565f, 0.1f);
            NearFace seen = NearFace.From(palm, nose, leftEar, rightEar, mirror: false);
            Assert.That(seen.Offset.x, Is.EqualTo(0.5f).Within(1e-4f), "Half a face width toward the right.");
            Assert.That(seen.Offset.y, Is.EqualTo(-0.25f).Within(1e-4f));
            Assert.That(seen.Front, Is.EqualTo(0.1f / 0.14f).Within(1e-4f), "In front of the ears.");
            Assert.That(seen.Weight, Is.EqualTo(1f));
            Assert.That(NearFace.From(palm, nose, leftEar, rightEar, mirror: true).Offset.x, Is.EqualTo(-0.5f).Within(1e-4f), "In a mirror, toward the avatar's left.");
            Assert.That(NearFace.From(palm, nose, leftEar, leftEar, mirror: false).Weight, Is.EqualTo(0f), "No face width.");

            Assert.That(FacePlacement.NearFaceShare(new Vector2(0.5f, -0.25f)), Is.EqualTo(1f).Within(1e-4f), "On the cheek, by the face.");
            Assert.That(FacePlacement.NearFaceShare(new Vector2(1.6f, 0f)), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(FacePlacement.NearFaceShare(new Vector2(2f, 0f)), Is.EqualTo(0f).Within(1e-4f), "Far beside it, by the arms.");
            Assert.That(FacePlacement.NearFaceShare(new Vector2(0f, -0.5f)), Is.EqualTo(1f).Within(1e-4f), "At the chin.");
            Assert.That(FacePlacement.NearFaceShare(new Vector2(0f, -0.65f)), Is.EqualTo(0.5f).Within(1e-3f), "Halfway from the chin to the neck.");
            Assert.That(FacePlacement.NearFaceShare(new Vector2(0f, -0.8f)), Is.EqualTo(0f).Within(1e-4f), "Toward the shoulders, by the body.");
        }

        [Test]
        public void Holding_MovesTheWrist_SoTheHandsPartIsWherePlacingPutIt_AsFarAsItIsHeld()
        {
            AvatarBodyShape shape = Shape(palm: 0.06f);
            BodyTarget pose = Pose(new Vector3(0.3f, -0.9f, 0.3f).normalized, new Vector3(-0.3f, 0.9f, 0.3f).normalized);
            var near = new NearFace(new Vector2(0.2f, -0.2f), 1f, 1f, new Vector3(0.5f, 1f, 0f));
            var seen = new SeenWrists(default, default, null, default, near, Quaternion.identity);
            float palm = HandRetargeting.Palm(shape);
            Vector3 part = Part(pose, near.Reach * palm);
            Vector3 target = part + new Vector3(0.02f, 0.03f, -0.01f);

            var held = new BodyTarget();
            FacePlacement.Hold(shape, pose, seen, new FaceHold(Vector3.zero, 0f, target, 1f), 0f, held);
            Assert.That(Vector3.Distance(Part(held, near.Reach * palm), target), Is.LessThan(1e-4f), "The hand keeps its turn, so the part goes with the wrist.");
            AssertSame(held[UpperBodyBone.RightHand], pose[UpperBodyBone.RightHand]);
            AssertSame(held[UpperBodyBone.LeftUpperArm], pose[UpperBodyBone.LeftUpperArm], "The other arm, not held, as it was.");

            FacePlacement.Hold(shape, pose, seen, new FaceHold(Vector3.zero, 0f, target, 0.5f), 0f, held);
            Assert.That(Vector3.Distance(Part(held, near.Reach * palm), (part + target) * 0.5f), Is.LessThan(1e-4f), "Half held, half way.");

            FacePlacement.Hold(shape, pose, seen, default, 0f, held);
            AssertSame(held[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm], "Not held, as it was.");
        }

        [Test]
        public void TouchingHands_MoveAlike_NoFartherThanBothArmsReach()
        {
            // Held by the face of an avatar with a large head for its arms, the arm reaching across for a heart
            // beside the face went no farther, the other went on, and the fingertips met were apart again.
            AvatarBodyShape shape = Shape();
            BodyTarget heart = Heart();
            var by = new Vector3(-0.5f, 0f, 0f);
            (Vector3 l, Vector3 r) = ArmPlacement.BothReach(shape, heart, by, by, together: 1f);
            Assert.That(Vector3.Distance(l, r), Is.LessThan(1e-6f), "Alike.");
            Assert.That(l.magnitude, Is.LessThan(by.magnitude - 0.01f), "The right arm does not reach across so far.");
            var moved = new BodyTarget();
            ArmPlacement.WristsMoved(shape, heart, l, r, moved);
            Vector3 leftMoved = HandRetargeting.WristAt(shape, moved, ArmSide.Left).Value - HandRetargeting.WristAt(shape, heart, ArmSide.Left).Value;
            Vector3 rightMoved = HandRetargeting.WristAt(shape, moved, ArmSide.Right).Value - HandRetargeting.WristAt(shape, heart, ArmSide.Right).Value;
            Assert.That(Vector3.Distance(leftMoved, rightMoved), Is.LessThan(2e-3f), "Both wrists moved as one.");

            (Vector3 apartLeft, Vector3 apartRight) = ArmPlacement.BothReach(shape, heart, by, by, together: 0f);
            Assert.That((apartLeft, apartRight), Is.EqualTo((by, by)), "Not touching, each as far as it goes on its own.");
            (Vector3 halfLeft, _) = ArmPlacement.BothReach(shape, heart, by, by, together: 0.5f);
            Assert.That(halfLeft.magnitude, Is.EqualTo((by.magnitude + l.magnitude) * 0.5f).Within(1e-5f), "As far as they touch.");
            var near = new Vector3(0.01f, 0f, 0f);
            Assert.That(ArmPlacement.BothReach(shape, heart, near, near, together: 1f), Is.EqualTo((near, near)), "Within reach, as asked.");
        }

        [Test]
        public void AMove_StaysWithinTheArm_AsFarAsItGoesBeforeLeavingIt()
        {
            Assert.That(ArmPlacement.ShareWithin(new Vector3(0.1f, 0f, 0f), new Vector3(0.2f, 0f, 0f), 0.2f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(ArmPlacement.ShareWithin(new Vector3(0f, 0.1f, 0f), new Vector3(0.1f, 0f, 0f), 0.2f), Is.EqualTo(1f), "All of it within.");
            Assert.That(ArmPlacement.ShareWithin(new Vector3(0.3f, 0f, 0f), new Vector3(0.1f, 0f, 0f), 0.2f), Is.EqualTo(0f), "Already out.");
            Assert.That(ArmPlacement.ShareWithin(new Vector3(0.1f, 0f, 0f), Vector3.zero, 0.2f), Is.EqualTo(1f), "No move.");
        }

        [Test]
        public void HandsTogetherPutByTheFace_StayWhereTheFacePutThem_AsFarApartAsHandsTogetherAre()
        {
            // Kept only no nearer than hands together are, hands put farther apart by the face stayed so.
            var gap = new Vector3(0.1f, 0.01f, 0f);
            (Vector3 l, Vector3 r) = ArmPlacement.PairedByFace(new Vector3(-0.2f, 0.3f, 0.2f), new Vector3(0.1f, 0.32f, 0.18f), gap);
            Assert.That(Vector3.Distance((l + r) * 0.5f, new Vector3(-0.05f, 0.31f, 0.19f)), Is.LessThan(1e-6f), "About their middle, where the face put them.");
            Assert.That(Vector3.Distance(r - l, gap), Is.LessThan(1e-6f), "As far apart as hands together are, nearer than put.");

            (Vector3 nearLeft, Vector3 nearRight) = ArmPlacement.PairedByFace(new Vector3(-0.01f, 0.3f, 0.2f), new Vector3(0.01f, 0.3f, 0.2f), gap);
            Assert.That(Vector3.Distance(nearRight - nearLeft, gap), Is.LessThan(1e-6f), "And further apart than put, not into each other.");
        }

        [Test]
        public void PointsKeptApart_AreNoNearerThanTheGap()
        {
            var gap = new Vector3(0.1f, 0f, 0f);
            (Vector3 l, Vector3 r) = ArmPlacement.NotNearer(new Vector3(-0.01f, 0.3f, 0.2f), new Vector3(0.01f, 0.3f, 0.2f), gap);
            Assert.That(Vector3.Distance((l + r) * 0.5f, new Vector3(0f, 0.3f, 0.2f)), Is.LessThan(1e-6f), "About their middle, still by the face.");
            Assert.That(Vector3.Distance(r - l, (0.2f * new Vector3(0.02f, 0f, 0f)) + (0.8f * gap)), Is.LessThan(1e-6f), "A fifth of the gap apart, moved four fifths of the way to it.");

            (Vector3 farLeft, Vector3 farRight) = ArmPlacement.NotNearer(new Vector3(-0.08f, 0.3f, 0f), new Vector3(0.08f, 0.35f, 0f), gap);
            Assert.That(Vector3.Distance(farLeft, new Vector3(-0.08f, 0.3f, 0f)), Is.LessThan(1e-6f), "Further apart than hands together are, as put.");
            Assert.That(Vector3.Distance(farRight, new Vector3(0.08f, 0.35f, 0f)), Is.LessThan(1e-6f));
        }

        [Test]
        public void UntrackedHandsByTheFace_KeepTheirPartsApart_SideBySide()
        {
            // Without the fingers tracked the palms of a heart before the mouth were a centimeter apart, and
            // keeping the forearms apart turned one arm up to the forehead.
            var left = new Vector3(-0.1f, 0.3f, 0.2f);
            var right = new Vector3(0.1f, 0.3f, 0.2f);
            var seen = new Vector3(0.01f, 0.02f, 0f);
            (Vector3 l, Vector3 r) = ArmPlacement.PartsNotNearer(left, right, seen, 0.1f);
            Vector3 parts = seen + (r - right) - (l - left);
            float share = 1f - (seen.magnitude / 0.1f);
            Assert.That(Vector3.Distance(parts, Vector3.Lerp(seen, new Vector3(0.1f, 0f, 0f), share)), Is.LessThan(1e-6f), "Side by side, toward the gap apart as far as they were nearer.");
            Assert.That(Vector3.Distance((l - left) + (r - right), Vector3.zero), Is.LessThan(1e-6f), "Moved apart about their middle.");

            (Vector3 crossedLeft, Vector3 crossedRight) = ArmPlacement.PartsNotNearer(left, right, new Vector3(-0.02f, 0f, 0f), 0.1f);
            float crossedApart = -0.02f + (crossedRight.x - right.x) - (crossedLeft.x - left.x);
            Assert.That(crossedApart, Is.GreaterThan(0.05f), "Crossed parts are put each on its own side.");

            (Vector3 apartLeft, Vector3 apartRight) = ArmPlacement.PartsNotNearer(left, right, new Vector3(0.12f, 0f, 0f), 0.1f);
            Assert.That(Vector3.Distance(apartLeft, left) + Vector3.Distance(apartRight, right), Is.LessThan(1e-6f), "Already further apart, as put.");
        }

        [Test]
        public void WithoutDepth_ArmsAreNotFolded()
        {
            // A body tracked without depth (2D) has the wrists a little in front of the hips' depth whatever the
            // person does, and folds are told by how far in front of the body they are.
            AvatarBodyShape shape = Shape();
            BodyTarget pose = Folded(leftForward: 0.4f, rightForward: 0.3f);
            Assert.That(ArmPlacement.Contacts(shape, pose, new ArmInput(1f, 1f)).LeftFolded, Is.GreaterThan(0.99f), "With depth, folded.");

            ArmContacts flat = ArmPlacement.Contacts(shape, pose, new ArmInput(1f, 1f, depthTracked: false));
            Assert.That(flat.LeftFolded, Is.EqualTo(0f));
            Assert.That(flat.RightFolded, Is.EqualTo(0f));
            Assert.That(ArmPlacement.Place(shape, pose, new ArmInput(1f, 1f, depthTracked: false), new BodyTarget()).Contacts.LeftFolded, Is.EqualTo(0f), "Not placed as folded either.");
        }

        [Test]
        public void WithoutDepth_HandsTogether_AreHeldAsFarInFrontAsHandsTogetherAre()
        {
            Assert.That(ArmPlacement.HeldDepth(0.45f, 1f), Is.EqualTo(0.7f).Within(1e-6f), "Together, where hearts are held.");
            Assert.That(ArmPlacement.HeldDepth(0.45f, 0f), Is.EqualTo(0.45f).Within(1e-6f), "Apart, as flattened.");
            Assert.That(ArmPlacement.HeldDepth(0.45f, 0.5f), Is.EqualTo(0.575f).Within(1e-6f), "As far as together.");
            Assert.That(ArmPlacement.HeldDepth(0.9f, 1f), Is.EqualTo(0.9f).Within(1e-6f), "Never back.");

            // The heart before the chest, its wrists 0.66 of the shoulder width in front: without depth, held out
            // as far in forearms as 0.7 of a person's (0.68 of the shoulder width; the avatar's 0.23 m).
            BodyTarget pose = Heart();
            var flat = new BodyTarget();
            ArmPlacement.Place(Shape(), pose, new ArmInput(1f, 1f, depthTracked: false), flat);
            var tracked = new BodyTarget();
            ArmPlacement.Place(Shape(), pose, new ArmInput(1f, 1f), tracked);
            float middle = (LeftWrist(flat).z + Wrist(flat).z) * 0.5f;
            Assert.That(middle, Is.GreaterThanOrEqualTo((0.7f / 0.68f * 0.23f) - 0.005f));
            Assert.That(middle, Is.GreaterThan(((LeftWrist(tracked).z + Wrist(tracked).z) * 0.5f) + 0.005f), "Further out than the depth tracked.");
        }

        [Test]
        public void HandsOverTheMouth_AreNotFoldedArms()
        {
            // Hands over the mouth have the forearms pointing in and the wrists below the shoulders, as folded
            // arms do; folded arms are not put by the face.
            AvatarBodyShape shape = Shape();
            BodyTarget pose = Folded(leftForward: 0.4f, rightForward: 0.3f);
            Assert.That(ArmPlacement.Contacts(shape, pose, new ArmInput(1f, 1f)).LeftFolded, Is.GreaterThan(0.99f));

            var mouth = new NearFace(new Vector2(0.1f, -0.25f), 1.5f, 1f);
            ArmContacts byFace = ArmPlacement.Contacts(shape, pose, new ArmInput(1f, 1f, new SeenWrists(default, default, null, default, mouth, Quaternion.identity)));
            Assert.That(byFace.LeftFolded, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(byFace.RightFolded, Is.EqualTo(0f).Within(1e-5f));

            var low = new NearFace(new Vector2(0.1f, -1.5f), 1.5f, 1f);
            Assert.That(ArmPlacement.Contacts(shape, pose, new ArmInput(1f, 1f, new SeenWrists(default, default, null, default, low, Quaternion.identity))).LeftFolded, Is.GreaterThan(0.99f), "A hand far below the face, folded as before.");
        }

        [Test]
        public void TheAvatarsFace_IsAtTheNose_AndTurnsWithTheHead()
        {
            // The shape's head bone at 1.5 m, its part's middle 0.1 m above it, 0.1 m deep, without eyes.
            AvatarBodyShape shape = Shape();
            var pose = new BodyTarget();
            AvatarFace still = AvatarFace.Of(shape, pose, Quaternion.identity).Value;
            Assert.That(Vector3.Distance(still.Nose, new Vector3(0f, 1.6f - (0.12f * 0.6f), 0.1f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(still.Center, new Vector3(0f, 1.6f, 0f)), Is.LessThan(1e-4f));
            AvatarFace turned = AvatarFace.Of(shape, pose, Quaternion.AngleAxis(90f, Vector3.up)).Value;
            Assert.That(Vector3.Distance(turned.Nose, new Vector3(0.1f, 1.6f - (0.12f * 0.6f), 0f)), Is.LessThan(1e-4f), "Turned about the head's bone.");
            Assert.That(AvatarFace.Of(null, pose, Quaternion.identity).HasValue, Is.False);
        }

        [Test]
        public void AHandSeenAtTheCheek_IsPutAtTheAvatarsCheek_ByItsFace_AndWithoutTheFace_AsBefore()
        {
            AvatarBodyShape shape = Shape(palm: 0.06f);
            BodyTarget pose = Pose(new Vector3(0.3f, -0.9f, 0.3f).normalized, new Vector3(-0.3f, 0.9f, 0.3f).normalized);
            var placed = new BodyTarget();
            var near = new NearFace(new Vector2(0.45f, -0.1f), 0.6f, 1f);
            ArmPlacement.Place(shape, pose, new ArmInput(0f, 1f, new SeenWrists(default, default, null, default, near, Quaternion.identity)), placed);
            AvatarFace face = AvatarFace.Of(shape, placed, Quaternion.identity).Value;
            Vector3 palm = Wrist(placed) + (placed[UpperBodyBone.RightHand] * new Vector3(0.06f, 0f, 0f));
            Vector2 offset = new Vector2(palm.x - face.Nose.x, palm.y - face.Nose.y) / face.Width;
            // Within 0.03 face widths (5 mm): the palm's turn by the reach is found once, not to the end.
            Assert.That(Vector2.Distance(offset, near.Offset), Is.LessThan(0.03f), $"As far from the nose in face widths as the person's: {offset}.");
            Vector3 local = palm - face.Center;
            float surface = face.Radii.z * Mathf.Sqrt(1f - ((local.x / face.Radii.x) * (local.x / face.Radii.x)) - ((local.y / face.Radii.y) * (local.y / face.Radii.y)));
            Assert.That(local.z, Is.GreaterThanOrEqualTo(surface), "In front of the face, not in it.");

            var before = new BodyTarget();
            var after = new BodyTarget();
            ArmPlacement.Place(shape, pose, new ArmInput(0f, 1f, new SeenWrists(default, default, null)), before);
            ArmPlacement.Place(shape, pose, new ArmInput(0f, 1f, new SeenWrists(default, default, null, default, default, Quaternion.identity)), after);
            AssertSame(after[UpperBodyBone.RightUpperArm], before[UpperBodyBone.RightUpperArm], "Without the face seen, as before.");
            AssertSame(after[UpperBodyBone.RightLowerArm], before[UpperBodyBone.RightLowerArm]);
        }

        // The right hand's part, reach from the middle finger's base of a palm 0.06 m long (Shape(palm: 0.06f)).
        private static Vector3 Part(BodyTarget pose, Vector3 reach)
        {
            return Wrist(pose) + (pose[UpperBodyBone.RightHand] * new Vector3(0.06f, 0f, 0f)) + reach;
        }

        private static Vector3 Wrist(BodyTarget pose)
        {
            return new Vector3(0.1f, 1.38f, 0f) + (pose[UpperBodyBone.RightUpperArm] * new Vector3(0.25f, 0f, 0f)) + (pose[UpperBodyBone.RightLowerArm] * new Vector3(0.23f, 0f, 0f));
        }

        private static Vector3 LeftWrist(BodyTarget pose)
        {
            return new Vector3(-0.1f, 1.38f, 0f) + (pose[UpperBodyBone.LeftUpperArm] * new Vector3(-0.25f, 0f, 0f)) + (pose[UpperBodyBone.LeftLowerArm] * new Vector3(-0.23f, 0f, 0f));
        }

        // Both arms folded: the upper arms down and a little forward, the forearms across the chest, the
        // forearm of each forward by its own share.
        private static BodyTarget Folded(float leftForward, float rightForward)
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(0f, -0.9f, 0.44f).normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(-1f, 0.1f, rightForward).normalized);
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0f, -0.9f, 0.44f).normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(1f, 0.1f, leftForward).normalized);
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftLowerArm];
            return pose;
        }

        // Both hands up in front of the chest, the forearms rising toward each other, as in a two-handed heart.
        private static BodyTarget Heart()
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(0f, -0.9f, 0.44f).normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(-0.35f, 0.75f, 0.55f).normalized);
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0f, -0.9f, 0.44f).normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0.35f, 0.75f, 0.55f).normalized);
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftLowerArm];
            return pose;
        }

        // Both arms raised overhead, the wrists meeting above the middle: straight, from the shoulders to the
        // middle above them; bent, the upper arms out and up, each forearm turned in toward the middle by
        // bend degrees from the upper arm's line.
        private static BodyTarget Overhead(float bend)
        {
            var pose = new BodyTarget();
            float reach = 0.25f + 0.23f;
            foreach (bool left in new[] { true, false })
            {
                float side = left ? -1f : 1f;
                Vector3 rest = left ? Vector3.left : Vector3.right;
                Vector3 upper;
                Vector3 lower;
                if (bend <= 0f)
                {
                    upper = new Vector3(-side * Width * 0.5f, Mathf.Sqrt((reach * reach) - (Width * Width * 0.25f)), 0f).normalized;
                    lower = upper;
                }
                else
                {
                    upper = new Vector3(side * 0.5f, 1f, 0f).normalized;
                    lower = Quaternion.AngleAxis(side * bend, Vector3.forward) * upper;
                }

                pose[left ? UpperBodyBone.LeftUpperArm : UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(rest, upper);
                pose[left ? UpperBodyBone.LeftLowerArm : UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(rest, lower);
                pose[left ? UpperBodyBone.LeftHand : UpperBodyBone.RightHand] = pose[left ? UpperBodyBone.LeftLowerArm : UpperBodyBone.RightLowerArm];
            }

            return pose;
        }

        private static BodyTarget Pose(Vector3 upper, Vector3 fore)
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, upper);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, fore);
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.AngleAxis(-80f, Vector3.forward);
            pose[UpperBodyBone.LeftLowerArm] = pose[UpperBodyBone.LeftUpperArm];
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftUpperArm];
            return pose;
        }

        /// <summary>
        /// Hips at 1 m, thighs at 0.95 m, upper arms at 1.38 m, 0.1 m from the middle, arms out along X; with
        /// <paramref name="palm"/>, the middle fingers' bases that far past the wrists.
        /// </summary>
        private static AvatarBodyShape Shape(float palm = 0f)
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            void Bone(AvatarBone bone, float x, float y)
            {
                rest[(int)bone] = new Vector3(x, y, 0f);
                has[(int)bone] = true;
            }

            Bone(AvatarBone.Hips, 0f, 1f);
            Bone(AvatarBone.LeftUpperLeg, -0.08f, 1.38f - Torso);
            Bone(AvatarBone.RightUpperLeg, 0.08f, 1.38f - Torso);
            Bone(AvatarBone.Spine, 0f, 1.1f);
            Bone(AvatarBone.Chest, 0f, 1.2f);
            Bone(AvatarBone.UpperChest, 0f, 1.3f);
            Bone(AvatarBone.Head, 0f, 1.5f);
            foreach (float side in new[] { -1f, 1f })
            {
                bool left = side < 0f;
                Bone(left ? AvatarBone.LeftUpperArm : AvatarBone.RightUpperArm, side * Width * 0.5f, 1.38f);
                Bone(left ? AvatarBone.LeftLowerArm : AvatarBone.RightLowerArm, side * ((Width * 0.5f) + 0.25f), 1.38f);
                Bone(left ? AvatarBone.LeftHand : AvatarBone.RightHand, side * ((Width * 0.5f) + 0.48f), 1.38f);
                if (palm > 0f)
                {
                    Bone(left ? AvatarBone.LeftMiddleProximal : AvatarBone.RightMiddleProximal, side * ((Width * 0.5f) + 0.48f + palm), 1.38f);
                }
            }

            var arm = new ArmShape(0.045f, ForearmRadius, 0.15f, 0.03f);
            PartShape?[] torso =
            {
                null,
                null,
                new PartShape(new Vector3(0f, 0.04f, 0f), new Vector3(0.12f, 0.06f, ChestDepth)),
            };
            return new AvatarBodyShape(rest, has, new PartShape(new Vector3(0f, 0.1f, 0f), new Vector3(0.1f, 0.12f, 0.1f)), arm, arm, torso);
        }

        private static void AssertSame(Quaternion actual, Quaternion expected, string message = null)
        {
            Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(0.05f), message);
        }
    }
}
