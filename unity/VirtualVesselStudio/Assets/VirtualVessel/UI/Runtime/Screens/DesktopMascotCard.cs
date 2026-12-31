using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.Video.Mascot;

namespace VirtualVessel.UI.Screens
{
    [StringKeys]
    public static class DesktopMascotStrings
    {
        public const string Title = "setup.mascot.title";
        public const string Show = "setup.mascot.show";
        public const string ShowHelp = "setup.mascot.show.help";
        public const string ShowDescription = "setup.mascot.show.description";
        public const string ShowButton = "setup.mascot.show.button";
        public const string NeedsAvatar = "setup.mascot.needsavatar";
        public const string Unavailable = "setup.mascot.unavailable";
        public const string MenuLeave = "mascot.menu.leave";
        public const string MenuTopmost = "mascot.menu.topmost";
        public const string MenuLarger = "mascot.menu.larger";
        public const string MenuSmaller = "mascot.menu.smaller";
        public const string Tooltip = "mascot.tooltip";
    }

    /// <summary>
    /// Puts the avatar on the desktop alone (desktop mascot design). Only offered on a PC that can show it;
    /// the button works once an avatar is on the stream. Leaving is from the mascot's own menu or icon.
    /// </summary>
    public sealed class DesktopMascotCard : VisualElement
    {
        public const string UssClass = "vv-desktop-mascot-card";

        private readonly IDesktopMascot _mascot;
        private readonly IAvatarService _avatars;
        private readonly Label _needsAvatar;
        private ILocalizer _localizer;

        public DesktopMascotCard(IDesktopMascot mascot, IAvatarService avatars)
        {
            _mascot = mascot ?? throw new ArgumentNullException(nameof(mascot));
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            AddToClassList(UssClass);
            Card card = Ui.Card(DesktopMascotStrings.Title);
            Add(card);

            ShowButton = Ui.Button(DesktopMascotStrings.ShowButton, ButtonVariant.Primary);
            ShowButton.clicked += Enter;
            card.Add(Ui.ControlRow(DesktopMascotStrings.Show, ShowButton, DesktopMascotStrings.ShowDescription, DesktopMascotStrings.ShowHelp));
            _needsAvatar = Ui.Text(DesktopMascotStrings.NeedsAvatar, CaptureSourceCard.InfoClass, "vv-text-body");
            card.Add(_needsAvatar);

            // What moves the mascot, the same choice as in the tracking settings (user's request, 2026-12-30):
            // the mascot often moves by itself, without the camera.
            Motion = Ui.Segmented(TrackingStrings.MotionTracking, TrackingStrings.MotionAuto);
            Motion.RegisterValueChangedCallback(evt => _avatars.SetMotion(TrackingCard.MotionAt(evt.newValue)));
            card.Add(Ui.ControlRow(TrackingStrings.Motion, Motion, helpKey: TrackingStrings.MotionHelp));
            PanelLifetime.WhileAttached(this, services => Attach(services));
        }

        public ActionButton ShowButton { get; }

        /// <summary>What moves the avatar: tracking (0) or the automatic motion (1), as <see cref="TrackingCard.Motion"/>.</summary>
        public Segmented Motion { get; }

        /// <summary>Whether the mascot can go out now: an avatar is on the stream and it is not out already. Pure.</summary>
        public static bool CanEnter(AvatarState avatar, bool active)
        {
            return avatar == AvatarState.Ready && !active;
        }

        private IDisposable Attach(UiServices services)
        {
            _localizer = services?.Localizer;
            var subscriptions = new List<IDisposable>
            {
                _avatars.State.Subscribe(_ => Refresh()),
                _mascot.Active.Subscribe(_ => Refresh()),
                _avatars.Motion.Subscribe(_ => Refresh()),
            };
            return new DisposeAll(subscriptions);
        }

        private void Refresh()
        {
            bool avatar = _avatars.State.Value == AvatarState.Ready;
            ShowButton.SetEnabled(CanEnter(_avatars.State.Value, _mascot.Active.Value));
            _needsAvatar.style.display = avatar ? DisplayStyle.None : DisplayStyle.Flex;
            Motion.SetValueWithoutNotify(TrackingCard.MotionIndex(_avatars.Motion.Value));
        }

        private void Enter()
        {
            if (!CanEnter(_avatars.State.Value, _mascot.Active.Value))
            {
                return;
            }

            _mascot.Enter(Labels(_localizer));
        }

        /// <summary>The mascot's menu and icon text in the user's language; the keys without a localizer. Pure.</summary>
        public static MascotLabels Labels(ILocalizer localizer)
        {
            return new MascotLabels(
                Text(localizer, DesktopMascotStrings.MenuLeave),
                Text(localizer, DesktopMascotStrings.MenuTopmost),
                Text(localizer, DesktopMascotStrings.MenuLarger),
                Text(localizer, DesktopMascotStrings.MenuSmaller),
                Text(localizer, DesktopMascotStrings.Tooltip));
        }

        private static string Text(ILocalizer localizer, string key)
        {
            return localizer?.Get(key) ?? key;
        }
    }
}
