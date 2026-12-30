using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The backdrop behind the avatar (Stage detailed design 7.5): one of the app's pictures or moving pictures,
    /// or a picture or video the user added, on a quad the Main Camera draws under the flat videos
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
        private Texture2D _sampleTexture;
        private string _sampleId;
        private readonly MeshRenderer _renderer;
        private readonly ObservableValue<BackdropState> _state;
        private readonly float _quadAspect;
        private BackdropSettings _settings;
        private BackdropProblem _problem;
        private Texture2D _image;
        private string _imageFile;
        private BackdropVideo _video;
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
            _defaultTexture = Draw(DefaultBackdrop.Night, "StageBackdrop");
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

        /// <summary>
        /// Deletes the copies the settings no longer name: a removed video's copy stays while the player still has it
        /// open. The folder is listed now, so a file added meanwhile is never taken for one; the deleting is off the
        /// main thread. Called once after the stage starts.
        /// </summary>
        public Task PruneAsync()
        {
            IReadOnlyList<string> orphans;
            try
            {
                orphans = Directory.Exists(_folder)
                    ? BackdropRules.Orphans(_settings, Directory.EnumerateFiles(_folder).Select(Path.GetFileName).ToList())
                    : Array.Empty<string>();
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                _log?.Warning("The backdrop copies could not be listed.", exception);
                return Task.CompletedTask;
            }

            if (orphans.Count == 0)
            {
                return Task.CompletedTask;
            }

            string folder = _folder;
            ILog log = _log;
            return Task.Run(() =>
            {
                foreach (string name in orphans)
                {
                    try
                    {
                        File.Delete(Path.Combine(folder, name));
                        log?.Information($"A backdrop copy no longer used was deleted: {name}.");
                    }
                    catch (Exception exception) when (CrudResult.IsStorage(exception))
                    {
                        log?.Warning($"A backdrop copy no longer used could not be deleted; it is tried again at the next start: {name}.", exception);
                    }
                }
            });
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

            // The earlier files are kept to choose again (the user's request, 2026-12-30).
            _settings = BackdropRules.WithFile(_settings, kind, copyName, Path.GetFileName(path));
            _save(_settings.Clone());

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

        public CrudResult UseSample(BackdropKind kind, string id)
        {
            if (!BackdropRules.SampleIds(kind).Contains(id))
            {
                return CrudResult.Fail(CrudError.Invalid, $"No {BackdropRules.KindId(kind)} '{id}'.");
            }

            _settings = BackdropRules.WithSample(_settings, kind, id);
            _save(_settings.Clone());
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public CrudResult UseFile(BackdropKind kind, string copyName)
        {
            BackdropSettings next = BackdropRules.WithChosenFile(_settings, kind, copyName);
            if (next == null)
            {
                return CrudResult.Fail(CrudError.NotFound, $"No such {BackdropRules.KindId(kind)} file was added.");
            }

            _settings = next;
            _save(_settings.Clone());
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public CrudResult RemoveFile(BackdropKind kind, string copyName)
        {
            if (!BackdropRules.FilesOf(_settings, kind).Any(file => file.File == copyName))
            {
                return CrudResult.Fail(CrudError.NotFound, $"No such {BackdropRules.KindId(kind)} file was added.");
            }

            string copy = copyName;

            // The file is let go of before it is deleted: a playing video keeps it open.
            if (kind == BackdropKind.Video && _video != null && _video.Path == Path.Combine(_folder, copy))
            {
                StopVideo();
            }
            else if (kind == BackdropKind.Image && _imageFile == copy)
            {
                ReplaceImage(null, null);
            }

            _settings = BackdropRules.WithoutFile(_settings, kind, copy);
            _save(_settings.Clone());
            Delete(Path.Combine(_folder, copy));
            _log?.Information($"Backdrop {BackdropRules.KindId(kind)} removed from the project.");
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
            StageObjects.Destroy(_sampleTexture);
            StageObjects.Destroy(_image);
            StageObjects.Destroy(_animated);
            Object = null;
            _image = null;
            _sampleTexture = null;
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
                case BackdropKind.VideoSample:
                    ShowAnimated();
                    break;
                default:
                    ShowSample();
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

            if (_video != null && _video.Path == path)
            {
                return;
            }

            StopVideo();

            // The default picture shows until the first frame is ready.
            ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
            _video = new BackdropVideo(Object, path, OnVideoReady, OnVideoError);
        }

        private void OnVideoReady(BackdropVideo video)
        {
            if (video != _video)
            {
                return;
            }

            ShowPicture(video.Texture, BackdropRules.Cover((float)video.Texture.width / video.Texture.height, _quadAspect));
            _log?.Information($"Backdrop video playing: {video.Texture.width}x{video.Texture.height}, {video.Length:F1} s, looped without sound.");
        }

        private void OnVideoError(BackdropVideo video, string message)
        {
            if (video != _video)
            {
                return;
            }

            _log?.Warning($"The backdrop video cannot be played: {message}");
            StopVideo();
            Fallback(BackdropProblem.Unreadable);
        }

        private void StopVideo()
        {
            if (_video == null)
            {
                return;
            }

            if (_screen.mainTexture == _video.Texture)
            {
                _screen.mainTexture = _defaultTexture;
            }

            _video.Dispose();
            _video = null;
        }

        // The default picture is kept for falling back; another sample is drawn when chosen, one at a time.
        private void ShowSample()
        {
            string id = BackdropRules.ImageSampleOf(_settings);
            if (id == BackdropRules.ImageSampleIds[0])
            {
                ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
                return;
            }

            if (_sampleTexture == null || _sampleId != id)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                StageObjects.Destroy(_sampleTexture);
                _sampleTexture = Draw(DefaultBackdrop.Palettes(id), "StageBackdrop " + id);
                _sampleId = id;
                _log?.Information($"Backdrop sample '{id}' drawn in {watch.Elapsed.TotalMilliseconds:F0} ms.");
            }

            ShowPicture(_sampleTexture, new Vector4(1f, 1f, 0f, 0f));
        }

        private void ShowAnimated()
        {
            string id = BackdropRules.VideoSampleOf(_settings);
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
            return new BackdropState(
                BackdropRules.KindOf(_settings?.Kind),
                BackdropRules.CopyOf(_settings, BackdropKind.Image) != null ? _settings.ImageName : null,
                BackdropRules.CopyOf(_settings, BackdropKind.Video) != null ? _settings.VideoName : null,
                BackdropRules.ImageSampleOf(_settings),
                BackdropRules.VideoSampleOf(_settings),
                _problem,
                BackdropRules.FilesOf(_settings, BackdropKind.Image),
                BackdropRules.FilesOf(_settings, BackdropKind.Video),
                BackdropRules.CopyOf(_settings, BackdropKind.Image),
                BackdropRules.CopyOf(_settings, BackdropKind.Video));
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

        private static Texture2D Draw(BackdropPalette palette, string name)
        {
            var texture = new Texture2D(DefaultBackdrop.Width, DefaultBackdrop.Height, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixels32(DefaultBackdrop.Render(DefaultBackdrop.Width, DefaultBackdrop.Height, palette));
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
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
