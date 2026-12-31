using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Commands;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The connection test, for the streaming Card and the quick settings (setup.md 12, 16): the button, and the
    /// result under the name.
    /// </summary>
    public sealed class StreamTestRow
    {
        private readonly IStreamingService _streaming;
        private readonly KeyedText _resultText;
        private (StreamDestinationKind Destination, string ServerUrl) _tested;

        public StreamTestRow(IStreamingService streaming)
        {
            _streaming = streaming ?? throw new ArgumentNullException(nameof(streaming));
            Button = Ui.Button(StreamingCardStrings.TestRun).Bind(new UiCommand(TestAsync));
            Row = Ui.SettingRow(StreamingCardStrings.Test, helpKey: StreamingCardStrings.TestHelp);
            Row.Add(Button);
            Result = StreamingCard.Note(Row.TextArea);
            _resultText = new KeyedText(Result, text => Result.text = text);
        }

        public SettingRow Row { get; }

        public ActionButton Button { get; }

        public Label Result { get; }

        /// <summary>Takes the result away once <paramref name="options"/> are for another server than the tested one.</summary>
        public void Show(StreamingOptions options)
        {
            if (ServerOf(options) != _tested)
            {
                Clear();
            }
        }

        /// <summary>Takes the result away, as when another key was registered.</summary>
        public void Clear()
        {
            Show((string)null);
        }

        private static (StreamDestinationKind Destination, string ServerUrl) ServerOf(StreamingOptions options)
        {
            return (options.Destination, options.ServerUrl);
        }

        private async Task TestAsync(CancellationToken cancellationToken)
        {
            Clear();
            _tested = ServerOf(_streaming.Options.Value);
            StreamingProblem problem = await _streaming.TestConnectionAsync();
            Show(problem == StreamingProblem.None ? StreamingCardStrings.TestOk : StreamControl.ProblemKey(problem));
        }

        private void Show(string key)
        {
            _resultText.Key = key;
            Result.style.display = key != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
