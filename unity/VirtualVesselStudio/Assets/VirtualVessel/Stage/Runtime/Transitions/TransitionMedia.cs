using System;
using UnityEngine;
using UnityEngine.Video;
using VirtualVessel.Core.State;

namespace VirtualVessel.Stage
{
    /// <summary>The stream as it looks when the scenes change: the fade gives way from it to the next scene.</summary>
    internal sealed class StreamSnapshot : ITransitionMedia
    {
        private readonly IReadOnlyObservable<Texture> _stream;
        private RenderTexture _copy;

        public StreamSnapshot(IReadOnlyObservable<Texture> stream)
        {
            _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        }

        /// <summary>Whether there is a stream to copy.</summary>
        public bool Ready => _stream.Value != null;

        public Texture Texture => _copy;

        public bool Solid => true;

        public double Time => 0;

        public bool Ended => false;

        public void Start()
        {
            RenderTexture before = _copy;
            Texture stream = _stream.Value;

            // The stream's own format, so the copy looks exactly the same.
            _copy = new RenderTexture(stream.width, stream.height, 0, stream.graphicsFormat) { name = "TransitionSnapshot" };

            // Blit leaves its target active, and the app's whole window was black for that frame (the user's report, 2026-12-31).
            RenderTexture active = RenderTexture.active;
            Graphics.Blit(stream, _copy);
            RenderTexture.active = active;
            Release(before);
        }

        public void Stop()
        {
            Release(_copy);
            _copy = null;
        }

        private static void Release(RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                StageObjects.Destroy(texture);
            }
        }
    }

    /// <summary>A registered picture.</summary>
    internal sealed class TransitionPicture : ITransitionMedia
    {
        public TransitionPicture(Texture2D picture)
        {
            Texture = picture;
        }

        public Texture Texture { get; private set; }

        public bool Solid => false;

        public double Time => 0;

        public bool Ended => false;

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Dispose()
        {
            StageObjects.Destroy(Texture);
            Texture = null;
        }
    }

    /// <summary>
    /// A registered video, prepared so that it starts within a frame or two (32 ms for 1920×1080 at 60 fps; preparing takes
    /// 50–230 ms, 2026-12-31). Its sound is played apart (<see cref="ITransitionSounds"/>).
    /// </summary>
    internal sealed class TransitionVideo : ITransitionMedia, IDisposable
    {
        private readonly Action _started;
        private readonly Action<string> _failed;
        private VideoPlayer _player;
        private RenderTexture _texture;
        private bool _playing;

        /// <param name="host">The object the player is added to.</param>
        /// <param name="started">Called when it starts playing, to play its sound.</param>
        public TransitionVideo(GameObject host, string path, Action started, Action<string> failed)
        {
            _started = started;
            _failed = failed ?? throw new ArgumentNullException(nameof(failed));
            _player = host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.isLooping = false;
            _player.skipOnDrop = true;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.prepareCompleted += OnPrepared;
            _player.loopPointReached += OnEnded;
            _player.errorReceived += OnError;
            _player.Prepare();
        }

        /// <summary>Whether it can start now.</summary>
        public bool Ready => _texture != null && _player.isPrepared && !_playing;

        public Texture Texture => _texture;

        public bool Solid => false;

        public double Time => _playing && !Ended ? _player.time : 0;

        public bool Ended { get; private set; }

        public void Start()
        {
            Ended = false;
            _playing = true;

            // Clear until the first frame comes: the texture still has the last one of the time before.
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = _texture;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = active;
            _player.Play();
            _started?.Invoke();
        }

        public void Stop()
        {
            _playing = false;
            if (_player != null)
            {
                _player.Stop();
                _player.Prepare();
            }
        }

        public void Dispose()
        {
            if (_player != null)
            {
                _player.prepareCompleted -= OnPrepared;
                _player.loopPointReached -= OnEnded;
                _player.errorReceived -= OnError;
                _player.Stop();
                StageObjects.Destroy(_player);
                _player = null;
            }

            if (_texture != null)
            {
                _texture.Release();
                StageObjects.Destroy(_texture);
                _texture = null;
            }
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (_texture == null && player.width > 0 && player.height > 0)
            {
                _texture = new RenderTexture((int)player.width, (int)player.height, 0, RenderTextureFormat.ARGB32) { name = "TransitionVideo" };
                player.targetTexture = _texture;
            }
        }

        private void OnEnded(VideoPlayer player)
        {
            Ended = true;
        }

        private void OnError(VideoPlayer player, string message)
        {
            Ended = true;
            _failed(message);
        }
    }
}
