using System.Collections.Generic;
using NUnit.Framework;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Mathematics;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class SpringBoneChainsTests
    {
        private const float PanelRadius = 0.02f;
        private const float ThighRadius = 0.07f;

        // Points across a panel 0.2 m wide, in its own object's space, which sits halfway down the joint.
        private static readonly Vector3[] s_panelPoints =
        {
            new Vector3(-0.1f, 0f, 0f), new Vector3(0.1f, 0f, 0f), new Vector3(-0.1f, -0.08f, 0f), new Vector3(0.1f, -0.08f, 0f),
        };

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
        public void Process_KeepsAWidePanelsSidesOutOfAColliderItsSphereMisses()
        {
            // As the rabbit avatar's front hem: one panel across both thighs, its sphere in the slit between them. A
            // thigh coming forward into one side passed through it.
            (SpringBoneChains plain, Transform plainBody, Transform plainThigh) = Hem(withPanel: false);
            (SpringBoneChains kept, Transform keptBody, Transform keptThigh) = Hem(withPanel: true);
            using (plain)
            using (kept)
            {
                plain.Process(1f / 60f);
                kept.Process(1f / 60f);
                Assert.That(Clearance(keptBody, keptThigh), Is.GreaterThan(0.02f), "clear at rest");

                plainThigh.localPosition += new Vector3(0f, 0f, -0.06f);
                keptThigh.localPosition += new Vector3(0f, 0f, -0.06f);
                for (int i = 0; i < 30; i++)
                {
                    plain.Process(1f / 60f);
                    kept.Process(1f / 60f);
                }

                Assert.That(Clearance(plainBody, plainThigh), Is.LessThan(-0.02f), "the thigh passes through the side without the panel");
                Assert.That(Clearance(keptBody, keptThigh), Is.GreaterThan(-0.005f), "the side is kept out of the thigh");
            }
        }

        // A hem joint hanging 0.2 m from the origin with a panel halfway down, and an upright thigh capsule
        // 0.12 m in front of the panel's right side.
        private (SpringBoneChains Springs, Transform Body, Transform Thigh) Hem(bool withPanel)
        {
            Transform root = Node("root", null);
            Transform bone = Node("hem", root);
            Transform tip = Node("tip", bone);
            tip.localPosition = new Vector3(0f, -0.2f, 0f);
            Transform body = Node("panel", bone);
            body.localPosition = new Vector3(0f, -0.1f, 0f);
            Transform thigh = Node("thigh", root);
            thigh.localPosition = new Vector3(0.1f, -0.1f, 0.12f);
            var joint = new BlittableJointMutable(stiffnessForce: 1f, gravityPower: 0f, gravityDir: new float3(0f, -1f, 0f), dragForce: 0.4f, radius: PanelRadius);
            var spring = new FastSpringBoneSpring
            {
                joints = new[]
                {
                    new FastSpringBoneJoint { Transform = bone, Joint = joint, DefaultLocalRotation = bone.localRotation },
                    new FastSpringBoneJoint { Transform = tip, Joint = joint, DefaultLocalRotation = tip.localRotation },
                },
                colliders = new[]
                {
                    new FastSpringBoneCollider
                    {
                        Transform = thigh,
                        Collider = new BlittableCollider(offset: new float3(0f, 0.15f, 0f), radius: ThighRadius, tailOrNormal: new float3(0f, -0.15f, 0f), colliderType: BlittableColliderType.Capsule),
                    },
                },
            };
            SpringPanelSource[] panels = withPanel ? new[] { new SpringPanelSource(bone, body, s_panelPoints, PanelRadius) } : null;
            return (new SpringBoneChains(new[] { spring }, root, "hem", panels), body, thigh);
        }

        // How far the panel's points are, at the least, from touching the thigh; negative inside it.
        private static float Clearance(Transform body, Transform thigh)
        {
            var axis = new SpringCapsule(thigh.TransformPoint(0f, 0.15f, 0f), thigh.TransformPoint(0f, -0.15f, 0f), ThighRadius);
            float least = float.PositiveInfinity;
            foreach (Vector3 point in s_panelPoints)
            {
                least = Mathf.Min(least, -SpringPanels.Depth(body.TransformPoint(point), PanelRadius, axis, out _));
            }

            return least;
        }

        private Transform Node(string name, Transform parent)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            if (parent == null)
            {
                _objects.Add(node.gameObject);
            }

            return node;
        }

        [Test]
        public void Jumped_IsAPlacement_NotAMove()
        {
            // A model turned to face the camera after loading threw the rabbit avatar's coat over its hips.
            Quaternion still = Quaternion.identity;

            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, new Vector3(0.05f, 0f, 0f), Quaternion.Euler(0f, 5f, 0f)), Is.False, "walking and turning");
            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, new Vector3(1f, 0f, 0f), still), Is.True, "moved a metre in a frame");
            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, Vector3.zero, Quaternion.Euler(0f, 180f, 0f)), Is.True, "turned around in a frame");
        }
    }
}
