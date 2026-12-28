using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Mmd;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Reading MMD motions (VMD) into poses (avatar detailed design 7.12).</summary>
    public sealed class VmdMotionTests
    {
        // CP932 names, as MMD writes them.
        private static readonly byte[] s_leftArm = { 0x8D, 0xB6, 0x98, 0x72 };
        private static readonly byte[] s_center = { 0x83, 0x5A, 0x83, 0x93, 0x83, 0x5E, 0x81, 0x5B };
        private static readonly byte[] s_leftLegIk = { 0x8D, 0xB6, 0x91, 0xAB, 0x82, 0x68, 0x82, 0x6A };
        private static readonly byte[] s_blink = { 0x82, 0xDC, 0x82, 0xCE, 0x82, 0xBD, 0x82, 0xAB };

        [Test]
        public void FileFromMmd_IsReadIntoPoses_InUnitySpaceAndMeters()
        {
            float half = 0.5f * VmdConversion.ArmDownDegrees * Mathf.Deg2Rad;

            // MMD's left arm raised by its A-pose angle, about MMD's own Z.
            var raised = new Quaternion(0f, 0f, Mathf.Sin(half), Mathf.Cos(half));
            var file = new VmdWriter();
            file.Bone(s_leftArm, 0, Vector3.zero, Quaternion.identity);
            file.Bone(s_leftArm, 30, Vector3.zero, raised);
            file.Bone(s_center, 0, new Vector3(1f, 2f, 3f), Quaternion.identity);
            file.Bone(s_leftLegIk, 0, new Vector3(0f, 1f, 0f), Quaternion.identity);
            file.Morph(s_blink, 0, 0f);
            file.Morph(s_blink, 30, 1f);
            file.LeftIkOffFrom(15);

            HumanMotion motion = VmdMotionReader.Read(file.Bytes());

            Assert.That(motion.FrameCount, Is.EqualTo(31));
            Assert.That(motion.HasFace, Is.True);
            HumanPose first = motion.Frame(0);
            HumanPose last = motion.Frame(30);
            Assert.That(Quaternion.Angle(first.Rotations[(int)AvatarBone.LeftUpperArm], AvatarRestPose.UpperArm(true, VmdConversion.ArmDownDegrees)), Is.LessThan(0.1f), "An arm without a turn stands as in MMD's own pose.");
            Assert.That(Quaternion.Angle(last.Rotations[(int)AvatarBone.LeftUpperArm], Quaternion.identity), Is.LessThan(0.1f), "Raised by that angle, the arm is level as in the reference pose.");
            Assert.That(Vector3.Distance(first.Hips, new Vector3(-0.08f, 0.16f, -0.24f)), Is.LessThan(1e-5f), "X and Z reversed, 8 cm a unit.");
            Assert.That(Vector3.Distance(first.LeftAnkle, new Vector3(0f, 0.08f, 0f)), Is.LessThan(1e-5f));
            Assert.That(motion.Frame(15).Face[(int)FaceShape.EyeBlinkLeft], Is.EqualTo(0.5f).Within(1e-4f), "Morphs change linearly.");
            Assert.That(last.Face[(int)FaceShape.EyeBlinkRight], Is.EqualTo(1f).Within(1e-4f));
            Assert.That(motion.Frame(14).LeftReach, Is.EqualTo(1f));
            Assert.That(motion.Frame(15).LeftReach, Is.EqualTo(0f), "The leg IK turned off from its key on.");
            Assert.That(motion.Frame(30).RightReach, Is.EqualTo(1f));
        }

        [Test]
        public void FileThatIsNotAMotion_IsRefused()
        {
            Assert.Throws<MotionFormatException>(() => VmdMotionReader.SafeLength(new byte[10]));
            byte[] other = new VmdWriter().Bytes();
            other[0] = (byte)'X';
            Assert.Throws<MotionFormatException>(() => VmdMotionReader.SafeLength(other));
        }

        [Test]
        public void ForgedKeyCount_IsRefused_BeforeAnythingIsMade()
        {
            var file = new VmdWriter();
            file.Bone(s_center, 0, Vector3.zero, Quaternion.identity);
            byte[] bytes = file.Bytes();

            // The bone count right after the header claims far more keys than the file holds.
            BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, 50);

            Assert.Throws<MotionFormatException>(() => VmdMotionReader.Read(bytes));
        }

        [Test]
        public void ForgedCountInAnOptionalSection_LeavesItOut_AndTheMotionIsStillRead()
        {
            var file = new VmdWriter();
            file.Bone(s_center, 0, Vector3.one, Quaternion.identity);
            file.LeftIkOffFrom(0);
            file.CameraCount = uint.MaxValue;
            byte[] bytes = file.Bytes();

            int length = VmdMotionReader.SafeLength(bytes);
            HumanMotion motion = VmdMotionReader.Read(bytes);

            Assert.That(length, Is.EqualTo(50 + 4 + 111 + 4), "Up to the end of the morph keys.");
            Assert.That(motion.Frame(0).LeftReach, Is.EqualTo(1f), "The show/IK keys after the bad section are left out.");
        }

        [Test]
        public void FileThatMovesNoKnownBone_IsNotABodysMotion()
        {
            var face = new VmdWriter();
            face.Morph(s_blink, 0, 1f);
            var body = new VmdWriter();
            body.Bone(s_leftArm, 0, Vector3.zero, Quaternion.identity);

            Assert.That(VmdMotionReader.Check(face.Bytes()), Is.Not.Null, "A face's motion alone.");
            Assert.That(VmdMotionReader.Check(new VmdWriter().Bytes()), Is.Not.Null, "A camera's motion has no bone keys.");
            Assert.That(VmdMotionReader.Check(body.Bytes()), Is.Null);
            Assert.That(VmdMotionReader.Check(new byte[] { 1, 2, 3 }), Is.Not.Null);
        }

        [Test]
        public void Zip_GivesItsMotions_AndTheNamesOfItsTerms()
        {
            string folder = Path.Combine(Path.GetTempPath(), "vv-vmd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var body = new VmdWriter();
                body.Bone(s_leftArm, 0, Vector3.zero, Quaternion.identity);
                string zipPath = Path.Combine(folder, "dance.zip");
                using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    Put(zip, "dance/motion.vmd", body.Bytes());
                    Put(zip, "dance/camera.vmd", new VmdWriter().Bytes());
                    Put(zip, "dance/readme.txt", new byte[] { 0x41 });
                    Put(zip, "dance/stage.pmx", new byte[] { 0x41 });
                }

                var files = new MotionFiles(new IMotionFormat[] { new VmdMotionFormat() }, VmdMotionFormat.DecodeZipName, VmdMotionFormat.TermsFiles);
                MotionSource source = files.Open(zipPath, CancellationToken.None);

                Assert.That(source.Motions.Select(m => m.Name), Is.EquivalentTo(new[] { "motion.vmd", "camera.vmd" }));
                Assert.That(source.TermsFiles, Is.EqualTo(new[] { "readme.txt" }));
                Assert.That(source.Motions.First(m => m.Name == "motion.vmd").Bytes, Is.EqualTo(body.Bytes()));
                Assert.Throws<MotionFormatException>(() => files.Open(Path.Combine(folder, "song.mp3"), CancellationToken.None));
                Assert.That(files.ExtensionFor(body.Bytes()), Is.EqualTo(".vmd"));
                Assert.That(files.ExtensionFor(new byte[] { 1, 2, 3 }), Is.Null);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void NamesWithFullWidthLetters_AreRead_AndOthersAreNot()
        {
            Assert.That(MmdBoneNames.TryParse("右足ＩＫ", out MmdBone ik), Is.True);
            Assert.That(ik, Is.EqualTo(MmdBone.RightLegIk));
            Assert.That(MmdBoneNames.TryParse("左人指１", out MmdBone index), Is.True);
            Assert.That(index, Is.EqualTo(MmdBone.LeftIndex1));
            Assert.That(MmdBoneNames.TryParse("上半身２", out MmdBone chest), Is.True);
            Assert.That(chest, Is.EqualTo(MmdBone.Chest));
            Assert.That(MmdBoneNames.TryParse("右ひじ", out MmdBone elbow), Is.True);
            Assert.That(elbow, Is.EqualTo(MmdBone.RightLowerArm));
            Assert.That(MmdBoneNames.TryParse("袖", out _), Is.False);
        }

        [Test]
        public void Curve_IsPlayedAsMmdDoes()
        {
            Assert.That(VmdCurve.Linear.Evaluate(0.3f), Is.EqualTo(0.3f).Within(0.01f));
            var easeInOut = new VmdCurve(0.5f, 0f, 0.5f, 1f);
            Assert.That(easeInOut.Evaluate(0.5f), Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(easeInOut.Evaluate(0.2f), Is.LessThan(0.15f));
            Assert.That(easeInOut.Evaluate(1f), Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void KeysBetween_FollowTheLaterKeysCurve()
        {
            var slowStart = new VmdCurve(1f, 0f, 1f, 0f);
            var track = new List<VmdBoneKey>
            {
                Key(MmdBone.Center, 0, Vector3.zero, VmdCurve.Linear),
                Key(MmdBone.Center, 30, Vector3.up, slowStart),
            };

            (Vector3 position, _) = VmdConversion.At(track, 15);

            Assert.That(position.y, Is.LessThan(0.2f));
            Assert.That(VmdConversion.At(track, 40).Position.y, Is.EqualTo(1f), "Held after the last key.");
        }

        [Test]
        public void TurnOfAParent_CarriesItsChildren()
        {
            Quaternion bow = Quaternion.AngleAxis(30f, Vector3.right);
            var keys = new List<VmdBoneKey> { Key(MmdBone.Spine, 0, Vector3.zero, VmdCurve.Linear, bow) };

            HumanPose pose = VmdConversion.Convert(keys, null, null).Frame(0);

            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Head], bow), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.LeftUpperArm], bow * AvatarRestPose.UpperArm(true, VmdConversion.ArmDownDegrees)), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Hips], Quaternion.identity), Is.LessThan(0.1f), "The lower body is not under the upper body.");
        }

        [Test]
        public void MotionWithoutKnownMorphs_HasNoFace()
        {
            var morphs = new List<VmdMorphKey> { new VmdMorphKey("眼鏡", 0, 1f) };

            HumanMotion motion = VmdConversion.Convert(new List<VmdBoneKey>(), morphs, null);

            Assert.That(motion.HasFace, Is.False);
        }

        [Test]
        public void MotionTooLong_IsRefused()
        {
            var keys = new List<VmdBoneKey> { Key(MmdBone.Center, VmdConversion.MaxFrames, Vector3.zero, VmdCurve.Linear) };

            Assert.Throws<MotionFormatException>(() => VmdConversion.Convert(keys, null, null));
        }

        private static void Put(ZipArchive zip, string name, byte[] bytes)
        {
            using (Stream stream = zip.CreateEntry(name).Open())
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        private static VmdBoneKey Key(MmdBone bone, int frame, Vector3 position, VmdCurve curve, Quaternion? rotation = null)
        {
            return new VmdBoneKey(bone, frame, position, rotation ?? Quaternion.identity, curve, curve, curve, curve);
        }

        /// <summary>Writes a small VMD file as MMD does, in MMD's own space.</summary>
        private sealed class VmdWriter
        {
            private readonly MemoryStream _bones = new MemoryStream();
            private readonly MemoryStream _morphs = new MemoryStream();
            private int _boneCount;
            private int _morphCount;
            private int _ikOffFrom = -1;

            public uint CameraCount { get; set; }

            public void Bone(byte[] name, int frame, Vector3 position, Quaternion rotation)
            {
                var w = new BinaryWriter(_bones);
                w.Write(Padded(name, 15));
                w.Write((uint)frame);
                w.Write(position.x);
                w.Write(position.y);
                w.Write(position.z);
                w.Write(rotation.x);
                w.Write(rotation.y);
                w.Write(rotation.z);
                w.Write(rotation.w);

                // A straight curve for every channel, in each of the four rows MMD writes.
                byte[] curve = new byte[64];
                byte[] points = { 20, 20, 107, 107 };
                for (int row = 0; row < 4; row++)
                {
                    for (int i = 0; i < 16; i++)
                    {
                        curve[(row * 16) + i] = points[i / 4];
                    }
                }

                w.Write(curve);
                _boneCount++;
            }

            public void Morph(byte[] name, int frame, float weight)
            {
                var w = new BinaryWriter(_morphs);
                w.Write(Padded(name, 15));
                w.Write((uint)frame);
                w.Write(weight);
                _morphCount++;
            }

            public void LeftIkOffFrom(int frame)
            {
                _ikOffFrom = frame;
            }

            public byte[] Bytes()
            {
                var stream = new MemoryStream();
                var w = new BinaryWriter(stream);
                w.Write(Padded(Encoding.ASCII.GetBytes("Vocaloid Motion Data 0002"), 30));
                w.Write(new byte[20]);
                w.Write(_boneCount);
                w.Write(_bones.ToArray());
                w.Write(_morphCount);
                w.Write(_morphs.ToArray());
                w.Write(CameraCount);
                w.Write(0u);
                w.Write(0u);
                if (_ikOffFrom >= 0)
                {
                    w.Write(1u);
                    w.Write((uint)_ikOffFrom);
                    w.Write((byte)1);
                    w.Write(1u);
                    w.Write(Padded(s_leftLegIk, 20));
                    w.Write((byte)0);
                }
                else
                {
                    w.Write(0u);
                }

                return stream.ToArray();
            }

            private static byte[] Padded(byte[] bytes, int length)
            {
                byte[] padded = new byte[length];
                Array.Copy(bytes, padded, Math.Min(bytes.Length, length));
                return padded;
            }
        }
    }
}
