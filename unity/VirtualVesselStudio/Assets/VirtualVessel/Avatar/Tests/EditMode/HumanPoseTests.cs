using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>One motion's pose blending into another's (avatar detailed design 7.12).</summary>
    public sealed class HumanPoseTests
    {
        [Test]
        public void Blend_TurnsAnArmAsAWhole_WhereEachBoneOnItsOwnWouldGoTheOtherWayRound()
        {
            // The upper arm and the forearm each turn 100 degrees further in one pose than in the other, so the hand,
            // in the root's space, is 200 degrees apart: the shorter way round for it alone is the other way. Arms
            // down in the idle and up in a motion flipped the hand over in a frame (2026-12-23).
            var from = new HumanPose();
            var to = new HumanPose();
            Quaternion turn = Quaternion.AngleAxis(100f, Vector3.forward);
            to.Rotations[(int)AvatarBone.LeftUpperArm] = turn;
            to.Rotations[(int)AvatarBone.LeftLowerArm] = turn * turn;
            to.Rotations[(int)AvatarBone.LeftHand] = turn * turn;
            var blended = new HumanPose();
            var alone = new HumanPose();

            HumanPose.Blend(from, to, 0.5f, null, blended);
            HumanPose.Lerp(from, to, 0.5f, alone);

            Assert.That(Quaternion.Angle(blended.Rotations[(int)AvatarBone.LeftUpperArm], Quaternion.AngleAxis(50f, Vector3.forward)), Is.LessThan(0.5f));
            Assert.That(Quaternion.Angle(blended.Rotations[(int)AvatarBone.LeftHand], turn), Is.LessThan(0.5f), "the hand goes round with the arm");
            Assert.That(Quaternion.Angle(alone.Rotations[(int)AvatarBone.LeftHand], turn), Is.GreaterThan(90f), "on its own it went the other way");
        }

        [Test]
        public void Blend_KeepsGoingTheWayItWent_AsTheMotionTurnsOnPastHalfATurn()
        {
            // The motion turns on from 160 to 200 degrees away from the last pose while the blend goes on: halfway, the
            // shorter way round changes sides. A waving hand flipped over in a frame there (2026-12-23).
            var from = new HumanPose();
            var to = new HumanPose();
            var shown = new HumanPose();
            var into = new HumanPose();
            float kept = 0f;
            float alone = 0f;
            for (int frame = 0; frame <= 40; frame++)
            {
                float t = frame / 40f;
                to.Rotations[(int)AvatarBone.Hips] = Quaternion.AngleAxis(160f + (40f * t), Vector3.up);
                HumanPose.Blend(from, to, t, frame > 0 ? shown : null, into);
                var shorter = new HumanPose();
                HumanPose.Blend(from, to, t, null, shorter);
                if (frame > 0)
                {
                    kept = Mathf.Max(kept, Quaternion.Angle(shown.Rotations[(int)AvatarBone.Hips], into.Rotations[(int)AvatarBone.Hips]));
                    alone = Mathf.Max(alone, Quaternion.Angle(shown.Rotations[(int)AvatarBone.Hips], shorter.Rotations[(int)AvatarBone.Hips]));
                }

                shown.CopyFrom(into);
            }

            Assert.That(kept, Is.LessThan(15f), "no more than the motion and the blend move it");
            Assert.That(alone, Is.GreaterThan(90f), "the shorter way alone flipped it");
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.Hips], to.Rotations[(int)AvatarBone.Hips]), Is.LessThan(0.01f), "and it ends on the motion");
        }

        [Test]
        public void Blend_TakesALegsBonesOnlyFromTheMotionThatTurnsThem()
        {
            // The idle reaches for its ankles, so its leg bones are not its pose; the motion turns them.
            var from = new HumanPose { LeftReach = 1f };
            var to = new HumanPose { LeftReach = 0f };
            from.Rotations[(int)AvatarBone.LeftUpperLeg] = Quaternion.AngleAxis(150f, Vector3.right);
            to.Rotations[(int)AvatarBone.LeftUpperLeg] = Quaternion.AngleAxis(-40f, Vector3.right);
            to.Rotations[(int)AvatarBone.LeftLowerLeg] = Quaternion.AngleAxis(30f, Vector3.right);
            var into = new HumanPose();

            HumanPose.Blend(from, to, 0.3f, null, into);

            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.LeftUpperLeg], to.Rotations[(int)AvatarBone.LeftUpperLeg]), Is.LessThan(0.5f));
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.LeftLowerLeg], to.Rotations[(int)AvatarBone.LeftLowerLeg]), Is.LessThan(0.5f));
            Assert.That(into.LeftReach, Is.EqualTo(0.7f).Within(1e-4f), "the reach itself blends");
        }

        [Test]
        public void Blend_EndsAtEitherPose_AndKeepsABoneBothHoldAlike()
        {
            var from = new HumanPose();
            var to = new HumanPose();
            from.Rotations[(int)AvatarBone.Spine] = Quaternion.Euler(10f, 20f, 30f);
            to.Rotations[(int)AvatarBone.Spine] = Quaternion.Euler(-40f, 5f, 60f);
            from.Rotations[(int)AvatarBone.RightLowerArm] = Quaternion.Euler(0f, 90f, 0f);
            to.Rotations[(int)AvatarBone.RightLowerArm] = Quaternion.Euler(0f, -60f, 80f);

            // Only one of the motions moves the hand: both poses hold it where that one does.
            Quaternion hand = Quaternion.Euler(30f, -20f, 140f);
            from.Rotations[(int)AvatarBone.RightHand] = hand;
            to.Rotations[(int)AvatarBone.RightHand] = hand;
            var into = new HumanPose();

            foreach (float t in new[] { 0f, 0.3f, 1f })
            {
                HumanPose.Blend(from, to, t, null, into);
                Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.RightHand], hand), Is.LessThan(0.01f), $"held at {t}");
            }

            HumanPose.Blend(from, to, 0f, null, into);
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.Spine], from.Rotations[(int)AvatarBone.Spine]), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.RightLowerArm], from.Rotations[(int)AvatarBone.RightLowerArm]), Is.LessThan(0.01f));
            HumanPose.Blend(from, to, 1f, null, into);
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.Spine], to.Rotations[(int)AvatarBone.Spine]), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(into.Rotations[(int)AvatarBone.RightLowerArm], to.Rotations[(int)AvatarBone.RightLowerArm]), Is.LessThan(0.01f));
        }
    }
}
