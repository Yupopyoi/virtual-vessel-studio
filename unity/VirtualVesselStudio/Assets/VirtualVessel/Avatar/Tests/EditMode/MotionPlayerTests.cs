using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Putting a motion's poses on an avatar (avatar detailed design 7.12).</summary>
    public sealed class MotionPlayerTests
    {
        private static readonly AvatarBone[] s_bones =
        {
            AvatarBone.Hips, AvatarBone.Spine, AvatarBone.Head,
            AvatarBone.LeftUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.LeftFoot,
            AvatarBone.RightUpperLeg, AvatarBone.RightLowerLeg, AvatarBone.RightFoot,
        };

        [Test]
        public void Bones_TurnWithTheMotionsRoot()
        {
            var model = new PoseModel(Standing());
            var pose = new HumanPose { RootRotation = Quaternion.AngleAxis(90f, Vector3.up), LeftReach = 0f, RightReach = 0f };
            pose.Rotations[(int)AvatarBone.Head] = Quaternion.AngleAxis(20f, Vector3.right);

            new MotionPlayer(model).Apply(Motion(pose), pose);

            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.Head], pose.RootRotation * pose.Rotations[(int)AvatarBone.Head]), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.Spine], pose.RootRotation), Is.LessThan(0.01f));
        }

        [Test]
        public void Hips_MoveWithTheRoot_ScaledToTheAvatarsHeight()
        {
            AvatarBodyShape shape = Standing();
            var model = new PoseModel(shape);
            var pose = new HumanPose { RootPosition = new Vector3(1f, 0f, 0f), Hips = new Vector3(0f, -0.1f, 0f) };
            HumanMotion motion = Motion(pose);
            float scale = AvatarBodyShape.HeightOf(shape) / motion.Height;

            new MotionPlayer(model).Apply(motion, pose);

            Vector3 expected = new Vector3(scale, 0f, 0f) + shape.Rest(AvatarBone.Hips) + new Vector3(0f, -0.1f * scale, 0f);
            Assert.That(Vector3.Distance(model.RootPosition.Value, expected), Is.LessThan(1e-5f));
        }

        [Test]
        public void LegsThatReach_KeepTheAnklesWhereTheMotionPutsThem_KneesForward()
        {
            AvatarBodyShape shape = Standing();
            var model = new PoseModel(shape);
            var pose = new HumanPose { Hips = new Vector3(0f, -0.12f, 0f) };
            HumanMotion motion = Motion(pose);

            new MotionPlayer(model).Apply(motion, pose);

            LegRest leg = LegRest.Of(shape, left: true).Value;
            Vector3 hips = model.RootPosition.Value;
            Vector3 hip = LegReach.Hip(leg, shape.Rest(AvatarBone.Hips), hips, Quaternion.identity);
            Vector3 knee = hip + (model.Rotations[AvatarBone.LeftUpperLeg] * (leg.Knee - leg.Hip));
            Vector3 ankle = knee + (model.Rotations[AvatarBone.LeftLowerLeg] * (leg.Ankle - leg.Knee));
            Assert.That(Vector3.Distance(ankle, leg.Ankle), Is.LessThan(0.002f), "The foot stays on the floor.");
            Assert.That(knee.z, Is.GreaterThan(0.02f), "The knee bends forward.");
        }

        [Test]
        public void LegsThatDoNotReach_TakeTheMotionsBones()
        {
            var model = new PoseModel(Standing());
            var pose = new HumanPose { Hips = new Vector3(0f, -0.12f, 0f), LeftReach = 0f };
            Quaternion kick = Quaternion.AngleAxis(-40f, Vector3.right);
            pose.Rotations[(int)AvatarBone.LeftUpperLeg] = kick;

            new MotionPlayer(model).Apply(Motion(pose), pose);

            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.LeftUpperLeg], kick), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.RightUpperLeg], Quaternion.identity), Is.GreaterThan(1f), "The other leg still reaches.");
        }

        [Test]
        public void Blending_AReachingLegIntoTurnedOne_TakesTheAnkleAndTheBonesEachFromItsOwnSide()
        {
            // The idle reaches and leaves its leg bones unused; a VRMA motion turns them and has no ankles.
            var reaching = new HumanPose { LeftAnkle = new Vector3(0f, 0.05f, 0f) };
            reaching.Rotations[(int)AvatarBone.LeftUpperLeg] = Quaternion.AngleAxis(90f, Vector3.forward);
            var turned = new HumanPose { LeftReach = 0f };
            Quaternion kick = Quaternion.AngleAxis(-30f, Vector3.right);
            turned.Rotations[(int)AvatarBone.LeftUpperLeg] = kick;
            var into = new HumanPose();

            HumanPose.Lerp(reaching, turned, 0.3f, into);

            Assert.That(into.LeftReach, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(Vector3.Distance(into.LeftAnkle, reaching.LeftAnkle), Is.LessThan(1e-6f), "not drawn toward the motion's unused ankle");
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.LeftUpperLeg], kick), Is.LessThan(0.01f), "not drawn toward the idle's unused bone");
        }

        [Test]
        public void Blending_FromReachingLegsToTurnedOnes_MovesTheLegsALittleEachFrame()
        {
            // Before, the legs switched from reaching to their bones half way, in one frame (2026-12-21 recording).
            AvatarBodyShape shape = Standing();
            var model = new PoseModel(shape);
            var player = new MotionPlayer(model);
            var reaching = new HumanPose { Hips = new Vector3(0f, -0.06f, 0f) };
            var turned = new HumanPose { LeftReach = 0f, RightReach = 0f };
            turned.Rotations[(int)AvatarBone.LeftUpperLeg] = Quaternion.AngleAxis(-45f, Vector3.right);
            turned.Rotations[(int)AvatarBone.LeftLowerLeg] = Quaternion.AngleAxis(40f, Vector3.right);
            HumanMotion motion = Motion(turned);
            var into = new HumanPose();
            const int Steps = 24;
            var upper = new List<Quaternion>();
            var lower = new List<Quaternion>();
            for (int i = 0; i <= Steps; i++)
            {
                HumanPose.Lerp(reaching, turned, (float)i / Steps, into);
                player.Apply(motion, into);
                upper.Add(model.Rotations[AvatarBone.LeftUpperLeg]);
                lower.Add(model.Rotations[AvatarBone.LeftLowerLeg]);
            }

            float whole = Quaternion.Angle(upper[0], upper[Steps]) + Quaternion.Angle(lower[0], lower[Steps]);
            float largest = 0f;
            for (int i = 1; i <= Steps; i++)
            {
                largest = Mathf.Max(largest, Quaternion.Angle(upper[i - 1], upper[i]) + Quaternion.Angle(lower[i - 1], lower[i]));
            }

            Assert.That(whole, Is.GreaterThan(10f), "the two ends differ");
            Assert.That(largest, Is.LessThan(whole * 3f / Steps), $"largest step {largest:F2} of {whole:F2} degrees");
        }

        [TestCase(-0.6f, 0.6f)]
        [TestCase(-0.8f, 0.6f)]
        [TestCase(-0.8f, 1.0f)]
        [TestCase(-0.8f, -0.6f)]
        public void Blending_FromReachingLegsIntoAMotionThatTakesTheHipsAway_TurnsTheLegsALittleEachFrame(float down, float forward)
        {
            // The motion takes the hips most of a metre down and forward or back, as sliding, while the idle's reach
            // blends out; the legs reached for the idle's ankles until they flipped over (avatar A, 2026-12-23: up to
            // 145° in a step here).
            AvatarBodyShape shape = Standing();
            var model = new PoseModel(shape);
            var player = new MotionPlayer(model);
            var reaching = new HumanPose { Hips = new Vector3(0f, -0.06f, 0f) };
            var turned = new HumanPose { LeftReach = 0f, RightReach = 0f, Hips = new Vector3(0f, down, forward) };
            turned.Rotations[(int)AvatarBone.LeftUpperLeg] = Quaternion.AngleAxis(-80f, Vector3.right);
            turned.Rotations[(int)AvatarBone.LeftLowerLeg] = Quaternion.AngleAxis(-70f, Vector3.right);
            turned.Rotations[(int)AvatarBone.RightUpperLeg] = Quaternion.AngleAxis(20f, Vector3.right);
            turned.Rotations[(int)AvatarBone.RightLowerLeg] = Quaternion.AngleAxis(110f, Vector3.right);
            HumanMotion motion = Motion(turned);
            var into = new HumanPose();
            const int Steps = 48;
            var last = new Dictionary<AvatarBone, Quaternion>();
            float largest = 0f;
            string where = "";
            for (int i = 0; i <= Steps; i++)
            {
                // Eased in and out as the automatic motion blends (MotionShuffle).
                HumanPose.Lerp(reaching, turned, Mathf.SmoothStep(0f, 1f, (float)i / Steps), into);
                player.Apply(motion, into);
                foreach (AvatarBone bone in new[] { AvatarBone.LeftUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.RightUpperLeg, AvatarBone.RightLowerLeg })
                {
                    if (last.TryGetValue(bone, out Quaternion before))
                    {
                        float step = Quaternion.Angle(before, model.Rotations[bone]);
                        if (step > largest)
                        {
                            largest = step;
                            where = $"{bone} at step {i}";
                        }
                    }

                    last[bone] = model.Rotations[bone];
                }
            }

            Assert.That(largest, Is.LessThan(8f), $"largest step {largest:F1} degrees, {where}");
            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.LeftUpperLeg], turned.Rotations[(int)AvatarBone.LeftUpperLeg]), Is.LessThan(0.5f), "ending on the motion's legs");
        }

        [Test]
        public void ReachTarget_GoesOverFromTheReachingAnkleToWhereTheTurnedBonesPutIt()
        {
            var leg = new LegRest(new Vector3(-0.1f, 0.9f, 0f), new Vector3(-0.1f, 0.5f, 0f), new Vector3(-0.1f, 0.1f, 0f));
            var hip = new Vector3(-0.1f, 0.9f, 0.3f);
            Quaternion level = Quaternion.AngleAxis(-90f, Vector3.right);
            var turned = new LegTurn(level, level);
            Quaternion turnedFoot = Quaternion.AngleAxis(30f, Vector3.up);
            var ankle = new Vector3(-0.1f, 0.1f, 0f);

            (Vector3 full, Quaternion fullFoot) = MotionPlayer.ReachTarget(leg, hip, turned, turnedFoot, ankle, Quaternion.identity, 1f);
            (Vector3 none, Quaternion noneFoot) = MotionPlayer.ReachTarget(leg, hip, turned, turnedFoot, ankle, Quaternion.identity, 0f);
            (Vector3 half, _) = MotionPlayer.ReachTarget(leg, hip, turned, turnedFoot, ankle, Quaternion.identity, 0.5f);

            Assert.That(Vector3.Distance(full, ankle), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(fullFoot, Quaternion.identity), Is.LessThan(0.01f));

            // The thigh turned level forward, the shin straight on: the ankle 0.8 m in front of the hip.
            Assert.That(Vector3.Distance(none, hip + new Vector3(0f, 0f, 0.8f)), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(noneFoot, turnedFoot), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(half, (none + ankle) / 2f), Is.LessThan(1e-4f));
        }

        [Test]
        public void BonesTheMotionDoesNotMove_GoAlongWithTheirParent()
        {
            // The idle moves the hands but not the fingers; the fingers kept the controller's turn in the root's
            // space, off the palm the motion turned (2026-12-22).
            var model = new PoseModel(Standing());
            Quaternion controllerHand = Quaternion.AngleAxis(-70f, Vector3.forward);
            Quaternion curl = Quaternion.AngleAxis(30f, Vector3.up);
            model.Held[AvatarBone.LeftHand] = controllerHand;
            model.Held[AvatarBone.LeftIndexProximal] = controllerHand * curl;
            var pose = new HumanPose { LeftReach = 0f, RightReach = 0f };
            Quaternion motionHand = Quaternion.AngleAxis(-40f, Vector3.forward) * Quaternion.AngleAxis(25f, Vector3.right);
            pose.Rotations[(int)AvatarBone.LeftHand] = motionHand;
            var motion = new HumanMotion(new[] { pose }, new[] { AvatarBone.Hips, AvatarBone.LeftHand }, 1.6f, false);

            new MotionPlayer(model).Apply(motion, pose);

            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.LeftIndexProximal], motionHand * curl), Is.LessThan(0.01f));
            Assert.That(model.Rotations.ContainsKey(AvatarBone.LeftEye), Is.False, "Bones nobody sets are left to the model.");
        }

        [Test]
        public void Blending_BonesOnlyOneMotionMoves_AreHandedOverALittleEachFrame()
        {
            // The idle has no fingers and an unpackaged motion does: they jumped between the controller's turn and
            // the motion's at the switch, both ways (2026-12-22).
            var model = new PoseModel(Standing());
            Quaternion controllerFinger = Quaternion.AngleAxis(20f, Vector3.up);
            Quaternion motionFinger = Quaternion.AngleAxis(-60f, Vector3.up);
            model.Held[AvatarBone.LeftIndexProximal] = controllerFinger;
            var pose = new HumanPose { LeftReach = 0f, RightReach = 0f };
            pose.Rotations[(int)AvatarBone.LeftIndexProximal] = motionFinger;
            var idle = new HumanMotion(new[] { pose }, new[] { AvatarBone.Hips }, 1.6f, false);
            var fingers = new HumanMotion(new[] { pose }, new[] { AvatarBone.Hips, AvatarBone.LeftIndexProximal }, 1.6f, false);
            var player = new MotionPlayer(model);
            const int Steps = 24;

            foreach ((HumanMotion leaving, HumanMotion next, Quaternion start, Quaternion end) in new[]
            {
                (idle, fingers, controllerFinger, motionFinger),
                (fingers, idle, motionFinger, controllerFinger),
            })
            {
                var turns = new List<Quaternion>();
                for (int i = 0; i <= Steps; i++)
                {
                    model.Rotations.Remove(AvatarBone.LeftIndexProximal);
                    player.Apply(next, pose, i < Steps ? leaving : null, (float)i / Steps, double.NaN);
                    turns.Add(model.Rotations.TryGetValue(AvatarBone.LeftIndexProximal, out Quaternion turn) ? turn : model.Held[AvatarBone.LeftIndexProximal]);
                }

                Assert.That(Quaternion.Angle(turns[0], start), Is.LessThan(0.01f), "starts where it was");
                Assert.That(Quaternion.Angle(turns[Steps], end), Is.LessThan(0.01f), "ends where the next motion puts it");
                for (int i = 1; i <= Steps; i++)
                {
                    Assert.That(Quaternion.Angle(turns[i - 1], turns[i]), Is.LessThan(80f * 2f / Steps), $"step {i}");
                }
            }
        }

        [Test]
        public void ArmsThroughTheHead_AreKeptOut_AsTheBodyTurns_WithTheFingersAlong()
        {
            // Motions are made on other bodies; on a model with a big head or a full chest their arms went through
            // it (the user's remark, 2026-12-22).
            AvatarBodyShape shape = ArmClearanceTests.Shape(ArmClearanceTests.s_headRadii);
            var model = new PoseModel(shape);
            BodyTarget across = ArmClearanceTests.Pose(new Vector3(0.5f, 0.866f, 0f), new Vector3(-1f, 0f, 0.15f));
            Quaternion curl = Quaternion.AngleAxis(30f, Vector3.forward);
            model.Held[AvatarBone.RightHand] = Quaternion.identity;
            model.Held[AvatarBone.RightIndexProximal] = curl;
            var pose = new HumanPose { RootRotation = Quaternion.AngleAxis(90f, Vector3.up), LeftReach = 0f, RightReach = 0f };
            var bones = new List<AvatarBone> { AvatarBone.Hips };
            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                AvatarBone bone = BodyTarget.ToAvatarBone((UpperBodyBone)i);
                pose.Rotations[(int)bone] = across.Rotations[i];
                bones.Add(bone);
            }

            var motion = new HumanMotion(new[] { pose }, bones, 1.6f, false);
            Assert.That(ArmClearance.Touches(shape, across, Quaternion.identity, Quaternion.identity), Is.True, "Through the head as made.");

            new MotionPlayer(model).Apply(motion, pose);

            Quaternion toHips = Quaternion.Inverse(pose.RootRotation);
            var shown = new BodyTarget();
            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                AvatarBone bone = BodyTarget.ToAvatarBone((UpperBodyBone)i);
                shown.Rotations[i] = toHips * (model.Rotations.TryGetValue(bone, out Quaternion turn) ? turn : pose.RootRotation);
            }

            Assert.That(ArmClearance.Touches(shape, shown, Quaternion.identity, Quaternion.identity), Is.False, "Out of the head.");
            Assert.That(Quaternion.Angle(shown[UpperBodyBone.RightLowerArm], across[UpperBodyBone.RightLowerArm]), Is.InRange(1f, ArmClearance.MaxTurnDegrees));
            Quaternion hand = model.Rotations[AvatarBone.RightHand];
            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.RightIndexProximal], hand * curl), Is.LessThan(0.05f), "The fingers go along with the hand.");
        }

        [Test]
        public void Parents_AreTheNearestBonesTheModelHas_AndComeFirst()
        {
            bool Present(AvatarBone bone) => bone != AvatarBone.UpperChest && bone != AvatarBone.LeftShoulder;

            int[] parents = MotionPlayer.Parents(Present);
            int[] order = MotionPlayer.ParentsFirst(parents, Present);

            Assert.That(parents[(int)AvatarBone.LeftUpperArm], Is.EqualTo((int)AvatarBone.Chest));
            Assert.That(parents[(int)AvatarBone.Neck], Is.EqualTo((int)AvatarBone.Chest));
            Assert.That(parents[(int)AvatarBone.RightLittleIntermediate], Is.EqualTo((int)AvatarBone.RightLittleProximal));
            Assert.That(parents[(int)AvatarBone.Hips], Is.EqualTo(-1));
            Assert.That(order, Has.Length.EqualTo(AvatarBones.Count - 2));
            var placed = new HashSet<int>();
            foreach (int bone in order)
            {
                Assert.That(parents[bone] < 0 || placed.Contains(parents[bone]), Is.True, $"{(AvatarBone)bone} after its parent");
                placed.Add(bone);
            }
        }

        [Test]
        public void EveryChildCandidate_HasTheBoneAmongItsParentCandidates()
        {
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                foreach (AvatarBone child in AvatarBones.ChildCandidates((AvatarBone)i))
                {
                    Assert.That(AvatarBones.ParentCandidates(child), Does.Contain((AvatarBone)i), $"{child} under {(AvatarBone)i}");
                }
            }
        }

        [Test]
        public void HoldingOwnBones_KeepsEachOneSidedBoneAtItsMotionsPose()
        {
            var from = new HumanPose();
            var to = new HumanPose();
            Quaternion fromTurn = Quaternion.AngleAxis(30f, Vector3.up);
            Quaternion toTurn = Quaternion.AngleAxis(-30f, Vector3.up);
            from.Rotations[(int)AvatarBone.UpperChest] = fromTurn;
            to.Rotations[(int)AvatarBone.LeftIndexProximal] = toTurn;
            var idle = new HumanMotion(new[] { from }, new[] { AvatarBone.Hips, AvatarBone.UpperChest }, 1.6f, false);
            var fingers = new HumanMotion(new[] { to }, new[] { AvatarBone.Hips, AvatarBone.LeftIndexProximal }, 1.6f, false);

            MotionShuffle.HoldOwnBones(idle, fingers, from, to);

            Assert.That(to.Rotations[(int)AvatarBone.UpperChest], Is.EqualTo(fromTurn));
            Assert.That(from.Rotations[(int)AvatarBone.LeftIndexProximal], Is.EqualTo(toTurn));
        }

        [Test]
        public void AnkleOutOfReach_IsReachedToward()
        {
            LegRest leg = LegRest.Of(Standing(), left: true).Value;
            Vector3 far = leg.Ankle + (Vector3.down * 0.5f);

            LegTurn turn = MotionPlayer.LegTo(leg, leg.Hip, far, Quaternion.identity);

            Vector3 knee = leg.Hip + (turn.Upper * (leg.Knee - leg.Hip));
            Assert.That(Quaternion.Angle(turn.Upper, Quaternion.identity), Is.LessThan(4f), "Nearly straight down toward it.");
            Assert.That(float.IsNaN(knee.x), Is.False);
        }

        [Test]
        public void FaceOfTheMotion_IsShownAsATrackedFace()
        {
            var pose = new HumanPose();
            pose.Face[(int)FaceShape.JawOpen] = 0.7f;
            var face = new FacePose();

            MotionFace.Write(pose, true, 1.0, face);

            Assert.That(face[FaceShape.JawOpen], Is.EqualTo(0.7f));
            Assert.That(face[FaceShape.MouthSmileLeft], Is.EqualTo(0f));
            Assert.That(face.Status, Is.EqualTo(TrackingStatus.Tracked));
        }

        [Test]
        public void MotionWithoutAFace_ShowsEveryMomentNowAndThen_AndBlinks()
        {
            var pose = new HumanPose();
            var face = new FacePose();
            var seen = new HashSet<FaceBeat>();
            int calm = 0;
            int closed = 0;
            int samples = 0;
            for (double t = 0; t < 600.0; t += 1.0 / 30.0)
            {
                (FaceBeat beat, float weight, bool _) = MotionFace.BeatAt(t);
                seen.Add(beat);
                calm += beat == FaceBeat.Calm || weight < 0.05f ? 1 : 0;
                MotionFace.Write(pose, false, t, face);
                closed += face[FaceShape.EyeBlinkLeft] > 0.5f && face[FaceShape.EyeBlinkRight] > 0.5f && face[FaceShape.CheekSquintLeft] < 0.05f ? 1 : 0;
                samples++;
            }

            Assert.That(seen, Is.EquivalentTo(System.Enum.GetValues(typeof(FaceBeat))));
            Assert.That(calm / (float)samples, Is.InRange(0.6f, 0.9f), "Mostly the soft smile, with a moment now and then.");
            Assert.That(closed, Is.GreaterThan(0), "It blinks.");
            Assert.That(closed / (float)samples, Is.LessThan(0.1f), "Open most of the time.");
            Assert.That(MotionFace.Blink(0.0), Is.EqualTo(0f));
        }

        [Test]
        public void MotionWithoutAFace_ChangesALittleEachFrame()
        {
            var pose = new HumanPose();
            var face = new FacePose();
            var last = new float[FacePose.ShapeCount];
            MotionFace.Write(pose, false, 0.0, face);
            System.Array.Copy(face.Shapes, last, last.Length);
            float largest = 0f;
            for (double t = 1.0 / 60.0; t < 300.0; t += 1.0 / 60.0)
            {
                MotionFace.Write(pose, false, t, face);
                for (int i = 0; i < last.Length; i++)
                {
                    // Blinks are quick on purpose.
                    if ((FaceShape)i != FaceShape.EyeBlinkLeft && (FaceShape)i != FaceShape.EyeBlinkRight)
                    {
                        largest = Mathf.Max(largest, Mathf.Abs(face.Shapes[i] - last[i]));
                    }
                }

                System.Array.Copy(face.Shapes, last, last.Length);
            }

            Assert.That(largest, Is.LessThan(0.25f));
        }

        [Test]
        public void Moments_LookAsMeant()
        {
            var face = new FacePose();
            var target = new FaceTarget();

            MotionFace.WriteBeat(FaceBeat.Calm, 0f, true, face);
            ExpressionMapping.Motion.Evaluate(face, false, target);
            Assert.That(target[FacePart.MouthSmile], Is.GreaterThan(0.2f), "A soft smile of the mouth.");
            Assert.That(target[AvatarExpression.Happy], Is.EqualTo(0f), "Not a whole-face smile, which closes many models' eyes.");

            MotionFace.WriteBeat(FaceBeat.Wink, 1f, true, face);
            ExpressionMapping.Motion.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.BlinkLeft], Is.EqualTo(1f).Within(1e-4f));
            Assert.That(target[AvatarExpression.BlinkRight], Is.EqualTo(0f).Within(1e-4f));

            MotionFace.WriteBeat(FaceBeat.Curious, 1f, true, face);
            ExpressionMapping.Motion.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Oh], Is.GreaterThan(0.1f));
            Assert.That(target[AvatarExpression.Surprised], Is.InRange(0.1f, 0.4f), "Curious, not startled.");

            MotionFace.WriteBeat(FaceBeat.Pout, 1f, true, face);
            ExpressionMapping.Motion.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Ou], Is.GreaterThan(0.5f));

            MotionFace.WriteBeat(FaceBeat.Delight, 1f, true, face);
            ExpressionMapping.Motion.Evaluate(face, false, target);
            Assert.That(target[AvatarExpression.Aa], Is.GreaterThan(0.3f));
            Assert.That(target[AvatarExpression.Happy], Is.EqualTo(0f), "The eyes stay open.");
        }

        [Test]
        public void TheMotionsWholeFaceSmile_ComesFromTheCheeksInFull_WhereTrackingStopsShort()
        {
            var face = new FacePose();
            face[FaceShape.MouthSmileLeft] = 1f;
            face[FaceShape.MouthSmileRight] = 1f;
            var mouthOnly = new FaceTarget();
            ExpressionMapping.Motion.Evaluate(face, false, mouthOnly);
            face[FaceShape.CheekSquintLeft] = 1f;
            face[FaceShape.CheekSquintRight] = 1f;
            var motion = new FaceTarget();
            var tracking = new FaceTarget();
            ExpressionMapping.Motion.Evaluate(face, false, motion);
            ExpressionMapping.Default.Evaluate(face, false, tracking);

            // A whole-face smile held part way closes the eyes part way, which looked half-lidded (2026-12-20).
            Assert.That(mouthOnly[AvatarExpression.Happy], Is.EqualTo(0f));
            Assert.That(motion[AvatarExpression.Happy], Is.EqualTo(1f));
            Assert.That(tracking[AvatarExpression.Happy], Is.LessThan(1f));
            Assert.That(AvatarService.MappingFor(AvatarMotion.Auto, ExpressionMapping.Default), Is.SameAs(ExpressionMapping.Motion));
            Assert.That(AvatarService.MappingFor(AvatarMotion.Tracking, ExpressionMapping.Default), Is.SameAs(ExpressionMapping.Default));
        }

        [Test]
        public void Eyes_LookBackTowardTheViewer_AsTheHeadTurns_UntilItTurnsFarAway()
        {
            (float yaw, float pitch) = MotionFace.Gaze(Quaternion.AngleAxis(20f, Vector3.up));
            (float _, float upward) = MotionFace.Gaze(Quaternion.AngleAxis(20f, Vector3.right));
            (float away, float _) = MotionFace.Gaze(Quaternion.AngleAxis(90f, Vector3.up));

            // Turned 20 degrees toward its right, the head's eyes look back 20 degrees to its left.
            Assert.That(yaw, Is.EqualTo(-20f / MotionFace.GazeRangeDegrees).Within(1e-3f));
            Assert.That(pitch, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(upward, Is.EqualTo(20f / MotionFace.GazeRangeDegrees).Within(1e-3f), "A head bowed 20 degrees looks up.");
            Assert.That(away, Is.EqualTo(0f), "Turned far away, the eyes look ahead with the head.");

            var pose = new HumanPose();
            pose.Rotations[(int)AvatarBone.Head] = Quaternion.AngleAxis(20f, Vector3.up);
            var face = new FacePose();
            MotionFace.Write(pose, false, 0.0, face);
            Assert.That(face[FaceShape.EyeLookOutLeft], Is.GreaterThan(0f));
            Assert.That(face[FaceShape.EyeLookInRight], Is.GreaterThan(0f));
            Assert.That(face[FaceShape.EyeLookInLeft], Is.EqualTo(0f));
        }

        private static HumanMotion Motion(HumanPose pose)
        {
            return new HumanMotion(new[] { pose }, s_bones, 1.6f, false);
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
            Put(AvatarBone.Spine, new Vector3(0f, 1.0f, 0f));
            Put(AvatarBone.Head, new Vector3(0f, 1.45f, 0f));
            Put(AvatarBone.LeftUpperLeg, new Vector3(-0.09f, 0.85f, 0f));
            Put(AvatarBone.LeftLowerLeg, new Vector3(-0.09f, 0.47f, 0f));
            Put(AvatarBone.LeftFoot, new Vector3(-0.09f, 0.08f, 0f));
            Put(AvatarBone.RightUpperLeg, new Vector3(0.09f, 0.85f, 0f));
            Put(AvatarBone.RightLowerLeg, new Vector3(0.09f, 0.47f, 0f));
            Put(AvatarBone.RightFoot, new Vector3(0.09f, 0.08f, 0f));
            return new AvatarBodyShape(rest, has, new PartShape(new Vector3(0f, 0.1f, 0f), new Vector3(0.1f, 0.12f, 0.1f)), default, default);
        }

        private sealed class PoseModel : IAvatarModel, IAvatarRig
        {
            public PoseModel(AvatarBodyShape shape)
            {
                BodyShape = shape;
            }

            public Dictionary<AvatarBone, Quaternion> Rotations { get; } = new Dictionary<AvatarBone, Quaternion>();

            // What the controller set this frame, as the rig tells it to a later step.
            public Dictionary<AvatarBone, Quaternion> Held { get; } = new Dictionary<AvatarBone, Quaternion>();

            public Vector3? RootPosition { get; private set; }

            public Transform Root => null;

            public IAvatarRig Rig => this;

            public IAvatarExpressions Expressions => null;

            public IAvatarFaceShapes FaceShapes => null;

            public AvatarBodyShape BodyShape { get; }

            public AvatarModelInfo Info => null;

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
                return Held.TryGetValue(bone, out rotation);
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
