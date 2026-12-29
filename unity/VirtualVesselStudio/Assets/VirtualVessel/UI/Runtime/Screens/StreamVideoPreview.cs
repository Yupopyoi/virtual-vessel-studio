using System;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The stream's video, small, as the capture previews are: in the quick settings' "Check it works" (setup.md
    /// 16.3), to see the avatar move with the person (user's request, 2026-12-29).
    /// </summary>
    public sealed class StreamVideoPreview : VisualElement
    {
        public const string UssClass = "vv-stream-video-preview";

        private readonly IStreamPreviewSource _stream;
        private readonly Label _noVideo;

        public StreamVideoPreview(IStreamPreviewSource stream)
        {
            _stream = stream ?? throw new ArgumentNullException(nameof(stream));
            AddToClassList(UssClass);
            Image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            Image.AddToClassList(CaptureSourceCard.PreviewClass);
            _noVideo = Ui.Text(CaptureStrings.NoVideo, CaptureSourceCard.PreviewEmptyClass, "vv-text-caption");
            Image.Add(_noVideo);
            Add(Image);
            PanelLifetime.WhileAttached(this, _ =>
            {
                IDisposable subscription = _stream.Video.Subscribe(Show);
                Show(_stream.Video.Value);
                return subscription;
            });
        }

        public Image Image { get; }

        private void Show(Texture texture)
        {
            Image.image = texture;
            _noVideo.style.display = texture == null ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
