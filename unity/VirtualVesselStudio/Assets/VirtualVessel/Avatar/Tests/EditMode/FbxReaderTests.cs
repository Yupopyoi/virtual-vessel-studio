using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The pure parts of reading an FBX file (VRChat avatar import detailed design 6.5).</summary>
    public sealed class FbxReaderTests
    {
        [Test]
        public void UniqueSiblingNames_NumbersRepeatsAmongSiblingsOnly()
        {
            string[] names = { "Head", "Hair", "Tip", "Hair", "Hair", "Arm", "Tip" };
            int[] parents = { -1, 0, 1, 0, 0, -1, 5 };

            string[] result = FbxReader.UniqueSiblingNames(names, parents);

            Assert.That(result, Is.EqualTo(new[] { "Head", "Hair", "Tip", "Hair 1", "Hair 2", "Arm", "Tip" }));
        }

        [Test]
        public void UniqueSiblingNames_SkipsANumberedNameThatIsAlreadyASibling()
        {
            string[] names = { "Hair 1", "Hair", "Hair" };
            int[] parents = { -1, -1, -1 };

            Assert.That(FbxReader.UniqueSiblingNames(names, parents), Is.EqualTo(new[] { "Hair 1", "Hair", "Hair 2" }));
        }

        [Test]
        public void ToMatrices_ReadsColumnMajorValues()
        {
            float[] values = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 2, 3, 4, 1 };

            Matrix4x4 m = FbxReader.ToMatrices(values)[0];

            Assert.That(m.MultiplyPoint3x4(Vector3.zero), Is.EqualTo(new Vector3(2, 3, 4)));
        }

        [Test]
        public void ToBoneWeights_KeepsTheOrderOfTheFourBones()
        {
            BoneWeight w = FbxReader.ToBoneWeights(new[] { 3, 1, 0, 0 }, new[] { 0.7f, 0.3f, 0f, 0f })[0];

            Assert.That((w.boneIndex0, w.weight0, w.boneIndex1, w.weight1), Is.EqualTo((3, 0.7f, 1, 0.3f)));
        }

        [TestCase(2, FbxReadProblem.FileNotFound)]
        [TestCase(3, FbxReadProblem.Unreadable)]
        [TestCase(4, FbxReadProblem.TooLarge)]
        [TestCase(5, FbxReadProblem.Failed)]
        [TestCase(1, FbxReadProblem.Failed)]
        public void ProblemOf_MapsThePluginStatus(int status, FbxReadProblem problem)
        {
            Assert.That(FbxReader.ProblemOf(status), Is.EqualTo(problem));
        }
    }
}
