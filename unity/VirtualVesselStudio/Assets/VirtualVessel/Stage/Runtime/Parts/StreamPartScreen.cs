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
    /// One part on the stream screen (stream parts detailed design 5): its quad on the flat video layer, its look,
    /// and the placement editor's view of it. Main thread only.
    /// </summary>
    internal sealed class StreamPartScreen : IFrameSource, IDisposable
    {
        private readonly StreamQuad _quad;
        private readonly IPartLook _look;
        private readonly double _streamAspect;
        private readonly Action<IFrameSource> _committed;
        private readonly ObservableValue<FrameLayout> _layout;
        private readonly ObservableValue<bool> _visible;
        private readonly ObservableValue<string> _name;
        private StreamPart _part;
        private FrameLayout? _previewed;
        private DateTimeOffset _now;
        private StreamLiveState _live;

        /// <param name="quad">The part's own quad, disposed with it, as is <paramref name="look"/>.</param>
        public StreamPartScreen(StreamPart part, IPartLook look, FrameLayout layout, StreamQuad quad, double streamAspect, Action<IFrameSource> committed)
        {
            _part = part;
            _look = look;
            _quad = quad;
            _streamAspect = streamAspect;
            _committed = committed;
            _layout = new ObservableValue<FrameLayout>(Usable(layout));
            _visible = new ObservableValue<bool>(!layout.Hidden);
            _name = new ObservableValue<string>(part.Name);
            _look.TextureChanged += _quad.SetTexture;
            if (_look.Texture != null)
            {
                _quad.SetTexture(_look.Texture);
            }

            _quad.Place(_layout.Value);
            _quad.Shown = false;
        }

        public string Id => _part.Id;

        /// <summary>The kind's name while the user gave none.</summary>
        public string NameKey => _part.Name.Length == 0 ? NameKeyOf(_part.Kind) : null;

        public IReadOnlyObservable<string> DisplayName => _name;

        /// <summary>From the start, before the first drawing: a part just added is selected at once.</summary>
        public IReadOnlyObservable<bool> Visible => _visible;

        /// <summary>The shape of its place for a kind that takes any shape, and while a picture is not read, or cannot be.</summary>
        public double SourceAspect => KeepsShape && _look.Size is (double width, double height) ? width / height : _layout.Value.Placement.Width * _streamAspect / _layout.Value.Placement.Height;

        public Texture Video => _look.Texture;

        public IReadOnlyObservable<FrameLayout> Layout => _layout;

        public bool KeepsShape => !StreamPartRules.TakesAnyShape(_part.Kind);

        /// <summary>Mirrored text cannot be read; pictures are as the others.</summary>
        public bool CanFlip => false;

        public bool CanCrop => false;

        public StreamPart Part => _part;

        internal IPartLook Look => _look;

        /// <summary>For tests.</summary>
        internal bool QuadShown => _quad.Shown;

        /// <summary>The string table key of a kind's name.</summary>
        public static string NameKeyOf(StreamPartKind kind)
        {
            return "stage.part." + StreamPartRules.KindId(kind);
        }

        public void Update(StreamPart part)
        {
            _part = part;
            _name.Value = part.Name;
        }

        /// <summary>Draws the part again if it would look different from its last drawing.</summary>
        /// <returns>False when it could not be drawn.</returns>
        public bool Refresh(DateTimeOffset now, StreamLiveState live)
        {
            _now = now;
            _live = live;
            return _look.Refresh(_part, _previewed ?? _layout.Value, now, live);
        }

        /// <summary>Once a frame: finishes a drawing under way, and moves what moves by itself.</summary>
        public void Tick(double seconds)
        {
            _look.Tick(seconds);
            if (_previewed is FrameLayout previewed && !_look.Drawing)
            {
                // Laid out in the shape it is dragged to, one drawing after another: a stretched one would make its text
                // look wider, which it will not be.
                _look.Refresh(_part, previewed, _now, _live);
                if (previewed == _layout.Value)
                {
                    _previewed = null;
                }
            }

            _quad.Shown = _look.Texture != null && !_layout.Value.Hidden;
        }

        /// <summary>Shows it where another scene has it, which the caller saves.</summary>
        public void Show(FrameLayout layout)
        {
            Place(Usable(layout));
        }

        public void PreviewLayout(FrameLayout layout)
        {
            // In its own shape the earlier drawing only gets larger or smaller while dragging; it is drawn at the new size
            // once confirmed.
            if (ScreenPlacementMath.IsUsable(layout))
            {
                _quad.Place(Usable(layout));
                _previewed = KeepsShape ? null : Usable(layout);
            }
        }

        public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
        {
            if (!ScreenPlacementMath.IsUsable(layout))
            {
                _quad.Place(_layout.Value);
                throw new UserFacingException(CaptureScreen.InvalidPlacementKey, $"Stream part '{Id}' got an unusable placement.");
            }

            Place(Usable(layout));
            _committed?.Invoke(this);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _look.TextureChanged -= _quad.SetTexture;
            _look.Dispose();
            _quad.Dispose();
        }

        private void Place(FrameLayout layout)
        {
            _previewed = null;
            _quad.Place(layout);
            _layout.Value = layout;
            _visible.Value = !layout.Hidden;
        }

        // Neither cropped nor flipped, whatever a file says.
        private static FrameLayout Usable(FrameLayout layout)
        {
            return new FrameLayout(layout.Placement, NormalizedRect.Full, false, layout.Locked, layout.AllowOutside, layout.Order, layout.Hidden);
        }
    }
}
