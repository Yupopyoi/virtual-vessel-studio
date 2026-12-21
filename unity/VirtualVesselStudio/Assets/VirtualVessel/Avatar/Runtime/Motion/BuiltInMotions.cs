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

namespace VirtualVessel.Avatar
{
    /// <summary>The list of the motions that come with the app, built-in-motions.json (avatar detailed design 7.12).</summary>
    public sealed class BuiltInMotionManifest
    {
        public const int SchemaVersion = 1;

        public List<BuiltInMotion> Motions { get; set; } = new List<BuiltInMotion>();
    }

    public sealed class BuiltInMotion
    {
        /// <summary>Stable across versions, such as "wave"; what <see cref="BuiltInMotionState"/> remembers.</summary>
        public string Id { get; set; }

        /// <summary>The file, relative to the manifest's folder.</summary>
        public string File { get; set; }

        /// <summary>The name per language code, such as "ja" and "en".</summary>
        public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// built-in-motions.json in the Data Root's Motions folder: which built-in motions were added. A motion is added
    /// once; one the user deleted does not come back.
    /// </summary>
    public sealed class BuiltInMotionState
    {
        public const int SchemaVersion = 1;

        public List<string> Added { get; set; } = new List<string>();
    }

    /// <summary>
    /// Adds the motions that come with the app to the motion library, as ordinary registrations the user can rename,
    /// turn off, and delete (avatar detailed design 7.12), as the built-in BGM and sound effects are added. Runs after
    /// startup without holding it up, and adds only what it has not added before, so a later version can bring new
    /// ones. The motions are the app's own, made from its developer's recorded movements, so no terms are shown.
    /// </summary>
    public sealed class BuiltInMotions : IApplicationService
    {
        public const string ServiceName = "BuiltInMotions";

        /// <summary>The folder under StreamingAssets with the files and their list.</summary>
        public const string Folder = "Motions/BuiltIn";

        public const string ManifestFile = "built-in-motions.json";
        public const string StateFile = "built-in-motions.json";
        public const string FallbackLanguage = "en";

        private readonly IMotionLibrary _library;
        private readonly string _builtInFolder;
        private readonly string _language;
        private readonly ILog _log;
        private readonly ConfigFileStore<BuiltInMotionManifest> _manifest;
        private readonly ConfigFileStore<BuiltInMotionState> _state;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();

        /// <param name="library">The motion library; null when the avatar has none, and then nothing is added.</param>
        /// <param name="builtInFolder">The folder with the files and <see cref="ManifestFile"/>.</param>
        /// <param name="motionsFolder">The Data Root's Motions folder, where <see cref="StateFile"/> is kept.</param>
        /// <param name="language">The language of the names the motions are added with; the user may rename them later.</param>
        public BuiltInMotions(IMotionLibrary library, string builtInFolder, string motionsFolder, string language, ISystemClock clock, ILog log)
        {
            _library = library;
            _builtInFolder = builtInFolder ?? throw new ArgumentNullException(nameof(builtInFolder));
            _language = language;
            _log = log;
            _manifest = new ConfigFileStore<BuiltInMotionManifest>(builtInFolder, ManifestFile, BuiltInMotionManifest.SchemaVersion, () => new BuiltInMotionManifest(), clock);
            _state = new ConfigFileStore<BuiltInMotionState>(motionsFolder, StateFile, BuiltInMotionState.SchemaVersion, () => new BuiltInMotionState(), clock);
        }

        public string Name => ServiceName;

        /// <summary>The adding that runs now, for tests.</summary>
        public Task Adding { get; private set; } = Task.CompletedTask;

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            // Not awaited: copying the files on the first start must not hold up the app.
            Adding = _library == null ? Task.CompletedTask : AddMissingAsync(_stop.Token);
            return Task.CompletedTask;
        }

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _stop.Cancel();
            try
            {
                await Adding.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _stop.Dispose();
        }

        /// <summary>The built-in motions not added yet, in the list's order. Pure.</summary>
        public static IReadOnlyList<BuiltInMotion> Missing(IEnumerable<BuiltInMotion> motions, IEnumerable<string> added)
        {
            var done = new HashSet<string>(added ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return (motions ?? Enumerable.Empty<BuiltInMotion>())
                .Where(motion => motion != null && !string.IsNullOrEmpty(motion.Id) && !done.Contains(motion.Id) && IsInside(motion.File))
                .ToList();
        }

        /// <summary>The motion's name in <paramref name="language"/>, else in English, else its ID. Pure.</summary>
        public static string NameFor(BuiltInMotion motion, string language)
        {
            if (motion.Names != null)
            {
                if (language != null && motion.Names.TryGetValue(language, out string name) && !string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }

                if (motion.Names.TryGetValue(FallbackLanguage, out string fallback) && !string.IsNullOrWhiteSpace(fallback))
                {
                    return fallback;
                }
            }

            return motion.Id;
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

        private async Task AddMissingAsync(CancellationToken cancellationToken)
        {
            try
            {
                await AddAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                // The Data Root may be unwritable; the user's own motions still play, and the next start tries again.
                _log?.Warning("The built-in motions could not be added.", exception);
            }
        }

        private async Task AddAsync(CancellationToken cancellationToken)
        {
            if (!Directory.Exists(_builtInFolder))
            {
                _log?.Information("There are no built-in motions to add.");
                return;
            }

            ConfigLoadResult<BuiltInMotionManifest> manifest = _manifest.Load();
            ConfigLoadResult<BuiltInMotionState> state = _state.Load();
            List<string> added = state.Value.Added ?? new List<string>();
            IReadOnlyList<BuiltInMotion> missing = Missing(manifest.Value.Motions, added);
            if (missing.Count == 0)
            {
                return;
            }

            int failed = 0;
            foreach (BuiltInMotion motion in missing)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CrudResult<MotionAdded> result = await _library.AddAsync(Path.Combine(_builtInFolder, motion.File), null, cancellationToken).ConfigureAwait(false);
                if (!result.Ok || result.Value.Records.Count == 0)
                {
                    // Not remembered, so it is tried again on the next start.
                    failed++;
                    _log?.Warning($"Built-in motion {motion.Id} could not be added: {(result.Ok ? "nothing was readable" : result.ToString())}");
                    continue;
                }

                foreach (MotionRecord record in result.Value.Records)
                {
                    CrudResult<MotionRecord> named = _library.Update(record.Id, new MotionChange(name: NameFor(motion, _language)));
                    if (!named.Ok)
                    {
                        _log?.Warning($"Built-in motion {motion.Id} keeps its file name: {named}");
                    }
                }

                // Remembered after each one, so a stop part way does not add the same motion twice.
                added = new List<string>(added) { motion.Id };
                _state.Save(new BuiltInMotionState { Added = added });
            }

            _log?.Information($"Added {missing.Count - failed} built-in motions; {failed} could not be added.");
        }
    }
}
