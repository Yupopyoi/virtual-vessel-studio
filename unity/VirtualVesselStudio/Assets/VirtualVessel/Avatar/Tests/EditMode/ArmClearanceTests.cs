using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Processing;
using VirtualVessel.Tracking.Recording;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Keeping the arms out of the head and torso by turning them only in depth, and measuring a model's body
    /// for it (avatar detailed design 7.6).
    /// </summary>
    public sealed class ArmClearanceTests
    {
        // An avatar with a big head for its arms, as anime models have: the head reaches 0.13 m to each side
        // of its center, the upper arm starts 0.1 m from the middle.
        private static readonly Vector3 s_headCenter = new Vector3(0f, 0.12f, 0f);
        internal static readonly Vector3 s_headRadii = new Vector3(0.13f, 0.15f, 0.13f);

        // The torso's parts on Spine, Chest, and UpperChest: 0.11-0.13 m to each side, 0.08-0.09 m to the front.
        private static readonly PartShape?[] s_torso =
        {
            new PartShape(Vector3.zero, new Vector3(0.11f, 0.06f, 0.08f)),
            new PartShape(new Vector3(0f, 0.05f, 0f), new Vector3(0.12f, 0.08f, 0.09f)),
            new PartShape(new Vector3(0f, 0.04f, 0f), new Vector3(0.13f, 0.06f, 0.09f)),
        };

        // A skirt from 0.05 m above the hips bone to 0.35 m below, flaring from 0.12 m to 0.18 m to each side:
        // a hand hanging straight down from the shoulder, 0.1 m from the middle, sinks into it.
        private static readonly PartShape?[] s_skirt =
        {
            new PartShape(new Vector3(0f, 0f, 0f), new Vector3(0.12f, 0.05f, 0.10f)),
            new PartShape(new Vector3(0f, -0.1f, 0f), new Vector3(0.14f, 0.05f, 0.12f)),
            new PartShape(new Vector3(0f, -0.2f, 0f), new Vector3(0.16f, 0.05f, 0.14f)),
            new PartShape(new Vector3(0f, -0.3f, 0f), new Vector3(0.18f, 0.05f, 0.16f)),
        };

        [Test]
        public void AForearmAcrossTheFace_TurnsInDepthAtTheElbow_ToTheSideItWasOn()
        {
            AvatarBodyShape shape = Shape(s_headRadii);
            foreach (float side in new[] { 1f, -1f })
            {
                // The right upper arm raised beside the head, the forearm across it a little in front or behind.
                BodyTarget pose = Pose(new Vector3(0.5f, 0.866f, 0f), new Vector3(-1f, 0f, 0.15f * side));
                Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "Through the head as tracked.");

                var cleared = new BodyTarget();
                ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, cleared);

                Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False, "Out of the head.");
                AssertSame(cleared[UpperBodyBone.RightUpperArm], pose[UpperBodyBone.RightUpperArm], "The upper arm was clear, so it stays.");
                float turned = Quaternion.Angle(cleared[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm]);
                Assert.That(turned, Is.GreaterThan(1f).And.LessThan(ArmClearance.MaxTurnDegrees), "The least turn that clears, not the most.");
                Vector3 forearm = cleared[UpperBodyBone.RightLowerArm] * Vector3.right;
                Assert.That(Mathf.Sign(forearm.z), Is.EqualTo(side), "In front stays in front, behind stays behind.");
                AssertSame(cleared[UpperBodyBone.RightHand], cleared[UpperBodyBone.RightLowerArm], "The hand turns with the forearm.");
                AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
                AssertSame(cleared[UpperBodyBone.LeftUpperArm], pose[UpperBodyBone.LeftUpperArm], "The other arm is untouched.");
            }
        }

        [Test]
        public void AHandHeldOnTheFace_IsLeftThere_ItsForearmNotTurnedOutOfTheHead()
        {
            // Placed by the face, the hand is already in front of it; the head's part spans the hair and
            // reached past the chin, and turning the forearm out of it took a hand off the mouth.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Pose(new Vector3(0.5f, 0.866f, 0f), new Vector3(-1f, 0f, 0.15f));
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared, new FaceHold(default, 0f, default, 1f));
            AssertSame(cleared[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm], "Held on the face, left as placed.");

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared, new FaceHold(default, 1f, default, 0.4f));
            Assert.That(Quaternion.Angle(cleared[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm]), Is.GreaterThan(1f), "Held less than half, turned out as before.");
        }

        [Test]
        public void TouchingHands_AreKeptOutOfTheBodyAsOne_TheHandMovedCarryingTheOther()
        {
            // Kept out each on its own, the arm reaching across to a heart beside a large head went back 5 cm
            // and the other stayed, and the fingertips that had met were two palms apart.
            var back = new Vector3(0.05f, 0f, 0f);
            AssertMoves(ArmClearance.AsOne(Vector3.zero, back, 1f), back, back, "The hand kept out carries the other.");
            AssertMoves(ArmClearance.AsOne(Vector3.zero, back, 0.5f), back * 0.5f, back, "As far as they touch.");
            AssertMoves(ArmClearance.AsOne(Vector3.zero, back, 0f), Vector3.zero, back, "Not touching, each on its own.");
            AssertMoves(ArmClearance.AsOne(-back, back, 1f), -back, back, "Each kept out on its own side.");
            AssertMoves(ArmClearance.AsOne(back, back, 1f), back, back, "Moved alike already.");

            // Nearly as the one moved more, without a jump where the two are as long.
            (Vector3 l, Vector3 r) = ArmClearance.AsOne(back * 0.5f, back, 1f);
            Assert.That(Vector3.Distance(l, r), Is.LessThan(1e-6f));
            Assert.That(l.x, Is.GreaterThan(0.045f).And.LessThanOrEqualTo(0.05f));
            (Vector3 up, _) = ArmClearance.AsOne(new Vector3(0f, 0.05f, 0f), new Vector3(0.05f, 0f, 0f), 1f);
            (Vector3 upMore, _) = ArmClearance.AsOne(new Vector3(0f, 0.0501f, 0f), new Vector3(0.05f, 0f, 0f), 1f);
            Assert.That(Vector3.Distance(up, upMore), Is.LessThan(1e-3f));
        }

        [Test]
        public void TouchingHands_KeptOutOfTheHead_MoveAsOne()
        {
            // The right hand behind the head, its upper arm raised toward it and its forearm across.
            AvatarBodyShape shape = Shape(s_headRadii);
            Vector3 inward = new Vector3(-0.2f, 1f, -0.05f).normalized;
            BodyTarget pose = Pose(inward, new Vector3(-1f, 0f, -0.05f));

            // The left arm bent in front, so its wrist can follow the right one.
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(-0.3f, -0.9f, 0.3f).normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0.2f, 0.4f, 0.9f).normalized);
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftLowerArm];
            var alone = new BodyTarget();
            var asOne = new BodyTarget();
            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, alone);
            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, asOne, default, together: 1f);

            Vector3 rightMoved = Wrist(shape, alone, ArmSide.Right) - Wrist(shape, pose, ArmSide.Right);
            Assert.That(rightMoved.magnitude, Is.GreaterThan(0.01f), "The right arm is kept out of the head.");
            Assert.That(Vector3.Distance(Wrist(shape, alone, ArmSide.Left), Wrist(shape, pose, ArmSide.Left)), Is.LessThan(1e-4f), "Alone, the left stays.");
            Assert.That(Vector3.Distance(Wrist(shape, asOne, ArmSide.Left) - Wrist(shape, pose, ArmSide.Left), rightMoved), Is.LessThan(2e-3f), "Touching, it comes along.");
            Assert.That(Vector3.Distance(Wrist(shape, asOne, ArmSide.Right), Wrist(shape, alone, ArmSide.Right)), Is.LessThan(1e-4f));
        }

        [Test]
        public void AnUpperArmIntoTheHead_TurnsInDepthAtTheShoulder()
        {
            // Raised toward the head and a little behind it, the forearm across behind the head: not raised,
            // so it does not go out sideways.
            AvatarBodyShape shape = Shape(s_headRadii);
            Vector3 inward = new Vector3(-0.2f, 1f, -0.05f).normalized;
            BodyTarget pose = Pose(inward, new Vector3(-1f, 0f, -0.05f));
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, cleared);

            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That((cleared[UpperBodyBone.RightUpperArm] * Vector3.right).z, Is.LessThan(inward.z), "Further back, the side it was on.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightUpperArm);
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
        }

        [Test]
        public void ARaisedArmIntoTheHead_GoesOutToItsSide_WholeAtTheShoulder_StaysStraight()
        {
            // Raised straight up and leaning in over a head large for the arms, a little behind it: turned in
            // depth, it tipped back and looked shorter, the hand down on the head.
            AvatarBodyShape shape = Shape(s_headRadii);
            Vector3 inward = new Vector3(-0.2f, 1f, -0.05f).normalized;
            BodyTarget pose = Pose(inward, inward);
            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "Into the head as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);

            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False, "Out of the head.");
            Assert.That(sides.RightRaised, Is.True);
            Vector3 upper = cleared[UpperBodyBone.RightUpperArm] * Vector3.right;
            Vector3 lower = cleared[UpperBodyBone.RightLowerArm] * Vector3.right;
            Assert.That(Vector3.Angle(upper, lower), Is.LessThan(0.1f), "Straight as tracked: the whole arm turned at the shoulder.");
            Assert.That(upper.x, Is.GreaterThan(inward.x + 0.2f), "Out to its own side.");
            float turned = Vector3.Angle(upper, inward);
            Assert.That(turned, Is.GreaterThan(1f).And.LessThan(ArmClearance.MaxTurnDegrees), "The least turn that clears, not the most.");
            Assert.That(Wrist(shape, cleared, ArmSide.Right).z, Is.EqualTo(Wrist(shape, pose, ArmSide.Right).z).Within(0.005f), "Its depth as tracked.");
            AssertSame(cleared[UpperBodyBone.RightHand], cleared[UpperBodyBone.RightLowerArm], "The hand turns with the arm.");
            AssertSame(cleared[UpperBodyBone.LeftUpperArm], pose[UpperBodyBone.LeftUpperArm], "The other arm is untouched.");

            // Held together with the other hand, each going out its own way would part them: kept out with it
            // in depth, as before.
            sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared, default, together: 1f);
            Assert.That(sides.RightRaised, Is.False);
        }

        [Test]
        public void AnArm_GoesOutOfTheHeadSideways_WhileItsForearmPointsUp_AndStaysSoAWhileOnceItDoes()
        {
            // The upper arm raised outward, the forearm 50° in from pointing up, its hand into the head.
            AvatarBodyShape shape = Shape(s_headRadii);
            float r = 50f * Mathf.Deg2Rad;
            BodyTarget pose = Pose(new Vector3(0.35f, 1f, 0f), new Vector3(-Mathf.Sin(r), Mathf.Cos(r), 0f));
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);
            Assert.That(sides.RightRaised, Is.False, "Bent past 45° from pointing up, turned in depth.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);

            var wasOut = new ArmClearance.ClearanceSides(0, 0, 0, 0, rightRaised: true);
            sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, wasOut, frontOnly: false, cleared);
            Assert.That(sides.RightRaised, Is.True, "Going out sideways, kept so up to 60°.");
            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            float bend = Vector3.Angle(pose[UpperBodyBone.RightUpperArm] * Vector3.right, pose[UpperBodyBone.RightLowerArm] * Vector3.right);
            Assert.That(Vector3.Angle(cleared[UpperBodyBone.RightUpperArm] * Vector3.right, cleared[UpperBodyBone.RightLowerArm] * Vector3.right), Is.EqualTo(bend).Within(0.1f), "Its bend kept.");
        }

        [Test]
        public void ARaisedArm_LiesAgainstTheHairThatSways_KeptOutOfTheHeadWithoutIt()
        {
            // The head's part wide with hair that sways, the head without it narrow: a person's raised arm lies
            // against the hair and the ears. Kept out of the hair, an avatar's arms went out wide, unlike the
            // person's.
            (Vector3[] rest, bool[] has) = Skeleton();
            var arm = new ArmShape(0.045f, 0.04f, 0.15f, 0.03f);
            var shape = new AvatarBodyShape(rest, has, new PartShape(s_headCenter, new Vector3(0.2f, 0.15f, 0.13f)), arm, arm, s_torso, 0f, null, new PartShape(s_headCenter, new Vector3(0.06f, 0.12f, 0.1f)));
            Vector3 up = new Vector3(0.05f, 1f, 0f).normalized;
            BodyTarget pose = Pose(up, up);
            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "Into the hair as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);

            Assert.That(sides.RightRaised, Is.True);
            AssertSame(cleared[UpperBodyBone.RightUpperArm], pose[UpperBodyBone.RightUpperArm], "As tracked.");
            AssertSame(cleared[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm]);
        }

        [Test]
        public void AHandAtTheChin_ItsForearmUpAndUpperArmDown_TurnsInDepth()
        {
            // The upper arm down and forward, the forearm up toward the chin, the hand into the head: going out
            // sideways put a short arm's hand beside the face, in the hair.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Pose(new Vector3(0f, -0.6f, 0.8f), new Vector3(-0.08f, 0.27f, -0.1f));
            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "Into the head as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);

            Assert.That(sides.RightRaised, Is.False);
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
        }

        [Test]
        public void FoldedArms_ComeForwardAtTheElbow_LookingTheSameFromTheCamera()
        {
            // Arms folded: the right upper arm down and a little forward, the forearm across the chest, in it.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Pose(new Vector3(0f, -0.9f, 0.44f), Vector3.left);
            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "Through the chest as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, cleared);

            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            AssertSame(cleared[UpperBodyBone.RightUpperArm], pose[UpperBodyBone.RightUpperArm], "The elbow is clear of the chest, so the shoulder stays.");
            Assert.That((cleared[UpperBodyBone.RightLowerArm] * Vector3.right).z, Is.GreaterThan(0f), "The forearm comes forward.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
        }

        [Test]
        public void CrossedForearms_PassOneInFrontOfTheOther_LookingTheSameFromTheCamera()
        {
            // Folded arms whose forearms cross at the same depth in front of the chest, the left a hair ahead.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Folded(leftForward: 0.62f, rightForward: 0.6f);
            Assert.That(ForearmsMeet(pose), Is.True, "Through each other as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, false, cleared);

            Assert.That(ForearmsMeet(cleared), Is.False);
            Assert.That(sides.Crossing, Is.EqualTo(1), "The left forearm was ahead, so it passes in front.");
            Assert.That((cleared[UpperBodyBone.LeftUpperArm] * Vector3.left).z, Is.GreaterThan((pose[UpperBodyBone.LeftUpperArm] * Vector3.left).z), "It comes forward at the shoulder.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.LeftUpperArm);
            AssertSame(cleared[UpperBodyBone.RightUpperArm], ClearedAlone(shape, pose)[UpperBodyBone.RightUpperArm], "The other stays as the body's clearance left it.");
            AssertSame(cleared[UpperBodyBone.RightLowerArm], ClearedAlone(shape, pose)[UpperBodyBone.RightLowerArm]);
            AssertSeenAlike(cleared, pose, UpperBodyBone.LeftLowerArm);

            // The right one just ahead next frame: the left stays in front, as the arms barely changed.
            BodyTarget next = Folded(leftForward: 0.6f, rightForward: 0.62f);
            Assert.That(ArmClearance.Apply(shape, next, Quaternion.identity, Quaternion.identity, sides, false, cleared).Crossing, Is.EqualTo(1));
        }

        [Test]
        public void TheArmInFront_ComesForwardAtTheShoulder_ItsForearmStillAcross()
        {
            // The left forearm across the chest, its hand over the right forearm near the right elbow; the
            // forearms themselves apart. A person's folded arm in front comes forward from the shoulder, its
            // forearm still across: turned at the elbow, the forearm would be shortened on the camera's image
            // and draw its wrist back to its own side.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Arms(
                new Vector3(0f, -0.9f, 0.6f), new Vector3(1f, 0f, 0f),
                new Vector3(0.4f, -0.9f, 0.5f), new Vector3(-1f, -0.9f, 0.15f));
            Assert.That(ArmClearance.Crosses(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "The hand in the other forearm as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, false, cleared);

            Assert.That(sides.Crossing, Is.EqualTo(1));
            Assert.That(ArmClearance.Crosses(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That((cleared[UpperBodyBone.LeftUpperArm] * Vector3.left).z, Is.GreaterThan((ClearedAlone(shape, pose)[UpperBodyBone.LeftUpperArm] * Vector3.left).z), "The elbow comes forward.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.LeftUpperArm);
            Vector3 forearm = cleared[UpperBodyBone.LeftLowerArm] * Vector3.left;
            Assert.That(forearm.x, Is.GreaterThan(0.99f), "The forearm still points straight across.");
        }

        [Test]
        public void TheHandBehind_TucksUnderTheArmInFront()
        {
            // The right forearm low and back, its hand up at the left elbow, as folded arms hold each other.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Arms(
                new Vector3(0f, -0.9f, 0.6f), new Vector3(1f, 0f, 0.35f),
                new Vector3(0.3f, -1f, 0.35f), new Vector3(-1f, -0.6f, 0.3f));
            pose[UpperBodyBone.RightHand] = Quaternion.FromToRotation(Vector3.right, new Vector3(-0.5f, 0.87f, 0f).normalized);
            Assert.That(ArmClearance.Crosses(shape, pose, Quaternion.identity, Quaternion.identity), Is.True, "The hand at the other elbow as tracked.");
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, false, cleared);

            BodyTarget alone = ClearedAlone(shape, pose);
            AssertSame(cleared[UpperBodyBone.LeftUpperArm], alone[UpperBodyBone.LeftUpperArm], "The arm in front is not pushed off the hand.");
            AssertSame(cleared[UpperBodyBone.LeftLowerArm], alone[UpperBodyBone.LeftLowerArm]);
        }

        [Test]
        public void HandsClaspedTogether_AreNotPushedApart()
        {
            // Palms together in front of the chest: the forearms point inward and forward, the hands meet at 45°.
            AvatarBodyShape shape = Shape(s_headRadii);
            var pose = new BodyTarget();
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0f, -1f, 0.25f).normalized);
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(0f, -1f, 0.25f).normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0.35f, 0f, 1f).normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(-0.35f, 0f, 1f).normalized);
            pose[UpperBodyBone.LeftHand] = Quaternion.FromToRotation(Vector3.left, new Vector3(1f, 0f, 1f).normalized);
            pose[UpperBodyBone.RightHand] = Quaternion.FromToRotation(Vector3.right, new Vector3(-1f, 0f, 1f).normalized);
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, false, cleared);

            Assert.That(sides.Crossing, Is.EqualTo(0));
            AssertSame(cleared[UpperBodyBone.LeftLowerArm], ClearedAlone(shape, pose)[UpperBodyBone.LeftLowerArm]);
        }

        [Test]
        public void Capsules_MeetWithinTheirRadii()
        {
            Assert.That(ArmCrossing.Meet(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), 0.04f, new Vector3(0f, -1f, 0.07f), new Vector3(0f, 1f, 0.07f), 0.04f), Is.True);
            Assert.That(ArmCrossing.Meet(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), 0.04f, new Vector3(0f, -1f, 0.09f), new Vector3(0f, 1f, 0.09f), 0.04f), Is.False);
            Assert.That(ArmCrossing.Meet(Vector3.zero, Vector3.right, 0.01f, new Vector3(1.015f, 0f, 0f), new Vector3(2f, 0f, 0f), 0.01f), Is.True, "End to end.");
        }

        [Test]
        public void AnArmHangingAtTheSide_IsNotTurned_ButAForearmAcrossTheBellyComesForwardAtTheElbow()
        {
            // A sleeve against the side of the body is cloth on cloth: not a contact.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget hanging = Pose(Vector3.down, Vector3.down);
            Assert.That(ArmClearance.Touches(shape, hanging, Quaternion.identity, Quaternion.identity), Is.False);

            // The hand on the belly: the forearm across the front of the lowest part of the torso.
            BodyTarget onBelly = Pose(Vector3.down, Vector3.left);
            Assert.That(ArmClearance.Touches(shape, onBelly, Quaternion.identity, Quaternion.identity), Is.True);
            var cleared = new BodyTarget();
            ArmClearance.Apply(shape, onBelly, Quaternion.identity, Quaternion.identity, default, frontOnly: true, cleared);

            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            AssertSame(cleared[UpperBodyBone.RightUpperArm], onBelly[UpperBodyBone.RightUpperArm], "Not swung forward at the shoulder.");
            Assert.That((cleared[UpperBodyBone.RightLowerArm] * Vector3.right).z, Is.GreaterThan(0f), "The forearm comes forward at the elbow.");
        }

        [Test]
        public void AHandHangingIntoAWideSkirt_GoesOutSideways_AtTheElbow()
        {
            AvatarBodyShape shape = Shape(s_headRadii, s_skirt);
            BodyTarget hanging = Pose(Vector3.down, Vector3.down);
            Assert.That(ArmClearance.Touches(shape, hanging, Quaternion.identity, Quaternion.identity), Is.False, "The torso's sides are not a contact.");
            Assert.That(ArmClearance.TouchesHips(shape, hanging, Quaternion.identity, Quaternion.identity), Is.True, "The hand sinks into the skirt.");
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, hanging, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);

            Assert.That(ArmClearance.TouchesHips(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That(sides.RightHips, Is.EqualTo(2), "Out sideways.");
            Vector3 forearm = cleared[UpperBodyBone.RightLowerArm] * Vector3.right;
            Assert.That(forearm.x, Is.GreaterThan(0.05f), "Out to the arm's own side.");
            Assert.That(forearm.z, Is.EqualTo(0f).Within(1e-4f), "Not in depth.");
            Assert.That(Vector3.Angle(forearm, Vector3.down), Is.LessThan(40f), "Only as far as clears: about 34° on this skirt.");
            AssertSame(cleared[UpperBodyBone.RightUpperArm], hanging[UpperBodyBone.RightUpperArm], "The elbow turn alone clears.");
        }

        [Test]
        public void AHandSinkingIntoTheFrontOfTheSkirt_ComesForward_LookingTheSameFromTheCamera()
        {
            AvatarBodyShape shape = Shape(s_headRadii, s_skirt);
            BodyTarget pose = Pose(new Vector3(0f, -0.92f, 0.4f), new Vector3(-0.3f, -1f, 0f));
            Assert.That(ArmClearance.TouchesHips(shape, pose, Quaternion.identity, Quaternion.identity), Is.True);
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, default, frontOnly: false, cleared);

            Assert.That(ArmClearance.TouchesHips(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That(sides.RightHips, Is.EqualTo(1), "Forward.");
            Assert.That((cleared[UpperBodyBone.RightLowerArm] * Vector3.right).z, Is.GreaterThan((pose[UpperBodyBone.RightLowerArm] * Vector3.right).z));
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightUpperArm);
        }

        [Test]
        public void TheWayOutOfTheHips_IsKept_UntilAnotherSideIsClearlyNearer()
        {
            var side = new Vector2(0.8f, 0.1f);
            var corner = new Vector2(0.5f, 0.6f);
            var front = new Vector2(0.2f, 0.8f);
            var back = new Vector2(0.1f, -0.8f);
            Assert.That(HipsClearance.Way(side, 0, hanging: true, frontOnly: false), Is.EqualTo(2));
            Assert.That(HipsClearance.Way(side, 0, hanging: false, frontOnly: false), Is.EqualTo(1), "A forearm across the front does not go sideways.");
            Assert.That(HipsClearance.Way(corner, 0, hanging: true, frontOnly: false), Is.EqualTo(1), "Nearer the front.");
            Assert.That(HipsClearance.Way(corner, 2, hanging: true, frontOnly: false), Is.EqualTo(2), "Kept about the corner.");
            Assert.That(HipsClearance.Way(front, 2, hanging: true, frontOnly: false), Is.EqualTo(1), "Clearly at the front.");
            Assert.That(HipsClearance.Way(side, 1, hanging: true, frontOnly: false), Is.EqualTo(2), "Clearly at the side.");
            Assert.That(HipsClearance.Way(back, 0, hanging: true, frontOnly: false), Is.EqualTo(-1));
            Assert.That(HipsClearance.Way(back, 0, hanging: true, frontOnly: true), Is.EqualTo(1), "Never behind for a body tracked without depth.");
        }

        [Test]
        public void TheHipsAndThighs_AreMeasuredInBandsThatStack_WideningWithTheSkirt()
        {
            (Vector3[] rest, bool[] has) = Skeleton();
            Vector3 hips = rest[(int)AvatarBone.Hips];
            var waist = new List<Vector3>();
            var thighs = new List<Vector3>();
            for (int i = 0; i <= 400; i++)
            {
                // A skirt flaring from 0.12 m to each side at the waist, 0.1 m above the hips bone, to 0.18 m at the hem, 0.3 m below.
                float y = 0.1f - (i * 0.001f);
                float radius = 0.12f + ((0.1f - y) * 0.15f);
                float around = i * 0.7f;
                Vector3 point = hips + new Vector3(radius * Mathf.Cos(around), y, radius * 0.8f * Mathf.Sin(around));
                (y > -0.05f ? waist : thighs).Add(point);
            }

            var head = new List<Vector3> { rest[(int)AvatarBone.Head] + new Vector3(0f, 0.1f, 0f) };
            AvatarBodyShape shape = AvatarBodyShape.Measure(rest, has, new Dictionary<AvatarBone, IReadOnlyList<Vector3>>
            {
                [AvatarBone.Head] = head,
                [AvatarBone.Hips] = waist,
                [AvatarBone.LeftUpperLeg] = thighs,
            });

            for (int band = 0; band < AvatarBodyShape.HipsBands; band++)
            {
                Assert.That(shape.Hips(band).HasValue, Is.True, $"Band {band}.");
            }

            for (int band = 0; band + 1 < AvatarBodyShape.HipsBands; band++)
            {
                PartShape above = shape.Hips(band).Value;
                PartShape below = shape.Hips(band + 1).Value;
                Assert.That(above.Center.y - above.Radii.y, Is.EqualTo(below.Center.y + below.Radii.y).Within(1e-4f), "No gap between bands.");
                Assert.That(below.Radii.x, Is.GreaterThan(above.Radii.x), "Wider toward the hem.");
            }

            Assert.That(shape.Hips(0).Value.Center.y + shape.Hips(0).Value.Radii.y, Is.EqualTo(0.08f).Within(0.002f), "From the top, outliers left out, from the hips bone.");
            Assert.That(shape.Hips(AvatarBodyShape.HipsBands - 1).Value.Radii.x, Is.LessThan(0.18f), "The hem's outliers left out.");
            AvatarBodyShape bare = AvatarBodyShape.Measure(rest, has, new Dictionary<AvatarBone, IReadOnlyList<Vector3>> { [AvatarBone.Head] = head });
            Assert.That(bare.Hips(0).HasValue, Is.False, "No points, no bands.");
        }

        [Test]
        public void AnElbowSunkIntoTheChest_ComesForwardAtTheShoulder()
        {
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Pose(new Vector3(-0.2f, -0.6f, 0.3f), Vector3.left);
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, cleared);

            Assert.That(ArmClearance.Touches(shape, cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That((cleared[UpperBodyBone.RightUpperArm] * Vector3.right).z, Is.GreaterThan((pose[UpperBodyBone.RightUpperArm] * Vector3.right).z), "Turned forward at the shoulder.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightUpperArm);
        }

        [Test]
        public void ArmsClearOfTheHead_OrNoShape_AreLeftAsTheyAre()
        {
            BodyTarget pose = Pose(Vector3.right, Vector3.up);
            pose[UpperBodyBone.LeftUpperArm] = AvatarRestPose.UpperArm(true, AvatarRestPose.DefaultArmDownDegrees);
            pose[UpperBodyBone.LeftLowerArm] = pose[UpperBodyBone.LeftUpperArm];
            var cleared = new BodyTarget();

            // The left arm hangs at rest beside the torso without reaching it.
            ArmClearance.Apply(Shape(s_headRadii), pose, Quaternion.identity, Quaternion.identity, cleared);
            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                AssertSame(cleared.Rotations[i], pose.Rotations[i], ((UpperBodyBone)i).ToString());
            }

            ArmClearance.Apply(null, Pose(Vector3.up, Vector3.left), Quaternion.identity, Quaternion.identity, cleared);
            AssertSame(cleared[UpperBodyBone.RightLowerArm], Quaternion.FromToRotation(Vector3.right, Vector3.left));
            Assert.That(ArmClearance.Touches(null, cleared, Quaternion.identity, Quaternion.identity), Is.False);
        }

        [Test]
        public void AShoulderInsideTheHead_IsNotTurned_SinceNoTurnWouldHelp()
        {
            // A head so big the shoulders are in it: turning would only swing the arm the most every frame.
            AvatarBodyShape shape = Shape(new Vector3(0.6f, 0.6f, 0.6f));
            BodyTarget pose = Pose(new Vector3(0.5f, 0.866f, 0f), Vector3.left);
            var cleared = new BodyTarget();

            ArmClearance.Apply(shape, pose, Quaternion.identity, Quaternion.identity, cleared);

            AssertSame(cleared[UpperBodyBone.RightUpperArm], pose[UpperBodyBone.RightUpperArm]);
            AssertSame(cleared[UpperBodyBone.RightLowerArm], pose[UpperBodyBone.RightLowerArm]);
        }

        [Test]
        public void TheHeadsTurn_CarriesItsShape()
        {
            // The forearm across in front of the face, 0.2 m ahead of the head bone: clear of an upright
            // head, but bowing the head 40° brings the face onto it.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget pose = Pose(new Vector3(0.054f, 0.14f, 0.2f), Vector3.left);
            Quaternion bowed = Quaternion.AngleAxis(40f, Vector3.right);

            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That(ArmClearance.Touches(shape, pose, Quaternion.identity, bowed), Is.True);
        }

        [Test]
        public void InTwoD_FoldedArms_PassInFrontOfTheChest()
        {
            // Folded as seen from the front: the upper arm down, the forearm across the chest, no depth.
            var body = new BodyPose();
            SyntheticMotion.WriteArms(body, Vector3.down, Vector3.down, Vector3.down, Vector3.left, 0.0);
            BodyFlattening.Flatten(body);
            var pose = new BodyTarget();
            PoseRetargeting.Retarget(body, mirror: false, hasUpperChest: true, AvatarRestPose.DefaultArmDownDegrees, pose);
            var cleared = new BodyTarget();

            // Remembered from before as behind: in 2D it goes in front all the same.
            var behind = new ArmClearance.ClearanceSides(-1, -1, -1, -1);
            ArmClearance.Apply(Shape(s_headRadii), pose, Quaternion.identity, Quaternion.identity, behind, frontOnly: true, cleared);

            Assert.That(ArmClearance.Touches(Shape(s_headRadii), cleared, Quaternion.identity, Quaternion.identity), Is.False);
            Assert.That((cleared[UpperBodyBone.RightUpperArm] * Vector3.right).z, Is.GreaterThan(0.2f), "The elbow in front, not behind.");
            AssertSeenAlike(cleared, pose, UpperBodyBone.RightLowerArm);
        }

        [Test]
        public void TheSide_IsKeptUntilTheForearmIsClearlyOnTheOther()
        {
            // A forearm across the face, 3 cm in front and then 3 cm behind the head's middle: within the margin, so it stays in front.
            AvatarBodyShape shape = Shape(s_headRadii);
            BodyTarget front = Pose(new Vector3(0.5f, 0.866f, 0f), new Vector3(-1f, 0f, 0.14f));
            BodyTarget behind = Pose(new Vector3(0.5f, 0.866f, 0f), new Vector3(-1f, 0f, -0.01f));
            var cleared = new BodyTarget();

            ArmClearance.ClearanceSides sides = ArmClearance.Apply(shape, front, Quaternion.identity, Quaternion.identity, default, false, cleared);
            Assert.That(sides.RightFore, Is.EqualTo(1));
            sides = ArmClearance.Apply(shape, behind, Quaternion.identity, Quaternion.identity, sides, false, cleared);

            Assert.That(sides.RightFore, Is.EqualTo(1), "Kept in front.");
            Assert.That((cleared[UpperBodyBone.RightLowerArm] * Vector3.right).z, Is.GreaterThan(0f));
            Assert.That(ArmClearance.Apply(shape, behind, Quaternion.identity, Quaternion.identity, default, false, cleared).RightFore, Is.EqualTo(-1), "Behind, with nothing remembered.");
        }

        [Test]
        public void TheController_ShowsAndSetsTheClearedArms()
        {
            AvatarBodyShape shape = Shape(s_headRadii);
            var model = new AvatarFaceTests.RecordingModel { BodyShape = shape };
            var controller = new AvatarController(model, ExpressionMapping.Default);
            var frame = new TrackingFrame();
            SyntheticMotion.WriteArms(frame.Body, Vector3.down, Vector3.down, new Vector3(0.5f, 0.866f, 0f), Vector3.left, 1.0);

            // A second of frames: the added turn is followed over time (AddedTurnMotion).
            for (int i = 0; i <= 60; i++)
            {
                controller.Update(frame, mirror: false, now: 1.0 + (i / 60.0));
            }

            var tracked = new BodyTarget();
            PoseRetargeting.Retarget(frame.Body, false, true, AvatarRestPose.DefaultArmDownDegrees, tracked);
            Quaternion neck = model.Rotations[AvatarBone.Neck];
            Quaternion head = model.Rotations[AvatarBone.Head];
            Assert.That(ArmClearance.Touches(shape, tracked, neck, head), Is.True, "Tracked, the forearm crosses the head.");
            Assert.That(ArmClearance.Touches(shape, controller.Body, neck, head), Is.False, "Shown, it does not.");
            AssertSame(model.Rotations[AvatarBone.RightLowerArm], controller.Body[UpperBodyBone.RightLowerArm], "What is shown is what is set.");
        }

        [Test]
        public void TheShape_IsMeasuredFromTheMesh_LeavingOutHairBelowTheNeck()
        {
            (Vector3[] rest, bool[] has) = Skeleton();
            var head = new List<Vector3>();
            Vector3 center = rest[(int)AvatarBone.Head] + new Vector3(0f, 0.1f, 0.01f);
            var random = new System.Random(7);
            for (int i = 0; i < 4000; i++)
            {
                // Points spread evenly over an ellipsoid 0.12 × 0.14 × 0.11, and long hair hanging to the waist behind.
                float z = (float)((random.NextDouble() * 2.0) - 1.0);
                float around = (float)(random.NextDouble() * 2.0 * Mathf.PI);
                float ring = Mathf.Sqrt(1f - (z * z));
                var direction = new Vector3(ring * Mathf.Cos(around), ring * Mathf.Sin(around), z);
                head.Add(center + Vector3.Scale(direction, new Vector3(0.12f, 0.14f, 0.11f)));
                head.Add(new Vector3(direction.x * 0.1f, 0.9f + (0.4f * Mathf.Abs(direction.y)), -0.1f));
            }

            Vector3 shoulder = rest[(int)AvatarBone.RightUpperArm];
            Vector3 elbow = rest[(int)AvatarBone.RightLowerArm];
            var upperArm = new List<Vector3>();
            for (int i = 0; i <= 100; i++)
            {
                float angle = i * 0.1f * Mathf.PI;
                upperArm.Add(Vector3.Lerp(shoulder, elbow, i / 100f) + new Vector3(0f, 0.05f * Mathf.Cos(angle), 0.05f * Mathf.Sin(angle)));
            }

            Vector3 wrist = rest[(int)AvatarBone.RightHand];
            var hand = new List<Vector3> { wrist, wrist + new Vector3(0.18f, 0f, 0f), wrist + new Vector3(0.1f, 0.02f, 0f) };
            var chest = new List<Vector3>();
            for (int i = 0; i < 400; i++)
            {
                // A box of points 0.24 wide, 0.16 high, and 0.18 deep, centered 0.05 above the chest bone.
                chest.Add(rest[(int)AvatarBone.Chest] + new Vector3(((i % 20) - 9.5f) * 0.012632f, 0.05f + (((i / 20) - 9.5f) * 0.008421f), (i % 2 == 0 ? 0.09f : -0.09f)));
            }

            AvatarBodyShape shape = AvatarBodyShape.Measure(rest, has, new Dictionary<AvatarBone, IReadOnlyList<Vector3>>
            {
                [AvatarBone.Head] = head,
                [AvatarBone.RightUpperArm] = upperArm,
                [AvatarBone.RightHand] = hand,
                [AvatarBone.Chest] = chest,
                [AvatarBone.Spine] = new List<Vector3> { rest[(int)AvatarBone.Spine] },
            });

            Assert.That(shape, Is.Not.Null);
            // The head's box leaves its outermost points out; the height reaches the highest, as tall ears and hats
            // stick up past the box (user's report with a rabbit-eared avatar, 2026-11-30).
            Assert.That(shape.Top, Is.GreaterThan(rest[(int)AvatarBone.Head].y + shape.Head.Center.y + shape.Head.Radii.y));
            Assert.That(shape.Top, Is.EqualTo(center.y + 0.14f).Within(0.005f), "The top of the head's points.");
            Assert.That(AvatarBodyShape.HeightOf(shape), Is.EqualTo(shape.Top), "Up to the highest point of the head.");
            Assert.That(AvatarBodyShape.HeightOf(null), Is.EqualTo(AvatarBodyShape.TypicalHeight), "A model not measured gets a typical height.");
            Assert.That(Vector3.Distance(shape.Head.Center, center - rest[(int)AvatarBone.Head]), Is.LessThan(0.01f), "The hair below the neck is left out.");
            // Evenly over a sphere, each coordinate is even between its ends, so leaving out the outermost
            // 5% on each side leaves 90% of the size.
            Assert.That(Vector3.Distance(shape.Head.Radii, new Vector3(0.12f, 0.14f, 0.11f) * 0.9f), Is.LessThan(0.005f));
            Assert.That(shape.Arm(false).UpperRadius, Is.EqualTo(0.05f).Within(0.001f));
            Assert.That(shape.Arm(false).HandLength, Is.EqualTo(0.18f).Within(0.001f));
            Assert.That(shape.Arm(true).UpperRadius, Is.GreaterThan(0f), "Without its mesh an arm gets a thickness from its length.");
            Assert.That(shape.Torso(1).HasValue, Is.True);
            Assert.That(Vector3.Distance(shape.Torso(1).Value.Center, new Vector3(0f, 0.05f, 0f)), Is.LessThan(0.005f), "From the chest bone.");
            Assert.That(shape.Torso(1).Value.Radii.z, Is.EqualTo(0.09f).Within(0.001f));
            Assert.That(shape.Torso(0).HasValue, Is.False, "Too few points to say the size.");
            Assert.That(shape.Torso(2).HasValue, Is.False, "No points.");
            Assert.That(AvatarBodyShape.Measure(rest, has, new Dictionary<AvatarBone, IReadOnlyList<Vector3>>()), Is.Null, "No head, nothing to keep out of.");
        }

        [Test]
        public void TheFace_IsMeasuredWithoutTheHairThatSways_TheHeadWithIt()
        {
            // One model's head is 34 cm across with its braids, and a face as wide put a hand by its face out
            // past the cheek.
            (Vector3[] rest, bool[] has) = Skeleton();
            Vector3 center = rest[(int)AvatarBone.Head] + new Vector3(0f, 0.1f, 0f);
            var head = new List<Vector3>();
            var still = new List<Vector3>();
            var random = new System.Random(11);
            for (int i = 0; i < 4000; i++)
            {
                float z = (float)((random.NextDouble() * 2.0) - 1.0);
                float around = (float)(random.NextDouble() * 2.0 * Mathf.PI);
                float ring = Mathf.Sqrt(1f - (z * z));
                Vector3 point = center + Vector3.Scale(new Vector3(ring * Mathf.Cos(around), ring * Mathf.Sin(around), z), new Vector3(0.09f, 0.12f, 0.1f));
                head.Add(point);
                still.Add(point);

                // Braids at both sides, swaying.
                head.Add(center + new Vector3((i % 2 == 0 ? -1f : 1f) * 0.17f, ((i % 50) - 25) * 0.004f, 0f));
            }

            var points = new Dictionary<AvatarBone, IReadOnlyList<Vector3>> { [AvatarBone.Head] = head };
            AvatarBodyShape shape = AvatarBodyShape.Measure(rest, has, points, still);

            Assert.That(shape.Head.Radii.x, Is.GreaterThan(0.15f), "The head, with the braids, to keep the arms out of.");
            Assert.That(shape.Face.Radii.x, Is.EqualTo(0.09f * 0.9f).Within(0.005f), "The face, without them.");
            Assert.That(AvatarFace.Of(shape, new BodyTarget(), Quaternion.identity).Value.Width, Is.EqualTo(2f * shape.Face.Radii.x * 0.85f).Within(1e-4f), "Hands are put by the face.");
            Assert.That(AvatarBodyShape.Measure(rest, has, points).Face.Radii, Is.EqualTo(AvatarBodyShape.Measure(rest, has, points).Head.Radii), "Without the still points told, the head.");
        }

        /// <summary>The right arm's upper arm and forearm pointing the given ways; the left one out sideways.</summary>
        /// <summary>
        /// Both arms folded: the upper arms down and forward, the forearms across the front of the chest, the
        /// left one a little higher so they cross, each at its own share of forward lean.
        /// </summary>
        private static BodyTarget Arms(Vector3 leftUpper, Vector3 leftFore, Vector3 rightUpper, Vector3 rightFore)
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, leftUpper.normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, leftFore.normalized);
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftLowerArm];
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, rightUpper.normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, rightFore.normalized);
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            return pose;
        }

        private static BodyTarget Folded(float leftForward, float rightForward)
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.LeftUpperArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(0f, -0.9f, leftForward).normalized);
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(0f, -0.9f, rightForward).normalized);
            pose[UpperBodyBone.LeftLowerArm] = Quaternion.FromToRotation(Vector3.left, new Vector3(1f, 0.15f, 0f).normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, new Vector3(-1f, 0.05f, 0f).normalized);
            pose[UpperBodyBone.LeftHand] = pose[UpperBodyBone.LeftLowerArm];
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            return pose;
        }

        /// <summary>What the clearance from the head and torso alone gives: the crossing step taken out by testing it apart.</summary>
        private static BodyTarget ClearedAlone(AvatarBodyShape shape, BodyTarget pose)
        {
            // Clearing each arm alone: the other arm hangs at rest, so they cannot cross.
            var result = new BodyTarget();
            foreach (bool left in new[] { true, false })
            {
                var one = new BodyTarget();
                one.CopyFrom(pose);
                UpperBodyBone upper = left ? UpperBodyBone.RightUpperArm : UpperBodyBone.LeftUpperArm;
                UpperBodyBone lower = left ? UpperBodyBone.RightLowerArm : UpperBodyBone.LeftLowerArm;
                UpperBodyBone hand = left ? UpperBodyBone.RightHand : UpperBodyBone.LeftHand;
                Quaternion down = Quaternion.AngleAxis(left ? -80f : 80f, Vector3.forward);
                one[upper] = down;
                one[lower] = down;
                one[hand] = down;
                var cleared = new BodyTarget();
                ArmClearance.Apply(shape, one, Quaternion.identity, Quaternion.identity, cleared);
                foreach (UpperBodyBone bone in left
                    ? new[] { UpperBodyBone.LeftUpperArm, UpperBodyBone.LeftLowerArm, UpperBodyBone.LeftHand }
                    : new[] { UpperBodyBone.RightUpperArm, UpperBodyBone.RightLowerArm, UpperBodyBone.RightHand })
                {
                    result[bone] = cleared[bone];
                }
            }

            return result;
        }

        /// <summary>
        /// Whether the forearms of <paramref name="pose"/> on the test skeleton pass through each other, each from
        /// the elbow to three quarters of the way to the wrist, as the clearance tests them.
        /// </summary>
        private static bool ForearmsMeet(BodyTarget pose)
        {
            Vector3 leftElbow = new Vector3(-0.1f, 1.38f, 0f) + (pose[UpperBodyBone.LeftUpperArm] * new Vector3(-0.25f, 0f, 0f));
            Vector3 rightElbow = new Vector3(0.1f, 1.38f, 0f) + (pose[UpperBodyBone.RightUpperArm] * new Vector3(0.25f, 0f, 0f));
            Vector3 leftWrist = leftElbow + (pose[UpperBodyBone.LeftLowerArm] * new Vector3(-0.23f * 0.75f, 0f, 0f));
            Vector3 rightWrist = rightElbow + (pose[UpperBodyBone.RightLowerArm] * new Vector3(0.23f * 0.75f, 0f, 0f));
            return ArmCrossing.Meet(leftElbow, leftWrist, 0.04f, rightElbow, rightWrist, 0.04f);
        }

        private static void AssertMoves((Vector3 Left, Vector3 Right) actual, Vector3 left, Vector3 right, string message)
        {
            Assert.That(Vector3.Distance(actual.Left, left), Is.LessThan(1e-6f), message);
            Assert.That(Vector3.Distance(actual.Right, right), Is.LessThan(1e-6f), message);
        }

        private static Vector3 Wrist(AvatarBodyShape shape, BodyTarget pose, ArmSide side)
        {
            return HandRetargeting.WristAt(shape, pose, side).Value;
        }

        internal static BodyTarget Pose(Vector3 upper, Vector3 fore)
        {
            var pose = new BodyTarget();
            pose[UpperBodyBone.RightUpperArm] = Quaternion.FromToRotation(Vector3.right, upper.normalized);
            pose[UpperBodyBone.RightLowerArm] = Quaternion.FromToRotation(Vector3.right, fore.normalized);
            pose[UpperBodyBone.RightHand] = pose[UpperBodyBone.RightLowerArm];
            return pose;
        }

        internal static AvatarBodyShape Shape(Vector3 headRadii, PartShape?[] hips = null)
        {
            (Vector3[] rest, bool[] has) = Skeleton();
            var arm = new ArmShape(0.045f, 0.04f, 0.15f, 0.03f);
            return new AvatarBodyShape(rest, has, new PartShape(s_headCenter, headRadii), arm, arm, s_torso, 0f, hips);
        }

        /// <summary>The reference pose of a small avatar: hips at 1 m, the head bone at 1.5 m, arms out along X.</summary>
        private static (Vector3[] Positions, bool[] Has) Skeleton()
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            void Bone(AvatarBone bone, float x, float y)
            {
                rest[(int)bone] = new Vector3(x, y, 0f);
                has[(int)bone] = true;
            }

            Bone(AvatarBone.Hips, 0f, 1f);
            Bone(AvatarBone.Spine, 0f, 1.1f);
            Bone(AvatarBone.Chest, 0f, 1.2f);
            Bone(AvatarBone.UpperChest, 0f, 1.3f);
            Bone(AvatarBone.Neck, 0f, 1.42f);
            Bone(AvatarBone.Head, 0f, 1.5f);
            foreach (float side in new[] { -1f, 1f })
            {
                bool left = side < 0f;
                Bone(left ? AvatarBone.LeftShoulder : AvatarBone.RightShoulder, side * 0.03f, 1.38f);
                Bone(left ? AvatarBone.LeftUpperArm : AvatarBone.RightUpperArm, side * 0.1f, 1.38f);
                Bone(left ? AvatarBone.LeftLowerArm : AvatarBone.RightLowerArm, side * 0.35f, 1.38f);
                Bone(left ? AvatarBone.LeftHand : AvatarBone.RightHand, side * 0.58f, 1.38f);
            }

            return (rest, has);
        }

        /// <summary>The bone points the same way seen from the camera (the front, along Z): only its depth changed.</summary>
        private static void AssertSeenAlike(BodyTarget actual, BodyTarget expected, UpperBodyBone bone)
        {
            Vector3 rest = bone == UpperBodyBone.LeftUpperArm || bone == UpperBodyBone.LeftLowerArm ? Vector3.left : Vector3.right;
            Vector2 seen = actual[bone] * rest;
            Vector2 seenExpected = expected[bone] * rest;
            Assert.That(Vector2.Angle(seen, seenExpected), Is.LessThan(0.1f), $"{bone} points the same way on the camera's image.");
        }

        private static void AssertSame(Quaternion actual, Quaternion expected, string message = null)
        {
            Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(0.05f), $"{message} {actual.eulerAngles} vs {expected.eulerAngles}");
        }
    }
}
