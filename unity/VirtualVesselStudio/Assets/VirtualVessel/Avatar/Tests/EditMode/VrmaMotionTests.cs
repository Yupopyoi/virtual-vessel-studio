using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Mmd;
using VirtualVessel.Avatar.Vrm;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>VRM animations (VRMA) read into poses (avatar detailed design 7.12).</summary>
    public sealed class VrmaMotionTests
    {
        private const float Tolerance = 1e-3f;

        [Test]
        public void ArmRaisedInGltf_IsRaisedForTheAvatar()
        {
            // VRM's glTF space: the body faces +Z and its left is +X, so +90 degrees around Z lifts the left arm.
            var writer = new VrmaWriter();
            writer.Rotation(VrmaWriter.LeftUpperArm, new[] { 0f, 1f }, new[] { Quaternion.identity, Quaternion.AngleAxis(90f, Vector3.forward) });

            HumanMotion motion = VrmaMotionReader.Read(writer.Bytes());
            var pose = new HumanPose();
            motion.Sample(1f, pose);

            Assert.That(motion.Seconds, Is.EqualTo(1f).Within(Tolerance));
            Assert.That(motion.Bones, Has.Member(AvatarBone.LeftUpperArm).And.Member(AvatarBone.Hips));
            Vector3 arm = pose.Rotations[(int)AvatarBone.LeftUpperArm] * Vector3.left;
            Assert.That(Vector3.Distance(arm, Vector3.up), Is.LessThan(Tolerance), $"The left arm points {arm}.");
        }

        [Test]
        public void TurnOfAParent_IsCarriedByItsChildren()
        {
            var writer = new VrmaWriter();
            Quaternion turn = Quaternion.AngleAxis(40f, Vector3.up);
            writer.Rotation(VrmaWriter.Spine, new[] { 0f, 1f }, new[] { turn, turn });

            HumanMotion motion = VrmaMotionReader.Read(writer.Bytes());
            var pose = new HumanPose();
            motion.Sample(0.5f, pose);

            Quaternion spine = pose.Rotations[(int)AvatarBone.Spine];
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.LeftUpperArm], spine), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(spine, Quaternion.identity), Is.EqualTo(40f).Within(0.1f));
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Hips], Quaternion.identity), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Chest], spine), Is.LessThan(0.1f), "A chest the animation leaves out turns with the spine.");
            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Head], spine), Is.LessThan(0.1f));
            Assert.That(motion.Bones, Has.Member(AvatarBone.Chest).And.Member(AvatarBone.LeftLowerArm).And.Member(AvatarBone.RightUpperArm));
            Assert.That(motion.Bones, Has.No.Member(AvatarBone.LeftEye).And.No.Member(AvatarBone.Jaw), "The eyes and jaw are the face's.");
        }

        [Test]
        public void FingersOfANamedHand_FollowIt()
        {
            var named = new Dictionary<AvatarBone, int> { [AvatarBone.Hips] = 0, [AvatarBone.LeftHand] = 1, [AvatarBone.LeftIndexProximal] = 2 };

            List<(AvatarBone Bone, AvatarBone From)> followers = VrmaConversion.Followers(named);

            Assert.That(followers, Has.Member((AvatarBone.LeftIndexDistal, AvatarBone.LeftIndexProximal)));
            Assert.That(followers, Has.Member((AvatarBone.LeftThumbProximal, AvatarBone.LeftHand)));
            Assert.That(followers, Has.Member((AvatarBone.LeftLowerArm, AvatarBone.Hips)));
            Assert.That(followers.Select(f => f.Bone), Has.No.Member(AvatarBone.LeftHand).And.No.Member(AvatarBone.LeftEye));
        }

        [Test]
        public void HumanoidParents_FollowTheBody()
        {
            Assert.That(VrmaConversion.ParentOf(AvatarBone.Hips), Is.Null);
            Assert.That(VrmaConversion.ParentOf(AvatarBone.Neck), Is.EqualTo(AvatarBone.UpperChest));
            Assert.That(VrmaConversion.ParentOf(AvatarBone.LeftThumbProximal), Is.EqualTo(AvatarBone.LeftHand));
            Assert.That(VrmaConversion.ParentOf(AvatarBone.LeftThumbDistal), Is.EqualTo(AvatarBone.LeftThumbIntermediate));
            Assert.That(VrmaConversion.ParentOf(AvatarBone.RightLittleProximal), Is.EqualTo(AvatarBone.RightHand));
            Assert.That(VrmaConversion.ParentOf(AvatarBone.RightLittleDistal), Is.EqualTo(AvatarBone.RightLittleIntermediate));
            Assert.That(VrmaConversion.ParentOf(AvatarBone.RightToes), Is.EqualTo(AvatarBone.RightFoot));
        }

        [Test]
        public void HipsMovement_IsMeasuredFromWhereTheyRest()
        {
            var writer = new VrmaWriter();
            writer.Translation(VrmaWriter.Hips, new[] { 0f, 1f }, new[] { new Vector3(0.1f, 0.9f, 0f), new Vector3(0.1f, 0.5f, 0.2f) });

            HumanMotion motion = VrmaMotionReader.Read(writer.Bytes());
            var pose = new HumanPose();
            motion.Sample(1f, pose);

            Assert.That(motion.HipsHeight, Is.EqualTo(0.9f).Within(Tolerance));
            // glTF's +X is Unity's -X.
            Assert.That(Vector3.Distance(pose.Hips, new Vector3(-0.1f, -0.4f, 0.2f)), Is.LessThan(Tolerance), $"The hips moved {pose.Hips}.");
            Assert.That(pose.LeftReach + pose.RightReach, Is.EqualTo(0f), "The legs take their own rotations.");
        }

        [Test]
        public void Expression_MovesTheFace()
        {
            var writer = new VrmaWriter();
            writer.Translation(VrmaWriter.Happy, new[] { 0f, 1f }, new[] { Vector3.zero, Vector3.right });

            HumanMotion motion = VrmaMotionReader.Read(writer.Bytes());
            var half = new HumanPose();
            motion.Sample(0.5f, half);

            Assert.That(motion.HasFace, Is.True);
            Assert.That(half.Face[(int)FaceShape.MouthSmileLeft], Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(VrmaMotionReader.Read(new VrmaWriter().Bytes()).HasFace, Is.False);
        }

        [Test]
        public void StepKeys_HoldUntilTheNext()
        {
            var writer = new VrmaWriter();
            writer.Rotation(VrmaWriter.Spine, new[] { 0f, 1f }, new[] { Quaternion.identity, Quaternion.AngleAxis(30f, Vector3.up) }, "STEP");

            HumanMotion motion = VrmaMotionReader.Read(writer.Bytes());
            var pose = new HumanPose();
            motion.Sample(0.9f, pose);

            Assert.That(Quaternion.Angle(pose.Rotations[(int)AvatarBone.Spine], Quaternion.identity), Is.LessThan(0.1f));
        }

        [Test]
        public void FilesThatAreNotVrmAnimations_AreRefused()
        {
            var plain = new VrmaWriter { Extension = false };
            var broken = new VrmaWriter { CountOverride = 1000 };
            broken.Rotation(VrmaWriter.Spine, new[] { 0f, 1f }, new[] { Quaternion.identity, Quaternion.identity });

            Assert.That(VrmaMotionReader.Check(new byte[] { 1, 2, 3 }), Is.Not.Null);
            Assert.That(VrmaMotionReader.Check(plain.Bytes()), Is.Not.Null, "A glTF file without the VRM animation extension.");
            Assert.That(VrmaMotionReader.Check(new VrmaWriter().Bytes()), Is.Null);
            Assert.Throws<MotionFormatException>(() => VrmaMotionReader.Read(broken.Bytes()), "An accessor past the data.");
            byte[] cut = new VrmaWriter().Bytes();
            Assert.Throws<MotionFormatException>(() => VrmaMotionReader.Read(cut.Take(cut.Length - 8).ToArray()), "A file cut short.");
        }

        [Test]
        public void MotionFiles_TellVmdAndVrmaApartByTheirContents()
        {
            var files = new MotionFiles(new IMotionFormat[] { new VmdMotionFormat(), new VrmaMotionFormat() });

            Assert.That(files.FileExtensions, Is.EqualTo(new[] { ".vmd", ".vrma", ".zip" }));
            Assert.That(files.ExtensionFor(new VrmaWriter().Bytes()), Is.EqualTo(".vrma"));
            Assert.That(files.Check(new byte[] { 1, 2, 3 }), Is.Not.Null);
        }

        [Test]
        public void MotionThatKnowsItsHips_ScalesByTheHips()
        {
            var frames = new[] { new HumanPose() };
            var byHips = new HumanMotion(frames, Array.Empty<AvatarBone>(), 1.6f, false, 0.9f);
            var byHeight = new HumanMotion(frames, Array.Empty<AvatarBone>(), 1.6f, false);

            Assert.That(MotionPlayer.Scale(byHips, 1.4f, 0.72f), Is.EqualTo(0.8f).Within(Tolerance));
            Assert.That(MotionPlayer.Scale(byHeight, 1.4f, 0.72f), Is.EqualTo(1.4f / 1.6f).Within(Tolerance));
        }

        /// <summary>Writes a small VRM animation as glTF stores it: a root, the hips, the spine, the left arm, and a happy expression.</summary>
        private sealed class VrmaWriter
        {
            public const int Hips = 1;
            public const int Spine = 2;
            public const int LeftUpperArm = 3;
            public const int Happy = 4;

            private readonly List<string> _accessors = new List<string>();
            private readonly List<string> _views = new List<string>();
            private readonly List<string> _channels = new List<string>();
            private readonly List<string> _samplers = new List<string>();
            private readonly MemoryStream _bin = new MemoryStream();

            public bool Extension { get; set; } = true;

            /// <summary>When set, the first accessor claims this many values.</summary>
            public int? CountOverride { get; set; }

            public void Rotation(int node, float[] times, Quaternion[] values, string interpolation = "LINEAR")
            {
                Channel(node, "rotation", times, values.SelectMany(q => new[] { q.x, q.y, q.z, q.w }).ToArray(), "VEC4", interpolation);
            }

            public void Translation(int node, float[] times, Vector3[] values)
            {
                Channel(node, "translation", times, values.SelectMany(v => new[] { v.x, v.y, v.z }).ToArray(), "VEC3", "LINEAR");
            }

            public byte[] Bytes()
            {
                string animation = _channels.Count == 0 ? string.Empty
                    : $",\"animations\":[{{\"channels\":[{string.Join(",", _channels)}],\"samplers\":[{string.Join(",", _samplers)}]}}]";
                string buffers = _bin.Length == 0 ? string.Empty
                    : $",\"buffers\":[{{\"byteLength\":{_bin.Length}}}],\"bufferViews\":[{string.Join(",", _views)}],\"accessors\":[{string.Join(",", _accessors)}]";
                string extension = !Extension ? string.Empty
                    : ",\"extensionsUsed\":[\"VRMC_vrm_animation\"],\"extensions\":{\"VRMC_vrm_animation\":{\"specVersion\":\"1.0\","
                        + "\"humanoid\":{\"humanBones\":{\"hips\":{\"node\":1},\"spine\":{\"node\":2},\"leftUpperArm\":{\"node\":3}}},"
                        + "\"expressions\":{\"preset\":{\"happy\":{\"node\":4}}}}}";
                string json = "{\"asset\":{\"version\":\"2.0\"},"
                    + "\"nodes\":[{\"name\":\"root\",\"children\":[1,4]},{\"name\":\"hips\",\"translation\":[0,0.9,0],\"children\":[2]},"
                    + "{\"name\":\"spine\",\"translation\":[0,0.1,0],\"children\":[3]},{\"name\":\"leftUpperArm\",\"translation\":[0.2,0.3,0]},{\"name\":\"happy\"}]"
                    + animation + buffers + extension + "}";
                byte[] jsonBytes = Pad(Encoding.UTF8.GetBytes(json), (byte)' ');
                byte[] binBytes = Pad(_bin.ToArray(), 0);
                using (var glb = new MemoryStream())
                using (var writer = new BinaryWriter(glb))
                {
                    writer.Write(0x46546C67u);
                    writer.Write(2u);
                    writer.Write((uint)(12 + 8 + jsonBytes.Length + (binBytes.Length > 0 ? 8 + binBytes.Length : 0)));
                    writer.Write((uint)jsonBytes.Length);
                    writer.Write(0x4E4F534Au);
                    writer.Write(jsonBytes);
                    if (binBytes.Length > 0)
                    {
                        writer.Write((uint)binBytes.Length);
                        writer.Write(0x004E4942u);
                        writer.Write(binBytes);
                    }

                    writer.Flush();
                    return glb.ToArray();
                }
            }

            private static byte[] Pad(byte[] bytes, byte with)
            {
                int padded = (bytes.Length + 3) / 4 * 4;
                byte[] result = Enumerable.Repeat(with, padded).ToArray();
                Array.Copy(bytes, result, bytes.Length);
                return result;
            }

            private void Channel(int node, string path, float[] times, float[] values, string type, string interpolation)
            {
                int input = Accessor(times, "SCALAR", times.Length);
                int output = Accessor(values, type, times.Length);
                _samplers.Add($"{{\"input\":{input},\"output\":{output},\"interpolation\":\"{interpolation}\"}}");
                _channels.Add($"{{\"sampler\":{_samplers.Count - 1},\"target\":{{\"node\":{node},\"path\":\"{path}\"}}}}");
            }

            private int Accessor(float[] values, string type, int count)
            {
                long offset = _bin.Length;
                foreach (float value in values)
                {
                    byte[] bytes = BitConverter.GetBytes(value);
                    _bin.Write(bytes, 0, bytes.Length);
                }

                _views.Add($"{{\"buffer\":0,\"byteOffset\":{offset},\"byteLength\":{values.Length * 4}}}");
                int claimed = _accessors.Count == 0 && CountOverride.HasValue ? CountOverride.Value : count;
                _accessors.Add(string.Format(CultureInfo.InvariantCulture, "{{\"bufferView\":{0},\"componentType\":5126,\"count\":{1},\"type\":\"{2}\"}}", _views.Count - 1, claimed, type));
                return _accessors.Count - 1;
            }
        }
    }
}
