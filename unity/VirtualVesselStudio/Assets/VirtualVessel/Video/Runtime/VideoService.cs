using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;

namespace VirtualVessel.Video
{
    /// <summary>
    /// Makes the stream video: the persistent Main Camera renders into the Stream Render Target, with a
    /// screen camera on its camera stack drawing the flat video layer, an avatar camera drawing the avatar over
    /// it, and a second screen camera drawing the flat videos in front of the avatar (video detailed design 7). An Optional application service: without it
    /// there is no preview, and everything else runs.
    /// </summary>
    public sealed class VideoService : IApplicationService, IStreamOutput, IStreamScreenLayer, IAvatarCamera
    {
        public const string ServiceName = "Video";

        /// <summary>The Unity layer of the flat video layer, defined in the project's tags and layers.</summary>
        public const string ScreenLayerName = "StreamScreens";

        /// <summary>The Unity layer of avatars, defined in the project's tags and layers.</summary>
        public const string AvatarLayerName = "Avatar";

        /// <summary>The Avatar Camera's clip planes while it follows an avatar frame (video detailed design 7.6).</summary>
        public const float FramingNear = 0.05f;
        public const float FramingFar = 20f;

        private readonly VideoSettings _settings;
        private readonly Camera _mainCamera;
        private readonly IFrameLoop _frameLoop;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly ObservableValue<Texture> _video = new ObservableValue<Texture>(null);
        private readonly ObservableValue<PreviewStats> _stats = new ObservableValue<PreviewStats>(default);
        private readonly PerfTimer _frameInterval;
        private readonly PerfCounter _frames;
        private RenderTexture _target;
        private GameObject _windowCameraObject;
        private Camera _screenCamera;
        private Camera _frontScreenCamera;
        private Camera _avatarCamera;
        private GameObject _root;
        private IDisposable _tick;
        private StreamFrameMeter _meter;
        private long _lastFrame;
        private int _layer = -1;
        private int _avatarLayer = -1;
        private AvatarFraming? _framing;
        private float? _avatarDepth;

        // What the scene's camera had, given back at shutdown.
        private int _originalCullingMask;
        private CameraClearFlags _originalClearFlags;
        private Color _originalBackground;
        private Vector3 _originalPosition;
        private float _originalFieldOfView;
        private bool _avatarShown = true;
        private int _originalQualityLevel = -1;

        public VideoService(VideoSettings settings, Camera mainCamera, IFrameLoop frameLoop, IMonotonicClock clock, IPerformanceMetrics metrics, ILog log)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _mainCamera = mainCamera != null ? mainCamera : throw new ArgumentNullException(nameof(mainCamera));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _frameInterval = metrics?.Timer("Video", "FrameInterval");
            _frames = metrics?.Counter("Video", "Frames");
            Size = new VideoSize(settings.Width, settings.Height);
            Preview = new StreamPreviewSource(_video, _stats);
        }

        public string Name => ServiceName;

        public IReadOnlyObservable<Texture> Video => _video;

        public VideoSize Size { get; }

        public IStreamScreenLayer Screens => this;

        public Transform Root => _root != null ? _root.transform : null;

        public int Layer => _layer;

        public int AvatarLayer => _avatarLayer;

        public StreamCameraPose? Camera => _target != null && _mainCamera != null
            ? new StreamCameraPose(_mainCamera.transform.position, _mainCamera.transform.rotation, _mainCamera.fieldOfView, Size.Aspect)
            : (StreamCameraPose?)null;

        /// <summary>For the UI's stream preview: the same texture that is streamed (system design 10.6).</summary>
        public IStreamPreviewSource Preview { get; }

        /// <summary>The camera that keeps the window drawn so the UI shows; for tests.</summary>
        internal Camera WindowCamera => _windowCameraObject != null ? _windowCameraObject.GetComponent<Camera>() : null;

        /// <summary>The camera that draws avatars; for tests.</summary>
        internal Camera AvatarCamera => _avatarCamera;

        /// <summary>The camera of the flat videos behind the avatar; for tests.</summary>
        internal Camera ScreenCamera => _screenCamera;

        /// <summary>The camera of the flat videos in front of the avatar, off while there are none; for tests.</summary>
        internal Camera FrontScreenCamera => _frontScreenCamera;

        public void SetAvatarDepth(float? z)
        {
            if (z != _avatarDepth)
            {
                _avatarDepth = z;
                SplitScreens();
            }
        }

        public void SetFraming(AvatarFraming? framing)
        {
            _framing = framing;
            if (_avatarCamera != null)
            {
                ShootAvatar(_mainCamera, _avatarCamera, framing);
            }
        }

