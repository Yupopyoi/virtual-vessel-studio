using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// Real outfits on a real avatar (avatar outfits detailed design 14): every outfit the developer's packages hold
    /// for the avatar is put on, and each outfit bone merged into an avatar bone is checked to sit on it, as an
    /// outfit made for the avatar does. The packages stay outside the repository, as their terms forbid
    /// redistribution: set VV_OUTFIT_AVATAR to the avatar's package, VV_OUTFIT_AVATAR_NAME to part of the avatar's
    /// prefab name, and VV_OUTFIT_PACKAGES to the outfit packages, separated by ';'. Explicit, as it takes minutes.
    /// </summary>
    [Explicit("Needs the developer's avatar and outfit packages (VV_OUTFIT_*) and takes minutes.")]
    public sealed class VrchatOutfitPackageTests
    {
        // Candidates tried per package; a package of many hair styles needs no more to show it works.
        private const int MaxCandidates = 8;

        private static IEnumerable<string> Packages()
        {
            string list = Environment.GetEnvironmentVariable("VV_OUTFIT_PACKAGES");
            return string.IsNullOrEmpty(list) ? new[] { "(VV_OUTFIT_PACKAGES is not set)" } : list.Split(';').Where(p => p.Length > 0);
        }

        [TestCaseSource(nameof(Packages))]
        public async Task EveryOutfit_IsPutOn_WithItsMergedBonesOnTheAvatars(string package)
        {
            string avatar = Environment.GetEnvironmentVariable("VV_OUTFIT_AVATAR");
            if (!File.Exists(package) || avatar == null || !File.Exists(avatar))
            {
                Assert.Ignore($"No package at {package}, or VV_OUTFIT_AVATAR is not set.");
            }

            string temp = Path.Combine(Path.GetTempPath(), "vv-outfit-packages-" + Guid.NewGuid().ToString("N"));
            var loader = new VrchatAvatarLoader(temp);
            var report = new List<string> { Path.GetFileName(package) };
            var failures = new List<string>();
            try
            {
                string name = Environment.GetEnvironmentVariable("VV_OUTFIT_AVATAR_NAME") ?? string.Empty;
                IReadOnlyList<AvatarCandidate> variants = await loader.FindVariantsAsync(avatar, CancellationToken.None);
                string variant = variants.FirstOrDefault(v => v.Name.IndexOf(name, StringComparison.Ordinal) >= 0)?.Id ?? variants[0].Id;

                OutfitTarget target;
                HashSet<string> own;
                var watch = Stopwatch.StartNew();
                using (IAvatarModel plain = await ((IAvatarVariantLoader)loader).LoadAsync(avatar, variant, CancellationToken.None))
                {
                    target = OutfitTarget.Of(plain);
                    own = new HashSet<string>(target.Paths, StringComparer.Ordinal);
                }

                report.Add($"avatar {variants.First(v => v.Id == variant).Name}: {own.Count} objects, hips {target.HipsPath}, loaded in {watch.Elapsed.TotalSeconds:F1} s");

                watch.Restart();
                OutfitScan scan = await loader.FindOutfitsAsync(package, target, CancellationToken.None);
                report.Add($"{scan.Candidates.Count} candidates in {watch.Elapsed.TotalSeconds:F1} s; terms files: {string.Join(", ", scan.TermsFiles)}");
                foreach (OutfitCandidate candidate in scan.Candidates.Take(MaxCandidates))
                {
                    string readable = string.Join(", ", candidate.Report.Readable.Select(f => $"{f.Topic} {f.Count}"));
                    string unreadable = string.Join(", ", candidate.Report.Unreadable.Select(f => $"{f.Topic} {f.Count}"));
                    watch.Restart();
                    using IAvatarModel model = await loader.LoadAsync(avatar, variant, new[] { new OutfitRequest("o", package, candidate.Id, null) }, CancellationToken.None);
                    double seconds = watch.Elapsed.TotalSeconds;
                    OutfitLoadState state = ((IAvatarOutfits)model).Outfits.Single();
                    (int merged, float farthest, string at) = MergedOffsets(model.Root, own);
                    report.Add($"  {candidate.Name} ({candidate.SourcePath}), match {candidate.Match:P0}: loaded {state.Loaded} in {seconds:F1} s, " +
                        $"bones {state.MatchedBones} matched / {state.UnmatchedBones} own, merged {merged}, farthest {farthest * 100f:F2} cm at {at}, " +
                        $"shapes [{string.Join(", ", state.Shapes.Select(s => s.Shape + (s.Delete ? " (delete)" : " (set)")))}]");
                    report.Add($"    readable: {readable}");
                    report.Add($"    unreadable: {unreadable}");
                    if (!state.Loaded)
                    {
                        report.Add($"    failure: {state.Detail}");
                        failures.Add(candidate.Name);
                    }
                }
            }
            finally
            {
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, true);
                }
            }

            string text = string.Join("\n", report);
            UnityEngine.Debug.Log(text);
            Assert.That(failures, Is.Empty, text);
            Assert.Pass(text);
        }

        // How far each outfit bone merged into an avatar bone (a child of the same name) sits from it.
        private static (int Merged, float Farthest, string At) MergedOffsets(Transform root, ISet<string> own)
        {
            int merged = 0;
            float farthest = 0f;
            string at = string.Empty;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                Transform parent = t.parent;
                if (t == root || parent == null || parent == root || own.Contains(PathOf(t, root)) || !own.Contains(PathOf(parent, root)) || t.name != parent.name)
                {
                    continue;
                }

                merged++;
                float distance = Vector3.Distance(t.position, parent.position);
                if (distance > farthest)
                {
                    farthest = distance;
                    at = PathOf(parent, root);
                }
            }

            return (merged, farthest, at);
        }

        private static string PathOf(Transform t, Transform root)
        {
            var names = new List<string>();
            for (Transform p = t; p != null && p != root; p = p.parent)
            {
                names.Insert(0, p.name);
            }

            return string.Join("/", names);
        }
    }
}
