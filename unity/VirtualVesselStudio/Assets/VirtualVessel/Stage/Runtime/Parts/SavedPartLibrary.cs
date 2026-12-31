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
    internal sealed class SavedPartLibrary
    {
        private static readonly TimeSpan s_saveDelay = TimeSpan.FromSeconds(0.5);

        private readonly string _folder;
        private readonly ISystemClock _time;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly List<Entry> _entries;
        private readonly ObservableValue<IReadOnlyList<SavedPart>> _items;

        public SavedPartLibrary(string folder, ISystemClock time, IMonotonicClock clock, ILog log)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _entries = Load();
            _items = new ObservableValue<IReadOnlyList<SavedPart>>(ListItems());
        }

        /// <summary>In the order they were registered.</summary>
        public IReadOnlyObservable<IReadOnlyList<SavedPart>> Items => _items;

        public SavedPart Find(string id)
        {
            return EntryOf(id)?.Saved;
        }

        /// <summary>The registration's own copy of its picture.</summary>
        public string PictureOf(SavedPart saved)
        {
            return Path.Combine(_folder, saved.Id, saved.Part.Picture);
        }

        /// <summary>
        /// Registers a part; written after a moment, like every later change. Its picture is copied apart
        /// (<see cref="CopyPictureAsync"/>).
        /// </summary>
        /// <param name="id">The id it had, for a registration that is gone; taken when nothing is there, or a new one.</param>
        public SavedPart Add(StreamPart part, string id = null)
        {
            string own = SavedPartRules.IsId(id) && !Directory.Exists(FolderOf(id)) ? id : SavedPartRules.NewId(Guid.NewGuid());
            var entry = new Entry(new SavedPart(own, part, null, _time.UtcNow), CreateSaves(own));
            _entries.Add(entry);
            Changed(entry);
            return entry.Saved;
        }

        public async Task<CrudResult> CopyPictureAsync(SavedPart saved, string source)
        {
            CrudResult copied = await PictureFiles.CopyAsync(source, PictureOf(saved));
            if (!copied.Ok)
            {
                _log?.Warning($"The picture of the registered part {saved.Id} could not be copied. {copied.Detail}");
            }

            return copied;
        }

        /// <summary>Changes how a registered part looks; its picture stays.</summary>
        public void Update(string id, StreamPart part)
        {
            Entry entry = EntryOf(id);
            if (entry != null)
            {
                entry.Saved = new SavedPart(id, part.WithPicture(entry.Saved.Part.Picture), entry.Saved.Layout, entry.Saved.AddedAt);
                Changed(entry);
            }
        }

        /// <summary>Remembers where the part is, to put it there the next time.</summary>
        public void SetLayout(string id, FrameLayout layout)
        {
            Entry entry = EntryOf(id);
            if (entry != null && entry.Saved.Layout != layout)
            {
                entry.Saved = new SavedPart(id, entry.Saved.Part, layout, entry.Saved.AddedAt);
                Changed(entry);
            }
        }

        public async Task<CrudResult> DeleteAsync(string id)
        {
            Entry entry = EntryOf(id);
            if (entry == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no registered part {id}.");
            }

            // Out of the list first: a save started meanwhile would bring the folder back.
            int place = _entries.IndexOf(entry);
            _entries.Remove(entry);
            await entry.Saves.FlushAsync();
            CrudResult deleted = await Task.Run(() => CrudResult.Run(() => DeleteFolder(FolderOf(id)), "Deleting a registered part"));
            if (!deleted.Ok)
            {
                _entries.Insert(Math.Min(place, _entries.Count), entry);
                entry.Saves.Changed(SavedPartRules.ToSettings(entry.Saved));
            }

            _items.Value = ListItems();
            return deleted;
        }

        public void Tick()
        {
            foreach (Entry entry in _entries)
            {
                entry.Saves.Tick();
            }
        }

        public Task FlushAsync()
        {
            return Task.WhenAll(_entries.Select(entry => entry.Saves.FlushAsync()).ToArray());
        }

        private void Changed(Entry entry)
        {
            entry.Saves.Changed(SavedPartRules.ToSettings(entry.Saved));
            _items.Value = ListItems();
        }

        private Entry EntryOf(string id)
        {
            return id == null ? null : _entries.Find(entry => entry.Saved.Id == id);
        }

        private IReadOnlyList<SavedPart> ListItems()
        {
            return _entries.Select(entry => entry.Saved).ToArray();
        }

        private string FolderOf(string id)
        {
            return Path.Combine(_folder, id);
        }

        private List<Entry> Load()
        {
            CrudResult<List<Entry>> loaded = CrudResult<List<Entry>>.Run(
                () => !Directory.Exists(_folder)
                    ? new List<Entry>()
                    : Directory.EnumerateDirectories(_folder)
                        .Select(Path.GetFileName)
                        .Where(SavedPartRules.IsId)
                        .Select(LoadOne)
                        .Where(entry => entry != null)
                        .OrderBy(entry => entry.Saved.AddedAt)
                        .ThenBy(entry => entry.Saved.Name, StringComparer.Ordinal)
                        .ToList(),
                "Listing the registered parts");
            if (!loaded.Ok)
            {
                _log?.Warning(loaded.Detail);
                return new List<Entry>();
            }

            return loaded.Value;
        }

        // One that cannot be used is left out and its folder left alone: a newer version may know it.
        private Entry LoadOne(string id)
        {
            if (!File.Exists(Path.Combine(FolderOf(id), SavedPartSettings.FileName)))
            {
                return null;
            }

            // Loaded and saved through one store, so fields this version does not know are kept (CLAUDE.md 25).
            ConfigFileStore<SavedPartSettings> store = CreateStore(id);
            ConfigLoadResult<SavedPartSettings> loaded = store.Load();
            SavedPart saved = loaded.Status == ConfigLoadStatus.Recovered ? null : SavedPartRules.ToSaved(id, loaded.Value);
            if (saved == null)
            {
                _log?.Warning($"The registered part {id} cannot be used ({loaded.Status}).");
                return null;
            }

            return new Entry(saved, CreateSaves(store));
        }

        private ConfigSaveScheduler<SavedPartSettings> CreateSaves(string id)
        {
            return CreateSaves(CreateStore(id));
        }

        private ConfigSaveScheduler<SavedPartSettings> CreateSaves(ConfigFileStore<SavedPartSettings> store)
        {
            return new ConfigSaveScheduler<SavedPartSettings>(store, _clock, s_saveDelay, failure => _log?.Warning($"Failed to save a registered part to {store.FilePath}.", failure));
        }

        private ConfigFileStore<SavedPartSettings> CreateStore(string id)
        {
            return new ConfigFileStore<SavedPartSettings>(FolderOf(id), SavedPartSettings.FileName, SavedPartSettings.SchemaVersion, () => new SavedPartSettings(), _time);
        }

        private static void DeleteFolder(string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        private sealed class Entry
        {
            public Entry(SavedPart saved, ConfigSaveScheduler<SavedPartSettings> saves)
            {
                Saved = saved;
                Saves = saves;
            }

            public SavedPart Saved { get; set; }

            public ConfigSaveScheduler<SavedPartSettings> Saves { get; }
        }
    }
}
