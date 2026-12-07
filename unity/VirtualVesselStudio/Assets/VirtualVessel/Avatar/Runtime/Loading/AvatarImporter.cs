using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;

namespace VirtualVessel.Avatar
{
    /// <summary>How a registration ended.</summary>
    public sealed class AvatarImportResult
    {
        private AvatarImportResult(AvatarProblem problem, AvatarEntry entry, bool declined)
        {
            Problem = problem;
            Entry = entry;
            Declined = declined;
        }

        /// <summary>None when registered or declined; AlreadyImported with <see cref="Entry"/> the registered one.</summary>
        public AvatarProblem Problem { get; }

        /// <summary>The new avatar, or the one already registered from the same file.</summary>
        public AvatarEntry Entry { get; }

        /// <summary>The user chose not to register after seeing the model's conditions.</summary>
        public bool Declined { get; }

        public bool Imported => Problem == AvatarProblem.None && Entry != null;

        public static AvatarImportResult Succeeded(AvatarEntry entry)
        {
            return new AvatarImportResult(AvatarProblem.None, entry ?? throw new ArgumentNullException(nameof(entry)), false);
        }

        public static AvatarImportResult Duplicate(AvatarEntry existing)
        {
            return new AvatarImportResult(AvatarProblem.AlreadyImported, existing, false);
        }

        public static AvatarImportResult Failed(AvatarProblem problem)
        {
            return new AvatarImportResult(problem, null, false);
        }

        public static AvatarImportResult UserDeclined()
        {
            return new AvatarImportResult(AvatarProblem.None, null, true);
        }
    }

    /// <summary>
    /// Registers a picked model file (avatar detailed design 6.2): checks it, copies it into a temporary
    /// folder of the Data Root while hashing it, loads the copy to check it and read its information,
    /// lets the user confirm the model's conditions, and only then moves it in. Anything that fails on
    /// the way deletes the temporary folder, so the list never changes halfway.
    /// </summary>
    /// <remarks>
    /// Start on the main thread: loading builds Unity objects there. File work runs on the thread pool.
    /// </remarks>
    public sealed class AvatarImporter
    {
        private readonly AvatarStore _store;
        private readonly AvatarLoaders _loaders;
        private readonly ISystemClock _clock;
        private readonly ILog _log;

        public AvatarImporter(AvatarStore store, AvatarLoaders loaders, ISystemClock clock, ILog log)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _loaders = loaders ?? throw new ArgumentNullException(nameof(loaders));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
        }

        /// <param name="existing">The registered avatars, to find the same file registered before.</param>
        /// <param name="confirm">Shown the model's information before it is registered; false declines. Null registers without asking.</param>
        /// <param name="choose">
        /// Asks which avatar to register when the file holds several usable ones (a full and a Quest version);
        /// null or a null answer takes the first, or declines when the user cancels (see <see cref="AvatarCandidate"/>).
        /// </param>
        public async Task<AvatarImportResult> ImportAsync(
            string path,
            IReadOnlyList<AvatarEntry> existing,
            Func<AvatarModelInfo, Task<bool>> confirm,
            CancellationToken cancellationToken,
            Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("Path must not be empty.", nameof(path));
            }

            // Only the file name is logged: the full path contains the user's name (avatar detailed design 11).
            string fileName = Path.GetFileName(path);
            AvatarProblem checkedProblem;
            try
            {
                checkedProblem = await Task.Run(() => CheckFile(path, _loaders.Extensions), cancellationToken);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning($"Could not read the picked avatar file {fileName}.", exception);
                return AvatarImportResult.Failed(AvatarProblem.LoadFailed);
            }

            if (checkedProblem != AvatarProblem.None)
            {
                _log?.Information($"Avatar file {fileName} was not registered: {checkedProblem}.");
                return AvatarImportResult.Failed(checkedProblem);
            }

