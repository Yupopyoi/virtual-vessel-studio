using System;
using System.Collections.Generic;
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
        public StreamPartInputs(ISystemClock clock, Func<StreamLiveState> live)
        {
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Live = live ?? throw new ArgumentNullException(nameof(live));
        }

        /// <summary>The time the clocks show, in the PC's time zone.</summary>
        public ISystemClock Clock { get; }

        /// <summary>Read every frame on the main thread.</summary>
        public Func<StreamLiveState> Live { get; }
    }

    /// <summary>The placements the parts share with the stage's other videos (stage-settings.json).</summary>
    internal interface IPartPlacements
    {
        /// <summary>The saved placement of an id; null without a usable one.</summary>
        FrameLayout? Saved(string id);

        /// <summary>The frontmost order among the videos that are not parts, except the avatar's frame.</summary>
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
        private readonly ILog _log;
        private readonly Mesh _mesh;
        private readonly Shader _shader;
        private readonly PartAssets _assets;
        private readonly PartDesignLibrary _designs;
        private readonly ConfigSaveScheduler<StreamPartsSettings> _saves;
        private readonly ObservableValue<IReadOnlyList<StreamPart>> _parts;
        private readonly ObservableValue<IReadOnlyList<IFrameSource>> _screens;
        private readonly List<StreamPartScreen> _shown = new List<StreamPartScreen>();
        private StreamPartsSettings _settings;
        private (long Second, long Elapsed, bool Live) _drawnFor = (-1, -1, false);

        public StreamPartService(StreamPartInputs inputs, IStreamOutput output, IPartPlacements placements, string projectDirectory, IMonotonicClock clock, Mesh mesh, ILog log)
        {
            _inputs = inputs;
            _output = output;
            _placements = placements;
            _mesh = mesh;
            _log = log;
            _shader = Load<Shader>(ShaderPath);
            _assets = Load<PartAssets>(PartAssets.ResourcePath);
            _designs = PartDesignLibrary.LoadBuiltIn(log);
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
                Show(part, null);
            }

            _parts = new ObservableValue<IReadOnlyList<StreamPart>>(ListParts());
            _screens = new ObservableValue<IReadOnlyList<IFrameSource>>(_shown.ToArray());
            _log?.Information($"{_shown.Count} stream parts; {loaded.Status} from {store.FilePath}.");
        }

        public IReadOnlyObservable<IReadOnlyList<StreamPart>> Parts => _parts;

        public IReadOnlyObservable<IReadOnlyList<IFrameSource>> Screens => _screens;

        public IReadOnlyList<PartDesignInfo> Designs => _designs.Infos;

        /// <summary>For tests.</summary>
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

            if (_shown.Count >= StreamPartRules.MaxParts)
            {
                return CrudResult<StreamPart>.Fail(CrudError.Invalid, $"There are {StreamPartRules.MaxParts} parts already.");
            }

            PartDesign design = _designs.For(part);
            if (design == null)
            {
                return CrudResult<StreamPart>.Fail(CrudError.NotFound, $"There is no design for {part.Kind}.");
            }

            StreamPart added = StreamPartRules.Normalized(part.WithId(StreamPartRules.NewId(Guid.NewGuid())).WithDesign(design.Id));
            int order = _shown.Select(screen => screen.Layout.Value.Order).Append(_placements.FrontOrder).Max() + 1;
            int sameKind = _shown.Count(screen => screen.Part.Kind == part.Kind);
            StreamPartScreen screen = Show(added, StreamPartRules.DefaultLayout(added.Kind, design, StreamAspect, sameKind, order));
            _placements.Save(screen);
            Save(StreamPartRules.With(_settings, added));
            Changed(screens: true);
            return CrudResult<StreamPart>.Success(added);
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

            StreamPart next = StreamPartRules.Normalized(part);
            if (next.Equals(screen.Part))
            {
                return CrudResult.Success;
            }

            bool nameKind = next.Name.Length == 0 != (screen.Part.Name.Length == 0);
            PartDesign design = _designs.For(next);
            double aspect = screen.SourceAspect;
            screen.Update(next, design);
            if (screen.SourceAspect != aspect)
            {
                screen.CommitLayoutAsync(StreamPartRules.Reshaped(screen.Layout.Value, design, StreamAspect), default);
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
            return CrudResult.Success;
        }

        /// <summary>Once a frame: draws the parts whose look changed.</summary>
        public void Tick()
        {
            _saves.Tick();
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
                screen.Tick();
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

        private StreamPartScreen Show(StreamPart part, FrameLayout? layout)
        {
            PartDesign design = _designs.For(part);
            FrameLayout placed = layout ?? _placements.Saved(part.Id) ?? StreamPartRules.DefaultLayout(part.Kind, design, StreamAspect, 0, _placements.FrontOrder + 1);
            var quad = new StreamQuad(part.Id, _output.Screens, _mesh, _shader);
            var screen = new StreamPartScreen(part, design, placed, quad, new PartRenderer(part.Id, _assets), _output.Size.Width, OnCommitted);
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
