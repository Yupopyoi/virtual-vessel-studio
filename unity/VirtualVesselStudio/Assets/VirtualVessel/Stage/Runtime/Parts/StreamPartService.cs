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
        /// <param name="savedPartsFolder">The Data Root's folder for registered parts; null leaves them out.</param>
        public StreamPartInputs(ISystemClock clock, Func<StreamLiveState> live, string savedPartsFolder = null)
        {
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Live = live ?? throw new ArgumentNullException(nameof(live));
            SavedPartsFolder = savedPartsFolder;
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
            _saved = inputs.SavedPartsFolder == null ? null : new SavedPartLibrary(inputs.SavedPartsFolder, inputs.Clock, log);
            ConfigFileStore<StreamPartsSettings> store = CreateStore(projectDirectory, inputs.Clock);
            _saves = new ConfigSaveScheduler<StreamPartsSettings>(store, clock, s_saveDelay, failure => _log?.Warning($"Failed to save the stream parts to {store.FilePath}.", failure));
            ConfigLoadResult<StreamPartsSettings> loaded = store.Load();
            if (loaded.Status == ConfigLoadStatus.Recovered)
            {
                _log?.Warning("The stream parts could not be read and start empty: " + string.Join(" ", loaded.Warnings));
            }

            _settings = loaded.Value?.Clone() ?? new StreamPartsSettings();
            foreach (StreamPart part in StreamPartRules.ToParts(_settings))
            {
                ShowSaved(part);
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

        public ISavedParts Saved => _saved;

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
            return Add(part, null);
        }

        private CrudResult<StreamPart> Add(StreamPart part, FrameLayout? saved)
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

            StreamPart added = part.WithDesign(design.Id);
            return CrudResult<StreamPart>.Success(AddShown(added, new DesignLook(PartRecoloring.Apply(design, part.Colors), new PartRenderer(part.Kind.ToString(), _assets), _output.Size.Width), design.Size, saved));
        }

        public Task<CrudResult<StreamPart>> AddPictureAsync(string path)
        {
            return AddPictureAsync(path, new StreamPart(null, StreamPartKind.Picture, name: Path.GetFileNameWithoutExtension(path)), null);
        }

        public async Task<CrudResult<SavedPart>> SaveAsync(string id, string name)
        {
            StreamPartScreen screen = _shown.Find(shown => shown.Id == id);
            if (_saved == null || screen == null)
            {
                return CrudResult<SavedPart>.Fail(CrudError.NotFound, $"There is no part {id}, or no place to register it.");
            }

            StreamPart part = screen.Part;
            return await _saved.AddAsync(part, screen.Layout.Value, name, part.Picture == null ? null : Path.Combine(_pictureFolder, part.Picture));
        }

        public Task<CrudResult<StreamPart>> AddSavedAsync(string savedId)
        {
            SavedPart saved = _saved?.Find(savedId);
            if (saved == null)
            {
                return Task.FromResult(CrudResult<StreamPart>.Fail(CrudError.NotFound, $"There is no registered part {savedId}."));
            }

            return saved.Part.Kind == StreamPartKind.Picture
                ? AddPictureAsync(_saved.PictureOf(saved), saved.Part, saved.Layout)
                : Task.FromResult(Add(saved.Part, saved.Layout));
        }

        private async Task<CrudResult<StreamPart>> AddPictureAsync(string path, StreamPart source, FrameLayout? saved)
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
                return failed;
            }

            var look = new PictureLook();
            look.Show(picture, _pictureShader);
            _log?.Information($"A picture part was added: {length.Value / 1024} KB copied to the project.");
            return CrudResult<StreamPart>.Success(AddShown(source.WithPicture(name), look, look.Size.Value, saved));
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

            // Its picture is the copy made when it was added.
            StreamPart next = StreamPartRules.Normalized(part.WithPicture(screen.Part.Picture));
            if (next.Equals(screen.Part))
            {
                return CrudResult.Success;
            }

            bool nameKind = next.Name.Length == 0 != (screen.Part.Name.Length == 0);
            bool looks = next.DesignId != screen.Part.DesignId || !next.Colors.Equals(screen.Part.Colors);
            screen.Update(next);
            if (looks && screen.Look is DesignLook look)
            {
                double aspect = screen.SourceAspect;
                look.Design = PartRecoloring.Apply(_designs.For(next), next.Colors);
                if (screen.SourceAspect != aspect)
                {
                    screen.CommitLayoutAsync(StreamPartRules.Reshaped(screen.Layout.Value, look.Design.Size, StreamAspect), default);
                }
            }

            Save(StreamPartRules.With(_settings, next));
            Changed(nameKind);
            return CrudResult.Success;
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
            Save(StreamPartRules.Without(_settings, id));
            Changed(screens: true);
            screen.Dispose();
            if (screen.Part.Picture != null)
            {
                PictureFiles.Delete(Path.Combine(_pictureFolder, screen.Part.Picture), _log);
            }

            return CrudResult.Success;
        }

        /// <summary>Once a frame: draws the parts whose look changed, and moves the flowing texts.</summary>
        public void Tick()
        {
            _saves.Tick();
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
            return _saves.FlushAsync();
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

        // Gives a new part its id and its place, in front of everything: a registered one's, or its kind's.
        private StreamPart AddShown(StreamPart part, IPartLook look, (double Width, double Height) size, FrameLayout? saved)
        {
            StreamPart added = StreamPartRules.Normalized(part.WithId(StreamPartRules.NewId(Guid.NewGuid())));
            int order = _shown.Select(screen => screen.Layout.Value.Order).Append(_placements.FrontOrder).Max() + 1;
            int sameKind = _shown.Count(screen => screen.Part.Kind == part.Kind);
            FrameLayout layout = saved.HasValue
                ? SavedPartRules.PlacedAgain(saved.Value, _shown.Select(screen => screen.Layout.Value.Placement).ToArray(), order)
                : StreamPartRules.DefaultLayout(added.Kind, size, StreamAspect, sameKind, order);
            StreamPartScreen shown = Show(added, look, layout);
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
                look = new DesignLook(PartRecoloring.Apply(_designs.For(part), part.Colors), new PartRenderer(part.Id, _assets), _output.Size.Width);
            }

            Show(part, look, _placements.Saved(part.Id) ?? StreamPartRules.DefaultLayout(part.Kind, look.Size ?? (PartDesign.StreamWidth / 4, PartDesign.StreamWidth / 4), StreamAspect, 0, _placements.FrontOrder + 1));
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
            RedrawSoon();
        }

        private void Save(StreamPartsSettings next)
        {
            _settings = next;
            _saves.Changed(next.Clone());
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
