using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Audio
{
    /// <summary>
    /// The application service of the Audio module (audio detailed design 7): builds the sources of the
    /// project's audio profile in the engine, follows their states and levels every tenth of a second, and
    /// saves the user's changes. Optional: without it there is no sound, and everything else runs.
    /// </summary>
    public sealed class AudioService : IApplicationService, IAudioService, IAudioPreview
    {
        public const string ServiceName = "Audio";

        /// <summary>How often states and levels are read from the engine (audio detailed design 9).</summary>
        private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(0.1);

        private readonly Func<IAudioEngine> _createEngine;
        private readonly ConfigSaveScheduler<AudioSettings> _saves;
        private readonly IFrameLoop _frameLoop;
        private readonly IMonotonicClock _clock;
        private readonly Func<string> _newId;
        private readonly IPerformanceMetrics _metrics;
        private readonly ILog _log;
        private readonly ObservableValue<IReadOnlyList<AudioDevice>> _devices = new ObservableValue<IReadOnlyList<AudioDevice>>(Array.Empty<AudioDevice>());
        private readonly ObservableValue<IReadOnlyList<AudioDevice>> _outputs = new ObservableValue<IReadOnlyList<AudioDevice>>(Array.Empty<AudioDevice>());
        private readonly List<Source> _sources = new List<Source>();
        private readonly ObservableValue<TimeSpan> _streamDelay = new ObservableValue<TimeSpan>(TimeSpan.FromMilliseconds(AudioSettings.DefaultStreamDelayMs));
        private readonly ObservableValue<BgmMixOptions> _bgmMix = new ObservableValue<BgmMixOptions>(BgmMixOptions.Default);
        private readonly ObservableValue<bool> _ducking = new ObservableValue<bool>(false);
        private AudioSettings _settings;
        private IAudioEngine _engine;
        private MonitorOutput _monitor;
        private IDisposable _tick;
        private long _nextPoll;

        public AudioService(
            AudioSettings settings,
            ConfigSaveScheduler<AudioSettings> saves,
            Func<IAudioEngine> createEngine,
            IFrameLoop frameLoop,
            IMonotonicClock clock,
            Func<string> newId,
            IPerformanceMetrics metrics,
            ILog log)
        {
            _settings = settings ?? new AudioSettings();
            _saves = saves;
            _createEngine = createEngine ?? throw new ArgumentNullException(nameof(createEngine));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _newId = newId ?? throw new ArgumentNullException(nameof(newId));
            _metrics = metrics;
            _log = log;
        }

        public string Name => ServiceName;

        public IReadOnlyList<IAudioSource> Sources => _sources;

        public IReadOnlyObservable<IReadOnlyList<AudioDevice>> InputDevices => _devices;

        public IReadOnlyObservable<IReadOnlyList<AudioDevice>> OutputDevices => _outputs;

        public IAudioMonitor Monitor => _monitor;

        public TimeSpan StreamLatency => _engine?.StreamLatency ?? TimeSpan.Zero;

        public float? Progress
        {
            get
            {
                if (!(_engine is IAudioPreviewEngine engine))
                {
                    return null;
                }

                (long played, long length) = engine.GetPreviewPosition();
                return PreviewProgress(played, length);
            }
        }

        public async Task<bool> PlayAsync(string path)
        {
            if (!(_engine is IAudioPreviewEngine engine))
            {
                return false;
            }

            float[] samples;
            int rate = 0;
            try
            {
                // Continues off the main thread: the engine's preview calls take its own lock and are safe from any thread.
                samples = await Task.Run(() => AudioFile.ReadMono(path, out rate)).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is AudioEngineException || exception is IOException || exception is UnauthorizedAccessException)
            {
                _log?.Warning($"This preview cannot be played: {exception.Message}");
                return false;
            }

            // The engine may have stopped while the file was read.
            if (_engine is IAudioPreviewEngine current && current == engine)
            {
                engine.PlayPreview(samples, rate);
                return true;
            }

            return false;
        }

        public void Stop()
        {
            (_engine as IAudioPreviewEngine)?.StopPreview();
        }

        /// <summary>How far a preview is, from the engine's frames; null when nothing plays. Pure.</summary>
        public static float? PreviewProgress(long played, long length)
        {
            return length > 0 ? Math.Min(1f, Math.Max(0f, played / (float)length)) : (float?)null;
        }

        public AudioStreamTap RecordingTap => _engine?.RecordingTap ?? default;

        public AudioStreamTap StreamingTap => _engine?.StreamingTap ?? default;

        public IReadOnlyObservable<TimeSpan> StreamDelay => _streamDelay;

        public IReadOnlyObservable<BgmMixOptions> BgmMix => _bgmMix;

        public IReadOnlyObservable<bool> Ducking => _ducking;

        /// <summary>The BGM and SE players; null before this service has started, or with an engine without them.</summary>
        public IAudioPlayerEngine PlayerEngine => _engine as IAudioPlayerEngine;

        /// <summary>The stage on the microphone; ask after this service has started.</summary>
        public IAudioStage MicrophoneStage => new MicrophoneStageAccess(this);

        public static ConfigFileStore<AudioSettings> CreateStore(string directory, ISystemClock clock, string fileName = AudioSettings.FileName)
        {
            return new ConfigFileStore<AudioSettings>(directory, fileName, AudioSettings.SchemaVersion, () => new AudioSettings(), clock, AudioSettings.Migrations);
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            _engine = _createEngine();
            IReadOnlyList<AudioDevice> devices = _engine.ListInputs();
            IReadOnlyList<AudioDevice> outputs = _engine.ListOutputs();
            _devices.Set(devices);
            _outputs.Set(outputs);
            AudioSettings added = AudioSettings.Prepared(_settings, devices, _newId, outputs);
            AudioSettings prepared = AudioSettings.FollowDevices(added, devices, outputs);
            LogFollowed(added, prepared);
            if (prepared.Sources.Count != _settings.Sources?.Count || _settings.Monitor == null || !AudioSettings.SameDevices(added, prepared))
            {
                _saves?.Changed(prepared.Clone());
            }

            _settings = prepared;
            foreach (AudioSourceSettings saved in _settings.Sources)
            {
                // A role this version does not know is kept in the profile but not played; so is a player the engine lacks.
                if (AudioSettings.RoleOf(saved.Role) is AudioSourceRole role && (!AudioSettings.IsPlayer(role) || PlayerEngine != null))
                {
                    bool player = AudioSettings.IsPlayer(role);
                    int engineSource = player ? PlayerEngine.AddPlayerSource(role == AudioSourceRole.Music ? AudioPlayer.Bgm : AudioPlayer.SoundEffects) : _engine.AddSource();
                    var source = new Source(this, saved.Id, role, engineSource, saved.ToOptions(), _metrics);
                    Apply(source.Engine, source.Options.Value, player);
                    _sources.Add(source);
                    string from = player ? "its player" : DeviceName(source.Options.Value.DeviceId, devices);
                    _log?.Information($"Audio source {role} on {from}, gain {source.Options.Value.GainDb:0.#} dB{(source.Options.Value.Muted ? ", muted" : string.Empty)}.");
                }
            }

            _sources.Sort((a, b) => a.Role.CompareTo(b.Role));
            _monitor = new MonitorOutput(this, _settings.Monitor.ToOptions(), _metrics);
            _engine.SetMonitorGain(_monitor.Options.Value.GainDb, _monitor.Options.Value.Muted);
            _engine.SetMonitorDevice(_monitor.Options.Value.DeviceId);
            _log?.Information($"Audio monitor on {DeviceName(_monitor.Options.Value.DeviceId, outputs)}.");
            _streamDelay.Set(TimeSpan.FromMilliseconds(AudioSettings.ClampDelayMs(_settings.StreamDelayMs)));
            _engine.SetStreamDelay(_streamDelay.Value);
            _bgmMix.Set(BgmMixSettings.ToOptions(_settings.Bgm));
            ApplyBgmMix(_bgmMix.Value);
            _log?.Information($"BGM mix: {_bgmMix.Value}.");
            _tick = _frameLoop.Register(Tick);
            _log?.Information($"Audio started: {devices.Count} input device(s), stream latency {StreamLatency.TotalMilliseconds:0} ms, recording and streaming {_streamDelay.Value.TotalMilliseconds:0} ms later.");
            return Task.CompletedTask;
        }

        public void SetStreamDelay(TimeSpan delay)
        {
            var clamped = TimeSpan.FromMilliseconds(AudioSettings.ClampDelayMs(delay.TotalMilliseconds));
            if (!_streamDelay.Set(clamped))
            {
                return;
            }

            _engine?.SetStreamDelay(clamped);
            _settings = _settings.Clone();
            _settings.StreamDelayMs = (int)clamped.TotalMilliseconds;
            _saves?.Changed(_settings.Clone());
        }

        public void SetBgmMix(BgmMixOptions options)
        {
            if (!_bgmMix.Set(options))
            {
                return;
            }

            ApplyBgmMix(options);
            _settings = _settings.Clone();
            _settings.Bgm = BgmMixSettings.Of(options);
            _saves?.Changed(_settings.Clone());
            _log?.Information($"BGM mix: {options}.");
        }

        /// <summary>Whether a level reads as BGM lowered, for the screens. Pure.</summary>
        public static bool IsDucked(float duckingDb)
        {
            return duckingDb < BgmMixOptions.DuckingShownBelowDb;
        }

        // The microphone lowers the BGM source (BGM and SE detailed design 8.4); an engine without mixing has neither.
        private void ApplyBgmMix(BgmMixOptions options)
        {
            if (!(_engine is IAudioMixEngine mix))
            {
                return;
            }

            Source microphone = _sources.Find(source => source.Role == AudioSourceRole.Microphone);
            Source music = _sources.Find(source => source.Role == AudioSourceRole.Music);
            bool enabled = options.Ducking && microphone != null && music != null;
            mix.SetDucking(microphone?.Engine ?? -1, music?.Engine ?? -1, enabled, options.DuckDepthDb, options.DuckThresholdDb);
            mix.SetBgmCrossfade(TimeSpan.FromSeconds(options.CrossfadeSeconds));
        }

        public void RefreshDevices()
        {
            if (_engine != null)
            {
                _devices.Set(_engine.ListInputs());
                _outputs.Set(_engine.ListOutputs());
                FollowDevices();
            }
        }

        /// <summary>Moves the sources and the monitor to devices found again under a new ID, and records the names seen.</summary>
        private void FollowDevices()
        {
            AudioSettings followed = AudioSettings.FollowDevices(_settings, _devices.Value, _outputs.Value);
            LogFollowed(_settings, followed);
            foreach (Source source in _sources)
            {
                string id = followed.Sources.Find(s => s?.Id == source.Id)?.DeviceId;
                if (id != null && id != source.Options.Value.DeviceId)
                {
                    source.SetOptions(source.Options.Value.WithDevice(id));
                }
            }

            if (followed.Monitor?.DeviceId != null && followed.Monitor.DeviceId != _monitor.Options.Value.DeviceId)
            {
                _monitor.SetOptions(_monitor.Options.Value.WithDevice(followed.Monitor.DeviceId));
            }

            AudioSettings named = AudioSettings.WithDeviceNames(_settings, _devices.Value, _outputs.Value);
            if (!AudioSettings.SameDevices(_settings, named))
            {
                _settings = named;
                _saves?.Changed(_settings.Clone());
            }
        }

        private void LogFollowed(AudioSettings before, AudioSettings after)
        {
            for (int i = 0; i < before.Sources.Count && i < after.Sources.Count; i++)
            {
                if (before.Sources[i] != null && before.Sources[i].DeviceId != after.Sources[i].DeviceId)
                {
                    _log?.Information($"Audio source {before.Sources[i].Role}: {after.Sources[i].DeviceName} has a new ID in Windows; it is used again.");
                }
            }

            if (before.Monitor != null && before.Monitor.DeviceId != after.Monitor.DeviceId)
            {
                _log?.Information($"Audio monitor: {after.Monitor.DeviceName} has a new ID in Windows; it is used again.");
            }
        }

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _tick?.Dispose();
            _tick = null;
            if (_saves != null)
            {
                await _saves.FlushAsync().ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            _tick?.Dispose();
            _tick = null;

            // The engine's threads stop and the devices are released (audio detailed design 7).
            _engine?.Dispose();
            _engine = null;
        }

        /// <summary>The device's name for the log, without its ID. Pure.</summary>
        public static string DeviceName(string deviceId, IReadOnlyList<AudioDevice> devices)
        {
            if (deviceId == null)
            {
                return "no device";
            }

            if (AudioApplication.IsApplication(deviceId))
            {
                return "the sound of " + AudioApplication.ProgramOf(deviceId);
            }

            foreach (AudioDevice device in devices)
            {
                if (device.Id == deviceId)
                {
                    return device.Name;
                }
            }

            return "the chosen device (not connected now)";
        }

        /// <summary>Once per frame: states and levels every tenth of a second, and saves when due.</summary>
        internal void Tick()
        {
            _saves?.Tick();
            long now = _clock.GetTimestamp();
            if (now < _nextPoll || _engine == null)
            {
                return;
            }

            _nextPoll = now + (long)(s_pollInterval.TotalSeconds * _clock.Frequency);
            foreach (Source source in _sources)
            {
                AudioEngineStatus status = _engine.GetStatus(source.Engine);
                AudioSourceState previous = source.State.Value;
                source.Update(status);
                if (previous != status.State)
                {
                    LogState(source, status);
                }
            }

            _ducking.Set(_engine is IAudioMixEngine mix && IsDucked(mix.GetDuckingDb()));
            AudioEngineStatus monitor = _engine.GetMonitorStatus();
            AudioSourceState before = _monitor.State.Value;
            _monitor.Update(monitor);
            if (before != monitor.State)
            {
                LogMonitor(monitor);
            }
        }

        private void LogMonitor(AudioEngineStatus status)
        {
            string device = DeviceName(_monitor.Options.Value.DeviceId, _outputs.Value);
            switch (status.State)
            {
                case AudioSourceState.Running:
                    _log?.Information($"Audio monitor running on {device}.");
                    break;
                case AudioSourceState.Unavailable:
                    _log?.Warning($"Audio monitor: waiting for {device} to be connected; it opens when it is back.");
                    break;
                case AudioSourceState.Error:
                    _log?.Warning($"Audio monitor: {device} cannot be opened ({status.Problem}, HRESULT 0x{status.LastError:X8}).");
                    break;
            }
        }

        private void LogState(Source source, AudioEngineStatus status)
        {
            // Players have no device; naming one would read as "no device" in the log.
            string device = AudioSettings.IsPlayer(source.Role) ? "its player" : DeviceName(source.Options.Value.DeviceId, _devices.Value);
            switch (status.State)
            {
                case AudioSourceState.Running:
                    _log?.Information($"Audio source {source.Role} running on {device}.");
                    break;
                case AudioSourceState.Unavailable:
                    _log?.Warning($"Audio source {source.Role}: waiting for {device} to be connected; it opens when it is back.");
                    break;
                case AudioSourceState.Error:
                    _log?.Warning($"Audio source {source.Role}: {device} cannot be opened ({status.Problem}, HRESULT 0x{status.LastError:X8}).");
                    break;
            }
        }

        private void Apply(int engineSource, AudioSourceOptions options, bool player)
        {
            // A player has no device, and noise removal is for a voice.
            if (!player)
            {
                _engine.SetDevice(engineSource, options.DeviceId);
                SetDenoise(engineSource, options.Denoise);
            }

            _engine.SetGain(engineSource, options.GainDb, options.Muted);
            _engine.SetStreamSend(engineSource, options.StreamSendDb);
            _engine.SetMonitorSend(engineSource, options.MonitorSendDb);
        }

        private void SetDenoise(int engineSource, bool denoise)
        {
            if (_engine != null && !_engine.SetDenoise(engineSource, denoise))
            {
                // The source plays as it is; nothing else depends on it.
                _log?.Warning("Noise removal could not start; the source plays without it.");
            }
        }

        private void Changed(Source source, AudioSourceOptions previous, AudioSourceOptions options)
        {
            if (previous.DeviceId != options.DeviceId && !AudioSettings.IsPlayer(source.Role))
            {
                _engine?.SetDevice(source.Engine, options.DeviceId);
                _log?.Information($"Audio source {source.Role} moves to {DeviceName(options.DeviceId, _devices.Value)}.");
            }

            _engine?.SetGain(source.Engine, options.GainDb, options.Muted);
            _engine?.SetStreamSend(source.Engine, options.StreamSendDb);
            _engine?.SetMonitorSend(source.Engine, options.MonitorSendDb);
            if (previous.Denoise != options.Denoise)
            {
                SetDenoise(source.Engine, options.Denoise);
                _log?.Information($"Audio source {source.Role}: noise removal {(options.Denoise ? "on" : "off")}.");
            }

            _settings = AudioSettings.WithDeviceNames(WithSource(_settings, source.Id, options), _devices.Value, _outputs.Value);
            _saves?.Changed(_settings.Clone());
        }

        private void MonitorChanged(AudioMonitorOptions previous, AudioMonitorOptions options)
        {
            if (previous.DeviceId != options.DeviceId)
            {
                _engine?.SetMonitorDevice(options.DeviceId);
                _log?.Information($"Audio monitor moves to {DeviceName(options.DeviceId, _outputs.Value)}.");
            }

            _engine?.SetMonitorGain(options.GainDb, options.Muted);
            _settings = _settings.Clone();
            _settings.Monitor = _settings.Monitor?.With(options) ?? AudioMonitorSettings.Of(options);
            _settings = AudioSettings.WithDeviceNames(_settings, _devices.Value, _outputs.Value);
            _saves?.Changed(_settings.Clone());
        }

        /// <summary>A copy of the settings with one source's options. Pure.</summary>
        public static AudioSettings WithSource(AudioSettings settings, string id, AudioSourceOptions options)
        {
            AudioSettings next = settings.Clone();
            for (int i = 0; i < next.Sources.Count; i++)
            {
                if (next.Sources[i].Id == id)
                {
                    next.Sources[i] = next.Sources[i].With(options);
                }
            }

            return next;
        }

        private sealed class MicrophoneStageAccess : IAudioStage
        {
            private readonly AudioService _service;

            public MicrophoneStageAccess(AudioService service)
            {
                _service = service;
            }

            public bool IsAvailable => Engine != null && Microphone != null;

            public bool IsCapturing => IsAvailable && Microphone.State.Value == AudioSourceState.Running;

            private IAudioStageEngine Engine => _service._engine as IAudioStageEngine;

            private Source Microphone => _service._sources.Find(source => source.Role == AudioSourceRole.Microphone);

            public void SetEnabled(bool enabled)
            {
                if (IsAvailable)
                {
                    Engine.SetStage(Microphone.Engine, enabled);
                }
            }

            public bool Denoises => Microphone?.Options.Value.Denoise ?? false;

            public void Denoise(float[] samples, int count)
            {
                Engine?.Denoise(samples, count);
            }

            public int Read(float[] frames, int capacity)
            {
                return IsAvailable ? Engine.ReadStage(Microphone.Engine, frames, capacity) : 0;
            }

            public void Write(float[] frames, int count)
            {
                if (IsAvailable)
                {
                    Engine.WriteStage(Microphone.Engine, frames, count);
                }
            }

            public AudioStageDelay Delay => IsAvailable ? Engine.GetStageDelay(Microphone.Engine) : default;
        }

        private sealed class MonitorOutput : IAudioMonitor
        {
            private readonly AudioService _owner;
            private readonly ObservableValue<AudioSourceState> _state = new ObservableValue<AudioSourceState>(AudioSourceState.Off);
            private readonly ObservableValue<AudioProblem> _problem = new ObservableValue<AudioProblem>(AudioProblem.None);
            private readonly ObservableValue<AudioMonitorOptions> _options;
            private readonly PerfCounter _underruns;
            private readonly PerfCounter _driftCorrections;
            private AudioEngineStatus _counted;

            public MonitorOutput(AudioService owner, AudioMonitorOptions options, IPerformanceMetrics metrics)
            {
                _owner = owner;
                _options = new ObservableValue<AudioMonitorOptions>(options);
                PeakDb = float.NegativeInfinity;
                _underruns = metrics?.Counter("Audio", "Monitor.Underruns");
                _driftCorrections = metrics?.Counter("Audio", "Monitor.DriftCorrections");
            }

            public IReadOnlyObservable<AudioSourceState> State => _state;

            public IReadOnlyObservable<AudioProblem> Problem => _problem;

            public IReadOnlyObservable<AudioMonitorOptions> Options => _options;

            public float PeakDb { get; private set; }

            public void SetOptions(AudioMonitorOptions options)
            {
                AudioMonitorOptions previous = _options.Value;
                if (_options.Set(options))
                {
                    _owner.MonitorChanged(previous, options);
                }
            }

            public void Update(AudioEngineStatus status)
            {
                PeakDb = status.PeakDb;
                _problem.Set(status.Problem);
                _state.Set(status.State);
                _underruns?.Add(status.Underruns - _counted.Underruns);
                _driftCorrections?.Add(status.DriftCorrections - _counted.DriftCorrections);
                _counted = status;
            }
        }

        private sealed class Source : IAudioSource
        {
            private readonly AudioService _owner;
            private readonly ObservableValue<AudioSourceState> _state = new ObservableValue<AudioSourceState>(AudioSourceState.Off);
            private readonly ObservableValue<AudioProblem> _problem = new ObservableValue<AudioProblem>(AudioProblem.None);
            private readonly ObservableValue<AudioSourceOptions> _options;
            private readonly PerfCounter _overruns;
            private readonly PerfCounter _underruns;
            private readonly PerfCounter _driftCorrections;
            private AudioEngineStatus _counted;

            public Source(AudioService owner, string id, AudioSourceRole role, int engine, AudioSourceOptions options, IPerformanceMetrics metrics)
            {
                _owner = owner;
                Id = id;
                Role = role;
                Engine = engine;
                _options = new ObservableValue<AudioSourceOptions>(options);
                PeakDb = float.NegativeInfinity;
                _overruns = metrics?.Counter("Audio", role + ".Overruns");
                _underruns = metrics?.Counter("Audio", role + ".Underruns");
                _driftCorrections = metrics?.Counter("Audio", role + ".DriftCorrections");
            }

            public string Id { get; }

            public AudioSourceRole Role { get; }

            public int Engine { get; }

            public IReadOnlyObservable<AudioSourceState> State => _state;

            public IReadOnlyObservable<AudioProblem> Problem => _problem;

            public IReadOnlyObservable<AudioSourceOptions> Options => _options;

            public float PeakDb { get; private set; }

            public void SetOptions(AudioSourceOptions options)
            {
                AudioSourceOptions previous = _options.Value;
                if (_options.Set(options))
                {
                    _owner.Changed(this, previous, options);
                }
            }

            public void Update(AudioEngineStatus status)
            {
                PeakDb = status.PeakDb;
                _problem.Set(status.Problem);
                _state.Set(status.State);
                _overruns?.Add(status.Overruns - _counted.Overruns);
                _underruns?.Add(status.Underruns - _counted.Underruns);
                _driftCorrections?.Add(status.DriftCorrections - _counted.DriftCorrections);
                _counted = status;
            }
        }
    }
}
