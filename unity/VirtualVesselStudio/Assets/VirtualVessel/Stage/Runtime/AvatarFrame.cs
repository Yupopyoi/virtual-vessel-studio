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
    /// The avatar's frame in the placement editor (Stage detailed design 7.2): moved, resized, and stacked like a video.
    /// It sets how the Avatar Camera shoots the avatar. Main thread only.
    /// </summary>
    internal sealed class AvatarFrame : IFrameSource, IDisposable
    {
        public const string FrameId = "avatar";
        public const string FrameNameKey = "stage.avatar.name";

        private readonly IAvatarCamera _camera;
        private readonly IReadOnlyObservable<float?> _height;
        private readonly Pose _spawn;
        private readonly double _streamAspect;
        private readonly Action<AvatarFrame> _committed;
        private readonly ObservableValue<FrameLayout> _layout;
        private readonly ObservableValue<bool> _visible = new ObservableValue<bool>(false);
        private readonly ObservableValue<bool> _inUse = new ObservableValue<bool>(false);
        private readonly IReadOnlyObservable<string> _noName = new ObservableValue<string>(string.Empty);
        private readonly IDisposable _heightChanges;

        /// <param name="height">The avatar's height in meters; null without an avatar (avatar detailed design 6.5).</param>
        public AvatarFrame(IAvatarCamera camera, IReadOnlyObservable<float?> height, Pose spawn, double streamAspect, FrameLayout layout, Action<AvatarFrame> committed)
        {
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
            _height = height ?? throw new ArgumentNullException(nameof(height));
            _spawn = spawn;
            _streamAspect = streamAspect;
            _committed = committed;
            _layout = new ObservableValue<FrameLayout>(Usable(layout));
            _heightChanges = height.Subscribe(_ => Apply(_layout.Value));
            Apply(_layout.Value);
        }

        public string Id => FrameId;

        public string NameKey => FrameNameKey;

        public IReadOnlyObservable<string> DisplayName => _noName;

        public IReadOnlyObservable<bool> Visible => _visible;

        /// <summary>While there is an avatar.</summary>
        public IReadOnlyObservable<bool> InUse => _inUse;

        public double SourceAspect => AvatarFramingMath.SourceAspect;

        /// <summary>No picture of its own: in crop mode the editor shows only the outline of the whole square.</summary>
        public Texture Video => null;

        public IReadOnlyObservable<FrameLayout> Layout => _layout;

        public bool CanFlip => false;

        /// <summary>No crop: the frame holds the whole avatar (Stage detailed design 7.2).</summary>
        public bool CanCrop => false;

        /// <summary>Shows it where another scene has it, which the caller saves.</summary>
        public void Show(FrameLayout layout)
        {
            _layout.Value = Usable(layout);
            Apply(_layout.Value);
        }

        public void PreviewLayout(FrameLayout layout)
        {
            if (ScreenPlacementMath.IsUsable(layout))
            {
                Apply(Usable(layout));
            }
        }

        public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
        {
            if (!ScreenPlacementMath.IsUsable(layout))
            {
                Apply(_layout.Value);
                throw new UserFacingException(CaptureScreen.InvalidPlacementKey, "The avatar frame got an unusable placement.");
            }

            _layout.Value = Usable(layout);
            Apply(_layout.Value);
            _committed?.Invoke(this);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _heightChanges.Dispose();
            _camera.SetFraming(null);
            _camera.SetShown(true);
        }

        // Never flipped and without a crop, neither of which the avatar supports (Stage detailed design 7.2).
        private FrameLayout Usable(FrameLayout layout)
        {
            return AvatarFramingMath.AroundAvatar(layout, _streamAspect).WithFlipHorizontal(false);
        }

        private void Apply(FrameLayout layout)
        {
            AvatarFraming? framing = _height.Value is float height ? AvatarFramingMath.Framing(_spawn, height, layout, _streamAspect) : null;
            _inUse.Value = framing != null;
            _visible.Value = framing != null && !layout.Hidden;
            _camera.SetFraming(framing);
            _camera.SetShown(!layout.Hidden);
        }
    }
}
