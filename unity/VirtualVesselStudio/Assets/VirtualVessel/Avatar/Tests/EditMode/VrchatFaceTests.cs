using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The face of a VRChat avatar (VRChat avatar import detailed design 6.8): clips, mixing, and gaze.</summary>
    public sealed class VrchatFaceTests
    {
        // Clip names of the five checked avatars, and what each should give.
        [TestCase("Smile", AvatarExpression.Happy)]
        [TestCase("smile", AvatarExpression.Happy)]
        [TestCase("angry", AvatarExpression.Angry)]
        [TestCase("Upset", AvatarExpression.Angry)]
        [TestCase("Cry", AvatarExpression.Sad)]
        [TestCase("Sad", AvatarExpression.Sad)]
        [TestCase("OMG", AvatarExpression.Surprised)]
        [TestCase("surprised", AvatarExpression.Surprised)]
        [TestCase("笑顔", AvatarExpression.Happy)]
        [TestCase("驚き", AvatarExpression.Surprised)]
        public void Guess_ReadsTheExpressionFromTheClipsName(string name, AvatarExpression expected)
        {
            Assert.That(VrchatExpressionClips.Guess(name)?.Expression, Is.EqualTo(expected));
        }

        [TestCase("smile_off")]
        [TestCase("angry_off")]
        [TestCase("Wink_L")]
        [TestCase("Glasses_ON")]
        [TestCase("Doya_Face")]
        [TestCase("")]
        [TestCase(null)]
        public void Guess_LeavesOutClipsThatTurnOffOrShowNoStandardExpression(string name)
        {
            Assert.That(VrchatExpressionClips.Guess(name), Is.Null);
        }

        [Test]
        public void Candidates_PutTheBestWordFirst_ThenTheShorterName()
        {
            IReadOnlyDictionary<AvatarExpression, IReadOnlyList<string>> found =
                VrchatExpressionClips.Candidates(new[] { "Offended", "Upset", "angry2", "angry", "Smile", "smile_off", "Wink_L" });

            Assert.That(found[AvatarExpression.Angry], Is.EqualTo(new[] { "angry", "angry2", "Upset", "Offended" }));
            Assert.That(found[AvatarExpression.Happy], Is.EqualTo(new[] { "Smile" }));
            Assert.That(found.ContainsKey(AvatarExpression.Sad), Is.False);
        }

        [Test]
        public void ReadShapes_TakesTheBlendShapesAtTheFirstKey_AndNothingElse()
        {
            const string clip =
                "--- !u!74 &7400000\n" +
                "AnimationClip:\n" +
                "  m_Name: smile\n" +
                "  m_FloatCurves:\n" +
                "  - curve:\n" +
                "      m_Curve:\n" +
                "      - time: 0.5\n" +
                "        value: 10\n" +
                "      - time: 0\n" +
                "        value: 100\n" +
                "    attribute: blendShape.eye-smile\n" +
                "    path: Body\n" +
                "    classID: 137\n" +
                "  - curve:\n" +
                "      m_Curve:\n" +
                "      - time: 0\n" +
                "        value: 1\n" +
                "    attribute: m_IsActive\n" +
                "    path: Glasses\n" +
                "    classID: 1\n" +
                "  - curve:\n" +
                "      m_Curve: []\n" +
                "    attribute: blendShape.empty\n" +
                "    path: Body\n" +
                "    classID: 137\n";

            IReadOnlyList<ClipShape> shapes = VrchatExpressionClips.ReadShapes(clip, UnityYamlLimits.Default);

            Assert.That(shapes.Select(s => (s.Path, s.Shape, s.Value)), Is.EqualTo(new[] { ("Body", "eye-smile", 100f) }));
        }

        [Test]
        public void Mix_MovesEachShapeFromThePrefabsValueTowardItsTargets_Within0To100()
        {
            float[] baseValues = { 20f, 0f, 100f };

            // Expression 0 sets slot 0 to 80 and slot 2 to 100 (its prefab value); expression 1 sets slot 0 to 100.
            int[][] slots = { new[] { 0, 2 }, new[] { 0 } };
            float[][] targets = { new[] { 80f, 100f }, new[] { 100f } };
            var result = new float[3];

            VrchatAvatarExpressions.Mix(baseValues, slots, targets, new[] { 0.5f, 0f }, result);
            Assert.That(result, Is.EqualTo(new[] { 50f, 0f, 100f }));

            VrchatAvatarExpressions.Mix(baseValues, slots, targets, new[] { 1f, 1f }, result);
            Assert.That(result, Is.EqualTo(new[] { 100f, 0f, 100f }), "20 + 60 + 80, held at 100");

            VrchatAvatarExpressions.Mix(baseValues, slots, targets, new[] { 0f, 0f }, result);
            Assert.That(result, Is.EqualTo(baseValues), "no expression: the prefab's face");
        }

        [Test]
        public void Look_TurnsFromStraightTowardTheSides()
        {
            Quaternion straight = Quaternion.Euler(-90f, 0f, 0f);
            var look = new EyeLook(
                straight,
                straight * Quaternion.Euler(-10f, 0f, 0f),
                straight * Quaternion.Euler(8f, 0f, 0f),
                Quaternion.Euler(-90f, -20f, 0f),
                Quaternion.Euler(-90f, 30f, 0f));

            Assert.That(Quaternion.Angle(VrchatAvatarExpressions.Look(look, 0f, 0f), straight), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(VrchatAvatarExpressions.Look(look, 1f, 0f), look.Right), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(VrchatAvatarExpressions.Look(look, -1f, 0f), look.Left), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(VrchatAvatarExpressions.Look(look, 0f, 1f), look.Up), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(VrchatAvatarExpressions.Look(look, 0f, -0.5f), straight * Quaternion.Euler(4f, 0f, 0f)), Is.LessThan(0.01f));
        }

        [Test]
        public void HumanoidLook_TurnsTowardTheAvatarsRightAndUp_WithinUnitysEyeLimits()
        {
            Vector3 right = VrchatAvatarExpressions.HumanoidLook(1f, 0f) * Vector3.forward;
            Vector3 up = VrchatAvatarExpressions.HumanoidLook(0f, 1f) * Vector3.forward;
            Vector3 down = VrchatAvatarExpressions.HumanoidLook(0f, -1f) * Vector3.forward;

            Assert.That(Vector3.SignedAngle(Vector3.forward, right, Vector3.up), Is.EqualTo(20f).Within(0.01f), "+X is the avatar's right");
            Assert.That(up.y, Is.GreaterThan(0f));
            Assert.That(Vector3.Angle(Vector3.forward, up), Is.EqualTo(15f).Within(0.01f));
            Assert.That(Vector3.Angle(Vector3.forward, down), Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void ReadLook_ReadsEachDirection_AndAMissingOneIsStill()
        {
            YamlNode eyes = UnityYaml.ParseSingle(
                "customEyeLookSettings:\n" +
                "  eyesLookingStraight:\n" +
                "    left: {x: 0, y: 0, z: 0, w: 1}\n" +
                "  eyesLookingRight:\n" +
                "    left: {x: 0, y: 0.25881904, z: 0, w: 0.9659258}\n" +
                "    right: {x: 0, y: 0, z: 0, w: 0}\n",
                UnityYamlLimits.Default)["customEyeLookSettings"];

            EyeLook left = VrchatFaceSetup.ReadLook(eyes, "left");
            EyeLook right = VrchatFaceSetup.ReadLook(eyes, "right");

            Assert.That(Quaternion.Angle(left.Right, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(0.01f));
            Assert.That(left.IsStill, Is.False);
            Assert.That(right.IsStill, Is.True, "a zero rotation reads as no turn");
        }
    }
}
