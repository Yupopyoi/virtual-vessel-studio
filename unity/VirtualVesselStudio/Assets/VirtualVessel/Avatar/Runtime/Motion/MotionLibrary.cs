using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Avatar
{
    /// <summary>motion-profile.json beside a registered motion (avatar detailed design 7.12).</summary>
    public sealed class MotionProfile
    {
        public const int SchemaVersion = 1;

        public string Name { get; set; }

        /// <summary>Whether the automatic motion plays it.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>The motion file's own name.</summary>
        public string OriginalName { get; set; }

        /// <summary>The name of the file the user chose, an archive or the motion itself.</summary>
        public string SourceName { get; set; }

        /// <summary>Names of the files beside it that looked like its terms, shown when it was added.</summary>
        public List<string> TermsFiles { get; set; } = new List<string>();

        /// <summary>ISO 8601 in UTC.</summary>
        public string AddedAtUtc { get; set; }
    }

    /// <summary>One registered motion.</summary>
    public sealed class MotionRecord
    {
        public MotionRecord(string id, string name, bool enabled, string originalName, string sourceName, IReadOnlyList<string> termsFiles, DateTimeOffset addedAt, string path)
        {
            Id = id;
            Name = name;
            Enabled = enabled;
            OriginalName = originalName;
            SourceName = sourceName;
            TermsFiles = termsFiles ?? Array.Empty<string>();
            AddedAt = addedAt;
            Path = path;
        }

        public string Id { get; }

        public string Name { get; }

        public bool Enabled { get; }

        public string OriginalName { get; }

        public string SourceName { get; }

        public IReadOnlyList<string> TermsFiles { get; }

        public DateTimeOffset AddedAt { get; }

        /// <summary>The copy in the library, which playback reads.</summary>
        public string Path { get; }
    }

    /// <summary>What a file the user chose would register, shown for them to confirm before it is copied.</summary>
    public sealed class MotionPreview
    {
        public MotionPreview(int count, int skipped, IReadOnlyList<string> termsFiles)
        {
            Count = count;
            Skipped = skipped;
            TermsFiles = termsFiles ?? Array.Empty<string>();
        }

        /// <summary>How many motions would be registered.</summary>
        public int Count { get; }

        /// <summary>How many motion files could not be read and would be left out.</summary>
        public int Skipped { get; }

        /// <summary>Names of files beside the motions that look like their terms, for the user to read.</summary>
        public IReadOnlyList<string> TermsFiles { get; }
    }

    /// <summary>What adding a file registered, and what it left out.</summary>
    public sealed class MotionAdded
    {
        public MotionAdded(IReadOnlyList<MotionRecord> records, IReadOnlyList<string> termsFiles, int skipped, bool declined = false)
        {
            Records = records;
            TermsFiles = termsFiles;
            Skipped = skipped;
            Declined = declined;
        }

        /// <summary>Whether the user declined when asked to confirm; then nothing was registered.</summary>
        public bool Declined { get; }

        public IReadOnlyList<MotionRecord> Records { get; }

        /// <summary>Names of files in the archive that look like the motions' terms, for the user to read.</summary>
        public IReadOnlyList<string> TermsFiles { get; }

        /// <summary>How many motion files could not be read and were not registered.</summary>
        public int Skipped { get; }
    }

    /// <summary>A change to a registration: the values to set, the others left as they are.</summary>
    public readonly struct MotionChange
    {
        public MotionChange(string name = null, bool? enabled = null)
        {
            Name = name;
            Enabled = enabled;
        }

        public string Name { get; }

        public bool? Enabled { get; }
    }

    /// <summary>
    /// The motions the user added for the automatic motion (avatar detailed design 7.12). Every operation reports
    /// its failure as a result and leaves handling it to the caller (system design 6.31).
    /// </summary>
    public interface IMotionLibrary
    {
        /// <summary>The extensions offered in a file dialog, with their dots.</summary>
        IReadOnlyList<string> FileExtensions { get; }

        /// <summary>Raised after a registration was added, changed, or deleted; on any thread.</summary>
        event Action Changed;

        /// <summary>Every registration that can be read, in the order they were added.</summary>
        CrudResult<IReadOnlyList<MotionRecord>> List();

        /// <summary>NotFound when there is no such registration.</summary>
        CrudResult<MotionRecord> Get(string id);

        /// <summary>
        /// Registers every motion in the file (a motion, or an archive of motions), each as its own registration
        /// named after its file, once <paramref name="confirm"/> agrees; null registers without asking. Invalid when
        /// none can be read, StorageFailed when they could not be copied. <paramref name="confirm"/> runs on the
        /// caller's context.
        /// </summary>
        Task<CrudResult<MotionAdded>> AddAsync(string sourcePath, Func<MotionPreview, Task<bool>> confirm, CancellationToken cancellationToken);

        /// <summary>Invalid for an empty or too long name; NotFound without the registration.</summary>
        CrudResult<MotionRecord> Update(string id, MotionChange change);

        /// <summary>A registration that is not there succeeds.</summary>
        CrudResult Delete(string id);
    }

    /// <summary>
    /// The registered motions as Motions/motion-&lt;id&gt;/ folders in the Data Root, each with a copy of the motion
    /// file and its motion-profile.json. The files are read by an <see cref="IMotionFormat"/>.
    /// </summary>
    public sealed class MotionLibrary : IMotionLibrary
    {
        public const string ProfileFile = "motion-profile.json";
        public const string MotionFileName = "motion";
        public const int MaxNameLength = 60;

        /// <summary>The most motions one file registers: an archive holds a dance or a few, not a library.</summary>
        public const int MaxPerSource = 50;

        private const string Prefix = "motion-";

        private readonly string _root;
        private readonly IMotionFormat _format;
        private readonly string _extension;
        private readonly ISystemClock _clock;
        private readonly Func<string> _newId;

        /// <param name="folder">The Data Root's Motions folder.</param>
        /// <param name="extension">The extension the motion files are kept with, with its dot.</param>
        /// <param name="newId">A new ID's unique part.</param>
        public MotionLibrary(string folder, IMotionFormat format, string extension, ISystemClock clock, Func<string> newId)
        {
            _root = folder ?? throw new ArgumentNullException(nameof(folder));
            _format = format ?? throw new ArgumentNullException(nameof(format));
            _extension = extension ?? throw new ArgumentNullException(nameof(extension));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _newId = newId ?? throw new ArgumentNullException(nameof(newId));
        }

        public event Action Changed;

        public IReadOnlyList<string> FileExtensions => _format.FileExtensions;

        public CrudResult<IReadOnlyList<MotionRecord>> List()
        {
            return CrudResult<IReadOnlyList<MotionRecord>>.Run(() =>
            {
                var records = new List<MotionRecord>();
                if (!Directory.Exists(_root))
                {
                    return records;
                }

                foreach (string folder in Directory.GetDirectories(_root))
                {
                    string id = Path.GetFileName(folder);
                    MotionRecord record = IsId(id) ? Load(id) : null;
                    if (record != null)
                    {
                        records.Add(record);
                    }
                }

                return Arrange(records);
            }, "Listing motions");
        }

        public CrudResult<MotionRecord> Get(string id)
        {
            if (!IsId(id))
            {
                return CrudResult<MotionRecord>.Fail(CrudError.Invalid, $"'{id}' is not a motion ID.");
            }

            CrudResult<MotionRecord> read = CrudResult<MotionRecord>.Run(() => Load(id), $"Reading motion {id}");
            return read.Ok && read.Value == null ? CrudResult<MotionRecord>.Fail(CrudError.NotFound, $"There is no motion {id}.") : read;
        }

        public async Task<CrudResult<MotionAdded>> AddAsync(string sourcePath, Func<MotionPreview, Task<bool>> confirm, CancellationToken cancellationToken)
        {
            // Back on the caller's context after reading, so the confirmation can be shown there.
            (CrudResult failure, MotionSource source, List<MotionFile> readable) = await Task.Run(() => Open(sourcePath, cancellationToken), cancellationToken);
            if (!failure.Ok)
            {
                return CrudResult<MotionAdded>.From(failure);
            }

            int skipped = source.Motions.Count - readable.Count;
            if (confirm != null && !await confirm(new MotionPreview(readable.Count, skipped, source.TermsFiles)))
            {
                return CrudResult<MotionAdded>.Success(new MotionAdded(Array.Empty<MotionRecord>(), source.TermsFiles, skipped, declined: true));
            }

            CrudResult<MotionAdded> added = await Task.Run(() => Write(Path.GetFileName(sourcePath), source.TermsFiles, readable, skipped, cancellationToken), cancellationToken).ConfigureAwait(false);
            if (added.Ok)
            {
                Changed?.Invoke();
            }

            return added;
        }

        public CrudResult<MotionRecord> Update(string id, MotionChange change)
        {
            string name = null;
            if (change.Name != null)
            {
                name = CleanName(change.Name);
                if (name == null)
                {
                    return CrudResult<MotionRecord>.Fail(CrudError.Invalid, "The name is empty or too long.");
                }
            }

            CrudResult<MotionRecord> current = Get(id);
            if (!current.Ok)
            {
                return current;
            }

            CrudResult<MotionRecord> updated = CrudResult<MotionRecord>.Run(() =>
            {
                // Loaded and saved through one store, so fields this version does not know are kept (CLAUDE.md 25).
                ConfigFileStore<MotionProfile> store = Store(id);
                MotionProfile profile = store.Load().Value;
                profile.Name = name ?? profile.Name;
                profile.Enabled = change.Enabled ?? profile.Enabled;
                store.Save(profile);
                return Load(id);
            }, $"Changing motion {id}");
            if (updated.Ok)
            {
                Changed?.Invoke();
            }

            return updated;
        }

        public CrudResult Delete(string id)
        {
            if (!IsId(id))
            {
                return CrudResult.Fail(CrudError.Invalid, $"'{id}' is not a motion ID.");
            }

            // The player reads a motion's file whole before it plays, so a playing motion can go.
            CrudResult deleted = CrudResult.Run(() =>
            {
                string folder = FolderOf(id);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }, $"Deleting motion {id}");
            if (deleted.Ok)
            {
                Changed?.Invoke();
            }

            return deleted;
        }

        /// <summary>Whether <paramref name="id"/> is a motion's ID (no path in it). Pure.</summary>
        public static bool IsId(string id)
        {
            return !string.IsNullOrEmpty(id)
                && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                && !id.EndsWith(".part", StringComparison.Ordinal)
                && id.StartsWith(Prefix, StringComparison.Ordinal)
                && id.Length > Prefix.Length;
        }

        /// <summary>A name trimmed, or null when it is empty or longer than <see cref="MaxNameLength"/>. Pure.</summary>
        public static string CleanName(string name)
        {
            string trimmed = name?.Trim();
            return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength ? null : trimmed;
        }

        /// <summary>A name for a motion from its file's name, cut to <see cref="MaxNameLength"/>. Pure.</summary>
        public static string NameFor(string fileName)
        {
            string name = Path.GetFileNameWithoutExtension(fileName ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return "Motion";
            }

            return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name;
        }

        /// <summary>The registrations by when they were added, then by name. Pure.</summary>
        public static IReadOnlyList<MotionRecord> Arrange(IReadOnlyList<MotionRecord> records)
        {
            return records.OrderBy(r => r.AddedAt).ThenBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>The registration a profile describes, with missing values made usable. Pure.</summary>
        public static MotionRecord RecordOf(string id, MotionProfile profile, string filePath)
        {
            DateTimeOffset.TryParse(profile.AddedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset added);
            IReadOnlyList<string> terms = profile.TermsFiles?.Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? new List<string>();
            return new MotionRecord(
                id,
                CleanName(profile.Name) ?? NameFor(profile.OriginalName ?? id),
                profile.Enabled,
                profile.OriginalName,
                profile.SourceName,
                terms,
                added,
                filePath);
        }

        // The motions in the file that can be read, or why there are none.
        private (CrudResult Failure, MotionSource Source, List<MotionFile> Readable) Open(string sourcePath, CancellationToken cancellationToken)
        {
            MotionSource source;
            try
            {
                source = _format.Open(sourcePath, cancellationToken);
            }
            catch (MotionFormatException exception)
            {
                return (CrudResult.Fail(CrudError.Invalid, exception.Message), null, null);
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return (CrudResult.Fail(CrudError.Invalid, $"The file could not be read: {exception.Message}"), null, null);
            }

            var readable = new List<MotionFile>();
            foreach (MotionFile motion in source.Motions)
            {
                if (readable.Count < MaxPerSource && _format.Check(motion.Bytes) == null)
                {
                    readable.Add(motion);
                }
            }

            if (readable.Count == 0)
            {
                return (CrudResult.Fail(CrudError.Invalid, $"The file holds no motion that can be read ({source.Motions.Count} skipped)."), source, readable);
            }

            return (CrudResult.Success, source, readable);
        }

        private CrudResult<MotionAdded> Write(string sourceName, IReadOnlyList<string> termsFiles, List<MotionFile> readable, int skipped, CancellationToken cancellationToken)
        {
            DateTimeOffset now = _clock.UtcNow;
            return CrudResult<MotionAdded>.Run(() =>
            {
                var records = new List<MotionRecord>(readable.Count);
                foreach (MotionFile motion in readable)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string id = Prefix + _newId();
                    var profile = new MotionProfile
                    {
                        Name = NameFor(motion.Name),
                        OriginalName = motion.Name,
                        SourceName = sourceName,
                        TermsFiles = termsFiles.ToList(),
                        AddedAtUtc = now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                    };
                    WriteFile(id, motion.Bytes);
                    Store(id).Save(profile);
                    records.Add(Load(id));
                }

                return new MotionAdded(records, termsFiles, skipped);
            }, $"Adding motions from {sourceName}");
        }

        private string FolderOf(string id)
        {
            return Path.Combine(_root, id);
        }

        private void WriteFile(string id, byte[] bytes)
        {
            // Written into a folder beside the target and then moved, so a half-written file is never listed.
            string folder = FolderOf(id);
            string staging = folder + ".part";
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }

            Directory.CreateDirectory(staging);
            File.WriteAllBytes(Path.Combine(staging, MotionFileName + _extension), bytes);
            Directory.Move(staging, folder);
        }

        // The registration, or null when there is none or its files could not be used.
        private MotionRecord Load(string id)
        {
            string folder = FolderOf(id);
            string file = Path.Combine(folder, MotionFileName + _extension);
            if (!File.Exists(Path.Combine(folder, ProfileFile)) || !File.Exists(file))
            {
                return null;
            }

            ConfigLoadResult<MotionProfile> loaded = Store(id).Load();
            return loaded.Status == ConfigLoadStatus.Recovered ? null : RecordOf(id, loaded.Value, file);
        }

        private ConfigFileStore<MotionProfile> Store(string id)
        {
            return new ConfigFileStore<MotionProfile>(FolderOf(id), ProfileFile, MotionProfile.SchemaVersion, () => new MotionProfile(), _clock);
        }
    }
}
