using System;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Audio;
using UnityEngine.Experimental.Video;
using UnityEngine.Video;

namespace VirtualVessel.Stage
{
    /// <summary>What a video file is found to be.</summary>
    internal readonly struct VideoFacts
    {
        public VideoFacts(TransitionProblem problem, string detail, double seconds, float[] samples, int count, int channels, int rate, bool soundLost)
        {
            Problem = problem;
            Detail = detail;
            Seconds = seconds;
            Samples = samples;
            Count = count;
            Channels = channels;
            Rate = rate;
            SoundLost = soundLost;
        }

        public TransitionProblem Problem { get; }

        public string Detail { get; }

        public double Seconds { get; }

        /// <summary>The sound's interleaved samples; null without any.</summary>
        public float[] Samples { get; }

        /// <summary>How many of <see cref="Samples"/> are the sound's.</summary>
        public int Count { get; }

        public int Channels { get; }

        public int Rate { get; }

        /// <summary>Whether it has a sound that cannot be read.</summary>
        public bool SoundLost { get; }
    }

    /// <summary>
    /// Finds out whether a video can be played and reads its sound by playing it once, unseen and unheard: Unity gives a
    /// video's samples only as it plays, no faster at a higher speed (measured 2026-12-31). Ticked on the main thread.
    /// </summary>
    internal sealed class VideoSoundReader : IDisposable
    {
        private const double PrepareSeconds = 10;

        // The last samples come a little after the last frame.
        private const double TailSeconds = 0.3;

        private readonly TaskCompletionSource<VideoFacts> _done = new TaskCompletionSource<VideoFacts>();
        private readonly GameObject _host;
        private readonly VideoPlayer _player;
        private AudioSampleProvider _provider;
        private float[] _samples;
        private int _count;
        private double _clock;
        private double _endedAt = -1;
        private bool _ended;

        public VideoSoundReader(string path)
        {
            _host = new GameObject("TransitionVideoReader");
            _player = _host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.isLooping = false;
            _player.renderMode = VideoRenderMode.APIOnly;
            _player.audioOutputMode = VideoAudioOutputMode.APIOnly;
            _player.errorReceived += OnError;
            _player.loopPointReached += OnEnded;
            _player.Prepare();
        }

        public Task<VideoFacts> Task => _done.Task;

        /// <param name="seconds">Since the last call.</param>
        public void Tick(double seconds)
        {
            if (_done.Task.IsCompleted)
            {
                return;
            }

            _clock += seconds;
            if (_samples != null)
            {
                Read();
            }
            else if (_player.isPrepared)
            {
                Start();
            }
            else if (_clock > PrepareSeconds)
            {
                Fail(TransitionProblem.Unreadable, "The video did not get ready.");
            }
        }

        public void Dispose()
        {
            _player.errorReceived -= OnError;
            _player.loopPointReached -= OnEnded;
            _player.Stop();
            StageObjects.Destroy(_host);
            _done.TrySetCanceled();
        }

        private void Start()
        {
            double length = _player.length;
            if (_player.width == 0 || !(length > 0))
            {
                Fail(TransitionProblem.Unreadable, $"The video has no picture ({_player.width}×{_player.height}, {length} s).");
                return;
            }

            if (length > TransitionRules.MaxVideoSeconds)
            {
                Fail(TransitionProblem.TooLong, $"The video is {length:0.#} s long.");
                return;
            }

            if (_player.audioTrackCount == 0)
            {
                Finish(soundLost: false);
                return;
            }

            try
            {
                _provider = _player.GetAudioSampleProvider(0);
            }
            catch (InvalidOperationException)
            {
                // A sound Unity cannot decode, such as Opus: the picture plays all the same.
                Finish(soundLost: true);
                return;
            }

            _samples = new float[(int)Math.Ceiling((length + 1) * _provider.sampleRate) * _provider.channelCount];
            _clock = 0;
            _player.Play();
        }

        private void Read()
        {
            int channels = _provider.channelCount;
            uint available = _provider.availableSampleFrameCount;
            if (available > 0)
            {
                using var buffer = new NativeArray<float>((int)available * channels, Allocator.Temp);
                int read = Math.Min((int)_provider.ConsumeSampleFrames(buffer) * channels, _samples.Length - _count);
                NativeArray<float>.Copy(buffer, 0, _samples, _count, read);
                _count += read;
            }

            if (_ended && _endedAt < 0)
            {
                _endedAt = _clock;
            }

            bool tail = _endedAt >= 0 && _clock >= _endedAt + TailSeconds;
            if (tail || _count == _samples.Length || _clock > (_player.length * 2) + PrepareSeconds)
            {
                Finish(soundLost: _count == 0);
            }
        }

        private void Finish(bool soundLost)
        {
            _done.TrySetResult(new VideoFacts(TransitionProblem.None, null, _player.length, _count > 0 ? _samples : null, _count, _provider?.channelCount ?? 0, (int)(_provider?.sampleRate ?? 0), soundLost));
        }

        private void Fail(TransitionProblem problem, string detail)
        {
            _done.TrySetResult(new VideoFacts(problem, detail, 0, null, 0, 0, 0, false));
        }

        private void OnEnded(VideoPlayer player)
        {
            _ended = true;
        }

        private void OnError(VideoPlayer player, string message)
        {
            Fail(TransitionProblem.Unreadable, message);
        }
    }
}
