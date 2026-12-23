using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using VirtualVessel.Avatar.Vrchat;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// The part the screen shows as Other swings wider as drawn with its own softness, and its swing as drawn
    /// rings like a spring, instead of softening (VRChat avatar import detailed design 6.11).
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

            Assert.That(tuning.For(SwayParts.Other).Softness, Is.EqualTo(0.25f), "the own softness widens and rings instead");
            Assert.That(tuning.For(SwayParts.Other).Weight, Is.EqualTo(0.5f), "the weight still adds");
            Assert.That(tuning.For("hair").Softness, Is.EqualTo(0.75f));

            tuning.Parts[SwayParts.Other] = new SwayTuning { Softness = -0.5f };
            Assert.That(tuning.For(SwayParts.Other).Softness, Is.EqualTo(-0.25f), "stiffening still stiffens");
        }

        [Test]
        public void SwingOfAndRingOf_ChangeOnlyTheAppsOwnPart_ByItsOwnSoftnessAboveZero()
        {
            var tuning = new SwayTuning { Softness = 1f };
            Assert.That(tuning.SwingOf(SwayParts.Other), Is.EqualTo(1f), "the whole softens; it does not widen");
            Assert.That(tuning.RingOf(SwayParts.Other), Is.EqualTo(0f));

            tuning.Parts["hair"] = new SwayTuning { Softness = 1f };
            Assert.That(tuning.SwingOf("hair"), Is.EqualTo(1f));
            Assert.That(tuning.RingOf("hair"), Is.EqualTo(0f));

            foreach ((float softness, float swing) in new[] { (-1f, 1f), (0f, 1f), (0.5f, 1f + ((SwayTuning.MaxSwing - 1f) / 2f)), (1f, SwayTuning.MaxSwing) })
            {
                tuning.Parts[SwayParts.Other] = new SwayTuning { Softness = softness };
                Assert.That(tuning.SwingOf(SwayParts.Other), Is.EqualTo(swing).Within(1e-5f), $"softness {softness}");
                Assert.That(tuning.RingOf(SwayParts.Other), Is.EqualTo(Mathf.Max(0f, softness)).Within(1e-5f), $"softness {softness}");
            }
        }

        [TestCase(60)]
        [TestCase(30)]
        [TestCase(144)]
        public void Rung_RingsForAboutItsSeconds_AtItsPace_AlikeAtAnyFrameRate(int framesPerSecond)
        {
            // Let go 10° from where the springs' own swing rests.
            float deltaTime = 1f / framesPerSecond;
            var swing = new Vector3(10f, 0f, 0f);
            Vector3 velocity = Vector3.zero;
            int rebounds = 0;
            float widest = 10f;
            float lastWide = 0f;
            float firstCrossing = 0f;
            float atHalfASecond = float.NaN;
            for (int frame = 1; frame <= 3 * framesPerSecond; frame++)
            {
                float before = swing.x;
                (swing, velocity) = SwayWidening.Rung(swing, velocity, Vector3.zero, deltaTime);
                if (Mathf.Sign(swing.x) != Mathf.Sign(before))
                {
                    // A crossing counts when the swing before it was at least a tenth as wide as at first.
                    rebounds += widest > 1f ? 1 : 0;
                    widest = 0f;
                    firstCrossing = firstCrossing > 0f ? firstCrossing : frame * deltaTime;
                }

                widest = Mathf.Max(widest, Mathf.Abs(swing.x));
                lastWide = Mathf.Abs(swing.x) > 1f ? frame * deltaTime : lastWide;
                atHalfASecond = 2 * frame == framesPerSecond ? swing.x : atHalfASecond;
            }

            // e^(-d t) (cos(p t) + d / p sin(p t)): at half a second the cosine is 0 and the sine -1.
            float decay = Mathf.Log(10f) / SwayTuning.RingSeconds;
            float pace = 2f * Mathf.PI * SwayTuning.RingHertz;
            Assert.That(atHalfASecond, Is.EqualTo(-10f * Mathf.Exp(-decay * 0.5f) * decay / pace).Within(1e-3f), "the same at any frame rate");
            Assert.That(lastWide, Is.InRange(0.7f * SwayTuning.RingSeconds, 1.3f * SwayTuning.RingSeconds), "a tenth as wide after about its seconds");
            Assert.That(rebounds, Is.InRange(2, 4), "two or three rebounds");
            Assert.That(firstCrossing, Is.EqualTo(0.25f / SwayTuning.RingHertz).Within(0.1f / SwayTuning.RingHertz), "a quarter of a swing to pass its rest");
        }

        [Test]
        public void Rung_FollowsASlowSwingClosely_AndLagsNoMoreThanItsLimit()
        {
            const float DeltaTime = 1f / 60f;
            Vector3 swing = Vector3.zero;
            Vector3 velocity = Vector3.zero;
            float lag = 0f;
            for (int frame = 1; frame <= 300; frame++)
            {
                var target = new Vector3(0f, 10f * Mathf.Sin(2f * Mathf.PI * 0.2f * frame * DeltaTime), 0f);
                (swing, velocity) = SwayWidening.Rung(swing, velocity, target, DeltaTime);
                lag = frame > 60 ? Mathf.Max(lag, Vector3.Distance(swing, target)) : lag;
            }

            Assert.That(lag, Is.LessThan(1f), "a swing of 10° five seconds long, within 1°");

            // A jump throws the springs' swing 90° at once.
            var thrown = new Vector3(0f, 0f, 90f);
            for (int frame = 1; frame <= 60; frame++)
            {
                (swing, velocity) = SwayWidening.Rung(swing, velocity, thrown, DeltaTime);
                Assert.That(Vector3.Distance(swing, thrown), Is.LessThanOrEqualTo(SwayWidening.MaxRingDegrees + 1e-3f), $"frame {frame}");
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
            float wider = SwayWidening.WidenedAngle(10f, 3f);

            Quaternion widened = Widen(rotation, gain: 3f);

            Assert.That(wider, Is.GreaterThan(20f));
            Assert.That(Angle(widened, Quaternion.AngleAxis(wider - 10f, Vector3.forward) * rotation), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(widened * Vector3.down, Vector3.down), Is.EqualTo(wider).Within(0.01f));
        }

        [Test]
        public void WidenedAngle_GrowsSmallSwingsByTheGain_AddsNoMoreThanItsLimit_Rises_AndLeavesWideSwings()
        {
            Assert.That(SwayWidening.WidenedAngle(1f, 4f), Is.EqualTo(4f).Within(0.1f), "a small swing four times as wide");
            Assert.That(SwayWidening.WidenedAngle(140f, 4f), Is.EqualTo(140f), "a jump's swing as it is");

            float before = 0f;
            for (float angle = 0.5f; angle <= 180f; angle += 0.5f)
            {
                float widened = SwayWidening.WidenedAngle(angle, SwayTuning.MaxSwing);
                Assert.That(widened - angle, Is.InRange(0f, SwayWidening.MaxExtraDegrees + 1e-3f), $"{angle}°");
                Assert.That(widened, Is.GreaterThan(before), $"{angle}° rises");
                before = widened;
            }
        }

        [Test]
        public void Widened_RestsWhereTheStiffnessAndGravityBalance()
        {
            // Pointing sideways at rest, with gravity as strong as the stiffness: it hangs 45° below.
            Quaternion hanging = Quaternion.AngleAxis(-45f, Vector3.forward);
            Quaternion below = Quaternion.AngleAxis(-55f, Vector3.forward);

            var rest = new SwayRest(Quaternion.identity, Vector3.right, 1f, 1f, Vector3.down);
            Quaternion stays = SwayWidening.Widened(hanging, Quaternion.identity, rest, 4f);
            Quaternion widened = SwayWidening.Widened(below, Quaternion.identity, rest, 4f);

            Assert.That(Angle(stays, hanging), Is.LessThan(1e-3f), "sagging under gravity is its rest");
            Assert.That(Vector3.Angle(widened * Vector3.right, Vector3.right), Is.EqualTo(45f + SwayWidening.WidenedAngle(10f, 4f)).Within(0.01f), "10° past it, widened");
        }

        [Test]
        public void SwingOf_IsInTheParentsSpace_AndShownTurnsTheJointBackToIt()
        {
            // Under a parent turned 30° about y, swung 12° about the parent's z from hanging straight down.
            Quaternion parent = Quaternion.AngleAxis(30f, Vector3.up);
            Quaternion rotation = parent * Quaternion.AngleAxis(12f, Vector3.forward) * Quaternion.AngleAxis(25f, Vector3.down);
            var rest = new SwayRest(Quaternion.identity, Vector3.down, 1f, 0f, Vector3.down);

            Vector3 swing = SwayWidening.SwingOf(rotation, parent, rest);

            Assert.That(Vector3.Distance(swing, new Vector3(0f, 0f, 12f)), Is.LessThan(0.01f));
            Assert.That(Angle(SwayWidening.Shown(rotation, parent, rest, swing, 1f), rotation), Is.LessThan(0.01f), "the swing it has, as it is");
            Quaternion other = SwayWidening.Shown(rotation, parent, rest, new Vector3(0f, 0f, -5f), 1f);
            Assert.That(Vector3.Angle(other * Vector3.down, parent * Quaternion.AngleAxis(-5f, Vector3.forward) * Vector3.down), Is.LessThan(0.01f), "another swing");
        }

        [Test]
        public void Draw_RingsAJointsSwingAfterTheSpringsStopIt_AndRestorePutsItBack()
        {
            Transform root = Node("root", null);
            Transform joint = Node("joint", root);
            Node("tip", joint);
            var drawn = new DrawnSway();
            drawn.Set(new[] { (joint, new SwayRest(Quaternion.identity, Vector3.up, 1f, 0f, Vector3.down), 1f, 1f) });

            // The springs leave it swung 10°, then stop it at rest at once.
            joint.localRotation = Quaternion.AngleAxis(10f, Vector3.forward);
            drawn.Draw(1f / 60f);
            Assert.That(Angle(joint.localRotation, Quaternion.AngleAxis(10f, Vector3.forward)), Is.LessThan(0.01f), "a ring starts where the springs are");
            drawn.Restore();

            var swings = new List<float>();
            for (int frame = 1; frame <= 120; frame++)
            {
                joint.localRotation = Quaternion.identity;
                drawn.Draw(1f / 60f);
                swings.Add(Vector3.SignedAngle(Vector3.up, joint.localRotation * Vector3.up, Vector3.forward));
                drawn.Restore();
                Assert.That(Angle(joint.localRotation, Quaternion.identity), Is.LessThan(1e-3f), "put back where the springs left it");
            }

            Assert.That(swings[0], Is.GreaterThan(9f), "the swing as drawn lags behind the springs'");
            Assert.That(swings.Exists(s => s < -3f), Is.True, "and swings past its rest");
            Assert.That(LastWide(swings.ConvertAll(Mathf.Abs)), Is.InRange(0.6f, 1.3f), "for about a second");

            // Placed elsewhere, it starts again from the springs.
            joint.localRotation = Quaternion.AngleAxis(10f, Vector3.forward);
            drawn.Draw(1f / 60f);
            drawn.Restore();
            drawn.Reset();
            joint.localRotation = Quaternion.identity;
            drawn.Draw(1f / 60f);
            Assert.That(Angle(joint.localRotation, Quaternion.identity), Is.LessThan(0.01f), "no ring after a reset");
        }

        [Test]
        public void Chains_WidenAndRingTheAppsOwnPartAsDrawn_AndNoOtherPart_ForAboutASecondAfterTheBodyStops()
        {
            var tuning = new SwayTuning { Parts = { [SwayParts.Other] = new SwayTuning { Softness = 1f } } };
            (Transform root, Transform joint, SpringBoneChains springs) author = Chain("Breast_L");
            (Transform root, Transform joint, SpringBoneChains springs) drawn = Chain("Breast_L");
            (Transform root, Transform joint, SpringBoneChains springs) hair = Chain("Hair_L");
            using SpringBoneChains authorSprings = author.springs;
            using SpringBoneChains drawnSprings = drawn.springs;
            using SpringBoneChains hairSprings = hair.springs;
            drawnSprings.SetSway(tuning);
            hairSprings.SetSway(tuning);
            var all = new[] { author, drawn, hair };

            // The springs start from the pose of their first frame.
            Process(all);

            // Then the body turns at once; each joint lags behind and swings back toward its rest.
            foreach ((Transform root, Transform _, SpringBoneChains _) in all)
            {
                root.rotation = Quaternion.AngleAxis(10f, Vector3.forward);
            }

            // UniVRM writes back the tail as it read it: one left turned would turn further every frame.
            var authorSwings = new List<float>();
            var drawnSwings = new List<float>();
            float tailsApart = 0f;
            for (int i = 0; i < 120; i++)
            {
                Process(all);
                authorSwings.Add(Swing(author));
                drawnSwings.Add(Swing(drawn));
                tailsApart = Mathf.Max(tailsApart, Angle(author.joint.GetChild(0).localRotation, drawn.joint.GetChild(0).localRotation));
                Assert.That(Swing(hair), Is.EqualTo(Swing(author)).Within(0.01f), "another part keeps its values and its swing");
            }

            Assert.That(tailsApart, Is.LessThan(0.01f), "the springs move alike; the tail turns with its joint as drawn, no further");
            Assert.That(drawnSwings.Max(), Is.GreaterThan(authorSwings.Max()), "wider");
            Assert.That(LastWide(authorSwings), Is.LessThan(0.4f), "the author's joint is still within a few tenths of a second");
            Assert.That(LastWide(drawnSwings), Is.InRange(0.6f, 1.5f), "this one rings for about a second");
        }

        // The last time, in seconds, a joint swung more than a tenth of its widest.
        private static float LastWide(List<float> swings)
        {
            float widest = 0f;
            foreach (float swing in swings)
            {
                widest = Mathf.Max(widest, swing);
            }

            int last = swings.FindLastIndex(s => s > 0.1f * widest);
            return (last + 1) / 60f;
        }

        private static void Process(IEnumerable<(Transform Root, Transform Joint, SpringBoneChains Springs)> chains)
        {
            foreach ((Transform _, Transform _, SpringBoneChains springs) in chains)
            {
                springs.Process(1f / 60f);
            }
        }

        // Pulled straight back toward hanging down, with no gravity.
        private static Quaternion Widen(Quaternion rotation, float gain)
        {
            return SwayWidening.Widened(rotation, Quaternion.identity, new SwayRest(Quaternion.identity, Vector3.down, 1f, 0f, Vector3.down), gain);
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
