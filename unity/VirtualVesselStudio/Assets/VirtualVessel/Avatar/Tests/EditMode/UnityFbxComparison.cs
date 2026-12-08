using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Compares what the FBX loader made with what Unity's own importer makes of the same file (VRChat
    /// avatar import detailed design 14): the tree, transforms, renderers, meshes, bones, bind poses, and
    /// blend shapes. Returns the differences as text, so a test can show all of them at once.
    /// </summary>
    internal static class UnityFbxComparison
    {
        private const string TempFolder = "Assets/VvFbxComparisonTemp";

        /// <summary>
        /// Imports a copy of the file (with its .meta, when given, so Unity uses the same settings) and
        /// calls <paramref name="use"/> with the imported model; the copy is deleted afterwards.
        /// </summary>
        public static void WithUnityImport(string fbxPath, string metaText, Action<GameObject> use)
        {
            string folder = TempFolder + "/" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(folder);
            string target = folder + "/" + Path.GetFileName(fbxPath);
            try
            {
                File.Copy(fbxPath, target);
                if (metaText != null)
                {
                    File.WriteAllText(target + ".meta", metaText);
                }

                AssetDatabase.ImportAsset(folder, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ImportRecursive);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(target);
                if (model == null)
                {
                    throw new InvalidOperationException($"Unity did not import {fbxPath}.");
                }

                use(model);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
                if (AssetDatabase.IsValidFolder(TempFolder) && AssetDatabase.FindAssets(string.Empty, new[] { TempFolder }).Length == 0)
                {
                    AssetDatabase.DeleteAsset(TempFolder);
                }
            }
        }

        /// <summary>
        /// The file IDs Unity gave the imported model's GameObjects, transforms, and renderers, against the
        /// IDs computed from their paths (detailed design 6.4), for the objects where they differ.
        /// </summary>
        public static List<string> CompareFileIds(GameObject unity)
        {
            var differences = new List<string>();
            foreach (Transform node in unity.GetComponentsInChildren<Transform>(true))
            {
                var path = new List<string>();
                for (Transform t = node; t != null && t != unity.transform; t = t.parent)
                {
                    path.Insert(0, t.name);
                }

                var objects = new List<(Object Target, string Key)>
                {
                    (node.gameObject, VirtualVessel.Avatar.UnityAssets.UnityFileId.GameObjectKey(path)),
                    (node, VirtualVessel.Avatar.UnityAssets.UnityFileId.ComponentKey(path, "Transform")),
                };
                foreach (Component component in node.GetComponents<Component>())
                {
                    if (component is Renderer || component is MeshFilter)
                    {
                        objects.Add((component, VirtualVessel.Avatar.UnityAssets.UnityFileId.ComponentKey(path, component.GetType().Name)));
                    }
                }

                foreach ((Object target, string key) in objects)
                {
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out string _, out long unityId))
                    {
                        continue;
                    }

                    long ours = VirtualVessel.Avatar.UnityAssets.UnityFileId.FromKey(key);
                    if (ours != unityId)
                    {
                        int collision = Enumerable.Range(1, 8).FirstOrDefault(c => VirtualVessel.Avatar.UnityAssets.UnityFileId.FromKey(key, c) == unityId);
                        differences.Add($"file ID of {key}: {unityId} in Unity, {ours} here" + (collision > 0 ? $" (collision number {collision})" : string.Empty));
                    }
                }
            }

            return differences;
        }

        public static List<string> Compare(Transform unity, Transform ours, float positionTolerance = 1e-4f, float angleTolerance = 0.05f)
        {
            var differences = new List<string>();
            CompareNode(unity, ours, string.Empty, differences, positionTolerance, angleTolerance, isRoot: true);
            return differences;
        }

        private static void CompareNode(
            Transform unity, Transform ours, string path, List<string> differences, float positionTolerance, float angleTolerance, bool isRoot)
        {
            string at = path.Length == 0 ? "(root)" : path;
            if (!isRoot)
            {
                float scale = Mathf.Max(1f, unity.localPosition.magnitude);
                if ((unity.localPosition - ours.localPosition).magnitude > positionTolerance * scale)
                {
                    differences.Add($"{at}: position {Format(unity.localPosition)} in Unity, {Format(ours.localPosition)} here");
                }

                if (Quaternion.Angle(unity.localRotation, ours.localRotation) > angleTolerance)
                {
                    differences.Add($"{at}: rotation {Format(unity.localRotation.eulerAngles)} in Unity, {Format(ours.localRotation.eulerAngles)} here");
                }

                if ((unity.localScale - ours.localScale).magnitude > 1e-4f * Mathf.Max(1f, unity.localScale.magnitude))
                {
                    differences.Add($"{at}: scale {Format(unity.localScale)} in Unity, {Format(ours.localScale)} here");
                }
            }

            CompareRenderer(unity, ours, at, differences, positionTolerance);

            List<string> unityChildren = ChildNames(unity);
            List<string> ourChildren = ChildNames(ours);
            if (!unityChildren.SequenceEqual(ourChildren))
            {
                differences.Add($"{at}: children [{string.Join(", ", unityChildren)}] in Unity, [{string.Join(", ", ourChildren)}] here");
            }

            for (int i = 0; i < Math.Min(unity.childCount, ours.childCount); i++)
            {
                Transform a = unity.GetChild(i);
                Transform b = ours.GetChild(i);
                if (a.name == b.name)
                {
                    CompareNode(a, b, path.Length == 0 ? a.name : path + "/" + a.name, differences, positionTolerance, angleTolerance, isRoot: false);
                }
            }
        }

        private static void CompareRenderer(Transform unity, Transform ours, string at, List<string> differences, float positionTolerance)
        {
            var unitySkinned = unity.GetComponent<SkinnedMeshRenderer>();
            var ourSkinned = ours.GetComponent<SkinnedMeshRenderer>();
            var unityFilter = unity.GetComponent<MeshFilter>();
            var ourFilter = ours.GetComponent<MeshFilter>();
            string unityKind = unitySkinned != null ? "SkinnedMeshRenderer" : unityFilter != null ? "MeshRenderer" : "none";
            string ourKind = ourSkinned != null ? "SkinnedMeshRenderer" : ourFilter != null ? "MeshRenderer" : "none";
            if (unityKind != ourKind)
            {
                differences.Add($"{at}: renderer {unityKind} in Unity, {ourKind} here");
                return;
            }

            Mesh unityMesh = unitySkinned != null ? unitySkinned.sharedMesh : unityFilter != null ? unityFilter.sharedMesh : null;
            Mesh ourMesh = ourSkinned != null ? ourSkinned.sharedMesh : ourFilter != null ? ourFilter.sharedMesh : null;
            if (unityMesh == null || ourMesh == null)
            {
                return;
            }

            if (unityMesh.name != ourMesh.name)
            {
                differences.Add($"{at}: mesh name '{unityMesh.name}' in Unity, '{ourMesh.name}' here");
            }

            if (unityMesh.subMeshCount != ourMesh.subMeshCount)
            {
                differences.Add($"{at}: {unityMesh.subMeshCount} submeshes in Unity, {ourMesh.subMeshCount} here");
            }
            else
            {
                for (int s = 0; s < unityMesh.subMeshCount; s++)
                {
                    uint unityCount = unityMesh.GetIndexCount(s);
                    uint ourCount = ourMesh.GetIndexCount(s);
                    if (unityCount != ourCount)
                    {
                        differences.Add($"{at}: submesh {s} has {unityCount} indices in Unity, {ourCount} here");
                    }
                }
            }

            Renderer unityRenderer = unity.GetComponent<Renderer>();
            Renderer ourRenderer = ours.GetComponent<Renderer>();
            string unityMaterials = string.Join(", ", unityRenderer.sharedMaterials.Select(m => m != null ? m.name : "-"));
            string ourMaterials = string.Join(", ", ourRenderer.sharedMaterials.Select(m => m != null ? m.name : "-"));
            if (unityMaterials != ourMaterials)
            {
                differences.Add($"{at}: materials [{unityMaterials}] in Unity, [{ourMaterials}] here");
            }

            Bounds unityBounds = unityMesh.bounds;
            Bounds ourBounds = ourMesh.bounds;
            float boundsTolerance = positionTolerance * Mathf.Max(1f, unityBounds.extents.magnitude);
            if ((unityBounds.center - ourBounds.center).magnitude > boundsTolerance || (unityBounds.size - ourBounds.size).magnitude > boundsTolerance)
            {
                differences.Add($"{at}: mesh bounds {unityBounds} in Unity, {ourBounds} here");
            }

            if (unitySkinned != null)
            {
                CompareSkin(unitySkinned, ourSkinned, at, differences, positionTolerance);
            }

            CompareBlendShapes(unityMesh, ourMesh, at, differences);
        }

        private static void CompareSkin(SkinnedMeshRenderer unity, SkinnedMeshRenderer ours, string at, List<string> differences, float positionTolerance)
        {
            string unityBones = string.Join(", ", unity.bones.Select(b => b != null ? b.name : "-"));
            string ourBones = string.Join(", ", ours.bones.Select(b => b != null ? b.name : "-"));
            if (unityBones != ourBones)
            {
                differences.Add($"{at}: bones [{unityBones}] in Unity, [{ourBones}] here");
                return;
            }

            Matrix4x4[] unityPoses = unity.sharedMesh.bindposes;
            Matrix4x4[] ourPoses = ours.sharedMesh.bindposes;
            for (int b = 0; b < Math.Min(unityPoses.Length, ourPoses.Length); b++)
            {
                float worst = 0f;
                for (int k = 0; k < 16; k++)
                {
                    float tolerance = k >= 12 ? positionTolerance * Mathf.Max(1f, Mathf.Abs(unityPoses[b][k])) : 1e-3f;
                    worst = Mathf.Max(worst, Mathf.Abs(unityPoses[b][k] - ourPoses[b][k]) / tolerance);
                }

                if (worst > 1f)
                {
                    differences.Add($"{at}: bind pose of {unity.bones[b].name} differs:\n  Unity {unityPoses[b]}\n  here {ourPoses[b]}");
                }
            }
        }

        private static void CompareBlendShapes(Mesh unity, Mesh ours, string at, List<string> differences)
        {
            string unityShapes = Describe(unity);
            string ourShapes = Describe(ours);
            if (unityShapes != ourShapes)
            {
                differences.Add($"{at}: blend shapes [{unityShapes}] in Unity, [{ourShapes}] here");
                return;
            }

            // Vertex orders differ, so the shapes are compared by how far they move the mesh in total.
            var unityDeltas = new Vector3[unity.vertexCount];
            var ourDeltas = new Vector3[ours.vertexCount];
            for (int s = 0; s < unity.blendShapeCount; s++)
            {
                for (int f = 0; f < unity.GetBlendShapeFrameCount(s); f++)
                {
                    unity.GetBlendShapeFrameVertices(s, f, unityDeltas, null, null);
                    ours.GetBlendShapeFrameVertices(s, f, ourDeltas, null, null);
                    Vector3 unityMax = MaxAbs(unityDeltas);
                    Vector3 ourMax = MaxAbs(ourDeltas);
                    if ((unityMax - ourMax).magnitude > 1e-4f * Mathf.Max(1f, unityMax.magnitude))
                    {
                        differences.Add($"{at}: blend shape {unity.GetBlendShapeName(s)} frame {f} moves up to {Format(unityMax)} in Unity, {Format(ourMax)} here");
                    }
                }
            }
        }

        private static string Describe(Mesh mesh)
        {
            var shapes = new List<string>();
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                var weights = new List<string>();
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    weights.Add(mesh.GetBlendShapeFrameWeight(s, f).ToString("0.###"));
                }

                shapes.Add($"{mesh.GetBlendShapeName(s)}@{string.Join("/", weights)}");
            }

            return string.Join(", ", shapes);
        }

        private static Vector3 MaxAbs(Vector3[] values)
        {
            var max = Vector3.zero;
            foreach (Vector3 v in values)
            {
                max = Vector3.Max(max, new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)));
            }

            return max;
        }

        private static List<string> ChildNames(Transform t)
        {
            var names = new List<string>();
            foreach (Transform child in t)
            {
                names.Add(child.name);
            }

            return names;
        }

        private static string Format(Vector3 v)
        {
            return $"({v.x:0.#####}, {v.y:0.#####}, {v.z:0.#####})";
        }
    }
}
