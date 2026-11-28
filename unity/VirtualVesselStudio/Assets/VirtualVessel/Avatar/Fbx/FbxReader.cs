using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace VirtualVessel.Avatar.Fbx
{
    /// <summary>Unity's ModelImporter settings that change how an FBX file is read (detailed design 6.5).</summary>
    public readonly struct FbxReadOptions
    {
        public FbxReadOptions(float globalScale, bool useFileScale, long maxMemoryBytes = 0)
        {
            GlobalScale = globalScale;
            UseFileScale = useFileScale;
            MaxMemoryBytes = maxMemoryBytes;
        }

        /// <summary>Unity's defaults: scale 1, the file's units converted to meters, the plugin's memory limit.</summary>
        public static FbxReadOptions Default => new FbxReadOptions(1f, true);

        public float GlobalScale { get; }

        public bool UseFileScale { get; }

        /// <summary>0 for the plugin's default (2 GB, detailed design 10).</summary>
        public long MaxMemoryBytes { get; }
    }

    public enum FbxReadProblem
    {
        FileNotFound,

        /// <summary>Not an FBX file, or broken beyond repair.</summary>
        Unreadable,

        /// <summary>The memory limit was reached.</summary>
        TooLarge,

        Failed,

        /// <summary>VirtualVessel.Model.Native.dll is missing or does not match.</summary>
        PluginMissing,
    }

    public sealed class FbxReadException : Exception
    {
        public FbxReadException(FbxReadProblem problem, string message, Exception innerException = null)
            : base(message, innerException)
        {
            Problem = problem;
        }

        public FbxReadProblem Problem { get; }
    }

    /// <summary>
    /// Reads an FBX file with the model plugin (ufbx) into an <see cref="FbxScene"/>. Any thread; the
    /// plugin's copy is freed before returning, so nothing native outlives the call.
    /// </summary>
    public static class FbxReader
    {
        private const string Library = "VirtualVessel.Model.Native";
        private const int ApiVersion = 1;
        private const int MessageCapacity = 512;

        /// <exception cref="FbxReadException">The file cannot be read.</exception>
        public static FbxScene Read(string path, FbxReadOptions options)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            var nativeOptions = new NativeOptions
            {
                MaxMemoryBytes = (ulong)Math.Max(0L, options.MaxMemoryBytes),
                GlobalScale = options.GlobalScale,
                UseFileScale = options.UseFileScale ? 1 : 0,
            };
            var message = new byte[MessageCapacity];
            IntPtr model;
            int status;
            try
            {
                if (vv_model_api_version() != ApiVersion)
                {
                    throw new FbxReadException(FbxReadProblem.PluginMissing, $"{Library} has a different API version; build it with tools/native/build-model.ps1.");
                }

                status = vv_model_load(path, ref nativeOptions, out model, message, message.Length);
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                throw new FbxReadException(FbxReadProblem.PluginMissing, $"The model plugin {Library} is missing; build it with tools/native/build-model.ps1.", exception);
            }

            if (status != 0)
            {
                throw new FbxReadException(ProblemOf(status), $"Could not read the FBX file ({status}): {MessageText(message)}");
            }

            try
            {
                return Copy(model);
            }
            finally
            {
                vv_model_free(model);
            }
        }

        /// <summary>The problem for a status of vv_model_load (vv_model.h).</summary>
        internal static FbxReadProblem ProblemOf(int status)
        {
            switch (status)
            {
                case 2: return FbxReadProblem.FileNotFound;
                case 3: return FbxReadProblem.Unreadable;
                case 4: return FbxReadProblem.TooLarge;
                default: return FbxReadProblem.Failed;
            }
        }

        /// <summary>
        /// The names Unity's importer gives the nodes: a name repeated among siblings gets " 1", " 2", and so
        /// on, in file order (checked against Unity's import in FbxSceneLoaderTests). The same name under
        /// different parents is kept. Prefabs refer to the renamed objects (detailed design 6.4).
        /// </summary>
        internal static string[] UniqueSiblingNames(IReadOnlyList<string> names, IReadOnlyList<int> parents)
        {
            var result = new string[names.Count];
            var taken = new Dictionary<int, HashSet<string>>();
            var next = new Dictionary<(int, string), int>();
            for (int i = 0; i < names.Count; i++)
            {
                if (!taken.TryGetValue(parents[i], out HashSet<string> siblings))
                {
                    siblings = new HashSet<string>(StringComparer.Ordinal);
                    taken.Add(parents[i], siblings);
                }

                string name = names[i];
                if (siblings.Contains(name))
                {
                    next.TryGetValue((parents[i], names[i]), out int k);
                    do
                    {
                        k++;
                        name = names[i] + " " + k;
                    }
                    while (siblings.Contains(name));

                    next[(parents[i], names[i])] = k;
                }

                siblings.Add(name);
                result[i] = name;
            }

            return result;
        }

        internal static Vector3[] ToVectors3(float[] values)
        {
            var result = new Vector3[values.Length / 3];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
            }

            return result;
        }

        internal static Vector2[] ToVectors2(float[] values)
        {
            var result = new Vector2[values.Length / 2];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);
            }

            return result;
        }

        internal static Color[] ToColors(float[] values)
        {
            var result = new Color[values.Length / 4];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new Color(values[i * 4], values[i * 4 + 1], values[i * 4 + 2], values[i * 4 + 3]);
            }

            return result;
        }

        /// <summary>Column-major 4x4 matrices, 16 floats each, as Unity's Matrix4x4 stores them.</summary>
        internal static Matrix4x4[] ToMatrices(float[] values)
        {
            var result = new Matrix4x4[values.Length / 16];
            for (int i = 0; i < result.Length; i++)
            {
                int o = i * 16;
                result[i] = new Matrix4x4(
                    new Vector4(values[o], values[o + 1], values[o + 2], values[o + 3]),
                    new Vector4(values[o + 4], values[o + 5], values[o + 6], values[o + 7]),
                    new Vector4(values[o + 8], values[o + 9], values[o + 10], values[o + 11]),
                    new Vector4(values[o + 12], values[o + 13], values[o + 14], values[o + 15]));
            }

            return result;
        }

        /// <summary>Four bones per vertex, largest weight first.</summary>
        internal static BoneWeight[] ToBoneWeights(int[] indices, float[] weights)
        {
            var result = new BoneWeight[weights.Length / 4];
            for (int i = 0; i < result.Length; i++)
            {
                int o = i * 4;
                result[i] = new BoneWeight
                {
                    boneIndex0 = indices[o], weight0 = weights[o],
                    boneIndex1 = indices[o + 1], weight1 = weights[o + 1],
                    boneIndex2 = indices[o + 2], weight2 = weights[o + 2],
                    boneIndex3 = indices[o + 3], weight3 = weights[o + 3],
                };
            }

            return result;
        }

        private static FbxScene Copy(IntPtr model)
        {
            int nodeCount = vv_model_node_count(model);
            IntPtr nodes = vv_model_nodes(model);
            var native = new NativeNode[nodeCount];
            var names = new string[nodeCount];
            var parents = new int[nodeCount];
            int nodeSize = Marshal.SizeOf<NativeNode>();
            for (int i = 0; i < nodeCount; i++)
            {
                native[i] = Marshal.PtrToStructure<NativeNode>(nodes + i * nodeSize);
                names[i] = Text(native[i].Name);
                parents[i] = native[i].Parent;
            }

            string[] unityNames = UniqueSiblingNames(names, parents);
            var sceneNodes = new FbxNode[nodeCount];
            for (int i = 0; i < nodeCount; i++)
            {
                NativeNode n = native[i];
                sceneNodes[i] = new FbxNode(
                    unityNames[i], n.Parent, n.Mesh,
                    new Vector3(n.PositionX, n.PositionY, n.PositionZ),
                    new Quaternion(n.RotationX, n.RotationY, n.RotationZ, n.RotationW),
                    new Vector3(n.ScaleX, n.ScaleY, n.ScaleZ));
            }

            int meshCount = vv_model_mesh_count(model);
            IntPtr meshes = vv_model_meshes(model);
            var sceneMeshes = new FbxMesh[meshCount];
            int meshSize = Marshal.SizeOf<NativeMesh>();
            for (int i = 0; i < meshCount; i++)
            {
                sceneMeshes[i] = CopyMesh(Marshal.PtrToStructure<NativeMesh>(meshes + i * meshSize));
            }

            return new FbxScene(sceneNodes, sceneMeshes);
        }

        private static FbxMesh CopyMesh(NativeMesh m)
        {
            int vertices = m.VertexCount;
            var mesh = new FbxMesh
            {
                Name = Text(m.Name),
                NodeName = Text(m.NodeName),
                Positions = ToVectors3(Floats(m.Positions, vertices * 3)),
                Normals = ToVectors3(Floats(m.Normals, vertices * 3)),
                Uv0 = m.Uv0 != IntPtr.Zero ? ToVectors2(Floats(m.Uv0, vertices * 2)) : null,
                Uv1 = m.Uv1 != IntPtr.Zero ? ToVectors2(Floats(m.Uv1, vertices * 2)) : null,
                Colors = m.Colors != IntPtr.Zero ? ToColors(Floats(m.Colors, vertices * 4)) : null,
            };

            int[] starts = Ints(m.SubmeshStarts, m.SubmeshCount + 1);
            int[] indices = Ints(m.Indices, starts[m.SubmeshCount]);
            mesh.Submeshes = new int[m.SubmeshCount][];
            mesh.SubmeshMaterials = new string[m.SubmeshCount];
            for (int s = 0; s < m.SubmeshCount; s++)
            {
                mesh.Submeshes[s] = new int[starts[s + 1] - starts[s]];
                Array.Copy(indices, starts[s], mesh.Submeshes[s], 0, mesh.Submeshes[s].Length);
                mesh.SubmeshMaterials[s] = Text(Marshal.ReadIntPtr(m.SubmeshMaterials, s * IntPtr.Size));
            }

            if (m.BoneCount > 0)
            {
                mesh.BoneNodes = Ints(m.BoneNodes, m.BoneCount);
                mesh.BindPoses = ToMatrices(Floats(m.BindPoses, m.BoneCount * 16));
                mesh.Weights = ToBoneWeights(Ints(m.BoneIndices, vertices * 4), Floats(m.BoneWeights, vertices * 4));
            }

            mesh.BlendShapes = new FbxBlendShape[m.BlendShapeCount];
            int shapeSize = Marshal.SizeOf<NativeBlendShape>();
            int frameSize = Marshal.SizeOf<NativeBlendFrame>();
            for (int b = 0; b < m.BlendShapeCount; b++)
            {
                var shape = Marshal.PtrToStructure<NativeBlendShape>(m.BlendShapes + b * shapeSize);
                var frames = new FbxBlendFrame[shape.FrameCount];
                for (int f = 0; f < frames.Length; f++)
                {
                    var frame = Marshal.PtrToStructure<NativeBlendFrame>(shape.Frames + f * frameSize);
                    frames[f] = new FbxBlendFrame(
                        frame.Weight, ToVectors3(Floats(frame.DeltaPositions, vertices * 3)), ToVectors3(Floats(frame.DeltaNormals, vertices * 3)));
                }

                mesh.BlendShapes[b] = new FbxBlendShape(Text(shape.Name), frames);
            }

            return mesh;
        }

        private static float[] Floats(IntPtr source, int count)
        {
            var values = new float[count];
            if (count > 0)
            {
                Marshal.Copy(source, values, 0, count);
            }

            return values;
        }

        private static int[] Ints(IntPtr source, int count)
        {
            var values = new int[count];
            if (count > 0)
            {
                Marshal.Copy(source, values, 0, count);
            }

            return values;
        }

        private static string Text(IntPtr utf8)
        {
            return utf8 == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8);
        }

        private static string MessageText(byte[] message)
        {
            int length = Array.IndexOf(message, (byte)0);
            return Encoding.UTF8.GetString(message, 0, length < 0 ? message.Length : length);
        }

        // The structures of vv_model.h, field for field; the default sequential layout pads them as C does.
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
        private struct NativeBlendFrame
        {
            public float Weight;
            public IntPtr DeltaPositions;
            public IntPtr DeltaNormals;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBlendShape
        {
            public IntPtr Name;
            public int FrameCount;
            public IntPtr Frames;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMesh
        {
            public IntPtr Name;
            public IntPtr NodeName;
            public int VertexCount;
            public IntPtr Positions;
            public IntPtr Normals;
            public IntPtr Uv0;
            public IntPtr Uv1;
            public IntPtr Colors;
            public int SubmeshCount;
            public IntPtr SubmeshStarts;
            public IntPtr Indices;
            public IntPtr SubmeshMaterials;
            public int BoneCount;
            public IntPtr BoneNodes;
            public IntPtr BindPoses;
            public IntPtr BoneIndices;
            public IntPtr BoneWeights;
            public int BlendShapeCount;
            public IntPtr BlendShapes;
        }

        [DllImport(Library)]
        private static extern int vv_model_api_version();

        [DllImport(Library, CharSet = CharSet.Unicode)]
        private static extern int vv_model_load(
            [MarshalAs(UnmanagedType.LPWStr)] string path, ref NativeOptions options, out IntPtr model, byte[] message, int messageCapacity);

        [DllImport(Library)]
        private static extern void vv_model_free(IntPtr model);

        [DllImport(Library)]
        private static extern int vv_model_node_count(IntPtr model);

        [DllImport(Library)]
        private static extern IntPtr vv_model_nodes(IntPtr model);

        [DllImport(Library)]
        private static extern int vv_model_mesh_count(IntPtr model);

        [DllImport(Library)]
        private static extern IntPtr vv_model_meshes(IntPtr model);
    }
}
