using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.UI.Mascot;

namespace VirtualVessel.Video.Mascot
{
    /// <summary>What the mascot shows: where the avatar stands and how tall it is; null without an avatar.</summary>
    public readonly struct MascotSubject
    {
        public MascotSubject(Pose spawn, float height)
        {
            Spawn = spawn;
            Height = height;
        }

        public Pose Spawn { get; }

        public float Height { get; }
    }

    /// <summary>
    /// The desktop mascot (desktop mascot design): a Mascot Camera draws only the avatar's layer, on a clear
    /// background, into a small render texture, which is read back and shown by the native layered window
    /// (native/mascot). It is another output beside the stream: the stream's render target, and so streaming
    /// and recording, go on unchanged (system design 10.5). Main thread only.
    /// </summary>
    public sealed class DesktopMascotService : IApplicationService, IDesktopMascot
    {
        public const string ServiceName = "DesktopMascot";

        private readonly IStreamOutput _video;
        private readonly Func<MascotSubject?> _subject;
        private readonly IFrameLoop _frameLoop;
        private readonly ILog _log;
        private readonly ObservableValue<bool> _active = new ObservableValue<bool>(false);

        private IntPtr _window;
        private IDisposable _tick;
        private GameObject _cameraObject;
        private Camera _camera;
        private RenderTexture _target;
        private bool _readbackPending;
        private int _generation;
        private int _sizeIndex = DesktopMascotMath.DefaultSizeIndex;
        private bool _topmost = true;

        // Where the window was last, kept while the application runs so it comes back to the same place.
        private Vector2Int? _position;

        /// <param name="subject">Where the avatar stands and its height, asked every frame; null hides it.</param>
        public DesktopMascotService(IStreamOutput video, Func<MascotSubject?> subject, IFrameLoop frameLoop, ILog log)
        {
            _video = video ?? throw new ArgumentNullException(nameof(video));
            _subject = subject ?? throw new ArgumentNullException(nameof(subject));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _log = log;
            Available = MascotNative.IsAvailable();
        }

        public string Name => ServiceName;

        public bool Available { get; }

        public IReadOnlyObservable<bool> Active => _active;

        /// <summary>What the Mascot Camera draws into, for tests; null while the mascot is not out.</summary>
        internal RenderTexture Target => _target;

        /// <summary>The native window's place and size, for tests; null while the mascot is not out.</summary>
        internal RectInt? Bounds => _window != IntPtr.Zero && MascotNative.vv_mascot_bounds(_window, out int x, out int y, out int width, out int height) == MascotNative.Ok
            ? new RectInt(x, y, width, height)
            : (RectInt?)null;

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            if (!Available)
            {
                _log?.Information("The desktop mascot is not available: its plugin is missing.");
            }

            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            Leave();
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Leave();
        }

        public bool Enter(MascotLabels labels)
        {
            if (_window != IntPtr.Zero || !Available || _video.AvatarLayer < 0)
            {
                return false;
            }

            (int width, int height) = DesktopMascotMath.WindowSize(_sizeIndex);
            Vector2Int position = _position ?? DesktopMascotMath.StartPosition(Display.main.systemWidth, Display.main.systemHeight, width, height);
            var native = new MascotNative.Labels
            {
                Leave = labels.Leave,
                Topmost = labels.Topmost,
                Larger = labels.Larger,
                Smaller = labels.Smaller,
                Tooltip = labels.Tooltip,
            };
            int result = MascotNative.vv_mascot_open(ref native, position.x, position.y, width, height, _topmost ? 1 : 0, out _window);
            if (result != MascotNative.Ok)
            {
                _window = IntPtr.Zero;
                _log?.Warning($"The desktop mascot's window could not open (vv_mascot_open returned {result}).");
                return false;
            }

            CreateCamera(width, height);
            _tick = _frameLoop.Register(Tick);
            ShowHost(false);
            _active.Value = true;
            _log?.Information($"The desktop mascot is out, {width}×{height} at {position}.");
            return true;
        }

