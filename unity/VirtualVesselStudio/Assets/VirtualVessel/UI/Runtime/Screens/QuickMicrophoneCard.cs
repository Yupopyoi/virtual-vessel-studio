using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Step "Microphone" of the quick settings (setup.md 16.5): its device and muting, as on the audio Card
    /// (setup.md 11), with its state and what to do about a problem. The gain, the meter, hearing it, and the
    /// noise reduction are on the audio Card.
    /// </summary>
    public sealed class QuickMicrophoneCard : VisualElement
    {
        public const string UssClass = "vv-quick-microphone";

        private readonly IAudioService _audio;
        private readonly IAudioSource _microphone;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private ILocalizer _localizer;

        /// <param name="audio">The audio, which has the microphone's source (<see cref="CanShow"/>).</param>
        public QuickMicrophoneCard(IAudioService audio)
        {
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _microphone = audio.Sources.First(source => source.Role == AudioSourceRole.Microphone);
            AddToClassList(UssClass);
            Card card = Ui.Card(AudioStrings.NameOf(AudioSourceRole.Microphone));
            Add(card);

            Status = Ui.Chip(StatusKind.Idle, AudioStrings.Off);
            card.HeaderEnd.Add(Status);
            Step = new QuickStep(card, Status, QuickStepNeed.Recommended);
            _problem = new Label();
            _problem.AddToClassList(CaptureSourceCard.ProblemClass);
            _problem.AddToClassList("vv-text-body");
            _problemText = new KeyedText(_problem, text =>
            {
                _problem.text = text;
                _problem.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            card.Add(_problem);

            Devices = Ui.Select(null);
            Devices.RegisterValueChangedCallback(evt => _microphone.SetOptions(_microphone.Options.Value.WithDevice(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue)));
            card.Add(Ui.ControlRow(AudioStrings.Device, Devices, helpKey: AudioStrings.DeviceHelp));

            Mute = new SwitchToggle();
            Mute.RegisterValueChangedCallback(evt => _microphone.SetOptions(_microphone.Options.Value.WithMuted(evt.newValue)));
            card.Add(Ui.ControlRow(AudioStrings.Mute, Mute, helpKey: AudioStrings.MuteHelp));

            PanelLifetime.WhileAttached(this, Attach);
            PanelLifetime.OnLocaleChanged(this, Show);
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        public SelectField Devices { get; }

        public SwitchToggle Mute { get; }

        /// <summary>Whether <paramref name="audio"/> has the microphone's source. Pure.</summary>
        public static bool CanShow(IAudioService audio)
        {
            return audio?.Sources != null && audio.Sources.Any(source => source.Role == AudioSourceRole.Microphone);
        }

        private IDisposable Attach(UiServices services)
        {
            _localizer = services?.Localizer;
            Show();

            // The audio Card refreshes the devices while the screen is open.
            return new DisposeAll(new List<IDisposable>
            {
                _microphone.State.Subscribe(_ => Show()),
                _microphone.Problem.Subscribe(_ => Show()),
                _microphone.Options.Subscribe(_ => Show()),
                _audio.InputDevices.Subscribe(_ => Show()),
            });
        }

        private void Show()
        {
            AudioSourceOptions options = _microphone.Options.Value;
            (StatusKind kind, string stateKey, string problemKey) = AudioCard.Describe(_microphone.State.Value, _microphone.Problem.Value, options.Muted);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            Devices.SetChoices(AudioCard.Choices(_audio.InputDevices.Value, options.DeviceId, AudioCard.UnlistedName(_localizer, options.DeviceId)));
            Devices.SetValueWithoutNotify(options.DeviceId ?? string.Empty);
            Mute.SetValueWithoutNotify(options.Muted);
            Step.Notify();
        }
    }
}
