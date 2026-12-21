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
        public void MotionWithoutAFace_SmilesFullyNowAndThen_AndBlinksNowAndThen()
        {
            var pose = new HumanPose();
            var face = new FacePose();
            int closed = 0;
            int smiling = 0;
            int partWay = 0;
            int samples = 0;
            for (double t = 0; t < 70.0; t += 1.0 / 60.0)
            {
                MotionFace.Write(pose, false, t, face);
                float smile = face[FaceShape.MouthSmileLeft];
                Assert.That(face[FaceShape.CheekSquintLeft], Is.EqualTo(smile));
                closed += face[FaceShape.EyeBlinkLeft] > 0.5f ? 1 : 0;
                smiling += smile > 0.99f ? 1 : 0;
                partWay += smile > 0.05f && smile < 0.95f ? 1 : 0;
                samples++;
            }

            Assert.That(closed, Is.GreaterThan(0));
            Assert.That(MotionFace.Blink(0.0), Is.EqualTo(0f));
            Assert.That(closed / (float)samples, Is.LessThan(0.1f), "Open most of the time.");
            Assert.That(smiling / (float)samples, Is.InRange(0.1f, 0.35f), "A short smile now and then.");
            Assert.That(partWay / (float)samples, Is.LessThan(0.1f), "A smile held part way half closes many models' eyes.");
        }

        [Test]
        public void TheMotionsFullSmile_ClosesAWholeFaceSmileFully_WhereTrackingStopsShort()
        {
            var face = new FacePose();
            face[FaceShape.MouthSmileLeft] = 1f;
            face[FaceShape.MouthSmileRight] = 1f;
            face[FaceShape.CheekSquintLeft] = 1f;
            face[FaceShape.CheekSquintRight] = 1f;
            var motion = new FaceTarget();
            var tracking = new FaceTarget();
            ExpressionMapping.Motion.Evaluate(face, false, motion);
            ExpressionMapping.Default.Evaluate(face, false, tracking);

            // A whole-face smile held part way closes the eyes part way, which looked half-lidded (2026-12-20).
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
