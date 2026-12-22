using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The movements of standing still: breathing, the weight between the feet, the hips, and the feet kept on the floor (avatar detailed design 7.9).</summary>
    public sealed class IdleMotionTests
    {
        private static readonly LegRest s_leftLeg = new LegRest(new Vector3(-0.09f, 0.85f, 0f), new Vector3(-0.09f, 0.47f, 0.005f), new Vector3(-0.09f, 0.08f, 0f));

        [Test]
        public void ALeg_PutsItsAnkleBackOnItsPlace_WithTheKneeForward()
        {
            // The hip joint moved sideways and down, as the hips do when the weight moves.
            var hip = new Vector3(-0.075f, 0.84f, 0.004f);

            LegTurn turn = LegReach.Turn(s_leftLeg, hip, Vector3.forward);

            Vector3 knee = hip + (turn.Upper * (s_leftLeg.Knee - s_leftLeg.Hip));
            Vector3 ankle = knee + (turn.Lower * (s_leftLeg.Ankle - s_leftLeg.Knee));
            Assert.That(Vector3.Distance(ankle, s_leftLeg.Ankle), Is.LessThan(0.001f), "The foot stays where it stands.");
            Assert.That(knee.z, Is.GreaterThan(hip.z), "The knee bends to the front.");
        }

        [Test]
        public void ALeg_DoesNotTwist_WhenItOnlyBends()
        {
            var hip = new Vector3(-0.09f, 0.83f, 0f);

            LegTurn turn = LegReach.Turn(s_leftLeg, hip, Vector3.forward);

            // The front of the thigh still faces forward: its turn is about the side axis only.
            Vector3 front = turn.Upper * Vector3.forward;
            Assert.That(Mathf.Abs(front.x), Is.LessThan(0.01f));
        }

        [Test]
        public void ALeg_KeepsTurningALittle_AsItsThighComesLevelWithTheForward()
        {
            // The hips sink toward an ankle in front: the bent thigh rises past level, along the forward, where it
            // had no side to face and flipped over about itself (2026-12-23).
            var hip = new Vector3(-0.09f, 0.5f, 0f);
            var down = new Vector3(0f, -0.6f, 0.8f);
            LegTurn? last = null;
            float most = 0f;
            for (float distance = 0.5f; distance <= 0.76f; distance += 0.005f)
            {
                LegTurn turn = LegReach.Turn(s_leftLeg, hip, hip + (down * distance), Vector3.forward);
                if (last.HasValue)
                {
                    most = Mathf.Max(most, Quaternion.Angle(last.Value.Upper, turn.Upper), Quaternion.Angle(last.Value.Lower, turn.Lower));
                }

                last = turn;
            }

            Assert.That(most, Is.LessThan(5f), "each small step of the hips turns the leg a little");
        }

        [Test]
        public void TheHips_SinkOnlyWhenALegWouldNotReach()
        {
            Assert.That(LegReach.Sink(s_leftLeg, s_leftLeg.Hip), Is.EqualTo(0f).Within(1e-5f), "At rest.");
            Assert.That(LegReach.Sink(s_leftLeg, s_leftLeg.Hip + new Vector3(0f, -0.01f, 0f)), Is.EqualTo(0f), "Lower than the rest.");

            float raised = LegReach.Sink(s_leftLeg, s_leftLeg.Hip + new Vector3(0.01f, 0.003f, 0f));

            Assert.That(raised, Is.GreaterThan(0.003f).And.LessThan(0.004f), "Raised 3 mm and shifted 1 cm: a little over 3 mm.");
        }

        [Test]
        public void Breathing_StaysBetweenOutAndIn_AtAboutFifteenBreathsAMinute()
        {
            int breaths = 0;
            float previous = IdlePose.Breath(1000.0);
            bool rising = false;
            for (int frame = 1; frame <= 60 * 120; frame++)
            {
                float breath = IdlePose.Breath(1000.0 + (frame / 60.0));
                Assert.That(breath, Is.InRange(0f, 1f));
                if (rising && breath < previous)
                {
                    breaths++;
                }

                rising = breath > previous;
                previous = breath;
            }

            Assert.That(breaths, Is.InRange(25, 35), "Two minutes of breathing.");
        }

        [Test]
        public void TheWeight_MovesSmoothly_BetweenTheFeet_EverySixToTwelveSeconds()
        {
            // Seconds since the machine started are large; the motion must not depend on their size.
            const double Start = 864000.0;
            float previous = IdlePose.Weight(Start);
            double lastCrossing = double.NaN;
            var gaps = new List<double>();
            for (int frame = 1; frame <= 60 * 300; frame++)
            {
                double now = Start + (frame / 60.0);
                float weight = IdlePose.Weight(now);
                Assert.That(weight, Is.InRange(-1f, 1f));
                Assert.That(Mathf.Abs(weight - previous), Is.LessThan(0.04f), "No jump from one frame to the next.");
                if (Mathf.Sign(weight) != Mathf.Sign(previous))
                {
                    if (!double.IsNaN(lastCrossing))
                    {
                        gaps.Add(now - lastCrossing);
                    }

                    lastCrossing = now;
                }

                previous = weight;
            }

            Assert.That(gaps.Count, Is.GreaterThan(20));
            foreach (double gap in gaps)
            {
                // Moves start 6 to 12 seconds apart; where the weight crosses the middle shifts a little with how far out each side is.
                Assert.That(gap, Is.InRange(5.5, 12.5));
            }

            Assert.That(IdlePose.Weight(Start + 12.3), Is.EqualTo(IdlePose.Weight(Start + 12.3)), "The same time gives the same weight.");
        }

        [Test]
        public void AmountZero_HoldsTheBodyStill()
        {
            Quaternion torso = Quaternion.AngleAxis(30f, Vector3.up);

            Assert.That(Quaternion.Angle(IdlePose.HipsTurn(torso, 1f, 0f, 0f), Quaternion.identity), Is.LessThan(0.001f));
            Assert.That(IdlePose.HipsShift(1f, 0f, 1.6f), Is.EqualTo(Vector3.zero));
            Assert.That(Quaternion.Angle(IdlePose.Breathing(UpperBodyBone.Chest, 1f, 0f, true), Quaternion.identity), Is.LessThan(0.001f));
        }

        [Test]
        public void Breathing_LeansTheChestBack_AndRaisesBothShoulders()
        {
            Quaternion chest = IdlePose.Breathing(UpperBodyBone.Chest, 1f, 1f, false);
            Quaternion left = IdlePose.Breathing(UpperBodyBone.LeftShoulder, 1f, 1f, true);
            Quaternion right = IdlePose.Breathing(UpperBodyBone.RightShoulder, 1f, 1f, true);

            Assert.That((chest * Vector3.up).z, Is.LessThan(0f), "Back, without an upper chest the chest takes it all.");
            Assert.That(Quaternion.Angle(chest, Quaternion.identity), Is.EqualTo(IdlePose.BreathChestDegrees).Within(0.01f));
            Assert.That((left * Vector3.left).y, Is.GreaterThan(0f));
            Assert.That((right * Vector3.right).y, Is.GreaterThan(0f));
            Assert.That(Quaternion.Angle(IdlePose.Breathing(UpperBodyBone.LeftUpperArm, 1f, 1f, true), Quaternion.identity), Is.LessThan(0.001f), "The arms keep the tracked direction.");
        }

        [Test]
        public void TheHips_TiltUpAndMoveOntoTheStandingFoot()
        {
            Quaternion turn = IdlePose.HipsTurn(Quaternion.identity, 1f, 1f, 1f);

            Assert.That((turn * Vector3.right).y, Is.GreaterThan(0f), "The right hip rises over the right foot.");
            Assert.That(IdlePose.HipsShift(1f, 1f, 1.6f).x, Is.EqualTo(IdlePose.ShiftMeters).Within(1e-6f));
            Assert.That(IdlePose.HipsShift(1f, 1f, 0.8f).x, Is.EqualTo(IdlePose.ShiftMeters * 0.5f).Within(1e-6f), "Smaller for a smaller avatar.");
        }

        [Test]
        public void TheHips_FollowAShareOfTheTorso()
        {
            Quaternion torso = Quaternion.AngleAxis(30f, Vector3.up);

            Quaternion turn = IdlePose.HipsTurn(torso, 0f, 0f, 1f);

            // Unity's Slerp is close, not exact (2.975° for 3° here), which no one sees.
            Assert.That(Vector3.SignedAngle(Vector3.forward, turn * Vector3.forward, Vector3.up), Is.EqualTo(30f * IdlePose.FollowShare).Within(0.05f));
        }

        [Test]
        public void EachMovement_HasItsOwnAmount()
        {
            Quaternion torso = Quaternion.AngleAxis(30f, Vector3.up);

            Quaternion followOnly = IdlePose.HipsTurn(torso, 1f, 0f, 1f);
            Quaternion shiftOnly = IdlePose.HipsTurn(torso, 1f, 1f, 0f);

            Assert.That((followOnly * Vector3.right).y, Is.EqualTo(0f).Within(1e-4f), "No tilt without the weight shift.");
            Assert.That((shiftOnly * Vector3.right).y, Is.GreaterThan(0f), "The tilt of the weight shift.");
            Assert.That(Vector3.SignedAngle(Vector3.forward, shiftOnly * Vector3.forward, Vector3.up), Is.EqualTo(IdlePose.ShiftTurnDegrees).Within(0.05f), "None of the torso's turn without the follow.");
            Assert.That(IdleTuning.Normalized(new IdleTuning { Breathing = -1f, Shift = float.NaN, Follow = 9f }), Is.EqualTo(new IdleTuning { Breathing = 0f, Shift = IdlePose.DefaultAmount, Follow = IdlePose.MaxAmount }));
        }

        [Test]
        public void TheMotion_KeepsBothFeetOnTheFloor_WhileTheHipsMove()
        {
            AvatarBodyShape shape = Standing();
            var rig = new PoseRig();
            var motion = new IdleMotion(shape) { Tuning = new IdleTuning { Shift = IdlePose.MaxAmount, Follow = IdlePose.MaxAmount } };
            float hipsTravel = 0f;
            for (int frame = 0; frame < 60 * 30; frame += 7)
            {
                motion.Apply(rig, Quaternion.AngleAxis(20f, Vector3.up) * Quaternion.AngleAxis(10f, Vector3.forward), 5000.0 + (frame / 60.0));

                foreach (bool left in new[] { true, false })
                {
                    LegRest leg = LegRest.Of(shape, left).Value;
                    Vector3 hips = rig.RootPosition.Value;
                    Quaternion hipsTurn = rig.Rotations[AvatarBone.Hips];
                    Vector3 hip = LegReach.Hip(leg, shape.Rest(AvatarBone.Hips), hips, hipsTurn);
                    Vector3 knee = hip + (rig.Rotations[left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg] * (leg.Knee - leg.Hip));
                    Vector3 ankle = knee + (rig.Rotations[left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg] * (leg.Ankle - leg.Knee));
                    Assert.That(Vector3.Distance(ankle, leg.Ankle), Is.LessThan(0.001f), $"The {(left ? "left" : "right")} foot at frame {frame}.");
                    Assert.That(Quaternion.Angle(rig.Rotations[left ? AvatarBone.LeftFoot : AvatarBone.RightFoot], Quaternion.identity), Is.LessThan(0.001f), "Flat on the floor.");
                }

                hipsTravel = Mathf.Max(hipsTravel, Mathf.Abs(rig.RootPosition.Value.x - shape.Rest(AvatarBone.Hips).x));
            }

            Assert.That(hipsTravel, Is.GreaterThan(0.01f), "The hips did move.");
        }

        [Test]
        public void AModelWithoutLegs_KeepsItsHipsWhereTheyAre()
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            has[(int)AvatarBone.Hips] = true;
            var shape = new AvatarBodyShape(rest, has, default, default, default);
            var rig = new PoseRig();

            new IdleMotion(shape).Apply(rig, Quaternion.identity, 10.0);

            Assert.That(rig.RootPosition, Is.Null);
            Assert.That(rig.Rotations, Is.Empty);
        }

        /// <summary>A body standing in the reference pose, with straight legs under the hips.</summary>
        private static AvatarBodyShape Standing()
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            void Put(AvatarBone bone, Vector3 position)
            {
                rest[(int)bone] = position;
                has[(int)bone] = true;
            }

            Put(AvatarBone.Hips, new Vector3(0f, 0.9f, 0f));
            Put(AvatarBone.Head, new Vector3(0f, 1.45f, 0f));
            Put(AvatarBone.LeftUpperLeg, new Vector3(-0.09f, 0.85f, 0f));
            Put(AvatarBone.LeftLowerLeg, new Vector3(-0.09f, 0.47f, 0f));
            Put(AvatarBone.LeftFoot, new Vector3(-0.09f, 0.08f, 0f));
            Put(AvatarBone.RightUpperLeg, new Vector3(0.09f, 0.85f, 0f));
            Put(AvatarBone.RightLowerLeg, new Vector3(0.09f, 0.47f, 0f));
            Put(AvatarBone.RightFoot, new Vector3(0.09f, 0.08f, 0f));
            return new AvatarBodyShape(rest, has, new PartShape(new Vector3(0f, 0.1f, 0f), new Vector3(0.1f, 0.12f, 0.1f)), default, default);
        }

        private sealed class PoseRig : IAvatarRig
        {
            public Dictionary<AvatarBone, Quaternion> Rotations { get; } = new Dictionary<AvatarBone, Quaternion>();

            public Vector3? RootPosition { get; private set; }

            public bool Has(AvatarBone bone)
            {
                return true;
            }

            public float BoneLength(AvatarBone bone)
            {
                return 0f;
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
                RootPosition = position;
            }

            public void ResetPose()
            {
                Rotations.Clear();
                RootPosition = null;
            }
        }
    }
}