            // The check above accepts only extensions a loader reads.
            IAvatarLoader loader = _loaders.ForExtension(Path.GetExtension(path));
            string id = AvatarStore.NewId();
            bool committed = false;
            try
            {
                string sha256 = await Task.Run(() => _store.CopyIn(path, id, loader.Format, cancellationToken), cancellationToken);
                AvatarEntry same = AvatarEntries.FindBySha256(existing ?? Array.Empty<AvatarEntry>(), sha256);
                if (same != null)
                {
                    _log?.Information($"Avatar file {fileName} is already registered as {same.Id}.");
                    return AvatarImportResult.Duplicate(same);
                }

                // A file of several avatars: the usable ones, and the user's pick when there is a choice.
                string variant = null;
                if (loader is IAvatarVariantLoader variants)
                {
                    IReadOnlyList<AvatarCandidate> found = await variants.FindVariantsAsync(Path.Combine(_store.ImportFolderOf(id), AvatarStore.ModelFile(loader.Format)), cancellationToken);
                    (AvatarProblem problem, IReadOnlyList<AvatarCandidate> usable) = Usable(found);
                    if (problem != AvatarProblem.None)
                    {
                        _log?.Information($"Avatar file {fileName} was not registered: {problem} ({found.Count} avatars in it).");
                        return AvatarImportResult.Failed(problem);
                    }

                    AvatarCandidate chosen = usable[0];
                    if (usable.Count > 1 && choose != null)
                    {
                        chosen = await choose(usable);
                        if (chosen == null)
                        {
                            _log?.Information($"Registering avatar file {fileName} was declined at the choice of avatar.");
                            return AvatarImportResult.UserDeclined();
                        }
                    }

                    variant = chosen.Id;
                }

                AvatarModelInfo info = await ReadModelAsync(loader, id, variant, cancellationToken);
                if (confirm != null && !await confirm(info))
                {
                    _log?.Information($"Registering avatar file {fileName} was declined.");
                    return AvatarImportResult.UserDeclined();
                }

                cancellationToken.ThrowIfCancellationRequested();
                AvatarProfile profile = CreateProfile(id, info, fileName, sha256, _clock.UtcNow);
                if (variant != null)
                {
                    profile.Vrchat ??= new AvatarVrchatProfile();
                    profile.Vrchat.PrefabGuid = variant;
                }
                AvatarEntry entry = await Task.Run(() =>
                {
                    _store.WriteImport(id, profile, info.Thumbnail);
                    return _store.Commit(id);
                });
                committed = true;
                _log?.Information($"Registered avatar {id} from {fileName}: {info.Format} {info.FormatVersion}{(info.Converted ? " (converted)" : string.Empty)}.");
                return AvatarImportResult.Succeeded(entry);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                AvatarProblem problem = ProblemOf(exception);
                _log?.Warning($"Registering avatar file {fileName} failed: {problem}.", exception);
                return AvatarImportResult.Failed(problem);
            }
            finally
            {
                if (!committed)
                {
                    TryDeleteImport(id);
                }
            }
        }

        /// <summary>The problem to show for an exception during registration or loading. Pure.</summary>
        public static AvatarProblem ProblemOf(Exception exception)
        {
            switch (exception)
            {
                case AvatarLoadException load:
                    return load.Problem;
                case IOException _:
                case UnauthorizedAccessException _:
                    return AvatarProblem.StorageFailed;
                default:
                    return AvatarProblem.LoadFailed;
            }
        }

        /// <summary>The profile of a new avatar (avatar detailed design 6.3). Pure.</summary>
        public static AvatarProfile CreateProfile(string id, AvatarModelInfo info, string sourceFileName, string sha256, DateTimeOffset now)
        {
            return new AvatarProfile
            {
                AvatarId = id,
                DisplayName = string.IsNullOrWhiteSpace(info.Name) ? Path.GetFileNameWithoutExtension(sourceFileName) : info.Name.Trim(),
                Format = info.Format,
                FormatVersion = info.FormatVersion,
                Converted = info.Converted,
                SourceFileName = sourceFileName,
                Sha256 = sha256,
                ImportedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                Thumbnail = info.Thumbnail == null ? null : AvatarStore.ThumbnailFileName + info.Thumbnail.Extension,
                License = info.License.Clone(),
            };
        }

        private static AvatarProblem CheckFile(string path, IReadOnlyList<string> extensions)
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                throw new FileNotFoundException("The picked file does not exist.", file.Name);
            }

            var header = new byte[AvatarFileCheck.HeaderLength];
            int read;
            using (FileStream stream = file.OpenRead())
            {
                read = stream.Read(header, 0, header.Length);
            }

            if (read < header.Length)
            {
                header = null;
            }

            return AvatarFileCheck.Check(file.Extension, file.Length, header, extensions);
        }

        /// <summary>
        /// The candidates that can be registered, or why none can: no avatar in the file, no Humanoid mapping, or
        /// required bones missing. Pure.
        /// </summary>
        public static (AvatarProblem Problem, IReadOnlyList<AvatarCandidate> Usable) Usable(IReadOnlyList<AvatarCandidate> candidates)
        {
            var usable = new List<AvatarCandidate>();
            bool notHumanoid = false;
            foreach (AvatarCandidate candidate in candidates ?? Array.Empty<AvatarCandidate>())
            {
                if (candidate.Report.Usable)
                {
                    usable.Add(candidate);
                }
                else if (candidate.Report.Unreadable.Any(f => f.Topic == AvatarImportTopic.NotHumanoid))
                {
                    notHumanoid = true;
                }
            }

            if (usable.Count > 0)
            {
                return (AvatarProblem.None, usable);
            }

            AvatarProblem problem = candidates == null || candidates.Count == 0 ? AvatarProblem.NoAvatar
                : notHumanoid ? AvatarProblem.NotHumanoid
                : AvatarProblem.MissingBones;
            return (problem, usable);
        }

        private async Task<AvatarModelInfo> ReadModelAsync(IAvatarLoader loader, string id, string variant, CancellationToken cancellationToken)
        {
            string model = Path.Combine(_store.ImportFolderOf(id), AvatarStore.ModelFile(loader.Format));
            Task<IAvatarModel> loading = variant != null && loader is IAvatarVariantLoader variants
                ? variants.LoadAsync(model, variant, cancellationToken)
                : loader.LoadAsync(model, cancellationToken);
            using (IAvatarModel loaded = await loading)
            {
                IReadOnlyList<AvatarBone> missing = AvatarBones.MissingRequired(loaded.Rig.Has);
                if (missing.Count > 0)
                {
                    throw new AvatarLoadException(AvatarProblem.MissingBones, $"The model lacks the required bones {string.Join(", ", missing)}.");
                }

                return loaded.Info;
            }
        }

        private void TryDeleteImport(string id)
        {
            try
            {
                _store.DeleteImport(id);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Removed at the next start by CleanImports.
                _log?.Warning($"Could not delete the temporary folder of avatar {id}; it is removed at the next start.", exception);
            }
        }
    }
}
