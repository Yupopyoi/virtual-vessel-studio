using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// The FBX loader on the generated test files (tests/samples/fbx, VRChat avatar import detailed design 14):
    /// what it reads, and that the objects it makes match what Unity's own importer makes of the same file.
    /// </summary>
    public sealed class FbxSceneLoaderTests
    {
        private static FbxNode Node(string name, int parent)
        {
            return new FbxNode(name, parent, -1, Vector3.zero, Quaternion.identity, Vector3.one);
        }

        private static string SampleFolder =>
            Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "tests", "samples", "fbx"));

        private static string Sample(string name)
        {
            return Path.Combine(SampleFolder, name);
        }

        [Test]
        public void Read_TestRig_HasTheNodesAndMeshesOfTheFile()
        {
            FbxScene scene = FbxReader.Read(Sample("test-rig-yup-cm.fbx"), FbxReadOptions.Default);

            Assert.That(scene.Nodes.Select(n => n.Name), Is.EqualTo(new[]
            {
                "Armature", "Hips", "Spine", "Chest", "Neck", "Head", "Hair", "Tip", "Hair 1", "Prop", "UpperArm.L", "LowerArm.L", "Tip", "Hand.L",
                "UpperArm.R", "LowerArm.R", "Hand.R", "Body",
            }));
            FbxMesh body = scene.Meshes[scene.Nodes.Single(n => n.Name == "Body").Mesh];
            Assert.That(body.SubmeshMaterials, Is.EqualTo(new[] { "Cloth", "Skin" }));
            Assert.That(body.BoneNodes.Select(b => scene.Nodes[b].Name), Is.EqualTo(new[] { "Hips", "Spine", "Chest" }));
            Assert.That(body.BlendShapes.Select(s => s.Name), Is.EqualTo(new[] { "Smile", "Blink" }));
            Assert.That(body.BlendShapes[0].Frames.Select(f => f.Weight), Is.EqualTo(new[] { 50f, 100f }));
            Assert.That(body.Weights.All(w => Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) < 1e-5f), "weights add up to 1");
        }

        [Test]
        public void Read_MissingFile_FailsWithFileNotFound()
        {
            var exception = Assert.Throws<FbxReadException>(() => FbxReader.Read(Sample("missing.fbx"), FbxReadOptions.Default));

            Assert.That(exception.Problem, Is.EqualTo(FbxReadProblem.FileNotFound));
        }

        [Test]
        public void Read_NotFbx_FailsAsUnreadable()
        {
            string path = Path.Combine(Path.GetTempPath(), "vv-not-fbx-" + System.Guid.NewGuid().ToString("N") + ".fbx");
            File.WriteAllText(path, "This is not an FBX file.");
            try
            {
                var exception = Assert.Throws<FbxReadException>(() => FbxReader.Read(path, FbxReadOptions.Default));

                Assert.That(exception.Problem, Is.EqualTo(FbxReadProblem.Unreadable));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestCase("test-rig-yup-cm.fbx")]
        [TestCase("test-rig-zup-m.fbx")]
        public void Build_MatchesUnitysImporter(string file)
        {
            FbxScene scene = FbxReader.Read(Sample(file), FbxReadOptions.Default);
            using FbxSceneObjects ours = FbxSceneLoader.Build(scene, Path.GetFileNameWithoutExtension(file), true, name => new Material(Shader.Find("Hidden/InternalErrorShader")) { name = name });
            try
            {
                UnityFbxComparison.WithUnityImport(Sample(file), null, unity =>
                {
                    var differences = UnityFbxComparison.Compare(unity.transform, ours.Root.transform);

                    Assert.That(differences, Is.Empty, string.Join("\n", differences));
                });
            }
            finally
            {
                foreach (Renderer renderer in ours.Renderers.Where(r => r != null))
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        Object.DestroyImmediate(material);
                    }
                }
            }
        }

        [Test]
        public void Build_SkinnedBox_UsesTheBonesAndKeepsTheMeshInPlace()
        {
            FbxScene scene = FbxReader.Read(Sample("test-rig-zup-m.fbx"), FbxReadOptions.Default);
            using FbxSceneObjects objects = FbxSceneLoader.Build(scene, "rig", true, _ => null);

            var body = (SkinnedMeshRenderer)objects.Renderers[scene.Nodes.ToList().FindIndex(n => n.Name == "Body")];
            var baked = new Mesh();
            body.BakeMesh(baked);
            Bounds worldBounds = GeometryUtility.CalculateBounds(baked.vertices, body.transform.localToWorldMatrix);
            Object.DestroyImmediate(baked);

            Assert.That(body.bones.Select(b => b.name), Is.EqualTo(new[] { "Hips", "Spine", "Chest" }));
            Assert.That(body.rootBone.name, Is.EqualTo("Hips"));
            Assert.That(Vector3.Distance(worldBounds.center, new Vector3(0f, 1.1f, 0f)), Is.LessThan(1e-4f), $"centre {worldBounds.center}");
            Assert.That(Vector3.Distance(worldBounds.size, new Vector3(0.2f, 0.4f, 0.2f)), Is.LessThan(1e-4f), $"size {worldBounds.size}");
            Assert.That(objects.Renderers.Count(r => r is MeshRenderer), Is.EqualTo(1), "Prop has a plain renderer");
        }

        [Test]
        public void CreationOrder_PutsChildrenInNameOrderIgnoringCaseWhenSorting()
        {
            var nodes = new[]
            {
                Node("Armature", -1), Node("body", -1), Node("HAIR", -1), Node("Spine", 0), Node("Left leg_Adj", 0), Node("Left leg", 0),
            };

            Assert.That(FbxSceneLoader.CreationOrder(nodes, false), Is.EqualTo(new[] { 0, 3, 4, 5, 1, 2 }));
            Assert.That(FbxSceneLoader.CreationOrder(nodes, true), Is.EqualTo(new[] { 0, 5, 4, 3, 1, 2 }));
        }

        [Test]
        public void AsciiLowerCaseComparer_PutsUnderscoreBeforeLetters()
        {
            var names = new[] { "hair_side_L", "hair_BackUpr_L", "hair_sideBck_L", "hair_Back_L", "Hair_Ahoge_Root" };

            Assert.That(names.OrderBy(n => n, FbxSceneLoader.AsciiLowerCaseComparer.Instance),
                Is.EqualTo(new[] { "Hair_Ahoge_Root", "hair_Back_L", "hair_BackUpr_L", "hair_side_L", "hair_sideBck_L" }));
        }

        [Test]
        public void Dispose_DestroysTheObjectsAndMeshes()
        {
            FbxScene scene = FbxReader.Read(Sample("test-rig-yup-cm.fbx"), FbxReadOptions.Default);
            FbxSceneObjects objects = FbxSceneLoader.Build(scene, "rig", true, _ => null);
            Mesh[] meshes = objects.Meshes.ToArray();

            objects.Dispose();

            Assert.That(objects.Root == null, "root destroyed");
            Assert.That(meshes.All(m => m == null), "meshes destroyed");
        }
    }
}
