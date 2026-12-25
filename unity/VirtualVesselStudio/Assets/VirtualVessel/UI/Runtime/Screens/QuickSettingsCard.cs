using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.Video.Mascot;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the quick settings (docs/&lt;lang&gt;/ui/screens/setup.md 16).</summary>
    [StringKeys]
    public static class QuickSettingsStrings
    {
        public const string Title = "setup.quick.title";
        public const string Unavailable = "setup.quick.unavailable";
        public const string Where = "setup.quick.where";
        public const string WhereHelp = "setup.quick.where.help";
        public const string WhereApp = "setup.quick.where.app";
        public const string WhereDesktop = "setup.quick.where.desktop";
    }

    /// <summary>
    /// The settings used most, on the first page of the settings screen (setup.md 16): the avatar to use,
    /// where it is shown, what moves it, and whether tracking runs. Each is the same setting as on its own
    /// page, shown from the same service, so a change on either shows on both.
    /// </summary>
    public sealed class QuickSettingsCard : VisualElement
    {
        public const string UssClass = "vv-quick-settings";

        /// <summary>Where the avatar is shown: the app's own screen (0) or the desktop (1).</summary>
        public const int AppWindow = 0;
        public const int Desktop = 1;

        private readonly IAvatarService _avatars;
        private readonly IDesktopMascot _mascot;
        private readonly ITrackingSource _tracking;
        private readonly SettingRow _trackRow;
        private ILocalizer _localizer;
        private UiServices _services;
        private bool _busy;

        /// <param name="avatars">The avatars; null leaves out the avatar, where it is shown, and what moves it.</param>
        /// <param name="mascot">The desktop mascot; null (a PC that cannot show it) leaves out where the avatar is shown.</param>
        /// <param name="tracking">Tracking; null leaves out turning it on and off.</param>
        public QuickSettingsCard(IAvatarService avatars, IDesktopMascot mascot, ITrackingSource tracking)
        {
            _avatars = avatars;
            _mascot = avatars != null ? mascot : null;
            _tracking = tracking;
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.Title);
            Add(card);

            if (_avatars != null)
            {
                Choice = Ui.Select(null);
                Choice.RegisterValueChangedCallback(evt => _ = SelectAsync(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
                card.Add(Ui.ControlRow(AvatarStrings.Use, Choice, helpKey: AvatarStrings.UseHelp));
            }

            if (_mascot != null)
            {
                // Leaving is also in the mascot's own menu, as the app's window is minimized while it is out.
                Where = Ui.Segmented(QuickSettingsStrings.WhereApp, QuickSettingsStrings.WhereDesktop);
                Where.RegisterValueChangedCallback(evt => ShowOn(evt.newValue));
                card.Add(Ui.ControlRow(QuickSettingsStrings.Where, Where, helpKey: QuickSettingsStrings.WhereHelp));
            }

            if (_avatars != null)
            {
                Motion = Ui.Segmented(TrackingStrings.MotionTracking, TrackingStrings.MotionAuto);
                Motion.RegisterValueChangedCallback(evt => _avatars.SetMotion(TrackingCard.MotionAt(evt.newValue)));
                card.Add(Ui.ControlRow(TrackingStrings.Motion, Motion, helpKey: TrackingStrings.MotionHelp));
            }

            if (_tracking != null)
            {
                // The state beside the switch, as it may be waiting for a camera chosen on the avatar page.
                TrackStatus = Ui.Chip(StatusKind.Idle, TrackingStrings.Stopped);
                Track = new SwitchToggle();
                Track.RegisterValueChangedCallback(evt => TrackingCard.SetTracking(_tracking, _avatars, evt.newValue));
                var controls = new VisualElement();
                controls.AddToClassList(SettingRow.ControlsClass);
                controls.Add(TrackStatus);
                controls.Add(Track);
                _trackRow = Ui.ControlRow(TrackingStrings.Track, controls, helpKey: TrackingStrings.TrackHelp);
                card.Add(_trackRow);
            }

            PanelLifetime.WhileAttached(this, Attach);
        }

        /// <summary>The avatar to use; absent without the avatars.</summary>
        public SelectField Choice { get; }

        /// <summary>Where the avatar is shown (<see cref="AppWindow"/>, <see cref="Desktop"/>); absent without the mascot.</summary>
        public Segmented Where { get; }

        /// <summary>What moves the avatar, as <see cref="TrackingCard.Motion"/>; absent without the avatars.</summary>
        public Segmented Motion { get; }

        /// <summary>Whether tracking runs, as <see cref="TrackingCard.Track"/>; absent without tracking.</summary>
        public SwitchToggle Track { get; }

        public StatusChip TrackStatus { get; }

        /// <summary>The row of <see cref="Track"/>, shown only while tracking moves the avatar.</summary>
        public VisualElement TrackRow => _trackRow;

        /// <summary>
        /// Whether turning tracking on and off is offered: only while tracking moves the avatar, as the
        /// automatic motion runs without it (avatar detailed design 7.12). Pure.
        /// </summary>
        public static bool OffersTrack(AvatarMotion? motion)
        {
            return motion != AvatarMotion.Auto;
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _localizer = services?.Localizer;
            var subscriptions = new List<IDisposable>();
            if (_avatars != null)
            {
                subscriptions.Add(_avatars.Avatars.Subscribe(_ => Show()));
                subscriptions.Add(_avatars.CurrentAvatarId.Subscribe(_ => Show()));
                subscriptions.Add(_avatars.State.Subscribe(_ => Show()));
                subscriptions.Add(_avatars.Motion.Subscribe(_ => Show()));
            }

            if (_mascot != null)
            {
                subscriptions.Add(_mascot.Active.Subscribe(_ => Show()));
            }

            if (_tracking != null)
            {
                subscriptions.Add(_tracking.State.Subscribe(_ => Show()));
                subscriptions.Add(_tracking.Problem.Subscribe(_ => Show()));
            }

            Show();
            return new DisposeAll(subscriptions);
        }

        private void Show()
        {
            if (_avatars != null)
            {
                Choice.SetChoices(AvatarCard.Choices(_avatars.Avatars.Value));
                Choice.SetValueWithoutNotify(_avatars.CurrentAvatarId.Value ?? string.Empty);
                Choice.SetEnabled(!_busy);
                Motion.SetValueWithoutNotify(TrackingCard.MotionIndex(_avatars.Motion.Value));
            }

            if (_mascot != null)
            {
                bool active = _mascot.Active.Value;
                bool canEnter = DesktopMascotCard.CanEnter(_avatars.State.Value, active);
                Where.SetValueWithoutNotify(active ? Desktop : AppWindow);
                Where.SetItemEnabled(Desktop, canEnter || active);
                Where.TooltipKey = canEnter || active ? null : DesktopMascotStrings.NeedsAvatar;
            }

            if (_tracking != null)
            {
                (StatusKind kind, string stateKey, _) = TrackingCard.Describe(_tracking.State.Value, _tracking.Problem.Value);
                TrackStatus.Status = kind;
                TrackStatus.TextKey = stateKey;
                Track.SetValueWithoutNotify(_tracking.State.Value != TrackingState.Stopped);
                _trackRow.style.display = OffersTrack(_avatars?.Motion.Value) ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void ShowOn(int where)
        {
            if (where == Desktop && DesktopMascotCard.CanEnter(_avatars.State.Value, _mascot.Active.Value))
            {
                // False when it could not open; the choice then goes back to the app's screen.
                _mascot.Enter(DesktopMascotCard.Labels(_localizer));
            }
            else if (where == AppWindow)
            {
                _mascot.Leave();
            }

            Show();
        }

        private async Task SelectAsync(string avatarId)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            Show();
            try
            {
                await _avatars.SelectAsync(avatarId, CancellationToken.None);
            }
            catch (Exception exception)
            {
                _services?.Log?.Error("An avatar could not be chosen.", exception);
                _services?.ShowFailure?.Invoke(AvatarStrings.ProblemLoadFailed);
            }
            finally
            {
                _busy = false;
                Show();
            }
        }
    }
}
