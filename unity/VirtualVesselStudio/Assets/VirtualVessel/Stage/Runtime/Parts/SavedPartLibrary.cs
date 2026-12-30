using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The registered parts as saved-&lt;GUID&gt;/ folders in the Data Root's StreamParts folder, each with its
    /// saved-part.json and, for a picture, a copy of the file (stream parts detailed design 3.6). Main thread only.
    /// </summary>
    internal sealed class SavedPartLibrary : ISavedParts
    {
        private readonly string _folder;
        private readonly ISystemClock _clock;
        private readonly ILog _log;
        private readonly ObservableValue<IReadOnlyList<SavedPart>> _items;

        public SavedPartLibrary(string folder, ISystemClock clock, ILog log)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _items = new ObservableValue<IReadOnlyList<SavedPart>>(Load());
        }

        public IReadOnlyObservable<IReadOnlyList<SavedPart>> Items => _items;

        public SavedPart Find(string id)
        {
            return _items.Value.FirstOrDefault(item => item.Id == id);
        }

        /// <summary>The registration's own copy of its picture; null for the other kinds.</summary>
        public string PictureOf(SavedPart saved)
        {
            return saved.Part.Picture == null ? null : Path.Combine(_folder, saved.Id, saved.Part.Picture);
        }

        /// <param name="picture">The picture to copy, for a picture part; null for the other kinds.</param>
        public async Task<CrudResult<SavedPart>> AddAsync(StreamPart part, FrameLayout layout, string name, string picture)
        {
            string unique = SavedPartRules.UniqueName(name ?? string.Empty, _items.Value.Select(item => item.Name));
            if (unique.Length == 0)
            {
                return CrudResult<SavedPart>.Fail(CrudError.Invalid, "A registered part needs a name.");
            }

            var saved = new SavedPart(SavedPartRules.NewId(Guid.NewGuid()), part.WithName(unique), layout, _clock.UtcNow);
            CrudResult written = await Task.Run(() => Write(saved, picture));
            if (!written.Ok)
            {
                return CrudResult<SavedPart>.From(written);
            }

            _items.Value = _items.Value.Append(saved).ToArray();
            return CrudResult<SavedPart>.Success(saved);
        }

        public CrudResult Delete(string id)
        {
            if (!SavedPartRules.IsId(id) || Find(id) == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no registered part {id}.");
            }

            CrudResult deleted = CrudResult.Run(() => DeleteFolder(Path.Combine(_folder, id)), "Deleting a registered part");
            if (deleted.Ok)
            {
                _items.Value = _items.Value.Where(item => item.Id != id).ToArray();
            }

            return deleted;
        }

        // Written into a folder beside the target and then moved, so a half-written registration is never listed.
        private CrudResult Write(SavedPart saved, string picture)
        {
            string folder = Path.Combine(_folder, saved.Id);
            string staging = folder + ".part";
            CrudResult written = CrudResult.Run(
                () =>
                {
                    Directory.CreateDirectory(staging);
                    if (picture != null)
                    {
                        File.Copy(picture, Path.Combine(staging, saved.Part.Picture));
                    }

                    Store(staging).Save(SavedPartRules.ToSettings(saved));
                    Directory.Move(staging, folder);
                },
                "Registering a part");
            if (!written.Ok)
            {
                CrudResult cleaned = CrudResult.Run(() => DeleteFolder(staging), "Deleting a registration that failed");
                if (!cleaned.Ok)
                {
                    _log?.Warning(cleaned.Detail);
                }
            }

            return written;
        }

        private IReadOnlyList<SavedPart> Load()
        {
            CrudResult<List<SavedPart>> loaded = CrudResult<List<SavedPart>>.Run(
                () => !Directory.Exists(_folder)
                    ? new List<SavedPart>()
                    : Directory.EnumerateDirectories(_folder).Select(Path.GetFileName).Where(SavedPartRules.IsId).Select(LoadOne).Where(saved => saved != null).OrderBy(saved => saved.AddedAt).ThenBy(saved => saved.Name, StringComparer.Ordinal).ToList(),
                "Listing the registered parts");
            if (!loaded.Ok)
            {
                _log?.Warning(loaded.Detail);
                return Array.Empty<SavedPart>();
            }

            return loaded.Value;
        }

        // One that cannot be used is left out and its folder left alone: a newer version may know it.
        private SavedPart LoadOne(string id)
        {
            string folder = Path.Combine(_folder, id);
            if (!File.Exists(Path.Combine(folder, SavedPartSettings.FileName)))
            {
                return null;
            }

            ConfigLoadResult<SavedPartSettings> loaded = Store(folder).Load();
            SavedPart saved = loaded.Status == ConfigLoadStatus.Recovered ? null : SavedPartRules.ToSaved(id, loaded.Value);
            if (saved == null)
            {
                _log?.Warning($"The registered part {id} cannot be used ({loaded.Status}).");
            }

            return saved;
        }

        private ConfigFileStore<SavedPartSettings> Store(string folder)
        {
            return new ConfigFileStore<SavedPartSettings>(folder, SavedPartSettings.FileName, SavedPartSettings.SchemaVersion, () => new SavedPartSettings(), _clock);
        }

        private static void DeleteFolder(string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
