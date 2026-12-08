using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The normalized skeleton on a model's own bones (VRChat avatar import detailed design 6.3).</summary>
    public sealed class HumanoidRigTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject o in _objects)
            {
                Object.DestroyImmediate(o);
            }

            _objects.Clear();
        }

        private Transform Make(string name, Transform parent, Vector3 position, Quaternion rotation)
        {
            var o = new GameObject(name);
            _objects.Add(o);
            o.transform.SetParent(parent, false);
            o.transform.localPosition = position;
            o.transform.localRotation = rotation;
            return o.transform;
        }

        [Test]
        public void RootSpaceRotations_ComposesParentsFirst()
        {
            Quaternion a = Quaternion.Euler(0, 90, 0);
            Quaternion b = Quaternion.Euler(30, 0, 0);

            Quaternion[] result = HumanoidRig.RootSpaceRotations(new[] { -1, 0, 1 }, new[] { a, b, Quaternion.identity });

            Assert.That(Quaternion.Angle(result[1], a * b), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(result[2], a * b), Is.LessThan(1e-3f));
        }

        [Test]
        public void Rotations_AreRelativeToTheReferencePoseWhateverTheBoneAxes()
        {
            // Bones whose own axes are turned, as in many FBX models: Hips turned -90 about X, the upper arm
            // turned 90 about Z; the reference pose is the T pose these bones are in now.
            Transform root = Make("root", null, Vector3.zero, Quaternion.Euler(0, 180, 0));
            Transform hips = Make("Hips", root, new Vector3(0, 1, 0), Quaternion.Euler(-90, 0, 0));
            Transform arm = Make("LeftUpperArm", hips, new Vector3(-0.2f, 0, 0.4f), Quaternion.Euler(0, 0, 90));
            var bones = new Dictionary<AvatarBone, Transform> { [AvatarBone.Hips] = hips, [AvatarBone.LeftUpperArm] = arm };
            var rig = new HumanoidRig(root, bones, null);
            Quaternion armReference = Quaternion.Inverse(root.rotation) * arm.rotation;

            // Lowering the arm 60 degrees about the root's forward axis, with the hips unchanged.
            Quaternion lower = Quaternion.AngleAxis(60, Vector3.forward);
            rig.SetRotation(AvatarBone.Hips, Quaternion.identity);
            rig.SetRotation(AvatarBone.LeftUpperArm, lower);
            rig.Apply();

            Assert.That(Quaternion.Angle(arm.rotation, root.rotation * lower * armReference), Is.LessThan(1e-3f));

            rig.ResetPose();

            Assert.That(Quaternion.Angle(Quaternion.Inverse(root.rotation) * arm.rotation, armReference), Is.LessThan(1e-3f), "back in the T pose");
        }

        [Test]
        public void ResetPose_UsesTheGivenReferenceRotations()
        {
            // A model in its bind pose (arms down, an A pose) whose .meta stores the T pose.
            Transform root = Make("root", null, Vector3.zero, Quaternion.identity);
            Transform hips = Make("Hips", root, new Vector3(0, 1, 0), Quaternion.identity);
            Transform arm = Make("LeftUpperArm", hips, new Vector3(-0.2f, 0.4f, 0), Quaternion.Euler(0, 0, 45));
            var reference = new Dictionary<AvatarBone, Quaternion> { [AvatarBone.LeftUpperArm] = Quaternion.identity };
            var rig = new HumanoidRig(root, new Dictionary<AvatarBone, Transform> { [AvatarBone.Hips] = hips, [AvatarBone.LeftUpperArm] = arm }, reference);

            rig.ResetPose();

            Assert.That(Quaternion.Angle(arm.rotation, Quaternion.identity), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(hips.rotation, Quaternion.identity), Is.LessThan(1e-3f));
        }

        [Test]
        public void SetRootPosition_MovesTheHipsInTheRootsSpace()
        {
            Transform root = Make("root", null, new Vector3(5, 0, 0), Quaternion.identity);
            Transform hips = Make("Hips", root, new Vector3(0, 1, 0), Quaternion.identity);
            var rig = new HumanoidRig(root, new Dictionary<AvatarBone, Transform> { [AvatarBone.Hips] = hips }, null);

            rig.SetRootPosition(new Vector3(0, 0.9f, 0.1f));
            rig.Apply();

            Assert.That(Vector3.Distance(hips.position, new Vector3(5, 0.9f, 0.1f)), Is.LessThan(1e-5f));
        }

        [Test]
        public void BoneLength_IsTheDistanceToTheChildBone()
        {
            Transform root = Make("root", null, Vector3.zero, Quaternion.identity);
            Transform upper = Make("upper", root, new Vector3(-0.2f, 1.4f, 0), Quaternion.identity);
            Transform lower = Make("lower", upper, new Vector3(-0.25f, 0, 0), Quaternion.identity);
            var rig = new HumanoidRig(root, new Dictionary<AvatarBone, Transform> { [AvatarBone.LeftUpperArm] = upper, [AvatarBone.LeftLowerArm] = lower }, null);

            Assert.That(rig.BoneLength(AvatarBone.LeftUpperArm), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(rig.Has(AvatarBone.Head), Is.False);
        }
    }
}
