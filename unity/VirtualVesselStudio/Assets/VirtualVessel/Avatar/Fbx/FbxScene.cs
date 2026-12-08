using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.Fbx
{
    /// <summary>
    /// An FBX file's nodes and meshes in Unity's space (VRChat avatar import detailed design 6.5), as plain
    /// data: no Unity objects, so it can be made off the main thread. <see cref="FbxSceneLoader"/> turns it
    /// into objects.
    /// </summary>
    public sealed class FbxScene
    {
        public FbxScene(IReadOnlyList<FbxNode> nodes, IReadOnlyList<FbxMesh> meshes)
        {
            Nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
            Meshes = meshes ?? throw new ArgumentNullException(nameof(meshes));
        }

        /// <summary>Parents before children, siblings in file order: the order Unity numbers objects in (6.4).</summary>
        public IReadOnlyList<FbxNode> Nodes { get; }

        public IReadOnlyList<FbxMesh> Meshes { get; }
    }

    public sealed class FbxNode
    {
        public FbxNode(string name, int parent, int mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            Name = name ?? string.Empty;
            Parent = parent;
            Mesh = mesh;
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }

        /// <summary>The name Unity gives the node: as written, with repeated sibling names numbered.</summary>
        public string Name { get; }

        /// <summary>Index in <see cref="FbxScene.Nodes"/>; -1 for a top-level node, which goes under the root.</summary>
        public int Parent { get; }

        /// <summary>Index in <see cref="FbxScene.Meshes"/>, or -1.</summary>
        public int Mesh { get; }

        public Vector3 Position { get; }

        public Quaternion Rotation { get; }

        public Vector3 Scale { get; }
    }

    public sealed class FbxMesh
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>The name of the first node that uses the mesh.</summary>
        public string NodeName { get; set; } = string.Empty;

        public Vector3[] Positions { get; set; } = Array.Empty<Vector3>();

        public Vector3[] Normals { get; set; } = Array.Empty<Vector3>();

        /// <summary>Null when the file has none.</summary>
        public Vector2[] Uv0 { get; set; }

        public Vector2[] Uv1 { get; set; }

        public Color[] Colors { get; set; }

        /// <summary>The triangles of each submesh, clockwise.</summary>
        public int[][] Submeshes { get; set; } = Array.Empty<int[]>();

        /// <summary>The material name of each submesh; empty when it has none.</summary>
        public string[] SubmeshMaterials { get; set; } = Array.Empty<string>();

        /// <summary>The node index of each bone; -1 for a bone outside the tree. Empty without a skin.</summary>
        public int[] BoneNodes { get; set; } = Array.Empty<int>();

        public Matrix4x4[] BindPoses { get; set; } = Array.Empty<Matrix4x4>();

        /// <summary>Per vertex; null without a skin.</summary>
        public BoneWeight[] Weights { get; set; }

        public FbxBlendShape[] BlendShapes { get; set; } = Array.Empty<FbxBlendShape>();

        public bool IsSkinned => BoneNodes.Length > 0;
    }

    public sealed class FbxBlendShape
    {
        public FbxBlendShape(string name, IReadOnlyList<FbxBlendFrame> frames)
        {
            Name = name ?? string.Empty;
            Frames = frames ?? throw new ArgumentNullException(nameof(frames));
        }

        public string Name { get; }

        /// <summary>In increasing weight; the full shape is at 100.</summary>
        public IReadOnlyList<FbxBlendFrame> Frames { get; }
    }

    public sealed class FbxBlendFrame
    {
        public FbxBlendFrame(float weight, Vector3[] deltaPositions, Vector3[] deltaNormals)
        {
            Weight = weight;
            DeltaPositions = deltaPositions ?? throw new ArgumentNullException(nameof(deltaPositions));
            DeltaNormals = deltaNormals ?? throw new ArgumentNullException(nameof(deltaNormals));
        }

        public float Weight { get; }

        public Vector3[] DeltaPositions { get; }

        public Vector3[] DeltaNormals { get; }
    }
}
