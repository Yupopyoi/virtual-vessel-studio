using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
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
        public const string Optional = "setup.quick.optional";
        public const string Add = "setup.quick.add";
        public const string AddHelp = "setup.quick.add.help";
        public const string AddButton = "setup.quick.add.button";
        public const string MotionTitle = "setup.quick.motion.title";
        public const string MotionAuto = "setup.quick.motion.auto";
        public const string Hands = "setup.quick.hands";
        public const string HandsHelp = "setup.quick.hands.help";
        public const string StreamingSet = "setup.quick.streaming.set";
        public const string StreamingNoKey = "setup.quick.streaming.no-key";
        public const string StreamingNoUrl = "setup.quick.streaming.no-url";
        public const string RenderingTitle = "setup.quick.rendering.title";
        public const string ReadyTitle = "setup.quick.ready.title";
        public const string Ready = "setup.quick.ready.ready";
        public const string NotReady = "setup.quick.ready.not-ready";
        public const string ReadyText = "setup.quick.ready.ready.text";
        public const string Missing = "setup.quick.ready.missing";
        public const string Separator = "setup.quick.ready.separator";
        public const string GoLive = "setup.quick.ready.go";
    }

    /// <summary>
    /// Step "Avatar" of the quick settings (setup.md 16.2): the avatar to use, a way to the registration tab to
    /// add one, and where it is shown. Each is the same setting as on its own page, shown from the same service,
    /// so a change on either shows on both.
    /// </summary>
    public sealed class QuickAvatarCard : VisualElement
    {
        public const string UssClass = "vv-quick-avatar";

        /// <summary>Where the avatar is shown: the app's own screen (0) or the desktop (1).</summary>
        public const int AppWindow = 0;
        public const int Desktop = 1;

        private readonly IAvatarService _avatars;
        private readonly IDesktopMascot _mascot;
        private readonly AvatarOperations _operations;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private ILocalizer _localizer;
        private UiServices _services;

        /// <param name="avatars">The avatars.</param>
        /// <param name="mascot">The desktop mascot; null (a PC that cannot show it) leaves out where the avatar is shown.</param>
        /// <param name="openRegistration">Opens the avatar registration tab; null leaves out adding an avatar.</param>
        /// <param name="operations">Runs avatar operations one at a time with the screen's other Cards; null for this Card's own.</param>
        public QuickAvatarCard(IAvatarService avatars, IDesktopMascot mascot, Action openRegistration = null, AvatarOperations operations = null)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            _mascot = mascot;
            _operations = operations ?? new AvatarOperations();
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.Title);
            Add(card);
            Status = Ui.Chip(StatusKind.Idle, AvatarStrings.StateNone);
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

            Choice = Ui.Select(null);
            Choice.RegisterValueChangedCallback(evt => _ = SelectAsync(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
            card.Add(Ui.ControlRow(AvatarStrings.Use, Choice, helpKey: AvatarStrings.UseHelp));

            if (openRegistration != null)
            {
                AddButton = Ui.Button(QuickSettingsStrings.AddButton);
                AddButton.clicked += openRegistration;
                card.Add(Ui.ControlRow(QuickSettingsStrings.Add, AddButton, helpKey: QuickSettingsStrings.AddHelp));
            }

            if (_mascot != null)
            {
                // Leaving is also in the mascot's own menu, as the app's window is minimized while it is out.
                Where = Ui.Segmented(QuickSettingsStrings.WhereApp, QuickSettingsStrings.WhereDesktop);
                Where.RegisterValueChangedCallback(evt => ShowOn(evt.newValue));
                card.Add(Ui.ControlRow(QuickSettingsStrings.Where, Where, helpKey: QuickSettingsStrings.WhereHelp));
            }

            PanelLifetime.WhileAttached(this, Attach);
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        /// <summary>The avatar to use.</summary>
        public SelectField Choice { get; }

        /// <summary>Opens the registration tab; absent without a way there.</summary>
        public ActionButton AddButton { get; }

        /// <summary>Where the avatar is shown (<see cref="AppWindow"/>, <see cref="Desktop"/>); absent without the mascot.</summary>
        public Segmented Where { get; }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _localizer = services?.Localizer;
            var subscriptions = new List<IDisposable>
            {
                _avatars.Avatars.Subscribe(_ => Show()),
                _avatars.CurrentAvatarId.Subscribe(_ => Show()),
                _avatars.State.Subscribe(_ => Show()),
                _avatars.Problem.Subscribe(_ => Show()),
                _operations.Follow(Show),
            };
            if (_mascot != null)
            {
                subscriptions.Add(_mascot.Active.Subscribe(_ => Show()));
            }

            Show();
            return new DisposeAll(subscriptions);
        }

        private void Show()
        {
            (StatusKind kind, string stateKey, string problemKey) = AvatarCard.Describe(_avatars.State.Value, _avatars.Problem.Value);
            Status.Status = kind;
            Status.TextKey = stateKey;
            _problemText.Key = problemKey;
            Choice.SetChoices(AvatarCard.Choices(_avatars.Avatars.Value));
            Choice.SetValueWithoutNotify(_avatars.CurrentAvatarId.Value ?? string.Empty);
            Choice.SetEnabled(!_operations.Busy);

            if (_mascot != null)
            {
                bool active = _mascot.Active.Value;
                bool canEnter = DesktopMascotCard.CanEnter(_avatars.State.Value, active);
                Where.SetValueWithoutNotify(active ? Desktop : AppWindow);
                Where.SetItemEnabled(Desktop, canEnter || active);
                Where.TooltipKey = canEnter || active ? null : DesktopMascotStrings.NeedsAvatar;
            }

            Step.Notify();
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

        private Task SelectAsync(string avatarId)
        {
            return _operations.RunAsync(() => _avatars.SelectAsync(avatarId, CancellationToken.None), _services);
        }
    }
}
