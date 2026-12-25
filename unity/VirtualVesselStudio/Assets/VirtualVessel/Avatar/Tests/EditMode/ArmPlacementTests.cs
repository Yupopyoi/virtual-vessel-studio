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

            Assert.That(ArmPlacement.NearFaceShare(new Vector2(0.5f, -0.25f)), Is.EqualTo(1f).Within(1e-4f), "On the cheek, by the face.");
            Assert.That(ArmPlacement.NearFaceShare(new Vector2(1.6f, 0f)), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(ArmPlacement.NearFaceShare(new Vector2(2f, 0f)), Is.EqualTo(0f).Within(1e-4f), "Far beside it, by the arms.");
            Assert.That(ArmPlacement.NearFaceShare(new Vector2(0f, -0.5f)), Is.EqualTo(1f).Within(1e-4f), "At the chin.");
            Assert.That(ArmPlacement.NearFaceShare(new Vector2(0f, -0.65f)), Is.EqualTo(0.5f).Within(1e-3f), "Halfway from the chin to the neck.");
            Assert.That(ArmPlacement.NearFaceShare(new Vector2(0f, -0.8f)), Is.EqualTo(0f).Within(1e-4f), "Toward the shoulders, by the body.");
        }

        [Test]
        public void APalmByTheFace_GoesAsManyOfTheAvatarsFaceWidthsFromItsNose_InFrontOfItsHead()
        {
            // A head part 0.2 m wide (a face 0.17 m between the ears), its middle at 1.6 m, the nose below it.
            var face = new AvatarFace(new Vector3(0f, 1.53f, 0.1f), new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, 0.1f));
            Assert.That(face.Width, Is.EqualTo(0.17f).Within(1e-5f));
            var cheek = new NearFace(new Vector2(0.3f, 0.1f), 0.7f, 1f);
            (Vector3 placed, float share) = ArmPlacement.FacePalm(cheek, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f);
            float inside = 1f - ((0.051f / 0.1f) * (0.051f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f));
            Assert.That(Vector3.Distance(placed, new Vector3(0.051f, 1.547f, (0.1f * Mathf.Sqrt(inside)) + 0.015f)), Is.LessThan(1e-4f), "On the head's front, a hand's half thickness off it.");
            Assert.That(share, Is.EqualTo(1f));
            Assert.That(ArmPlacement.FacePalm(cheek, face, new Vector3(0.1f, 1.4f, 0.2f), 0.015f).Part.z, Is.EqualTo(0.2f).Within(1e-5f), "Already in front, as deep.");

            // Seen behind the ears: in the head at the arms' depth, it is left to the arms; behind the head, put by the face.
            var behind = new NearFace(new Vector2(0.3f, 0.1f), -0.2f, 1f);
            (Vector3 inHead, float inHeadShare) = ArmPlacement.FacePalm(behind, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f);
            Assert.That(inHead.z, Is.EqualTo(-0.02f).Within(1e-5f));
            Assert.That(inHeadShare, Is.EqualTo(0f).Within(1e-5f), "Deep in the head, not put by the face.");
            (Vector3 back, float backShare) = ArmPlacement.FacePalm(behind, face, new Vector3(0.1f, 1.4f, -0.15f), 0.015f);
            Assert.That(back.z, Is.EqualTo(-0.15f).Within(1e-5f));
            Assert.That(backShare, Is.EqualTo(1f), "Behind the head, by the face.");
            var beside = new NearFace(new Vector2(1f, 0f), 0.7f, 1f);
            Assert.That(Vector3.Distance(ArmPlacement.FacePalm(beside, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f).Part, new Vector3(0.17f, 1.53f, -0.02f)), Is.LessThan(1e-5f), "Out of the head's outline, as deep.");

            // A head turned 90 degrees to its left, its nose along +X: across and up stay where the face puts
            // the part, and only its depth changes, to the head's side seen from the camera.
            var turned = new AvatarFace(new Vector3(0.1f, 1.53f, 0f), new Vector3(0f, 1.6f, 0f), Quaternion.AngleAxis(90f, Vector3.up), new Vector3(0.1f, 0.12f, 0.1f));
            Vector3 onTurned = ArmPlacement.FacePalm(new NearFace(new Vector2(-0.5f, 0.1f), 0.7f, 1f), turned, new Vector3(0f, 1.4f, 0f), 0.015f).Part;
            float side = 1f - ((0.015f / 0.1f) * (0.015f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f));
            Assert.That(Vector3.Distance(onTurned, new Vector3(0.015f, 1.547f, (0.1f * Mathf.Sqrt(side)) + 0.015f)), Is.LessThan(1e-4f), $"{onTurned}");
        }

        [Test]
        public void APartOnTheMouth_OfAHeadBentDown_StaysAtTheMouthsHeight_InFrontOfTheFace()
        {
            // Moved along the head's own front, a hand on the mouth of a head bent down went up to the eyes.
            Quaternion bent = Quaternion.AngleAxis(30f, Vector3.right);
            var face = new AvatarFace(new Vector3(0f, 1.56f, 0.09f), new Vector3(0f, 1.6f, 0f), bent, new Vector3(0.1f, 0.12f, 0.1f));
            var mouth = new NearFace(new Vector2(0f, -0.2f), 1.5f, 1f);
            const float margin = 0.015f;

            (Vector3 part, float share) = ArmPlacement.FacePalm(mouth, face, new Vector3(0f, 1.4f, 0f), margin, touching: 1f);

            Assert.That(part.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(part.y, Is.EqualTo(1.56f - (0.2f * face.Width)).Within(1e-5f), "As far below the nose as the person's, in face widths.");
            Assert.That(OnHead(face, part - new Vector3(0f, 0f, margin)), Is.EqualTo(1f).Within(1e-3f), "On the head's part, the margin in front of it along the camera's axis.");
            Assert.That(OnHead(face, part - new Vector3(0f, 0f, margin + 0.002f)), Is.LessThan(1f), "On its front, not its back.");
            Assert.That(share, Is.EqualTo(1f));
        }

        [Test]
        public void APartTouchingTheFace_GoesOntoIt_FromAheadOfIt_AsFarAsItTouches()
        {
            var face = new AvatarFace(new Vector3(0f, 1.53f, 0.1f), new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, 0.1f));
            var cheek = new NearFace(new Vector2(0.3f, 0.1f), 1.5f, 1f);
            var ahead = new Vector3(0.1f, 1.4f, 0.3f);
            float surface = (0.1f * Mathf.Sqrt(1f - ((0.051f / 0.1f) * (0.051f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f)))) + 0.015f;

            // The arms put the hand ahead of the face; a hand on the face is put on it, one not touching left as deep.
            Assert.That(ArmPlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 1f).Part.z, Is.EqualTo(surface).Within(1e-4f));
            Assert.That(ArmPlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 0f).Part.z, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(ArmPlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 0.5f).Part.z, Is.EqualTo((0.3f + surface) * 0.5f).Within(1e-4f));

            // Near the outline it goes on less, so the depth does not jump as the hand crosses it: 0.15 in from
            // it (1 less the outline's squared share there), half way.
            float across = Mathf.Sqrt(1f - 0.15f) * 0.1f / face.Width;
            Vector3 rim = ArmPlacement.FacePalm(new NearFace(new Vector2(across, 0.07f / face.Width), 1.5f, 1f), face, ahead, 0.015f, touching: 1f).Part;
            float rimSurface = (0.1f * Mathf.Sqrt(0.15f)) + 0.015f;
            Assert.That(rim.z, Is.EqualTo((0.3f + rimSurface) * 0.5f).Within(1e-3f));
        }

        [Test]
        public void Touching_IsInFrontOfTheEars_NotFarOut_OnABentArm()
        {
            Vector3 upper = Vector3.down;
            Vector3 bentUp = Vector3.up;
            Assert.That(ArmPlacement.Touching(1.5f, upper, bentUp), Is.EqualTo(1f).Within(1e-5f), "Hands on the mouth read 1.1-1.9 face widths in front of the ears.");
            Assert.That(ArmPlacement.Touching(2.6f, upper, bentUp), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(ArmPlacement.Touching(3.2f, upper, bentUp), Is.EqualTo(0f), "Reached out toward the camera.");
            Assert.That(ArmPlacement.Touching(0.15f, upper, bentUp), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(ArmPlacement.Touching(-0.1f, upper, bentUp), Is.EqualTo(0f), "Behind the ears.");
            Assert.That(ArmPlacement.Touching(1.5f, upper, upper), Is.EqualTo(0f), "A straight arm reaches out.");
        }

        [Test]
        public void TheChord_AlongTheCamerasAxis_ThroughTheHeadsPart()
        {
            var face = new AvatarFace(Vector3.zero, new Vector3(0f, 1.6f, 0.02f), Quaternion.identity, new Vector3(0.08f, 0.12f, 0.1f));
            (float middle, float half, float inside, float depth) = ArmPlacement.Chord(face, new Vector3(0f, 1.6f, 5f)).Value;
            Assert.That(middle, Is.EqualTo(0.02f).Within(1e-5f), "Through the middle, whatever the depth asked at.");
            Assert.That(half, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(inside, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(depth, Is.EqualTo(0.1f).Within(1e-5f));

            var (_, offHalf, offInside, _) = ArmPlacement.Chord(face, new Vector3(0.04f, 1.6f, 0f)).Value;
            Assert.That(offInside, Is.EqualTo(0.75f).Within(1e-5f), "Half way out across.");
            Assert.That(offHalf, Is.EqualTo(0.1f * Mathf.Sqrt(0.75f)).Within(1e-5f));
            Assert.That(ArmPlacement.Chord(face, new Vector3(0.09f, 1.6f, 0f)).HasValue, Is.False, "Beside the head.");

            // Turned side on, the part is as deep as it was wide.
            var turned = new AvatarFace(Vector3.zero, new Vector3(0f, 1.6f, 0.02f), Quaternion.AngleAxis(90f, Vector3.up), new Vector3(0.08f, 0.12f, 0.1f));
            Assert.That(ArmPlacement.Chord(turned, new Vector3(0f, 1.6f, 0f)).Value.Depth, Is.EqualTo(0.08f).Within(1e-5f));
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
            ArmPlacement.Hold(shape, pose, seen, new FaceHold(Vector3.zero, 0f, target, 1f), held);
            Assert.That(Vector3.Distance(Part(held, near.Reach * palm), target), Is.LessThan(1e-4f), "The hand keeps its turn, so the part goes with the wrist.");
            AssertSame(held[UpperBodyBone.RightHand], pose[UpperBodyBone.RightHand]);
            AssertSame(held[UpperBodyBone.LeftUpperArm], pose[UpperBodyBone.LeftUpperArm], "The other arm, not held, as it was.");

            ArmPlacement.Hold(shape, pose, seen, new FaceHold(Vector3.zero, 0f, target, 0.5f), held);
            Assert.That(Vector3.Distance(Part(held, near.Reach * palm), (part + target) * 0.5f), Is.LessThan(1e-4f), "Half held, half way.");

            ArmPlacement.Hold(shape, pose, seen, default, held);
            AssertSame(held[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm], "Not held, as it was.");
        }

        [Test]
        public void HandsPutByTheFace_AreNoNearerThanHandsTogetherAre()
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

        // How far out from the middle of the face's head part a point is, as a share of the way to its surface.
        private static float OnHead(AvatarFace face, Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(face.Head) * (point - face.Center);
            return new Vector3(local.x / face.Radii.x, local.y / face.Radii.y, local.z / face.Radii.z).magnitude;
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
