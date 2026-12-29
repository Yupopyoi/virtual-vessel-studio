using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Capture;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Step "Capture (game screen)" of the quick settings (setup.md 16.4), which streaming does not need: whether it captures, the input, and the
    /// device, as on its own Card (setup.md 3), with the state, what to do about a problem, and refreshing the
    /// devices. The preview, the flips, and the sound are on its own Card. A device chosen here brings its sound
    /// with it, as there.
    /// </summary>
    public sealed class QuickCaptureCard : VisualElement
    {
        public const string UssClass = "vv-quick-capture";

        private readonly ICaptureDeviceSource _source;
        private readonly CaptureDeviceChoice _choice;
        private readonly KeyedText _problemText;
        private readonly Label _problem;

        /// <param name="source">The game screen's source, which also captures windows on this PC.</param>
        /// <param name="choice">The choice of its device, shared with its own Card, whose sound follows the device chosen.</param>
        public QuickCaptureCard(ICaptureDeviceSource source, CaptureDeviceChoice choice)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _choice = choice ?? throw new ArgumentNullException(nameof(choice));
            AddToClassList(UssClass);
            Card card = Ui.Card(CaptureStrings.GameTitle);
            Add(card);

            Status = Ui.Chip(StatusKind.Idle, CaptureStrings.Stopped);
            card.HeaderEnd.Add(Status);
            Step = new QuickStep(card, Status, required: false);
            _problem = new Label();
            _problem.AddToClassList(CaptureSourceCard.ProblemClass);
            _problem.AddToClassList("vv-text-body");
            _problemText = new KeyedText(_problem, text =>
            {
                _problem.text = text;
                _problem.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            card.Add(_problem);

            Capture = new SwitchToggle();
            Capture.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue)
                {
                    _source.Start();
                }
                else
                {
                    _source.Stop();
                }
            });
            card.Add(Ui.ControlRow(CaptureStrings.Capture, Capture, helpKey: CaptureStrings.CaptureHelp));

            Input = Ui.Select(null);
            Input.SetChoices(new[] { SelectChoice.FromKey(CaptureSourceCard.BoardInput, CaptureStrings.InputBoard), SelectChoice.FromKey(CaptureSourceCard.WindowInput, CaptureStrings.InputWindow) });
            Input.RegisterValueChangedCallback(evt => _choice.ChooseInput(evt.newValue == CaptureSourceCard.WindowInput));
            card.Add(Ui.ControlRow(CaptureStrings.Input, Input, helpKey: CaptureStrings.InputHelp));

            Devices = Ui.Select(null);
            Devices.RegisterValueChangedCallback(evt => _choice.Choose(evt.previousValue, evt.newValue));
            card.Add(Ui.ControlRow(CaptureStrings.Device, Devices, helpKey: CaptureStrings.DeviceHelp));

            // A game's window is often opened after the settings are.
            ActionButton refresh = Ui.Button(CaptureStrings.RefreshButton);
            refresh.clicked += RefreshDevices;
            card.Add(Ui.ControlRow(CaptureStrings.Refresh, refresh, helpKey: CaptureStrings.RefreshHelp));

            PanelLifetime.WhileAttached(this, _ => Attach());
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        public SwitchToggle Capture { get; }

        /// <summary>Capture board or window on this PC (<see cref="CaptureSourceCard.BoardInput"/>, <see cref="CaptureSourceCard.WindowInput"/>).</summary>
        public SelectField Input { get; }

        public SelectField Devices { get; }

        private IDisposable Attach()
        {
            RefreshDevices();
            _choice.Changed += Show;
            return new DisposeAll(new List<IDisposable>
            {
                _source.State.Subscribe(_ => Show()),
                _source.Problem.Subscribe(_ => Show()),
                new DisposeAction(() => _choice.Changed -= Show),
            });
        }

        private void RefreshDevices()
        {
            _source.RefreshDevices();
            Show();
        }

        private void Show()
        {
            _choice.FollowChosen();
            Input.SetValueWithoutNotify(_choice.Windows ? CaptureSourceCard.WindowInput : CaptureSourceCard.BoardInput);
            (StatusKind kind, string stateKey, string problemKey) = CaptureSourceCard.Describe(_source.State.Value, _source.Problem.Value, _choice.Windows);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            Capture.SetValueWithoutNotify(_source.State.Value != CaptureState.Stopped);
            _choice.ShowDevices(Devices);
            Step.Notify();
        }
    }
}
