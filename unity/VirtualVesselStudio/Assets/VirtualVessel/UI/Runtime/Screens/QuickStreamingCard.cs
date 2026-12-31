using System;
using System.Collections.Generic;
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
    /// Step "Streaming" of the quick settings (setup.md 16.6): the destination, the server URL of another
    /// server, registering and removing the stream key, and the connection test, as on the streaming Card (setup.md 12). While
    /// streaming none can change, and the Card says why. The format and the bitrate are on the streaming Card.
    /// </summary>
    public sealed class QuickStreamingCard : VisualElement
    {
        public const string UssClass = "vv-quick-streaming";

        private readonly IStreamingService _streaming;
        private readonly StreamUrlRow _url;
        private readonly StreamTestRow _test;
        private readonly KeyedText _lockedText;
        private readonly KeyedText _keyText;
        private readonly List<VisualElement> _rows = new List<VisualElement>();
        private UiServices _services;

        public QuickStreamingCard(IStreamingService streaming)
        {
            _streaming = streaming ?? throw new ArgumentNullException(nameof(streaming));
            AddToClassList(UssClass);
            Card card = Ui.Card(StreamingCardStrings.Title);
            Add(card);
            Status = Ui.Chip(StatusKind.Warning, QuickSettingsStrings.StreamingNoKey);
            card.HeaderEnd.Add(Status);
            Step = new QuickStep(card, Status, QuickStepNeed.Required);

            Locked = StreamingCard.Note(card);
            _lockedText = new KeyedText(Locked, text => Locked.text = text);

            Destination = Ui.Segmented(StreamingCardStrings.DestinationYouTube, StreamingCardStrings.DestinationCustom);
            Destination.RegisterValueChangedCallback(evt => _streaming.SetOptions(_streaming.Options.Value.WithDestination((StreamDestinationKind)evt.newValue)));
            SettingRow destination = Ui.ControlRow(StreamingCardStrings.Destination, Destination, helpKey: StreamingCardStrings.DestinationHelp);
            card.Add(destination);
            _rows.Add(destination);

            // YouTube's URL is already set; only another server needs one here.
            _url = new StreamUrlRow(streaming);
            card.Add(_url.Row);
            _rows.Add(_url.Row);

            KeyText = new Label();
            KeyText.AddToClassList(StreamingCard.ValueClass);
            KeyText.AddToClassList("vv-text-body");
            _keyText = new KeyedText(KeyText, text => KeyText.text = text);
            RegisterButton = Ui.Button(StreamingCardStrings.KeyRegister).Bind(new UiCommand(RegisterAsync));
            RemoveButton = Ui.Button(StreamingCardStrings.KeyRemove).Bind(new DangerCommand(
                new UiCommand(() => _streaming.SetStreamKey(string.Empty)),
                new ConfirmationRequest(StreamingCardStrings.KeyRemoveTitle, StreamingCardStrings.KeyRemoveBody, StreamingCardStrings.KeyRemoveConfirm)));
            var keyButtons = new VisualElement();
            keyButtons.AddToClassList(StreamingCard.ButtonsClass);
            keyButtons.Add(RegisterButton);
            keyButtons.Add(RemoveButton);
            SettingRow key = Ui.SettingRow(StreamingCardStrings.Key, helpKey: StreamingCardStrings.KeyHelp);
            key.TextArea.Add(KeyText);
            key.Add(keyButtons);
            card.Add(key);
            _rows.Add(key);

            // The user's request (2026-12-31): know that the key works before leaving the quick settings.
            _test = new StreamTestRow(streaming);
            card.Add(_test.Row);
            _rows.Add(_test.Row);

            PanelLifetime.WhileAttached(this, Attach);
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>Why nothing can change, while streaming.</summary>
        public Label Locked { get; }

        public Segmented Destination { get; }

        /// <summary>The server URL's row, shown only for another server.</summary>
        public VisualElement UrlRow => _url.Row;

        public TextInput Url => _url.Input;

        public Label KeyText { get; }

        public ActionButton RegisterButton { get; }

        /// <summary>Removes the registered key after a confirmation; shown only while one is registered.</summary>
        public ActionButton RemoveButton { get; }

        public ActionButton TestButton => _test.Button;

        public Label TestResult => _test.Result;

        /// <summary>Whether the server URL is asked for here: only for another server, as YouTube's is set. Pure.</summary>
        public static bool AsksUrl(StreamDestinationKind destination)
        {
            return destination == StreamDestinationKind.CustomRtmp;
        }

        /// <summary>
        /// The step's state (setup.md 16.1): Success once the key is registered and, for another server, its URL
        /// is an RTMP URL. The URL is told first, as the key is registered for a server. Pure.
        /// </summary>
        public static (StatusKind Kind, string StateKey) Describe(StreamingOptions options)
        {
            if (AsksUrl(options.Destination) && !StreamingOptions.IsRtmpUrl(options.ServerUrl))
            {
                return (StatusKind.Warning, QuickSettingsStrings.StreamingNoUrl);
            }

            return options.KeyRegistered ? (StatusKind.Success, QuickSettingsStrings.StreamingSet) : (StatusKind.Warning, QuickSettingsStrings.StreamingNoKey);
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            Show();
            return new DisposeAll(new List<IDisposable>
            {
                _streaming.Options.Subscribe(_ => Show()),
                _streaming.State.Subscribe(_ => Show()),
            });
        }

        private async Task RegisterAsync(CancellationToken cancellationToken)
        {
            bool? registered = await StreamingCard.RegisterKeyAsync(_streaming, _services?.Dialogs, cancellationToken);
            if (registered.HasValue)
            {
                _test.Clear();
                ShowKey(registered.Value ? null : StreamingCardStrings.KeyFailed);
            }
        }

        private void ShowKey(string failureKey)
        {
            bool registered = _streaming.Options.Value.KeyRegistered;
            _keyText.Key = failureKey ?? (registered ? StreamingCardStrings.KeyRegistered : StreamingCardStrings.KeyNotRegistered);
            RegisterButton.TextKey = StreamingCard.KeyButtonOf(registered);
            RemoveButton.style.display = registered ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Show()
        {
            StreamingOptions options = _streaming.Options.Value;
            bool editable = StreamingCard.Editable(_streaming.State.Value);
            foreach (VisualElement row in _rows)
            {
                row.SetEnabled(editable);
            }

            _lockedText.Key = editable ? null : StreamingCardStrings.Locked;
            Locked.style.display = editable ? DisplayStyle.None : DisplayStyle.Flex;
            Destination.SetValueWithoutNotify((int)options.Destination);
            _url.Show(options);
            _test.Show(options);
            _url.Row.style.display = AsksUrl(options.Destination) ? DisplayStyle.Flex : DisplayStyle.None;
            ShowKey(null);
            (StatusKind kind, string stateKey) = Describe(options);
            Status.Status = kind;
            Status.TextKey = stateKey;
            Step.Notify();
        }
    }
}
