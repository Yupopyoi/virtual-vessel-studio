using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using VirtualVessel.Avatar.Vrchat;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// The part the screen shows as Other swings wider with its own softness instead of softening (VRChat
    /// avatar import detailed design 6.11).
    /// </summary>
    public sealed class SwayWideningTests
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
        public void For_LeavesOutTheAppsOwnPartsSoftnessAboveZero_ButKeepsItBelow_AndForOtherParts()
        {
            var tuning = new SwayTuning
            {
                Softness = 0.25f,
                Parts =
                {
                    [SwayParts.Other] = new SwayTuning { Softness = 1f, Weight = 0.5f },
                    ["hair"] = new SwayTuning { Softness = 0.5f },
                },
            };

            Assert.That(tuning.For(SwayParts.Other).Softness, Is.EqualTo(0.25f), "the own softness widens instead");
            Assert.That(tuning.For(SwayParts.Other).Weight, Is.EqualTo(0.5f), "the weight still adds");
            Assert.That(tuning.For("hair").Softness, Is.EqualTo(0.75f));

            tuning.Parts[SwayParts.Other] = new SwayTuning { Softness = -0.5f };
            Assert.That(tuning.For(SwayParts.Other).Softness, Is.EqualTo(-0.25f), "stiffening still stiffens");
        }

        [Test]
        public void SwingOf_WidensOnlyTheAppsOwnPart_ByItsOwnSoftnessAboveZero()
        {
            var tuning = new SwayTuning { Softness = 1f };
            Assert.That(tuning.SwingOf(SwayParts.Other), Is.EqualTo(1f), "the whole softens; it does not widen");

            tuning.Parts["hair"] = new SwayTuning { Softness = 1f };
            Assert.That(tuning.SwingOf("hair"), Is.EqualTo(1f));

            foreach ((float softness, float swing) in new[] { (-1f, 1f), (0f, 1f), (0.5f, 2.5f), (1f, SwayTuning.MaxSwing) })
            {
                tuning.Parts[SwayParts.Other] = new SwayTuning { Softness = softness };
                Assert.That(tuning.SwingOf(SwayParts.Other), Is.EqualTo(swing).Within(1e-5f), $"softness {softness}");
            }
        }

        [Test]
        public void Widened_LeavesAJointAtRestOrAGainOfOne_AsItIs()
        {
            Quaternion swung = Quaternion.AngleAxis(10f, Vector3.forward);

            Assert.That(Angle(Widen(Quaternion.identity, gain: 4f), Quaternion.identity), Is.LessThan(1e-3f), "at rest");
            Assert.That(Angle(Widen(swung, gain: 1f), swung), Is.LessThan(1e-3f), "a gain of 1");
        }

        [Test]
        public void Widened_TurnsTheSwingFurtherTheSameWay_AndKeepsTheTwist()
        {
            // Swung 10° about z from hanging straight down, and twisted 25° about its own axis.
            Quaternion rotation = Quaternion.AngleAxis(10f, Vector3.forward) * Quaternion.AngleAxis(25f, Vector3.down);

            Quaternion widened = Widen(rotation, gain: 3f);

            Assert.That(Angle(widened, Quaternion.AngleAxis(20f, Vector3.forward) * rotation), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(widened * Vector3.down, Vector3.down), Is.EqualTo(30f).Within(0.01f));
        }

        [Test]
        public void Widened_GoesNoFurtherThanTheLimit_AndKeepsASwingAlreadyWider()
        {
            Quaternion twenty = Quaternion.AngleAxis(20f, Vector3.forward);
            Quaternion fifty = Quaternion.AngleAxis(50f, Vector3.forward);

            Assert.That(Vector3.Angle(Widen(twenty, gain: 4f) * Vector3.down, Vector3.down), Is.EqualTo(SwayWidening.MaxDegrees).Within(0.01f));
            Assert.That(Angle(Widen(fifty, gain: 4f), fifty), Is.LessThan(1e-3f));
        }

        [Test]
        public void Widened_RestsWhereTheStiffnessAndGravityBalance()
        {
            // Pointing sideways at rest, with gravity as strong as the stiffness: it hangs 45° below.
            Quaternion hanging = Quaternion.AngleAxis(-45f, Vector3.forward);
            Quaternion below = Quaternion.AngleAxis(-55f, Vector3.forward);

            Quaternion stays = SwayWidening.Widened(hanging, Quaternion.identity, Quaternion.identity, Vector3.right, 1f, 1f, Vector3.down, 4f);
            Quaternion widened = SwayWidening.Widened(below, Quaternion.identity, Quaternion.identity, Vector3.right, 1f, 1f, Vector3.down, 4f);

            Assert.That(Angle(stays, hanging), Is.LessThan(1e-3f), "sagging under gravity is its rest");
            Assert.That(Vector3.Angle(widened * Vector3.right, Vector3.right), Is.EqualTo(85f).Within(0.01f), "10° past it becomes 40°");
        }

        [Test]
        public void Chains_WidenTheAppsOwnPartAfterTheSpringsMove_AndNoOtherPart()
        {
            var tuning = new SwayTuning { Parts = { [SwayParts.Other] = new SwayTuning { Softness = 1f } } };
            (Transform root, Transform joint, SpringBoneChains springs) plain = Chain("Breast_L");
            (Transform root, Transform joint, SpringBoneChains springs) widened = Chain("Breast_L");
            (Transform root, Transform joint, SpringBoneChains springs) hair = Chain("Hair_L");
            using SpringBoneChains plainSprings = plain.springs;
            using SpringBoneChains widenedSprings = widened.springs;
            using SpringBoneChains hairSprings = hair.springs;
            widenedSprings.SetSway(tuning);
            hairSprings.SetSway(tuning);

            // The springs start from the pose of their first frame.
            plainSprings.Process(1f / 60f);
            widenedSprings.Process(1f / 60f);
            hairSprings.Process(1f / 60f);

            // Then the body turns at once; each joint lags behind and swings back toward its rest.
            foreach (Transform root in new[] { plain.root, widened.root, hair.root })
            {
                root.rotation = Quaternion.AngleAxis(30f, Vector3.forward);
            }

            // UniVRM writes back the tail as it read it: one left widened would turn further every frame.
            float tailsApart = 0f;
            for (int i = 0; i < 30; i++)
            {
                plainSprings.Process(1f / 60f);
                widenedSprings.Process(1f / 60f);
                hairSprings.Process(1f / 60f);
                tailsApart = Mathf.Max(tailsApart, Angle(plain.joint.GetChild(0).localRotation, widened.joint.GetChild(0).localRotation));
                if (i == 2)
                {
                    float swing = Swing(plain);
                    Assert.That(swing, Is.GreaterThan(1f), "the joint lags behind the body");
                    Assert.That(Swing(widened), Is.EqualTo(Mathf.Min(swing * SwayTuning.MaxSwing, Mathf.Max(swing, SwayWidening.MaxDegrees))).Within(0.1f));
                    Assert.That(Swing(hair), Is.EqualTo(swing).Within(0.01f), "another part keeps its swing");
                }
            }

            Assert.That(tailsApart, Is.LessThan(0.01f), "the tail turns with its widened joint, no further");
        }

        [Test]
        public void Restore_PutsTheJointsBackWhereTheSpringsLeftThem()
        {
            Transform joint = Node("joint", null);
            Node("tip", joint);
            Quaternion left = Quaternion.AngleAxis(10f, Vector3.forward);
            joint.localRotation = left;
            var widened = new List<(Transform Joint, Quaternion Local)>();

            SwayWidening.Widen(joint, Quaternion.identity, Vector3.up, 1f, 0f, Vector3.down, 3f, widened);
            Assert.That(Angle(joint.localRotation, Quaternion.AngleAxis(30f, Vector3.forward)), Is.LessThan(0.01f));

            SwayWidening.Restore(widened);
            Assert.That(Angle(joint.localRotation, left), Is.LessThan(1e-3f));
            Assert.That(widened, Is.Empty);
        }

        // Pulled straight back toward hanging down, with no gravity.
        private static Quaternion Widen(Quaternion rotation, float gain)
        {
            return SwayWidening.Widened(rotation, Quaternion.identity, Quaternion.identity, Vector3.down, 1f, 0f, Vector3.down, gain);
        }

        private static float Angle(Quaternion a, Quaternion b)
        {
            return Quaternion.Angle(a, b);
        }

        // How far the joint points from its rest direction, straight up from its turned root.
        private static float Swing((Transform root, Transform joint, SpringBoneChains springs) chain)
        {
            Transform tip = chain.joint.GetChild(0);
            return Vector3.Angle(tip.position - chain.joint.position, chain.root.rotation * Vector3.up);
        }

        private (Transform Root, Transform Joint, SpringBoneChains Springs) Chain(string name)
        {
            Transform root = Node("root", null);
            Transform joint = Node(name, root);
            Node("tip", joint);
            var setup = new VrchatMotionSetup();
            setup.PhysBones.Add(new PhysBoneSetup { Root = SpringObject.Model(1), Pull = 0.2f, Spring = 0.5f });
            return (root, joint, VrchatSpringBones.Build(setup, root, o => o.ModelFileId == 1 ? joint : null, new List<Object>()));
        }

        private Transform Node(string name, Transform parent)
        {
            var gameObject = new GameObject(name);
            _objects.Add(gameObject);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            return gameObject.transform;
        }
    }
}