        public void Leave()
        {
            if (_window == IntPtr.Zero)
            {
                return;
            }

            _generation++;
            _tick?.Dispose();
            _tick = null;
            if (MascotNative.vv_mascot_bounds(_window, out int x, out int y, out _, out _) == MascotNative.Ok)
            {
                _position = new Vector2Int(x, y);
            }

            MascotNative.vv_mascot_close(_window);
            _window = IntPtr.Zero;
            DestroyCamera();
            ShowHost(true);
            _active.Value = false;
            _log?.Information("The desktop mascot went back to the application's window.");
        }

        private void Tick()
        {
            while (_window != IntPtr.Zero && MascotNative.vv_mascot_poll(_window, out int command) == 1)
            {
                Handle(command);
            }

            if (_window == IntPtr.Zero)
            {
                return;
            }

            MascotSubject? subject = _subject();
            _camera.enabled = subject.HasValue;
            if (!subject.HasValue)
            {
                return;
            }

            (Vector3 position, Quaternion rotation, float size) = DesktopMascotMath.Framing(subject.Value.Spawn, subject.Value.Height);
            _camera.transform.SetPositionAndRotation(position, rotation);
            _camera.orthographicSize = size;

            // One readback at a time: a slow GPU drops frames instead of queueing them.
            if (!_readbackPending)
            {
                _readbackPending = true;
                int generation = _generation;
                AsyncGPUReadback.Request(_target, 0, TextureFormat.RGBA32, request => OnReadback(request, generation));
            }
        }

        private unsafe void OnReadback(AsyncGPUReadbackRequest request, int generation)
        {
            _readbackPending = false;
            if (generation != _generation || _window == IntPtr.Zero || request.hasError)
            {
                return;
            }

            NativeArray<byte> pixels = request.GetData<byte>();
            MascotNative.vv_mascot_submit(_window, (byte*)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(pixels), request.width, request.height, 1);
        }

        private void Handle(int command)
        {
            switch (command)
            {
                case MascotNative.CommandLeave:
                    Leave();
                    break;
                case MascotNative.CommandTopmost:
                    _topmost = !_topmost;
                    MascotNative.vv_mascot_set_topmost(_window, _topmost ? 1 : 0);
                    break;
                case MascotNative.CommandLarger:
                case MascotNative.CommandSmaller:
                    int next = DesktopMascotMath.Step(_sizeIndex, command == MascotNative.CommandLarger ? 1 : -1);
                    if (next != _sizeIndex)
                    {
                        _sizeIndex = next;
                        (int width, int height) = DesktopMascotMath.WindowSize(next);
                        _generation++;
                        _readbackPending = false;
                        DestroyCamera();
                        CreateCamera(width, height);
                    }

                    break;
            }
        }

        private void CreateCamera(int width, int height)
        {
            // sRGB, as the stream's target: the project renders in linear color. The alpha channel carries the
            // avatar's shape to the window.
            _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "MascotTarget" };
            _target.Create();
            _cameraObject = new GameObject("MascotCamera");
            UnityEngine.Object.DontDestroyOnLoad(_cameraObject);
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.cullingMask = 1 << _video.AvatarLayer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 20f;
            _camera.targetTexture = _target;

            // Post-processing writes opaque alpha, which would fill the window's background.
            UniversalAdditionalCameraData data = _camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        private void DestroyCamera()
        {
            if (_cameraObject != null)
            {
                UnityEngine.Object.Destroy(_cameraObject);
            }

            if (_target != null)
            {
                _target.Release();
                UnityEngine.Object.Destroy(_target);
            }

            _cameraObject = null;
            _camera = null;
            _target = null;
        }

        // The Editor's own window is not hidden, so the mascot can be tried there beside it.
        private void ShowHost(bool show)
        {
#if !UNITY_EDITOR
            if (MascotNative.vv_mascot_show_host(show ? 1 : 0) != MascotNative.Ok)
            {
                _log?.Warning($"The application's window could not be {(show ? "shown" : "hidden")}.");
            }
#endif
        }
    }
}
