using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// Finds the VRChat avatars of a unitypackage and reports what each one can use (VRChat avatar import
    /// detailed design 6.2 steps 4 and 5, 18 step 1). Extraction is the only side effect: it fills
    /// <c>cacheFolder</c>, which the caller owns and deletes.
    /// </summary>
    public static class VrchatPackageScanner
    {
        /// <summary>The largest text asset (prefab, material, animation) read: 64 MB.</summary>
        public const long MaxTextBytes = 64L << 20;

        /// <exception cref="UnityPackageException">Not a readable unitypackage, or over a limit.</exception>
        /// <exception cref="UnityYamlException">An asset of the package is not readable Unity text.</exception>
        public static IReadOnlyList<AvatarCandidate> Scan(string packagePath, string cacheFolder, UnityPackageLimits limits)
        {
            UnityPackageReader package = UnityPackageReader.Extract(packagePath, cacheFolder, limits);
            return FindCandidates(package.Assets);
        }

        /// <summary>The avatars among already extracted assets, full versions first, then by path.</summary>
        public static IReadOnlyList<AvatarCandidate> FindCandidates(IReadOnlyDictionary<string, UnityAsset> assets)
        {
            if (assets == null)
            {
                throw new ArgumentNullException(nameof(assets));
            }

            var resolver = new PrefabResolver(assets, UnityYamlLimits.Default, MaxTextBytes);
            var candidates = new List<AvatarCandidate>();
            foreach (UnityAsset asset in assets.Values.Where(a => a.Extension == ".prefab" && a.BodyFile != null))
            {
                (VrchatAvatarDescription description, AvatarImportReport report) = VrchatAvatarReader.Read(resolver, assets, asset.Guid, MaxTextBytes);
                if (description == null)
                {
                    continue;
                }

                string name = Path.GetFileNameWithoutExtension(asset.PathName ?? asset.Guid);
                bool lightweight = IsLightweightVariant(asset.PathName) || UsesOnlyMobileShaders(description);
                candidates.Add(new AvatarCandidate(asset.Guid, name, asset.PathName, lightweight, report));
            }

            return candidates
                .OrderBy(c => c.LightweightVariant)
                .ThenBy(c => c.SourcePath, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>Whether a prefab name or path looks like a Quest, mobile, or fallback version. Pure.</summary>
        public static bool IsLightweightVariant(string name)
        {
            string lower = (name ?? string.Empty).ToLowerInvariant();
            return lower.Contains("quest") || lower.Contains("fallback") || lower.Contains("mobile") || lower.Contains("android");
        }

        // Quest avatars must use VRChat's mobile shaders, so a prefab whose materials are all of them is
        // treated as the lightweight version even when its name does not say so (a checked package
        // misspells "fallback"). Only the order of candidates depends on it. Pure.
        internal static bool UsesOnlyMobileShaders(VrchatAvatarDescription description)
        {
            IReadOnlyDictionary<ShaderFamily, int> families = description.MaterialFamilies;
            return families.Count > 0 && families.Keys.All(f => f == ShaderFamily.VrchatStandard);
        }
    }
}