        public void SetShown(bool shown)
        {
            _avatarShown = shown;
            if (_avatarCamera != null)
            {
                // URP leaves a disabled overlay camera out of the stack.
                _avatarCamera.enabled = shown;
            }
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            _layer = RequireLayer(ScreenLayerName);
            _avatarLayer = RequireLayer(AvatarLayerName);
            if (Size.Width <= 0 || Size.Height <= 0)
            {
                throw new InvalidOperationException($"The stream size {Size} is not valid.");
            }

            // sRGB: the project renders in linear color, and a linear target would look washed out in the preview.
            _target = new RenderTexture(Size.Width, Size.Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "StreamRenderTarget" };
            _target.Create();

            ApplyQualityLevel();
            UniversalAdditionalCameraData mainData = TakeMainCamera();
            _screenCamera = CreateScreenCamera("StreamScreenCamera");
            _frontScreenCamera = CreateScreenCamera("StreamFrontScreenCamera");
            SplitScreens();
            mainData.cameraStack.Add(_screenCamera);
            mainData.cameraStack.Add(CreateAvatarCamera());
            mainData.cameraStack.Add(_frontScreenCamera);
            CreateWindowCamera();

            _root = new GameObject("StreamScreens") { layer = _layer };
            (Vector3 position, Vector3 scale) = ScreenLayerMath.RootPlacement(Size.Aspect);
            _root.transform.SetPositionAndRotation(position, Quaternion.identity);
            _root.transform.localScale = scale;

            UnityEngine.Application.targetFrameRate = _settings.TargetFrameRate;
            QualitySettings.vSyncCount = 0;
            _video.Value = _target;
            _meter = StreamFrameMeter.Start(_clock.GetTimestamp());
            _stats.Value = new PreviewStats(0, _settings.TargetFrameRate, Size.Width, Size.Height, null);
            _tick = _frameLoop.Register(Tick);
            _log?.Information($"Video started: {Size} at {_settings.TargetFrameRate} fps, quality level '{QualitySettings.names[QualitySettings.GetQualityLevel()]}', color space {QualitySettings.activeColorSpace}, target {_target.format} sRGB.");
            return Task.CompletedTask;
        }

        // The level is switched, not the pipeline asset edited: a change to the asset during Play in the Editor would be
        // saved into the project. What the project had is given back when Video stops.
        private void ApplyQualityLevel()
        {
            if (string.IsNullOrEmpty(_settings.QualityLevel))
            {
                return;
            }

            int index = Array.IndexOf(QualitySettings.names, _settings.QualityLevel);
            if (index < 0)
            {
                _log?.Warning($"The quality level '{_settings.QualityLevel}' is missing from the project's quality settings; the video is drawn at '{QualitySettings.names[QualitySettings.GetQualityLevel()]}'.");
                return;
            }

            int current = QualitySettings.GetQualityLevel();
            if (current != index)
            {
                _originalQualityLevel = current;
                QualitySettings.SetQualityLevel(index, true);
            }
        }

        private static int RequireLayer(string name)
        {
            int layer = LayerMask.NameToLayer(name);
            if (layer < 0)
            {
                throw new InvalidOperationException($"The layer '{name}' is missing from the project's tags and layers.");
            }

            return layer;
        }

        // The Main Camera draws the stage into the stream target, leaving the flat videos' and avatars' layers to their
        // cameras; what it had is kept, to give back when Video stops.
        private UniversalAdditionalCameraData TakeMainCamera()
        {
            _originalCullingMask = _mainCamera.cullingMask;
            _originalClearFlags = _mainCamera.clearFlags;
            _originalBackground = _mainCamera.backgroundColor;
            _originalPosition = _mainCamera.transform.position;
            _originalFieldOfView = _mainCamera.fieldOfView;
            _mainCamera.targetTexture = _target;
            _mainCamera.cullingMask &= ~((1 << _layer) | (1 << _avatarLayer));
            if (_settings.CameraPosition is Vector3 cameraPosition)
            {
                _mainCamera.transform.position = cameraPosition;
            }

            if (_settings.CameraFieldOfView is float fieldOfView)
            {
                _mainCamera.fieldOfView = fieldOfView;
            }

            _mainCamera.clearFlags = CameraClearFlags.SolidColor;
            _mainCamera.backgroundColor = _settings.BackgroundColor;
            UniversalAdditionalCameraData mainData = _mainCamera.GetUniversalAdditionalCameraData();
            mainData.renderType = CameraRenderType.Base;
            return mainData;
        }

        // The screen cameras stay at the origin, not under the Main Camera, so flat videos keep their place when the
        // Main Camera moves (video detailed design 7.2).
        private Camera CreateScreenCamera(string name)
        {
            Camera camera = new GameObject(name).AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = ScreenLayerMath.OrthographicSize;

            // An overlay camera takes the window's shape, not the target's. Once the window kept the taskbar it was no
            // longer 16:9, and the flat videos were drawn narrower than their frames (the user's report, 2026-11-15).
            camera.aspect = Size.Aspect;
            camera.nearClipPlane = ScreenLayerMath.Near;
            camera.farClipPlane = ScreenLayerMath.Far;
            camera.cullingMask = 1 << _layer;
            camera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            return camera;
        }

        // Both screen cameras see the same layer, one from the avatar's place on, the other up to it, so a video changes
        // sides by its depth alone. URP leaves the disabled camera out of the stack: without a video in front of the
        // avatar, nothing more is drawn than before.
        private void SplitScreens()
        {
            if (_screenCamera == null || _frontScreenCamera == null)
            {
                return;
            }

            (float behindNear, float? frontFar) = ScreenLayerMath.Split(_avatarDepth);
            _screenCamera.nearClipPlane = behindNear;
            _frontScreenCamera.farClipPlane = frontFar ?? ScreenLayerMath.Far;
            _frontScreenCamera.enabled = frontFar.HasValue;
        }

