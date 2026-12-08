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
using VirtualVessel.ProjectData.Config;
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
        private readonly ConfigSaveScheduler<MascotSettings> _saves;

        // The place, size, and always-on-top the window comes back with; saved as they change.
        private MascotSettings _settings;

        /// <param name="subject">Where the avatar stands and its height, asked every frame; null hides it.</param>
        /// <param name="saves">Where changes to <paramref name="settings"/> go; null to save nothing, as in tests.</param>
        public DesktopMascotService(
            IStreamOutput video,
            Func<MascotSubject?> subject,
            IFrameLoop frameLoop,
            MascotSettings settings,
            ConfigSaveScheduler<MascotSettings> saves,
            ILog log)
        {
            _video = video ?? throw new ArgumentNullException(nameof(video));
            _subject = subject ?? throw new ArgumentNullException(nameof(subject));
            _frameLoop = frameLoop ?? throw new ArgumentNullException(nameof(frameLoop));
            _settings = settings?.Clone() ?? new MascotSettings();
            _saves = saves;
            _log = log;
            Available = MascotNative.IsAvailable();
        }

        /// <summary>The settings the window comes back with, for tests.</summary>
        internal MascotSettings Settings => _settings.Clone();

        /// <summary>Creates the store of mascot-settings.json in <paramref name="directory"/>, the application's settings folder.</summary>
        public static ConfigFileStore<MascotSettings> CreateStore(string directory, VirtualVessel.Core.Time.ISystemClock clock)
        {
            return new ConfigFileStore<MascotSettings>(directory, MascotSettings.FileName, MascotSettings.SchemaVersion, () => new MascotSettings(), clock);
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

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            Leave();
            if (_saves != null)
            {
                await _saves.FlushAsync().ConfigureAwait(false);
            }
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

            // A place saved on a monitor that is gone is dropped, and the window starts at the bottom right.
            _settings = MascotSettings.Usable(_settings, MascotNative.VirtualScreen());
            (int width, int height) = DesktopMascotMath.WindowSize(_settings.SizeIndex());
            Vector2Int position = _settings.X is int x && _settings.Y is int y
                ? new Vector2Int(x, y)
                : DesktopMascotMath.StartPosition(Display.main.systemWidth, Display.main.systemHeight, width, height);
            var native = new MascotNative.Labels
            {
                Leave = labels.Leave,
                Topmost = labels.Topmost,
                Larger = labels.Larger,
                Smaller = labels.Smaller,
                Tooltip = labels.Tooltip,
            };
            int result = MascotNative.vv_mascot_open(ref native, position.x, position.y, width, height, _settings.Topmost ? 1 : 0, out _window);
            if (result != MascotNative.Ok)
            {
                _window = IntPtr.Zero;
                _log?.Warning($"The desktop mascot's window could not open (vv_mascot_open returned {result}).");
                return false;
            }

            CreateCamera(width, height);
            ShowResizable();
            _tick = _frameLoop.Register(Tick);

            // Closing the Editor during Play quits Unity without the application's shutdown (user's report,
            // 2026-12-01); the mascot must go then too.
            UnityEngine.Application.quitting += Leave;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.quitting += Leave;
#endif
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
            UnityEngine.Application.quitting -= Leave;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.quitting -= Leave;
#endif
            _tick = null;
            try
            {
                KeepPlace();

                // The frame loop stops ticking the saves; what waits is written now.
                if (_saves != null && _saves.Pending)
                {
                    _ = _saves.FlushAsync();
                }
            }
            finally
            {
                // Whatever failed above, the window must not stay on the desktop, and the application's window
                // must come back.
                MascotNative.vv_mascot_close(_window);
                _window = IntPtr.Zero;
                DestroyCamera();
                ShowHost(true);
                _active.Value = false;
            }

            _log?.Information("The desktop mascot went back to the application's window.");
        }

        private void Tick()
        {
            _saves?.Tick();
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
                    Save(s => s.Topmost = !s.Topmost);
                    MascotNative.vv_mascot_set_topmost(_window, _settings.Topmost ? 1 : 0);
                    break;
                case MascotNative.CommandMoved:
                    KeepPlace();
                    break;
                case MascotNative.CommandLarger:
                case MascotNative.CommandSmaller:
                    int next = DesktopMascotMath.Step(_settings.SizeIndex(), command == MascotNative.CommandLarger ? 1 : -1);
                    if (next != _settings.SizeIndex())
                    {
                        Save(s => s.Height = DesktopMascotMath.Heights[next]);
                        ShowResizable();
                        (int width, int height) = DesktopMascotMath.WindowSize(next);
                        _generation++;
                        _readbackPending = false;
                        DestroyCamera();
                        CreateCamera(width, height);
                    }

                    break;
            }
        }

        // The window's place now, saved; the native window keeps it up to date as the user drags. A resize moves
        // the window too (its feet stay), which the next drag or leaving saves.
        private void KeepPlace()
        {
            if (MascotNative.vv_mascot_bounds(_window, out int x, out int y, out _, out _) == MascotNative.Ok
                && (_settings.X != x || _settings.Y != y))
            {
                Save(s =>
                {
                    s.X = x;
                    s.Y = y;
                });
            }
        }

        // The menu grays out "larger" at the largest size and "smaller" at the smallest.
        private void ShowResizable()
        {
            (bool canGrow, bool canShrink) = DesktopMascotMath.CanResize(_settings.SizeIndex());
            MascotNative.vv_mascot_set_resizable(_window, canGrow ? 1 : 0, canShrink ? 1 : 0);
        }

        private void Save(Action<MascotSettings> change)
        {
            MascotSettings next = _settings.Clone();
            change(next);
            _settings = next;
            _saves?.Changed(next.Clone());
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
