using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Capture;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The tracking camera's image with the tracked points over it, and the line of parts tracked (setup.md 4),
    /// to see at once that the camera and tracking work. On the tracking Card and in the quick settings' step
    /// "How it moves" (setup.md 16.3).
    /// </summary>
    public sealed class TrackingPreview : VisualElement
    {
        public const string UssClass = "vv-tracking-preview";

        /// <summary>How often the points are redrawn, about the camera's rate.</summary>
        public const long RedrawIntervalMs = 33;

        private readonly ITrackingSource _tracking;
        private readonly ICaptureDeviceSource _camera;
        private readonly Label _noVideo;
        private readonly Label _parts;
        private ILocalizer _localizer;

        public TrackingPreview(ITrackingSource tracking, ICaptureDeviceSource camera)
        {
            _tracking = tracking ?? throw new ArgumentNullException(nameof(tracking));
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
            AddToClassList(UssClass);

            // The camera image is shown as it is; the points are drawn over it, not into it.
            Image = new Image { scaleMode = UnityEngine.ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            Image.AddToClassList(CaptureSourceCard.PreviewClass);
            _noVideo = Ui.Text(CaptureStrings.NoVideo, CaptureSourceCard.PreviewEmptyClass, "vv-text-caption");
            Image.Add(_noVideo);
            Overlay = new TrackingOverlay();
            Overlay.StretchToParentSize();
            Image.Add(Overlay);
            Add(Image);

            _parts = new Label();
            _parts.AddToClassList(TrackingCard.PartsClass);
            _parts.AddToClassList("vv-text-body");
            Add(_parts);

            PanelLifetime.WhileAttached(this, Attach);
        }

        public Image Image { get; }

        public TrackingOverlay Overlay { get; }

        /// <summary>The parts line as shown, for tests.</summary>
        public string PartsText => _parts.text;

        private IDisposable Attach(UiServices services)
        {
            _localizer = services?.Localizer;
            ShowVideo(_camera.Texture.Value);
            ShowMirror(_tracking.Options.Value);
            IVisualElementScheduledItem redraw = schedule.Execute(Redraw).Every(RedrawIntervalMs);
            return new DisposeAll(new List<IDisposable>
            {
                _camera.Texture.Subscribe(ShowVideo),
                _tracking.Options.Subscribe(ShowMirror),
                new DisposeAction(redraw.Pause),
            });
        }

        private void Redraw()
        {
            bool running = _tracking.State.Value == TrackingState.Running;
            UnityEngine.Texture texture = Image.image;
            UnityEngine.Rect image = texture == null
                ? default
                : TrackingOverlay.FitRect(Image.contentRect.width, Image.contentRect.height, texture.width, texture.height);
            Overlay.Show(running ? _tracking.Current : null, image);
            string parts = TrackingCard.PartsLine(_tracking.Current, running, key => _localizer?.Get(key) ?? key);
            if (!string.Equals(_parts.text, parts, StringComparison.Ordinal))
            {
                _parts.text = parts;
            }
        }

        private void ShowMirror(TrackingOptions options)
        {
            // The image and the points over it flip together; the caption inside is flipped back so it reads.
            var scale = new Scale(new UnityEngine.Vector3(options.Mirror ? -1f : 1f, 1f, 1f));
            Image.style.scale = scale;
            _noVideo.style.scale = scale;
        }

        private void ShowVideo(UnityEngine.Texture texture)
        {
            Image.image = texture;
            _noVideo.style.display = texture == null ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
