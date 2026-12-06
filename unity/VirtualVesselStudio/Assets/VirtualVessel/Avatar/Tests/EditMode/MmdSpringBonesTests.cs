using System.Collections.Generic;
using NUnit.Framework;
using UMT;
using UniGLTF.SpringBoneJobs.Blittables;
using Unity.Mathematics;
using VirtualVessel.Avatar.Mmd;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>An MMD model's swaying parts as SpringBones (MMD model import detailed design chapter 7).</summary>
    public sealed class MmdSpringBonesTests
    {
        [Test]
        public void Chains_FollowTheFirstSwayingChild_AndBranchesStartTheirOwn()
        {
            // 0 head; 1-3 a braid from the head; 4 a second strand from 2; 5 an ornament the braid carries.
            int[] parents = { -1, 0, 1, 2, 2, 3 };
            bool[] swaying = { false, true, true, true, true, false };

            List<List<int>> chains = MmdSpringBones.Chains(parents, swaying);

            Assert.That(chains.Count, Is.EqualTo(2));
            Assert.That(chains[0], Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(chains[1], Is.EqualTo(new[] { 4 }));
        }

        [Test]
        public void Collide_NeedsEachMaskToHoldTheOthersGroup()
        {
            var braid = new PMXRigidBody { groupIndex = 9, collisionGroupMask = unchecked((short)0x80FF) };
            var head = new PMXRigidBody { groupIndex = 0, collisionGroupMask = unchecked((short)0xFFFF) };
            var coat = new PMXRigidBody { groupIndex = 8, collisionGroupMask = unchecked((short)0xFFFF) };
            var shy = new PMXRigidBody { groupIndex = 1, collisionGroupMask = 0 };

            Assert.That(MmdSpringBones.Collide(braid, head), Is.True);
            Assert.That(MmdSpringBones.Collide(braid, coat), Is.False, "the braid's mask leaves out group 8");
            Assert.That(MmdSpringBones.Collide(braid, shy), Is.False, "the other's mask leaves out group 9");
        }

        [Test]
        public void ToCollider_KeepsTheRigidBodysShape()
        {
            BlittableCollider sphere = MmdSpringBones.ToCollider(new PMXRigidBody { shape = PMXRigidBody.Shape.Sphere, size = new float3(0.1f, 0f, 0f) });
            Assert.That(sphere.colliderType, Is.EqualTo(BlittableColliderType.Sphere));
            Assert.That(sphere.radius, Is.EqualTo(0.1f));

            BlittableCollider capsule = MmdSpringBones.ToCollider(new PMXRigidBody { shape = PMXRigidBody.Shape.Capsule, size = new float3(0.05f, 0.4f, 0f) });
            Assert.That(capsule.colliderType, Is.EqualTo(BlittableColliderType.Capsule));
            Assert.That(capsule.radius, Is.EqualTo(0.05f));
            Assert.That(capsule.tailOrNormal.y - capsule.offset.y, Is.EqualTo(0.4f).Within(1e-6f), "the cylinder's height; the ends are added by the radius");

            BlittableCollider box = MmdSpringBones.ToCollider(new PMXRigidBody { shape = PMXRigidBody.Shape.Box, size = new float3(0.05f, 0.3f, 0.1f) });
            Assert.That(box.radius, Is.EqualTo(0.1f).Within(1e-6f), "the middle half extent");
            Assert.That(box.tailOrNormal.y, Is.EqualTo(0.2f).Within(1e-6f), "along the longest side, the ends within the box");
        }

        [Test]
        public void ToJoint_StifferSprings_HoldHarder_AndDampingDrags()
        {
            var body = new PMXRigidBody { shape = PMXRigidBody.Shape.Capsule, size = new float3(0.04f, 0.08f, 0f), angularDamping = 0.999f };
            var root = new PMXJoint { springRotation = new float3(500f, 500f, 500f) };
            var tip = new PMXJoint { springRotation = new float3(30f, 30f, 30f) };

            BlittableJointMutable held = MmdSpringBones.ToJoint(body, root);
            BlittableJointMutable loose = MmdSpringBones.ToJoint(body, tip);
            BlittableJointMutable free = MmdSpringBones.ToJoint(body, null);

            Assert.That(held.stiffnessForce, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(loose.stiffnessForce, Is.InRange(0.5f, held.stiffnessForce));
            Assert.That(free.stiffnessForce, Is.EqualTo(0.5f));
            Assert.That(held.dragForce, Is.EqualTo(0.6f).Within(1e-3f));
            Assert.That(held.radius, Is.EqualTo(0.04f));
            Assert.That(held.gravityDir.y, Is.EqualTo(-1f));
        }
    }
}
