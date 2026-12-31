using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Capture;
using VirtualVessel.Core.Errors;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// One capture source on the stream screen (Stage detailed design 6.1): its quad on the flat video
    /// layer, and the placement editor's view of it. Main thread only.
    /// </summary>
    internal sealed class CaptureScreen : IFrameSource, IDisposable
    {
        /// <summary>The message key for a placement Stage cannot use.</summary>
        public const string InvalidPlacementKey = "stage.placement.invalid";

        private readonly IVideoCaptureSource _source;
        private readonly ObservableValue<FrameLayout> _layout;
        private readonly ObservableValue<bool> _visible = new ObservableValue<bool>(false);
        private readonly IReadOnlyObservable<string> _noName = new ObservableValue<string>(string.Empty);
        private readonly Action<CaptureScreen> _committed;
        private readonly StreamQuad _quad;
        private readonly IDisposable _texture;
        private readonly ObservableValue<bool> _inUse;
        private readonly IDisposable _state;

        public CaptureScreen(IVideoCaptureSource source, FrameLayout layout, IStreamScreenLayer layer, Mesh mesh, Shader shader, Action<CaptureScreen> committed)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _layout = new ObservableValue<FrameLayout>(layout);
            _committed = committed;

            _quad = new StreamQuad(source.Id, layer, mesh, shader);
            Apply(layout);
            ShowVideo(source.Texture.Value);
            _texture = source.Texture.Subscribe(ShowVideo);
            _inUse = new ObservableValue<bool>(CanStopCapture);
            _state = source.State.Subscribe(_ => _inUse.Value = CanStopCapture);
        }

        public string Id => _source.Id;

        public string NameKey => StageDefaults.NameKey(_source.Id);

        public IReadOnlyObservable<string> DisplayName => _noName;

        public IReadOnlyObservable<bool> Visible => _visible;

        public double SourceAspect
        {
            get
            {
                CaptureSourceInfo info = _source.Info.Value;
                return info.Width > 0 && info.Height > 0 ? (double)info.Width / info.Height : 16.0 / 9.0;
            }
        }

        public Texture Video => _source.Texture.Value;

        public IReadOnlyObservable<FrameLayout> Layout => _layout;

        public IReadOnlyObservable<bool> InUse => _inUse;

        public bool CanStopCapture => _source.State.Value != CaptureState.Stopped;

        public void StopCapture()
        {
            _source.Stop();
        }

        /// <summary>For tests: what the quad shows now.</summary>
        internal Transform Quad => _quad.Transform;

        internal bool QuadShown => _quad.Shown;

        internal Vector4 TextureScaleOffset => _quad.TextureScaleOffset;

        /// <summary>Shows it where another scene has it, which the caller saves.</summary>
        public void Show(FrameLayout layout)
        {
            _layout.Value = layout;
            Apply(_layout.Value);
        }

        public void PreviewLayout(FrameLayout layout)
        {
            // Shown at once so the stream follows the pointer; never saved (UI foundation detailed design 9.5).
            if (ScreenPlacementMath.IsUsable(layout))
            {
                Apply(layout);
            }
        }

        public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
        {
            if (!ScreenPlacementMath.IsUsable(layout))
            {
                Apply(_layout.Value);
                throw new UserFacingException(InvalidPlacementKey, $"Stream screen '{Id}' got an unusable placement.");
            }

            _layout.Value = layout;
            Apply(layout);
            _committed?.Invoke(this);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _state.Dispose();
            _texture.Dispose();
            _quad.Dispose();
        }

        private void Apply(FrameLayout layout)
        {
            _quad.Place(layout);
            Show(_source.Texture.Value, layout.Hidden);
        }

        private void ShowVideo(Texture texture)
        {
            _quad.SetTexture(texture);
            Show(texture, _layout.Value.Hidden);
        }

        // Hidden by the user, the capture goes on, so showing it again is at once (Stage detailed design 7.6).
        private void Show(Texture texture, bool hidden)
        {
            bool shown = texture != null && !hidden;
            _quad.Shown = shown;
            _visible.Value = shown;
        }
    }
}
