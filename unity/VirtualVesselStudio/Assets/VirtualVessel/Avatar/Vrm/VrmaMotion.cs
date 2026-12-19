using System;
using System.Collections.Generic;
using System.Text;
using UniGLTF;
using Vrma = UniGLTF.Extensions.VRMC_vrm_animation;
using UniJSON;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Vrm
{
    /// <summary>How a channel's keys are joined (glTF's sampler interpolation).</summary>
    internal enum VrmaInterpolation
    {
        Linear,
        Step,
        CubicSpline,
    }

    /// <summary>One animated value of one node: its key times, seconds, and its values as glTF stores them.</summary>
    internal sealed class VrmaChannel
    {
        public VrmaChannel(int node, bool rotation, VrmaInterpolation interpolation, float[] times, float[] values)
        {
            Node = node;
            Rotation = rotation;
            Interpolation = interpolation;
            Times = times;
            Values = values;
        }

        public int Node { get; }

        /// <summary>A rotation (4 values a key); otherwise a translation (3).</summary>
        public bool Rotation { get; }

        public VrmaInterpolation Interpolation { get; }

        public float[] Times { get; }

        /// <summary>The values in glTF's space; three per key (in-tangent, value, out-tangent) for a cubic spline.</summary>
        public float[] Values { get; }

        public int Width => Rotation ? 4 : 3;
    }

    /// <summary>
    /// What a VRM animation (VRMA) holds, read from its file and independent of UniGLTF's objects: the node tree
    /// at rest, in Unity's space, the animated channels, which node is which humanoid bone, and which node
    /// carries which expression.
    /// </summary>
    internal sealed class VrmaClip
    {
        public VrmaClip(int[] parents, Vector3[] restPositions, Quaternion[] restRotations, IReadOnlyList<VrmaChannel> channels, IReadOnlyDictionary<AvatarBone, int> bones, IReadOnlyDictionary<string, int> expressions)
        {
            Parents = parents;
            RestPositions = restPositions;
            RestRotations = restRotations;
            Channels = channels;
            Bones = bones;
            Expressions = expressions;
        }

        /// <summary>Each node's parent; -1 for a root. Parents come before their children.</summary>
        public int[] Parents { get; }

        public Vector3[] RestPositions { get; }

        public Quaternion[] RestRotations { get; }

        public IReadOnlyList<VrmaChannel> Channels { get; }

        public IReadOnlyDictionary<AvatarBone, int> Bones { get; }

        /// <summary>VRM's preset expression names (happy, aa, blink, ...) and the nodes whose X translation is their weight.</summary>
        public IReadOnlyDictionary<string, int> Expressions { get; }
    }

    /// <summary>
    /// Reads VRM animations (VRMA, avatar detailed design 7.12): a glTF binary with the VRMC_vrm_animation
    /// extension. The file is untrusted input, so the container and every accessor are read here with bounds
    /// checked in managed code, and only UniGLTF's JSON reading is used.
    /// </summary>
    public static class VrmaMotionReader
    {
        /// <summary>The largest VRMA file read, bytes: far above a long motion.</summary>
        public const int MaxBytes = 64 * 1024 * 1024;

        /// <summary>The most nodes read: a humanoid and its expressions, with room to spare.</summary>
        public const int MaxNodes = 4096;

        private const uint GlbMagic = 0x46546C67;
        private const uint JsonChunk = 0x4E4F534A;
        private const uint BinChunk = 0x004E4942;
        private const int Float = 5126;

        /// <summary>Null when <paramref name="bytes"/> look like a VRM animation, or why not. Reads only the container. Pure.</summary>
        public static string Check(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != GlbMagic)
            {
                return "The file is not a glTF binary.";
            }

            if (bytes.Length > MaxBytes)
            {
                return "The file is larger than the limit.";
            }

            try
            {
                (int offset, int length) = Chunks(bytes).Json;
                string json = Encoding.UTF8.GetString(bytes, offset, length);
                return json.Contains(Vrma.VRMC_vrm_animation.ExtensionName) ? null : "The glTF file is not a VRM animation.";
            }
            catch (MotionFormatException exception)
            {
                return exception.Message;
            }
        }

        /// <summary>
        /// Reads <paramref name="bytes"/> and returns the work that turns them into poses. Any thread. Throws
        /// <see cref="MotionFormatException"/> for bytes it cannot read.
        /// </summary>
        public static Func<HumanMotion> Parse(byte[] bytes)
        {
            VrmaClip clip = ReadClip(bytes);
            return () => VrmaConversion.Convert(clip);
        }

        public static HumanMotion Read(byte[] bytes)
        {
            return Parse(bytes)();
        }

        internal static VrmaClip ReadClip(byte[] bytes)
        {
            string problem = Check(bytes);
            if (problem != null)
            {
                throw new MotionFormatException(problem);
            }

            ((int Offset, int Length) json, (int Offset, int Length) bin) = Chunks(bytes);
            glTF gltf;
            Vrma.VRMC_vrm_animation animation;
            try
            {
                gltf = UniGLTF.GltfDeserializer.Deserialize(new ArraySegment<byte>(bytes, json.Offset, json.Length).ParseAsJson());
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                throw new MotionFormatException($"The glTF JSON could not be read: {exception.Message}");
            }

            if (!Vrma.GltfDeserializer.TryGet(gltf.extensions, out animation) || animation?.Humanoid?.HumanBones == null)
            {
                throw new MotionFormatException("The VRM animation has no humanoid.");
            }

            var accessors = new Accessors(gltf, bytes, bin.Offset, bin.Length);
            int[] parents = Parents(gltf);
            int count = parents.Length;
            var positions = new Vector3[count];
            var rotations = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                (positions[i], rotations[i]) = Rest(gltf.nodes[i]);
            }

            var bones = Bones(animation.Humanoid.HumanBones, count);
            if (!bones.ContainsKey(AvatarBone.Hips))
            {
                throw new MotionFormatException("The VRM animation has no hips.");
            }

            var expressions = Expressions(animation.Expressions?.Preset, count);
            return new VrmaClip(Order(parents, out int[] order, out int[] index), Reorder(positions, order), Reorder(rotations, order), Channels(gltf, accessors, index), Renumber(bones, index), Renumber(expressions, index));
        }

        private static ((int Offset, int Length) Json, (int Offset, int Length) Bin) Chunks(byte[] bytes)
        {
            uint declared = BitConverter.ToUInt32(bytes, 8);
            if (declared > bytes.Length)
            {
                throw new MotionFormatException("The glTF binary is cut short.");
            }

            (int, int) json = (-1, 0);
            (int, int) bin = (-1, 0);
            long at = 12;
            while (at + 8 <= declared)
            {
                uint length = BitConverter.ToUInt32(bytes, (int)at);
                uint type = BitConverter.ToUInt32(bytes, (int)at + 4);
                long start = at + 8;
                if (start + length > declared)
                {
                    throw new MotionFormatException("A glTF chunk runs past the file.");
                }

                if (type == JsonChunk && json.Item1 < 0)
                {
                    json = ((int)start, (int)length);
                }
                else if (type == BinChunk && bin.Item1 < 0)
                {
                    bin = ((int)start, (int)length);
                }

                at = start + length;
            }

            if (json.Item1 < 0)
            {
                throw new MotionFormatException("The glTF binary has no JSON.");
            }

            return (json, bin);
        }

        // Each node's parent from the children lists; a node with two parents or a loop is refused.
        private static int[] Parents(glTF gltf)
        {
            int count = gltf.nodes?.Count ?? 0;
            if (count == 0 || count > MaxNodes)
            {
                throw new MotionFormatException($"The VRM animation has {count} nodes.");
            }

            var parents = new int[count];
            for (int i = 0; i < count; i++)
            {
                parents[i] = -1;
            }

            for (int i = 0; i < count; i++)
            {
                foreach (int child in gltf.nodes[i].children ?? Array.Empty<int>())
                {
                    if (child < 0 || child >= count || child == i || parents[child] >= 0)
                    {
                        throw new MotionFormatException("The glTF node tree is broken.");
                    }

                    parents[child] = i;
                }
            }

            return parents;
        }

        // The nodes with parents before children: order[new] = old, index[old] = new; the parents renumbered.
        private static int[] Order(int[] parents, out int[] order, out int[] index)
        {
            int count = parents.Length;
            var children = new List<int>[count];
            var roots = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (parents[i] < 0)
                {
                    roots.Add(i);
                }
                else
                {
                    (children[parents[i]] ??= new List<int>()).Add(i);
                }
            }

            var sorted = new List<int>(count);
            var stack = new Stack<int>(roots);
            while (stack.Count > 0)
            {
                int node = stack.Pop();
                sorted.Add(node);
                foreach (int child in children[node] ?? (IEnumerable<int>)Array.Empty<int>())
                {
                    stack.Push(child);
                }
            }

            if (sorted.Count != count)
            {
                // Nodes in a loop are never reached from a root.
                throw new MotionFormatException("The glTF node tree has a loop.");
            }

            order = sorted.ToArray();
            index = new int[count];
            for (int i = 0; i < count; i++)
            {
                index[order[i]] = i;
            }

            var renumbered = new int[count];
            for (int i = 0; i < count; i++)
            {
                int parent = parents[order[i]];
                renumbered[i] = parent < 0 ? -1 : index[parent];
            }

            return renumbered;
        }

        private static T[] Reorder<T>(T[] values, int[] order)
        {
            var reordered = new T[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                reordered[i] = values[order[i]];
            }

            return reordered;
        }

        private static Dictionary<TKey, int> Renumber<TKey>(Dictionary<TKey, int> nodes, int[] index)
        {
            var renumbered = new Dictionary<TKey, int>(nodes.Count);
            foreach (KeyValuePair<TKey, int> pair in nodes)
            {
                renumbered[pair.Key] = index[pair.Value];
            }

            return renumbered;
        }

        // A node at rest, in Unity's space.
        private static (Vector3, Quaternion) Rest(glTFNode node)
        {
            if (node.matrix != null && node.matrix.Length == 16)
            {
                float[] m = node.matrix;
                var matrix = new Matrix4x4(
                    new Vector4(m[0], m[1], m[2], m[3]),
                    new Vector4(m[4], m[5], m[6], m[7]),
                    new Vector4(m[8], m[9], m[10], m[11]),
                    new Vector4(m[12], m[13], m[14], m[15]));
                Vector3 position = matrix.GetColumn(3);
                Quaternion turn = matrix.ValidTRS() ? matrix.rotation : Quaternion.identity;
                return (VrmaConversion.Position(position.x, position.y, position.z), VrmaConversion.Rotation(turn.x, turn.y, turn.z, turn.w));
            }

            float[] t = node.translation;
            float[] r = node.rotation;
            Vector3 at = t != null && t.Length == 3 ? VrmaConversion.Position(t[0], t[1], t[2]) : Vector3.zero;
            Quaternion rotation = r != null && r.Length == 4 ? VrmaConversion.Rotation(r[0], r[1], r[2], r[3]) : Quaternion.identity;
            return (at, rotation);
        }

        private static List<VrmaChannel> Channels(glTF gltf, Accessors accessors, int[] index)
        {
            var channels = new List<VrmaChannel>();
            if (gltf.animations == null || gltf.animations.Count == 0)
            {
                return channels;
            }

            // A VRM animation holds one animation.
            glTFAnimation animation = gltf.animations[0];
            foreach (glTFAnimationChannel channel in animation.channels ?? new List<glTFAnimationChannel>())
            {
                int node = channel.target?.node ?? -1;
                string path = channel.target?.path;
                bool rotation = path == "rotation";
                if (node < 0 || node >= index.Length || !(rotation || path == "translation"))
                {
                    continue;
                }

                if (channel.sampler < 0 || animation.samplers == null || channel.sampler >= animation.samplers.Count)
                {
                    throw new MotionFormatException("A glTF animation channel has no sampler.");
                }

                glTFAnimationSampler sampler = animation.samplers[channel.sampler];
                VrmaInterpolation interpolation = sampler.interpolation switch
                {
                    "STEP" => VrmaInterpolation.Step,
                    "CUBICSPLINE" => VrmaInterpolation.CubicSpline,
                    _ => VrmaInterpolation.Linear,
                };
                float[] times = accessors.Floats(sampler.input, 1);
                int width = rotation ? 4 : 3;
                float[] values = accessors.Floats(sampler.output, width);
                int perKey = interpolation == VrmaInterpolation.CubicSpline ? width * 3 : width;
                if (times.Length == 0 || values.Length != times.Length * perKey || !Ascending(times))
                {
                    throw new MotionFormatException("A glTF animation channel's keys do not match.");
                }

                channels.Add(new VrmaChannel(index[node], rotation, interpolation, times, values));
            }

            return channels;
        }

        private static bool Ascending(float[] times)
        {
            for (int i = 0; i < times.Length; i++)
            {
                if (!float.IsFinite(times[i]) || times[i] < 0f || (i > 0 && times[i] < times[i - 1]))
                {
                    return false;
                }
            }

            return true;
        }

        private static Dictionary<AvatarBone, int> Bones(Vrma.HumanBones bones, int count)
        {
            var nodes = new Dictionary<AvatarBone, int>();
            void Add(AvatarBone bone, Vrma.HumanBone human)
            {
                if (human?.Node is int node && node >= 0 && node < count)
                {
                    nodes[bone] = node;
                }
            }

            Add(AvatarBone.Hips, bones.Hips);
            Add(AvatarBone.Spine, bones.Spine);
            Add(AvatarBone.Chest, bones.Chest);
            Add(AvatarBone.UpperChest, bones.UpperChest);
            Add(AvatarBone.Neck, bones.Neck);
            Add(AvatarBone.Head, bones.Head);
            Add(AvatarBone.Jaw, bones.Jaw);
            Add(AvatarBone.LeftUpperLeg, bones.LeftUpperLeg);
            Add(AvatarBone.LeftLowerLeg, bones.LeftLowerLeg);
            Add(AvatarBone.LeftFoot, bones.LeftFoot);
            Add(AvatarBone.LeftToes, bones.LeftToes);
            Add(AvatarBone.RightUpperLeg, bones.RightUpperLeg);
            Add(AvatarBone.RightLowerLeg, bones.RightLowerLeg);
            Add(AvatarBone.RightFoot, bones.RightFoot);
            Add(AvatarBone.RightToes, bones.RightToes);
            Add(AvatarBone.LeftShoulder, bones.LeftShoulder);
            Add(AvatarBone.LeftUpperArm, bones.LeftUpperArm);
            Add(AvatarBone.LeftLowerArm, bones.LeftLowerArm);
            Add(AvatarBone.LeftHand, bones.LeftHand);
            Add(AvatarBone.RightShoulder, bones.RightShoulder);
            Add(AvatarBone.RightUpperArm, bones.RightUpperArm);
            Add(AvatarBone.RightLowerArm, bones.RightLowerArm);
            Add(AvatarBone.RightHand, bones.RightHand);

            // VRM's thumb metacarpal is Unity's thumb proximal, as when a VRM avatar is loaded.
            Add(AvatarBone.LeftThumbProximal, bones.LeftThumbMetacarpal);
            Add(AvatarBone.LeftThumbIntermediate, bones.LeftThumbProximal);
            Add(AvatarBone.LeftThumbDistal, bones.LeftThumbDistal);
            Add(AvatarBone.LeftIndexProximal, bones.LeftIndexProximal);
            Add(AvatarBone.LeftIndexIntermediate, bones.LeftIndexIntermediate);
            Add(AvatarBone.LeftIndexDistal, bones.LeftIndexDistal);
            Add(AvatarBone.LeftMiddleProximal, bones.LeftMiddleProximal);
            Add(AvatarBone.LeftMiddleIntermediate, bones.LeftMiddleIntermediate);
            Add(AvatarBone.LeftMiddleDistal, bones.LeftMiddleDistal);
            Add(AvatarBone.LeftRingProximal, bones.LeftRingProximal);
            Add(AvatarBone.LeftRingIntermediate, bones.LeftRingIntermediate);
            Add(AvatarBone.LeftRingDistal, bones.LeftRingDistal);
            Add(AvatarBone.LeftLittleProximal, bones.LeftLittleProximal);
            Add(AvatarBone.LeftLittleIntermediate, bones.LeftLittleIntermediate);
            Add(AvatarBone.LeftLittleDistal, bones.LeftLittleDistal);
            Add(AvatarBone.RightThumbProximal, bones.RightThumbMetacarpal);
            Add(AvatarBone.RightThumbIntermediate, bones.RightThumbProximal);
            Add(AvatarBone.RightThumbDistal, bones.RightThumbDistal);
            Add(AvatarBone.RightIndexProximal, bones.RightIndexProximal);
            Add(AvatarBone.RightIndexIntermediate, bones.RightIndexIntermediate);
            Add(AvatarBone.RightIndexDistal, bones.RightIndexDistal);
            Add(AvatarBone.RightMiddleProximal, bones.RightMiddleProximal);
            Add(AvatarBone.RightMiddleIntermediate, bones.RightMiddleIntermediate);
            Add(AvatarBone.RightMiddleDistal, bones.RightMiddleDistal);
            Add(AvatarBone.RightRingProximal, bones.RightRingProximal);
            Add(AvatarBone.RightRingIntermediate, bones.RightRingIntermediate);
            Add(AvatarBone.RightRingDistal, bones.RightRingDistal);
            Add(AvatarBone.RightLittleProximal, bones.RightLittleProximal);
            Add(AvatarBone.RightLittleIntermediate, bones.RightLittleIntermediate);
            Add(AvatarBone.RightLittleDistal, bones.RightLittleDistal);
            return nodes;
        }

        private static Dictionary<string, int> Expressions(Vrma.Preset preset, int count)
        {
            var nodes = new Dictionary<string, int>();
            if (preset == null)
            {
                return nodes;
            }

            void Add(string name, Vrma.Expression expression)
            {
                if (expression?.Node is int node && node >= 0 && node < count)
                {
                    nodes[name] = node;
                }
            }

            Add("happy", preset.Happy);
            Add("angry", preset.Angry);
            Add("sad", preset.Sad);
            Add("relaxed", preset.Relaxed);
            Add("surprised", preset.Surprised);
            Add("aa", preset.Aa);
            Add("ih", preset.Ih);
            Add("ou", preset.Ou);
            Add("ee", preset.Ee);
            Add("oh", preset.Oh);
            Add("blink", preset.Blink);
            Add("blinkLeft", preset.BlinkLeft);
            Add("blinkRight", preset.BlinkRight);
            return nodes;
        }

        /// <summary>The float accessors of a glTF binary, each read with its bounds checked against the binary chunk.</summary>
        private sealed class Accessors
        {
            private readonly glTF _gltf;
            private readonly byte[] _bytes;
            private readonly int _binOffset;
            private readonly int _binLength;

            public Accessors(glTF gltf, byte[] bytes, int binOffset, int binLength)
            {
                _gltf = gltf;
                _bytes = bytes;
                _binOffset = binOffset;
                _binLength = binLength;
            }

            public float[] Floats(int accessorIndex, int width)
            {
                if (_gltf.accessors == null || accessorIndex < 0 || accessorIndex >= _gltf.accessors.Count)
                {
                    throw new MotionFormatException("A glTF accessor is missing.");
                }

                glTFAccessor accessor = _gltf.accessors[accessorIndex];
                if ((int)accessor.componentType != Float || accessor.TypeCount != width || accessor.count < 0 || accessor.sparse != null || accessor.bufferView is not int viewIndex)
                {
                    throw new MotionFormatException("A glTF accessor is not plain floats.");
                }

                if (_gltf.bufferViews == null || viewIndex < 0 || viewIndex >= _gltf.bufferViews.Count || _binOffset < 0)
                {
                    throw new MotionFormatException("A glTF buffer view is missing.");
                }

                glTFBufferView view = _gltf.bufferViews[viewIndex];
                long element = width * 4L;
                long stride = view.byteStride > 0 ? view.byteStride : element;
                long start = (long)view.byteOffset + accessor.byteOffset.GetValueOrDefault();
                long needed = accessor.count == 0 ? 0 : ((accessor.count - 1) * stride) + element;
                if (view.buffer != 0 || view.byteOffset < 0 || view.byteLength < 0 || accessor.byteOffset < 0 || stride < element
                    || (long)view.byteOffset + view.byteLength > _binLength || start + needed > (long)view.byteOffset + view.byteLength)
                {
                    throw new MotionFormatException("A glTF accessor runs past its data.");
                }

                var values = new float[accessor.count * width];
                for (int i = 0; i < accessor.count; i++)
                {
                    long at = _binOffset + start + (i * stride);
                    for (int c = 0; c < width; c++)
                    {
                        values[(i * width) + c] = BitConverter.ToSingle(_bytes, (int)(at + (c * 4)));
                    }
                }

                return values;
            }
        }
    }

    /// <summary>A VRM animation's nodes over time, turned into poses (avatar detailed design 7.12). Pure.</summary>
    internal static class VrmaConversion
    {
        /// <summary>The longest motion read: as long as VMD's limit.</summary>
        public const float MaxSeconds = 20f * 60f;

        /// <summary>glTF's position in Unity's space: glTF is right-handed, and its X turns around (as UniVRM loads it).</summary>
        public static Vector3 Position(float x, float y, float z)
        {
            return new Vector3(-x, y, z);
        }

        public static Quaternion Rotation(float x, float y, float z, float w)
        {
            var turn = new Quaternion(x, -y, -z, w);
            float length = Mathf.Sqrt((turn.x * turn.x) + (turn.y * turn.y) + (turn.z * turn.z) + (turn.w * turn.w));
            return length > 1e-6f && float.IsFinite(length)
                ? new Quaternion(turn.x / length, turn.y / length, turn.z / length, turn.w / length)
                : Quaternion.identity;
        }

        public static HumanMotion Convert(VrmaClip clip)
        {
            float seconds = 0f;
            foreach (VrmaChannel channel in clip.Channels)
            {
                seconds = Mathf.Max(seconds, channel.Times[channel.Times.Length - 1]);
            }

            if (seconds > MaxSeconds)
            {
                throw new MotionFormatException($"The motion is {seconds:0} seconds long, beyond the limit.");
            }

            int count = clip.Parents.Length;
            var localPositions = new Vector3[count];
            var localRotations = new Quaternion[count];
            var worldPositions = new Vector3[count];
            var worldRotations = new Quaternion[count];

            // The rest pose's world, from which each bone's turn is measured.
            Array.Copy(clip.RestPositions, localPositions, count);
            Array.Copy(clip.RestRotations, localRotations, count);
            World(clip.Parents, localPositions, localRotations, worldPositions, worldRotations);
            var restWorld = (Quaternion[])worldRotations.Clone();
            int hips = clip.Bones[AvatarBone.Hips];
            Vector3 restHips = worldPositions[hips];

            List<(AvatarBone Bone, AvatarBone From)> followers = Followers(clip.Bones);
            int frames = Mathf.FloorToInt(seconds * HumanMotion.FramesPerSecond) + 1;
            var poses = new HumanPose[frames];
            var cursors = new int[clip.Channels.Count];
            float[] expressionValues = new float[3];
            for (int f = 0; f < frames; f++)
            {
                float time = f / HumanMotion.FramesPerSecond;
                Array.Copy(clip.RestPositions, localPositions, count);
                Array.Copy(clip.RestRotations, localRotations, count);
                for (int c = 0; c < clip.Channels.Count; c++)
                {
                    VrmaChannel channel = clip.Channels[c];
                    if (channel.Rotation)
                    {
                        localRotations[channel.Node] = SampleRotation(channel, time, ref cursors[c]);
                    }
                    else
                    {
                        Vector3 raw = SampleVector(channel, time, ref cursors[c]);
                        localPositions[channel.Node] = Position(raw.x, raw.y, raw.z);
                    }
                }

                World(clip.Parents, localPositions, localRotations, worldPositions, worldRotations);
                var pose = new HumanPose { LeftReaches = false, RightReaches = false };
                foreach (KeyValuePair<AvatarBone, int> bone in clip.Bones)
                {
                    pose.Rotations[(int)bone.Key] = worldRotations[bone.Value] * Quaternion.Inverse(restWorld[bone.Value]);
                }

                foreach ((AvatarBone bone, AvatarBone from) in followers)
                {
                    pose.Rotations[(int)bone] = pose.Rotations[(int)from];
                }

                pose.Hips = worldPositions[hips] - restHips;
                Face(clip, localPositions, pose.Face);
                poses[f] = pose;
            }

            var moved = new List<AvatarBone>(clip.Bones.Keys);
            foreach ((AvatarBone bone, AvatarBone _) in followers)
            {
                moved.Add(bone);
            }

            moved.Sort();
            var faceNodes = new HashSet<int>(clip.Expressions.Values);
            bool hasFace = false;
            foreach (VrmaChannel channel in clip.Channels)
            {
                hasFace |= !channel.Rotation && faceNodes.Contains(channel.Node);
            }

            return new HumanMotion(poses, moved, AvatarBodyShape.TypicalHeight, hasFace, restHips.y);
        }

        /// <summary>
        /// The bones the animation does not name, each with the nearest named bone above it, whose turn it takes:
        /// as when UniVRM plays an animation, a bone it leaves out keeps its rest pose under its parent. The
        /// avatar sets every bone in its root's space, so without this a chest or forearm left out would stay as
        /// it was while the bones around it turn. The eyes and jaw are the face's. Pure.
        /// </summary>
        public static List<(AvatarBone Bone, AvatarBone From)> Followers(IReadOnlyDictionary<AvatarBone, int> named)
        {
            var followers = new List<(AvatarBone, AvatarBone)>();
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                var bone = (AvatarBone)i;
                if (named.ContainsKey(bone) || bone == AvatarBone.LeftEye || bone == AvatarBone.RightEye || bone == AvatarBone.Jaw)
                {
                    continue;
                }

                for (AvatarBone? above = ParentOf(bone); above.HasValue; above = ParentOf(above.Value))
                {
                    if (named.ContainsKey(above.Value))
                    {
                        followers.Add((bone, above.Value));
                        break;
                    }
                }
            }

            return followers;
        }

        /// <summary>The humanoid bone above <paramref name="bone"/>; null for the hips. Pure.</summary>
        public static AvatarBone? ParentOf(AvatarBone bone)
        {
            switch (bone)
            {
                case AvatarBone.Hips:
                    return null;
                case AvatarBone.Spine:
                case AvatarBone.LeftUpperLeg:
                case AvatarBone.RightUpperLeg:
                    return AvatarBone.Hips;
                case AvatarBone.Chest:
                    return AvatarBone.Spine;
                case AvatarBone.UpperChest:
                    return AvatarBone.Chest;
                case AvatarBone.Neck:
                case AvatarBone.LeftShoulder:
                case AvatarBone.RightShoulder:
                    return AvatarBone.UpperChest;
                case AvatarBone.Head:
                    return AvatarBone.Neck;
                case AvatarBone.LeftEye:
                case AvatarBone.RightEye:
                case AvatarBone.Jaw:
                    return AvatarBone.Head;
                case AvatarBone.LeftLowerLeg:
                    return AvatarBone.LeftUpperLeg;
                case AvatarBone.RightLowerLeg:
                    return AvatarBone.RightUpperLeg;
                case AvatarBone.LeftFoot:
                    return AvatarBone.LeftLowerLeg;
                case AvatarBone.RightFoot:
                    return AvatarBone.RightLowerLeg;
                case AvatarBone.LeftToes:
                    return AvatarBone.LeftFoot;
                case AvatarBone.RightToes:
                    return AvatarBone.RightFoot;
                case AvatarBone.LeftUpperArm:
                    return AvatarBone.LeftShoulder;
                case AvatarBone.RightUpperArm:
                    return AvatarBone.RightShoulder;
                case AvatarBone.LeftLowerArm:
                    return AvatarBone.LeftUpperArm;
                case AvatarBone.RightLowerArm:
                    return AvatarBone.RightUpperArm;
                case AvatarBone.LeftHand:
                    return AvatarBone.LeftLowerArm;
                case AvatarBone.RightHand:
                    return AvatarBone.RightLowerArm;
                default:
                    // The fingers: the first joint hangs from the hand, the others from the joint before.
                    if (!IsFinger(bone))
                    {
                        return null;
                    }

                    int index = (int)bone;
                    bool left = bone <= AvatarBone.LeftLittleDistal;

                    int joint = (index - (int)(left ? AvatarBone.LeftThumbProximal : AvatarBone.RightThumbProximal)) % 3;
                    return joint == 0 ? (left ? AvatarBone.LeftHand : AvatarBone.RightHand) : (AvatarBone)(index - 1);
            }
        }

        private static bool IsFinger(AvatarBone bone)
        {
            return (bone >= AvatarBone.LeftThumbProximal && bone <= AvatarBone.LeftLittleDistal)
                || (bone >= AvatarBone.RightThumbProximal && bone <= AvatarBone.RightLittleDistal);
        }

        /// <summary>The face shapes a VRM expression stands for and how much of each.</summary>
        public static IReadOnlyList<(FaceShape Shape, float Share)> Shapes(string expression)
        {
            return expression switch
            {
                "happy" => new[] { (FaceShape.MouthSmileLeft, 1f), (FaceShape.MouthSmileRight, 1f), (FaceShape.CheekSquintLeft, 1f), (FaceShape.CheekSquintRight, 1f) },
                "angry" => new[] { (FaceShape.BrowDownLeft, 1f), (FaceShape.BrowDownRight, 1f) },
                "sad" => new[] { (FaceShape.BrowInnerUp, 1f), (FaceShape.MouthFrownLeft, 1f), (FaceShape.MouthFrownRight, 1f) },
                "relaxed" => new[] { (FaceShape.EyeBlinkLeft, 0.5f), (FaceShape.EyeBlinkRight, 0.5f), (FaceShape.MouthSmileLeft, 0.5f), (FaceShape.MouthSmileRight, 0.5f) },
                "surprised" => new[] { (FaceShape.EyeWideLeft, 1f), (FaceShape.EyeWideRight, 1f), (FaceShape.BrowInnerUp, 1f), (FaceShape.BrowOuterUpLeft, 1f), (FaceShape.BrowOuterUpRight, 1f) },
                "aa" => new[] { (FaceShape.JawOpen, 1f) },
                "ih" => new[] { (FaceShape.MouthStretchLeft, 0.5f), (FaceShape.MouthStretchRight, 0.5f), (FaceShape.JawOpen, 0.3f) },
                "ou" => new[] { (FaceShape.MouthPucker, 1f), (FaceShape.JawOpen, 0.15f) },
                "ee" => new[] { (FaceShape.MouthStretchLeft, 1f), (FaceShape.MouthStretchRight, 1f), (FaceShape.JawOpen, 0.15f) },
                "oh" => new[] { (FaceShape.MouthFunnel, 1f), (FaceShape.JawOpen, 0.7f) },
                "blink" => new[] { (FaceShape.EyeBlinkLeft, 1f), (FaceShape.EyeBlinkRight, 1f) },
                "blinkLeft" => new[] { (FaceShape.EyeBlinkLeft, 1f) },
                "blinkRight" => new[] { (FaceShape.EyeBlinkRight, 1f) },
                _ => Array.Empty<(FaceShape, float)>(),
            };
        }

        // Each expression's weight is its node's X translation as glTF stores it (Unity's X is turned around).
        private static void Face(VrmaClip clip, Vector3[] localPositions, float[] into)
        {
            foreach (KeyValuePair<string, int> expression in clip.Expressions)
            {
                float weight = Mathf.Clamp01(-localPositions[expression.Value].x);
                if (weight <= 0f)
                {
                    continue;
                }

                foreach ((FaceShape shape, float share) in Shapes(expression.Key))
                {
                    into[(int)shape] = Mathf.Max(into[(int)shape], Mathf.Clamp01(weight * share));
                }
            }
        }

        // Parents come before their children, so one pass finds every node's world.
        private static void World(int[] parents, Vector3[] localPositions, Quaternion[] localRotations, Vector3[] positions, Quaternion[] rotations)
        {
            for (int i = 0; i < parents.Length; i++)
            {
                int parent = parents[i];
                if (parent < 0)
                {
                    positions[i] = localPositions[i];
                    rotations[i] = localRotations[i];
                }
                else
                {
                    positions[i] = positions[parent] + (rotations[parent] * localPositions[i]);
                    rotations[i] = rotations[parent] * localRotations[i];
                }
            }
        }

        // The key at or before time, moving on from where the last frame's search ended; frames only go forward.
        private static int Key(float[] times, float time, ref int cursor)
        {
            if (cursor >= times.Length || times[cursor] > time)
            {
                cursor = 0;
            }

            while (cursor + 1 < times.Length && times[cursor + 1] <= time)
            {
                cursor++;
            }

            return cursor;
        }

        private static Quaternion SampleRotation(VrmaChannel channel, float time, ref int cursor)
        {
            Vector4 raw = Sample(channel, time, ref cursor);
            return Rotation(raw.x, raw.y, raw.z, raw.w);
        }

        private static Vector3 SampleVector(VrmaChannel channel, float time, ref int cursor)
        {
            Vector4 raw = Sample(channel, time, ref cursor);
            return new Vector3(raw.x, raw.y, raw.z);
        }

        // The channel's raw value at time, held before the first key and after the last.
        private static Vector4 Sample(VrmaChannel channel, float time, ref int cursor)
        {
            float[] times = channel.Times;
            int key = Key(times, time, ref cursor);
            if (time <= times[0])
            {
                return Value(channel, 0);
            }

            if (key + 1 >= times.Length || channel.Interpolation == VrmaInterpolation.Step)
            {
                return Value(channel, key);
            }

            float span = times[key + 1] - times[key];
            float t = span > 0f ? Mathf.Clamp01((time - times[key]) / span) : 0f;
            if (channel.Interpolation == VrmaInterpolation.CubicSpline)
            {
                return Hermite(channel, key, t, span);
            }

            Vector4 from = Value(channel, key);
            Vector4 to = Value(channel, key + 1);
            if (!channel.Rotation)
            {
                return Vector4.Lerp(from, to, t);
            }

            Quaternion turn = Quaternion.Slerp(new Quaternion(from.x, from.y, from.z, from.w).normalized, new Quaternion(to.x, to.y, to.z, to.w).normalized, t);
            return new Vector4(turn.x, turn.y, turn.z, turn.w);
        }

        // glTF's cubic spline: in-tangent, value, out-tangent per key.
        private static Vector4 Hermite(VrmaChannel channel, int key, float t, float span)
        {
            Vector4 v0 = Value(channel, key, 1);
            Vector4 b0 = Value(channel, key, 2);
            Vector4 a1 = Value(channel, key + 1, 0);
            Vector4 v1 = Value(channel, key + 1, 1);
            float t2 = t * t;
            float t3 = t2 * t;
            return ((2f * t3) - (3f * t2) + 1f) * v0
                + ((t3 - (2f * t2) + t) * span * b0)
                + (((-2f * t3) + (3f * t2)) * v1)
                + ((t3 - t2) * span * a1);
        }

        private static Vector4 Value(VrmaChannel channel, int key, int part = -1)
        {
            int width = channel.Width;
            int at = channel.Interpolation == VrmaInterpolation.CubicSpline
                ? ((key * 3) + (part < 0 ? 1 : part)) * width
                : key * width;
            float[] v = channel.Values;
            return new Vector4(v[at], v[at + 1], v[at + 2], width == 4 ? v[at + 3] : 0f);
        }
    }
}
