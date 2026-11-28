using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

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
    }
}
