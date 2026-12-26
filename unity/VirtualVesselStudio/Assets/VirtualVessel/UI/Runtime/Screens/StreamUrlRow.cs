using System;
using UnityEngine.UIElements;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The server URL of a custom destination, for the streaming Card and the quick settings (setup.md 12, 16):
    /// the field, what is wrong with the URL, and the warning that rtmp:// is not encrypted.
    /// </summary>
    public sealed class StreamUrlRow
    {
        private readonly IStreamingService _streaming;
        private readonly KeyedText _noteText;

        public StreamUrlRow(IStreamingService streaming)
        {
            _streaming = streaming ?? throw new ArgumentNullException(nameof(streaming));
            Input = Ui.TextField(null);
            Input.PlaceholderKey = StreamingCardStrings.UrlPlaceholder;
            Input.MaxLength = 512;

            // On leaving the field, not on each key: the service tidies the URL, and rewriting the text under the caret would fight the typing.
            Input.RegisterCallback<FocusOutEvent>(_ => Apply());
            Row = Ui.SettingRow(StreamingCardStrings.Url, helpKey: StreamingCardStrings.UrlHelp);
            Row.TextArea.Add(Input);
            Note = StreamingCard.Note(Row.TextArea);
            _noteText = new KeyedText(Note, text => Note.text = text);
        }

        public SettingRow Row { get; }

        public TextInput Input { get; }

        /// <summary>The warning that rtmp:// is not encrypted.</summary>
        public Label Note { get; }

        /// <summary>Shows the URL of <paramref name="options"/> and what is wrong with it.</summary>
        public void Show(StreamingOptions options)
        {
            Input.SetValueWithoutNotify(options.ServerUrl ?? string.Empty);
            bool empty = string.IsNullOrEmpty(options.ServerUrl);
            Input.ErrorKey = empty || StreamingOptions.IsRtmpUrl(options.ServerUrl) ? null : StreamingCardStrings.UrlInvalid;
            string note = StreamingCard.UrlNoteKey(options.ServerUrl);
            _noteText.Key = note;
            Note.style.display = note != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Apply()
        {
            StreamingOptions options = _streaming.Options.Value;
            if (!string.Equals(Input.value, options.ServerUrl, StringComparison.Ordinal))
            {
                _streaming.SetOptions(options.WithServerUrl(Input.value));
            }
        }
    }
}
