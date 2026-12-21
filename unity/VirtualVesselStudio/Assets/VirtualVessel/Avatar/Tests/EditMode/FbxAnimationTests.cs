using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Reading FBX animation takes with the model plugin (avatar detailed design 7.12), on the generated test
    /// files (tests/samples/fbx): UpperArm.L turns from -30 to 60 degrees and Hips rises from 100 to 110 cm over
    /// a one-second take at 30 frames a second.
    /// </summary>
    public sealed class FbxAnimationTests
    {
        private static byte[] Sample(string name)
        {
            return File.ReadAllBytes(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", name)));
        }

        private static (Quaternion[] Rotations, Vector3[] Positions) SampleAt(FbxAnimation animation, double seconds)
        {
            var rotations = new Quaternion[animation.Nodes.Count];
            var positions = new Vector3[animation.Nodes.Count];
            animation.Sample(0, seconds, rotations, positions);
            return (rotations, positions);
        }

        private static int Index(FbxAnimation animation, string name)
        {
            return animation.Nodes.Select((n, i) => (n, i)).First(p => p.n.Name == name).i;
        }

        [Test]
        public void Read_ListsTheNodesTheFrameRateAndTheTake()
        {
            using FbxAnimation animation = FbxAnimation.Read(Sample("test-rig-yup-cm.fbx"), FbxReadOptions.Default);
            FbxScene scene = FbxReader.Read(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx")), FbxReadOptions.Default);

            Assert.That(animation.Nodes.Select(n => n.Name), Is.EqualTo(scene.Nodes.Select(n => n.Name)), "the nodes and their Unity names are the model's");
            Assert.That(animation.FrameRate, Is.EqualTo(30.0).Within(1e-9));
            Assert.That(animation.Takes.Count, Is.EqualTo(1));
            Assert.That(animation.Takes[0].Name, Is.EqualTo("Take 001"));
            Assert.That(animation.Takes[0].End - animation.Takes[0].Begin, Is.EqualTo(1.0).Within(1e-6));
        }

        [Test]
        public void Sample_StartsAtRestAndMovesAlongTheTake()
        {
            using FbxAnimation animation = FbxAnimation.Read(Sample("test-rig-yup-cm.fbx"), FbxReadOptions.Default);
            int hips = Index(animation, "Hips");
            int arm = Index(animation, "UpperArm.L");

            (Quaternion[] start, Vector3[] startPositions) = SampleAt(animation, 0.0);
            (Quaternion[] middle, Vector3[] middlePositions) = SampleAt(animation, 0.5);

            Assert.That(Quaternion.Angle(start[arm], animation.Nodes[arm].Rotation), Is.LessThan(0.1f), "the take starts at rest");
            Assert.That(Quaternion.Angle(middle[arm], start[arm]), Is.EqualTo(45f).Within(0.1f), "halfway, the arm has turned 45 degrees");
            Assert.That(startPositions[hips].y, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(middlePositions[hips].y, Is.EqualTo(1.05f).Within(1e-4f), "halfway, the hips have risen 5 cm");
        }

        [Test]
        public void Read_BytesThatAreNotFbx_AreUnreadable()
        {
            var exception = Assert.Throws<FbxReadException>(() => FbxAnimation.Read(System.Text.Encoding.ASCII.GetBytes("This is not an FBX file."), FbxReadOptions.Default));

            Assert.That(exception.Problem, Is.EqualTo(FbxReadProblem.Unreadable));
        }

        [Test]
        public void Sample_AfterDispose_Throws()
        {
            FbxAnimation animation = FbxAnimation.Read(Sample("test-rig-yup-cm.fbx"), FbxReadOptions.Default);
            animation.Dispose();

            Assert.Throws<System.ObjectDisposedException>(() => SampleAt(animation, 0.0));
        }
    }
}
