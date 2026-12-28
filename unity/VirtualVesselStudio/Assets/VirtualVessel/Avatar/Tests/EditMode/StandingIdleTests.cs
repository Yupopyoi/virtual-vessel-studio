using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class StandingIdleTests
    {
        private const float Frame = 1f / 60f;

        [Test]
        public void TheIdle_MovesSmoothly_AndIdlesThatFollowOneAnotherJoinWithoutASeam()
        {
            var a = new HumanPose();
            var b = new HumanPose();
            for (double t = 0.0; t < 60.0; t += Frame)
            {
                StandingIdle.Sample(t, a);
                StandingIdle.Sample(t + Frame, b);
                foreach (AvatarBone bone in StandingIdle.Bones)
                {
                    Assert.That(Quaternion.Angle(a.Rotations[(int)bone], b.Rotations[(int)bone]), Is.LessThan(1.5f), $"{bone} at {t:0.00} s");
                }

                Assert.That((a.Hips - b.Hips).magnitude, Is.LessThan(0.002f));
            }

            HumanMotion first = StandingIdle.Motion(10.0, 8f);
            HumanMotion second = StandingIdle.Motion(18.0, 8f);
            first.Sample(first.Seconds, a);
            second.Sample(0f, b);
            Assert.That(Quaternion.Angle(a.Rotations[(int)AvatarBone.Head], b.Rotations[(int)AvatarBone.Head]), Is.LessThan(0.01f));
            Assert.That(second.HasFace, Is.False, "The face blinks and smiles as for any motion without one.");
        }

        [Test]
        public void TheWeight_MovesFromFootToFoot_WhileTheFeetStayAndTheArmsHang()
        {
            var pose = new HumanPose();
            bool onLeft = false;
            bool onRight = false;
            for (double t = 0.0; t < 60.0; t += 0.25)
            {
                StandingIdle.Sample(t, pose);
                onLeft |= pose.Hips.x < -0.02f;
                onRight |= pose.Hips.x > 0.02f;
                Assert.That(pose.LeftAnkle, Is.EqualTo(Vector3.zero));
                Assert.That(pose.RightAnkle, Is.EqualTo(Vector3.zero));
                Assert.That(pose.LeftReach == 1f && pose.RightReach == 1f, Is.True);

                // The left arm points to -X in the T pose; hanging, it points mostly down and a little forward.
                Vector3 left = pose.Rotations[(int)AvatarBone.LeftUpperArm] * Vector3.left;
                Vector3 right = pose.Rotations[(int)AvatarBone.RightUpperArm] * Vector3.right;
                Assert.That(left.y, Is.LessThan(-0.9f));
                Assert.That(right.y, Is.LessThan(-0.9f));
                Assert.That(left.z, Is.GreaterThan(0f), "In front of the body, not behind it.");
            }

            Assert.That(onLeft && onRight, Is.True);
        }

        [Test]
        public void TheHead_LooksAboutNowAndThen_ButFacesTheFrontMuchOfTheTime()
        {
            int front = 0;
            int away = 0;
            int samples = 0;
            for (double t = 0.0; t < 300.0; t += 0.5)
            {
                Vector3 look = StandingIdle.Look(t);
                samples++;
                front += look.magnitude < 0.5f ? 1 : 0;
                away += Mathf.Abs(look.x) > StandingIdle.LookYawDegrees * 0.4f ? 1 : 0;
                Assert.That(Mathf.Abs(look.x), Is.LessThanOrEqualTo(StandingIdle.LookYawDegrees));
            }

            Assert.That(front / (float)samples, Is.InRange(0.15f, 0.6f));
            Assert.That(away, Is.GreaterThan(0));
        }

        [Test]
        public void AnIdleBetweenMotions_LastsFromTheShortestToTheLongest()
        {
            Assert.That(AutoMotion.IdleSeconds(0.0), Is.EqualTo(AutoMotion.IdleShortest));
            Assert.That(AutoMotion.IdleSeconds(0.999), Is.LessThanOrEqualTo(AutoMotion.IdleLongest));
            Assert.That(AutoMotion.IdleSeconds(double.NaN), Is.InRange(AutoMotion.IdleShortest, AutoMotion.IdleLongest));
        }
    }
}
