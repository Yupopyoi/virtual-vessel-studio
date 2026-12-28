using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Unity rotation constraints applied by the application (VRChat avatar import detailed design 6.14).</summary>
    public sealed class VrchatConstraintsTests
    {
        [Test]
        public void Rotate_FollowsTheSource_InTheParentsSpace_WithTheOffset()
        {
            var setup = new RotationConstraintSetup { RotationOffset = new Vector3(0f, 10f, 0f) };
            Quaternion parent = Quaternion.Euler(0f, 90f, 0f);
            Quaternion source = Quaternion.Euler(0f, 120f, 0f);

            Quaternion local = VrchatConstraints.Rotate(parent, new[] { source }, new[] { 1f }, setup);

            Assert.That(Quaternion.Angle(local, Quaternion.Euler(0f, 40f, 0f)), Is.LessThan(0.01f));
        }

        [Test]
        public void Rotate_OnlyTheAffectedAxis_ByHalfTheWeight_AsAvatarCsTwistBones()
        {
            // Avatar C's two constraints: Y only, weight 0.5, rest at zero.
            var setup = new RotationConstraintSetup { AffectX = false, AffectY = true, AffectZ = false, Weight = 0.5f };
            Quaternion source = Quaternion.Euler(30f, 60f, 0f);

            Quaternion local = VrchatConstraints.Rotate(Quaternion.identity, new[] { source }, new[] { 1f }, setup);

            Assert.That(Quaternion.Angle(local, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(0.01f), "the twist about Y, halved; X back at rest");
        }

        [Test]
        public void Blend_WeighsTheSources_AndSkipsZeroWeights()
        {
            Quaternion a = Quaternion.Euler(0f, 0f, 0f);
            Quaternion b = Quaternion.Euler(0f, 90f, 0f);

            Assert.That(Quaternion.Angle(VrchatConstraints.Blend(new[] { a, b }, new[] { 1f, 1f }), Quaternion.Euler(0f, 45f, 0f)), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(VrchatConstraints.Blend(new[] { a, b }, new[] { 0f, 2f }), b), Is.LessThan(0.01f));
            Assert.That(VrchatConstraints.Blend(new Quaternion[0], new float[0]), Is.EqualTo(Quaternion.identity));
        }
    }
}
