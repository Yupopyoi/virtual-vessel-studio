using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The backdrop behind the avatar (Stage detailed design 7.5): the default picture, a picture or video the
    /// user added, or a moving picture drawn by a shader, on a quad the Main Camera draws under the flat videos
    /// and the avatar. Added files are copied into the project's Backdrops folder, so the backdrop does not
    /// depend on where they were (system design 11.10). Owned by <see cref="StageService"/>; main thread only.
    /// </summary>
    internal sealed class StageBackdrop : IStageBackdrop, IDisposable
    {
        private const string AspectProperty = "_Aspect";

        private readonly string _folder;
        private readonly Action<BackdropSettings> _save;
        private readonly ILog _log;
        private readonly Material _screen;
        private readonly Texture2D _defaultTexture;
        private readonly MeshRenderer _renderer;
        private readonly ObservableValue<BackdropState> _state;
        private readonly float _quadAspect;
        private BackdropSettings _settings;
        private BackdropProblem _problem;
        private Texture2D _image;
        private string _imageFile;
        private VideoPlayer _player;
        private RenderTexture _videoTexture;
        private Material _animated;
        private string _animatedId;

        /// <param name="projectDirectory">The project's folder, which keeps the Backdrops folder.</param>
        /// <param name="save">Saves the backdrop's settings with the stage's (6.3).</param>
        public StageBackdrop(Mesh quad, Shader screenShader, string projectDirectory, BackdropSettings saved, Action<BackdropSettings> save, ILog log)
        {
            _folder = Path.Combine(projectDirectory ?? throw new ArgumentNullException(nameof(projectDirectory)), BackdropRules.Folder);
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _log = log;
            _settings = saved?.Clone();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            _defaultTexture = new Texture2D(DefaultBackdrop.Width, DefaultBackdrop.Height, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = "StageBackdrop",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            _defaultTexture.SetPixels32(DefaultBackdrop.Render(DefaultBackdrop.Width, DefaultBackdrop.Height));
            _defaultTexture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            _screen = new Material(screenShader) { name = "StageBackdrop", mainTexture = _defaultTexture };

            Object = new GameObject("StageBackdrop");
            Object.transform.SetPositionAndRotation(StageDefaults.BackdropPosition, Quaternion.identity);
            Vector2 size = StageDefaults.BackdropSize;
            _quadAspect = size.x / size.y;
            Object.transform.localScale = new Vector3(size.x, size.y, 1f);
            Object.AddComponent<MeshFilter>().sharedMesh = quad;
            _renderer = Object.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _screen;
            _state = new ObservableValue<BackdropState>(StateOf());
            _log?.Information($"Stage backdrop drawn in {watch.Elapsed.TotalMilliseconds:F0} ms.");
            Show();
        }

        public GameObject Object { get; private set; }

        public IReadOnlyObservable<BackdropState> State => _state;

        /// <summary>The material on the quad now; for tests.</summary>
        internal Material Material => _renderer != null ? _renderer.sharedMaterial : null;

        public async Task<CrudResult> AddFileAsync(BackdropKind kind, string path)
        {
            if (!BackdropRules.Accepts(kind, path))
            {
                return CrudResult.Fail(CrudError.Invalid, $"Not a {BackdropRules.KindId(kind)} file: {Path.GetFileName(path ?? string.Empty)}.");
            }

            long length;
            try
            {
                length = new FileInfo(path).Length;
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return CrudResult.Fail(CrudError.StorageFailed, "Reading the file failed: " + exception.Message);
            }

            if (length > BackdropRules.MaxBytes(kind))
            {
                SetProblem(BackdropProblem.TooLarge);
                return CrudResult.Fail(CrudError.Invalid, $"The file is {length} bytes, more than {BackdropRules.MaxBytes(kind)}.");
            }

            string copyName = BackdropRules.CopyName(kind, path, Guid.NewGuid());
            string copy = Path.Combine(_folder, copyName);
            CrudResult copied = await Task.Run(() => CrudResult.Run(
                () =>
                {
                    Directory.CreateDirectory(_folder);
                    File.Copy(path, copy, overwrite: false);
                },
                "Copying the backdrop file"));
            if (Object == null)
            {
                // Shut down while copying.
                Delete(copy);
                return CrudResult.Fail(CrudError.Busy, "The stage shut down while the file was copied.");
            }

            if (!copied.Ok)
            {
                SetProblem(BackdropProblem.StorageFailed);
                return copied;
            }

            if (kind == BackdropKind.Image)
            {
                Texture2D picture = await ReadImageAsync(copy);
                if (Object == null || picture == null)
                {
                    StageObjects.Destroy(picture);
                    Delete(copy);
                    if (Object != null)
                    {
                        SetProblem(BackdropProblem.Unreadable);
                    }

                    return CrudResult.Fail(CrudError.Invalid, "The file is not a picture Unity can read.");
                }

                ReplaceImage(picture, copyName);
            }

            string old = kind == BackdropKind.Image ? _settings?.Image : _settings?.Video;
            _settings = BackdropRules.WithFile(_settings, kind, copyName, Path.GetFileName(path));
            _save(_settings.Clone());
            if (BackdropRules.IsCopyName(old) && old != copyName)
            {
                Delete(Path.Combine(_folder, old));
            }

            _log?.Information($"Backdrop {BackdropRules.KindId(kind)} added: {length / 1024} KB copied to the project.");
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public CrudResult Use(BackdropKind kind)
        {
            BackdropSettings next = BackdropRules.WithKind(_settings, kind);
            if (BackdropRules.ShownKind(next) != kind)
            {
                return CrudResult.Fail(CrudError.NotFound, $"No {BackdropRules.KindId(kind)} file was added.");
            }

            _settings = next;
            _save(_settings.Clone());
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public CrudResult UseAnimated(string id)
        {
            if (!System.Linq.Enumerable.Contains(BackdropRules.AnimatedIds, id))
            {
                return CrudResult.Fail(CrudError.Invalid, $"No moving backdrop '{id}'.");
            }

            _settings = BackdropRules.WithKind(_settings, BackdropKind.Animated);
            _settings.Animated = id;
            _save(_settings.Clone());
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public void Dispose()
        {
            StopVideo();
            StageObjects.Destroy(Object);
            StageObjects.Destroy(_screen);
            StageObjects.Destroy(_defaultTexture);
            StageObjects.Destroy(_image);
            StageObjects.Destroy(_animated);
            Object = null;
            _image = null;
            _animated = null;
        }

        // Puts what the settings say on the quad; what cannot be shown shows the default picture with a problem.
        private void Show()
        {
            BackdropKind kind = BackdropRules.ShownKind(_settings);
            if (kind != BackdropKind.Video)
            {
                StopVideo();
            }

            switch (kind)
            {
                case BackdropKind.Image:
                    ShowImage();
                    break;
                case BackdropKind.Video:
                    ShowVideo();
                    break;
                case BackdropKind.Animated:
                    ShowAnimated();
                    break;
                default:
                    ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
                    break;
            }

            _state.Set(StateOf());
        }

        private void ShowPicture(Texture texture, Vector4 scaleOffset)
        {
            _screen.mainTexture = texture;
            _screen.mainTextureScale = new Vector2(scaleOffset.x, scaleOffset.y);
            _screen.mainTextureOffset = new Vector2(scaleOffset.z, scaleOffset.w);
            _renderer.sharedMaterial = _screen;
        }

        private void ShowImage()
        {
            string name = _settings.Image;
            if (_image == null || _imageFile != name)
            {
                // Read at start, or when going back to the picture; a picture is at most 64 MB.
                Texture2D picture = ReadImage(Path.Combine(_folder, name));
                if (picture == null)
                {
                    Fallback(File.Exists(Path.Combine(_folder, name)) ? BackdropProblem.Unreadable : BackdropProblem.StorageFailed);
                    return;
                }

                ReplaceImage(picture, name);
            }

            ShowPicture(_image, BackdropRules.Cover((float)_image.width / _image.height, _quadAspect));
        }

        private void ShowVideo()
        {
            string path = Path.Combine(_folder, _settings.Video);
            if (!File.Exists(path))
            {
                Fallback(BackdropProblem.StorageFailed);
                return;
            }

            if (_player != null && _player.url == path)
            {
                return;
            }

            StopVideo();

            // The default picture shows until the first frame is ready.
            ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
            _player = Object.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.isLooping = true;
            _player.skipOnDrop = true;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.prepareCompleted += OnPrepared;
            _player.errorReceived += OnVideoError;
            _player.Prepare();
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (player != _player || player.width == 0 || player.height == 0)
            {
                return;
            }

            _videoTexture = new RenderTexture((int)player.width, (int)player.height, 0, RenderTextureFormat.ARGB32) { name = "StageBackdropVideo" };
            player.targetTexture = _videoTexture;
            ShowPicture(_videoTexture, BackdropRules.Cover((float)player.width / player.height, _quadAspect));
            player.Play();
            _log?.Information($"Backdrop video playing: {player.width}x{player.height}, {player.length:F1} s, looped without sound.");
        }

        private void OnVideoError(VideoPlayer player, string message)
        {
            if (player != _player)
            {
                return;
            }

            _log?.Warning($"The backdrop video cannot be played: {message}");
            StopVideo();
            Fallback(BackdropProblem.Unreadable);
        }

        private void StopVideo()
        {
            if (_player != null)
            {
                _player.prepareCompleted -= OnPrepared;
                _player.errorReceived -= OnVideoError;
                _player.Stop();
                StageObjects.Destroy(_player);
                _player = null;
            }

            if (_videoTexture != null)
            {
                if (_screen.mainTexture == _videoTexture)
                {
                    _screen.mainTexture = _defaultTexture;
                }

                _videoTexture.Release();
                StageObjects.Destroy(_videoTexture);
                _videoTexture = null;
            }
        }

        private void ShowAnimated()
        {
            string id = BackdropRules.AnimatedIdOrFirst(_settings.Animated);
            if (_animated == null || _animatedId != id)
            {
                Shader shader = Resources.Load<Shader>(BackdropRules.ShaderPathOf(id));
                if (shader == null)
                {
                    _log?.Warning($"The shader of the moving backdrop '{id}' is missing from Resources.");
                    Fallback(BackdropProblem.Unreadable);
                    return;
                }

                StageObjects.Destroy(_animated);
                _animated = new Material(shader) { name = "StageBackdrop " + id };
                _animated.SetFloat(AspectProperty, _quadAspect);
                _animatedId = id;
            }

            _renderer.sharedMaterial = _animated;
        }

        private void Fallback(BackdropProblem problem)
        {
            _problem = problem;
            ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
            _state.Set(StateOf());
        }

        private void SetProblem(BackdropProblem problem)
        {
            _problem = problem;
            _state.Set(StateOf());
        }

        private BackdropState StateOf()
        {
            return new BackdropState(BackdropRules.KindOf(_settings?.Kind), _settings?.ImageName, _settings?.VideoName, BackdropRules.AnimatedIdOrFirst(_settings?.Animated), _problem);
        }

        private void ReplaceImage(Texture2D picture, string name)
        {
            if (_image != picture)
            {
                StageObjects.Destroy(_image);
            }

            _image = picture;
            _imageFile = name;
        }

        private static async Task<Texture2D> ReadImageAsync(string path)
        {
            byte[] bytes;
            try
            {
                bytes = await Task.Run(() => File.ReadAllBytes(path));
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return null;
            }

            return Decode(bytes);
        }

        private static Texture2D ReadImage(string path)
        {
            try
            {
                return Decode(File.ReadAllBytes(path));
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return null;
            }
        }

        // Decoding needs the main thread; mipmaps keep a large picture smooth when drawn smaller.
        private static Texture2D Decode(byte[] bytes)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = "StageBackdropImage",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            if (!picture.LoadImage(bytes, markNonReadable: true))
            {
                StageObjects.Destroy(picture);
                return null;
            }

            return picture;
        }

        private void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                // A copy left behind takes space but changes nothing shown.
                _log?.Warning($"A backdrop copy could not be deleted: {Path.GetFileName(path)}.", exception);
            }
        }
    }
}
