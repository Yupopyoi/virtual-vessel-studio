using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniGLTF.SpringBoneJobs.Blittables;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using VirtualVessel.Avatar.Vrchat;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// The part the screen shows as Other swings wider as drawn with its own softness, as a spring of its own
    /// thrown by the body's movement, instead of softening (VRChat avatar import detailed design 6.11).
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

            foreach ((float softness, float swing, float ring) in new[] { (-1f, 1f, 0f), (0f, 1f, 0f), (0.1f, 1f + (0.1f * (SwayTuning.MaxSwing - 1f)), 0.4f), (0.5f, 1f + ((SwayTuning.MaxSwing - 1f) / 2f), 1f), (1f, SwayTuning.MaxSwing, 1f) })
            {
                tuning.Parts[SwayParts.Other] = new SwayTuning { Softness = softness };
                Assert.That(tuning.SwingOf(SwayParts.Other), Is.EqualTo(swing).Within(1e-5f), $"softness {softness}");
                Assert.That(tuning.RingOf(SwayParts.Other), Is.EqualTo(ring).Within(1e-5f), $"softness {softness}: over to its own spring from a quarter");
            }
        }

        [TestCase(60)]
        [TestCase(30)]
        [TestCase(144)]
        public void Rung_RingsForAboutItsSeconds_AtItsPace_AlikeAtAnyFrameRate(int framesPerSecond)
        {
            // Let go 10° from where it rests.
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
        public void Rung_FollowsASlowTargetClosely_AndSwingsNoWiderThanItsLimit()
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

            // A body moved far in a frame throws it past where its tail would point across.
            var thrown = new Vector3(0f, 0f, 500f);
            for (int frame = 1; frame <= 60; frame++)
            {
                (swing, velocity) = SwayWidening.Rung(swing, velocity, thrown, DeltaTime);
                Assert.That(swing.magnitude, Is.LessThanOrEqualTo(SwayWidening.MaxSwingDegrees + 1e-3f), $"frame {frame}");
            }
        }

        [Test]
        public void Moved_GivesHowFastAPointMoved_AndHowFastThatChanged()
        {
            (Vector3 velocity, Vector3 acceleration) = SwayWidening.Moved(Vector3.zero, new Vector3(0.01f, 0f, 0f), new Vector3(0.2f, 0f, 0f), 0.02f);

            Assert.That(Vector3.Distance(velocity, new Vector3(0.5f, 0f, 0f)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(acceleration, new Vector3(15f, 0f, 0f)), Is.LessThan(1e-3f));
            Assert.That(SwayWidening.Moved(Vector3.zero, Vector3.one, Vector3.right, 0f), Is.EqualTo((Vector3.right, Vector3.zero)), "no time, no change");
        }

        [Test]
        public void Thrown_SwingsBackAgainstTheAcceleration_AsFarAsTheSpringHolds()
        {
            // Hanging down 0.1 m, the body speeding up toward +x at 1 m/s²: the tail is left behind, toward -x.
            Vector3 thrown = SwayWidening.Thrown(Vector3.down, Vector3.right, 0.1f);
            float decay = Mathf.Log(10f) / SwayTuning.RingSeconds;
            float pace = 2f * Mathf.PI * SwayTuning.RingHertz;

            Vector3 tail = Quaternion.AngleAxis(thrown.magnitude, thrown.normalized) * Vector3.down;
            Assert.That(tail.x, Is.LessThan(0f), "behind");
            Assert.That(thrown.magnitude, Is.EqualTo(Mathf.Rad2Deg * 1f / (((pace * pace) + (decay * decay)) * 0.1f)).Within(1e-3f), "the acceleration over the spring's stiffness and the lever");
            Assert.That(SwayWidening.Thrown(Vector3.down, Vector3.right, 0.2f).magnitude, Is.EqualTo(thrown.magnitude / 2f).Within(1e-3f), "a longer lever turns less");
            Assert.That(SwayWidening.Thrown(Vector3.down, Vector3.down * 3f, 0.1f).magnitude, Is.LessThan(1e-5f), "along the tail, no swing");
            Assert.That(SwayWidening.Thrown(Vector3.down, Vector3.right, 0f), Is.EqualTo(Vector3.zero), "no lever");
        }

        [Test]
        public void Reach_IsTheAngleARingSwingsOutTo_AndNeverGrowsAsItRingsOut()
        {
            float decay = Mathf.Log(10f) / SwayTuning.RingSeconds;
            float pace = 2f * Mathf.PI * SwayTuning.RingHertz;
            Assert.That(SwayWidening.Reach(new Vector3(3f, 4f, 0f), Vector3.zero), Is.EqualTo(5f).Within(1e-4f), "held still, its angle");
            Assert.That(SwayWidening.Reach(Vector3.zero, new Vector3(0f, 0f, 100f)), Is.EqualTo(100f / Mathf.Sqrt((pace * pace) + (decay * decay))).Within(1e-3f), "passing its rest, how far that speed carries it");

            // Let go 10° from where it rests, nothing throwing it.
            var swing = new Vector3(10f, 0f, 0f);
            Vector3 velocity = Vector3.zero;
            float before = SwayWidening.Reach(swing, velocity);
            for (int frame = 1; frame <= 120; frame++)
            {
                (swing, velocity) = SwayWidening.Rung(swing, velocity, Vector3.zero, 1f / 60f);
                float reach = SwayWidening.Reach(swing, velocity);
                Assert.That(reach, Is.LessThanOrEqualTo(before + 1e-4f), $"frame {frame}");
                Assert.That(reach, Is.GreaterThanOrEqualTo(swing.magnitude - 1e-4f), $"frame {frame}: at least as far as it is");
                before = reach;
            }
        }

        [Test]
        public void Envelope_FollowsTheReachSoonAsItGrows_AndSlowlyAsItFalls()
        {
            float risen = SwayWidening.Envelope(0f, 10f, 0.05f);
            float fallen = SwayWidening.Envelope(10f, 0f, 0.05f);

            Assert.That(risen, Is.EqualTo(10f * (1f - Mathf.Exp(-1f))).Within(1e-3f), "about two thirds of the way in a twentieth of a second");
            Assert.That(fallen, Is.GreaterThan(9f), "a tenth of the way down at most");
            Assert.That(SwayWidening.Envelope(10f, 0f, 0.5f), Is.EqualTo(10f * Mathf.Exp(-1f)).Within(1e-3f), "two thirds of the way down in half a second");
            Assert.That(SwayWidening.Envelope(4f, 10f, 0f), Is.EqualTo(4f), "no time, no change");
        }

        [Test]
        public void Widening_IsTheGainForASmallReach_AddsNoMoreThanItsMostToAWideOne_AndTheWidenedReachRises()
        {
            Assert.That(SwayWidening.Widening(0f, 4f), Is.EqualTo(4f).Within(1e-4f), "nothing reached: the gain");
            Assert.That(SwayWidening.Widening(0.5f, 4f), Is.EqualTo(4f).Within(0.01f), "small: the gain");
            Assert.That(SwayWidening.Widening(10f, 1f), Is.EqualTo(1f), "a gain of 1 leaves it as it is");
            Assert.That(SwayWidening.Widening(10f, 0.5f), Is.EqualTo(1f), "nor does less");

            float before = 0f;
            for (float reach = 0.5f; reach <= 90f; reach += 0.5f)
            {
                float widened = reach * SwayWidening.Widening(reach, SwayTuning.MaxSwing);
                Assert.That(widened - reach, Is.LessThanOrEqualTo(SwayWidening.MaxExtraDegrees + 1e-3f), $"{reach}°");
                Assert.That(widened, Is.GreaterThan(before), $"{reach}° rises");
                before = widened;
            }

            Assert.That((45f * SwayWidening.Widening(45f, SwayTuning.MaxSwing)) - 45f, Is.GreaterThan(0.95f * SwayWidening.MaxExtraDegrees), "a dance's swing: about its most added");
        }

        [Test]
        public void ShownAngle_WidensTheSwing_Rises_AndNeverPassesItsLimit()
        {
            Assert.That(SwayWidening.ShownAngle(1f, 4f), Is.EqualTo(4f).Within(0.1f), "a small swing four times as wide");
            Assert.That(SwayWidening.ShownAngle(2f, 1f), Is.EqualTo(2f).Within(0.01f), "a small swing widened once, as it is");
            Assert.That(SwayWidening.ShownAngle(0f, 4f), Is.EqualTo(0f));

            float before = 0f;
            for (float angle = 0.5f; angle <= 180f; angle += 0.5f)
            {
                float shown = SwayWidening.ShownAngle(angle, SwayTuning.MaxSwing);
                Assert.That(shown, Is.LessThanOrEqualTo(SwayWidening.MaxDegrees), $"{angle}°");
                Assert.That(shown, angle < 30f ? Is.GreaterThan(before) : Is.GreaterThanOrEqualTo(before), $"{angle}° rises, until it is as near its limit as a float tells");
                before = shown;
            }
        }

        [Test]
        public void Shown_TurnsFromWhereItRests_ByTheSwingWidened_KeepsTheTwist_AsFarAsItsShare()
        {
            // The springs left it swung 10° about z from hanging straight down, and twisted 25° about its own axis.
            Quaternion springs = Quaternion.AngleAxis(10f, Vector3.forward) * Quaternion.AngleAxis(25f, Vector3.down);
            var swing = new Vector3(5f, 0f, 0f);
            float wide = SwayWidening.ShownAngle(5f, 4f);

            Quaternion shown = SwayWidening.Shown(springs, Vector3.down, Vector3.down, swing, 4f, 1f);
            Quaternion half = SwayWidening.Shown(springs, Vector3.down, Vector3.down, swing, 4f, 0.5f);
            Vector3 drawn = Quaternion.AngleAxis(wide, Vector3.right) * Vector3.down;

            Assert.That(Vector3.Angle(shown * Vector3.down, drawn), Is.LessThan(0.01f), "the swing about x, widened, from where it rests");
            Assert.That(Angle(shown, Quaternion.FromToRotation(springs * Vector3.down, drawn) * springs), Is.LessThan(0.01f), "the twist kept");
            Assert.That(Angle(SwayWidening.Shown(springs, Vector3.down, Vector3.down, swing, 4f, 0f), springs), Is.LessThan(0.01f), "none of the way: as the springs left it");
            Assert.That(Vector3.Angle(half * Vector3.down, springs * Vector3.down), Is.EqualTo(Vector3.Angle(drawn, springs * Vector3.down) / 2f).Within(0.01f), "half way");
            Assert.That(Vector3.Angle(SwayWidening.Shown(springs, Vector3.down, Vector3.down, Vector3.zero, 4f, 1f) * Vector3.down, Vector3.down), Is.LessThan(0.01f), "no swing: at rest");
        }

        [Test]
        public void Rest_IsWhereTheStiffnessAndGravityBalance()
        {
            // Pointing sideways at rest, with gravity as strong as the stiffness: it hangs 45° below.
            var rest = new SwayRest(Quaternion.identity, Vector3.right, 1f, 1f, Vector3.down);

            Assert.That(Vector3.Angle(rest.Direction(Quaternion.identity), new Vector3(1f, -1f, 0f)), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(rest.Direction(Quaternion.AngleAxis(90f, Vector3.up)), new Vector3(0f, -1f, -1f)), Is.LessThan(0.01f), "under its parent turned");
        }

        [Test]
        public void Draw_LagsAsTheBodySpeedsUp_RestsWhileItMovesSteadily_SwingsOnAsItStops_AndRestorePutsItBack()
        {
            Transform root = Node("root", null);
            Transform joint = Node("joint", root);
            Node("tip", joint);
            var drawn = new DrawnSway();
            drawn.Set(new[] { new DrawnJoint(joint, new SwayRest(Quaternion.identity, Vector3.up, 1f, 0f, Vector3.down), 0.1f, 1f, 1f) });

            // The springs leave it at rest every frame; the body stands, moves toward +x at 0.5 m/s, and stops.
            var swings = new List<float>();
            for (int frame = 0; frame < 420; frame++)
            {
                root.position += frame >= 60 && frame < 240 ? new Vector3(0.5f / 60f, 0f, 0f) : Vector3.zero;
                joint.localRotation = Quaternion.identity;
                drawn.Draw(1f / 60f);

                // Positive leaning toward -x, behind the body.
                swings.Add(Vector3.SignedAngle(Vector3.up, joint.rotation * Vector3.up, Vector3.forward));
                drawn.Restore();
                Assert.That(Angle(joint.localRotation, Quaternion.identity), Is.LessThan(1e-3f), "put back where the springs left it");
            }

            Assert.That(swings.Take(60).Select(Mathf.Abs).Max(), Is.LessThan(1e-3f), "standing, it rests");
            Assert.That(swings.Skip(60).Take(20).Max(), Is.GreaterThan(5f), "left behind as the body speeds up");
            Assert.That(swings.Skip(200).Take(40).Select(Mathf.Abs).Max(), Is.LessThan(0.1f * swings.Skip(60).Take(20).Max()), "at rest while the body moves on steadily");
            List<float> stopped = swings.Skip(240).ToList();
            Assert.That(stopped.Take(20).Min(), Is.LessThan(-5f), "swinging on as the body stops");
            Assert.That(LastWide(stopped.ConvertAll(Mathf.Abs)), Is.InRange(0.6f, 1.3f), "for about a second");

            // Placed elsewhere, it starts again at rest.
            root.position += new Vector3(0.05f, 0f, 0f);
            joint.localRotation = Quaternion.identity;
            drawn.Draw(1f / 60f);
            drawn.Restore();
            drawn.Reset();
            for (int frame = 0; frame < 3; frame++)
            {
                root.position += new Vector3(0.5f, 0f, 0f);
                joint.localRotation = Quaternion.identity;
                drawn.Draw(1f / 60f);
                Assert.That(Angle(joint.localRotation, Quaternion.identity), Is.LessThan(0.01f), $"no ring after a reset, frame {frame}");
                drawn.Restore();
            }
        }

        [Test]
        public void Draw_DoesNotThrowARing_WhenTheBodyIsPlacedElsewhere_AndRingsOnAsBefore()
        {
            // Two alike: the body moves and stops, then one is placed a meter away, then turned round at once.
            (Transform root, Transform joint, DrawnSway sway) still = Shaken(SwayTuning.MaxSwing);
            (Transform root, Transform joint, DrawnSway sway) placed = Shaken(SwayTuning.MaxSwing);
            for (int frame = 0; frame < 150; frame++)
            {
                float a = 0f;
                float b = 0f;
                foreach ((Transform root, Transform joint, DrawnSway sway) in new[] { still, placed })
                {
                    root.position += frame >= 20 && frame < 50 ? new Vector3(0.5f / 60f, 0f, 0f) : Vector3.zero;
                    root.position += root == placed.root && frame == 70 ? new Vector3(1f, 0f, 0f) : Vector3.zero;
                    root.rotation = root == placed.root && frame >= 100 ? Quaternion.AngleAxis(180f, Vector3.right) * Quaternion.AngleAxis(180f, Vector3.up) : root.rotation;
                    joint.localRotation = Quaternion.identity;
                    sway.Draw(1f / 60f);
                    float angle = Vector3.Angle(root.rotation * Vector3.up, joint.rotation * Vector3.up);
                    (a, b) = root == still.root ? (angle, b) : (a, angle);
                    sway.Restore();
                }

                Assert.That(b, Is.EqualTo(a).Within(0.05f), $"frame {frame}: placed, it rings on as the other");
            }
        }

        [Test]
        public void Draw_WidensAWideRingAlikeThroughEachSwing_SoItKeepsItsRoundShape()
        {
            // Two alike, one widened four times while small: the body shakes sideways 1.5 times a second, as a
            // dance does, and swings each about 20°.
            (Transform root, Transform joint, DrawnSway sway) plain = Shaken(1f);
            (Transform root, Transform joint, DrawnSway sway) wide = Shaken(SwayTuning.MaxSwing);
            float least = float.MaxValue;
            float most = 0f;
            float widest = 0f;
            for (int frame = 0; frame < 360; frame++)
            {
                float swing = 0f;
                float widened = 0f;
                foreach ((Transform root, Transform joint, DrawnSway sway) in new[] { plain, wide })
                {
                    root.position = new Vector3(0.02f * Mathf.Sin(2f * Mathf.PI * SwayTuning.RingHertz * frame / 60f), 0f, 0f);
                    joint.localRotation = Quaternion.identity;
                    sway.Draw(1f / 60f);
                    float angle = Vector3.Angle(Vector3.up, joint.rotation * Vector3.up);
                    (swing, widened) = sway == plain.sway ? (angle, widened) : (swing, angle);
                    sway.Restore();
                }

                if (frame >= 180 && swing > 2f)
                {
                    least = Mathf.Min(least, widened / swing);
                    most = Mathf.Max(most, widened / swing);
                    widest = Mathf.Max(widest, swing);
                }
            }

            Assert.That(widest, Is.InRange(12f, 35f), "a dance's swing before widening");
            Assert.That(least, Is.GreaterThan(1.2f), "wider");
            Assert.That(most / least, Is.LessThan(1.35f), "about as many times as wide as it passes its rest as at its widest: not flat at the limit and across at once");
        }

        [Test]
        public void JointsOf_DrawsEachChainOfTheTunedPartAtItsFirstJoint_WithTheLeverToItsEnd()
        {
            Transform root = Node("root", null);
            Transform first = Node("Breast_L", root);
            Transform second = Node("Breast_L2", first);
            Node("Breast_L_end", second);
            Transform hair = Node("Hair", root);
            Node("Hair_end", hair);
            var values = new BlittableJointMutable(stiffnessForce: 1f, dragForce: 0.4f);
            var joints = new[]
            {
                (first, values, SwayParts.Other, Quaternion.identity, new Vector3(0f, 0.1f, 0f)),
                (second, values, SwayParts.Other, Quaternion.identity, new Vector3(0f, 0.1f, 0f)),
                (hair, values, "hair", Quaternion.identity, new Vector3(0f, 0.1f, 0f)),
            };
            var tuning = new SwayTuning { Parts = { [SwayParts.Other] = new SwayTuning { Softness = 1f }, ["hair"] = new SwayTuning { Softness = 1f } } };

            DrawnJoint[] drawn = DrawnSway.JointsOf(joints, tuning);

            Assert.That(drawn.Select(d => d.Joint), Is.EqualTo(new[] { first }), "the first joint of the part's chain only");
            Assert.That(drawn[0].Lever, Is.EqualTo(0.2f).Within(1e-5f), "to the end of the chain");
            Assert.That(drawn[0].Gain, Is.EqualTo(SwayTuning.MaxSwing));
            Assert.That(drawn[0].Share, Is.EqualTo(1f));
            Assert.That(DrawnSway.JointsOf(joints, new SwayTuning()), Is.Empty, "untuned, none");
        }

        [Test]
        public void Chains_DrawTheAppsOwnPartThrownByTheBody_AndNoOtherPart_RingingForAboutASecondAfterItStops()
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

            // Then the body moves sideways at 0.5 m/s for a second and stops at once.
            // UniVRM writes back the tail as it read it: one left turned would turn further every frame.
            var authorSwings = new List<float>();
            var drawnSwings = new List<float>();
            float tailsApart = 0f;
            for (int i = 0; i < 180; i++)
            {
                foreach ((Transform root, Transform _, SpringBoneChains _) in all)
                {
                    root.position += i < 60 ? new Vector3(0.5f / 60f, 0f, 0f) : Vector3.zero;
                }

                Process(all);
                authorSwings.Add(Swing(author));
                drawnSwings.Add(Swing(drawn));
                tailsApart = Mathf.Max(tailsApart, Angle(author.joint.GetChild(0).localRotation, drawn.joint.GetChild(0).localRotation));
                Assert.That(Swing(hair), Is.EqualTo(Swing(author)).Within(0.01f), "another part keeps its values and its swing");
            }

            Assert.That(tailsApart, Is.LessThan(0.01f), "the springs move alike; the tail turns with its joint as drawn, no further");
            Assert.That(drawnSwings.Max(), Is.GreaterThan(authorSwings.Max()), "wider");
            Assert.That(LastWide(authorSwings.Skip(60).ToList()), Is.LessThan(0.4f), "the author's joint is still within a few tenths of a second of the stop");
            Assert.That(LastWide(drawnSwings.Skip(60).ToList()), Is.InRange(0.6f, 1.5f), "this one rings for about a second");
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

        private (Transform Root, Transform Joint, DrawnSway Sway) Shaken(float gain)
        {
            Transform root = Node("root", null);
            Transform joint = Node("joint", root);
            Node("tip", joint);
            var sway = new DrawnSway();
            sway.Set(new[] { new DrawnJoint(joint, new SwayRest(Quaternion.identity, Vector3.up, 1f, 0f, Vector3.down), 0.1f, gain, 1f) });
            return (root, joint, sway);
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
