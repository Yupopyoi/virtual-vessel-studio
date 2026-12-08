using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>
    /// Adds a picked outfit package to an avatar (avatar outfits detailed design 8.1): copies it into the avatar's
    /// outfits folder while hashing it, finds the outfits in it that fit the avatar, lets the user choose one and
    /// confirm, and returns the profile entry. The caller adds the entry to the profile. Anything that fails or
    /// is declined on the way deletes the copied folder.
    /// </summary>
    /// <remarks>Start on the main thread; file work runs on the thread pool.</remarks>
    internal sealed class OutfitImporter
    {
        public const string Extension = ".unitypackage";

        private readonly OutfitStore _store;
        private readonly ISystemClock _clock;
        private readonly ILog _log;

        public OutfitImporter(OutfitStore store, ISystemClock clock, ILog log)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
        }

        /// <param name="avatar">The avatar's profile, to find the same file added before.</param>
        public async Task<(OutfitImportResult Result, AvatarOutfit Outfit)> AddAsync(
            AvatarProfile avatar,
            IAvatarOutfitLoader loader,
            OutfitTarget target,
            string path,
            Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
            Func<OutfitInfo, Task<bool>> confirm,
            CancellationToken cancellationToken)
        {
            // Only the file name is logged: the full path contains the user's name (avatar detailed design 11).
            string fileName = Path.GetFileName(path ?? string.Empty);
            if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            {
                return (OutfitImportResult.Failed(OutfitProblem.NotPackage), null);
            }

            string avatarId = avatar.AvatarId;
            string outfitId = AvatarStore.NewId();
            bool kept = false;
            try
            {
                string sha256 = await Task.Run(() => _store.CopyIn(path, avatarId, outfitId, cancellationToken), cancellationToken);
                if (avatar.Outfits.Any(o => o != null && string.Equals(o.Sha256, sha256, StringComparison.OrdinalIgnoreCase)))
                {
                    _log?.Information($"Outfit file {fileName} is already added to avatar {avatarId}.");
                    return (OutfitImportResult.Failed(OutfitProblem.AlreadyAdded), null);
                }

                OutfitScan scan = await loader.FindOutfitsAsync(_store.PackagePathOf(avatarId, outfitId), target, cancellationToken);
                if (scan.Candidates.Count == 0)
                {
                    _log?.Information($"No outfit in {fileName} fits avatar {avatarId}.");
                    return (OutfitImportResult.Failed(OutfitProblem.NoOutfit), null);
                }

                OutfitCandidate chosen = scan.Candidates[0];
                if (scan.Candidates.Count > 1 && choose != null)
                {
                    chosen = await choose(scan.Candidates);
                    if (chosen == null)
                    {
                        _log?.Information($"Adding outfit file {fileName} was declined at the choice of outfit.");
                        return (OutfitImportResult.UserDeclined(), null);
                    }
                }

                if (confirm != null && !await confirm(new OutfitInfo(chosen.Name, chosen.Report, scan.TermsFiles)))
                {
                    _log?.Information($"Adding outfit file {fileName} was declined.");
                    return (OutfitImportResult.UserDeclined(), null);
                }

                cancellationToken.ThrowIfCancellationRequested();
                kept = true;
                _log?.Information($"Added outfit {outfitId} ({chosen.Match:P0} of its bones fit) from {fileName} to avatar {avatarId}.");
                return (OutfitImportResult.Succeeded(outfitId), CreateOutfit(outfitId, chosen, fileName, sha256, _clock.UtcNow));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                OutfitProblem problem = ProblemOf(exception);
                _log?.Warning($"Adding outfit file {fileName} to avatar {avatarId} failed: {problem}.", exception);
                return (OutfitImportResult.Failed(problem), null);
            }
            finally
            {
                if (!kept)
                {
                    TryDelete(avatarId, outfitId);
                }
            }
        }

        /// <summary>The profile entry of a new outfit (avatar outfits detailed design 6.2). Pure.</summary>
        public static AvatarOutfit CreateOutfit(string outfitId, OutfitCandidate chosen, string sourceFileName, string sha256, DateTimeOffset now)
        {
            return new AvatarOutfit
            {
                OutfitId = outfitId,
                DisplayName = string.IsNullOrWhiteSpace(chosen.Name) ? Path.GetFileNameWithoutExtension(sourceFileName) : chosen.Name.Trim(),
                SourceFileName = sourceFileName,
                Sha256 = sha256,
                ImportedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                PrefabGuid = chosen.Id,
                Worn = true,
            };
        }

        /// <summary>The problem to show for an exception while adding. Pure.</summary>
        public static OutfitProblem ProblemOf(Exception exception)
        {
            switch (exception)
            {
                case AvatarLoadException load when load.Problem == AvatarProblem.NotPackage:
                    return OutfitProblem.NotPackage;
                case FileNotFoundException _:
                    return OutfitProblem.NotPackage;
                case IOException _:
                case UnauthorizedAccessException _:
                    return OutfitProblem.StorageFailed;
                default:
                    return OutfitProblem.LoadFailed;
            }
        }

        public void TryDelete(string avatarId, string outfitId)
        {
            try
            {
                _store.Delete(avatarId, outfitId);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning($"Could not delete the folder of outfit {outfitId} of avatar {avatarId}.", exception);
            }
        }
    }
}
