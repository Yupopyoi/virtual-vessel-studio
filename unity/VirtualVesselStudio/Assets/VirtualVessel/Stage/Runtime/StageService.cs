using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Capture;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.Core.State;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// Puts each capture video on the stream screen where the placement editor put it, and saves the
    /// placements (Stage detailed design 7). Until Stage Scenes exist it also gives the avatar a
    /// default spawn point and lights the user sets up (Stage detailed design 7.1, 7.3), and frames the
    /// avatar where its frame in the placement editor is (7.2). An Optional application service.
    /// </summary>
    public sealed class StageService : IApplicationService, IAvatarSpawnPoints, IStageLighting, IPartPlacements, ISceneStage
    {
        public const string ServiceName = "Stage";

        /// <summary>The shader of the quads, in a Resources folder so that builds include it.</summary>
        public const string ScreenShaderPath = "StreamScreen";

        /// <summary>The shader of the transitions, in a Resources folder like the other.</summary>
        internal const string TransitionShaderPath = "StreamTransition";

        /// <summary>The avatar's order in files of version 0.4, where nothing could be in front of it.</summary>
        internal const int AlwaysInFront = 1_000_000;

        private static readonly TimeSpan s_saveDelay = TimeSpan.FromSeconds(0.5);

        private readonly ICaptureSources _captures;
        private readonly IStreamOutput _output;
        private readonly IFrameLoop _frameLoop;
        private readonly ConfigFileStore<StageSettings> _store;
        private readonly ConfigSaveScheduler<StageSettings> _saves;
        private readonly ILog _log;
        private readonly IAvatarCamera _avatarCamera;
        private readonly IReadOnlyObservable<float?> _avatarHeight;
        private readonly List<CaptureScreen> _screens = new List<CaptureScreen>();
        private readonly List<IFrameSource> _frames = new List<IFrameSource>();
        private readonly List<int> _shownOrders = new List<int>();
        private AvatarFrame _avatarFrame;
        private readonly ObservableValue<StageLighting> _lighting = new ObservableValue<StageLighting>(StageLighting.Default);
        private StageSettings _settings = new StageSettings();
        private StageLightRig _lights;
        private readonly StageView _view;
        private readonly StreamPartInputs _partInputs;
        private readonly StageTransitionInputs _transitionInputs;
        private readonly IMonotonicClock _clock;
        private StageBackdrop _backdrop;
        private StreamPartService _parts;
        private StageScenes _scenes;
        private StageTransitions _transitions;
        private IDisposable _tick;

        /// <param name="avatarCamera">Shoots the avatar to fit its frame; with <paramref name="avatarHeight"/>, the placement editor gets the frame (7.2).</param>
        /// <param name="avatarHeight">The avatar's height, null without one (avatar detailed design 6.5).</param>
        /// <param name="parts">What the stream parts show; null leaves them out (stream parts detailed design 2).</param>
        /// <param name="transitions">What the transitions between scenes need; null changes scenes at once (7.8).</param>
        public StageService(ICaptureSources captures, IStreamOutput output, IFrameLoop frameLoop, ConfigFileStore<StageSettings> store, IMonotonicClock clock, ILog log, IAvatarCamera avatarCamera = null, IReadOnlyObservable<float?> avatarHeight = null, StreamPartInputs parts = null, StageTransitionInputs transitions = null)
        {
            _captures = captures ?? throw new ArgumentNullException(nameof(captures));
            _output = output ?? throw new ArgumentNullException(nameof(output));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _log = log;
            _avatarCamera = avatarCamera;
            _avatarHeight = avatarHeight;
            _partInputs = parts;
            _transitionInputs = transitions;
            _clock = clock;
            _view = new StageView(this, frameLoop, () => _output.Screens?.Layer ?? -1, () => _output.Camera);
            _saves = new ConfigSaveScheduler<StageSettings>(store, clock, s_saveDelay, failure => _log?.Warning($"Failed to save the stage settings to {store.FilePath}.", failure));
        }

        public string Name => ServiceName;

        /// <summary>The placement editor's videos in source order, then the avatar's frame. The stream parts, which come and go, are in <see cref="Parts"/>.</summary>
        public IReadOnlyList<IFrameSource> Screens => _frames;

        /// <summary>The avatar's frame among <see cref="Screens"/>; null without Avatar or Video's avatar camera.</summary>
        public IFrameSource AvatarFrameSource => _avatarFrame;

        public IAvatarSpawnPoints SpawnPoints => this;

        public Pose Default => StageDefaults.AvatarSpawn;

        public IReadOnlyObservable<StageLighting> Lighting => _lighting;

        /// <summary>The 3D view for placing things in Setup (7.4); it draws only while the settings screen opens it.</summary>
        public StageView View => _view;

        /// <summary>The lights Unity renders, in order; for tests.</summary>
        internal IReadOnlyList<Light> Lights => _lights?.Lights ?? Array.Empty<Light>();

        /// <summary>The first light, which the stage always has; for tests.</summary>
        internal Light DefaultLight => Lights.Count > 0 ? Lights[0] : null;

        /// <summary>The backdrop behind the avatar (7.5); null before the service starts.</summary>
        public IStageBackdrop Backdrop => _backdrop;

        /// <summary>The clock, elapsed time, and telops over the stream (system design 11.17); null before the service starts and without them.</summary>
        public IStreamParts Parts => _parts;

        /// <summary>The scenes to switch between (system design 11.18); null before the service starts.</summary>
        public IStageScenes Scenes => _scenes;

        /// <summary>The transitions between scenes (7.8); null before the service starts and without them.</summary>
        public IStageTransitions Transitions => _transitions;

        string IPartPlacements.Scene => SceneRules.CurrentOf(_settings);

        StageSettings ISceneStage.SceneSettings => WithPlacements(_settings);

        private double StreamAspect => (double)_output.Size.Width / _output.Size.Height;

        int IPartPlacements.FrontOrder => _frames.Count == 0 ? 0 : _frames.Max(frame => frame.Layout.Value.Order);

        /// <summary>The backdrop's quad; for tests.</summary>
        internal GameObject BackdropObject => _backdrop?.Object;

        /// <summary>The material on the backdrop's quad; for tests.</summary>
        internal Material BackdropMaterial => _backdrop?.Material;

        /// <summary>The backdrops' pictures read; for tests.</summary>
        internal BackdropPictures BackdropPictures => _backdrop?.Pictures;

        /// <summary>The deleting of backdrop copies no longer used, started with the stage; for tests.</summary>
        internal Task PruneTask { get; private set; } = Task.CompletedTask;

        /// <summary>Creates the store of stage-settings.json in <paramref name="directory"/>, the project's folder (project data detailed design 6).</summary>
        public static ConfigFileStore<StageSettings> CreateStore(string directory, ISystemClock clock)
        {
            return new ConfigFileStore<StageSettings>(directory, StageSettings.FileName, StageSettings.SchemaVersion, () => new StageSettings(), clock);
        }

        /// <summary>The placement to use for a screen: the saved one when it can be used, else the default. Pure.</summary>
        public static FrameLayout LayoutFor(StageSettings settings, string screenId)
        {
            return Saved(settings, screenId) ?? StageDefaults.For(screenId);
        }

        /// <summary>
        /// The avatar frame's placement: the saved one when it can be used, else the default (7.2). It starts in front of
        /// everything, as it always was before it could be stacked, when files got <see cref="AlwaysInFront"/>. Pure.
        /// </summary>
        public static FrameLayout AvatarLayoutFor(StageSettings settings, double streamAspect)
        {
            FrameLayout? saved = Saved(settings, AvatarFrame.FrameId);
            if (saved is FrameLayout layout && layout.Order < AlwaysInFront)
            {
                return layout;
            }

            int front = (settings?.Screens?.Keys ?? Enumerable.Empty<string>())
                .Where(id => id != AvatarFrame.FrameId)
                .Select(id => Saved(settings, id)?.Order ?? 0)
                .Append(StageDefaults.FrontOrder)
                .Max();
            return (saved ?? AvatarFramingMath.DefaultLayout(streamAspect)).WithOrder(front + 1);
        }

        private static FrameLayout? Saved(StageSettings settings, string id)
        {
            return settings?.Screens != null && settings.Screens.TryGetValue(id, out ScreenSettings saved) ? saved?.ToLayout() : null;
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            if (_output.Screens?.Root == null)
            {
                throw new InvalidOperationException("The stream video has no flat video layer.");
            }

            Shader shader = Resources.Load<Shader>(ScreenShaderPath);
            if (shader == null)
            {
                throw new InvalidOperationException($"The shader '{ScreenShaderPath}' is missing from Resources.");
            }

            ConfigLoadResult<StageSettings> loaded = _store.Load();
            _settings = loaded.Value?.Clone() ?? new StageSettings();
            _lighting.Value = LightingFor(_settings);
            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            foreach (IVideoCaptureSource source in _captures.Sources)
            {
                // The tracking camera shows the user's face and room; it never goes on the stream
                // (tracking detailed design 5.4, 13).
                if (!ShowsOnStream(source.Kind))
                {
                    continue;
                }

                _screens.Add(new CaptureScreen(source, LayoutFor(_settings, source.Id), _output.Screens, quad, shader, OnCommitted));
            }

            _frames.AddRange(_screens);
            if (_avatarCamera != null && _avatarHeight != null)
            {
                double aspect = StreamAspect;
                _avatarFrame = new AvatarFrame(_avatarCamera, _avatarHeight, StageDefaults.AvatarSpawn, aspect, AvatarLayoutFor(_settings, aspect), OnCommitted);
                _frames.Add(_avatarFrame);
            }

            // The persistent scene has no light, and lit avatar materials would be black without one.
            _lights = new StageLightRig();
            _lights.Apply(_lighting.Value);

            // Until a Stage Scene brings its own (7.1, 7.5). Its files are in the project's folder, beside this file.
            _backdrop = new StageBackdrop(quad, shader, Path.GetDirectoryName(_store.FilePath), _settings.Backdrop, SaveBackdrop, () => SceneRules.OtherBackdrops(_settings), _log);
            PruneTask = _backdrop.PruneAsync();
            _parts = CreateParts(quad);
            _transitions = CreateTransitions(quad);
            _scenes = new StageScenes(this, _log);
            PlaceAvatar();
            _tick = _frameLoop.Register(Tick);
            _log?.Information($"Stage started with {_screens.Count} stream screens{(_avatarFrame != null ? " and the avatar frame" : string.Empty)}; placements {loaded.Status} from {_store.FilePath}.");
            return Task.CompletedTask;
        }

        /// <summary>
        /// The lighting to use: the saved lights, else the one light of version 0.3 at its saved
        /// brightness, else the default (6.3). Pure.
        /// </summary>
        public static StageLighting LightingFor(StageSettings settings)
        {
            float ambient = settings?.AmbientLight ?? StageLighting.DefaultAmbient;
            if (settings?.Lights != null)
            {
                return new StageLighting(settings.Lights.Where(light => light != null).Select(light => light.ToLight()).ToArray(), ambient).Normalized();
            }

            StageLight first = settings?.LightIntensity is float saved ? StageLight.Default.WithIntensity(saved) : StageLight.Default;
            return new StageLighting(new[] { first }, ambient).Normalized();
        }

        /// <summary>Main thread: changes the lights, which Unity reads when it renders.</summary>
        public void SetLighting(StageLighting lighting)
        {
            if (lighting == null)
            {
                throw new ArgumentNullException(nameof(lighting));
            }

            StageLighting next = lighting.Normalized();
            if (!_lighting.Set(next))
            {
                return;
            }

            _lights?.Apply(next);

            // A slider gives many values while dragged; the save waits until they stop (6.3).
            StageSettings settings = _settings.Clone();
            settings.Lights = next.Lights.Select(LightSettings.From).ToList();
            settings.AmbientLight = next.Ambient;
            settings.LightIntensity = null;
            _settings = settings;
            _saves.Changed(settings.Clone());
        }

        /// <summary>Whether a kind of capture source gets a screen on the stream. Pure.</summary>
        internal static bool ShowsOnStream(CaptureSourceKind kind)
        {
            return kind != CaptureSourceKind.Camera;
        }

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            // Video takes the screens' parent away when it shuts down, which is before this is disposed: a frame in
            // between must find nothing to do here.
            _tick?.Dispose();
            _tick = null;
            StreamPartService parts = _parts;
            StageTransitions transitions = _transitions;

            // A scene on its way is saved as the one shown.
            transitions?.Finish();
            await _saves.FlushAsync().ConfigureAwait(false);
            if (parts != null)
            {
                await parts.FlushAsync().ConfigureAwait(false);
            }

            if (transitions != null)
            {
                await transitions.FlushAsync().ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            _tick?.Dispose();
            _tick = null;
            _transitions?.Dispose();
            _transitions = null;
            _output.Screens?.SetAvatarDepth(null);
            foreach (CaptureScreen screen in _screens)
            {
                screen.Dispose();
            }

            _screens.Clear();
            _parts?.Dispose();
            _parts = null;
            _scenes = null;
            _avatarFrame?.Dispose();
            _avatarFrame = null;
            _frames.Clear();
            _backdrop?.Dispose();
            _backdrop = null;
            _view.Dispose();
            _lights?.Dispose();
            _lights = null;
        }

        FrameLayout? IPartPlacements.Saved(string id)
        {
            return Saved(_settings, id);
        }

        void IPartPlacements.Save(IFrameSource screen)
        {
            OnCommitted(screen);
        }

        void ISceneStage.SaveScenes(StageSettings settings)
        {
            _settings = settings.Clone();
            _saves.Changed(settings.Clone());
            _backdrop?.KeepReady();
            _transitions?.Refresh();
        }

        void ISceneStage.ShowScene(StageSettings settings)
        {
            _settings = settings.Clone();
            foreach (CaptureScreen screen in _screens)
            {
                screen.Show(LayoutFor(_settings, screen.Id));
            }

            _avatarFrame?.Show(AvatarLayoutFor(_settings, StreamAspect));
            _backdrop.Show(_settings.Backdrop);
            _parts?.ShowScene(SceneRules.CurrentOf(_settings));

            // With every placement written: the store keeps the earlier scene's for one that is left out.
            _settings = WithPlacements(_settings);
            _saves.Changed(_settings.Clone());
            _transitions?.Refresh();

            // At once, not at the next tick: the stream would show one frame in neither order.
            PlaceAvatar();
        }

        void ISceneStage.Cover(string transition, Action land)
        {
            if (_transitions == null)
            {
                land();
                return;
            }

            _transitions.Begin(transition, land);

            // At once, not at the next tick: the avatar would be in front of it for a frame.
            PlaceAvatar();
        }

        void ISceneStage.Uncover()
        {
            _transitions?.Finish();
        }

        void ISceneStage.ForgetScene(string id)
        {
            _parts?.ForgetScene(id);
        }

        // The default place of a video never moved is not in the settings.
        private StageSettings WithPlacements(StageSettings settings)
        {
            StageSettings next = settings.Clone();
            foreach (IFrameSource frame in _frames)
            {
                next.Screens[frame.Id] = ScreenSettings.From(frame.Layout.Value);
            }

            return next;
        }

        // Parts are an extra: without them the stage still shows everything else.
        private StreamPartService CreateParts(Mesh quad)
        {
            if (_partInputs == null)
            {
                return null;
            }

            try
            {
                return new StreamPartService(_partInputs, _output, this, Path.GetDirectoryName(_store.FilePath), _clock, quad, _log);
            }
            catch (InvalidOperationException exception)
            {
                _log?.Error("The stream parts are not available.", exception);
                return null;
            }
        }

        // An extra like the parts: without them the scenes change at once.
        private StageTransitions CreateTransitions(Mesh quad)
        {
            if (_transitionInputs == null)
            {
                return null;
            }

            Shader shader = Resources.Load<Shader>(TransitionShaderPath);
            if (shader == null)
            {
                _log?.Error($"The shader '{TransitionShaderPath}' is missing from Resources; scenes change at once.");
                return null;
            }

            return new StageTransitions(_transitionInputs, () => SceneRules.ListOf(_settings).Select(scene => scene.Transition), _output, _clock, quad, shader, _log);
        }

        private void Tick()
        {
            _saves.Tick();
            _parts?.Tick();
            _transitions?.Tick();

            // Videos come and go without a commit, such as a capture that starts or a part that is deleted.
            PlaceAvatar();
        }

        // Puts the avatar at its place among what shows on the flat layer (7.2), and a transition in front of it all (7.8).
        private void PlaceAvatar()
        {
            _shownOrders.Clear();
            AddShownOrders(_screens);
            AddShownOrders(_parts?.Shown);
            if (_transitions != null)
            {
                int order = _transitions.PlaceBefore(FrontOf(_shownOrders, _avatarFrame?.Layout.Value.Order ?? 0));
                if (_transitions.Shown)
                {
                    _shownOrders.Add(order);
                }
            }

            if (_avatarFrame == null)
            {
                return;
            }

            _output.Screens.SetAvatarDepth(_avatarFrame.Visible.Value ? ScreenPlacementMath.AvatarDepth(_avatarFrame.Layout.Value.Order, _shownOrders) : null);
        }

        private static int FrontOf(List<int> orders, int least)
        {
            foreach (int order in orders)
            {
                least = Math.Max(least, order);
            }

            return least;
        }

        // Every frame, so into a list that is kept.
        private void AddShownOrders<T>(IReadOnlyList<T> frames)
            where T : IFrameSource
        {
            for (int i = 0; i < (frames?.Count ?? 0); i++)
            {
                if (frames[i].Visible.Value)
                {
                    _shownOrders.Add(frames[i].Layout.Value.Order);
                }
            }
        }

        private void SaveBackdrop(BackdropSettings backdrop)
        {
            StageSettings next = _settings.Clone();
            next.Backdrop = backdrop;
            _settings = next;
            _saves.Changed(next.Clone());
        }

        private void OnCommitted(IFrameSource screen)
        {
            // A copy: the save runs on another thread while editing goes on.
            StageSettings next = _settings.Clone();
            next.Screens[screen.Id] = ScreenSettings.From(screen.Layout.Value);
            _settings = next;
            _saves.Changed(next.Clone());

            // At once, not at the next tick: the stream would show one frame in neither order.
            PlaceAvatar();
        }
    }
}