        // The avatar camera rides on the Main Camera, so the avatar is seen from where the stage is, but drawn after the
        // flat videos behind it. An overlay camera clears depth by default (URP sets it only in the
        // inspector), so the stage's depth never hides the avatar (video detailed design 7.2).
        private Camera CreateAvatarCamera()
        {
            var avatarCameraObject = new GameObject("AvatarCamera");
            avatarCameraObject.transform.SetParent(_mainCamera.transform, false);
            _avatarCamera = avatarCameraObject.AddComponent<Camera>();
            _avatarCamera.cullingMask = 1 << _avatarLayer;
            _avatarCamera.aspect = Size.Aspect;
            _avatarCamera.enabled = _avatarShown;
            ShootAvatar(_mainCamera, _avatarCamera, _framing);
            _avatarCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
            return _avatarCamera;
        }

        // The Main Camera now draws into the stream target, so nothing would draw the window and the UI, which is drawn
        // on top of the window, would not show. This camera only clears it.
        private void CreateWindowCamera()
        {
            _windowCameraObject = new GameObject("WindowCamera");
            Camera windowCamera = _windowCameraObject.AddComponent<Camera>();
            windowCamera.cullingMask = 0;
            windowCamera.clearFlags = CameraClearFlags.SolidColor;
            windowCamera.backgroundColor = Color.black;
            windowCamera.depth = _mainCamera.depth + 1;
            windowCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Base;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            Release();
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Release();
        }

        private void Tick()
        {
            if (_mainCamera == null)
            {
                // The scene's camera went away: nothing more is drawn into the target.
                _log?.Error("The Main Camera was destroyed; the stream video stops.");
                Release();
                return;
            }

            if (_avatarCamera != null)
            {
                ShootAvatar(_mainCamera, _avatarCamera, _framing);
            }

            long now = _clock.GetTimestamp();
            _frames?.Increment();
            if (_lastFrame != 0)
            {
                _frameInterval?.Record(_clock.GetElapsed(_lastFrame, now));
            }

            _lastFrame = now;
            _meter = _meter.Next(now, _clock.Frequency);
            if (_meter.Completed is double rate)
            {
                _stats.Value = new PreviewStats(rate, _settings.TargetFrameRate, Size.Width, Size.Height, null);
            }
        }

        private void Release()
        {
            _tick?.Dispose();
            _tick = null;
            _video.Value = null;
            if (_mainCamera != null && _target != null)
            {
                _mainCamera.targetTexture = null;
                _mainCamera.cullingMask = _originalCullingMask;
                _mainCamera.clearFlags = _originalClearFlags;
                _mainCamera.backgroundColor = _originalBackground;
                _mainCamera.transform.position = _originalPosition;
                _mainCamera.fieldOfView = _originalFieldOfView;
                List<Camera> stack = _mainCamera.GetUniversalAdditionalCameraData().cameraStack;
                stack.RemoveAll(camera => camera == _screenCamera || camera == _avatarCamera || camera == _frontScreenCamera);
            }

            if (_avatarCamera != null)
            {
                DestroyObject(_avatarCamera.gameObject);
            }

            _avatarCamera = null;

            DestroyObject(_root);
            DestroyObject(_screenCamera != null ? _screenCamera.gameObject : null);
            DestroyObject(_frontScreenCamera != null ? _frontScreenCamera.gameObject : null);
            DestroyObject(_windowCameraObject);
            _windowCameraObject = null;
            _root = null;
            _screenCamera = null;
            _frontScreenCamera = null;
            if (_target != null)
            {
                _target.Release();
                DestroyObject(_target);
                _target = null;
            }

            if (_originalQualityLevel >= 0)
            {
                QualitySettings.SetQualityLevel(_originalQualityLevel, true);
                _originalQualityLevel = -1;
            }
        }

        // Set every frame: with a framing, the Main Camera may have moved under the Avatar Camera, its parent; without
        // one, the Avatar Camera follows the Main Camera's field of view and clip planes.
        private static void ShootAvatar(Camera main, Camera avatar, AvatarFraming? framing)
        {
            if (framing is AvatarFraming shot)
            {
                avatar.transform.SetPositionAndRotation(shot.Position, shot.Rotation);
                avatar.nearClipPlane = FramingNear;
                avatar.farClipPlane = FramingFar;
                avatar.projectionMatrix = shot.Projection(FramingNear, FramingFar);
                return;
            }

            avatar.transform.localPosition = Vector3.zero;
            avatar.transform.localRotation = Quaternion.identity;
            avatar.ResetProjectionMatrix();
            avatar.fieldOfView = main.fieldOfView;
            avatar.nearClipPlane = main.nearClipPlane;
            avatar.farClipPlane = main.farClipPlane;
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value == null)
            {
                return;
            }

            if (UnityEngine.Application.isPlaying)
            {
                UnityEngine.Object.Destroy(value);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
