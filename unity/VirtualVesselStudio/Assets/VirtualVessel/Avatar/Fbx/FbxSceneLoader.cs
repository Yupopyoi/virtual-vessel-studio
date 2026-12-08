using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Fbx
{
    /// <summary>
    /// The objects made from an <see cref="FbxScene"/>: the root, one transform per node, the meshes, and
    /// the renderers. Disposing destroys the root and every mesh.
    /// </summary>
    public sealed class FbxSceneObjects : IDisposable
    {
        private readonly Mesh[] _meshes;

        internal FbxSceneObjects(GameObject root, Transform[] nodes, Mesh[] meshes, Renderer[] renderers)
        {
            Root = root;
            Nodes = nodes;
            _meshes = meshes;
            Meshes = meshes;
            Renderers = renderers;
        }

        public GameObject Root { get; }

        /// <summary>In the order of <see cref="FbxScene.Nodes"/>.</summary>
        public IReadOnlyList<Transform> Nodes { get; }

        /// <summary>In the order of <see cref="FbxScene.Meshes"/>.</summary>
        public IReadOnlyList<Mesh> Meshes { get; }

        /// <summary>One per node with a mesh; null for the other nodes, in the order of <see cref="Nodes"/>.</summary>
        public IReadOnlyList<Renderer> Renderers { get; }

        public void Dispose()
        {
            foreach (Mesh mesh in _meshes)
            {
                Destroy(mesh);
            }

            Destroy(Root);
        }

        private static void Destroy(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (UnityEngine.Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }
    }

    /// <summary>
    /// Makes Unity objects from an <see cref="FbxScene"/> the way Unity's importer lays out an FBX file
    /// (VRChat avatar import detailed design 6.5): a root named after the file, the top-level nodes under it,
    /// a SkinnedMeshRenderer for a mesh with bones or blend shapes and a MeshRenderer for the others. Main
    /// thread only.
    /// </summary>
    public static class FbxSceneLoader
    {
        /// <param name="sortHierarchyByName">Unity's sortHierarchyByName: children in name order, not file order.</param>
        /// <param name="materialFor">The material for a submesh's material name; null leaves the slot empty.</param>
        public static FbxSceneObjects Build(FbxScene scene, string rootName, bool sortHierarchyByName, Func<string, Material> materialFor)
        {
            if (scene == null)
            {
                throw new ArgumentNullException(nameof(scene));
            }

            var root = new GameObject(rootName);
            var nodes = new Transform[scene.Nodes.Count];
            var meshes = new Mesh[scene.Meshes.Count];
            var renderers = new Renderer[scene.Nodes.Count];
            try
            {
                // Parents are made before children, and each child is added after the siblings that come
                // before it, so the creation order sets the sibling order.
                foreach (int i in CreationOrder(scene.Nodes, sortHierarchyByName))
                {
                    FbxNode node = scene.Nodes[i];
                    var transform = new GameObject(node.Name).transform;
                    transform.SetParent(node.Parent >= 0 ? nodes[node.Parent] : root.transform, false);
                    transform.localPosition = node.Position;
                    transform.localRotation = node.Rotation;
                    transform.localScale = node.Scale;
                    nodes[i] = transform;
                }

                for (int i = 0; i < meshes.Length; i++)
                {
                    meshes[i] = BuildMesh(scene.Meshes[i]);
                }

                for (int i = 0; i < nodes.Length; i++)
                {
                    int meshIndex = scene.Nodes[i].Mesh;
                    if (meshIndex >= 0 && meshIndex < meshes.Length)
                    {
                        renderers[i] = AddRenderer(nodes[i].gameObject, scene.Meshes[meshIndex], meshes[meshIndex], nodes, root.transform, materialFor);
                    }
                }
            }
            catch
            {
                new FbxSceneObjects(root, nodes, meshes, renderers).Dispose();
                throw;
            }

            return new FbxSceneObjects(root, nodes, meshes, renderers);
        }

        private static Mesh BuildMesh(FbxMesh source)
        {
            // Unity's importer names a mesh after the node that uses it.
            var mesh = new Mesh { name = source.NodeName.Length > 0 ? source.NodeName : source.Name };
            if (source.Positions.Length > ushort.MaxValue)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(source.Positions);
            mesh.SetNormals(source.Normals);
            if (source.Uv0 != null)
            {
                mesh.SetUVs(0, source.Uv0);
            }

            if (source.Uv1 != null)
            {
                mesh.SetUVs(1, source.Uv1);
            }

            if (source.Colors != null)
            {
                mesh.SetColors(source.Colors);
            }

            mesh.subMeshCount = source.Submeshes.Length;
            for (int s = 0; s < source.Submeshes.Length; s++)
            {
                mesh.SetTriangles(source.Submeshes[s], s, false);
            }

            if (source.IsSkinned)
            {
                mesh.boneWeights = source.Weights;
                mesh.bindposes = source.BindPoses;
            }

            foreach (FbxBlendShape shape in source.BlendShapes)
            {
                foreach (FbxBlendFrame frame in shape.Frames)
                {
                    mesh.AddBlendShapeFrame(shape.Name, frame.Weight, frame.DeltaPositions, frame.DeltaNormals, null);
                }
            }

            mesh.RecalculateBounds();
            if (source.Uv0 != null)
            {
                mesh.RecalculateTangents();
            }

            return mesh;
        }

        private static Renderer AddRenderer(
            GameObject target, FbxMesh source, Mesh mesh, Transform[] nodes, Transform root, Func<string, Material> materialFor)
        {
            var materials = new Material[source.SubmeshMaterials.Length];
            for (int s = 0; s < materials.Length; s++)
            {
                materials[s] = materialFor?.Invoke(source.SubmeshMaterials[s]);
            }

            if (!source.IsSkinned && source.BlendShapes.Length == 0)
            {
                target.AddComponent<MeshFilter>().sharedMesh = mesh;
                var plain = target.AddComponent<MeshRenderer>();
                plain.sharedMaterials = materials;
                return plain;
            }

            var skinned = target.AddComponent<SkinnedMeshRenderer>();
            var bones = new Transform[source.BoneNodes.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                int node = source.BoneNodes[b];
                bones[b] = node >= 0 && node < nodes.Length ? nodes[node] : root;
            }

            skinned.sharedMesh = mesh;
            skinned.bones = bones;
            skinned.rootBone = RootBone(bones, root);
            skinned.sharedMaterials = materials;
            skinned.localBounds = BoundsIn(skinned.rootBone != null ? skinned.rootBone : target.transform, target.transform, mesh.bounds);
            return skinned;
        }

        /// <summary>
        /// The nodes from parents down, with each node's children in file order, or in name order ignoring
        /// case as Unity's sortHierarchyByName does (checked against Unity's import of the developer's avatars:
        /// "body" before "HAIR", "hair_Back_L" before "hair_BackUpr_L", Japanese names after Latin ones). Pure.
        /// </summary>
        internal static int[] CreationOrder(IReadOnlyList<FbxNode> nodes, bool sortByName)
        {
            var children = new List<int>[nodes.Count + 1];
            for (int i = 0; i < children.Length; i++)
            {
                children[i] = new List<int>();
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                int parent = nodes[i].Parent;
                children[parent >= 0 && parent < nodes.Count ? parent + 1 : 0].Add(i);
            }

            if (sortByName)
            {
                foreach (List<int> list in children)
                {
                    // A stable sort: names that differ only in case keep file order.
                    List<int> sorted = list.OrderBy(i => nodes[i].Name, AsciiLowerCaseComparer.Instance).ToList();
                    list.Clear();
                    list.AddRange(sorted);
                }
            }

            var order = new List<int>(nodes.Count);
            var stack = new Stack<int>();
            for (int c = children[0].Count - 1; c >= 0; c--)
            {
                stack.Push(children[0][c]);
            }

            while (stack.Count > 0)
            {
                int node = stack.Pop();
                order.Add(node);
                List<int> below = children[node + 1];
                for (int c = below.Count - 1; c >= 0; c--)
                {
                    stack.Push(below[c]);
                }
            }

            return order.ToArray();
        }

        /// <summary>
        /// Compares names as C's strcasecmp does: character codes, with ASCII letters lowered first, so '_'
        /// comes before letters.
        /// </summary>
        internal sealed class AsciiLowerCaseComparer : IComparer<string>
        {
            public static readonly AsciiLowerCaseComparer Instance = new AsciiLowerCaseComparer();

            public int Compare(string x, string y)
            {
                if (ReferenceEquals(x, y))
                {
                    return 0;
                }

                if (x == null || y == null)
                {
                    return x == null ? -1 : 1;
                }

                int length = Math.Min(x.Length, y.Length);
                for (int i = 0; i < length; i++)
                {
                    int a = Lower(x[i]);
                    int b = Lower(y[i]);
                    if (a != b)
                    {
                        return a - b;
                    }
                }

                return x.Length - y.Length;
            }

            private static int Lower(char c)
            {
                return c >= 'A' && c <= 'Z' ? c + ('a' - 'A') : c;
            }
        }

        /// <summary>The bone nearest the root, as the reference for the renderer's bounds.</summary>
        internal static Transform RootBone(IReadOnlyList<Transform> bones, Transform root)
        {
            Transform best = null;
            int bestDepth = int.MaxValue;
            foreach (Transform bone in bones)
            {
                if (bone == null)
                {
                    continue;
                }

                int depth = 0;
                for (Transform t = bone; t != null && t != root; t = t.parent)
                {
                    depth++;
                }

                if (depth < bestDepth)
                {
                    best = bone;
                    bestDepth = depth;
                }
            }

            return best;
        }

        /// <summary>The mesh's bounds, given in the mesh node's space, as seen from <paramref name="space"/>.</summary>
        private static Bounds BoundsIn(Transform space, Transform meshNode, Bounds bounds)
        {
            Matrix4x4 toSpace = space.worldToLocalMatrix * meshNode.localToWorldMatrix;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            var result = new Bounds(toSpace.MultiplyPoint3x4(bounds.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var p = new Vector3((corner & 1) != 0 ? max.x : min.x, (corner & 2) != 0 ? max.y : min.y, (corner & 4) != 0 ? max.z : min.z);
                result.Encapsulate(toSpace.MultiplyPoint3x4(p));
            }

            return result;
        }
    }
}
