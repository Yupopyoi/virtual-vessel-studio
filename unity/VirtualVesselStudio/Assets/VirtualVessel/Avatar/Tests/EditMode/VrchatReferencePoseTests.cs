using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The T pose from a model's reference skeleton (VRChat avatar import detailed design 6.3).</summary>
    public sealed class VrchatReferencePoseTests
    {
        private static SkeletonNode Node(string name, string parent, Quaternion rotation)
        {
            return new SkeletonNode(name, parent, 0f, 0f, 0f, rotation.x, rotation.y, rotation.z, rotation.w);
        }

        [Test]
        public void Rotations_ComposeFromBelowTheModelsRoot()
        {
            // A Blender model: the armature turned -90 about X and scaled, Hips turned back up.
            Quaternion armature = Quaternion.Euler(-90, 0, 0);
            Quaternion hips = Quaternion.Euler(90, 0, 0);
            Quaternion spine = Quaternion.Euler(10, 0, 0);
            var skeleton = new[]
            {
                Node("Avatar(Clone)", string.Empty, Quaternion.Euler(0, 45, 0)),
                Node("Armature", "Avatar(Clone)", armature),
                Node("Hips", "Armature", hips),
                Node("Spine", "Hips", spine),
                Node("Body", "Avatar(Clone)", Quaternion.identity),
            };
            var bones = new Dictionary<AvatarBone, string> { [AvatarBone.Hips] = "Hips", [AvatarBone.Spine] = "Spine", [AvatarBone.Head] = "Head" };

            Dictionary<AvatarBone, Quaternion> result = VrchatReferencePose.Rotations(skeleton, bones);

            Assert.That(Quaternion.Angle(result[AvatarBone.Hips], armature * hips), Is.LessThan(1e-3f), "the root's own rotation is left out");
            Assert.That(Quaternion.Angle(result[AvatarBone.Spine], armature * hips * spine), Is.LessThan(1e-3f));
            Assert.That(result.ContainsKey(AvatarBone.Head), Is.False, "a bone missing from the skeleton is left out");
        }

        [Test]
        public void Rotations_WithoutParentNames_TakeTheTreeFromTheModelFile()
        {
            // Unity-chan's older .meta leaves every parentName empty.
            Quaternion hips = Quaternion.Euler(0, 0, 20);
            Quaternion spine = Quaternion.Euler(10, 0, 0);
            var skeleton = new[]
            {
                Node("unitychan(Clone)", string.Empty, Quaternion.identity),
                Node("Character1_Reference", string.Empty, Quaternion.identity),
                Node("Character1_Hips", string.Empty, hips),
                Node("Character1_Spine", string.Empty, spine),
            };
            var parents = new Dictionary<string, string> { ["Character1_Hips"] = "Character1_Reference", ["Character1_Spine"] = "Character1_Hips" };
            var bones = new Dictionary<AvatarBone, string> { [AvatarBone.Hips] = "Character1_Hips", [AvatarBone.Spine] = "Character1_Spine" };

            Dictionary<AvatarBone, Quaternion> result = VrchatReferencePose.Rotations(skeleton, bones, name => parents.TryGetValue(name, out string parent) ? parent : null);

            Assert.That(Quaternion.Angle(result[AvatarBone.Spine], hips * spine), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(VrchatReferencePose.Rotations(skeleton, bones)[AvatarBone.Spine], spine), Is.LessThan(1e-3f), "without the file's tree, every node hangs from the root");
        }

        [Test]
        public void Rotations_WithoutASkeletonAreEmpty()
        {
            Assert.That(VrchatReferencePose.Rotations(new SkeletonNode[0], new Dictionary<AvatarBone, string> { [AvatarBone.Hips] = "Hips" }), Is.Empty);
        }
    }
}
