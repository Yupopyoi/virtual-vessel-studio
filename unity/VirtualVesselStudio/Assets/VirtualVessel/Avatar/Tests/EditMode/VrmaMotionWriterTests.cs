using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Vrm;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Motions converted on import, kept as VRM animations and read back (avatar detailed design 7.12).</summary>
    public sealed class VrmaMotionWriterTests
    {
        private const float Tolerance = 0.05f;

        private static readonly AvatarBone[] s_bones =
        {
            AvatarBone.Hips, AvatarBone.Spine, AvatarBone.Chest, AvatarBone.LeftUpperArm, AvatarBone.LeftLowerArm,
            AvatarBone.LeftUpperLeg, AvatarBone.LeftThumbProximal,
        };

        private static readonly Vector3[] s_rest =
        {
            new Vector3(0f, 0.9f, 0f), new Vector3(0f, 1.0f, 0f), new Vector3(0f, 1.15f, 0f), new Vector3(0.15f, 1.35f, 0f),
            new Vector3(0.4f, 1.35f, 0f), new Vector3(0.08f, 0.85f, 0f), new Vector3(0.6f, 1.33f, 0.02f),
        };

        // Two frames: at rest, then the spine leaning forward, the left arm lowered, the forearm bent, and the
        // hips moved forward and down.
        private static MotionTracks Tracks()
        {
            Quaternion lean = Quaternion.AngleAxis(20f, Vector3.right);
            Quaternion lowered = lean * Quaternion.AngleAxis(-70f, Vector3.forward);
            Quaternion bent = lowered * Quaternion.AngleAxis(40f, Vector3.up);
            Quaternion[] rest = Enumerable.Repeat(Quaternion.identity, s_bones.Length).ToArray();
            Quaternion[] moved = { Quaternion.identity, lean, lean, lowered, bent, Quaternion.AngleAxis(-30f, Vector3.right), bent };
            return new MotionTracks(s_bones, s_rest, new[] { rest, moved }, new[] { s_rest[0], s_rest[0] + new Vector3(0f, -0.05f, 0.2f) });
        }

        [Test]
        public void AWrittenMotion_ReadsBackWithItsRotations()
        {
            HumanMotion motion = VrmaMotionReader.Read(new VrmaMotionWriter().Write(Tracks()));
            var pose = new HumanPose();
            motion.Sample(1f / HumanMotion.FramesPerSecond, pose);
            MotionTracks tracks = Tracks();

            for (int b = 0; b < s_bones.Length; b++)
            {
                float angle = Quaternion.Angle(pose.Rotations[(int)s_bones[b]], tracks.Rotations[1][b]);
                Assert.That(angle, Is.LessThan(Tolerance), $"{s_bones[b]} turns as written ({angle} degrees off).");
            }

            Assert.That(motion.Bones, Is.SupersetOf(s_bones));
        }

        [Test]
        public void AWrittenMotion_KeepsTheHipsMovementAndHeight()
        {
            HumanMotion motion = VrmaMotionReader.Read(new VrmaMotionWriter().Write(Tracks()));
            var start = new HumanPose();
            var end = new HumanPose();
            motion.Sample(0f, start);
            motion.Sample(1f / HumanMotion.FramesPerSecond, end);

            Assert.That(motion.HipsHeight, Is.EqualTo(0.9f).Within(1e-4f));
            Assert.That(Vector3.Distance(start.Hips, Vector3.zero), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(end.Hips, new Vector3(0f, -0.05f, 0.2f)), Is.LessThan(1e-4f), $"The hips moved {end.Hips}.");
        }

        [Test]
        public void ABoneLeftOut_HangsFromItsNearestAncestorInTheFile()
        {
            int[] parents = VrmaMotionWriter.Parents(Tracks());

            Assert.That(parents[System.Array.IndexOf(s_bones, AvatarBone.LeftUpperArm)], Is.EqualTo(System.Array.IndexOf(s_bones, AvatarBone.Chest)), "no shoulder or upper chest");
            Assert.That(parents[System.Array.IndexOf(s_bones, AvatarBone.LeftThumbProximal)], Is.EqualTo(System.Array.IndexOf(s_bones, AvatarBone.LeftLowerArm)), "no hand");
            Assert.That(parents[0], Is.EqualTo(-1));
        }

        [TestCase(AvatarBone.LeftUpperArm, "leftUpperArm")]
        [TestCase(AvatarBone.RightThumbProximal, "rightThumbMetacarpal")]
        [TestCase(AvatarBone.RightThumbIntermediate, "rightThumbProximal")]
        [TestCase(AvatarBone.LeftThumbDistal, "leftThumbDistal")]
        [TestCase(AvatarBone.UpperChest, "upperChest")]
        public void VrmName_IsVrmsHumanBoneName(AvatarBone bone, string name)
        {
            Assert.That(VrmaMotionWriter.VrmName(bone), Is.EqualTo(name));
        }
    }
}
