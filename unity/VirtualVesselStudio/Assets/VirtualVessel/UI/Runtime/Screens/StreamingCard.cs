using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Commands;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the streaming Card (docs/&lt;lang&gt;/ui/screens/setup.md).</summary>
    [StringKeys]
    public static class StreamingCardStrings
    {
        public const string Title = "setup.streaming.title";
        public const string Unavailable = "setup.streaming.unavailable";
        public const string Locked = "setup.streaming.locked";
        public const string Destination = "setup.streaming.destination";
        public const string DestinationHelp = "setup.streaming.destination.help";
        public const string DestinationYouTube = "setup.streaming.destination.youtube";
        public const string DestinationTwitch = "setup.streaming.destination.twitch";
        public const string DestinationCustom = "setup.streaming.destination.custom";
        public const string Url = "setup.streaming.url";
        public const string UrlHelp = "setup.streaming.url.help";
        public const string UrlPlaceholder = "setup.streaming.url.placeholder";
        public const string UrlInvalid = "setup.streaming.url.invalid";
        public const string UrlUnencrypted = "setup.streaming.url.unencrypted";
        public const string Key = "setup.streaming.key";
        public const string KeyHelp = "setup.streaming.key.help";
        public const string KeyRegistered = "setup.streaming.key.registered";
        public const string KeyNotRegistered = "setup.streaming.key.not-registered";
        public const string KeyRegister = "setup.streaming.key.register";
        public const string KeyRemove = "setup.streaming.key.remove";
        public const string KeyDialogTitle = "setup.streaming.key.dialog.title";
        public const string KeyDialogBody = "setup.streaming.key.dialog.body";
        public const string KeyDialogField = "setup.streaming.key.dialog.field";
        public const string KeyDialogConfirm = "setup.streaming.key.dialog.confirm";
        public const string KeyChange = "setup.streaming.key.change";
        public const string KeyChangeTitle = "setup.streaming.key.change.title";
        public const string KeyChangeBody = "setup.streaming.key.change.body";
        public const string KeyChangeConfirm = "setup.streaming.key.change.confirm";
        public const string KeyFailed = "setup.streaming.key.failed";
        public const string KeyRemoveTitle = "setup.streaming.key.remove.title";
        public const string KeyRemoveBody = "setup.streaming.key.remove.body";
        public const string KeyRemoveConfirm = "setup.streaming.key.remove.confirm";
        public const string Codec = "setup.streaming.codec";
        public const string CodecHelp = "setup.streaming.codec.help";
        public const string CodecNoAv1 = "setup.streaming.codec.no-av1";
        public const string CodecAv1 = "setup.streaming.codec.av1";
        public const string CodecH264 = "setup.streaming.codec.h264";
        public const string Bitrate = "setup.streaming.bitrate";
        public const string BitrateHelp = "setup.streaming.bitrate.help";
        public const string Test = "setup.streaming.test";
        public const string TestHelp = "setup.streaming.test.help";
        public const string TestRun = "setup.streaming.test.run";
        public const string TestOk = "setup.streaming.test.ok";
    }

    /// <summary>
    /// Streaming on the setup screen (streaming detailed design 18.2): where the stream goes, the key, the
    /// format, the bitrate, and a connection test. The key's value is never shown or kept here: the dialog
    /// hands it to the service, and only whether one is registered comes back. While streaming nothing can change.
    /// </summary>
    public sealed class StreamingCard : VisualElement
    {
        public const string UssClass = "vv-streaming-card";
        public const string ValueClass = UssClass + "__value";
        public const string NoteClass = UssClass + "__note";
        public const string ButtonsClass = UssClass + "__buttons";

        // The order the destinations are offered in; the enum's values only grow at its end.
        private static readonly StreamDestinationKind[] s_destinations = { StreamDestinationKind.YouTube, StreamDestinationKind.Twitch, StreamDestinationKind.CustomRtmp };

        private const float MegabitsToBits = 1_000_000f;
        private const float MinMegabits = 2f;
        private const float MaxMegabits = 12f;
        private const float MegabitStep = 0.5f;

        private readonly IStreamingService _streaming;
        private readonly KeyedText _keyText;
        private readonly StreamUrlRow _url;
        private readonly StreamTestRow _test;
        private readonly KeyedText _lockedText;
        private UiServices _services;

        public StreamingCard(IStreamingService streaming)
        {
            _streaming = streaming ?? throw new ArgumentNullException(nameof(streaming));
            AddToClassList(UssClass);
            Card card = Ui.Card(StreamingCardStrings.Title);
            Add(card);

            Locked = Note(card);
            _lockedText = new KeyedText(Locked, text => Locked.text = text);

            Destination = DestinationChoice(streaming);
            Rows.Add(AddRow(card, StreamingCardStrings.Destination, StreamingCardStrings.DestinationHelp, Destination));

            _url = new StreamUrlRow(streaming);
            card.Add(_url.Row);
            Rows.Add(_url.Row);

            KeyText = new Label();
            KeyText.AddToClassList(ValueClass);
            KeyText.AddToClassList("vv-text-body");
            _keyText = new KeyedText(KeyText, text => KeyText.text = text);
            RegisterButton = Ui.Button(StreamingCardStrings.KeyRegister).Bind(new UiCommand(RegisterAsync));
            RemoveButton = Ui.Button(StreamingCardStrings.KeyRemove).Bind(new DangerCommand(
                new UiCommand(() => _streaming.SetStreamKey(string.Empty)),
                new ConfirmationRequest(StreamingCardStrings.KeyRemoveTitle, StreamingCardStrings.KeyRemoveBody, StreamingCardStrings.KeyRemoveConfirm)));
            var keyButtons = new VisualElement();
            keyButtons.AddToClassList(ButtonsClass);
            keyButtons.Add(RegisterButton);
            keyButtons.Add(RemoveButton);
            SettingRow key = Ui.SettingRow(StreamingCardStrings.Key, helpKey: StreamingCardStrings.KeyHelp);
            key.TextArea.Add(KeyText);
            key.Add(keyButtons);
            card.Add(key);
            Rows.Add(key);

            Codec = Ui.Segmented(StreamingCardStrings.CodecAv1, StreamingCardStrings.CodecH264);
            Codec.RegisterValueChangedCallback(evt => _streaming.SetOptions(_streaming.Options.Value.WithCodec((StreamingCodec)evt.newValue)));
            CodecRow = AddRow(card, StreamingCardStrings.Codec, StreamingCardStrings.CodecHelp, Codec);
            Rows.Add(CodecRow);

            Bitrate = Ui.Slider(null, MinMegabits, MaxMegabits, "Mbps");
            Bitrate.Step = MegabitStep;
            Bitrate.Decimals = 1;
            Bitrate.RegisterValueChangedCallback(evt => _streaming.SetOptions(_streaming.Options.Value.WithVideoBitrate(Bits(evt.newValue))));
            Rows.Add(AddRow(card, StreamingCardStrings.Bitrate, StreamingCardStrings.BitrateHelp, Bitrate));

            _test = new StreamTestRow(streaming);
            card.Add(_test.Row);
            Rows.Add(_test.Row);

            PanelLifetime.WhileAttached(this, Attach);
        }

        public Label Locked { get; }

        public Segmented Destination { get; }

        public TextInput Url => _url.Input;

        /// <summary>The warning that rtmp:// is not encrypted.</summary>
        public Label UrlNote => _url.Note;

        public Label KeyText { get; }

        public ActionButton RegisterButton { get; }

        public ActionButton RemoveButton { get; }

        public Segmented Codec { get; }

        public SettingRow CodecRow { get; }

        public ValueSlider Bitrate { get; }

        public ActionButton TestButton => _test.Button;

        public Label TestResult => _test.Result;

        private List<VisualElement> Rows { get; } = new List<VisualElement>();

        public static int Bits(float megabits)
        {
            return (int)(megabits * MegabitsToBits);
        }


        /// <summary>The warning under the URL; null for none. Pure.</summary>
        public static string UrlNoteKey(string url)
        {
            return StreamingOptions.IsUnencrypted(url) ? StreamingCardStrings.UrlUnencrypted : null;
        }

        /// <summary>The destination at a place of the choice: YouTube, Twitch, another server. Pure.</summary>
        public static StreamDestinationKind DestinationAt(int index)
        {
            return s_destinations[Math.Max(0, Math.Min(index, s_destinations.Length - 1))];
        }

        /// <summary>The place of a destination in the choice. Pure.</summary>
        public static int DestinationIndex(StreamDestinationKind kind)
        {
            return Math.Max(0, Array.IndexOf(s_destinations, kind));
        }

        /// <summary>The choice of destination, on this Card and on the quick settings.</summary>
        internal static Segmented DestinationChoice(IStreamingService streaming)
        {
            Segmented choice = Ui.Segmented(StreamingCardStrings.DestinationYouTube, StreamingCardStrings.DestinationTwitch, StreamingCardStrings.DestinationCustom);
            choice.RegisterValueChangedCallback(evt => streaming.SetOptions(streaming.Options.Value.WithDestination(DestinationAt(evt.newValue))));
            return choice;
        }

        /// <summary>Whether settings can change. Pure.</summary>
        public static bool Editable(StreamingState state)
        {
            return state == StreamingState.Idle || state == StreamingState.Failed;
        }

        /// <summary>A note under a row, hidden until it has something to say.</summary>
        internal static Label Note(VisualElement parent)
        {
            var note = new Label();
            note.AddToClassList(NoteClass);
            note.AddToClassList("vv-text-caption");
            note.style.display = DisplayStyle.None;
            parent.Add(note);
            return note;
        }

        private static SettingRow AddRow(Card card, string nameKey, string helpKey, VisualElement control)
        {
            SettingRow row = Ui.ControlRow(nameKey, control, helpKey: helpKey);
            card.Add(row);
            return row;
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            var subscriptions = new List<IDisposable>
            {
                _streaming.Options.Subscribe(_ => Show()),
                _streaming.State.Subscribe(_ => Show()),
            };
            Show();
            return new DisposeAll(subscriptions);
        }

        /// <summary>
        /// Asks for the stream key in a masked field and hands it to <paramref name="streaming"/>, from the
        /// streaming Card or the quick settings (setup.md 16): null when nothing was entered (or there are no
        /// dialogs), otherwise whether it was registered. The key is never kept or shown here.
        /// </summary>
        /// <summary>
        /// The key button's text: "Change…" once a key is registered, as registering again replaces it (user's
        /// question, 2026-12-29), otherwise "Register…". Pure.
        /// </summary>
        public static string KeyButtonOf(bool registered)
        {
            return registered ? StreamingCardStrings.KeyChange : StreamingCardStrings.KeyRegister;
        }

        /// <summary>The key dialog's title, text, and button: changing says the key in use is replaced. Pure.</summary>
        public static (string Title, string Body, string Confirm) KeyDialogOf(bool registered)
        {
            return registered
                ? (StreamingCardStrings.KeyChangeTitle, StreamingCardStrings.KeyChangeBody, StreamingCardStrings.KeyChangeConfirm)
                : (StreamingCardStrings.KeyDialogTitle, StreamingCardStrings.KeyDialogBody, StreamingCardStrings.KeyDialogConfirm);
        }

        public static async Task<bool?> RegisterKeyAsync(IStreamingService streaming, IDialogService dialogs, CancellationToken cancellationToken)
        {
            if (dialogs == null)
            {
                return null;
            }

            (string title, string body, string confirm) = KeyDialogOf(streaming.Options.Value.KeyRegistered);
            string key = await dialogs.AskSecretAsync(title, body, StreamingCardStrings.KeyDialogField, confirm, cancellationToken);
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            return streaming.SetStreamKey(key);
        }

        private async Task RegisterAsync(CancellationToken cancellationToken)
        {
            bool? registered = await RegisterKeyAsync(_streaming, _services?.Dialogs, cancellationToken);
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
            RegisterButton.TextKey = KeyButtonOf(registered);
            RemoveButton.style.display = registered ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Show()
        {
            StreamingOptions options = _streaming.Options.Value;
            bool editable = Editable(_streaming.State.Value);
            foreach (VisualElement row in Rows)
            {
                row.SetEnabled(editable);
            }

            _lockedText.Key = editable ? null : StreamingCardStrings.Locked;
            Locked.style.display = editable ? DisplayStyle.None : DisplayStyle.Flex;

            Destination.SetValueWithoutNotify(DestinationIndex(options.Destination));
            _url.Show(options);
            _test.Show(options);

            ShowKey(null);
            Codec.SetItemEnabled((int)StreamingCodec.Av1, options.Av1Available);
            Codec.SetValueWithoutNotify((int)options.Codec);
            CodecRow.DescriptionKey = options.Av1Available ? null : StreamingCardStrings.CodecNoAv1;
            Bitrate.HighValue = StreamDestination.MaxVideoBitrateOf(options.Destination) / MegabitsToBits;
            Bitrate.SetValueWithoutNotify(options.VideoBitrate / MegabitsToBits);
        }
    }
}
