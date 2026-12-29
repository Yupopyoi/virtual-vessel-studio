using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Step "How it moves" of the quick settings (setup.md 16.3): tracking or the automatic motion, and for
    /// tracking its camera, whether it runs, and whether the hands move. Each is the same setting as on the
    /// tracking Card, shown from the same service.
    /// </summary>
    public sealed class QuickMotionCard : VisualElement
    {
        public const string UssClass = "vv-quick-motion";

        private readonly IAvatarService _avatars;
        private readonly ITrackingSource _tracking;
        private readonly ICaptureDeviceSource _camera;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private readonly List<VisualElement> _trackingRows = new List<VisualElement>();

        /// <param name="avatars">The avatars; null leaves out the choice of motion, and tracking always moves the avatar.</param>
        /// <param name="tracking">Tracking; null leaves only the choice of motion.</param>
        /// <param name="camera">The tracking camera; null leaves out choosing it.</param>
        public QuickMotionCard(IAvatarService avatars, ITrackingSource tracking, ICaptureDeviceSource camera)
        {
            if (avatars == null && tracking == null)
            {
                throw new ArgumentException("The step needs avatars or tracking.", nameof(tracking));
            }

            _avatars = avatars;
            _tracking = tracking;
            _camera = tracking != null ? camera : null;
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.MotionTitle);
            Add(card);
            Status = Ui.Chip(StatusKind.Idle, TrackingStrings.Stopped);
            card.HeaderEnd.Add(Status);
            Step = new QuickStep(card, Status, required: true);

            _problem = new Label();
            _problem.AddToClassList(CaptureSourceCard.ProblemClass);
            _problem.AddToClassList("vv-text-body");
            _problemText = new KeyedText(_problem, text =>
            {
                _problem.text = text;
                _problem.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            card.Add(_problem);

            if (_avatars != null)
            {
                Motion = Ui.Segmented(TrackingStrings.MotionTracking, TrackingStrings.MotionAuto);
                Motion.RegisterValueChangedCallback(evt => _avatars.SetMotion(TrackingCard.MotionAt(evt.newValue)));
                card.Add(Ui.ControlRow(TrackingStrings.Motion, Motion, helpKey: TrackingStrings.MotionHelp));
            }

            if (_camera != null)
            {
                Devices = Ui.Select(null);
                Devices.RegisterValueChangedCallback(evt => _camera.SelectDevice(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
                AddTrackingRow(card, Ui.ControlRow(TrackingStrings.Camera, Devices, helpKey: TrackingStrings.CameraHelp));

                ActionButton refresh = Ui.Button(CaptureStrings.RefreshButton);
                refresh.clicked += RefreshDevices;
                AddTrackingRow(card, Ui.ControlRow(CaptureStrings.Refresh, refresh, helpKey: TrackingStrings.RefreshHelp));
            }

            if (_tracking != null)
            {
                Track = new SwitchToggle();
                Track.RegisterValueChangedCallback(evt => TrackingCard.SetTracking(_tracking, _avatars, evt.newValue));
                AddTrackingRow(card, Ui.ControlRow(TrackingStrings.Track, Track, helpKey: TrackingStrings.TrackHelp));

                Hands = new SwitchToggle();
                Hands.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithRegions(WithHands(_tracking.Options.Value.Regions, evt.newValue))));
                AddTrackingRow(card, Ui.ControlRow(QuickSettingsStrings.Hands, Hands, helpKey: QuickSettingsStrings.HandsHelp));
            }

            PanelLifetime.WhileAttached(this, _ => Attach());
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        /// <summary>What moves the avatar, as <see cref="TrackingCard.Motion"/>; absent without the avatars.</summary>
        public Segmented Motion { get; }

        /// <summary>The tracking camera; absent without it.</summary>
        public SelectField Devices { get; }

        /// <summary>Whether tracking runs, as <see cref="TrackingCard.Track"/>; absent without tracking.</summary>
        public SwitchToggle Track { get; }

        /// <summary>Whether the hands are tracked, as the hands of <see cref="TrackingCard.HandsToggle"/>; absent without tracking.</summary>
        public SwitchToggle Hands { get; }

        /// <summary>The rows shown only while tracking moves the avatar.</summary>
        public IReadOnlyList<VisualElement> TrackingRows => _trackingRows;

        /// <summary>
        /// Whether the tracking rows are offered: only while tracking moves the avatar, as the automatic motion
        /// runs without it (avatar detailed design 7.12). Pure.
        /// </summary>
        public static bool OffersTracking(AvatarMotion? motion)
        {
            return motion != AvatarMotion.Auto;
        }

        /// <summary>The regions with the hands put in or taken out, the others kept. Pure.</summary>
        public static TrackingRegions WithHands(TrackingRegions regions, bool hands)
        {
            return hands ? regions | TrackingRegions.Hands : regions & ~TrackingRegions.Hands;
        }

        /// <summary>
        /// The step's state (setup.md 16.1): Success for the automatic motion, which needs nothing more, otherwise
        /// the tracking state as on the tracking Card; without tracking, the tracking motion stays Idle. Pure.
        /// </summary>
        public static (StatusKind Kind, string StateKey, string ProblemKey) Describe(AvatarMotion? motion, TrackingState? state, TrackingProblem problem)
        {
            if (motion == AvatarMotion.Auto)
            {
                return (StatusKind.Success, QuickSettingsStrings.MotionAuto, null);
            }

            return state.HasValue ? TrackingCard.Describe(state.Value, problem) : (StatusKind.Idle, TrackingStrings.Stopped, null);
        }

        private void AddTrackingRow(Card card, VisualElement row)
        {
            card.Add(row);
            _trackingRows.Add(row);
        }

        private IDisposable Attach()
        {
            var subscriptions = new List<IDisposable>();
            if (_avatars != null)
            {
                subscriptions.Add(_avatars.Motion.Subscribe(_ => Show()));
            }

            if (_tracking != null)
            {
                subscriptions.Add(_tracking.State.Subscribe(_ => Show()));
                subscriptions.Add(_tracking.Problem.Subscribe(_ => Show()));
                subscriptions.Add(_tracking.Options.Subscribe(_ => Show()));
            }

            if (_camera != null)
            {
                RefreshDevices();
                subscriptions.Add(_camera.State.Subscribe(_ => Show()));
            }

            Show();
            return new DisposeAll(subscriptions);
        }

        private void RefreshDevices()
        {
            _camera.RefreshDevices();
            IReadOnlyList<CaptureDevice> devices = _camera.Devices;
            Devices.SetChoices(devices.Count > 0
                ? new[] { SelectChoice.FromKey(string.Empty, CaptureStrings.ChooseCamera) }.Concat(devices.Select(device => SelectChoice.FromText(device.Id, device.DisplayName)))
                : new[] { SelectChoice.FromKey(string.Empty, CaptureStrings.NoDevice) });
            Devices.SetValueWithoutNotify(_camera.SelectedDeviceId ?? string.Empty);
        }

        private void Show()
        {
            AvatarMotion? motion = _avatars?.Motion.Value;
            (StatusKind kind, string stateKey, string problemKey) = Describe(motion, _tracking?.State.Value, _tracking?.Problem.Value ?? TrackingProblem.None);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            Motion?.SetValueWithoutNotify(TrackingCard.MotionIndex(motion ?? AvatarMotion.Tracking));
            if (_tracking != null)
            {
                Track.SetValueWithoutNotify(_tracking.State.Value != TrackingState.Stopped);
                Hands.SetValueWithoutNotify((_tracking.Options.Value.Regions & TrackingRegions.Hands) != 0);
            }

            Devices?.SetValueWithoutNotify(_camera.SelectedDeviceId ?? string.Empty);
            DisplayStyle display = OffersTracking(motion) ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (VisualElement row in _trackingRows)
            {
                row.style.display = display;
            }

            Step.Notify();
        }
    }
}
