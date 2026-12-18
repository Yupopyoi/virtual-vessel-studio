using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>A turn added to the tracked arms, followed over time (avatar detailed design 7.11).</summary>
    public sealed class AddedTurnMotionTests
    {
        private const float Frame = 1f / 60f;
        private const float Seconds = 0.08f;

        private static readonly Quaternion s_turn = Quaternion.AngleAxis(30f, Vector3.forward);

        [Test]
        public void ANewTurn_StartsSlowly_InsteadOfAtFullSpeed()
        {
            FollowedTurn first = AddedTurnMotion.Follow(FollowedTurn.At(Quaternion.identity), s_turn, Frame, Seconds);
            FollowedTurn second = AddedTurnMotion.Follow(first, s_turn, Frame, Seconds);

            float firstStep = Quaternion.Angle(Quaternion.identity, first.Turn);
            float secondStep = Quaternion.Angle(first.Turn, second.Turn);

            // Easing by a share of the way each frame moved 19% (5.7°) in the first frame.
            Assert.That(firstStep, Is.LessThan(3f));
            Assert.That(secondStep, Is.GreaterThan(firstStep), "Speeds up from rest.");
        }

        [Test]
        public void AfterItsTime_ItHasComeTwoThirdsOfTheWay_HoweverTheFramesFall()
        {
            FollowedTurn stepped = FollowedTurn.At(Quaternion.identity);
            for (int i = 0; i < 8; i++)
            {
                stepped = AddedTurnMotion.Follow(stepped, s_turn, Seconds / 8f, Seconds);
            }

            FollowedTurn once = AddedTurnMotion.Follow(FollowedTurn.At(Quaternion.identity), s_turn, Seconds, Seconds);

            Assert.That(Quaternion.Angle(Quaternion.identity, stepped.Turn), Is.EqualTo(30f * 0.633f).Within(0.3f));
            Assert.That(Quaternion.Angle(stepped.Turn, once.Turn), Is.LessThan(0.2f), "Solved exactly, not by steps.");
        }

        [Test]
        public void ItNeverGoesPastTheTurn_AndEndsExactlyOnIt()
        {
            FollowedTurn turn = FollowedTurn.At(Quaternion.identity);
            float left = 30f;
            for (int i = 0; i < 120; i++)
            {
                turn = AddedTurnMotion.Follow(turn, s_turn, Frame, Seconds);
                float now = Quaternion.Angle(turn.Turn, s_turn);
                Assert.That(now, Is.LessThanOrEqualTo(left + 1e-3f), $"Frame {i}.");
                Assert.That(Quaternion.Angle(Quaternion.identity, turn.Turn), Is.LessThanOrEqualTo(30f + 1e-3f), "No overshoot.");
                left = now;
            }

            Assert.That(turn.Turn, Is.EqualTo(s_turn));
            Assert.That(turn.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ATurnThatChangesMidway_DoesNotChangeItsSpeedAtOnce()
        {
            FollowedTurn turn = FollowedTurn.At(Quaternion.identity);
            for (int i = 0; i < 4; i++)
            {
                turn = AddedTurnMotion.Follow(turn, s_turn, Frame, Seconds);
            }

            Quaternion before = turn.Turn;
            FollowedTurn kept = AddedTurnMotion.Follow(turn, s_turn, Frame, Seconds);
            FollowedTurn reversed = AddedTurnMotion.Follow(turn, Quaternion.Inverse(s_turn), Frame, Seconds);

            // Turned back the other way, 46° from where it is, it slows and turns back rather than leaping:
            // easing by a share of the way each frame moved 8.7° back at once.
            Assert.That(Quaternion.Angle(before, reversed.Turn), Is.LessThan(Quaternion.Angle(before, kept.Turn)));
            Assert.That(Quaternion.Angle(before, reversed.Turn), Is.LessThan(2f));
        }

        [Test]
        public void TheFirstFrame_IsAtTheTurnAtOnce()
        {
            Assert.That(AddedTurnMotion.Follow(FollowedTurn.At(Quaternion.identity), s_turn, float.PositiveInfinity, Seconds).Turn, Is.EqualTo(s_turn));
        }

        [Test]
        public void RotationVectors_TurnBackIntoTheSameTurn()
        {
            foreach (Quaternion q in new[] { s_turn, Quaternion.Euler(170f, -40f, 20f), Quaternion.identity, Quaternion.AngleAxis(0.001f, Vector3.up) })
            {
                Vector3 vector = AddedTurnMotion.RotationVector(q);
                Assert.That(Quaternion.Angle(q, AddedTurnMotion.FromRotationVector(vector)), Is.LessThan(0.01f));
                Assert.That(vector.magnitude * Mathf.Rad2Deg, Is.EqualTo(Quaternion.Angle(Quaternion.identity, q)).Within(0.01f));
            }
        }

        [Test]
        public void TheTrackedMotion_IsShownAtOnce_AndOnlyWhatIsAddedIsFollowed()
        {
            var motion = new AddedTurnMotion(Seconds);
            var tracked = new BodyTarget();
            var target = new BodyTarget();
            var shown = new BodyTarget();
            motion.Update(tracked, target, 0.0, shown);

            // The tracked forearm swings 40° in a frame with nothing added: shown as it is.
            tracked[UpperBodyBone.RightLowerArm] = Quaternion.AngleAxis(40f, Vector3.up);
            target.CopyFrom(tracked);
            motion.Update(tracked, target, Frame, shown);
            Assert.That(Quaternion.Angle(shown[UpperBodyBone.RightLowerArm], tracked[UpperBodyBone.RightLowerArm]), Is.LessThan(1e-3f));

            // Then 30° is added: it comes in over time.
            target[UpperBodyBone.RightLowerArm] = s_turn * tracked[UpperBodyBone.RightLowerArm];
            motion.Update(tracked, target, 2 * Frame, shown);
            float added = Quaternion.Angle(shown[UpperBodyBone.RightLowerArm], tracked[UpperBodyBone.RightLowerArm]);
            Assert.That(added, Is.GreaterThan(0f).And.LessThan(3f));
        }
    }
}
