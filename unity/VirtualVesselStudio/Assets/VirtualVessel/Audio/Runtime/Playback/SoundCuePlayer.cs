using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Diagnostics.Logging;

namespace VirtualVessel.Audio.Playback
{
    /// <summary>
    /// Plays sounds other modules bring as files, such as a scene transition's, through the sound effects' player (BGM and
    /// SE detailed design 8.6): they follow its volume, and reach the stream, the recording, and the user's own ears as a
    /// sound effect does. They are kept loaded, so one plays at once. Main thread only; files load off it, in order.
    /// </summary>
    public sealed class SoundCuePlayer : IApplicationService
    {
        public const string ServiceName = "SoundCues";

        private readonly Func<IAudioPlayerEngine> _engine;
        private readonly ILog _log;
        private readonly object _gate = new object();

        // The engine's handles of the loaded ones, by path. Under _gate.
        private readonly Dictionary<string, int> _cues = new Dictionary<string, int>();
        private Task _working = Task.CompletedTask;

        public SoundCuePlayer(Func<IAudioPlayerEngine> engine, ILog log)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _log = log;
        }

        public string Name => ServiceName;

        /// <summary>The loading that runs now, for tests.</summary>
        internal Task Working => _working;

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            return _working;
        }

        public void Dispose()
        {
            // Those who bring sounds let go of them as they close, just before the engine is freed.
            _working.Wait();
        }

        public void Load(string path)
        {
            if (path != null)
            {
                Then(() => LoadNow(path));
            }
        }

        public void Unload(string path)
        {
            Then(() =>
            {
                int effect;
                lock (_gate)
                {
                    if (!_cues.TryGetValue(path, out effect))
                    {
                        return;
                    }

                    _cues.Remove(path);
                }

                _engine()?.UnloadEffect(effect);
            });
        }

        /// <summary>Plays a loaded sound from its start; false when it is not loaded.</summary>
        public bool Play(string path, float gainDb)
        {
            int effect;
            lock (_gate)
            {
                if (!_cues.TryGetValue(path, out effect))
                {
                    return false;
                }
            }

            return _engine()?.PlayEffect(effect, gainDb) ?? false;
        }

        private void LoadNow(string path)
        {
            lock (_gate)
            {
                if (_cues.ContainsKey(path))
                {
                    return;
                }
            }

            AudioEffectLoad loaded = _engine()?.LoadEffect(path) ?? new AudioEffectLoad(-1, TimeSpan.Zero, "There is no audio engine.");
            if (loaded.Effect < 0)
            {
                _log?.Warning($"A sound cannot be loaded and does not play: {loaded.Problem}");
                return;
            }

            lock (_gate)
            {
                _cues[path] = loaded.Effect;
            }
        }

        // Loading decodes the file, so it runs off the main thread; in order, so what was let go of stays so.
        private void Then(Action work)
        {
            _working = _working.ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
}
