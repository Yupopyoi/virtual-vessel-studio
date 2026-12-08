using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using Unity.Mathematics;
using UnityEngine;
using VirtualVessel.Avatar.Vrchat;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>PhysBones as SpringBones (VRChat avatar import detailed design 6.6): values, colliders, and chains.</summary>
    public sealed class VrchatSpringBonesTests
    {
        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _objects)
            {
                Object.DestroyImmediate(o);
            }

            _objects.Clear();
        }

        [Test]
        public void ToJoint_PullAndAdvancedStiffnessHold_SpringLetsMove_ImmobileDamps()
        {
            var simple = new PhysBoneSetup { Pull = 0.2f, Spring = 0.2f, Stiffness = 0.5f, Radius = 0.02f };
            BlittableJointMutable joint = VrchatSpringBones.ToJoint(simple, 2f);

            Assert.That(joint.stiffnessForce, Is.EqualTo(0.8f).Within(1e-5f), "stiffness counts only in the advanced integration");
            Assert.That(joint.dragForce, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(joint.gravityPower, Is.EqualTo(0f));
            Assert.That(joint.radius, Is.EqualTo(0.04f).Within(1e-6f), "in the world's scale");

            var advanced = new PhysBoneSetup { Integration = 1, Pull = 0.2f, Spring = 0.2f, Stiffness = 0.5f, Immobile = 1f, Gravity = 1f };
            BlittableJointMutable held = VrchatSpringBones.ToJoint(advanced, 1f);

            Assert.That(held.stiffnessForce, Is.EqualTo(1.8f).Within(1e-5f));
            Assert.That(held.dragForce, Is.EqualTo(0.875f).Within(1e-5f), "half way from 0.8 to 0.95");
            Assert.That(held.gravityPower, Is.EqualTo(3.6f).Within(1e-5f), "full gravity outweighs the stiffness");
            Assert.That(held.gravityDir.y, Is.EqualTo(-1f));
        }

        [TestCase(0, AnglelimitTypes.None)]
        [TestCase(1, AnglelimitTypes.Cone)]
        [TestCase(2, AnglelimitTypes.Hinge)]
        [TestCase(3, AnglelimitTypes.Spherical)]
        public void Limit_MapsEachTypeInRadians(int limitType, AnglelimitTypes expected)
        {
            (AnglelimitTypes type, float limit1, float limit2) = VrchatSpringBones.Limit(limitType, 45f, 30f);

            Assert.That(type, Is.EqualTo(expected));
            if (expected != AnglelimitTypes.None)
            {
                Assert.That(limit1, Is.EqualTo(math.PI / 4f).Within(1e-5f));
                Assert.That(limit2, Is.EqualTo(expected == AnglelimitTypes.Spherical ? math.PI / 6f : 0f).Within(1e-5f));
            }
        }

        [Test]
        public void ToCollider_ACapsulesHeightIncludesItsEnds_AndPlanesAreLeftOut()
        {
            var capsule = new ColliderSetup { Shape = 1, Radius = 0.1f, Height = 0.6f, Position = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Euler(0f, 0f, 90f) };
            BlittableCollider mapped = VrchatSpringBones.ToCollider(capsule).Value;

            Assert.That(mapped.colliderType, Is.EqualTo(BlittableColliderType.Capsule));
            Assert.That(math.distance(mapped.offset, new float3(0.2f, 1f, 0f)), Is.LessThan(1e-5f), "the axis turned onto -X by the rotation");
            Assert.That(math.distance(mapped.tailOrNormal, new float3(-0.2f, 1f, 0f)), Is.LessThan(1e-5f));
            Assert.That(mapped.radius, Is.EqualTo(0.1f));

            Assert.That(VrchatSpringBones.ToCollider(new ColliderSetup { Shape = 0, Radius = 0.05f, Inside = true }).Value.colliderType, Is.EqualTo(BlittableColliderType.SphereInside));
            Assert.That(VrchatSpringBones.ToCollider(new ColliderSetup { Shape = 2 }), Is.Null);
        }

        [Test]
        public void Chains_SplitAtBranches_AndTheRootFollowsItsFirstChildUnlessIgnored()
        {
            // root - a - b - {c, d - e}, and root - f
            Transform root = Node("root", null);
            Transform a = Node("a", root);
            Transform b = Node("b", a);
            Transform c = Node("c", b);
            Transform d = Node("d", b);
            Transform e = Node("e", d);
            Transform f = Node("f", root);

            Assert.That(Names(VrchatSpringBones.Chains(root, null, 0, null)), Is.EqualTo(new[] { "a b", "d e" }),
                "ignore: the root stays; b ends a chain; c alone moves nothing; f alone neither");
            Assert.That(Names(VrchatSpringBones.Chains(root, null, 1, null)), Is.EqualTo(new[] { "root a b", "d e" }));
            Assert.That(Names(VrchatSpringBones.Chains(root, new HashSet<Transform> { f }, 0, null)), Is.EqualTo(new[] { "root a b", "d e" }),
                "with f ignored the root has one child");
            Assert.That(Names(VrchatSpringBones.Chains(d, null, 0, leaf => Node(leaf.name + "_end", leaf))), Is.EqualTo(new[] { "d e e_end" }));
            _ = c;
        }

        [Test]
        public void Build_TakesEachBoneOnce_AndRunsTheChains()
        {
            Transform root = Node("root", null);
            Transform hair = Node("hair", root);
            Transform tip = Node("tip", hair);
            tip.localPosition = new Vector3(0f, -0.1f, 0f);
            var setup = new VrchatMotionSetup();
            setup.PhysBones.Add(new PhysBoneSetup { Root = SpringObject.Model(1), Pull = 0.2f, Spring = 0.5f, Gravity = 1f });

            // A second PhysBone on the same bones is left out rather than fought over.
            setup.PhysBones.Add(new PhysBoneSetup { Root = SpringObject.Model(1), Pull = 0.5f });
            var created = new List<Object>();
            using SpringBoneChains springs = VrchatSpringBones.Build(setup, root, o => o.ModelFileId == 1 ? hair : null, created);

            Assert.That(springs.SpringCount, Is.EqualTo(1), springs.Summary);
            Assert.That(springs.Summary, Does.Contain("1 left out"));

            // Turn the parent so the hair points sideways; its own rest direction then pulls it, and gravity down.
            Quaternion before = hair.rotation;
            root.rotation = Quaternion.Euler(0f, 0f, 90f);
            for (int i = 0; i < 30; i++)
            {
                springs.Process(1f / 60f);
            }

            Assert.That(Quaternion.Angle(hair.rotation, root.rotation * before), Is.GreaterThan(1f), "gravity bent the hair from its rest direction");
        }

        [Test]
        public void SetSway_ChangesTheJointsOnceTheBufferExists_AndKeepsTheirLimits()
        {
            Transform root = Node("root", null);
            Transform hair = Node("hair", root);
            Node("tip", hair);
            var setup = new VrchatMotionSetup();
            setup.PhysBones.Add(new PhysBoneSetup { Root = SpringObject.Model(1), Pull = 0.25f, Spring = 0.5f, LimitType = 1, MaxAngleX = 30f });
            using SpringBoneChains springs = VrchatSpringBones.Build(setup, root, o => o.ModelFileId == 1 ? hair : null, new List<Object>());

            Assert.That(springs.HasSway, Is.True);
            springs.SetSway(new SwayTuning { Softness = 1f, Weight = 3f });
            springs.Process(1f / 60f);

            Assert.That(springs.Tuning.Weight, Is.EqualTo(1f), "held within range");
            BlittableJointMutable tuned = SpringBoneChains.Tuned(VrchatSpringBones.ToJoint(setup.PhysBones[0], 1f), springs.Tuning);
            Assert.That(tuned.stiffnessForce, Is.EqualTo(1f / Mathf.Pow(2f, 1.5f)).Within(1e-4f));
            Assert.That(tuned.gravityPower, Is.GreaterThan(0f), "weight adds gravity where the PhysBone had none");
            Assert.That(tuned.anglelimitType, Is.EqualTo(AnglelimitTypes.Cone));
            Assert.That(tuned.anglelimit1, Is.EqualTo(math.PI / 6f).Within(1e-5f));
        }

        private Transform Node(string name, Transform parent)
        {
            var gameObject = new GameObject(name);
            _objects.Add(gameObject);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            return gameObject.transform;
        }

        private static IEnumerable<string> Names(IEnumerable<List<Transform>> chains)
        {
            return chains.Select(chain => string.Join(" ", chain.Select(t => t.name)));
        }
    }
}
