using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The registered avatars and the one on the stream (avatar detailed design 8.1): lists the avatar
    /// folders, loads the chosen avatar at startup without holding startup up, places it, and drives it
    /// from tracking every frame. An Optional application service; without it the stream has no avatar.
    /// </summary>
    /// <remarks>Main thread only; file work runs on other threads.</remarks>
    public sealed class AvatarService : IApplicationService, IAvatarService
    {
        public const string ServiceName = "Avatar";

        private readonly AvatarLoaders _loaders;
        private readonly AvatarStore _store;
        private readonly AvatarImporter _importer;
        private readonly OutfitStore _outfitStore;
        private readonly OutfitImporter _outfitImporter;
        private readonly ConfigSaveScheduler<AvatarSettings> _saves;
        private readonly Func<AvatarPlacement> _placement;
        private readonly IFrameLoop _frameLoop;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly ITrackingSource _tracking;
        private readonly ObservableValue<FaceTuning> _faceTuning;
        private readonly ObservableValue<FingerTuning> _fingerTuning;
        private readonly ObservableValue<IReadOnlyList<AvatarEntry>> _avatars = new ObservableValue<IReadOnlyList<AvatarEntry>>(Array.Empty<AvatarEntry>());
        private readonly ObservableValue<string> _current = new ObservableValue<string>(null);
        private readonly ObservableValue<AvatarState> _state = new ObservableValue<AvatarState>(AvatarState.None);
        private readonly ObservableValue<AvatarProblem> _problem = new ObservableValue<AvatarProblem>(AvatarProblem.None);
        private readonly ObservableValue<float?> _height = new ObservableValue<float?>(null);
        private readonly ObservableValue<AvatarAdjustments> _adjustments = new ObservableValue<AvatarAdjustments>(null);
        private readonly ObservableValue<IReadOnlyList<AvatarOutfitView>> _outfits = new ObservableValue<IReadOnlyList<AvatarOutfitView>>(Array.Empty<AvatarOutfitView>());
        private readonly ObservableValue<bool> _canWearOutfits = new ObservableValue<bool>(false);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly PerfTimer _applyTimer;
        private readonly PerfTimer _loadTimer;
        private readonly PerfTimer _loadFrameTimer;
        private AvatarSettings _settings;
        private ExpressionMapping _mapping;
        private IAvatarModel _model;
        private AvatarController _controller;
        private CancellationTokenSource _loading;
        private string _loadingId;
        private int _generation;
        private long _lastFrame;
        private TimeSpan _longestLoadingFrame;
        private IDisposable _tick;

        // The profile of the avatar on the stream, where the user's changes to it are saved.
        private ConfigSaveScheduler<AvatarProfile> _profileSaves;
        private AvatarProfile _profile;

        /// <param name="placement">Where the avatar goes; asked each time one is placed.</param>
        /// <param name="saves">Where changes of the avatar in use go; null to save nothing, as in tests.</param>
        /// <param name="tracking">What moves the avatar; null leaves it in its rest pose with a neutral face.</param>
        public AvatarService(
            AvatarLoaders loaders,
            AvatarStore store,
            AvatarSettings settings,
            ConfigSaveScheduler<AvatarSettings> saves,
            Func<AvatarPlacement> placement,
            IFrameLoop frameLoop,
            IMonotonicClock clock,
            ISystemClock systemClock,
            IPerformanceMetrics metrics,
            ILog log,
            ITrackingSource tracking = null)
        {
            _loaders = loaders ?? throw new ArgumentNullException(nameof(loaders));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _settings = settings?.Clone() ?? new AvatarSettings();
            _saves = saves;
            _placement = placement ?? throw new ArgumentNullException(nameof(placement));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _tracking = tracking;
            FaceTuning tuning = Normalized(_settings.Face);
            _faceTuning = new ObservableValue<FaceTuning>(tuning);
            _mapping = ExpressionMapping.For(tuning);
            _fingerTuning = new ObservableValue<FingerTuning>(VirtualVessel.Avatar.FingerTuning.Normalized(_settings.Fingers));
            _importer = new AvatarImporter(store, loaders, systemClock, log);
            _outfitStore = new OutfitStore(store);
            _outfitImporter = new OutfitImporter(_outfitStore, systemClock, log);
            _applyTimer = metrics?.Timer("Avatar", "Apply");
            _loadTimer = metrics?.Timer("Avatar", "Load");
            _loadFrameTimer = metrics?.Timer("Avatar", "LoadLongestFrame");
        }

        public string Name => ServiceName;

        public IReadOnlyObservable<IReadOnlyList<AvatarEntry>> Avatars => _avatars;

        public IReadOnlyObservable<string> CurrentAvatarId => _current;

        public IReadOnlyObservable<AvatarState> State => _state;

        public IReadOnlyObservable<AvatarProblem> Problem => _problem;

        public IReadOnlyObservable<float?> Height => _height;

        public IReadOnlyList<string> Extensions => _loaders.Extensions;

        public IReadOnlyObservable<FaceTuning> FaceTuning => _faceTuning;

        public IReadOnlyObservable<FingerTuning> FingerTuning => _fingerTuning;

        public IReadOnlyObservable<AvatarAdjustments> Adjustments => _adjustments;

        public IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits => _outfits;

        public IReadOnlyObservable<bool> CanWearOutfits => _canWearOutfits;

        /// <summary>How long a change to an avatar's profile waits before it is written, so a slider drag is one write.</summary>
        public static readonly TimeSpan ProfileSaveDelay = TimeSpan.FromSeconds(1);

        public FaceTarget Face => _controller?.Face;

        public BodyTarget Body => _controller?.Body;

        /// <summary>The avatar on the stream, or null; for tests.</summary>
        internal IAvatarModel Model => _model;

        /// <summary>What drives the avatar on the stream, or null; for tests.</summary>
        internal AvatarController Controller => _controller;

        /// <summary>Creates the store of avatar-settings.json in <paramref name="directory"/>, the project's folder (project data detailed design 6).</summary>
        public static ConfigFileStore<AvatarSettings> CreateStore(string directory, ISystemClock clock)
        {
            return new ConfigFileStore<AvatarSettings>(directory, AvatarSettings.FileName, AvatarSettings.SchemaVersion, () => new AvatarSettings(), clock);
        }

        /// <summary>
        /// <paramref name="tuning"/> with every part within range and its wink choice, or the defaults
        /// for none (a file written before tuning existed). Pure.
        /// </summary>
        public static FaceTuning Normalized(FaceTuning tuning)
        {
            var normalized = new FaceTuning { Winks = tuning?.Winks ?? false };
            for (int i = 0; tuning != null && i < VirtualVessel.Avatar.FaceTuning.PartCount; i++)
            {
                normalized = normalized.With((FaceTuningPart)i, tuning.Get((FaceTuningPart)i));
            }

            return normalized;
        }

        /// <summary>A copy of <paramref name="entries"/> with <paramref name="added"/> at the end. Pure.</summary>
        public static IReadOnlyList<AvatarEntry> With(IReadOnlyList<AvatarEntry> entries, AvatarEntry added)
        {
            var next = new List<AvatarEntry>(entries) { added };
            return next;
        }

        /// <summary>A copy of <paramref name="entries"/> with the entry of the same id as <paramref name="replacement"/> replaced, in place. Pure.</summary>
        public static IReadOnlyList<AvatarEntry> Replaced(IReadOnlyList<AvatarEntry> entries, AvatarEntry replacement)
        {
            var next = new List<AvatarEntry>(entries.Count);
            foreach (AvatarEntry entry in entries)
            {
                next.Add(entry.Id == replacement.Id ? replacement : entry);
            }

            return next;
        }

        /// <summary>A copy of <paramref name="entries"/> without the avatar <paramref name="id"/>. Pure.</summary>
        public static IReadOnlyList<AvatarEntry> Without(IReadOnlyList<AvatarEntry> entries, string id)
        {
            var next = new List<AvatarEntry>(entries.Count);
            foreach (AvatarEntry entry in entries)
            {
                if (entry.Id != id)
                {
                    next.Add(entry);
                }
            }

            return next;
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            // Listing reads a few small files per avatar, so it stays on the main thread at startup.
            var warnings = new List<string>();
            try
            {
                _store.CleanImports();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning("Could not delete what an interrupted avatar registration left behind.", exception);
            }

            _avatars.Value = _store.List(warnings);
            foreach (string warning in warnings)
            {
                _log?.Warning(warning);
            }

            _tick = _frameLoop.Register(Tick);
            _log?.Information($"Avatars started with {_avatars.Value.Count} registered.");

            string chosen = _settings.CurrentAvatarId;
            if (chosen != null)
            {
                if (AvatarEntries.Find(_avatars.Value, chosen) == null)
                {
                    // Removed outside the application; nothing to load.
                    _log?.Warning($"The avatar in use, {chosen}, is no longer registered.");
                    SetCurrent(null);
                }
                else
                {
                    // Shown as the avatar in use while it loads. Loading spreads over frames; startup
                    // goes on while it runs.
                    _current.Value = chosen;
                    _ = SelectAsync(chosen, _lifetime.Token);
                }
            }

            return Task.CompletedTask;
        }

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _lifetime.Cancel();
            ConfigSaveScheduler<AvatarProfile> profileSaves = _profileSaves;
            Unload();
            if (_saves != null)
            {
                await _saves.FlushAsync().ConfigureAwait(false);
            }

            if (profileSaves != null)
            {
                await profileSaves.FlushAsync().ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            _tick?.Dispose();
            _tick = null;
            if (!_lifetime.IsCancellationRequested)
            {
                _lifetime.Cancel();
            }

            Unload();
        }

        public async Task<AvatarImportResult> ImportAsync(
            string path,
            Func<AvatarModelInfo, Task<bool>> confirm,
            CancellationToken cancellationToken,
            Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken))
            {
                AvatarImportResult result = await _importer.ImportAsync(path, _avatars.Value, confirm, linked.Token, choose);
                if (result.Imported)
                {
                    _avatars.Value = With(_avatars.Value, result.Entry);
                    if (_current.Value == null)
                    {
                        await SelectAsync(result.Entry.Id, linked.Token);
                    }
                }

                return result;
            }
        }

        public async Task SelectAsync(string avatarId, CancellationToken cancellationToken)
        {
            if (avatarId == null)
            {
                Deselect();
                return;
            }

            if (avatarId == _current.Value && _model != null)
            {
                return;
            }

            await LoadAsync(avatarId, cancellationToken);
        }

        // Loads the avatar and puts it on the stream, also when it is already there (to put outfits on or off).
        private async Task LoadAsync(string avatarId, CancellationToken cancellationToken)
        {
            AvatarEntry entry = AvatarEntries.Find(_avatars.Value, avatarId);
            if (entry == null)
            {
                throw new ArgumentException($"Avatar {avatarId} is not registered.", nameof(avatarId));
            }

            CancelLoad();
            int generation = ++_generation;
            var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken);
            _loading = load;
            _loadingId = avatarId;
            _state.Value = AvatarState.Loading;
            _longestLoadingFrame = TimeSpan.Zero;
            long started = _clock.GetTimestamp();
            IAvatarModel model = null;
            try
            {
                model = await LoadModelAsync(entry, load.Token);
                if (generation != _generation || _lifetime.IsCancellationRequested)
                {
                    return;
                }

                IAvatarModel old = SwapIn(model);
                model = null;
                OnStream(avatarId, entry, old, started);
            }
            catch (OperationCanceledException) when (load.IsCancellationRequested)
            {
                // A newer choice, removal, or shutdown took over; it sets the state.
            }
            catch (Exception exception)
            {
                ShowLoadFailure(avatarId, generation, exception);
            }
            finally
            {
                model?.Dispose();
                if (_loading == load)
                {
                    _loading = null;
                    _loadingId = null;
                }

                load.Dispose();
            }
        }

        private void Deselect()
        {
            CancelLoad();
            Unload();
            SetCurrent(null);
            _state.Value = AvatarState.None;
            _problem.Value = AvatarProblem.None;
        }

        // Reads the model and checks it has the bones Avatar needs; throws AvatarLoadException when it cannot be used.
        private async Task<IAvatarModel> LoadModelAsync(AvatarEntry entry, CancellationToken cancellationToken)
        {
            if (!entry.IsUsable)
            {
                throw new AvatarLoadException(AvatarProblem.LoadFailed, "Its avatar-profile.json or model could not be read.");
            }

            IAvatarLoader loader = _loaders.ForFormat(entry.Profile.Format)
                ?? throw new AvatarLoadException(AvatarProblem.LoadFailed, $"No loader reads the format {entry.Profile.Format}.");
            // The avatar the user chose from a file of several; without a choice, the loader's first.
            string variant = entry.Profile.Vrchat?.PrefabGuid;
            IReadOnlyList<OutfitRequest> outfits = AvatarOutfits.Requests(entry.Profile, id => _outfitStore.PackagePathOf(entry.Id, id), id => _outfitStore.Exists(entry.Id, id));
            IAvatarModel model = outfits.Count > 0 && loader is IAvatarOutfitLoader dressed
                ? await dressed.LoadAsync(_store.ModelPathOf(entry), variant, outfits, cancellationToken)
                : variant != null && loader is IAvatarVariantLoader variants
                ? await variants.LoadAsync(_store.ModelPathOf(entry), variant, cancellationToken)
                : await loader.LoadAsync(_store.ModelPathOf(entry), cancellationToken);
            try
            {
                IReadOnlyList<AvatarBone> missing = AvatarBones.MissingRequired(model.Rig.Has);
                if (missing.Count > 0)
                {
                    throw new AvatarLoadException(AvatarProblem.MissingBones, $"The model lacks the required bones {string.Join(", ", missing)}.");
                }

                return model;
            }
            catch
            {
                // Not handed back on any failure, so disposed here, as the caller's cleanup did before.
                model.Dispose();
                throw;
            }
        }

        // Puts the loaded model on the stream in place of the one there, which is returned for the caller to dispose
        // once it owns the new one.
        private IAvatarModel SwapIn(IAvatarModel model)
        {
            Place(model, _placement());
            // The controller first: if it throws, the model on the stream and its controller are still the old pair,
            // and the caller disposes only the new model.
            var controller = new AvatarController(model, _mapping) { FingerTuning = _fingerTuning.Value };
            IAvatarModel old = _model;
            _model = model;
            _controller = controller;
            _height.Value = AvatarBodyShape.HeightOf(model.BodyShape);
            return old;
        }

        // Disposes the model taken off the stream, and records how loading went.
        private void OnStream(string avatarId, AvatarEntry entry, IAvatarModel old, long started)
        {
            old?.Dispose();
            OpenProfile(avatarId, entry.Profile);
            SetCurrent(avatarId);
            _state.Value = AvatarState.Ready;
            _problem.Value = AvatarProblem.None;

            TimeSpan took = _clock.GetElapsed(started, _clock.GetTimestamp());
            _loadTimer?.Record(took);
            _loadFrameTimer?.Record(_longestLoadingFrame);
            _log?.Information($"Avatar {avatarId} is on the stream: {entry.Profile.Format} {entry.Profile.FormatVersion}{(entry.Profile.Converted ? " (converted)" : string.Empty)}, loaded in {took.TotalSeconds:F2} s, longest frame {_longestLoadingFrame.TotalMilliseconds:F0} ms.");
            LogMissingParts(avatarId, _model);
            LogOutfits(avatarId, _model);
            _log?.Information($"Avatar {avatarId} moves its face {(_controller.Expressions.Profile != null ? $"part by part ({_controller.Expressions.Profile.Name} shapes)" : "by whole-face expressions")}.");
        }

        // A failed swap keeps the avatar on the stream (avatar detailed design 12); with none, the choice shows an error.
        private void ShowLoadFailure(string avatarId, int generation, Exception exception)
        {
            AvatarProblem problem = AvatarImporter.ProblemOf(exception);
            _log?.Warning($"Avatar {avatarId} could not be loaded: {problem}.", exception);
            if (generation != _generation)
            {
                return;
            }

            _problem.Value = problem;
            if (_model == null)
            {
                SetCurrent(avatarId);
                _state.Value = AvatarState.Error;
            }
            else
            {
                _state.Value = AvatarState.Ready;
            }
        }

        public void SetSway(SwayTuning tuning)
        {
            if (_model == null || _profile == null)
            {
                return;
            }

            SwayTuning next = SwayTuning.Normalized(tuning);
            if (next.Equals(_profile.Sway))
            {
                return;
            }

            (_model as IAvatarSway)?.SetSway(next);
            AvatarProfile profile = _profile.Clone();
            profile.Sway = next;
            SaveProfile(profile);
        }

        public void SetExpressionClip(AvatarExpression expression, string clip)
        {
            if (!(_model?.Expressions is IAvatarExpressionChoices choices) || _profile == null)
            {
                return;
            }

            choices.SetClip(expression, clip);
            AvatarProfile profile = _profile.Clone();
            profile.Vrchat ??= new AvatarVrchatProfile();
            profile.Vrchat.Expressions[AvatarVrchatProfile.KeyOf(expression)] = choices.ClipOf(expression) ?? string.Empty;
            SaveProfile(profile);
        }

        public void SetMaterialLook(string key, MaterialLookOverride change)
        {
            if (!(_model is IAvatarAppearance appearance) || _profile == null || key == null)
            {
                return;
            }

            MaterialLookOverride next = MaterialLookOverride.Normalized(change);
            appearance.SetMaterial(key, next);
            AvatarProfile profile = _profile.Clone();
            if (next == null)
            {
                profile.Appearance.Remove(key);
            }
            else
            {
                profile.Appearance[key] = next;
            }

            SaveProfile(profile);
        }

        public void SetMeshShown(string path, bool shown)
        {
            if (!(_model is IAvatarAppearance appearance) || _profile == null || path == null)
            {
                return;
            }

            appearance.SetMeshShown(path, shown);
            AvatarProfile profile = _profile.Clone();
            profile.Vrchat ??= new AvatarVrchatProfile();
            profile.Vrchat.Meshes[path] = shown;
            SaveProfile(profile);
        }

        /// <summary>
        /// The clip each expression shows by the profile: the chosen clip, an empty name for none, and
        /// expressions left out of the profile keep their guess (null in the result). Pure.
        /// </summary>
        public static IReadOnlyDictionary<AvatarExpression, string> ChosenClips(AvatarProfile profile)
        {
            var chosen = new Dictionary<AvatarExpression, string>();
            foreach (KeyValuePair<string, string> pair in profile?.Vrchat?.Expressions ?? new Dictionary<string, string>())
            {
                foreach (AvatarExpression expression in (AvatarExpression[])Enum.GetValues(typeof(AvatarExpression)))
                {
                    if (AvatarVrchatProfile.KeyOf(expression) == pair.Key)
                    {
                        chosen[expression] = pair.Value ?? string.Empty;
                    }
                }
            }

            return chosen;
        }

        // Starts keeping the profile of the avatar now on the stream, and gives the model what it says.
        private void OpenProfile(string avatarId, AvatarProfile profile)
        {
            CloseProfile();
            _profile = profile?.Clone() ?? new AvatarProfile { AvatarId = avatarId };
            _profileSaves = new ConfigSaveScheduler<AvatarProfile>(
                _store.ProfileStoreOf(avatarId),
                _clock,
                ProfileSaveDelay,
                failure => _log?.Warning($"Failed to save the profile of avatar {avatarId}.", failure));
            (_model as IAvatarSway)?.SetSway(_profile.Sway);
            if (_model?.Expressions is IAvatarExpressionChoices choices)
            {
                foreach (KeyValuePair<AvatarExpression, string> choice in ChosenClips(_profile))
                {
                    choices.SetClip(choice.Key, choice.Value.Length > 0 ? choice.Value : null);
                }
            }

            if (_model is IAvatarAppearance appearance)
            {
                foreach (KeyValuePair<string, MaterialLookOverride> change in _profile.Appearance)
                {
                    appearance.SetMaterial(change.Key, change.Value);
                }

                foreach (KeyValuePair<string, bool> mesh in _profile.Vrchat?.Meshes ?? new Dictionary<string, bool>())
                {
                    appearance.SetMeshShown(mesh.Key, mesh.Value);
                }
            }

            _adjustments.Value = AvatarAdjustments.Of(_model, _profile.Sway);
            ShowOutfits();
        }

        // Writes what is waiting for the avatar leaving the stream, and stops keeping its profile.
        private void CloseProfile()
        {
            ConfigSaveScheduler<AvatarProfile> saves = _profileSaves;
            _profileSaves = null;
            _profile = null;
            _adjustments.Value = null;
            _outfits.Value = Array.Empty<AvatarOutfitView>();
            _canWearOutfits.Value = false;
            if (saves != null && saves.Pending)
            {
                _ = saves.FlushAsync();
            }
        }

        private void SaveProfile(AvatarProfile profile)
        {
            _profile = profile;
            _profileSaves?.Changed(profile.Clone());
            AvatarEntry entry = AvatarEntries.Find(_avatars.Value, profile.AvatarId);
            if (entry != null)
            {
                _avatars.Value = Replaced(_avatars.Value, new AvatarEntry(entry.Id, profile.Clone(), entry.ThumbnailPath));
            }

            _adjustments.Value = AvatarAdjustments.Of(_model, profile.Sway);
            ShowOutfits();
        }

        public void SetFaceTuning(FaceTuning tuning)
        {
            FaceTuning next = Normalized(tuning);
            if (next.Equals(_faceTuning.Value))
            {
                return;
            }

            _faceTuning.Value = next;
            _mapping = ExpressionMapping.For(next);
            if (_controller != null)
            {
                _controller.Mapping = _mapping;
            }

            _settings = _settings.Clone();
            _settings.Face = next.Clone();
            _saves?.Changed(_settings.Clone());
        }

        public async Task<OutfitImportResult> AddOutfitAsync(
            string avatarId,
            string path,
            Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
            Func<OutfitInfo, Task<bool>> confirm,
            CancellationToken cancellationToken)
        {
            // Outfits are fitted to the bones of the avatar as it is on the stream.
            if (!OnStream(avatarId) || !(_loaders.ForFormat(_profile.Format) is IAvatarOutfitLoader loader))
            {
                return OutfitImportResult.Failed(OutfitProblem.NoAvatar);
            }

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken))
            {
                (OutfitImportResult result, AvatarOutfit outfit) = await _outfitImporter.AddAsync(
                    _profile, loader, OutfitTarget.Of(_model), path, choose, confirm, linked.Token);
                if (!result.Added)
                {
                    return result;
                }

                if (!OnStream(avatarId))
                {
                    // The avatar left the stream while the user decided; its profile is no longer kept here.
                    _outfitImporter.TryDelete(avatarId, outfit.OutfitId);
                    return OutfitImportResult.Failed(OutfitProblem.NoAvatar);
                }

                SaveProfile(AvatarOutfits.With(_profile, outfit));
                await LoadAsync(avatarId, linked.Token);
                return result;
            }
        }

        public async Task<CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken)
        {
            CrudResult found = FindOutfit(avatarId, outfitId);
            if (!found.Ok)
            {
                return found;
            }

            SaveProfile(AvatarOutfits.Without(_profile, outfitId));
            await LoadAsync(avatarId, cancellationToken);
            // After reloading, so no load reads the package while it is deleted.
            return await Task.Run(() => CrudResult.Run(() => _outfitStore.Delete(avatarId, outfitId), $"Deleting outfit {outfitId}"));
        }

        public Task<CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken)
        {
            return ChangeOutfitAsync(avatarId, outfitId, profile => AvatarOutfits.Worn(profile, outfitId, worn), cancellationToken);
        }

        public Task<CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken)
        {
            return ChangeOutfitAsync(avatarId, outfitId, profile => AvatarOutfits.WithShape(profile, outfitId, shape, on), cancellationToken);
        }

        // Saves the change and reloads the avatar wearing what it says; an outfit that then fails shows on its row.
        private async Task<CrudResult> ChangeOutfitAsync(string avatarId, string outfitId, Func<AvatarProfile, AvatarProfile> change, CancellationToken cancellationToken)
        {
            CrudResult found = FindOutfit(avatarId, outfitId);
            if (!found.Ok)
            {
                return found;
            }

            SaveProfile(change(_profile));
            await LoadAsync(avatarId, cancellationToken);
            return CrudResult.Success;
        }

        private CrudResult FindOutfit(string avatarId, string outfitId)
        {
            if (!OnStream(avatarId))
            {
                return CrudResult.Fail(CrudError.Busy, $"Avatar {avatarId} is not on the stream.");
            }

            return AvatarOutfits.Find(_profile, outfitId) == null
                ? CrudResult.Fail(CrudError.NotFound, $"Avatar {avatarId} has no outfit {outfitId}.")
                : CrudResult.Success;
        }

        private bool OnStream(string avatarId)
        {
            return avatarId != null && avatarId == _current.Value && _model != null && _profile != null && _loading == null;
        }

        private void ShowOutfits()
        {
            string avatarId = _profile?.AvatarId;
            _canWearOutfits.Value = _model != null && _profile != null && _loaders.ForFormat(_profile.Format) is IAvatarOutfitLoader;
            _outfits.Value = avatarId == null
                ? Array.Empty<AvatarOutfitView>()
                : AvatarOutfits.Views(_profile, (_model as IAvatarOutfits)?.Outfits, id => _outfitStore.Exists(avatarId, id));
        }

        private void LogOutfits(string avatarId, IAvatarModel model)
        {
            foreach (OutfitLoadState state in (model as IAvatarOutfits)?.Outfits ?? Array.Empty<OutfitLoadState>())
            {
                if (state.Loaded)
                {
                    _log?.Information($"Avatar {avatarId} wears outfit {state.OutfitId}: {state.MatchedBones} bones matched, {state.UnmatchedBones} its own, {state.Shapes.Count} body shapes.");
                }
                else
                {
                    _log?.Warning($"Avatar {avatarId} shows without outfit {state.OutfitId}, which could not be put on: {state.Detail}");
                }
            }
        }

        public void SetFingerTuning(FingerTuning tuning)
        {
            FingerTuning next = VirtualVessel.Avatar.FingerTuning.Normalized(tuning);
            if (next.Equals(_fingerTuning.Value))
            {
                return;
            }

            _fingerTuning.Value = next;
            if (_controller != null)
            {
                _controller.FingerTuning = next;
            }

            _settings = _settings.Clone();
            _settings.Fingers = next;
            _saves?.Changed(_settings.Clone());
        }

        public async Task RemoveAsync(string avatarId, CancellationToken cancellationToken)
        {
            if (AvatarEntries.Find(_avatars.Value, avatarId) == null)
            {
                return;
            }

            if (avatarId == _loadingId)
            {
                CancelLoad();
            }

            if (avatarId == _current.Value)
            {
                // Its folder is about to go; a waiting save must not write it back.
                _profileSaves = null;
                Unload();
                SetCurrent(null);
                _state.Value = AvatarState.None;
                _problem.Value = AvatarProblem.None;
            }

            try
            {
                await Task.Run(() => _store.Delete(avatarId), cancellationToken);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning($"Could not delete avatar {avatarId}.", exception);
                _problem.Value = AvatarProblem.StorageFailed;
                return;
            }

            _avatars.Value = Without(_avatars.Value, avatarId);
            _log?.Information($"Removed avatar {avatarId}.");
        }

        private static void Place(IAvatarModel model, AvatarPlacement placement)
        {
            Transform root = model.Root;
            foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
            {
                part.gameObject.layer = placement.Layer;
            }

            root.SetPositionAndRotation(placement.Spawn.position, placement.Spawn.rotation);
            AvatarRestPose.Apply(model.Rig);
            model.Apply();
            model.SetVisible(true);
        }

        private void LogMissingParts(string avatarId, IAvatarModel model)
        {
            var missing = new List<string>();
            foreach (AvatarExpression expression in (AvatarExpression[])Enum.GetValues(typeof(AvatarExpression)))
            {
                if (!model.Expressions.Has(expression))
                {
                    missing.Add(expression.ToString());
                }
            }

            for (int i = 0; i < AvatarBones.Count; i++)
            {
                if (!model.Rig.Has((AvatarBone)i) && (AvatarBone)i >= AvatarBone.LeftThumbProximal && (AvatarBone)i <= AvatarBone.RightLittleDistal)
                {
                    missing.Add(((AvatarBone)i).ToString());
                }
            }

            if (missing.Count > 0)
            {
                _log?.Warning($"Avatar {avatarId} lacks {string.Join(", ", missing)}; those parts do not move.");
            }
        }

        private void Tick()
        {
            long now = _clock.GetTimestamp();
            if (_loading != null && _lastFrame != 0)
            {
                TimeSpan frame = _clock.GetElapsed(_lastFrame, now);
                if (frame > _longestLoadingFrame)
                {
                    _longestLoadingFrame = frame;
                }
            }

            _lastFrame = now;
            if (_model != null)
            {
                // Tracking registers with the frame loop before Avatar, so its frame is this frame's.
                long begin = _applyTimer?.Begin() ?? 0;
                TrackingOptions options = _tracking?.Options.Value ?? TrackingOptions.Default;
                _controller.Update(_tracking?.Current, options.Mirror, now / (double)_clock.Frequency, options.BodyDepth == BodyDepth.Flat);
                _model.Apply();
                _applyTimer?.End(begin);
            }

            _saves?.Tick();
            _profileSaves?.Tick();
        }

        private void CancelLoad()
        {
            _loading?.Cancel();
            _loading = null;
            _loadingId = null;
        }

        private void Unload()
        {
            CloseProfile();
            IAvatarModel model = _model;
            _model = null;
            _controller = null;
            _height.Value = null;
            model?.Dispose();
        }

        private void SetCurrent(string avatarId)
        {
            if (!_current.Set(avatarId) && _settings.CurrentAvatarId == avatarId)
            {
                return;
            }

            _settings = _settings.Clone();
            _settings.CurrentAvatarId = avatarId;
            _saves?.Changed(_settings.Clone());
        }
    }
}
