using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UMT;
using UnityEngine;
using VirtualVessel.Tracking;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>The bones of MMD's usual skeleton that a motion (VMD) moves and this reader uses.</summary>
    internal enum MmdBone
    {
        Root,
        Center,
        Groove,
        Waist,
        Pelvis,
        Spine,
        Chest,
        UpperChest,
        Neck,
        Head,
        LeftShoulderP,
        LeftShoulder,
        LeftUpperArm,
        LeftArmTwist,
        LeftLowerArm,
        LeftHandTwist,
        LeftHand,
        LeftThumb0,
        LeftThumb1,
        LeftThumb2,
        LeftIndex1,
        LeftIndex2,
        LeftIndex3,
        LeftMiddle1,
        LeftMiddle2,
        LeftMiddle3,
        LeftRing1,
        LeftRing2,
        LeftRing3,
        LeftLittle1,
        LeftLittle2,
        LeftLittle3,
        LeftUpperLeg,
        LeftLowerLeg,
        LeftFoot,
        LeftLegIkParent,
        LeftLegIk,
        RightShoulderP,
        RightShoulder,
        RightUpperArm,
        RightArmTwist,
        RightLowerArm,
        RightHandTwist,
        RightHand,
        RightThumb0,
        RightThumb1,
        RightThumb2,
        RightIndex1,
        RightIndex2,
        RightIndex3,
        RightMiddle1,
        RightMiddle2,
        RightMiddle3,
        RightRing1,
        RightRing2,
        RightRing3,
        RightLittle1,
        RightLittle2,
        RightLittle3,
        RightUpperLeg,
        RightLowerLeg,
        RightFoot,
        RightLegIkParent,
        RightLegIk,
    }

    /// <summary>A curve of a VMD key: the control points of a cubic Bezier from (0, 0) to (1, 1).</summary>
    internal readonly struct VmdCurve
    {
        public static readonly VmdCurve Linear = new VmdCurve(20f / 127f, 20f / 127f, 107f / 127f, 107f / 127f);

        public VmdCurve(float x1, float y1, float x2, float y2)
        {
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
        }

        public float X1 { get; }

        public float Y1 { get; }

        public float X2 { get; }

        public float Y2 { get; }

        /// <summary>How far along the change is at <paramref name="x"/> of the time between two keys, as MMD plays it. Pure.</summary>
        public float Evaluate(float x)
        {
            // The curve's x grows with its parameter, so halving finds the parameter for x.
            float lower = 0f;
            float upper = 1f;
            float t = x;
            for (int i = 0; i < 16; i++)
            {
                float at = Cubic(X1, X2, t);
                if (at < x)
                {
                    lower = t;
                }
                else
                {
                    upper = t;
                }

                t = (lower + upper) * 0.5f;
            }

            return Cubic(Y1, Y2, t);
        }

        private static float Cubic(float p1, float p2, float t)
        {
            float u = 1f - t;
            return (3f * u * u * t * p1) + (3f * u * t * t * p2) + (t * t * t);
        }
    }

    /// <summary>One key of a bone, in Unity's space (the body facing +Z) and meters.</summary>
    internal readonly struct VmdBoneKey
    {
        public VmdBoneKey(MmdBone bone, int frame, Vector3 position, Quaternion rotation, VmdCurve x, VmdCurve y, VmdCurve z, VmdCurve turn)
        {
            Bone = bone;
            Frame = frame;
            Position = position;
            Rotation = rotation;
            X = x;
            Y = y;
            Z = z;
            Turn = turn;
        }

        public MmdBone Bone { get; }

        public int Frame { get; }

        public Vector3 Position { get; }

        public Quaternion Rotation { get; }

        /// <summary>The curves from the key before to this one.</summary>
        public VmdCurve X { get; }

        public VmdCurve Y { get; }

        public VmdCurve Z { get; }

        public VmdCurve Turn { get; }
    }

    /// <summary>One key of a face morph, by the morph's name.</summary>
    internal readonly struct VmdMorphKey
    {
        public VmdMorphKey(string name, int frame, float weight)
        {
            Name = name;
            Frame = frame;
            Weight = weight;
        }

        public string Name { get; }

        public int Frame { get; }

        public float Weight { get; }
    }

    /// <summary>From a frame on, whether each leg's IK is on.</summary>
    internal readonly struct VmdIkKey
    {
        public VmdIkKey(int frame, bool left, bool right)
        {
            Frame = frame;
            Left = left;
            Right = right;
        }

        public int Frame { get; }

        public bool Left { get; }

        public bool Right { get; }
    }

    /// <summary>
    /// Reads an MMD motion (VMD) into a <see cref="HumanMotion"/> (avatar detailed design 7.12). The file is
    /// parsed by Unity MMD Tools (<see cref="VMDReader"/>), whose types stay in this class (CLAUDE.md 3.5),
    /// after its counts are checked against its length, as it is untrusted input.
    /// </summary>
    public static class VmdMotionReader
    {
        /// <summary>The largest file read, bytes; motions with camera work run to a few megabytes.</summary>
        public const int MaxBytes = 64 * 1024 * 1024;

        private const int SignatureBytes = 30;
        private const int BoneNameBytes = 15;
        private const int BoneKeyBytes = 111;
        private const int MorphKeyBytes = 23;
        private const int CameraKeyBytes = 61;
        private const int LightKeyBytes = 28;
        private const int ShadowKeyBytes = 9;
        private const int ShowIkKeyBytes = 9;
        private const int IkToggleBytes = 21;

        /// <summary>Reads <paramref name="bytes"/>, a VMD file, on the main thread; throws <see cref="MotionFormatException"/> for one that is not.</summary>
        public static HumanMotion Read(byte[] bytes)
        {
            return Parse(bytes)();
        }

        /// <summary>
        /// Parses <paramref name="bytes"/> on the main thread, as the reader makes a Unity object, and returns the
        /// conversion into poses, which runs on any thread. Throws <see cref="MotionFormatException"/> for bytes
        /// that are not a VMD file.
        /// </summary>
        public static Func<HumanMotion> Parse(byte[] bytes)
        {
            int length = SafeLength(bytes);
            VMDAnimation animation;
            try
            {
                animation = VMDReader.Read(length == bytes.Length ? bytes : bytes.Take(length).ToArray());
            }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException || e is ArgumentException)
            {
                throw new MotionFormatException($"Not a readable VMD file: {e.Message}");
            }

            try
            {
                List<VmdBoneKey> bones = Bones(animation);
                List<VmdMorphKey> morphs = Morphs(animation);
                List<VmdIkKey> iks = Iks(animation);
                return () => VmdConversion.Convert(bones, morphs, iks);
            }
            finally
            {
                // The reader makes a ScriptableObject, which is not collected on its own.
                if (UnityEngine.Application.isPlaying)
                {
                    Object.Destroy(animation);
                }
                else
                {
                    Object.DestroyImmediate(animation);
                }
            }
        }

        /// <summary>
        /// Null when <paramref name="bytes"/> are a VMD file whose sections fit in it and that moves at least one
        /// of the bones this reader knows, or why not; a camera's or a face's motion alone is not a body's. Pure.
        /// </summary>
        public static string Check(byte[] bytes)
        {
            try
            {
                SafeLength(bytes);
            }
            catch (MotionFormatException exception)
            {
                return exception.Message;
            }

            int at = BoneSectionStart(bytes);
            long count = BitConverter.ToUInt32(bytes, at);
            at += 4;
            byte[] name = new byte[BoneNameBytes];
            for (long i = 0; i < count; i++, at += BoneKeyBytes)
            {
                Array.Copy(bytes, at, name, 0, BoneNameBytes);
                int end = Array.IndexOf(name, (byte)0);
                if (MmdBoneNames.TryParse(ShiftJisDecoder.GetString(name, 0, end < 0 ? BoneNameBytes : end), out _))
                {
                    return null;
                }
            }

            return "The file moves none of the bones of an MMD model's usual skeleton.";
        }

        /// <summary>
        /// How many bytes from the start of <paramref name="bytes"/> hold whole sections whose counts fit in the
        /// file, so the reader never makes arrays a forged count asks for. The bone and morph keys must fit; an
        /// optional section after them that does not fit is left out with all after it. Throws
        /// <see cref="MotionFormatException"/> for a file that is not a VMD file. Pure.
        /// </summary>
        internal static int SafeLength(byte[] bytes)
        {
            if (bytes == null || bytes.Length < SignatureBytes + 10 + 8)
            {
                throw new MotionFormatException("The file is too short to be a VMD file.");
            }

            if (bytes.Length > MaxBytes)
            {
                throw new MotionFormatException($"The file is larger than {MaxBytes} bytes.");
            }

            string signature = Encoding.ASCII.GetString(bytes, 0, 25);
            long at;
            if (signature == "Vocaloid Motion Data 0002")
            {
                at = SignatureBytes + 20;
            }
            else if (signature == "Vocaloid Motion Data file")
            {
                at = SignatureBytes + 10;
            }
            else
            {
                throw new MotionFormatException("The file does not start as a VMD file.");
            }

            at = Section(bytes, at, BoneKeyBytes) ?? throw new MotionFormatException("The file says it has more bone keys than it holds.");
            at = Section(bytes, at, MorphKeyBytes) ?? throw new MotionFormatException("The file says it has more morph keys than it holds.");
            foreach (int size in new[] { CameraKeyBytes, LightKeyBytes, ShadowKeyBytes })
            {
                if (at + 4 > bytes.Length)
                {
                    return (int)at;
                }

                long? next = Section(bytes, at, size);
                if (next == null)
                {
                    return (int)at;
                }

                at = next.Value;
            }

            return (int)(ShowIkSection(bytes, at) ?? at);
        }

        // Where the bone keys' count is, after the header; for a file SafeLength took.
        private static int BoneSectionStart(byte[] bytes)
        {
            return Encoding.ASCII.GetString(bytes, 0, 25) == "Vocaloid Motion Data 0002" ? SignatureBytes + 20 : SignatureBytes + 10;
        }

        // The end of a section of fixed-size keys at at, or null when its count does not fit in the file.
        private static long? Section(byte[] bytes, long at, int keyBytes)
        {
            if (at + 4 > bytes.Length)
            {
                return null;
            }

            long count = BitConverter.ToUInt32(bytes, (int)at);
            long end = at + 4 + (count * keyBytes);
            return end <= bytes.Length ? end : null;
        }

        // The end of the show/IK section, whose keys each hold a count of their own, or null when it does not fit.
        private static long? ShowIkSection(byte[] bytes, long at)
        {
            if (at + 4 > bytes.Length)
            {
                return null;
            }

            long count = BitConverter.ToUInt32(bytes, (int)at);
            at += 4;
            for (long i = 0; i < count; i++)
            {
                if (at + ShowIkKeyBytes > bytes.Length)
                {
                    return null;
                }

                long toggles = BitConverter.ToUInt32(bytes, (int)(at + 5));
                at += ShowIkKeyBytes + (toggles * IkToggleBytes);
                if (at > bytes.Length)
                {
                    return null;
                }
            }

            return at;
        }

        private static List<VmdBoneKey> Bones(VMDAnimation animation)
        {
            var keys = new List<VmdBoneKey>(animation.boneFrames.Length);
            foreach (VMDBoneFrame frame in animation.boneFrames)
            {
                if (!MmdBoneNames.TryParse(frame.boneName.ToString(), out MmdBone bone))
                {
                    continue;
                }

                // As Unity MMD Tools turns MMD's space into Unity's: X and Z reversed, 8 cm a unit.
                var position = new Vector3(-frame.position.x, frame.position.y, -frame.position.z) * VmdConversion.MetersPerUnit;
                var rotation = new Quaternion(-frame.rotation.value.x, frame.rotation.value.y, -frame.rotation.value.z, frame.rotation.value.w);
                keys.Add(new VmdBoneKey(
                    bone,
                    (int)Math.Min(frame.frame, int.MaxValue),
                    position,
                    Normalized(rotation),
                    Curve(frame.interpolation.positionX),
                    Curve(frame.interpolation.positionY),
                    Curve(frame.interpolation.positionZ),
                    Curve(frame.interpolation.rotation)));
            }

            return keys;
        }

        private static List<VmdMorphKey> Morphs(VMDAnimation animation)
        {
            return animation.morphFrames.Select(m => new VmdMorphKey(m.morphName.ToString(), (int)Math.Min(m.frame, int.MaxValue), m.weight)).ToList();
        }

        private static List<VmdIkKey> Iks(VMDAnimation animation)
        {
            var keys = new List<VmdIkKey>();
            foreach (VMDShowIKFrame frame in animation.showIKFrames ?? Array.Empty<VMDShowIKFrame>())
            {
                bool left = true;
                bool right = true;
                foreach (VMDIKToggleFrame toggle in frame.ikToggles ?? Array.Empty<VMDIKToggleFrame>())
                {
                    if (MmdBoneNames.TryParse(toggle.boneName.ToString(), out MmdBone bone))
                    {
                        left = bone == MmdBone.LeftLegIk ? toggle.enabled : left;
                        right = bone == MmdBone.RightLegIk ? toggle.enabled : right;
                    }
                }

                keys.Add(new VmdIkKey((int)Math.Min(frame.frame, int.MaxValue), left, right));
            }

            return keys;
        }

        private static VmdCurve Curve(VMDBezierInterpolation curve)
        {
            return new VmdCurve(curve.x1, curve.y1, curve.x2, curve.y2);
        }

        private static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt((q.x * q.x) + (q.y * q.y) + (q.z * q.z) + (q.w * q.w));
            return length > 1e-6f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }
    }

    /// <summary>The names of MMD's usual bones, with their common variants. Pure.</summary>
    internal static class MmdBoneNames
    {
        private static readonly Dictionary<string, MmdBone> s_names = Build();

        /// <summary>The bone named <paramref name="name"/>, with full-width digits and letters read as half-width.</summary>
        public static bool TryParse(string name, out MmdBone bone)
        {
            return s_names.TryGetValue(Narrow(name), out bone);
        }

        /// <summary><paramref name="text"/> with full-width ASCII turned half-width and spaces dropped.</summary>
        public static string Narrow(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var narrow = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c >= '\uFF01' && c <= '\uFF5E')
                {
                    narrow.Append((char)(c - 0xFEE0));
                }
                else if (c != ' ' && c != '\u3000' && c != '\0')
                {
                    narrow.Append(c);
                }
            }

            return narrow.ToString();
        }

        private static Dictionary<string, MmdBone> Build()
        {
            var names = new Dictionary<string, MmdBone>
            {
                ["全ての親"] = MmdBone.Root,
                ["センター"] = MmdBone.Center,
                ["グルーブ"] = MmdBone.Groove,
                ["腰"] = MmdBone.Waist,
                ["下半身"] = MmdBone.Pelvis,
                ["上半身"] = MmdBone.Spine,
                ["上半身2"] = MmdBone.Chest,
                ["上半身3"] = MmdBone.UpperChest,
                ["首"] = MmdBone.Neck,
                ["頭"] = MmdBone.Head,
            };

            foreach (bool left in new[] { true, false })
            {
                string s = left ? "左" : "右";
                MmdBone Side(MmdBone leftBone) => left ? leftBone : leftBone + (MmdBone.RightShoulderP - MmdBone.LeftShoulderP);
                names[s + "肩P"] = Side(MmdBone.LeftShoulderP);
                names[s + "肩"] = Side(MmdBone.LeftShoulder);
                names[s + "腕"] = Side(MmdBone.LeftUpperArm);
                names[s + "腕捩"] = Side(MmdBone.LeftArmTwist);
                names[s + "ひじ"] = Side(MmdBone.LeftLowerArm);
                names[s + "手捩"] = Side(MmdBone.LeftHandTwist);
                names[s + "手首"] = Side(MmdBone.LeftHand);
                names[s + "親指0"] = Side(MmdBone.LeftThumb0);
                names[s + "親指1"] = Side(MmdBone.LeftThumb1);
                names[s + "親指2"] = Side(MmdBone.LeftThumb2);
                for (int joint = 1; joint <= 3; joint++)
                {
                    names[s + "人指" + joint] = Side(MmdBone.LeftIndex1 + (joint - 1));
                    names[s + "人差指" + joint] = Side(MmdBone.LeftIndex1 + (joint - 1));
                    names[s + "中指" + joint] = Side(MmdBone.LeftMiddle1 + (joint - 1));
                    names[s + "薬指" + joint] = Side(MmdBone.LeftRing1 + (joint - 1));
                    names[s + "小指" + joint] = Side(MmdBone.LeftLittle1 + (joint - 1));
                }

                names[s + "足"] = Side(MmdBone.LeftUpperLeg);
                names[s + "ひざ"] = Side(MmdBone.LeftLowerLeg);
                names[s + "足首"] = Side(MmdBone.LeftFoot);
                names[s + "足IK親"] = Side(MmdBone.LeftLegIkParent);
                names[s + "足IK"] = Side(MmdBone.LeftLegIk);
            }

            return names;
        }
    }

    /// <summary>
    /// Turns the keys of an MMD motion into a <see cref="HumanMotion"/>: every frame (30 a second) each bone's
    /// key is interpolated as MMD plays it, the bones are turned down MMD's usual hierarchy into the root's
    /// space, and the arms are carried from MMD's A pose to the T pose. Pure.
    /// </summary>
    internal static class VmdConversion
    {
        /// <summary>Meters per MMD unit, as Unity MMD Tools reads models.</summary>
        public const float MetersPerUnit = 0.08f;

        /// <summary>How tall MMD's usual models are, which motions are made for, meters (about 20 units).</summary>
        public const float MotionHeight = 1.6f;

        /// <summary>
        /// How far MMD's usual models hold their arms down from level in their own pose, which the arms' keys
        /// turn from, degrees.
        /// </summary>
        public const float ArmDownDegrees = 37f;

        /// <summary>The longest motion read, frames: 20 minutes.</summary>
        public const int MaxFrames = 30 * 60 * 20;

        private static readonly MmdBone[] s_parents = Parents();

        public static HumanMotion Convert(IReadOnlyList<VmdBoneKey> boneKeys, IReadOnlyList<VmdMorphKey> morphKeys, IReadOnlyList<VmdIkKey> ikKeys)
        {
            int boneCount = Enum.GetValues(typeof(MmdBone)).Length;
            var tracks = new List<VmdBoneKey>[boneCount];
            int last = 0;
            foreach (VmdBoneKey key in boneKeys ?? Array.Empty<VmdBoneKey>())
            {
                (tracks[(int)key.Bone] ??= new List<VmdBoneKey>()).Add(key);
                last = Math.Max(last, key.Frame);
            }

            var morphs = new Dictionary<string, List<VmdMorphKey>>();
            foreach (VmdMorphKey key in morphKeys ?? Array.Empty<VmdMorphKey>())
            {
                if (MmdMorphNames.Shapes(key.Name).Count == 0)
                {
                    continue;
                }

                string name = MmdBoneNames.Narrow(key.Name);
                if (!morphs.TryGetValue(name, out List<VmdMorphKey> list))
                {
                    morphs[name] = list = new List<VmdMorphKey>();
                }

                list.Add(key);
                last = Math.Max(last, key.Frame);
            }

            if (last >= MaxFrames)
            {
                throw new MotionFormatException($"The motion is longer than {MaxFrames / 30 / 60} minutes.");
            }

            foreach (List<VmdBoneKey> track in tracks)
            {
                track?.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            }

            foreach (List<VmdMorphKey> track in morphs.Values)
            {
                track.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            }

            var iks = (ikKeys ?? Array.Empty<VmdIkKey>()).OrderBy(k => k.Frame).ToList();
            var frames = new HumanPose[last + 1];
            var positions = new Vector3[boneCount];
            var locals = new Quaternion[boneCount];
            var turns = new Quaternion[boneCount];

            // Frames go forward, so each track's next key is found from where the frame before found it.
            var cursors = new int[boneCount];
            var morphCursors = new Dictionary<string, int>();
            foreach (string name in morphs.Keys)
            {
                morphCursors[name] = 0;
            }

            for (int frame = 0; frame <= last; frame++)
            {
                for (int i = 0; i < boneCount; i++)
                {
                    (positions[i], locals[i]) = tracks[i] == null ? (Vector3.zero, Quaternion.identity) : At(tracks[i], frame, ref cursors[i]);
                }

                Turns(locals, turns);
                var pose = new HumanPose();
                Pose(positions, turns, pose);
                (bool leftIk, bool rightIk) = Ik(iks, frame);
                pose.LeftReach = leftIk ? 1f : 0f;
                pose.RightReach = rightIk ? 1f : 0f;
                foreach (KeyValuePair<string, List<VmdMorphKey>> morph in morphs)
                {
                    int cursor = morphCursors[morph.Key];
                    float weight = Mathf.Clamp01(At(morph.Value, frame, ref cursor));
                    morphCursors[morph.Key] = cursor;
                    foreach ((FaceShape shape, float share) in MmdMorphNames.Shapes(morph.Key))
                    {
                        pose.Face[(int)shape] = Mathf.Max(pose.Face[(int)shape], weight * share);
                    }
                }

                frames[frame] = pose;
            }

            return new HumanMotion(frames, Moved(), MotionHeight, morphs.Count > 0);
        }

        /// <summary>The place and rotation of a bone's track at <paramref name="frame"/>, as MMD interpolates its keys.</summary>
        public static (Vector3 Position, Quaternion Rotation) At(List<VmdBoneKey> track, int frame)
        {
            int cursor = 0;
            return At(track, frame, ref cursor);
        }

        /// <summary>
        /// As <see cref="At(List{VmdBoneKey}, int)"/>, looking for the next key from <paramref name="cursor"/>
        /// and leaving it there, for frames that go forward.
        /// </summary>
        public static (Vector3 Position, Quaternion Rotation) At(List<VmdBoneKey> track, int frame, ref int cursor)
        {
            int next = cursor;
            while (next < track.Count && track[next].Frame < frame)
            {
                next++;
            }

            cursor = next;
            if (next >= track.Count)
            {
                VmdBoneKey end = track[track.Count - 1];
                return (end.Position, end.Rotation);
            }

            VmdBoneKey to = track[next];
            if (next == 0 || to.Frame == frame)
            {
                return (to.Position, to.Rotation);
            }

            VmdBoneKey from = track[next - 1];
            float t = (frame - from.Frame) / (float)(to.Frame - from.Frame);
            var position = new Vector3(
                Mathf.LerpUnclamped(from.Position.x, to.Position.x, to.X.Evaluate(t)),
                Mathf.LerpUnclamped(from.Position.y, to.Position.y, to.Y.Evaluate(t)),
                Mathf.LerpUnclamped(from.Position.z, to.Position.z, to.Z.Evaluate(t)));
            return (position, Quaternion.Slerp(from.Rotation, to.Rotation, to.Turn.Evaluate(t)));
        }

        private static float At(List<VmdMorphKey> track, int frame, ref int cursor)
        {
            int next = cursor;
            while (next < track.Count && track[next].Frame < frame)
            {
                next++;
            }

            cursor = next;
            if (next >= track.Count)
            {
                return track[track.Count - 1].Weight;
            }

            VmdMorphKey to = track[next];
            if (next == 0 || to.Frame == frame)
            {
                return to.Weight;
            }

            VmdMorphKey from = track[next - 1];
            return Mathf.Lerp(from.Weight, to.Weight, (frame - from.Frame) / (float)(to.Frame - from.Frame));
        }

        // Each bone's rotation in the root's space: its parent's, then its own key, down MMD's usual hierarchy.
        private static void Turns(Quaternion[] locals, Quaternion[] into)
        {
            for (int i = 0; i < locals.Length; i++)
            {
                MmdBone parent = s_parents[i];
                into[i] = (parent == MmdBone.Root ? Quaternion.identity : into[(int)parent]) * locals[i];
            }
        }

        private static void Pose(Vector3[] positions, Quaternion[] turns, HumanPose into)
        {
            into.RootPosition = positions[(int)MmdBone.Root];
            into.RootRotation = turns[(int)MmdBone.Root];
            into.Hips = positions[(int)MmdBone.Center]
                + (turns[(int)MmdBone.Center] * positions[(int)MmdBone.Groove])
                + (turns[(int)MmdBone.Groove] * positions[(int)MmdBone.Waist]);
            Set(into, AvatarBone.Hips, turns, MmdBone.Pelvis);
            Set(into, AvatarBone.Spine, turns, MmdBone.Spine);
            Set(into, AvatarBone.Chest, turns, MmdBone.Chest);
            Set(into, AvatarBone.UpperChest, turns, MmdBone.UpperChest);
            Set(into, AvatarBone.Neck, turns, MmdBone.Neck);
            Set(into, AvatarBone.Head, turns, MmdBone.Head);
            Side(into, positions, turns, true);
            Side(into, positions, turns, false);
        }

        private static void Side(HumanPose into, Vector3[] positions, Quaternion[] turns, bool left)
        {
            int bone = left ? 0 : MmdBone.RightShoulderP - MmdBone.LeftShoulderP;
            int avatar = left ? 0 : 1;
            MmdBone B(MmdBone leftBone) => leftBone + bone;

            // MMD's arms, hands, and fingers stand down at an angle; the avatar's reference has them level.
            Quaternion down = AvatarRestPose.UpperArm(left, ArmDownDegrees);
            into.Rotations[(int)(left ? AvatarBone.LeftShoulder : AvatarBone.RightShoulder)] = turns[(int)B(MmdBone.LeftShoulder)];
            into.Rotations[(int)(left ? AvatarBone.LeftUpperArm : AvatarBone.RightUpperArm)] = turns[(int)B(MmdBone.LeftUpperArm)] * down;
            into.Rotations[(int)(left ? AvatarBone.LeftLowerArm : AvatarBone.RightLowerArm)] = turns[(int)B(MmdBone.LeftLowerArm)] * down;
            into.Rotations[(int)(left ? AvatarBone.LeftHand : AvatarBone.RightHand)] = turns[(int)B(MmdBone.LeftHand)] * down;
            AvatarBone firstFinger = left ? AvatarBone.LeftThumbProximal : AvatarBone.RightThumbProximal;
            MmdBone[] fingers =
            {
                MmdBone.LeftThumb0, MmdBone.LeftThumb1, MmdBone.LeftThumb2,
                MmdBone.LeftIndex1, MmdBone.LeftIndex2, MmdBone.LeftIndex3,
                MmdBone.LeftMiddle1, MmdBone.LeftMiddle2, MmdBone.LeftMiddle3,
                MmdBone.LeftRing1, MmdBone.LeftRing2, MmdBone.LeftRing3,
                MmdBone.LeftLittle1, MmdBone.LeftLittle2, MmdBone.LeftLittle3,
            };
            for (int i = 0; i < fingers.Length; i++)
            {
                into.Rotations[(int)firstFinger + i] = turns[(int)B(fingers[i])] * down;
            }

            into.Rotations[(int)(left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg)] = turns[(int)B(MmdBone.LeftUpperLeg)];
            into.Rotations[(int)(left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg)] = turns[(int)B(MmdBone.LeftLowerLeg)];
            into.Rotations[(int)(left ? AvatarBone.LeftFoot : AvatarBone.RightFoot)] = turns[(int)B(MmdBone.LeftFoot)];

            // The leg IK's place, under its own parent when the model has one.
            MmdBone ikParent = B(MmdBone.LeftLegIkParent);
            MmdBone ik = B(MmdBone.LeftLegIk);
            Vector3 ankle = positions[(int)ikParent] + (turns[(int)ikParent] * positions[(int)ik]);
            if (avatar == 0)
            {
                into.LeftAnkle = ankle;
                into.LeftFoot = turns[(int)ik];
            }
            else
            {
                into.RightAnkle = ankle;
                into.RightFoot = turns[(int)ik];
            }
        }

        private static void Set(HumanPose into, AvatarBone bone, Quaternion[] turns, MmdBone from)
        {
            into.Rotations[(int)bone] = turns[(int)from];
        }

        private static (bool Left, bool Right) Ik(List<VmdIkKey> keys, int frame)
        {
            (bool, bool) on = (true, true);
            foreach (VmdIkKey key in keys)
            {
                if (key.Frame > frame)
                {
                    break;
                }

                on = (key.Left, key.Right);
            }

            return on;
        }

        // Every bone of the avatar the motion sets: rotations in the root's space leave none to its parent.
        private static IReadOnlyList<AvatarBone> Moved()
        {
            var bones = new List<AvatarBone>
            {
                AvatarBone.Hips, AvatarBone.Spine, AvatarBone.Chest, AvatarBone.UpperChest, AvatarBone.Neck, AvatarBone.Head,
                AvatarBone.LeftShoulder, AvatarBone.RightShoulder,
                AvatarBone.LeftUpperArm, AvatarBone.RightUpperArm, AvatarBone.LeftLowerArm, AvatarBone.RightLowerArm,
                AvatarBone.LeftHand, AvatarBone.RightHand,
                AvatarBone.LeftUpperLeg, AvatarBone.RightUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.RightLowerLeg,
                AvatarBone.LeftFoot, AvatarBone.RightFoot,
            };
            for (AvatarBone b = AvatarBone.LeftThumbProximal; b <= AvatarBone.RightLittleDistal; b++)
            {
                bones.Add(b);
            }

            return bones;
        }

        private static MmdBone[] Parents()
        {
            var parents = new MmdBone[Enum.GetValues(typeof(MmdBone)).Length];
            parents[(int)MmdBone.Root] = MmdBone.Root;
            parents[(int)MmdBone.Center] = MmdBone.Root;
            parents[(int)MmdBone.Groove] = MmdBone.Center;
            parents[(int)MmdBone.Waist] = MmdBone.Groove;
            parents[(int)MmdBone.Pelvis] = MmdBone.Waist;
            parents[(int)MmdBone.Spine] = MmdBone.Waist;
            parents[(int)MmdBone.Chest] = MmdBone.Spine;
            parents[(int)MmdBone.UpperChest] = MmdBone.Chest;
            parents[(int)MmdBone.Neck] = MmdBone.UpperChest;
            parents[(int)MmdBone.Head] = MmdBone.Neck;
            foreach (bool left in new[] { true, false })
            {
                int o = left ? 0 : MmdBone.RightShoulderP - MmdBone.LeftShoulderP;
                void P(MmdBone bone, MmdBone parent) => parents[(int)(bone + o)] = parent;
                MmdBone B(MmdBone leftBone) => leftBone + o;
                P(MmdBone.LeftShoulderP, MmdBone.UpperChest);
                P(MmdBone.LeftShoulder, B(MmdBone.LeftShoulderP));
                P(MmdBone.LeftUpperArm, B(MmdBone.LeftShoulder));
                P(MmdBone.LeftArmTwist, B(MmdBone.LeftUpperArm));
                P(MmdBone.LeftLowerArm, B(MmdBone.LeftArmTwist));
                P(MmdBone.LeftHandTwist, B(MmdBone.LeftLowerArm));
                P(MmdBone.LeftHand, B(MmdBone.LeftHandTwist));
                P(MmdBone.LeftThumb0, B(MmdBone.LeftHand));
                P(MmdBone.LeftThumb1, B(MmdBone.LeftThumb0));
                P(MmdBone.LeftThumb2, B(MmdBone.LeftThumb1));
                foreach (MmdBone first in new[] { MmdBone.LeftIndex1, MmdBone.LeftMiddle1, MmdBone.LeftRing1, MmdBone.LeftLittle1 })
                {
                    P(first, B(MmdBone.LeftHand));
                    P(first + 1, B(first));
                    P(first + 2, B(first + 1));
                }

                P(MmdBone.LeftUpperLeg, MmdBone.Pelvis);
                P(MmdBone.LeftLowerLeg, B(MmdBone.LeftUpperLeg));
                P(MmdBone.LeftFoot, B(MmdBone.LeftLowerLeg));
                P(MmdBone.LeftLegIkParent, MmdBone.Root);
                P(MmdBone.LeftLegIk, B(MmdBone.LeftLegIkParent));
            }

            return parents;
        }
    }

    /// <summary>
    /// The face shapes (as tracking reads a face, <see cref="FaceShape"/>) that MMD's usual morphs stand for, so
    /// a motion's face shows on every kind of face model the way a tracked face does. Pure.
    /// </summary>
    internal static class MmdMorphNames
    {
        private static readonly (FaceShape, float)[] s_none = Array.Empty<(FaceShape, float)>();
        private static readonly Dictionary<string, (FaceShape Shape, float Share)[]> s_shapes = Build();

        /// <summary>The face shapes <paramref name="morph"/> stands for and how much of each; none for a morph not known.</summary>
        public static IReadOnlyList<(FaceShape Shape, float Share)> Shapes(string morph)
        {
            return s_shapes.TryGetValue(MmdBoneNames.Narrow(morph), out (FaceShape, float)[] shapes) ? shapes : s_none;
        }

        private static Dictionary<string, (FaceShape, float)[]> Build()
        {
            (FaceShape, float)[] blink = { (FaceShape.EyeBlinkLeft, 1f), (FaceShape.EyeBlinkRight, 1f) };
            (FaceShape, float)[] winkLeft = { (FaceShape.EyeBlinkLeft, 1f) };
            (FaceShape, float)[] winkRight = { (FaceShape.EyeBlinkRight, 1f) };

            // 笑い closes the eyes in a smile; the mouth is a morph of its own, but a smile shows best with both.
            (FaceShape, float)[] laugh =
            {
                (FaceShape.EyeBlinkLeft, 0.8f), (FaceShape.EyeBlinkRight, 0.8f), (FaceShape.CheekSquintLeft, 1f), (FaceShape.CheekSquintRight, 1f),
                (FaceShape.EyeSquintLeft, 0.6f), (FaceShape.EyeSquintRight, 0.6f), (FaceShape.MouthSmileLeft, 0.5f), (FaceShape.MouthSmileRight, 0.5f),
            };
            (FaceShape, float)[] smile = { (FaceShape.MouthSmileLeft, 1f), (FaceShape.MouthSmileRight, 1f) };
            var names = new Dictionary<string, (FaceShape, float)[]>
            {
                ["まばたき"] = blink,
                ["ウィンク"] = winkLeft,
                ["ウインク"] = winkLeft,
                ["ウィンク2"] = winkLeft,
                ["ウインク2"] = winkLeft,
                ["ウィンク左"] = winkLeft,
                ["ウィンク右"] = winkRight,
                ["ウインク右"] = winkRight,
                ["ウィンク2右"] = winkRight,
                ["ウインク2右"] = winkRight,
                ["笑い"] = laugh,
                ["なごみ"] = new[] { (FaceShape.EyeBlinkLeft, 0.6f), (FaceShape.EyeBlinkRight, 0.6f) },
                ["じと目"] = new[] { (FaceShape.EyeBlinkLeft, 0.4f), (FaceShape.EyeBlinkRight, 0.4f) },
                ["びっくり"] = new[] { (FaceShape.EyeWideLeft, 1f), (FaceShape.EyeWideRight, 1f), (FaceShape.BrowInnerUp, 1f), (FaceShape.BrowOuterUpLeft, 1f), (FaceShape.BrowOuterUpRight, 1f) },
                ["あ"] = new[] { (FaceShape.JawOpen, 1f) },
                ["い"] = new[] { (FaceShape.MouthStretchLeft, 0.8f), (FaceShape.MouthStretchRight, 0.8f), (FaceShape.JawOpen, 0.2f) },
                ["う"] = new[] { (FaceShape.MouthPucker, 1f), (FaceShape.JawOpen, 0.15f) },
                ["え"] = new[] { (FaceShape.MouthStretchLeft, 0.5f), (FaceShape.MouthStretchRight, 0.5f), (FaceShape.JawOpen, 0.35f) },
                ["お"] = new[] { (FaceShape.MouthFunnel, 1f), (FaceShape.JawOpen, 0.45f) },
                ["にやり"] = smile,
                ["にっこり"] = smile,
                ["口角上げ"] = smile,
                ["∧"] = smile,
                ["にこり"] = new[] { (FaceShape.BrowInnerUp, 0.3f), (FaceShape.MouthSmileLeft, 0.3f), (FaceShape.MouthSmileRight, 0.3f) },
                ["怒り"] = new[] { (FaceShape.BrowDownLeft, 1f), (FaceShape.BrowDownRight, 1f) },
                ["困る"] = new[] { (FaceShape.BrowInnerUp, 1f) },
            };
            return names;
        }
    }
}
