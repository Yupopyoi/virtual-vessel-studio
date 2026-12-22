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
        public void OnlyRigidBodiesPhysicsMoves_Sway()
        {
            Assert.That(MmdSpringBones.Sways(new PMXRigidBody { mode = PMXRigidBody.Mode.Kinetic }), Is.False, "follows its bone");
            Assert.That(MmdSpringBones.Sways(new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic }), Is.True);
            Assert.That(MmdSpringBones.Sways(new PMXRigidBody { mode = PMXRigidBody.Mode.DynamicBoneAligned }), Is.True);
        }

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
        public void ColliderBodies_AreTheBodyAndOtherGroupsSwayingParts_AsTheMasksAllow()
        {
            // As on 角巻わため's model: the cape (group 10) collides with the body and the skirt (group 9), the skirt
            // not with itself; the cape's weights collide with nothing. The cape passed through the skirt and long
            // hair through the cape while swaying parts did not collide (the user's remark, 2026-12-22).
            const int All = 0xFFFF;
            float3 near = new float3(0f, 0.1f, 0f);
            float3 far = new float3(1f, 0.1f, 0f);
            const PMXRigidBody.Shape Ball = PMXRigidBody.Shape.Sphere;
            float3 size = new float3(0.05f, 0f, 0f);
            var bodies = new[]
            {
                new PMXRigidBody { mode = PMXRigidBody.Mode.Kinetic, groupIndex = 0, collisionGroupMask = unchecked((short)All), relatedBoneIndex = 0 },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, groupIndex = 9, collisionGroupMask = unchecked((short)(All & ~(1 << 9))), relatedBoneIndex = 1, shape = Ball, size = size, position = near },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, groupIndex = 10, collisionGroupMask = unchecked((short)(All & ~(1 << 10))), relatedBoneIndex = 2, shape = Ball, size = size },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, groupIndex = 10, collisionGroupMask = unchecked((short)(All & ~(1 << 10))), relatedBoneIndex = 3, shape = Ball, size = size, position = far },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, groupIndex = 10, collisionGroupMask = 0, relatedBoneIndex = 4, shape = Ball, size = size },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, groupIndex = 9, collisionGroupMask = unchecked((short)(All & ~(1 << 9))), relatedBoneIndex = 5, shape = Ball, size = size, position = far + near },
            };

            Assert.That(MmdSpringBones.ColliderBodies(bodies, new[] { 2 }), Is.EqualTo(new[] { 0, 1 }), "the body and the skirt near it, not the cape itself, its weight or the skirt far away");
            Assert.That(MmdSpringBones.ColliderBodies(bodies, new[] { 2, 3 }), Is.EqualTo(new[] { 0, 1, 5 }), "the skirt near any of the chain's bodies");
            Assert.That(MmdSpringBones.ColliderBodies(bodies, new[] { 1 }), Is.EqualTo(new[] { 0, 2 }), "the body and the cape near it, not the skirt itself");
            Assert.That(MmdSpringBones.ColliderBodies(bodies, new[] { 4 }), Is.Empty, "a weight collides with nothing");
            Assert.That(MmdSpringBones.ColliderBodies(bodies, new[] { 4, 2 }), Is.EqualTo(new[] { 0, 1 }), "what the chain's later bodies collide with, as a coat hem whose first body collides with nothing and the rest with the legs (the legs went through it)");
            Assert.That(MmdSpringBones.ColliderBodies(bodies, System.Array.Empty<int>()), Is.Empty);
        }

        [Test]
        public void TiedBones_AreSwayingBonesAJointHoldsSideBySide()
        {
            // As Usada Pekora's coat: hem panels hang from the waist and joints tie neighbouring panels; the legs
            // slipped between them while the ties were left out.
            var bodies = new[]
            {
                new PMXRigidBody { mode = PMXRigidBody.Mode.Kinetic, relatedBoneIndex = 0 },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, relatedBoneIndex = 1 },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, relatedBoneIndex = 2 },
                new PMXRigidBody { mode = PMXRigidBody.Mode.Dynamic, relatedBoneIndex = 3 },
            };
            int[] bodyOfBone = { -1, 1, 2, 3 };
            int[] parents = { -1, 0, 0, 1 };
            var joints = new[]
            {
                new PMXJoint { rigidBodyAIndex = 1, rigidBodyBIndex = 2 },
                new PMXJoint { rigidBodyAIndex = 0, rigidBodyBIndex = 1 },
                new PMXJoint { rigidBodyAIndex = 1, rigidBodyBIndex = 3 },
                new PMXJoint { rigidBodyAIndex = 2, rigidBodyBIndex = 9 },
            };

            List<(int A, int B)> tied = MmdSpringBones.TiedBones(joints, bodies, bodyOfBone, parents);

            Assert.That(tied, Is.EqualTo(new List<(int, int)> { (1, 2) }), "neighbouring panels; not the waist that holds a panel, a panel and the one hanging from it, or a missing body");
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
        public void ToJoint_NarrowTurns_HoldHarderThanStrongSprings_AndDampingDrags()
        {
            // Usada Pekora's ears turn 5° on springs of 60; her braids 120° on springs of 500 at the head.
            var body = new PMXRigidBody { shape = PMXRigidBody.Shape.Capsule, size = new float3(0.04f, 0.08f, 0f), angularDamping = 0.999f };
            float five = math.radians(5f);
            float wide = math.radians(120f);
            var ear = new PMXJoint { springRotation = new float3(60f), rotationLimitMin = new float3(-five, 0f, -five), rotationLimitMax = new float3(five, 0f, five) };
            var braid = new PMXJoint { springRotation = new float3(500f), rotationLimitMin = new float3(-wide, 0f, -wide), rotationLimitMax = new float3(wide, 0f, wide) };

            BlittableJointMutable held = MmdSpringBones.ToJoint(body, ear);
            BlittableJointMutable free = MmdSpringBones.ToJoint(body, braid);
            BlittableJointMutable none = MmdSpringBones.ToJoint(body, null);

            Assert.That(held.stiffnessForce, Is.EqualTo(1.27f).Within(0.01f));
            Assert.That(free.stiffnessForce, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(none.stiffnessForce, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(held.dragForce, Is.EqualTo(0.6f).Within(1e-3f));
            Assert.That(held.radius, Is.EqualTo(0.04f));
            Assert.That(held.gravityDir.y, Is.EqualTo(-1f));
        }
    }
}
