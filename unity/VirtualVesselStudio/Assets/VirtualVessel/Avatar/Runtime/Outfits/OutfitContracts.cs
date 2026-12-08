using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Avatar.Outfits;

namespace VirtualVessel.Avatar
{
    /// <summary>One outfit found in a package for an avatar (avatar outfits detailed design 8.1).</summary>
    public sealed class OutfitCandidate
    {
        public OutfitCandidate(string id, string name, string sourcePath, float match, AvatarImportReport report)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? string.Empty;
            SourcePath = sourcePath ?? string.Empty;
            Match = match;
            Report = report ?? throw new ArgumentNullException(nameof(report));
        }

        /// <summary>The outfit's prefab GUID in the package.</summary>
        public string Id { get; }

        public string Name { get; }

        public string SourcePath { get; }

        /// <summary>The share of the outfit's bones that fit the avatar's, 0 to 1; candidates are listed by it.</summary>
        public float Match { get; }

        public AvatarImportReport Report { get; }
    }

    /// <summary>What the user confirms before an outfit is added: its report and the package's terms files.</summary>
    public sealed class OutfitInfo
    {
        public OutfitInfo(string name, AvatarImportReport report, IReadOnlyList<string> termsFiles)
        {
            Name = name ?? string.Empty;
            Report = report ?? throw new ArgumentNullException(nameof(report));
            TermsFiles = termsFiles ?? Array.Empty<string>();
        }

        public string Name { get; }

        public AvatarImportReport Report { get; }

        public IReadOnlyList<string> TermsFiles { get; }
    }

    /// <summary>The outfits of a package that fit an avatar, best first, and the package's terms files.</summary>
    public sealed class OutfitScan
    {
        public OutfitScan(IReadOnlyList<OutfitCandidate> candidates, IReadOnlyList<string> termsFiles)
        {
            Candidates = candidates ?? Array.Empty<OutfitCandidate>();
            TermsFiles = termsFiles ?? Array.Empty<string>();
        }

        public IReadOnlyList<OutfitCandidate> Candidates { get; }

        public IReadOnlyList<string> TermsFiles { get; }
    }

    /// <summary>How adding an outfit ended.</summary>
    public sealed class OutfitImportResult
    {
        private OutfitImportResult(OutfitProblem problem, string outfitId, bool declined)
        {
            Problem = problem;
            OutfitId = outfitId;
            Declined = declined;
        }

        public OutfitProblem Problem { get; }

        /// <summary>The new outfit's id when added.</summary>
        public string OutfitId { get; }

        /// <summary>The user canceled at the choice or the confirmation.</summary>
        public bool Declined { get; }

        public bool Added => Problem == OutfitProblem.None && OutfitId != null;

        public static OutfitImportResult Succeeded(string outfitId) => new OutfitImportResult(OutfitProblem.None, outfitId ?? throw new ArgumentNullException(nameof(outfitId)), false);

        public static OutfitImportResult Failed(OutfitProblem problem) => new OutfitImportResult(problem, null, false);

        public static OutfitImportResult UserDeclined() => new OutfitImportResult(OutfitProblem.None, null, true);
    }

    /// <summary>What went wrong with an outfit, as shown to the user (avatar outfits detailed design 12).</summary>
    public enum OutfitProblem
    {
        None,

        /// <summary>No avatar is on the stream, or it cannot wear outfits (VRM avatars).</summary>
        NoAvatar,

        /// <summary>The file is not a readable unitypackage.</summary>
        NotPackage,

        /// <summary>No outfit in the file fits the avatar.</summary>
        NoOutfit,

        /// <summary>The same file is already added to this avatar.</summary>
        AlreadyAdded,

        /// <summary>The outfit's files could not be written or read.</summary>
        StorageFailed,

        /// <summary>The outfit could not be put on.</summary>
        LoadFailed,
    }

    /// <summary>An outfit to put on while loading an avatar (avatar outfits detailed design 8.2).</summary>
    public sealed class OutfitRequest
    {
        public OutfitRequest(string outfitId, string path, string prefabGuid, IReadOnlyDictionary<string, float> shapes)
        {
            OutfitId = outfitId ?? throw new ArgumentNullException(nameof(outfitId));
            Path = path ?? throw new ArgumentNullException(nameof(path));
            PrefabGuid = prefabGuid;
            Shapes = shapes ?? new Dictionary<string, float>();
        }

        public string OutfitId { get; }

        /// <summary>The stored package.</summary>
        public string Path { get; }

        public string PrefabGuid { get; }

        /// <summary>The user's choice for each body shape the outfit changes.</summary>
        public IReadOnlyDictionary<string, float> Shapes { get; }
    }

    /// <summary>How one requested outfit went while loading, for the card and the log.</summary>
    public sealed class OutfitLoadState
    {
        public OutfitLoadState(string outfitId, bool loaded, int matchedBones, int unmatchedBones, IReadOnlyList<OutfitShapeState> shapes, string detail = null)
        {
            OutfitId = outfitId;
            Loaded = loaded;
            MatchedBones = matchedBones;
            UnmatchedBones = unmatchedBones;
            Shapes = shapes ?? Array.Empty<OutfitShapeState>();
            Detail = detail;
        }

        public string OutfitId { get; }

        /// <summary>False when it could not be put on; the avatar shows without it.</summary>
        public bool Loaded { get; }

        public int MatchedBones { get; }

        public int UnmatchedBones { get; }

        public IReadOnlyList<OutfitShapeState> Shapes { get; }

        /// <summary>Why it failed, for the developer log only; null otherwise.</summary>
        public string Detail { get; }

        public static OutfitLoadState Failed(string outfitId, string detail) => new OutfitLoadState(outfitId, false, 0, 0, null, detail);
    }

    /// <summary>A model wearing outfits reports how each went.</summary>
    public interface IAvatarOutfits
    {
        IReadOnlyList<OutfitLoadState> Outfits { get; }
    }

    /// <summary>
    /// The bones of the avatar on the stream, which outfits are matched against when they are added:
    /// the path of every object under its root, and its hips. Built on the main thread; then plain data.
    /// </summary>
    public sealed class OutfitTarget
    {
        public OutfitTarget(IReadOnlyCollection<string> paths, string hipsPath)
        {
            // A set, as outfit bones are looked up in it by path.
            Paths = new HashSet<string>(paths ?? Array.Empty<string>(), StringComparer.Ordinal);
            HipsPath = hipsPath;
        }

        /// <summary>The path of every object under the avatar's root.</summary>
        public IReadOnlyCollection<string> Paths { get; }

        /// <summary>Its hips under its root, or null.</summary>
        public string HipsPath { get; }

        /// <summary>The target of <paramref name="model"/>. Main thread.</summary>
        public static OutfitTarget Of(IAvatarModel model)
        {
            var paths = new List<string>();
            Transform root = model.Root;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root)
                {
                    paths.Add(PathOf(t, root));
                }
            }

            Transform hips = model.Rig.Has(AvatarBone.Hips) && model.Rig is IAvatarBoneTransforms bones ? bones.BoneTransform(AvatarBone.Hips) : null;
            return new OutfitTarget(paths, hips != null ? PathOf(hips, root) : null);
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

    /// <summary>A rig that gives the transforms of its bones, for fitting outfits to them.</summary>
    public interface IAvatarBoneTransforms
    {
        Transform BoneTransform(AvatarBone bone);
    }

    /// <summary>
    /// A loader whose avatars can wear outfits from packages (avatar outfits detailed design 5, 8). Only the
    /// format's loader knows how outfits are written; the rest of Avatar sees this.
    /// </summary>
    public interface IAvatarOutfitLoader
    {
        /// <summary>The outfits of the package at <paramref name="path"/> that fit <paramref name="target"/>, best first.</summary>
        Task<OutfitScan> FindOutfitsAsync(string path, OutfitTarget target, CancellationToken cancellationToken);

        /// <summary>Builds the avatar <paramref name="variant"/> wearing <paramref name="outfits"/>; an outfit that fails is left off.</summary>
        Task<IAvatarModel> LoadAsync(string path, string variant, IReadOnlyList<OutfitRequest> outfits, CancellationToken cancellationToken);
    }
}
