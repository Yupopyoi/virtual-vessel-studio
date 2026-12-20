using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// Finds the outfits of a unitypackage that fit an avatar ([2] of avatar outfits detailed design 4, 8.1): the
    /// prefabs that are not avatars, use a model of the package, and either carry Modular Avatar's Merge Armature
    /// or have bones named like the avatar's. Each is ranked by the share of its bones that fit and reported like
    /// an avatar. Extraction is the only side effect: it fills <c>cacheFolder</c>, which the caller owns and deletes.
    /// </summary>
    public static class OutfitScanner
    {
        /// <exception cref="UnityPackageException">Not a readable unitypackage, or over a limit.</exception>
        public static OutfitScan Scan(string packagePath, string cacheFolder, OutfitTarget target, UnityPackageLimits limits)
        {
            UnityPackageReader package = UnityPackageReader.Extract(packagePath, cacheFolder, limits);
            return FindCandidates(package.Assets, target);
        }

        /// <summary>The outfits among extracted assets that fit <paramref name="target"/>: Modular Avatar ones first, then by how well they fit.</summary>
        public static OutfitScan FindCandidates(IReadOnlyDictionary<string, UnityAsset> assets, OutfitTarget target)
        {
            if (assets == null || target == null)
            {
                throw new ArgumentNullException(assets == null ? nameof(assets) : nameof(target));
            }

            var resolver = new PrefabResolver(assets, UnityYamlLimits.Default, VrchatPackageScanner.MaxTextBytes);
            var scenes = new Dictionary<string, FbxScene>(StringComparer.Ordinal);
            var found = new List<(OutfitCandidate Candidate, bool ModularAvatar)>();
            foreach (UnityAsset asset in assets.Values.Where(a => a.Extension == ".prefab" && a.BodyFile != null).OrderBy(a => a.PathName, StringComparer.Ordinal))
            {
                VrchatOutfitSource source;
                try
                {
                    source = VrchatOutfitSource.Read(resolver, assets, asset.Guid, guid => ReadScene(resolver, assets, scenes, guid));
                }
                catch (Exception exception) when (exception is FbxReadException || exception is UnityYamlException || exception is IOException)
                {
                    // One unreadable prefab does not hide the package's other outfits.
                    continue;
                }

                if (source == null)
                {
                    continue;
                }

                ModelScenePaths paths = ModelScenePaths.Of(source.Scene);
                OutfitPlan plan = ModularAvatarReader.ToPlan(
                    source.ModularAvatar, o => paths.PathOf(o, source.Motion), _ => true, source.Scene.Nodes.Count > 0 ? source.Name : string.Empty);
                IReadOnlyList<OutfitMerge> merges = Merges(plan, paths.Paths, target);
                float match = merges.Count == 0 ? 0f : merges.Max(m => OutfitInference.Match(paths.Paths, m, target.Paths));
                bool modularAvatar = source.ModularAvatar.HasMerge;
                if (match <= 0f && !modularAvatar)
                {
                    continue;
                }

                int matched = merges.Sum(m => OutfitInference.MatchedCount(paths.Paths, m, target.Paths));
                AvatarImportReport report = BuildReport(matched, source, plan, VrchatMaterials.Read(assets, source.Documents, source.Model, VrchatPackageScanner.MaxTextBytes));
                found.Add((new OutfitCandidate(asset.Guid, source.Name, asset.PathName, match, report), modularAvatar));
            }

            IReadOnlyList<OutfitCandidate> candidates = found
                .OrderByDescending(f => f.ModularAvatar)
                .ThenByDescending(f => f.Candidate.Match)
                .ThenBy(f => f.Candidate.SourcePath, StringComparer.Ordinal)
                .Select(f => f.Candidate)
                .ToList();
            return new OutfitScan(candidates, VrchatPackageScanner.TermsFiles(assets));
        }

        /// <summary>
        /// The merges of a plan, each without a target fitted to the avatar's hips' parent, or the merge inferred
        /// from the bone names when the outfit has none (detailed design 6.4). Pure.
        /// </summary>
        public static IReadOnlyList<OutfitMerge> Merges(OutfitPlan plan, IReadOnlyList<string> outfitPaths, OutfitTarget target)
        {
            if (plan.Merges.Count == 0)
            {
                OutfitMerge inferred = OutfitInference.Infer(outfitPaths, target.HipsPath, target.Paths);
                return inferred == null ? Array.Empty<OutfitMerge>() : new[] { inferred };
            }

            string armature = target.HipsPath == null ? null : OutfitInference.Parent(target.HipsPath);
            return plan.Merges.Select(m => m.AvatarPath != null || armature == null ? m : new OutfitMerge(m.OutfitPath, armature, m.Prefix, m.Suffix)).ToList();
        }

        /// <summary>The report of an outfit for the confirmation (avatar outfits detailed design 8.1). Pure.</summary>
        public static AvatarImportReport BuildReport(int matchedBones, VrchatOutfitSource source, OutfitPlan plan, MaterialReading materials)
        {
            var readable = new List<AvatarImportFinding>();
            var unreadable = new List<AvatarImportFinding>();
            Add(readable, AvatarImportTopic.OutfitBones, matchedBones);
            Add(readable, AvatarImportTopic.SecondaryMotion, source.Motion.PhysBones.Count);
            Add(readable, AvatarImportTopic.SecondaryMotionColliders, source.Motion.Colliders.Count);
            Add(readable, AvatarImportTopic.Constraints, source.Motion.RotationConstraints.Count);
            Add(readable, AvatarImportTopic.OutfitBodyShapes, plan.ShapeChanges.Select(s => s.Shape).Distinct().Count());
            Add(readable, AvatarImportTopic.OutfitFaceShapes, plan.ShapeSyncs.Count);
            Add(readable, AvatarImportTopic.MaterialsAsMade, Count(materials, ShaderFamilies.Reported(AvatarImportTopic.MaterialsAsMade)));
            Add(readable, AvatarImportTopic.MaterialsClose, Count(materials, ShaderFamilies.Reported(AvatarImportTopic.MaterialsClose)));
            Add(readable, AvatarImportTopic.MaterialsApproximate, Count(materials, ShaderFamilies.Reported(AvatarImportTopic.MaterialsApproximate)));

            int Unread(params string[] kinds) => kinds.Sum(k => plan.Unreadable.TryGetValue(k, out int n) ? n : 0);
            Add(unreadable, AvatarImportTopic.OutfitAnimations, Unread(nameof(MaKind.MergeAnimator), nameof(MaKind.Parameters)));
            Add(unreadable, AvatarImportTopic.OutfitMenus, Unread(nameof(MaKind.MenuItem), nameof(MaKind.MenuInstaller)));
            Add(unreadable, AvatarImportTopic.OutfitOtherFeatures, Unread(
                nameof(MaKind.ReplaceObject), nameof(MaKind.MaterialSetter), nameof(MaKind.MaterialSwap), nameof(MaKind.MeshCutter), nameof(MaKind.BoneProxy), "MissingObject"));
            Add(unreadable, AvatarImportTopic.OtherToolComponents, Unread("OtherTool"));
            Add(unreadable, AvatarImportTopic.MaterialsUnknown, Count(materials, ShaderFamilies.Reported(AvatarImportTopic.MaterialsUnknown)));
            Add(unreadable, AvatarImportTopic.UnreadableTextures, materials.UnreadableTextures.Count);
            return new AvatarImportReport(readable, unreadable);
        }

        private static int Count(MaterialReading materials, params ShaderFamily[] families)
        {
            return families.Sum(f => materials.NamesByFamily.TryGetValue(f, out IReadOnlyList<string> names) ? names.Count : 0);
        }

        private static void Add(List<AvatarImportFinding> findings, AvatarImportTopic topic, int count)
        {
            if (count > 0)
            {
                findings.Add(new AvatarImportFinding(topic, count, string.Empty));
            }
        }

        private static FbxScene ReadScene(PrefabResolver resolver, IReadOnlyDictionary<string, UnityAsset> assets, Dictionary<string, FbxScene> scenes, string modelGuid)
        {
            if (!scenes.TryGetValue(modelGuid, out FbxScene scene))
            {
                ModelImporterSettings model = resolver.Model(modelGuid);
                scene = FbxReader.Read(assets[modelGuid].BodyFile, new FbxReadOptions(model.Meshes.GlobalScale, model.Meshes.UseFileScale));
                scenes[modelGuid] = scene;
            }

            return scene;
        }
    }
}
