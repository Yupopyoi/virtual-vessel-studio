using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UMT;
using UnityEngine;
using VirtualVessel.Avatar.Mmd;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The pure parts of reading MMD models (MMD model import detailed design 14).</summary>
    public sealed class MmdAvatarTests
    {
        [Test]
        public void IkThatTurnsARigBone_IsChosen_AndOtherIkIsNot()
        {
            var made = new List<GameObject>();
            MMDBoneTransform Bone(string name)
            {
                var o = new GameObject(name);
                made.Add(o);
                return o.AddComponent<MMDBoneTransform>();
            }

            try
            {
                MMDBoneTransform knee = Bone("ひざ");
                MMDBoneTransform sleeve = Bone("袖");
                MMDBoneTransform legIk = Bone("足ＩＫ");
                legIk.ik.links = new[] { new MMDBoneIKLinkData { bone = knee } };
                MMDBoneTransform sleeveIk = Bone("袖IK");
                sleeveIk.ik.links = new[] { new MMDBoneIKLinkData { bone = sleeve } };
                MMDBoneTransform plain = Bone("センター");

                IReadOnlyList<MMDBoneTransform> chosen = MmdAvatarModel.TurningRig(
                    new[] { legIk, sleeveIk, plain, null }, new HashSet<Transform> { knee.transform });

                Assert.That(chosen, Is.EqualTo(new[] { legIk }));
            }
            finally
            {
                made.ForEach(Object.DestroyImmediate);
            }
        }

        [Test]
        public void ConstraintsThatTakeNothing_AreChosen_AndOtherBonesAreNot()
        {
            var made = new List<GameObject>();
            MMDBoneTransform Bone(string name)
            {
                var o = new GameObject(name);
                made.Add(o);
                return o.AddComponent<MMDBoneTransform>();
            }

            try
            {
                MMDBoneTransform ankle = Bone("右足首");
                MMDBoneTransform toes = Bone("右つま先");
                toes.rotationConstraint = true;
                toes.constraintTarget = ankle;
                toes.constraintInfluence = 0f;
                MMDBoneTransform eye = Bone("右目");
                eye.rotationConstraint = true;
                eye.constraintTarget = Bone("両目");
                eye.constraintInfluence = 0.5f;
                MMDBoneTransform leg = Bone("右足D");
                leg.translationConstraint = true;
                leg.constraintInfluence = 1f;
                MMDBoneTransform plain = Bone("センター");

                IReadOnlyList<MMDBoneTransform> chosen = MmdAvatarModel.IdleConstraints(new[] { toes, eye, leg, plain, ankle, null });

                Assert.That(chosen, Is.EqualTo(new[] { toes, leg }), "A share of 0, or no bone to follow, takes nothing.");
            }
            finally
            {
                made.ForEach(Object.DestroyImmediate);
            }
        }

        [Test]
        public void TheFullModel_IsChosenOverTheLightOne_AndReadmesAreTerms()
        {
            MmdPackageContents contents = MmdPackage.Describe(new[]
            {
                "Gene/Gene_light.pmx", "Gene/Gene.pmx", "Gene/tex/face.png", "Gene/README.md", "Gene/motion/a.vmd", "利用規約.txt",
            });

            Assert.That(contents.Model, Is.EqualTo("Gene/Gene.pmx"));
            Assert.That(contents.Models, Has.Count.EqualTo(2));
            Assert.That(contents.TermsFiles, Is.EquivalentTo(new[] { "README.md", "利用規約.txt" }));
            Assert.That(MmdPackage.Describe(new[] { "a.png" }).Model, Is.Null);
        }

        [Test]
        public void ZipNames_AreDecodedAsShiftJis_WhenTheyAreNotUtf8()
        {
            // "モデル.pmx" in Shift_JIS, as read through Latin-1.
            byte[] shiftJis = { 0x83, 0x82, 0x83, 0x66, 0x83, 0x8B, 0x2E, 0x70, 0x6D, 0x78 };
            string latin1 = new string(shiftJis.Select(b => (char)b).ToArray());
            Assert.That(MmdPackage.DecodeName(latin1), Is.EqualTo("モデル.pmx"));

            byte[] utf8 = System.Text.Encoding.UTF8.GetBytes("モデル.pmx");
            Assert.That(MmdPackage.DecodeName(new string(utf8.Select(b => (char)b).ToArray())), Is.EqualTo("モデル.pmx"));
            Assert.That(MmdPackage.DecodeName("モデル.pmx"), Is.EqualTo("モデル.pmx"), "Already decoded as UTF-8 by the zip.");
            Assert.That(MmdPackage.DecodeName("tex/a.png"), Is.EqualTo("tex/a.png"));
        }

        [Test]
        public void ZipNames_ThatLeaveTheFolder_AreSkipped()
        {
            string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mmd-test"));
            Assert.That(MmdPackage.TargetPath(root, "../evil.dll"), Is.Null);
            Assert.That(MmdPackage.TargetPath(root, "a/../../evil.dll"), Is.Null);
            Assert.That(MmdPackage.TargetPath(root, "C:/Windows/evil.dll"), Is.Null);
            Assert.That(MmdPackage.TargetPath(root, "tex/a.png"), Is.EqualTo(Path.Combine(root, "tex", "a.png")));
        }

        [Test]
        public void TheArms_TurnOutToTheSides_ForTheTPose()
        {
            // An A pose: the arms 40 degrees down, bones with no rotation of their own, as PMX bones are.
            Vector3 down = Quaternion.Euler(0, 0, 40) * Vector3.left;
            var positions = new Dictionary<AvatarBone, Vector3>
            {
                [AvatarBone.LeftUpperArm] = new Vector3(-0.2f, 1.4f, 0),
                [AvatarBone.LeftLowerArm] = new Vector3(-0.2f, 1.4f, 0) + (down * 0.25f),
                [AvatarBone.LeftHand] = new Vector3(-0.2f, 1.4f, 0) + (down * 0.5f),
                [AvatarBone.LeftMiddleProximal] = new Vector3(-0.2f, 1.4f, 0) + (down * 0.58f),
            };
            var rotations = positions.Keys.ToDictionary(b => b, _ => Quaternion.identity);
            rotations[AvatarBone.LeftIndexProximal] = Quaternion.identity;

            Dictionary<AvatarBone, Quaternion> reference = MmdReferencePose.Arms(rotations, positions);

            foreach (AvatarBone bone in new[] { AvatarBone.LeftUpperArm, AvatarBone.LeftLowerArm, AvatarBone.LeftHand, AvatarBone.LeftIndexProximal })
            {
                Vector3 pointed = reference[bone] * down;
                Assert.That(Vector3.Angle(pointed, Vector3.left), Is.LessThan(0.01f), $"{bone} points out to the side.");
            }

            Assert.That(reference.ContainsKey(AvatarBone.RightUpperArm), Is.False, "A side without its bones is left out.");
        }

        [Test]
        public void Expressions_FindTheFirstNameThatExists_AnyCase()
        {
            string[] shapes = { "Blink", "wink", "aa" };
            Assert.That(MmdExpressions.FirstShape(shapes, new[] { "winkLeft", "wink" }), Is.EqualTo(1));
            Assert.That(MmdExpressions.FirstShape(shapes, new[] { "blink" }), Is.EqualTo(0));
            Assert.That(MmdExpressions.FirstShape(shapes, new[] { "happy" }), Is.EqualTo(-1));
        }

        [Test]
        public void EachEye_IsFound_HoweverTheModelSpellsItsWink()
        {
            // As the PMX reader names ウインク and ウインク右, the spelling of the model that winked with both eyes.
            string[] shapes = { "blink", "wink0", "winkRight0", "aa" };
            Assert.That(MmdExpressions.FirstShape(shapes, MmdExpressions.NamesOf(AvatarExpression.BlinkLeft)), Is.EqualTo(1));
            Assert.That(MmdExpressions.FirstShape(shapes, MmdExpressions.NamesOf(AvatarExpression.BlinkRight)), Is.EqualTo(2));
            string[] halfWidth = { "wink2", "winkRight1" };
            Assert.That(MmdExpressions.FirstShape(halfWidth, MmdExpressions.NamesOf(AvatarExpression.BlinkLeft)), Is.EqualTo(0));
            Assert.That(MmdExpressions.FirstShape(halfWidth, MmdExpressions.NamesOf(AvatarExpression.BlinkRight)), Is.EqualTo(1));
        }

        [Test]
        public void TheEyes_TurnWithTheHead_AndLookFromIt()
        {
            Quaternion headRest = Quaternion.Euler(5, 0, 0);
            Quaternion eyeRest = Quaternion.Euler(0, 0, 3);
            Quaternion turned = Quaternion.Euler(0, 30, 0) * headRest;
            Quaternion look = Quaternion.Euler(0, 10, 0);

            Quaternion still = MmdExpressions.EyeRotation(turned, headRest, Quaternion.identity, eyeRest);
            Assert.That(Quaternion.Angle(still, Quaternion.Euler(0, 30, 0) * eyeRest), Is.LessThan(0.01f), "Without a look the eye keeps its place on the turned head.");

            Quaternion atRest = MmdExpressions.EyeRotation(headRest, headRest, look, eyeRest);
            Assert.That(Quaternion.Angle(atRest, look * eyeRest), Is.LessThan(0.01f));

            Quaternion both = MmdExpressions.EyeRotation(turned, headRest, look, eyeRest);
            Assert.That(Quaternion.Angle(both, Quaternion.Euler(0, 40, 0) * eyeRest), Is.LessThan(0.01f), "The look adds to the head's turn.");
        }

        [Test]
        public void TheBoneForBothEyes_IsTheOneBothEyesTakeTheirTurnFrom()
        {
            // Head, 両目, 左目, 右目, as in the test models: each eye takes 0.15 of 両目's rotation.
            PMXBone Eye(int source) => new PMXBone
            {
                parentBoneIndex = 0,
                flags = PMXBone.Flags.Rotatable | PMXBone.Flags.RotationConstraint,
                constraintTargetIndex = source,
                constraintInfluence = 0.15f,
            };

            var bones = new[] { new PMXBone { parentBoneIndex = -1 }, new PMXBone { parentBoneIndex = 0 }, Eye(1), Eye(1) };
            Assert.That(MmdAvatarLoader.BothEyesBone(bones, 2, 3), Is.EqualTo(1));

            bones[3] = new PMXBone { parentBoneIndex = 0, flags = PMXBone.Flags.Rotatable, constraintTargetIndex = -1 };
            Assert.That(MmdAvatarLoader.BothEyesBone(bones, 2, 3), Is.EqualTo(-1), "Only one eye follows it.");
            Assert.That(MmdAvatarLoader.BothEyesBone(bones, -1, 3), Is.EqualTo(-1), "An eye that is not a PMX bone.");
        }

        [Test]
        public void TheBoneForBothEyes_TurnsOnlySoFarThatTheEyesStayInTheirRange()
        {
            float small = MmdExpressions.BothEyesTurn(MmdExpressions.LookYawDegrees, MmdExpressions.BothEyesYawDegrees, 0.15f);
            Assert.That(small, Is.EqualTo(MmdExpressions.BothEyesYawDegrees), "A small share keeps today's turn.");

            float whole = MmdExpressions.BothEyesTurn(MmdExpressions.LookYawDegrees, MmdExpressions.BothEyesYawDegrees, 1f);
            Assert.That(whole, Is.EqualTo(MmdExpressions.LookYawDegrees), "Eyes that take the whole turn turn as far as eyes alone.");

            float half = MmdExpressions.BothEyesTurn(MmdExpressions.LookPitchDegrees, MmdExpressions.BothEyesPitchDegrees, 0.5f);
            Assert.That(half * 0.5f, Is.EqualTo(MmdExpressions.LookPitchDegrees).Within(1e-4f));

            Assert.That(MmdExpressions.BothEyesTurn(12f, 50f, 0f), Is.EqualTo(50f), "An unknown share.");
        }

        [Test]
        public void TheEyesShare_IsTheMeanOfTheirGrants()
        {
            var bones = new[]
            {
                new PMXBone { constraintInfluence = 1f },
                new PMXBone { constraintInfluence = 0.5f },
            };
            Assert.That(MmdAvatarLoader.EyesShare(bones, 0, 1), Is.EqualTo(0.75f));
        }

        [Test]
        public void OnlyMaterialsWithAToon_AreShaded()
        {
            Assert.That(MmdMaterials.HasToon(new PMXMaterial { toonTextureReferenceFlag = false, toonTextureIndex = -1, builtinToonIndex = -1 }, 5), Is.False, "No toon: MMD's white toon.");
            Assert.That(MmdMaterials.HasToon(new PMXMaterial { toonTextureReferenceFlag = true, toonTextureIndex = -1, builtinToonIndex = 2 }, 5), Is.True, "A shared toon.");
            Assert.That(MmdMaterials.HasToon(new PMXMaterial { toonTextureReferenceFlag = false, toonTextureIndex = 3, builtinToonIndex = -1 }, 5), Is.True, "The model's own toon.");
            Assert.That(MmdMaterials.HasToon(new PMXMaterial { toonTextureReferenceFlag = false, toonTextureIndex = 7, builtinToonIndex = -1 }, 5), Is.False, "A toon index past the textures.");
        }

        [Test]
        public void TheToonsShadow_IsItsBottomRow_Averaged()
        {
            Color shadow = MmdMaterials.ToonShadowColor(new[] { new Color(0.8f, 0.6f, 1f, 0.5f), new Color(1f, 0.8f, 1f, 0f) });
            AssertColor(shadow, new Color(0.9f, 0.7f, 1f, 1f), "Averaged, and opaque whatever the toon's alpha.");
            Assert.That(MmdMaterials.ToonShadowColor(System.Array.Empty<Color>()), Is.EqualTo(Color.white), "No row: no shadow.");
        }

        [Test]
        public void Materials_TakeTheirToonsShadow_OrLoseIt_WithoutAToon()
        {
            Shader shader = Shader.Find("_lil/lilToonMulti");
            Assume.That(shader, Is.Not.Null, "lilToon's multi shader is installed.");

            var toon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var grey = new Color(0.4f, 0.4f, 0.4f, 1f);
            var toonShadow = new Color(0.8f, 0.7f, 0.9f, 1f);
            var materials = new[] { new Material(shader), new Material(shader), new Material(shader) };
            try
            {
                // Row 0 is the bottom of the image in Unity: the toon's shadow end.
                toon.SetPixels(new[] { toonShadow, toonShadow, Color.white, Color.white });
                toon.Apply();
                foreach (Material material in materials)
                {
                    material.SetFloat("_UseShadow", 1f);
                    material.SetColor("_ShadowColor", grey);
                    material.SetColor("_ShadowBorderColor", grey);
                }

                var pmx = new[]
                {
                    new PMXMaterial { toonTextureReferenceFlag = false, toonTextureIndex = -1, builtinToonIndex = -1 },
                    new PMXMaterial { toonTextureReferenceFlag = false, toonTextureIndex = 0, builtinToonIndex = -1 },
                    new PMXMaterial { toonTextureReferenceFlag = true, toonTextureIndex = -1, builtinToonIndex = 3 },
                };

                MmdMaterials.ShadeAsToons(pmx, new[] { toon }, materials);

                Assert.That(materials[0].GetFloat("_UseShadow"), Is.EqualTo(0f), "No toon: MMD's white toon.");
                Assert.That(materials[1].GetFloat("_UseShadow"), Is.EqualTo(1f));
                AssertColor(materials[1].GetColor("_ShadowColor"), toonShadow, "The toon's bottom row.");
                AssertColor(materials[1].GetColor("_ShadowBorderColor"), toonShadow, "The border matches the shadow.");
                AssertColor(materials[2].GetColor("_ShadowColor"), grey, "A shared toon ships with MMD; the reader's shadow stays.");
            }
            finally
            {
                Object.DestroyImmediate(toon);
                foreach (Material material in materials)
                {
                    Object.DestroyImmediate(material);
                }
            }
        }

        private static void AssertColor(Color actual, Color expected, string message)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1f / 255f), message);
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1f / 255f), message);
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(1f / 255f), message);
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(1f / 255f), message);
        }

        [Test]
        public void TheReport_ListsWhatTheModelCanUse()
        {
            var expressions = new FakeExpressions(AvatarExpression.Blink, AvatarExpression.Aa, AvatarExpression.Ih, AvatarExpression.Happy);
            AvatarImportReport report = MmdReport.Build(51, expressions, eyes: true, swaying: 40, materials: 13, missingTextures: 1);

            Assert.That(report.Readable.Select(f => (f.Topic, f.Count)), Is.EqualTo(new[]
            {
                (AvatarImportTopic.HumanBones, 51), (AvatarImportTopic.MouthShapes, 2), (AvatarImportTopic.Blink, 1), (AvatarImportTopic.EyeBones, 1),
                (AvatarImportTopic.ExpressionClips, 1), (AvatarImportTopic.SecondaryMotion, 40), (AvatarImportTopic.MaterialsClose, 13),
            }));
            Assert.That(report.Unreadable.Select(f => (f.Topic, f.Count)), Is.EqualTo(new[] { (AvatarImportTopic.UnreadableTextures, 1) }));

            AvatarImportReport bare = MmdReport.Build(20, new FakeExpressions(), eyes: false, swaying: 0, materials: 0, missingTextures: 0);
            Assert.That(bare.Readable.Select(f => f.Topic), Is.EqualTo(new[] { AvatarImportTopic.HumanBones }));
            Assert.That(bare.Unreadable.Select(f => f.Topic), Is.EqualTo(new[] { AvatarImportTopic.MouthNotShapes }));
        }

        [Test]
        public void WithoutAWaistBone_TheBoneCarryingTheUpperBodyAndLegs_IsTheHips()
        {
            var root = new GameObject("root");
            try
            {
                Transform center = Child(root.transform, "センター");
                Transform groove = Child(center, "グルーブ");
                Transform upper = Child(groove, "上半身");
                Transform lower = Child(groove, "下半身");
                Transform leg = Child(lower, "左足");

                Assert.That(MmdAvatarLoader.CommonParent(upper, leg, root.transform), Is.SameAs(groove));
                Assert.That(MmdAvatarLoader.CommonParent(center, leg, root.transform), Is.Null, "Nothing below the root carries both.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AZip_IsCheckedByItsMagic()
        {
            var extensions = new[] { ".vrm", ".unitypackage", ".zip" };
            Assert.That(AvatarFileCheck.Check(".zip", 100, new byte[] { 0x50, 0x4B, 0x03, 0x04 }, extensions), Is.EqualTo(AvatarProblem.None));
            Assert.That(AvatarFileCheck.Check(".zip", 100, new byte[] { 0x67, 0x6C, 0x54, 0x46 }, extensions), Is.EqualTo(AvatarProblem.NotVrm));
        }

        private sealed class FakeExpressions : IAvatarExpressions
        {
            private readonly HashSet<AvatarExpression> _has;

            public FakeExpressions(params AvatarExpression[] has)
            {
                _has = new HashSet<AvatarExpression>(has);
            }

            public IReadOnlyList<string> CustomNames { get; } = new string[0];

            public bool Has(AvatarExpression expression)
            {
                return _has.Contains(expression);
            }

            public void SetWeight(AvatarExpression expression, float weight)
            {
            }

            public void SetLook(float yaw, float pitch)
            {
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }
    }
}
