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
        private readonly BackdropPictures _pictures;
        private readonly Func<IEnumerable<BackdropSettings>> _otherScenes;
        private readonly Dictionary<string, BackdropVideo> _videos = new Dictionary<string, BackdropVideo>();
        private readonly MeshRenderer _renderer;
        private readonly ObservableValue<BackdropState> _state;
        private readonly float _quadAspect;
        private BackdropSettings _settings;
        private BackdropProblem _problem;
        private Material _animated;
        private string _animatedId;

        /// <param name="projectDirectory">The project's folder, which keeps the Backdrops folder.</param>
        /// <param name="save">Saves the backdrop's settings with the stage's (6.3).</param>
        /// <param name="otherScenes">The backdrops of the scenes not shown, which are kept ready.</param>
        public StageBackdrop(Mesh quad, Shader screenShader, string projectDirectory, BackdropSettings saved, Action<BackdropSettings> save, Func<IEnumerable<BackdropSettings>> otherScenes, ILog log)
        {
            _folder = Path.Combine(projectDirectory ?? throw new ArgumentNullException(nameof(projectDirectory)), BackdropRules.Folder);
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _otherScenes = otherScenes ?? throw new ArgumentNullException(nameof(otherScenes));
            _log = log;
            _settings = saved?.Clone();

            _pictures = new BackdropPictures(_folder, log);
            _defaultTexture = _pictures.Get(DefaultKey);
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
            Show();
        }

        /// <summary>
        /// Deletes the copies the settings no longer name: a removed video's copy stays while the player still has it
        /// open. The folder is listed now, so a file added meanwhile is never taken for one; the deleting is off the
        /// main thread. Called once after the stage starts.
        /// </summary>
        public Task PruneAsync()
        {
            return PictureFiles.PruneAsync(_folder, names => BackdropRules.Orphans(_settings, names), _log);
        }

        public GameObject Object { get; private set; }

        public IReadOnlyObservable<BackdropState> State => _state;

        /// <summary>The material on the quad now; for tests.</summary>
        internal Material Material => _renderer != null ? _renderer.sharedMaterial : null;

        /// <summary>The pictures read; for tests.</summary>
        internal BackdropPictures Pictures => _pictures;

        private static string DefaultKey => BackdropPictures.SampleKey(BackdropRules.ImageSampleIds[0]);

        /// <summary>Shows the backdrop of another scene, which the caller saves.</summary>
        public void Show(BackdropSettings settings)
        {
            _settings = settings?.Clone();
            _problem = BackdropProblem.None;
            Show();
        }

        public async Task<CrudResult> AddFileAsync(BackdropKind kind, string path)
        {
            if (!BackdropRules.Accepts(kind, path))
            {
                return CrudResult.Fail(CrudError.Invalid, $"Not a {BackdropRules.KindId(kind)} file: {Path.GetFileName(path ?? string.Empty)}.");
            }

            CrudResult<long> size = PictureFiles.LengthOf(path);
            if (!size.Ok)
            {
                return size.WithoutValue;
            }

            long length = size.Value;
            if (length > BackdropRules.MaxBytes(kind))
            {
                SetProblem(BackdropProblem.TooLarge);
                return CrudResult.Fail(CrudError.Invalid, $"The file is {length} bytes, more than {BackdropRules.MaxBytes(kind)}.");
            }

            string copyName = BackdropRules.CopyName(kind, path, Guid.NewGuid());
            string copy = Path.Combine(_folder, copyName);
            CrudResult copied = await PictureFiles.CopyAsync(path, copy);
            if (Object == null)
            {
                // Shut down while copying.
                PictureFiles.Delete(copy, _log);
                return CrudResult.Fail(CrudError.Busy, "The stage shut down while the file was copied.");
            }

            if (!copied.Ok)
            {
                SetProblem(BackdropProblem.StorageFailed);
                return copied;
            }

            if (kind == BackdropKind.Image)
            {
                Texture2D picture = await PictureFiles.ReadAsync(copy, "StageBackdropImage");
                if (Object == null || picture == null)
                {
                    StageObjects.Destroy(picture);
                    PictureFiles.Delete(copy, _log);
                    if (Object != null)
                    {
                        SetProblem(BackdropProblem.Unreadable);
                    }

                    return CrudResult.Fail(CrudError.Invalid, "The file is not a picture Unity can read.");
                }

                _pictures.Add(BackdropPictures.FileKey(copyName), picture);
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

            // The file is let go of before it is deleted: a video keeps it open.
            if (kind == BackdropKind.Video)
            {
                StopVideo(Path.Combine(_folder, copy));
            }
            else
            {
                _pictures.Remove(BackdropPictures.FileKey(copy));
            }

            _settings = BackdropRules.WithoutFile(_settings, kind, copy);
            _save(_settings.Clone());
            PictureFiles.Delete(Path.Combine(_folder, copy), _log);
            _log?.Information($"Backdrop {BackdropRules.KindId(kind)} removed from the project.");
            _problem = BackdropProblem.None;
            Show();
            return CrudResult.Success;
        }

        public void Dispose()
        {
            foreach (string path in _videos.Keys.ToArray())
            {
                StopVideo(path);
            }

            StageObjects.Destroy(Object);
            StageObjects.Destroy(_screen);
            _pictures.Dispose();
            StageObjects.Destroy(_animated);
            Object = null;
            _animated = null;
        }

        // Puts what the settings say on the quad; what cannot be shown shows the default picture with a problem.
        private void Show()
        {
            BackdropKind kind = BackdropRules.ShownKind(_settings);
            _renderer.enabled = kind != BackdropKind.None;
            switch (kind)
            {
                case BackdropKind.None:
                    break;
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
                    ShowPicture(_pictures.Get(BackdropPictures.KeyOf(_settings)), new Vector4(1f, 1f, 0f, 0f));
                    break;
            }

            KeepReady();
            _state.Set(StateOf());
        }

        /// <summary>
        /// Keeps the pictures and videos of every scene ready and lets go of the others, so that going to a scene does not
        /// wait for its backdrop (the user's request, 2026-12-31). Called when the scenes change too.
        /// </summary>
        public void KeepReady()
        {
            BackdropSettings[] used = _otherScenes().Append(_settings).ToArray();
            var pictures = new HashSet<string>(used.Select(BackdropPictures.KeyOf).Where(key => key != null)) { DefaultKey };

            // The shown scene's picture stays while the scene shows another kind: the user may go back to it.
            string chosen = BackdropRules.CopyOf(_settings, BackdropKind.Image);
            if (chosen != null)
            {
                pictures.Add(BackdropPictures.FileKey(chosen));
            }

            _pictures.Keep(pictures);

            string shown = VideoPathOf(_settings);
            var videos = new HashSet<string>(used.Select(VideoPathOf).Where(path => path != null && File.Exists(path)));
            foreach (string gone in _videos.Keys.Where(path => !videos.Contains(path)).ToArray())
            {
                StopVideo(gone);
            }

            foreach (string path in videos.Where(path => !_videos.ContainsKey(path)))
            {
                _videos.Add(path, new BackdropVideo(Object, path, OnVideoReady, OnVideoError));
            }

            foreach (BackdropVideo video in _videos.Values)
            {
                if (video.Path == shown)
                {
                    video.Play();
                }
                else
                {
                    video.Pause();
                }
            }
        }

        // The copy the settings play; null when they show something else.
        private string VideoPathOf(BackdropSettings settings)
        {
            return BackdropRules.ShownKind(settings) == BackdropKind.Video ? Path.Combine(_folder, settings.Video) : null;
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
            Texture2D picture = _pictures.Get(BackdropPictures.KeyOf(_settings));
            if (picture == null)
            {
                Fallback(File.Exists(Path.Combine(_folder, _settings.Image)) ? BackdropProblem.Unreadable : BackdropProblem.StorageFailed);
                return;
            }

            ShowPicture(picture, BackdropRules.Cover((float)picture.width / picture.height, _quadAspect));
        }

        private void ShowVideo()
        {
            string path = VideoPathOf(_settings);
            if (!File.Exists(path))
            {
                Fallback(BackdropProblem.StorageFailed);
                return;
            }

            if (_videos.TryGetValue(path, out BackdropVideo video) && video.Failed)
            {
                // Tried again: the file may play now.
                StopVideo(path);
                video = null;
            }

            if (video != null && video.Ready)
            {
                ShowFrames(video);
                return;
            }

            // The default picture shows until the first frame is ready.
            ShowPicture(_defaultTexture, new Vector4(1f, 1f, 0f, 0f));
        }

        private void ShowFrames(BackdropVideo video)
        {
            ShowPicture(video.Texture, BackdropRules.Cover((float)video.Texture.width / video.Texture.height, _quadAspect));
        }

        private void OnVideoReady(BackdropVideo video)
        {
            _log?.Information($"Backdrop video ready: {video.Texture.width}x{video.Texture.height}, {video.Length:F1} s, looped without sound.");
            if (video.Path == VideoPathOf(_settings))
            {
                ShowFrames(video);
            }
        }

        private void OnVideoError(BackdropVideo video, string message)
        {
            _log?.Warning($"The backdrop video cannot be played: {message}");
            if (video.Path == VideoPathOf(_settings))
            {
                Fallback(BackdropProblem.Unreadable);
            }
        }

        private void StopVideo(string path)
        {
            if (!_videos.Remove(path, out BackdropVideo video))
            {
                return;
            }

            if (_screen.mainTexture == video.Texture)
            {
                _screen.mainTexture = _defaultTexture;
            }

            video.Dispose();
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
    }
}
