using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Tracking on the setup screen (docs/&lt;lang&gt;/ui/screens/setup.md 4): turning it on and off, the
    /// tracking camera, and the camera image with the tracked points to check it works. Shows the
    /// source and the camera directly; changes go to them, and they save them.
    /// </summary>
    public sealed class TrackingCard : VisualElement
    {
        public const string UssClass = "vv-tracking-card";
        public const string PartsClass = UssClass + "__parts";
        public const string LoadClass = UssClass + "__load";
        public const string TogglesClass = UssClass + "__toggles";

        /// <summary>How often the load line is sampled: often enough to follow, slow enough to read.</summary>
        public const long LoadIntervalMs = 1000;

        /// <summary>How often the points are redrawn, about the camera's rate.</summary>
        public const long RedrawIntervalMs = 33;

        private readonly ITrackingSource _tracking;
        private readonly ICaptureDeviceSource _camera;
        private readonly IAvatarService _avatars;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private readonly Label _noVideo;
        private readonly Label _parts;
        private readonly Label _load;
        private ILocalizer _localizer;

        /// <param name="avatars">The avatars, for how much the one on the stream shakes; null shows "—".</param>
        public TrackingCard(ITrackingSource tracking, ICaptureDeviceSource camera, IAvatarService avatars = null)
        {
            _tracking = tracking ?? throw new ArgumentNullException(nameof(tracking));
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
            _avatars = avatars;
            AddToClassList(UssClass);
            AddToClassList(CaptureSourceCard.UssClass);
            Card card = Ui.Card(TrackingStrings.Title);
            Add(card);

            Status = Ui.Chip(StatusKind.Idle, TrackingStrings.Stopped);
            card.HeaderEnd.Add(Status);
            _problem = new Label();
            _problem.AddToClassList(CaptureSourceCard.ProblemClass);
            _problem.AddToClassList("vv-text-body");
            _problemText = new KeyedText(_problem, text =>
            {
                _problem.text = text;
                _problem.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            });
            card.Add(_problem);

            // The camera image is shown as it is; the points are drawn over it, not into it.
            Preview = new Image { scaleMode = UnityEngine.ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            Preview.AddToClassList(CaptureSourceCard.PreviewClass);
            _noVideo = Ui.Text(CaptureStrings.NoVideo, CaptureSourceCard.PreviewEmptyClass, "vv-text-caption");
            Preview.Add(_noVideo);
            Overlay = new TrackingOverlay();
            Overlay.StretchToParentSize();
            Preview.Add(Overlay);
            card.Add(Preview);

            _parts = new Label();
            _parts.AddToClassList(PartsClass);
            _parts.AddToClassList("vv-text-body");
            card.Add(_parts);

            _load = new Label();
            _load.AddToClassList(LoadClass);
            _load.AddToClassList("vv-text-mono");
            card.Add(_load);

            AddOptions(card);

            PanelLifetime.WhileAttached(this, services => Attach(services?.Localizer));
        }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        /// <summary>What moves the avatar (avatar detailed design 7.12): tracking (0) or the automatic motion (1); absent without the avatars.</summary>
        public Segmented Motion { get; private set; }

        public SwitchToggle Track { get; private set; }

        /// <summary>What moves the avatar for a choice of <see cref="Motion"/>: tracking (0) or the automatic motion (1). Pure.</summary>
        public static AvatarMotion MotionAt(int index)
        {
            return index == 1 ? AvatarMotion.Auto : AvatarMotion.Tracking;
        }

        /// <summary>The choice of <see cref="Motion"/> for what moves the avatar. Pure.</summary>
        public static int MotionIndex(AvatarMotion motion)
        {
            return motion == AvatarMotion.Auto ? 1 : 0;
        }

        /// <summary>
        /// Turns tracking on or off, as <see cref="Track"/> does: on while the automatic motion moves the avatar
        /// goes back to tracking, which starts it (operation symmetry); <paramref name="avatars"/> may be null.
        /// </summary>
        public static void SetTracking(ITrackingSource tracking, IAvatarService avatars, bool on)
        {
            if (on && avatars?.Motion.Value == AvatarMotion.Auto)
            {
                avatars.SetMotion(AvatarMotion.Tracking);
            }
            else if (on)
            {
                tracking.Start();
            }
            else
            {
                tracking.Stop();
            }
        }

        /// <summary>Shows the camera image as in a mirror; the avatar follows the same setting.</summary>
        public SwitchToggle MirrorToggle { get; private set; }

        /// <summary>The body in depth (3D, 0) or only across and up (2D, 1).</summary>
        public Segmented Depth { get; private set; }

        /// <summary>The smoothing level, 1 (steadiest) to 10 (fastest).</summary>
        public ValueSlider Speed { get; private set; }

        /// <summary>What moves: the upper body (0); full body (1) is coming soon and cannot be chosen.</summary>
        public Segmented Range { get; private set; }

        public SwitchToggle FaceToggle { get; private set; }

        public SwitchToggle BodyToggle { get; private set; }

        /// <summary>Both hands and their fingers.</summary>
        public SwitchToggle HandsToggle { get; private set; }

        /// <summary>The Pose model by <see cref="PoseModel"/>: light (0) or standard (1).</summary>
        public Segmented Model { get; private set; }

        /// <summary>The load line as shown, for tests.</summary>
        public string LoadText => _load.text;

        public SelectField Devices { get; private set; }

        public Image Preview { get; }

        public TrackingOverlay Overlay { get; }

        /// <summary>The parts line as shown, for tests.</summary>
        public string PartsText => _parts.text;

        /// <summary>The chip and the explanation for a state: shape, color, and text together (design-system.md 3.4). Pure.</summary>
        public static (StatusKind Kind, string StateKey, string ProblemKey) Describe(TrackingState state, TrackingProblem problem)
        {
            return state switch
            {
                TrackingState.Stopped => (StatusKind.Idle, TrackingStrings.Stopped, null),
                TrackingState.Starting => (StatusKind.Idle, TrackingStrings.Starting, null),
                TrackingState.Running when problem == TrackingProblem.NoPerson => (StatusKind.Warning, TrackingStrings.NoPerson, TrackingStrings.ProblemNoPerson),
                TrackingState.Running => (StatusKind.Success, TrackingStrings.Running, null),
                TrackingState.Unavailable when problem == TrackingProblem.CameraNotChosen => (StatusKind.Warning, TrackingStrings.Waiting, TrackingStrings.ProblemChoose),
                TrackingState.Unavailable => (StatusKind.Warning, TrackingStrings.Waiting, TrackingStrings.ProblemNotFound),
                TrackingState.Error when problem == TrackingProblem.CameraInUse => (StatusKind.Error, TrackingStrings.Failed, TrackingStrings.ProblemInUse),
                _ => (StatusKind.Error, TrackingStrings.Failed, TrackingStrings.ProblemFailed),
            };
        }

        /// <summary>
        /// "Face ✓  Body ✓  Left hand –  Right hand ✓": a mark and a word per part, so being tracked is
        /// never told by color alone (design-system.md 9.1). Pure.
        /// </summary>
        public static string PartsLine(TrackingFrame frame, bool running, Func<string, string> text)
        {
            if (!running || frame == null)
            {
                return string.Empty;
            }

            return $"{Part(text(TrackingStrings.Face), frame.Face)}   {Part(text(TrackingStrings.Body), frame.Body)}   " +
                $"{Part(text(TrackingStrings.LeftHand), frame.LeftHand)}   {Part(text(TrackingStrings.RightHand), frame.RightHand)}";
        }

        /// <summary>
        /// The values of the load line: frames per second, images tracked per second, and the CPU and
        /// GPU shares, which say "—" when unknown. Numbers only, so they read the same in every language. Pure.
        /// </summary>
        public static (string Fps, string Rate, string Cpu, string Gpu) LoadValues(AppLoad load, double trackedPerSecond)
        {
            string gpu = double.IsNaN(load.GpuPercent) ? "—" : $"{load.GpuPercent:0}%";
            return ($"{load.FramesPerSecond:0}", $"{trackedPerSecond:0}", $"{load.CpuPercent:0}%", gpu);
        }

        /// <summary>
        /// How much the avatar shook, its most shaking part, such as "0.4 mm", or "—" when not measured
        /// (avatar detailed design 11). Numbers and units only, the same in every language. Pure.
        /// </summary>
        public static string ShakeText(AvatarShake shake)
        {
            float largest = shake.Largest;
            return float.IsNaN(largest) ? "—" : string.Format(CultureInfo.InvariantCulture, "{0:0.0} mm", largest);
        }

        /// <summary>The parts tracked for the switches of the face, the body, and both hands. Pure.</summary>
        public static TrackingRegions RegionsOf(bool face, bool body, bool hands)
        {
            return (face ? TrackingRegions.Face : TrackingRegions.None)
                | (body ? TrackingRegions.Body : TrackingRegions.None)
                | (hands ? TrackingRegions.Hands : TrackingRegions.None);
        }

        private static string Part(string name, TrackedPart part)
        {
            string mark = part.IsUsable ? "✓" : part.Status == TrackingStatus.Disabled ? "×" : "–";
            return $"{name} {mark}";
        }

        private IDisposable Attach(ILocalizer localizer)
        {
            _localizer = localizer;
            RefreshDevices();
            Show();
            ShowVideo(_camera.Texture.Value);
            IVisualElementScheduledItem redraw = schedule.Execute(Redraw).Every(RedrawIntervalMs);
            var sampler = new AppLoadSampler();
            sampler.Sample();
            IVisualElementScheduledItem load = schedule.Execute(() => ShowLoad(sampler.Sample())).Every(LoadIntervalMs);
            var subscriptions = new List<IDisposable>
            {
                _tracking.State.Subscribe(_ => Show()),
                _tracking.Problem.Subscribe(_ => Show()),
                _camera.Texture.Subscribe(ShowVideo),
                _camera.State.Subscribe(_ => Devices.SetValueWithoutNotify(_camera.SelectedDeviceId ?? string.Empty)),
                _tracking.Options.Subscribe(ShowOptions),
                _avatars?.Motion.Subscribe(_ => Show()) ?? new DisposeAction(() => { }),
                new DisposeAction(redraw.Pause),
                new DisposeAction(load.Pause),
                sampler,
            };
            return new DisposeAll(subscriptions);
        }

        private void Redraw()
        {
            bool running = _tracking.State.Value == TrackingState.Running;
            UnityEngine.Texture texture = Preview.image;
            UnityEngine.Rect image = texture == null
                ? default
                : TrackingOverlay.FitRect(Preview.contentRect.width, Preview.contentRect.height, texture.width, texture.height);
            Overlay.Show(running ? _tracking.Current : null, image);
            string parts = PartsLine(_tracking.Current, running, key => _localizer?.Get(key) ?? key);
            if (!string.Equals(_parts.text, parts, StringComparison.Ordinal))
            {
                _parts.text = parts;
            }
        }

        private void ShowLoad(AppLoad load)
        {
            (string fps, string rate, string cpu, string gpu) = LoadValues(load, _tracking.ObservationsPerSecond);
            string shake = ShakeText(_avatars?.Shake ?? AvatarShake.None);
            _load.text = _localizer?.Get(TrackingStrings.Load, ("fps", fps), ("rate", rate), ("cpu", cpu), ("gpu", gpu), ("shake", shake)) ?? $"{fps} fps · {rate} · CPU {cpu} · GPU {gpu} · {shake}";
        }

        /// <summary>The smoothing level a slider value stands for: the nearest whole level, kept within the levels. Pure.</summary>
        public static int LevelOf(float value)
        {
            return SmoothingLevel.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero));
        }

        private void ShowOptions(TrackingOptions options)
        {
            bool mirror = options.Mirror;
            MirrorToggle.SetValueWithoutNotify(mirror);
            Speed.SetValueWithoutNotify(options.Smoothing);
            Depth.SetValueWithoutNotify(options.BodyDepth == BodyDepth.Flat ? 1 : 0);
            Range.SetValueWithoutNotify(0);
            FaceToggle.SetValueWithoutNotify((options.Regions & TrackingRegions.Face) != 0);
            BodyToggle.SetValueWithoutNotify((options.Regions & TrackingRegions.Body) != 0);
            HandsToggle.SetValueWithoutNotify((options.Regions & TrackingRegions.Hands) != 0);
            Model.SetValueWithoutNotify((int)options.PoseModel);

            // The image and the points over it flip together; the caption inside is flipped back so it reads.
            Preview.style.scale = new Scale(new UnityEngine.Vector3(mirror ? -1f : 1f, 1f, 1f));
            _noVideo.style.scale = new Scale(new UnityEngine.Vector3(mirror ? -1f : 1f, 1f, 1f));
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
            (StatusKind kind, string stateKey, string problemKey) = Describe(_tracking.State.Value, _tracking.Problem.Value);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            Track.SetValueWithoutNotify(_tracking.State.Value != TrackingState.Stopped);
            Motion?.SetValueWithoutNotify(MotionIndex(_avatars.Motion.Value));
            ShowOptions(_tracking.Options.Value);
            Devices.SetValueWithoutNotify(_camera.SelectedDeviceId ?? string.Empty);
        }

        private void ShowVideo(UnityEngine.Texture texture)
        {
            Preview.image = texture;
            _noVideo.style.display = texture == null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The tracking's options, each a setting row that sets the tracking's options as it changes.
        private void AddOptions(Card card)
        {
            if (_avatars != null)
            {
                // The camera stops for the automatic motion and starts again for tracking (AvatarMotionLink).
                Motion = Ui.Segmented(TrackingStrings.MotionTracking, TrackingStrings.MotionAuto);
                Motion.RegisterValueChangedCallback(evt => _avatars.SetMotion(MotionAt(evt.newValue)));
                card.Add(Row(TrackingStrings.Motion, Motion, TrackingStrings.MotionHelp));
            }

            Track = new SwitchToggle();
            Track.RegisterValueChangedCallback(evt => SetTracking(_tracking, _avatars, evt.newValue));
            card.Add(Row(TrackingStrings.Track, Track, TrackingStrings.TrackHelp));

            MirrorToggle = new SwitchToggle();
            MirrorToggle.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithMirror(evt.newValue)));
            card.Add(Row(TrackingStrings.Mirror, MirrorToggle, TrackingStrings.MirrorHelp));

            // Full body is shown so users know it is coming, and cannot be chosen yet (tracking detailed design 6.5).
            Range = Ui.Segmented(TrackingStrings.RangeUpper, TrackingStrings.RangeFull);
            Range.SetItemEnabled(1, false);
            card.Add(Row(TrackingStrings.Range, Range, TrackingStrings.RangeHelp));

            // A part turned off is not inferred, which lowers the load (tracking detailed design 6.5).
            FaceToggle = Ui.Toggle(TrackingStrings.Face);
            BodyToggle = Ui.Toggle(TrackingStrings.Body);
            HandsToggle = Ui.Toggle(TrackingStrings.Hands);
            var parts = new VisualElement();
            parts.AddToClassList(TogglesClass);
            foreach (SwitchToggle toggle in new[] { FaceToggle, BodyToggle, HandsToggle })
            {
                toggle.RegisterValueChangedCallback(_ => _tracking.SetOptions(_tracking.Options.Value.WithRegions(RegionsOf(FaceToggle.value, BodyToggle.value, HandsToggle.value))));
                parts.Add(toggle);
            }

            card.Add(Row(TrackingStrings.Parts, parts, TrackingStrings.PartsHelp));

            // The camera sees depth poorly; 2D keeps only what it sees well (tracking detailed design 8.6).
            Depth = Ui.Segmented(TrackingStrings.Depth3D, TrackingStrings.Depth2D);
            Depth.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithBodyDepth(evt.newValue == 1 ? BodyDepth.Flat : BodyDepth.Tracked)));
            card.Add(Row(TrackingStrings.Depth, Depth, TrackingStrings.DepthHelp));

            // Fast and steady trade against each other; the user picks a level (tracking detailed design 8.2).
            Speed = Ui.Slider(null, SmoothingLevel.Min, SmoothingLevel.Max);
            Speed.Step = 1f;
            Speed.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithSmoothing(LevelOf(evt.newValue))));
            card.Add(Row(TrackingStrings.Speed, Speed, TrackingStrings.SpeedHelp));

            Model = Ui.Segmented(TrackingStrings.ModelLite, TrackingStrings.ModelFull);
            Model.RegisterValueChangedCallback(evt => _tracking.SetOptions(_tracking.Options.Value.WithPoseModel((PoseModel)evt.newValue)));
            card.Add(Row(TrackingStrings.Model, Model, TrackingStrings.ModelHelp));

            Devices = Ui.Select(null);
            Devices.RegisterValueChangedCallback(evt => _camera.SelectDevice(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
            card.Add(Row(TrackingStrings.Camera, Devices, TrackingStrings.CameraHelp));

            ActionButton refresh = Ui.Button(CaptureStrings.RefreshButton);
            refresh.clicked += RefreshDevices;
            card.Add(Row(CaptureStrings.Refresh, refresh, TrackingStrings.RefreshHelp));
        }

        private static SettingRow Row(string nameKey, VisualElement control, string helpKey = null)
        {
            return Ui.ControlRow(nameKey, control, helpKey: helpKey);
        }
    }
}
