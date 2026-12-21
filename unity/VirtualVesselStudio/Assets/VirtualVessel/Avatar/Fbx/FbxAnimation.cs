using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace VirtualVessel.Avatar.Fbx
{
    /// <summary>One take of an animation file: its name and span, seconds on the file's clock.</summary>
    public readonly struct FbxTake
    {
        public FbxTake(string name, double begin, double end)
        {
            Name = name ?? string.Empty;
            Begin = begin;
            End = end;
        }

        public string Name { get; }

        public double Begin { get; }

        public double End { get; }
    }

    /// <summary>
    /// An FBX animation file read by the model plugin (avatar detailed design 7.12): the node tree at rest and
    /// its takes, sampled on request into local transforms in Unity's space, converted as avatars are. It holds
    /// the plugin's copy of the file until disposed. One thread at a time.
    /// </summary>
    public sealed class FbxAnimation : IDisposable
    {
        private const string Library = "VirtualVessel.Model.Native";
        private const int ApiVersion = 2;
        private const int MessageCapacity = 512;

        private readonly AnimationHandle _handle;
        private readonly float[] _rotations;
        private readonly float[] _positions;

        private FbxAnimation(AnimationHandle handle)
        {
            _handle = handle;
            int count = vv_model_animation_node_count(handle);
            IntPtr nodes = vv_model_animation_nodes(handle);
            var names = new string[count];
            var parents = new int[count];
            var native = new NativeNode[count];
            int nodeSize = Marshal.SizeOf<NativeNode>();
            for (int i = 0; i < count; i++)
            {
                native[i] = Marshal.PtrToStructure<NativeNode>(nodes + (i * nodeSize));
                names[i] = Text(native[i].Name);
                parents[i] = native[i].Parent;
            }

            string[] unityNames = FbxReader.UniqueSiblingNames(names, parents);
            var result = new FbxNode[count];
            for (int i = 0; i < count; i++)
            {
                NativeNode n = native[i];
                result[i] = new FbxNode(
                    unityNames[i], n.Parent, -1,
                    new Vector3(n.PositionX, n.PositionY, n.PositionZ),
                    new Quaternion(n.RotationX, n.RotationY, n.RotationZ, n.RotationW),
                    new Vector3(n.ScaleX, n.ScaleY, n.ScaleZ));
            }

            Nodes = result;
            FrameRate = vv_model_animation_frame_rate(handle);
            int takeCount = vv_model_animation_take_count(handle);
            IntPtr takes = vv_model_animation_takes(handle);
            int takeSize = Marshal.SizeOf<NativeTake>();
            var takeList = new FbxTake[takeCount];
            for (int i = 0; i < takeCount; i++)
            {
                NativeTake take = Marshal.PtrToStructure<NativeTake>(takes + (i * takeSize));
                takeList[i] = new FbxTake(Text(take.Name), take.TimeBegin, take.TimeEnd);
            }

            Takes = takeList;
            _rotations = new float[count * 4];
            _positions = new float[count * 3];
        }

        /// <summary>The nodes at rest, in the order and with the names of <see cref="FbxScene.Nodes"/>.</summary>
        public IReadOnlyList<FbxNode> Nodes { get; }

        /// <summary>Frames a second of the file's clock, which Unity's clip frame numbers count in; 0 when unknown.</summary>
        public double FrameRate { get; }

        public IReadOnlyList<FbxTake> Takes { get; }

        /// <summary>Reads an animation file already in memory. Any thread.</summary>
        /// <exception cref="FbxReadException">The bytes cannot be read.</exception>
        public static FbxAnimation Read(byte[] bytes, FbxReadOptions options)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            var nativeOptions = new NativeOptions
            {
                MaxMemoryBytes = (ulong)Math.Max(0L, options.MaxMemoryBytes),
                GlobalScale = options.GlobalScale,
                UseFileScale = options.UseFileScale ? 1 : 0,
            };
            var message = new byte[MessageCapacity];
            AnimationHandle handle;
            int status;
            try
            {
                if (vv_model_api_version() != ApiVersion)
                {
                    throw new FbxReadException(FbxReadProblem.PluginMissing, $"{Library} has a different API version; build it with tools/native/build-model.ps1.");
                }

                status = vv_model_animation_load_memory(bytes, (ulong)bytes.Length, ref nativeOptions, out handle, message, message.Length);
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                throw new FbxReadException(FbxReadProblem.PluginMissing, $"The model plugin {Library} is missing; build it with tools/native/build-model.ps1.", exception);
            }

            if (status != 0)
            {
                handle.Dispose();
                int length = Array.IndexOf(message, (byte)0);
                string text = System.Text.Encoding.UTF8.GetString(message, 0, length < 0 ? message.Length : length);
                throw new FbxReadException(FbxReader.ProblemOf(status), $"Could not read the FBX animation ({status}): {text}");
            }

            try
            {
                return new FbxAnimation(handle);
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Writes every node's local rotation and position at <paramref name="seconds"/> on the file's clock in
        /// <paramref name="take"/> into the caller's arrays, one per node.
        /// </summary>
        public void Sample(int take, double seconds, Quaternion[] rotations, Vector3[] positions)
        {
            if (_handle.IsClosed)
            {
                throw new ObjectDisposedException(nameof(FbxAnimation));
            }

            if (take < 0 || take >= Takes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(take));
            }

            if (rotations == null || positions == null || rotations.Length < Nodes.Count || positions.Length < Nodes.Count)
            {
                throw new ArgumentException("There must be a rotation and a position per node.");
            }

            if (vv_model_animation_sample(_handle, take, seconds, _rotations, _positions, Nodes.Count) != 0)
            {
                throw new FbxReadException(FbxReadProblem.Failed, "The FBX animation could not be sampled.");
            }

            for (int i = 0; i < Nodes.Count; i++)
            {
                rotations[i] = new Quaternion(_rotations[i * 4], _rotations[(i * 4) + 1], _rotations[(i * 4) + 2], _rotations[(i * 4) + 3]);
                positions[i] = new Vector3(_positions[i * 3], _positions[(i * 3) + 1], _positions[(i * 3) + 2]);
            }
        }

        public void Dispose()
        {
            _handle.Dispose();
        }

        private static string Text(IntPtr utf8)
        {
            return utf8 == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8);
        }

        private sealed class AnimationHandle : SafeHandle
        {
            public AnimationHandle()
                : base(IntPtr.Zero, true)
            {
            }

            public override bool IsInvalid => handle == IntPtr.Zero;

            protected override bool ReleaseHandle()
            {
                vv_model_animation_free(handle);
                return true;
            }
        }

        // The structures of vv_model.h, field for field, as in FbxReader.
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeOptions
        {
            public ulong MaxMemoryBytes;
            public double GlobalScale;
            public int UseFileScale;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeNode
        {
            public IntPtr Name;
            public int Parent;
            public int Mesh;
            public float PositionX, PositionY, PositionZ;
            public float RotationX, RotationY, RotationZ, RotationW;
            public float ScaleX, ScaleY, ScaleZ;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeTake
        {
            public IntPtr Name;
            public double TimeBegin;
            public double TimeEnd;
        }

        [DllImport(Library)]
        private static extern int vv_model_api_version();

        [DllImport(Library)]
        private static extern int vv_model_animation_load_memory(
            byte[] data, ulong size, ref NativeOptions options, out AnimationHandle animation, byte[] message, int messageCapacity);

        [DllImport(Library)]
        private static extern void vv_model_animation_free(IntPtr animation);

        [DllImport(Library)]
        private static extern int vv_model_animation_node_count(AnimationHandle animation);

        [DllImport(Library)]
        private static extern IntPtr vv_model_animation_nodes(AnimationHandle animation);

        [DllImport(Library)]
        private static extern double vv_model_animation_frame_rate(AnimationHandle animation);

        [DllImport(Library)]
        private static extern int vv_model_animation_take_count(AnimationHandle animation);

        [DllImport(Library)]
        private static extern IntPtr vv_model_animation_takes(AnimationHandle animation);

        [DllImport(Library)]
        private static extern int vv_model_animation_sample(
            AnimationHandle animation, int take, double time, float[] rotations, float[] positions, int nodeCount);
    }
}
