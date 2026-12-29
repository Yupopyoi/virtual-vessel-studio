using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Audio.Clips
{
    /// <summary>The list of the files that come with the app, built-in-audio.json (BGM and SE detailed design 6.3).</summary>
    public sealed class BuiltInAudioManifest
    {
        public const int SchemaVersion = 1;

        public List<BuiltInAudioClip> Clips { get; set; } = new List<BuiltInAudioClip>();
    }

    public sealed class BuiltInAudioClip
    {
        /// <summary>Stable across versions, such as "se-chime"; what <see cref="BuiltInAudioState"/> remembers.</summary>
        public string Id { get; set; }

        /// <summary>"bgm" or "soundEffect".</summary>
        public string Kind { get; set; }

        /// <summary>The file, relative to the manifest's folder.</summary>
        public string File { get; set; }

        /// <summary>The name per language code, such as "ja" and "en".</summary>
        public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// built-in-audio.json in the Data Root's Audio folder: which built-in files were added, and as which registration,
    /// so the ones the user deleted can be told from those still there.
    /// </summary>
    public sealed class BuiltInAudioState
    {
        // Records is optional, so the version stays: a file without it is read as before (see Present).
        public const int SchemaVersion = 1;

        /// <summary>Every built-in file ever added, by its ID.</summary>
        public List<string> Added { get; set; } = new List<string>();

        /// <summary>The registration each built-in file was added as, by the built-in ID; empty in files written before it.</summary>
        public Dictionary<string, string> Records { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// The BGM and sound effects that come with the app (BGM and SE detailed design 6.3), added to the library as
    /// ordinary registrations the user can rename and delete, only when the user asks (<see cref="IAudioSamples"/>).
    /// </summary>
    public sealed class BuiltInAudioClips : IApplicationService, IAudioSamples
    {
        public const string ServiceName = "BuiltInAudio";

        /// <summary>The folder under StreamingAssets with the files and their list.</summary>
        public const string Folder = "Audio/BuiltIn";

        public const string ManifestFile = "built-in-audio.json";
        public const string StateFile = "built-in-audio.json";
        public const string FallbackLanguage = "en";

        private readonly IAudioClipLibrary _library;
        private readonly string _builtInFolder;
        private readonly string _language;
        private readonly ILog _log;
        private readonly ConfigFileStore<BuiltInAudioManifest> _manifest;
        private readonly ConfigFileStore<BuiltInAudioState> _state;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly SemaphoreSlim _adding = new SemaphoreSlim(1, 1);
        private readonly object _gate = new object();
        private IReadOnlyList<BuiltInAudioClip> _clips;
        private BuiltInAudioState _current;

        /// <param name="builtInFolder">The folder with the files and <see cref="ManifestFile"/>.</param>
        /// <param name="audioFolder">The Data Root's Audio folder, where <see cref="StateFile"/> is kept.</param>
        /// <param name="language">The language of the names the files are added with; the user may rename them later.</param>
        public BuiltInAudioClips(IAudioClipLibrary library, string builtInFolder, string audioFolder, string language, ISystemClock clock, ILog log)
        {
            _library = library ?? throw new ArgumentNullException(nameof(library));
            _builtInFolder = builtInFolder ?? throw new ArgumentNullException(nameof(builtInFolder));
            _language = language;
            _log = log;
            _manifest = new ConfigFileStore<BuiltInAudioManifest>(builtInFolder, ManifestFile, BuiltInAudioManifest.SchemaVersion, () => new BuiltInAudioManifest(), clock);
            _state = new ConfigFileStore<BuiltInAudioState>(audioFolder, StateFile, BuiltInAudioState.SchemaVersion, () => new BuiltInAudioState(), clock);
        }

        public string Name => ServiceName;

        // Nothing is added at start any more: the samples come only when the user asks (user's decision, 2026-12-30).
        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _stop.Cancel();
            // Waits for an adding that runs, which stops at its next file; the state is saved after each one.
            await _adding.WaitAsync(cancellationToken).ConfigureAwait(false);
            _adding.Release();
        }

        public void Dispose()
        {
            _stop.Cancel();
            _stop.Dispose();
        }

        public int MissingCount(AudioClipKind kind)
        {
            CrudResult<IReadOnlyList<AudioClipRecord>> records = _library.List(kind);
            if (!records.Ok)
            {
                return 0;
            }

            try
            {
                IReadOnlyList<BuiltInAudioClip> clips = OfKind(Clips(), kind);
                return Missing(clips, Present(clips, State(), records.Value).Keys).Count;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return 0;
            }
        }

        public Task<CrudResult<int>> AddMissingAsync(AudioClipKind kind, CancellationToken cancellationToken)
        {
            if (!_adding.Wait(0))
            {
                return Task.FromResult(CrudResult<int>.Fail(CrudError.Busy, "The samples are being added."));
            }

            // Off the main thread: the files are copied and decoded, a few megabytes each.
            return Task.Run(async () =>
            {
                try
                {
                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token))
                    {
                        return await AddAsync(kind, linked.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    _log?.Warning("The samples could not be added.", exception);
                    return CrudResult<int>.Fail(CrudError.StorageFailed, exception.Message);
                }
                finally
                {
                    _adding.Release();
                }
            });
        }

        /// <summary>The well-formed built-in files of a kind, in the list's order. Pure.</summary>
        public static IReadOnlyList<BuiltInAudioClip> OfKind(IEnumerable<BuiltInAudioClip> clips, AudioClipKind kind)
        {
            return (clips ?? Enumerable.Empty<BuiltInAudioClip>()).Where(clip => clip != null && KindOf(clip.Kind) == kind).ToList();
        }

        /// <summary>
        /// The built-in files still in the library, by built-in ID, with the registration each is. One added with its
        /// registration remembered is there while that registration is. One added before registrations were remembered
        /// is taken to be the registration with its names (a built-in file keeps them until it is renamed); a renamed
        /// one is then not found and counts as missing. Pure.
        /// </summary>
        public static Dictionary<string, string> Present(IEnumerable<BuiltInAudioClip> clips, BuiltInAudioState state, IEnumerable<AudioClipRecord> records)
        {
            var present = new Dictionary<string, string>(StringComparer.Ordinal);
            List<AudioClipRecord> registered = (records ?? Enumerable.Empty<AudioClipRecord>()).Where(record => record != null).ToList();
            var ids = new HashSet<string>(registered.Select(record => record.Id), StringComparer.Ordinal);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> remembered = state?.Records ?? new Dictionary<string, string>();
            var added = new HashSet<string>(state?.Added ?? new List<string>(), StringComparer.Ordinal);
            foreach (BuiltInAudioClip clip in (clips ?? Enumerable.Empty<BuiltInAudioClip>()).Where(clip => clip?.Id != null))
            {
                if (remembered.TryGetValue(clip.Id, out string recordId))
                {
                    if (recordId != null && ids.Contains(recordId) && taken.Add(recordId))
                    {
                        present[clip.Id] = recordId;
                    }

                    continue;
                }

                if (!added.Contains(clip.Id))
                {
                    continue;
                }

                AudioClipRecord same = registered.FirstOrDefault(record => !taken.Contains(record.Id) && SameNames(record.Names, clip.Names));
                if (same != null)
                {
                    taken.Add(same.Id);
                    present[clip.Id] = same.Id;
                }
            }

            return present;
        }

        private static bool SameNames(IReadOnlyDictionary<string, string> registered, Dictionary<string, string> builtIn)
        {
            if (registered == null || builtIn == null || builtIn.Count == 0 || registered.Count != builtIn.Count)
            {
                return false;
            }

            return builtIn.All(pair => registered.TryGetValue(pair.Key, out string name) && name == pair.Value);
        }

        /// <summary>The built-in files not in <paramref name="present"/>, in the list's order, leaving out malformed ones. Pure.</summary>
        public static IReadOnlyList<BuiltInAudioClip> Missing(IEnumerable<BuiltInAudioClip> clips, IEnumerable<string> present)
        {
            var done = new HashSet<string>(present ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return (clips ?? Enumerable.Empty<BuiltInAudioClip>())
                .Where(clip => clip != null && !string.IsNullOrEmpty(clip.Id) && !done.Contains(clip.Id) && KindOf(clip.Kind) != null && IsInside(clip.File))
                .ToList();
        }

        /// <summary>The clip's name in <paramref name="language"/>, else in English, else its ID. Pure.</summary>
        public static string NameFor(BuiltInAudioClip clip, string language)
        {
            if (clip.Names != null)
            {
                if (language != null && clip.Names.TryGetValue(language, out string name) && !string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }

                if (clip.Names.TryGetValue(FallbackLanguage, out string fallback) && !string.IsNullOrWhiteSpace(fallback))
                {
                    return fallback;
                }
            }

            return clip.Id;
        }

        public static AudioClipKind? KindOf(string kind)
        {
            switch (kind)
            {
                case "bgm":
                    return AudioClipKind.Bgm;
                case "soundEffect":
                    return AudioClipKind.SoundEffect;
                default:
                    return null;
            }
        }

        /// <summary>Whether a file in the list stays under its folder: a plain relative path, without "..". Pure.</summary>
        public static bool IsInside(string file)
        {
            if (string.IsNullOrWhiteSpace(file) || Path.IsPathRooted(file))
            {
                return false;
            }

            return file.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != "..");
        }

        private IReadOnlyList<BuiltInAudioClip> Clips()
        {
            lock (_gate)
            {
                // The list ships with the app and does not change while it runs.
                if (_clips == null)
                {
                    _clips = Directory.Exists(_builtInFolder) ? (IReadOnlyList<BuiltInAudioClip>)_manifest.Load().Value.Clips ?? Array.Empty<BuiltInAudioClip>() : Array.Empty<BuiltInAudioClip>();
                }

                return _clips;
            }
        }

        private BuiltInAudioState State()
        {
            lock (_gate)
            {
                return _current ?? (_current = _state.Load().Value);
            }
        }

        private void Remember(BuiltInAudioState state)
        {
            lock (_gate)
            {
                _state.Save(state);
                _current = state;
            }
        }

        private async Task<CrudResult<int>> AddAsync(AudioClipKind kind, CancellationToken cancellationToken)
        {
            CrudResult<IReadOnlyList<AudioClipRecord>> records = _library.List(kind);
            if (!records.Ok)
            {
                return CrudResult<int>.Fail(records.Error, records.Detail);
            }

            IReadOnlyList<BuiltInAudioClip> clips = OfKind(Clips(), kind);
            BuiltInAudioState state = State();
            Dictionary<string, string> present = Present(clips, state, records.Value);
            IReadOnlyList<BuiltInAudioClip> missing = Missing(clips, present.Keys);
            var remembered = new Dictionary<string, string>(state.Records ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in present)
            {
                remembered[pair.Key] = pair.Value;
            }

            var added = new List<string>(state.Added ?? new List<string>());
            int done = 0;
            int failed = 0;
            foreach (BuiltInAudioClip clip in missing)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = Path.Combine(_builtInFolder, clip.File);
                CrudResult<AudioClipRecord> result = await _library.AddAsync(kind, path, NameFor(clip, _language), clip.Names, cancellationToken).ConfigureAwait(false);
                if (!result.Ok)
                {
                    failed++;
                    _log?.Warning($"Sample {clip.Id} could not be added ({result.Error}): {result.Detail}");
                    continue;
                }

                // Remembered after each one, so a stop part way does not add the same file twice.
                done++;
                remembered[clip.Id] = result.Value.Id;
                if (!added.Contains(clip.Id))
                {
                    added.Add(clip.Id);
                }

                Remember(new BuiltInAudioState { Added = new List<string>(added), Records = new Dictionary<string, string>(remembered) });
            }

            _log?.Information($"Added {done} {kind} samples; {failed} could not be added.");
            return failed > 0
                ? CrudResult<int>.Fail(CrudError.StorageFailed, $"{failed} of {missing.Count} samples could not be added.")
                : CrudResult<int>.Success(done);
        }
    }
}
