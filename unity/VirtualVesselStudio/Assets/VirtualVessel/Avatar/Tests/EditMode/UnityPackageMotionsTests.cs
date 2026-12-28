using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using VirtualVessel.Avatar.Vrm;
using static VirtualVessel.Avatar.Tests.TestPackages;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The humanoid animations of a unitypackage turned into motions (avatar detailed design 7.12).</summary>
    public sealed class UnityPackageMotionsTests
    {
        private const string ModelGuid = "b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2";
        private const string TermsGuid = "c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3";
        private const float AngleTolerance = 0.5f;

        // The test rig's bones in meters, as Unity keeps a T pose in the .meta: no turn, arms level. The parents
        // are left empty, as older packages leave them, so the tree has to come from the file.
        private static readonly (string Name, string Human, Vector3 Position)[] s_bones =
        {
            ("Hips", "Hips", new Vector3(0f, 1f, 0f)),
            ("Spine", "Spine", new Vector3(0f, 0.1f, 0f)),
            ("Chest", "Chest", new Vector3(0f, 0.15f, 0f)),
            ("Neck", "Neck", new Vector3(0f, 0.2f, 0f)),
            ("Head", "Head", new Vector3(0f, 0.1f, 0f)),
            ("Hair", "Jaw", new Vector3(0f, 0.05f, 0f)),
            ("UpperArm.L", "LeftUpperArm", new Vector3(-0.05f, 0.15f, 0f)),
            ("LowerArm.L", "LeftLowerArm", new Vector3(-0.25f, 0f, 0f)),
            ("Hand.L", "LeftHand", new Vector3(-0.25f, 0f, 0f)),
            ("UpperArm.R", "RightUpperArm", new Vector3(0.05f, 0.15f, 0f)),
            ("LowerArm.R", "RightLowerArm", new Vector3(0.25f, 0f, 0f)),
            ("Hand.R", "RightHand", new Vector3(0.25f, 0f, 0f)),
        };

        private string _folder;

        private static string Fbx => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "tests", "samples", "fbx", "test-rig-yup-cm.fbx"));

        private string Cache => Path.Combine(_folder, "cache");

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-package-motions-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        private static string ModelMeta(int animationType = 3, string clips = null)
        {
            var text = new StringBuilder();
            text.Append("guid: ").Append(ModelGuid).Append('\n');
            text.Append("ModelImporter:\n");
            text.Append("  meshes:\n    globalScale: 1\n    useFileScale: 1\n");
            if (clips != null)
            {
                text.Append("  animations:\n    clipAnimations:\n").Append(clips);
            }

            text.Append("  humanDescription:\n    human:\n");
            foreach ((string name, string human, Vector3 _) in s_bones)
            {
                text.Append("    - boneName: ").Append(name).Append("\n      humanName: ").Append(human).Append('\n');
            }

            text.Append("    skeleton:\n    - name: test-rig(Clone)\n      parentName: \n");
            foreach ((string name, string _, Vector3 p) in s_bones)
            {
                text.Append("    - name: ").Append(name).Append("\n      parentName: \n");
                text.Append("      position: {x: ").Append(p.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                    .Append(", y: ").Append(p.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                    .Append(", z: ").Append(p.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append("}\n");
                text.Append("      rotation: {x: 0, y: 0, z: 0, w: 1}\n");
            }

            text.Append("  animationType: ").Append(animationType).Append('\n');
            return text.ToString();
        }

        private static string Clip(string name, int first, int last)
        {
            return "    - serializedVersion: 16\n      name: " + name + "\n      takeName: Take 001\n      firstFrame: " + first + "\n      lastFrame: " + last + "\n      loopTime: 1\n";
        }

        private string WritePackage(string meta, params Entry[] more)
        {
            var entries = new List<Entry>();
            entries.AddRange(Asset(ModelGuid, "Assets/Motions/test-rig.fbx", meta, File.ReadAllBytes(Fbx)));
            entries.AddRange(more);
            string path = Path.Combine(_folder, "motions.unitypackage");
            File.WriteAllBytes(path, Package(entries));
            return path;
        }

        private sealed class KeepingWriter : IMotionWriter
        {
            public List<MotionTracks> Written { get; } = new List<MotionTracks>();

            public byte[] Write(MotionTracks tracks)
            {
                Written.Add(tracks);
                return new byte[] { (byte)Written.Count };
            }
        }

        private static float TurnOf(MotionTracks tracks, int frame, AvatarBone bone)
        {
            return Quaternion.Angle(Quaternion.identity, tracks.Rotations[frame][tracks.IndexOf(bone)]);
        }

        [Test]
        public void Open_PackageWithoutClips_GivesTheTakeTurnedFromTheReferencePose()
        {
            var writer = new KeepingWriter();
            MotionSource source = new UnityPackageMotions(writer, Cache).Open(WritePackage(ModelMeta()), CancellationToken.None);

            Assert.That(source.Motions.Select(m => m.Name), Is.EqualTo(new[] { "test-rig.vrma" }));
            MotionTracks tracks = writer.Written.Single();
            Assert.That(tracks.FrameCount, Is.EqualTo(31));

            // The file's arm starts 30 degrees down from the level T pose and turns to 60 degrees up over the
            // second; the forearm, not turned in the file, follows it.
            Assert.That(TurnOf(tracks, 0, AvatarBone.LeftUpperArm), Is.EqualTo(30f).Within(AngleTolerance));
            Assert.That(TurnOf(tracks, 15, AvatarBone.LeftUpperArm), Is.EqualTo(15f).Within(AngleTolerance));
            Assert.That(TurnOf(tracks, 30, AvatarBone.LeftUpperArm), Is.EqualTo(60f).Within(AngleTolerance));
            Assert.That(TurnOf(tracks, 30, AvatarBone.LeftLowerArm), Is.EqualTo(60f).Within(AngleTolerance));
            Assert.That(TurnOf(tracks, 30, AvatarBone.Spine), Is.EqualTo(0f).Within(AngleTolerance));

            // The rest is the .meta's T pose placed along the file's tree; the hips rise 10 cm over the second.
            Assert.That(tracks.RestPositions[tracks.IndexOf(AvatarBone.Hips)].y, Is.EqualTo(1f).Within(0.001f));
            Assert.That(tracks.RestPositions[tracks.IndexOf(AvatarBone.LeftHand)].y, Is.EqualTo(1.4f).Within(0.001f));
            Assert.That(tracks.Hips[15].y, Is.EqualTo(1.05f).Within(0.002f));
            Assert.That(tracks.IndexOf(AvatarBone.Jaw), Is.LessThan(0), "The jaw is the face's.");
        }

        [Test]
        public void Open_ClipsShorterThanASecond_AreLeftOut()
        {
            var writer = new KeepingWriter();
            string meta = ModelMeta(clips: Clip("Pose", 0, 2) + Clip("Raise", 15, 30) + Clip("Whole", 0, 30));
            MotionSource source = new UnityPackageMotions(writer, Cache).Open(WritePackage(meta), CancellationToken.None);

            Assert.That(source.Motions.Select(m => m.Name), Is.EqualTo(new[] { "Whole.vrma" }));
        }

        [Test]
        public void Open_ClipStartingLater_StartsAtItsFirstFrame()
        {
            var writer = new KeepingWriter();
            UnityPackageMotions motions = new UnityPackageMotions(writer, Cache);
            var settings = ModelImporterSettings.Parse(UnityYaml.ParseSingle(ModelMeta(clips: Clip("Late", 15, 45)), UnityYamlLimits.Default));

            List<MotionFile> files = motions.Convert(File.ReadAllBytes(Fbx), "test-rig", settings, 10, CancellationToken.None);

            Assert.That(files, Has.Count.EqualTo(1));
            Assert.That(TurnOf(writer.Written.Single(), 0, AvatarBone.LeftUpperArm), Is.EqualTo(15f).Within(AngleTolerance));
        }

        [Test]
        public void Open_ModelNotSetUpAsHumanoid_GivesNoMotions()
        {
            MotionSource source = new UnityPackageMotions(new KeepingWriter(), Cache).Open(WritePackage(ModelMeta(animationType: 2)), CancellationToken.None);

            Assert.That(source.Motions, Is.Empty);
        }

        [Test]
        public void Open_PassesThePackagePathsForTheTermsAndDeletesTheExtractedFiles()
        {
            IReadOnlyList<string> seen = null;
            var motions = new UnityPackageMotions(new KeepingWriter(), Cache, paths =>
            {
                seen = paths;
                return paths.Where(p => p.Contains("License")).Select(Path.GetFileName).ToList();
            });
            Entry[] terms = Asset(TermsGuid, "Assets/License/License.txt", "guid: " + TermsGuid, "Terms").ToArray();

            MotionSource source = motions.Open(WritePackage(ModelMeta(), terms), CancellationToken.None);

            Assert.That(seen, Is.EquivalentTo(new[] { "Assets/Motions/test-rig.fbx", "Assets/License/License.txt" }));
            Assert.That(source.TermsFiles, Is.EqualTo(new[] { "License.txt" }));
            Assert.That(Directory.Exists(Cache) ? Directory.GetFileSystemEntries(Cache) : Array.Empty<string>(), Is.Empty);
        }

        [Test]
        public void Open_FileThatIsNotAPackage_IsUnreadable()
        {
            string path = Path.Combine(_folder, "broken.unitypackage");
            File.WriteAllText(path, "This is not a package.");

            Assert.Throws<MotionFormatException>(() => new UnityPackageMotions(new KeepingWriter(), Cache).Open(path, CancellationToken.None));
        }

        [Test]
        public void Open_WithTheVrmAnimationWriter_GivesAMotionThatReadsBack()
        {
            MotionSource source = new UnityPackageMotions(new VrmaMotionWriter(), Cache).Open(WritePackage(ModelMeta()), CancellationToken.None);

            HumanMotion motion = VrmaMotionReader.Read(source.Motions.Single().Bytes);

            Assert.That(motion.Bones.Contains(AvatarBone.LeftUpperArm), Is.True);
            Assert.That(motion.Bones.Contains(AvatarBone.Jaw), Is.False);
        }

        [Test]
        public void BoneNodes_MapsHumanNamesToTheFirstNodeOfTheNameAndLeavesTheFaceOut()
        {
            var mapping = new[]
            {
                new HumanBoneMapping("Root", "Hips"),
                new HumanBoneMapping("Eye", "LeftEye"),
                new HumanBoneMapping("Arm", "LeftUpperArm"),
                new HumanBoneMapping("Missing", "Spine"),
                new HumanBoneMapping("Arm", "Unknown"),
            };

            IReadOnlyList<(AvatarBone Bone, int Node)> bones = UnityPackageMotions.BoneNodes(mapping, new[] { "Root", "Arm", "Eye", "Arm" });

            Assert.That(bones, Is.EqualTo(new[] { (AvatarBone.Hips, 0), (AvatarBone.LeftUpperArm, 1) }));
        }

        [Test]
        public void ClipsOf_WithoutClipsGivesAClipPerTakeNamedAfterTheFile_AndAFileOfOneTakeServesAnyTakeName()
        {
            var takes = new[] { new FbxTake("A", -1.0 / 30.0, 2.0), new FbxTake("B", 0.0, 1.0) };

            IReadOnlyList<(ModelClip Clip, int Take)> perTake = UnityPackageMotions.ClipsOf(Array.Empty<ModelClip>(), takes, 30.0, "Dance");
            IReadOnlyList<(ModelClip Clip, int Take)> named = UnityPackageMotions.ClipsOf(
                new[] { new ModelClip("Wave", "Other", 1f, 60f, true) }, takes.Take(1).ToList(), 30.0, "Dance");

            Assert.That(perTake.Select(c => (c.Clip.Name, c.Take, c.Clip.FirstFrame, c.Clip.LastFrame)), Is.EqualTo(new[] { ("Dance A", 0, -1f, 60f), ("Dance B", 1, 0f, 30f) }));
            Assert.That(named.Select(c => (c.Clip.Name, c.Take)), Is.EqualTo(new[] { ("Wave", 0) }));
        }
    }
}
