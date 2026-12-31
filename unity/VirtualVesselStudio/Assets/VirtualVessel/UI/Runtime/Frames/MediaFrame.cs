using System;
using UnityEngine.UIElements;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Frames
{
    /// <summary>
    /// The editing frame of one video (components.md 3.19): an outline, eight handles, and a "Locked"
    /// badge. It does not draw the video; the stream preview behind it does (UI foundation detailed
    /// design 9.2). Pointer input is handled by <see cref="FrameCanvas"/>.
    /// </summary>
    public sealed class MediaFrame : VisualElement
    {
        public const string UssClass = "vv-media-frame";

        public const string SelectedClass = UssClass + "--selected";

        public const string LockedClass = UssClass + "--locked";

        /// <summary>Crop mode: Secondary outline, and edge handles drawn as bars along the edge.</summary>
        public const string CropClass = UssClass + "--crop";

        public const string OutlineClass = UssClass + "__outline";

        public const string HandleClass = UssClass + "__handle";

        public const string HandleHoverClass = HandleClass + "--hover";

        public const string LockBadgeClass = UssClass + "__lock";

        private readonly VisualElement[] _handles = new VisualElement[FrameCanvasMath.Handles.Length];
        private FrameLayout _confirmed;
        private FrameLayout? _pending;
        private readonly Label _badge;
        private int _pendingVersion;
        private FrameHandle? _hoverHandle;
        private bool _visible;

        public MediaFrame(IFrameSource source)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            pickingMode = PickingMode.Ignore;
            AddToClassList(UssClass);
            style.position = Position.Absolute;

            var outline = new VisualElement { pickingMode = PickingMode.Ignore };
            outline.AddToClassList(OutlineClass);
            Add(outline);
            for (int i = 0; i < _handles.Length; i++)
            {
                var handle = new VisualElement { pickingMode = PickingMode.Ignore };
                handle.AddToClassList(HandleClass);
                handle.AddToClassList(HandleClass + "--" + HandleShape(FrameCanvasMath.Handles[i]));
                handle.style.position = Position.Absolute;
                _handles[i] = handle;
                Add(handle);
            }

            Label badge = QuietText.Of(new Label { pickingMode = PickingMode.Ignore });
            _badge = badge;
            badge.AddToClassList(LockBadgeClass);
            badge.AddToClassList("vv-text-caption");
            badge.AddToClassList("vv-bold");
            new KeyedText(badge, text => badge.text = text) { Key = FrameStrings.Locked };
            Add(badge);

            _confirmed = source.Layout.Value;
            Refresh();
            this.Bind(source.Layout, layout =>
            {
                _confirmed = layout;
                Refresh();
            });

            _visible = source.Visible.Value;
            ApplyVisible();
            this.Bind(source.Visible, visible =>
            {
                if (visible != _visible)
                {
                    _visible = visible;
                    ApplyVisible();
                    VisibleChanged?.Invoke();
                }
            });

            IsInUse = source.InUse?.Value ?? true;
            if (source.InUse != null)
            {
                this.Bind(source.InUse, inUse =>
                {
                    if (inUse != IsInUse)
                    {
                        IsInUse = inUse;
                        InUseChanged?.Invoke();
                    }
                });
            }
        }

        public IFrameSource Source { get; }

        /// <summary>Raised whenever <see cref="Shown"/> changes, for parts drawn around the frame.</summary>
        public event Action ShownChanged;

        /// <summary>The layout on screen: an edit in progress or waiting for Stage, else the confirmed one.</summary>
        public FrameLayout Shown => _pending ?? _confirmed;

        /// <summary>Whether an edit has not been confirmed or rejected yet.</summary>
        public bool IsPending => _pending.HasValue;

        public bool Selected
        {
            get => ClassListContains(SelectedClass);
            set => EnableInClassList(SelectedClass, value);
        }

        /// <summary>Whether the video is on the stream; a hidden frame is not drawn and cannot be grabbed.</summary>
        public bool IsVisible => _visible;

        /// <summary>Whether there is anything to place (<see cref="IFrameSource.InUse"/>).</summary>
        public bool IsInUse { get; private set; }

        /// <summary>Raised when <see cref="IsInUse"/> changes.</summary>
        public event Action InUseChanged;

        /// <summary>Raised when <see cref="IsVisible"/> changes.</summary>
        public event Action VisibleChanged;

        public bool CropMode
        {
            get => ClassListContains(CropClass);
            set => EnableInClassList(CropClass, value);
        }

        /// <summary>The handle under the pointer, drawn larger.</summary>
        public FrameHandle? HoverHandle
        {
            get => _hoverHandle;
            set
            {
                _hoverHandle = value;
                for (int i = 0; i < _handles.Length; i++)
                {
                    _handles[i].EnableInClassList(HandleHoverClass, value == FrameCanvasMath.Handles[i]);
                }
            }
        }

        /// <summary>Places <paramref name="rect"/> in its parent, which spans the stream screen.</summary>
        public static void Place(VisualElement element, NormalizedRect rect)
        {
            element.style.left = Length.Percent((float)(rect.X * 100));
            element.style.top = Length.Percent((float)(rect.Y * 100));
            element.style.width = Length.Percent((float)(rect.Width * 100));
            element.style.height = Length.Percent((float)(rect.Height * 100));
        }

        /// <summary>Shows an edit that is not confirmed yet. Returns a version for <see cref="EndPending"/>.</summary>
        internal int ShowPending(FrameLayout layout)
        {
            _pending = layout;
            Refresh();
            return ++_pendingVersion;
        }

        /// <summary>
        /// Goes back to the confirmed layout, unless a newer edit started meanwhile: a slow commit must not
        /// hide the edit after it.
        /// </summary>
        internal void EndPending(int version)
        {
            if (version != _pendingVersion)
            {
                return;
            }

            _pending = null;
            Refresh();
        }

        private static string HandleShape(FrameHandle handle)
        {
            return handle switch
            {
                FrameHandle.Top or FrameHandle.Bottom => "horizontal",
                FrameHandle.Left or FrameHandle.Right => "vertical",
                _ => "corner",
            };
        }

        private void ApplyVisible()
        {
            style.display = _visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The handles and the badge sit on the part of the frame on the screen; positions are in the frame's own percents.
        private void PlaceHandles(NormalizedRect placement)
        {
            NormalizedRect grab = FrameCanvasMath.OnScreen(placement);
            double left = (grab.X - placement.X) / placement.Width;
            double top = (grab.Y - placement.Y) / placement.Height;
            for (int i = 0; i < _handles.Length; i++)
            {
                (double fx, double fy) = FrameCanvasMath.HandleFraction(FrameCanvasMath.Handles[i]);
                _handles[i].style.left = Length.Percent((float)((left + (grab.Width / placement.Width * fx)) * 100));
                _handles[i].style.top = Length.Percent((float)((top + (grab.Height / placement.Height * fy)) * 100));
            }

            _badge.style.left = Length.Percent((float)(left * 100));
            _badge.style.top = Length.Percent((float)(top * 100));
        }

        private void Refresh()
        {
            FrameLayout shown = Shown;
            Place(this, shown.Placement);
            PlaceHandles(shown.Placement);
            EnableInClassList(LockedClass, shown.Locked);
            ShownChanged?.Invoke();
        }
    }
}
