using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The registered transitions as transition-&lt;GUID&gt;/ folders in the Data Root's Transitions folder, each with its
    /// transition.json, the copy of the file, and a video's sound (Stage detailed design 7.8). Main thread only.
    /// </summary>
    internal sealed class TransitionLibrary
    {
        private static readonly TimeSpan s_saveDelay = TimeSpan.FromSeconds(0.5);

        private readonly string _folder;
        private readonly ISystemClock _time;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly List<Entry> _entries;
        private readonly ObservableValue<IReadOnlyList<SavedTransition>> _items;

        public TransitionLibrary(string folder, ISystemClock time, IMonotonicClock clock, ILog log)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _entries = Load();
            _items = new ObservableValue<IReadOnlyList<SavedTransition>>(ListItems());
        }

        public IReadOnlyObservable<IReadOnlyList<SavedTransition>> Items => _items;

        public DateTimeOffset Now => _time.UtcNow;

        public SavedTransition Find(string id)
        {
            return EntryOf(id)?.Item;
        }

        public string FileOf(SavedTransition item)
        {
            return Path.Combine(FolderOf(item.Id), item.File);
        }

        public string SoundOf(SavedTransition item)
        {
            return Path.Combine(FolderOf(item.Id), TransitionSound.FileName);
        }

        /// <summary>The folder of a registration, there or not.</summary>
        public string FolderOf(string id)
        {
            return Path.Combine(_folder, id);
        }

        /// <summary>Adds a registration whose files are in its folder already; written after a moment, like every later change.</summary>
        public void Add(SavedTransition item)
        {
            var entry = new Entry(item, CreateSaves(CreateStore(item.Id)));
            _entries.Add(entry);
            Changed(entry);
        }

        /// <summary>False when it is not registered.</summary>
        public bool Update(SavedTransition item)
        {
            Entry entry = EntryOf(item.Id);
            if (entry == null)
            {
                return false;
            }

            entry.Item = item;
            Changed(entry);
            return true;
        }

        public async Task<CrudResult> DeleteAsync(string id)
        {
            Entry entry = EntryOf(id);
            if (entry == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no transition {id}.");
            }

            // Out of the list first: what shows it lets go of its files, and a save started meanwhile would bring the folder back.
            int place = _entries.IndexOf(entry);
            _entries.Remove(entry);
            _items.Value = ListItems();
            await entry.Saves.FlushAsync();
            CrudResult deleted = await DeleteFolderAsync(id);
            if (!deleted.Ok)
            {
                _entries.Insert(Math.Min(place, _entries.Count), entry);
                Changed(entry);
            }

            return deleted;
        }

        /// <summary>
        /// Deletes a registration's folder, also one never registered. Tried again for a moment: Windows lets go of a
        /// video's file a little after its player is gone.
        /// </summary>
        public Task<CrudResult> DeleteFolderAsync(string id)
        {
            string folder = FolderOf(id);
            return Task.Run(async () =>
            {
                CrudResult deleted = Delete(folder);
                for (int attempt = 0; !deleted.Ok && attempt < 10; attempt++)
                {
                    await Task.Delay(100);
                    deleted = Delete(folder);
                }

                return deleted;
            });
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

        private static CrudResult Delete(string folder)
        {
            return CrudResult.Run(
                () =>
                {
                    if (Directory.Exists(folder))
                    {
                        Directory.Delete(folder, recursive: true);
                    }
                },
                "Deleting a transition");
        }

        private void Changed(Entry entry)
        {
            entry.Saves.Changed(TransitionRules.ToSettings(entry.Item));
            _items.Value = ListItems();
        }

        private Entry EntryOf(string id)
        {
            return id == null ? null : _entries.Find(entry => entry.Item.Id == id);
        }

        private IReadOnlyList<SavedTransition> ListItems()
        {
            return _entries.Select(entry => entry.Item).ToArray();
        }

        private List<Entry> Load()
        {
            CrudResult<List<Entry>> loaded = CrudResult<List<Entry>>.Run(
                () => !Directory.Exists(_folder)
                    ? new List<Entry>()
                    : Directory.EnumerateDirectories(_folder)
                        .Select(Path.GetFileName)
                        .Where(TransitionRules.IsId)
                        .Select(LoadOne)
                        .Where(entry => entry != null)
                        .OrderBy(entry => entry.Item.AddedAt)
                        .ThenBy(entry => entry.Item.Name, StringComparer.Ordinal)
                        .ToList(),
                "Listing the transitions");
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
            if (!File.Exists(Path.Combine(FolderOf(id), TransitionSettings.FileName)))
            {
                return null;
            }

            // Loaded and saved through one store, so fields this version does not know are kept (CLAUDE.md 25).
            ConfigFileStore<TransitionSettings> store = CreateStore(id);
            ConfigLoadResult<TransitionSettings> loaded = store.Load();
            SavedTransition item = loaded.Status == ConfigLoadStatus.Recovered ? null : TransitionRules.ToSaved(id, loaded.Value);
            if (item == null)
            {
                _log?.Warning($"The transition {id} cannot be used ({loaded.Status}).");
                return null;
            }

            return new Entry(item, CreateSaves(store));
        }

        private ConfigSaveScheduler<TransitionSettings> CreateSaves(ConfigFileStore<TransitionSettings> store)
        {
            return new ConfigSaveScheduler<TransitionSettings>(store, _clock, s_saveDelay, failure => _log?.Warning($"Failed to save a transition to {store.FilePath}.", failure));
        }

        private ConfigFileStore<TransitionSettings> CreateStore(string id)
        {
            return new ConfigFileStore<TransitionSettings>(FolderOf(id), TransitionSettings.FileName, TransitionSettings.SchemaVersion, () => new TransitionSettings(), _time);
        }

        private sealed class Entry
        {
            public Entry(SavedTransition item, ConfigSaveScheduler<TransitionSettings> saves)
            {
                Item = item;
                Saves = saves;
            }

            public SavedTransition Item { get; set; }

            public ConfigSaveScheduler<TransitionSettings> Saves { get; }
        }
    }
}
