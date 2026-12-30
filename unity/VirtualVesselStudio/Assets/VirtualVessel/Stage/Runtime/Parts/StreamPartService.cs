using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>What the application gives Stage so that it can show parts; without it Stage has none.</summary>
    public sealed class StreamPartInputs
    {
        /// <param name="savedPartsFolder">The Data Root's folder for the registered parts.</param>
        public StreamPartInputs(ISystemClock clock, Func<StreamLiveState> live, string savedPartsFolder)
        {
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Live = live ?? throw new ArgumentNullException(nameof(live));
            SavedPartsFolder = savedPartsFolder ?? throw new ArgumentNullException(nameof(savedPartsFolder));
        }

        /// <summary>The time the clocks show, in the PC's time zone.</summary>
        public ISystemClock Clock { get; }

        /// <summary>Read every frame on the main thread.</summary>
        public Func<StreamLiveState> Live { get; }

        public string SavedPartsFolder { get; }
    }

    /// <summary>The placements the parts share with the stage's other videos (stage-settings.json).</summary>
    internal interface IPartPlacements
    {
        /// <summary>The saved placement of an id; null without a usable one.</summary>
        FrameLayout? Saved(string id);

        /// <summary>The frontmost order among the videos that are not parts and the avatar.</summary>
        int FrontOrder { get; }

        void Save(IFrameSource screen);

        /// <summary>The id of the scene shown.</summary>
        string Scene { get; }
    }

    /// <summary>
    /// The parts laid over the stream (stream parts detailed design 2): their list, saving, and when each is drawn.
    /// Owned by <see cref="StageService"/>. Main thread only.
    /// </summary>
    internal sealed class StreamPartService : IStreamParts, IDisposable
    {
        public const string ShaderPath = "StreamPart";

        /// <summary>The most pixels on the long side of a part's texture.</summary>
        public const int LongestDrawing = 2048;

        private static readonly TimeSpan s_saveDelay = TimeSpan.FromSeconds(0.5);

        private readonly StreamPartInputs _inputs;
        private readonly IStreamOutput _output;
        private readonly IPartPlacements _placements;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly Mesh _mesh;
        private readonly Shader _shader;
        private readonly Shader _pictureShader;
        private readonly string _pictureFolder;
        private readonly PartAssets _assets;
        private readonly PartDesignLibrary _designs;
        private readonly SavedPartLibrary _saved;
        private readonly ConfigSaveScheduler<StreamPartsSettings> _saves;
        private readonly ObservableValue<IReadOnlyList<StreamPart>> _parts;
        private readonly ObservableValue<IReadOnlyList<IFrameSource>> _screens;
        private readonly List<StreamPartScreen> _shown = new List<StreamPartScreen>();
        private StreamPartsSettings _settings;
        private (long Second, long Elapsed, bool Live) _drawnFor = (-1, -1, false);
        private long _lastTick;
        private bool _disposed;

        public StreamPartService(StreamPartInputs inputs, IStreamOutput output, IPartPlacements placements, string projectDirectory, IMonotonicClock clock, Mesh mesh, ILog log)
        {
            _inputs = inputs;
            _output = output;
            _placements = placements;
            _clock = clock;
            _lastTick = clock.GetTimestamp();
            _mesh = mesh;
            _log = log;
            _shader = Load<Shader>(ShaderPath);
            _pictureShader = Load<Shader>(PictureLook.ShaderPath);
            _pictureFolder = Path.Combine(projectDirectory, StreamPartRules.PictureFolder);
            _assets = Load<PartAssets>(PartAssets.ResourcePath);
            _designs = PartDesignLibrary.LoadBuiltIn(log);
            _saved = new SavedPartLibrary(inputs.SavedPartsFolder, inputs.Clock, clock, log);
            ConfigFileStore<StreamPartsSettings> store = CreateStore(projectDirectory, inputs.Clock);
            _saves = new ConfigSaveScheduler<StreamPartsSettings>(store, clock, s_saveDelay, failure => _log?.Warning($"Failed to save the stream parts to {store.FilePath}.", failure));
            ConfigLoadResult<StreamPartsSettings> loaded = store.Load();
            if (loaded.Status == ConfigLoadStatus.Recovered)
            {
                _log?.Warning("The stream parts could not be read and start empty: " + string.Join(" ", loaded.Warnings));
            }

            // The two files are saved apart, so the last switch may have reached only the stage's.
            StreamPartsSettings saved = loaded.Value ?? new StreamPartsSettings();
            _settings = StreamPartRules.InScene(saved, placements.Scene);
            if (_settings.Scene != saved.Scene)
            {
                _saves.Changed(_settings.Clone());
            }

            foreach (StreamPart part in StreamPartRules.ToParts(_settings))
            {
                ShowSaved(Registered(part));
            }

            // Not after a file that could not be read: its pictures belong to parts the user may still get back.
            PruneTask = loaded.Status == ConfigLoadStatus.Recovered
                ? Task.CompletedTask
                : PictureFiles.PruneAsync(_pictureFolder, names => StreamPartRules.OrphanPictures(_settings, names), log);

            _parts = new ObservableValue<IReadOnlyList<StreamPart>>(ListParts());
            _screens = new ObservableValue<IReadOnlyList<IFrameSource>>(_shown.ToArray());
            _log?.Information($"{_shown.Count} stream parts; {loaded.Status} from {store.FilePath}.");
        }

        public IReadOnlyObservable<IReadOnlyList<StreamPart>> Parts => _parts;

        public IReadOnlyObservable<IReadOnlyList<IFrameSource>> Screens => _screens;

        public IReadOnlyList<PartDesignInfo> Designs => _designs.Infos;

        public IReadOnlyObservable<IReadOnlyList<SavedPart>> Saved => _saved.Items;

        /// <summary>Deleting the pictures no part has; for tests.</summary>
        internal Task PruneTask { get; }

        internal IReadOnlyList<StreamPartScreen> Shown => _shown;

        private double StreamAspect => (double)_output.Size.Width / _output.Size.Height;

        public static ConfigFileStore<StreamPartsSettings> CreateStore(string directory, ISystemClock clock)
        {
            return new ConfigFileStore<StreamPartsSettings>(directory, StreamPartsSettings.FileName, StreamPartsSettings.SchemaVersion, () => new StreamPartsSettings(), clock);
        }

        public CrudResult<StreamPart> Add(StreamPart part)
        {
            if (part == null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            if (IsFull(out CrudResult<StreamPart> full))
            {
                return full;
            }

            PartDesign design = _designs.For(part);
            if (design == null)
            {
                return CrudResult<StreamPart>.Fail(CrudError.NotFound, $"There is no design for {part.Kind}.");
            }

            SavedPart saved = _saved.Add(NamedApart(part.WithDesign(design.Id)));
            return CrudResult<StreamPart>.Success(AddDesigned(saved, design));
        }

        public Task<CrudResult<StreamPart>> AddPictureAsync(string path)
        {
            return AddPictureAsync(path, null);
        }

        public Task<CrudResult<StreamPart>> AddSavedAsync(string savedId)
        {
            SavedPart saved = _saved.Find(savedId);
            if (saved == null)
            {
                return Task.FromResult(CrudResult<StreamPart>.Fail(CrudError.NotFound, $"There is no registered part {savedId}."));
            }

            if (_shown.Exists(screen => screen.Part.SavedId == savedId))
            {
                return Task.FromResult(CrudResult<StreamPart>.Fail(CrudError.Invalid, $"The registered part {savedId} is on the stream already."));
            }

            if (saved.Part.Kind == StreamPartKind.Picture)
            {
                return AddPictureAsync(_saved.PictureOf(saved), saved);
            }

            return Task.FromResult(IsFull(out CrudResult<StreamPart> full) ? full : CrudResult<StreamPart>.Success(AddDesigned(saved, _designs.For(saved.Part))));
        }

        public async Task<CrudResult> DeleteSavedAsync(string savedId)
        {
            CrudResult deleted = await _saved.DeleteAsync(savedId);
            if (deleted.Ok && !_disposed)
            {
                foreach (string id in _shown.Where(screen => screen.Part.SavedId == savedId).Select(screen => screen.Id).ToArray())
                {
                    Remove(id);
                }

                SaveWithoutPictures(StreamPartRules.WithoutSaved(_settings, savedId));
            }

            return deleted;
        }

        /// <param name="saved">The registration the picture is of; null to register it.</param>
        private async Task<CrudResult<StreamPart>> AddPictureAsync(string path, SavedPart saved)
        {
            if (IsFull(out CrudResult<StreamPart> full))
            {
                return full;
            }

            if (!BackdropRules.Accepts(BackdropKind.Image, path))
            {
                return CrudResult<StreamPart>.Fail(CrudError.Invalid, "Not a picture file.");
            }

            CrudResult<long> length = PictureFiles.LengthOf(path);
            if (!length.Ok)
            {
                return CrudResult<StreamPart>.From(length.WithoutValue);
            }

            if (length.Value > BackdropRules.MaxImageBytes)
            {
                return CrudResult<StreamPart>.Fail(CrudError.Invalid, $"The file is {length.Value} bytes, more than {BackdropRules.MaxImageBytes}.");
            }

            string name = StreamPartRules.PictureCopyName(path, Guid.NewGuid());
            string copy = Path.Combine(_pictureFolder, name);
            CrudResult copied = await PictureFiles.CopyAsync(path, copy);
            Texture2D picture = copied.Ok ? await PictureFiles.ReadAsync(copy, name) : null;

            // The registration needs its own copy before the part shows: taking the part off deletes the project's.
            SavedPart made = null;
            if (saved == null && picture != null && !_disposed)
            {
                made = _saved.Add(NamedApart(new StreamPart(null, StreamPartKind.Picture, name: Path.GetFileNameWithoutExtension(path)).WithPicture(name)));
                copied = await _saved.CopyPictureAsync(made, copy);
            }

            // Looked at again: this may have shut down, or filled up, while the file was copied.
            CrudResult<StreamPart> failed = !copied.Ok ? CrudResult<StreamPart>.From(copied)
                : _disposed ? CrudResult<StreamPart>.Fail(CrudError.Busy, "The stage shut down while the file was copied.")
                : picture == null ? CrudResult<StreamPart>.Fail(CrudError.Invalid, "The file is not a picture Unity can read.")
                : IsFull(out full) ? full
                : default;
            if (!failed.Ok)
            {
                StageObjects.Destroy(picture);
                PictureFiles.Delete(copy, _log);
                if (made != null)
                {
                    await _saved.DeleteAsync(made.Id);
                }

                return failed;
            }

            var look = new PictureLook();
            look.Show(picture, _pictureShader);
            _log?.Information($"A picture part was added: {length.Value / 1024} KB copied to the project.");
            return CrudResult<StreamPart>.Success(AddShown(saved ?? made, name, look, look.Size.Value));
        }

        public CrudResult Update(StreamPart part)
        {
            StreamPartScreen screen = _shown.Find(shown => shown.Id == part?.Id);
            if (screen == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no part {part?.Id}.");
            }

            if (screen.Part.Kind != part.Kind)
            {
                return CrudResult.Fail(CrudError.Invalid, "A part's kind cannot change.");
            }

            StreamPart look = StreamPartRules.Normalized(part);
            bool changed = false;
            bool nameKind = false;
            StreamPartsSettings settings = _settings;
            foreach (StreamPartScreen shown in _shown.Where(shown => shown == screen || (screen.Part.SavedId != null && shown.Part.SavedId == screen.Part.SavedId)))
            {
                StreamPart next = SavedPartRules.Linked(look, shown.Part);
                if (!next.Equals(shown.Part))
                {
                    changed = true;
                    nameKind |= next.Name.Length == 0 != (shown.Part.Name.Length == 0);
                    Change(shown, next);
                    settings = StreamPartRules.With(settings, next);
                }
            }

            if (changed)
            {
                _saved.Update(screen.Part.SavedId, look.WithSaved(null));
                Save(settings);
                Changed(nameKind);
            }

            return CrudResult.Success;
        }

        private void Change(StreamPartScreen screen, StreamPart next)
        {
            bool looks = next.DesignId != screen.Part.DesignId || !next.Colors.Equals(screen.Part.Colors);
            screen.Update(next);
            if (looks && screen.Look is DesignLook look)
            {
                (double Width, double Height) size = look.Design.Size;
                look.Design = PartRecoloring.Apply(_designs.For(next), next.Colors);
                if (look.Design.Size != size)
                {
                    screen.CommitLayoutAsync(StreamPartRules.Reshaped(screen.Layout.Value, next.Kind, size, look.Design.Size, StreamAspect), default);
                }
            }
        }

        public CrudResult Remove(string id)
        {
            StreamPartScreen screen = _shown.Find(shown => shown.Id == id);
            if (screen == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no part {id}.");
            }

            // Its placement stays in the stage's file: that store writes back what it finds missing.
            _shown.Remove(screen);
            StreamPartsSettings before = _settings;
            Save(StreamPartRules.Without(_settings, id));
            Changed(screens: true);
            screen.Dispose();
            DeleteUnusedPictures(before);
            return CrudResult.Success;
        }

        /// <summary>Shows the parts of another scene, after its placements are the stage's.</summary>
        public void ShowScene(string scene)
        {
            Save(StreamPartRules.InScene(_settings, scene));
            Dictionary<string, StreamPartScreen> before = _shown.ToDictionary(screen => screen.Id);
            _shown.Clear();
            foreach (StreamPart part in StreamPartRules.ToParts(_settings))
            {
                // One in both scenes only moves: drawing it again would leave it out for a moment.
                if (before.Remove(part.Id, out StreamPartScreen screen))
                {
                    screen.Show(_placements.Saved(part.Id) ?? screen.Layout.Value);
                    _shown.Add(screen);
                }
                else
                {
                    ShowSaved(Registered(part));
                }
            }

            Changed(screens: true);
            foreach (StreamPartScreen gone in before.Values)
            {
                gone.Dispose();
            }
        }

        /// <summary>Lets go of the parts of a deleted scene; their registrations stay.</summary>
        public void ForgetScene(string scene)
        {
            SaveWithoutPictures(StreamPartRules.WithoutScene(_settings, scene));
        }

        /// <summary>Once a frame: draws the parts whose look changed, and moves the flowing texts.</summary>
        public void Tick()
        {
            _saves.Tick();
            _saved.Tick();
            long tick = _clock.GetTimestamp();
            double seconds = _clock.GetElapsed(_lastTick, tick).TotalSeconds;
            _lastTick = tick;
            if (_shown.Count == 0)
            {
                return;
            }

            DateTimeOffset now = _inputs.Clock.UtcNow;
            StreamLiveState live = _inputs.Live();
            var showing = (now.Ticks / TimeSpan.TicksPerSecond, (long)live.Elapsed.TotalSeconds, live.Live);
            bool changed = showing != _drawnFor;
            _drawnFor = showing;
            DateTime local = changed ? now.LocalDateTime : default;
            foreach (StreamPartScreen screen in _shown)
            {
                screen.Tick(seconds);
                if (changed && !screen.Refresh(local, live))
                {
                    _log?.Warning($"The texture of the stream part {screen.Id} could not be made; it keeps its earlier look.");
                }
            }
        }

        public Task FlushAsync()
        {
            return Task.WhenAll(_saves.FlushAsync(), _saved.FlushAsync());
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (StreamPartScreen screen in _shown)
            {
                screen.Dispose();
            }

            _shown.Clear();
        }

        private static T Load<T>(string path)
            where T : UnityEngine.Object
        {
            T asset = Resources.Load<T>(path);
            return asset != null ? asset : throw new InvalidOperationException($"'{path}' is missing from Resources.");
        }

        private bool IsFull(out CrudResult<StreamPart> failure)
        {
            bool full = _shown.Count >= StreamPartRules.MaxParts;
            failure = full ? CrudResult<StreamPart>.Fail(CrudError.Invalid, $"There are {StreamPartRules.MaxParts} parts already.") : default;
            return full;
        }

        private StreamPart NamedApart(StreamPart part)
        {
            StreamPart named = StreamPartRules.Normalized(part);
            return named.Name.Length == 0 ? named : named.WithName(SavedPartRules.UniqueName(named.Name, _saved.Items.Value.Select(item => item.Name)));
        }

        // Every part on the stream is a registered one: a part of an earlier version, or whose registration is gone, is
        // registered from what the project's file keeps of it.
        private StreamPart Registered(StreamPart part)
        {
            if (part.Kind == StreamPartKind.Picture && part.Picture == null)
            {
                return part;
            }

            SavedPart saved = _saved.Find(part.SavedId);
            if (saved == null || saved.Part.Kind != part.Kind)
            {
                saved = _saved.Add(part.WithSaved(null), part.SavedId);
                if (part.Picture != null)
                {
                    _ = _saved.CopyPictureAsync(saved, Path.Combine(_pictureFolder, part.Picture));
                }
            }

            StreamPart registered = SavedPartRules.Linked(saved.Part, part.WithSaved(saved.Id));
            if (!registered.Equals(part))
            {
                Save(StreamPartRules.With(_settings, registered));
            }

            return registered;
        }

        private StreamPart AddDesigned(SavedPart saved, PartDesign design)
        {
            return AddShown(saved, null, new DesignLook(PartRecoloring.Apply(design, saved.Part.Colors), new PartRenderer(saved.Part.Kind.ToString(), _assets), (_output.Size.Width, _output.Size.Height)), design.Size);
        }

        // Puts a registered part in front of everything: where it was last, or at its kind's place.
        private StreamPart AddShown(SavedPart saved, string picture, IPartLook look, (double Width, double Height) size)
        {
            StreamPart added = StreamPartRules.Normalized(saved.Part.WithId(StreamPartRules.NewId(Guid.NewGuid())).WithSaved(saved.Id).WithPicture(picture));
            int order = _shown.Select(screen => screen.Layout.Value.Order).Append(_placements.FrontOrder).Max() + 1;
            int sameKind = _shown.Count(screen => screen.Part.Kind == added.Kind);
            FrameLayout layout = saved.Layout.HasValue
                ? SavedPartRules.PlacedAgain(saved.Layout.Value, _shown.Select(screen => screen.Layout.Value.Placement).ToArray(), order)
                : StreamPartRules.DefaultLayout(added.Kind, size, StreamAspect, sameKind, order);
            StreamPartScreen shown = Show(added, look, layout);
            if (!saved.Layout.HasValue)
            {
                _saved.SetLayout(saved.Id, shown.Layout.Value);
            }

            _placements.Save(shown);
            Save(StreamPartRules.With(_settings, added));
            Changed(screens: true);
            return added;
        }

        private void ShowSaved(StreamPart part)
        {
            IPartLook look;
            if (part.Kind == StreamPartKind.Picture)
            {
                var picture = new PictureLook();
                look = picture;
                _ = LoadPictureAsync(part, picture);
            }
            else
            {
                look = new DesignLook(PartRecoloring.Apply(_designs.For(part), part.Colors), new PartRenderer(part.Id, _assets), (_output.Size.Width, _output.Size.Height));
            }

            Show(part, look, _placements.Saved(part.Id) ?? StreamPartRules.DefaultLayout(part.Kind, look.Size ?? (PartDesign.StreamWidth / 4, PartDesign.StreamWidth / 4), StreamAspect, 0, _placements.FrontOrder + 1));
            if (_saved.Find(part.SavedId) is { Layout: null })
            {
                _saved.SetLayout(part.SavedId, _shown[_shown.Count - 1].Layout.Value);
            }
        }

        // The stage does not wait for it: the picture comes to its place when it is read.
        private async Task LoadPictureAsync(StreamPart part, PictureLook look)
        {
            Texture2D picture = part.Picture == null ? null : await PictureFiles.ReadAsync(Path.Combine(_pictureFolder, part.Picture), part.Picture);
            if (look.Disposed)
            {
                StageObjects.Destroy(picture);
            }
            else if (picture == null)
            {
                _log?.Warning($"The picture of the stream part {part.Id} could not be read; nothing shows in its place.");
            }
            else
            {
                look.Show(picture, _pictureShader);
            }
        }

        private StreamPartScreen Show(StreamPart part, IPartLook look, FrameLayout layout)
        {
            var quad = new StreamQuad(part.Id, _output.Screens, _mesh, _shader);
            var screen = new StreamPartScreen(part, look, layout, quad, StreamAspect, OnCommitted);
            _shown.Add(screen);
            return screen;
        }

        private void OnCommitted(IFrameSource screen)
        {
            _placements.Save(screen);
            _saved.SetLayout(((StreamPartScreen)screen).Part.SavedId, screen.Layout.Value);
            RedrawSoon();
        }

        private void Save(StreamPartsSettings next)
        {
            _settings = next;
            _saves.Changed(next.Clone());
        }

        private void SaveWithoutPictures(StreamPartsSettings next)
        {
            StreamPartsSettings before = _settings;
            Save(next);
            DeleteUnusedPictures(before);
        }

        // The same part in two scenes shows the same copy, which stays until neither has it.
        private void DeleteUnusedPictures(StreamPartsSettings before)
        {
            foreach (string name in StreamPartRules.OrphanPictures(_settings, StreamPartRules.PicturesOf(before)))
            {
                PictureFiles.Delete(Path.Combine(_pictureFolder, name), _log);
            }
        }

        private void Changed(bool screens)
        {
            RedrawSoon();
            _parts.Value = ListParts();
            if (screens)
            {
                _screens.Value = _shown.ToArray();
            }
        }

        // The next tick looks at every part instead of waiting for the next second.
        private void RedrawSoon()
        {
            _drawnFor = (-1, -1, false);
        }

        private IReadOnlyList<StreamPart> ListParts()
        {
            return _shown.Select(screen => screen.Part).ToArray();
        }
    }
}
