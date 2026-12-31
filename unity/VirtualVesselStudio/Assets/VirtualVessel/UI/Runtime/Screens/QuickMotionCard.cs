using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Step "How it moves" of the quick settings (setup.md 16.3): tracking's camera, whether it runs, whether the
    /// arms move and the hands too, mirroring, and the camera image with the tracked points. Each is the same setting as on the
    /// tracking Card, shown from the same service. The choice of the automatic motion is left to the tracking Card
    /// (user's request, 2026-12-29); while it moves the avatar, the step says so and offers nothing.
    /// </summary>
    public sealed class QuickMotionCard : VisualElement
    {
        public const string UssClass = "vv-quick-motion";

        /// <summary>The check's two pictures, side by side.</summary>
        public const string CheckViewsClass = UssClass + "__check-views";

        /// <summary>A picture with its name above it.</summary>
        public const string CheckViewClass = UssClass + "__check-view";

        private readonly IAvatarService _avatars;
        private readonly ITrackingSource _tracking;
        private readonly ICaptureDeviceSource _camera;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private readonly List<VisualElement> _trackingRows = new List<VisualElement>();

        /// <param name="avatars">The avatars, for whether the automatic motion moves them; null when tracking always does.</param>
        /// <param name="tracking">Tracking.</param>
        /// <param name="camera">The tracking camera; null leaves out choosing it.</param>
        /// <param name="stream">The stream's video, shown in the check beside the camera; null leaves it out.</param>
        public QuickMotionCard(IAvatarService avatars, ITrackingSource tracking, ICaptureDeviceSource camera, IStreamPreviewSource stream = null)
        {
            _avatars = avatars;
            _tracking = tracking ?? throw new ArgumentNullException(nameof(tracking));
            _camera = camera;
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.MotionTitle);
            Add(card);
            Status = Ui.Chip(StatusKind.Idle, TrackingStrings.Stopped);
            card.HeaderEnd.Add(Status);
            Step = new QuickStep(card, Status, QuickStepNeed.Required);

            _problem = new Label();
            _problem.AddToClassList(CaptureSourceCard.ProblemClass);
            _problem.AddToClassList("vv-text-body");
            _problemText = new KeyedText(_problem, text =>
            {
                _problem.text = text;
                _problem.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            card.Add(_problem);

            if (_camera != null)
            {
                Devices = Ui.Select(null);
                Devices.RegisterValueChangedCallback(evt => _camera.SelectDevice(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
                AddTrackingRow(card, DeviceRow.Build(TrackingStrings.Camera, TrackingStrings.CameraHelp, Devices, TrackingStrings.RefreshHelp, RefreshDevices, out ActionButton refresh));
                RefreshButton = refresh;
            }

            if (_tracking != null)
            {
                Track = new SwitchToggle();
                Track.RegisterValueChangedCallback(evt => TrackingCard.SetTracking(_tracking, _avatars, evt.newValue));
                AddTrackingRow(card, Ui.ControlRow(TrackingStrings.Track, Track, helpKey: TrackingStrings.TrackHelp));

                // Without the full body, which cannot be chosen yet: the tracking Card tells that it is coming.
                Range = Ui.Segmented(TrackingStrings.RangeTorso, TrackingStrings.RangeUpper);
                Range.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithBodyRange(TrackingCard.RangeAt(evt.newValue))));
                AddTrackingRow(card, Ui.ControlRow(TrackingStrings.Range, Range, helpKey: TrackingStrings.RangeHelp));

                Hands = new SwitchToggle();
                Hands.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithRegions(WithHands(_tracking.Options.Value.Regions, evt.newValue))));
                AddTrackingRow(card, Ui.ControlRow(QuickSettingsStrings.Hands, Hands, helpKey: QuickSettingsStrings.HandsHelp));

                Mirror = new SwitchToggle();
                Mirror.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithMirror(evt.newValue)));
                AddTrackingRow(card, Ui.ControlRow(TrackingStrings.Mirror, Mirror, helpKey: TrackingStrings.MirrorHelp));
            }

            if (_camera != null)
            {
                // To see that the camera and tracking work when wanted; folded at first (user's request, 2026-12-29).
                Check = Ui.Card(QuickSettingsStrings.Check, alternate: true, collapsible: true);
                Check.Expanded = false;
                // The camera with what tracking finds, and the stream's video with the avatar moving by it (user's
                // request, 2026-12-29), side by side, wrapping when narrow.
                var views = new VisualElement();
                views.AddToClassList(CheckViewsClass);
                views.Add(Labeled(QuickSettingsStrings.CheckCamera, new TrackingPreview(_tracking, _camera)));
                if (stream != null)
                {
                    StreamVideo = new StreamVideoPreview(stream);
                    views.Add(Labeled(QuickSettingsStrings.CheckAvatar, StreamVideo));
                }

                Check.Add(views);
                AddTrackingRow(card, Check);
            }

            PanelLifetime.WhileAttached(this, _ => Attach());
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        /// <summary>The tracking camera; absent without it.</summary>
        public SelectField Devices { get; }

        public ActionButton RefreshButton { get; }

        /// <summary>The camera image with the tracked points, and the stream's video, folding; absent without the camera.</summary>
        public Card Check { get; }

        /// <summary>The stream's video in the check; absent without it.</summary>
        public StreamVideoPreview StreamVideo { get; }

        /// <summary>Whether tracking runs, as <see cref="TrackingCard.Track"/>; absent without tracking.</summary>
        public SwitchToggle Track { get; }

        /// <summary>How much of the body moves, as <see cref="TrackingCard.Range"/>; absent without tracking.</summary>
        public Segmented Range { get; }

        /// <summary>Whether the hands are tracked, as the hands of <see cref="TrackingCard.HandsToggle"/>; absent without tracking.</summary>
        public SwitchToggle Hands { get; }

        /// <summary>Mirroring, as <see cref="TrackingCard.MirrorToggle"/>; absent without tracking.</summary>
        public SwitchToggle Mirror { get; }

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

        private static VisualElement Labeled(string nameKey, VisualElement view)
        {
            var box = new VisualElement();
            box.AddToClassList(CheckViewClass);
            box.Add(Ui.Text(nameKey, "vv-text-caption"));
            box.Add(view);
            return box;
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
            Devices.SetChoices(TrackingCard.CameraChoices(_camera.Devices));
            Devices.SetValueWithoutNotify(_camera.SelectedDeviceId ?? string.Empty);
        }

        private void Show()
        {
            AvatarMotion? motion = _avatars?.Motion.Value;
            (StatusKind kind, string stateKey, string problemKey) = Describe(motion, _tracking?.State.Value, _tracking?.Problem.Value ?? TrackingProblem.None);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            if (_tracking != null)
            {
                Track.SetValueWithoutNotify(_tracking.State.Value != TrackingState.Stopped);
                Range.SetValueWithoutNotify(TrackingCard.IndexOf(_tracking.Options.Value.BodyRange));
                Hands.SetEnabled(_tracking.Options.Value.BodyRange != BodyRange.FaceAndTorso);
                Hands.SetValueWithoutNotify((_tracking.Options.Value.ActiveRegions & TrackingRegions.Hands) != 0);
                Mirror.SetValueWithoutNotify(_tracking.Options.Value.Mirror);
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
