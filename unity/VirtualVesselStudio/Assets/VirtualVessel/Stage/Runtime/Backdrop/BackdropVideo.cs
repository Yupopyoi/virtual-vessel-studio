using System;
using UnityEngine;
using UnityEngine.Video;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// A video file played on the backdrop (Stage detailed design 7.5): looped, without sound, into a texture sized
    /// to the video once it is ready. Owned by <see cref="StageBackdrop"/>; main thread only.
    /// </summary>
    internal sealed class BackdropVideo : IDisposable
    {
        private readonly Action<BackdropVideo> _ready;
        private readonly Action<BackdropVideo, string> _failed;
        private VideoPlayer _player;

        /// <param name="host">The object the player is added to; it goes with it.</param>
        /// <param name="ready">Called once the first frames are ready and <see cref="Texture"/> is set.</param>
        /// <param name="failed">Called when the file cannot be played.</param>
        public BackdropVideo(GameObject host, string path, Action<BackdropVideo> ready, Action<BackdropVideo, string> failed)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            _ready = ready ?? throw new ArgumentNullException(nameof(ready));
            _failed = failed ?? throw new ArgumentNullException(nameof(failed));
            _player = host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.isLooping = true;
            _player.skipOnDrop = true;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.prepareCompleted += OnPrepared;
            _player.errorReceived += OnError;
            _player.Prepare();
        }

        /// <summary>The copy being played.</summary>
        public string Path { get; }

        /// <summary>The frames; null until the video is ready.</summary>
        public RenderTexture Texture { get; private set; }

        /// <summary>The video's length in seconds.</summary>
        public double Length => _player != null ? _player.length : 0d;

        public void Dispose()
        {
            if (_player != null)
            {
                _player.prepareCompleted -= OnPrepared;
                _player.errorReceived -= OnError;
                _player.Stop();
                StageObjects.Destroy(_player);
                _player = null;
            }

            if (Texture != null)
            {
                Texture.Release();
                StageObjects.Destroy(Texture);
                Texture = null;
            }
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (player != _player || player.width == 0 || player.height == 0)
            {
                return;
            }

            Texture = new RenderTexture((int)player.width, (int)player.height, 0, RenderTextureFormat.ARGB32) { name = "StageBackdropVideo" };
            player.targetTexture = Texture;
            player.Play();
            _ready(this);
        }

        private void OnError(VideoPlayer player, string message)
        {
            if (player == _player)
            {
                _failed(this, message);
            }
        }
    }
}
