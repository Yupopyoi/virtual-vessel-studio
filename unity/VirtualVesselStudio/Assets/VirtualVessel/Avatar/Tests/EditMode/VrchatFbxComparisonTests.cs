using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.Vrchat;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Every FBX file in the developer's VRChat avatar packages, read by the FBX loader and by Unity's own
    /// importer with the file's own .meta, and compared (VRChat avatar import detailed design 14,
    /// UnityImportComparison). The packages stay outside the repository, as their terms forbid
    /// redistribution: set VV_VRC_PACKAGES to their paths, separated by ';'. Explicit, as it takes minutes.
    /// </summary>
    [Explicit("Needs the developer's avatar packages (VV_VRC_PACKAGES) and takes minutes.")]
    public sealed class VrchatFbxComparisonTests
    {
        private static IEnumerable<string> Packages()
        {
            string list = Environment.GetEnvironmentVariable("VV_VRC_PACKAGES");
            return string.IsNullOrEmpty(list) ? new[] { "(VV_VRC_PACKAGES is not set)" } : list.Split(';').Where(p => p.Length > 0);
        }

        [TestCaseSource(nameof(Packages))]
        public void EveryFbx_MatchesUnitysImporter(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            string cache = Path.Combine(Path.GetTempPath(), "vv-fbx-comparison-" + Guid.NewGuid().ToString("N"));
            var report = new List<string>();
            int compared = 0;
            try
            {
                UnityPackageReader reader = UnityPackageReader.Extract(package, cache, UnityPackageLimits.Default);
                foreach (UnityAsset asset in reader.Assets.Values.Where(a => a.PathName.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) && a.BodyFile != null))
                {
                    ModelImporterSettings settings = ModelImporterSettings.Parse(UnityYaml.ParseSingle(asset.MetaText, UnityYamlLimits.Default));
                    string fbx = Path.Combine(cache, "compare", asset.Guid, Path.GetFileName(asset.PathName));
                    Directory.CreateDirectory(Path.GetDirectoryName(fbx));
                    File.Copy(asset.BodyFile, fbx);

                    FbxScene scene = FbxReader.Read(fbx, new FbxReadOptions(settings.Meshes.GlobalScale, settings.Meshes.UseFileScale));
                    using FbxSceneObjects ours = FbxSceneLoader.Build(scene, Path.GetFileNameWithoutExtension(fbx), settings.Meshes.SortHierarchyByName, name => null);
                    UnityFbxComparison.WithUnityImport(fbx, asset.MetaText, unity =>
                    {
                        List<string> differences = UnityFbxComparison.Compare(unity.transform, ours.Root.transform, positionTolerance: 1e-3f, angleTolerance: 0.1f)
                            .Where(d => !d.Contains(": materials ["))
                            .ToList();
                        differences.AddRange(UnityFbxComparison.CompareFileIds(unity));
                        report.Add($"{asset.PathName} (globalScale {settings.Meshes.GlobalScale}, useFileScale {settings.Meshes.UseFileScale}, bakeAxisConversion {settings.Meshes.BakeAxisConversion}): " +
                            $"{scene.Nodes.Count} nodes, {scene.Meshes.Count} meshes, {differences.Count} differences");
                        report.AddRange(differences.Take(40).Select(d => "  " + d));
                        if (differences.Count > 40)
                        {
                            report.Add($"  ... and {differences.Count - 40} more");
                        }
                    });
                    compared++;
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(cache, true);
                }
                catch (IOException)
                {
                }
            }

            string text = string.Join("\n", report);
            Debug.Log($"[FBX comparison] {Path.GetFileName(package)}\n{text}");
            Assert.That(compared, Is.GreaterThan(0), "the package has an FBX file");
            Assert.That(report.Where(line => line.StartsWith("  ")), Is.Empty, text);
        }

        [TestCaseSource(nameof(Packages))]
        /// <remarks>
        /// Changes to objects the model does not have are reported, not failed: the IDs of the built model are
        /// checked against Unity's own in EveryFbx_MatchesUnitysImporter, so these are changes left from an
        /// older version of the FBX, which Unity ignores too (avatar C has 38 on 2026-11-28).
        /// </remarks>
        public void PrefabChanges_ApplyToTheBuiltModel(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            string cache = Path.Combine(Path.GetTempPath(), "vv-prefab-changes-" + Guid.NewGuid().ToString("N"));
            var report = new List<string>();
            int applied = 0;
            try
            {
                UnityPackageReader reader = UnityPackageReader.Extract(package, cache, UnityPackageLimits.Default);
                var resolver = new PrefabResolver(reader.Assets, UnityYamlLimits.Default, 64L << 20);
                foreach (AvatarCandidate candidate in VrchatPackageScanner.FindCandidates(reader.Assets))
                {
                    VrchatAvatarDescription description = VrchatAvatarReader.Read(resolver, reader.Assets, candidate.Id, 64L << 20).Description;
                    UnityAsset model = description != null && description.ModelGuid != null && reader.Assets.TryGetValue(description.ModelGuid, out UnityAsset m) ? m : null;
                    if (model == null || model.BodyFile == null)
                    {
                        report.Add($"{candidate.Name}: no model");
                        continue;
                    }

                    ModelMeshSettings settings = resolver.Model(model.Guid).Meshes;
                    FbxScene scene = FbxReader.Read(model.BodyFile, new FbxReadOptions(settings.GlobalScale, settings.UseFileScale));
                    using FbxSceneObjects built = FbxSceneLoader.Build(scene, "model", settings.SortHierarchyByName, _ => null);
                    ModelOverrideResult result = VrchatModelOverrides.Apply(PrefabModifications.Collect(resolver, candidate.Id, model.Guid), built);
                    report.Add($"{candidate.Name}: {result.Applied} applied, {result.Unsupported} not used, {result.Missing.Count} missing, {result.Materials.Count} material slots");
                    IReadOnlyDictionary<long, ModelObject> metaTable = resolver.Model(model.Guid).BuildObjectTable();
                    report.AddRange(result.Missing.Take(20).Select(c => $"  missing {c.FileId} {c.PropertyPath} = {c.Value}" +
                        (metaTable.TryGetValue(c.FileId, out ModelObject old) ? $" (in the .meta skeleton as {string.Join("/", old.Path)} {old.Type})" : " (not in the .meta skeleton either)")));
                    applied += result.Applied;
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(cache, true);
                }
                catch (IOException)
                {
                }
            }

            string text = string.Join("\n", report);
            Debug.Log($"[Prefab changes] {Path.GetFileName(package)}\n{text}");
            Assert.That(applied, Is.GreaterThan(0), text);
        }

        [TestCaseSource(nameof(Packages))]
        public async System.Threading.Tasks.Task Loader_BuildsTheAvatarInTheTPose(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            using IAvatarModel model = await new VrchatAvatarLoader().LoadAsync(package, System.Threading.CancellationToken.None);
            clock.Stop();

            // In the T pose the arms are level, to the sides: each hand at about its shoulder's height,
            // the left one at -X, as the avatar faces +Z.
            var rig = (HumanoidRig)model.Rig;
            Vector3 leftArm = rig.BoneTransform(AvatarBone.LeftUpperArm).position;
            Vector3 leftHand = rig.BoneTransform(AvatarBone.LeftHand).position;
            Vector3 rightHand = rig.BoneTransform(AvatarBone.RightHand).position;
            Vector3 head = rig.BoneTransform(AvatarBone.Head).position;
            string pose = $"{model.Info.Name}: loaded in {clock.Elapsed.TotalSeconds:F1} s; left arm {leftArm}, left hand {leftHand}, right hand {rightHand}, head {head}, height {AvatarBodyShape.HeightOf(model.BodyShape):F2} m (measured {model.BodyShape != null})";
            Debug.Log("[Loader] " + pose);
            Assert.That(Mathf.Abs(leftHand.y - leftArm.y), Is.LessThan(0.05f), pose);
            Assert.That(leftHand.x, Is.LessThan(leftArm.x - 0.1f), pose);
            Assert.That(rightHand.x, Is.GreaterThan(-leftHand.x - 0.05f), pose);
            Assert.That(head.y, Is.GreaterThan(leftArm.y), pose);

            // Measured at load, so the stream frames the avatar by its own height (avatar detailed design 6.5,
            // 7.6); the test rig is too plain to measure (2026-11-30: 0.75 to 1.82 m on these five).
            Assert.That(model.BodyShape, Is.Not.Null, pose);
            Assert.That(AvatarBodyShape.HeightOf(model.BodyShape), Is.InRange(0.5f, 2.5f), pose);
        }

        /// <remarks>
        /// Every material of the checked avatars must be drawn with lilToon (no fallback); what each became is
        /// logged for review.
        /// </remarks>
        [TestCaseSource(nameof(Packages))]
        public async System.Threading.Tasks.Task Loader_DrawsEveryMaterialWithLilToon(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            using IAvatarModel model = await new VrchatAvatarLoader().LoadAsync(package, System.Threading.CancellationToken.None);
            var materials = model.Root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
            string lines = string.Join("\n", materials.Select(m => $"  {m.name}: {m.shader.name}, main {(m.mainTexture != null ? m.mainTexture.name : "none")}, queue {m.renderQueue}"));
            Debug.Log($"[Looks] {model.Info.Name}: {materials.Count} materials\n{lines}");

            Assert.That(materials.Where(m => !m.shader.name.Contains("lilToon")).Select(m => m.name), Is.Empty, lines);
        }

        /// <remarks>
        /// Every checked avatar but avatar B has PhysBones (2026-11-29). The avatar turns and sways for two
        /// seconds; every moved bone must stay finite, and the per-frame cost is logged.
        /// </remarks>
        [TestCaseSource(nameof(Packages))]
        public async System.Threading.Tasks.Task Loader_RunsTheSecondaryMotion(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            using IAvatarModel model = await new VrchatAvatarLoader().LoadAsync(package, System.Threading.CancellationToken.None);
            SpringBoneChains springs = ((VrchatAvatarModel)model).Springs;
            Debug.Log($"[Springs] {model.Info.Name}: {springs.Summary}; {((VrchatAvatarModel)model).Constraints.Count} rotation constraints");

            // The secondary motion alone, after a warm-up. Apply also runs it with the Editor's frame time, which
            // is not controlled here. The jobs run without Burst when the Editor's Burst compilation is off.
            var times = new List<double>();
            var clock = new System.Diagnostics.Stopwatch();
            for (int frame = 0; frame < 600; frame++)
            {
                model.Root.rotation = Quaternion.Euler(0f, 40f * Mathf.Sin(frame * 0.2f), 0f);
                model.Rig.SetRotation(AvatarBone.Head, Quaternion.Euler(20f * Mathf.Sin(frame * 0.3f), 0f, 0f));
                model.Apply();
                clock.Restart();
                springs.Process(1f / 60f);
                if (frame >= 300)
                {
                    times.Add(clock.Elapsed.TotalMilliseconds);
                }
            }

            times.Sort();
            Debug.Log($"[Springs] {model.Info.Name}: secondary motion per frame, median {times[times.Count / 2]:F4} ms, 95th {times[times.Count * 95 / 100]:F4} ms");
            foreach (Transform t in model.Root.GetComponentsInChildren<Transform>(true))
            {
                Vector3 p = t.position;
                Assert.That(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.x), Is.False, t.name);
            }
        }

        /// <remarks>
        /// Every checked avatar moves its mouth by shapes and has blink shapes (2026-11-29), so those must be
        /// found; which clips and eyes each uses is logged for review.
        /// </remarks>
        [TestCaseSource(nameof(Packages))]
        public async System.Threading.Tasks.Task Loader_FindsTheMouthBlinkAndExpressions(string package)
        {
            if (!File.Exists(package))
            {
                Assert.Ignore($"No package at {package}.");
            }

            using IAvatarModel model = await new VrchatAvatarLoader().LoadAsync(package, System.Threading.CancellationToken.None);
            IAvatarExpressions expressions = model.Expressions;
            string has = string.Join(", ", Enum.GetValues(typeof(AvatarExpression)).Cast<AvatarExpression>().Where(expressions.Has));
            string summary = $"{model.Info.Name}: has {has}; {((VrchatAvatarExpressions)expressions).Summary}";
            Debug.Log("[Face] " + summary);

            Assert.That(expressions.Has(AvatarExpression.Aa) && expressions.Has(AvatarExpression.Oh), Is.True, summary);
            Assert.That(expressions.Has(AvatarExpression.Blink), Is.True, summary);

            // Every expression at full weight keeps every shape within Unity's range.
            foreach (AvatarExpression expression in Enum.GetValues(typeof(AvatarExpression)))
            {
                expressions.SetWeight(expression, 1f);
            }

            expressions.SetLook(1f, 1f);
            model.Apply();

            // Per-frame cost with every expression on (the most shapes written), for the 0.3 ms budget of a
            // frame's avatar work (avatar detailed design 15).
            var times = new List<double>();
            var clock = new System.Diagnostics.Stopwatch();
            for (int frame = 0; frame < 300; frame++)
            {
                clock.Restart();
                expressions.SetLook(Mathf.Sin(frame * 0.1f), 0.3f);
                model.Apply();
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            Debug.Log($"[Face] {model.Info.Name}: Apply median {times[times.Count / 2]:F4} ms, 95th {times[times.Count * 95 / 100]:F4} ms");
            foreach (SkinnedMeshRenderer renderer in model.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                for (int i = 0; i < renderer.sharedMesh.blendShapeCount; i++)
                {
                    Assert.That(renderer.GetBlendShapeWeight(i), Is.InRange(0f, 100f), $"{renderer.name} shape {i}");
                }
            }
        }
    }
}
