using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.Errors;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// One part on the stream screen (stream parts detailed design 5): its quad on the flat video layer, its drawing,
    /// and the placement editor's view of it. Main thread only.
    /// </summary>
    internal sealed class StreamPartScreen : IFrameSource, IDisposable
    {
        private readonly StreamQuad _quad;
        private readonly PartRenderer _renderer;
        private readonly int _streamWidth;
        private readonly Action<IFrameSource> _committed;
        private readonly ObservableValue<FrameLayout> _layout;
        private readonly ObservableValue<bool> _visible;
        private readonly ObservableValue<string> _name;
        private StreamPart _part;
        private PartDesign _design;
        private string _signature;
        private (int, int, float) _pixels;

        /// <param name="quad">The part's own quad, disposed with it.</param>
        public StreamPartScreen(StreamPart part, PartDesign design, FrameLayout layout, StreamQuad quad, PartRenderer renderer, int streamWidth, Action<IFrameSource> committed)
        {
            _part = part;
            _design = design;
            _quad = quad;
            _renderer = renderer;
            _streamWidth = streamWidth;
            _committed = committed;
            _layout = new ObservableValue<FrameLayout>(Usable(layout));
            _visible = new ObservableValue<bool>(!layout.Hidden);
            _name = new ObservableValue<string>(part.Name);
            _renderer.TextureChanged += _quad.SetTexture;
            _quad.Place(_layout.Value);
            _quad.Shown = false;
        }

        public string Id => _part.Id;

        /// <summary>The kind's name while the user gave none.</summary>
        public string NameKey => _part.Name.Length == 0 ? NameKeyOf(_part.Kind) : null;

        public IReadOnlyObservable<string> DisplayName => _name;

        /// <summary>From the start, before the first drawing: a part just added is selected at once.</summary>
        public IReadOnlyObservable<bool> Visible => _visible;

        public double SourceAspect => _design.Width / _design.Height;

        public Texture Video => _renderer.Texture;

        public IReadOnlyObservable<FrameLayout> Layout => _layout;

        /// <summary>Mirrored text cannot be read.</summary>
        public bool CanFlip => false;

        public bool CanCrop => false;

        public StreamPart Part => _part;

        public PartDesign Design => _design;

        /// <summary>For tests.</summary>
        internal PartRenderer Renderer => _renderer;

        internal bool QuadShown => _quad.Shown;

        /// <summary>The string table key of a kind's name.</summary>
        public static string NameKeyOf(StreamPartKind kind)
        {
            return "stage.part." + StreamPartRules.KindId(kind);
        }

        public void Update(StreamPart part, PartDesign design)
        {
            _part = part;
            _name.Value = part.Name;
            if (design != _design)
            {
                _design = design;
                _signature = null;
            }
        }

        /// <summary>Draws the part again if it would look different from its last drawing.</summary>
        /// <returns>False when it could not be drawn.</returns>
        public bool Refresh(DateTime local, StreamLiveState live)
        {
            FrameLayout layout = _layout.Value;
            if (layout.Hidden)
            {
                _renderer.Stop();
                _signature = null;
                return true;
            }

            PartValues values = PartContent.Values(_part, local, live.Elapsed);
            string signature = PartContent.Signature(_design, values, live.Live);
            (int Width, int Height, float Scale) pixels = StreamPartRules.PixelsFor(layout, _design, _streamWidth, StreamPartService.LongestDrawing);
            if (signature == _signature && pixels == _pixels)
            {
                return true;
            }

            // Remembered even when it fails, so that a drawing that cannot be made is not tried every second.
            _signature = signature;
            _pixels = pixels;
            return _renderer.Draw(_design, values, live.Live, pixels);
        }

        /// <summary>Once a frame: finishes a drawing under way.</summary>
        public void Tick()
        {
            _renderer.Tick();
            _quad.Shown = _renderer.Texture != null && !_layout.Value.Hidden;
        }

        public void PreviewLayout(FrameLayout layout)
        {
            // The earlier drawing is stretched while dragging; it is drawn at the new size once confirmed.
            if (ScreenPlacementMath.IsUsable(layout))
            {
                _quad.Place(Usable(layout));
            }
        }

        public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
        {
            if (!ScreenPlacementMath.IsUsable(layout))
            {
                _quad.Place(_layout.Value);
                throw new UserFacingException(CaptureScreen.InvalidPlacementKey, $"Stream part '{Id}' got an unusable placement.");
            }

            FrameLayout next = Usable(layout);
            _quad.Place(next);
            _layout.Value = next;
            _visible.Value = !next.Hidden;
            _committed?.Invoke(this);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _renderer.TextureChanged -= _quad.SetTexture;
            _renderer.Dispose();
            _quad.Dispose();
        }

        // Neither cropped nor flipped, whatever a file says.
        private static FrameLayout Usable(FrameLayout layout)
        {
            return new FrameLayout(layout.Placement, NormalizedRect.Full, false, layout.Locked, layout.AllowOutside, layout.Order, layout.Hidden);
        }
    }
}
