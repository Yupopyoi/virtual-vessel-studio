using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the quick settings (docs/&lt;lang&gt;/ui/screens/setup.md 16).</summary>
    [StringKeys]
    public static class QuickSettingsStrings
    {
        public const string Title = "setup.quick.title";
        public const string Unavailable = "setup.quick.unavailable";
        public const string Optional = "setup.quick.optional";
        public const string Add = "setup.quick.add";
        public const string MotionTitle = "setup.quick.motion.title";
        public const string MotionAuto = "setup.quick.motion.auto";
        public const string Hands = "setup.quick.hands";
        public const string HandsHelp = "setup.quick.hands.help";
        public const string Check = "setup.quick.check";
        public const string CheckCamera = "setup.quick.check.camera";
        public const string CheckAvatar = "setup.quick.check.avatar";
        public const string ReadyWithout = "setup.quick.ready.without";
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
        public const string GoEditor = "setup.quick.ready.go-editor";
    }

    /// <summary>
    /// Step "Avatar" of the quick settings (setup.md 16.2): adding an avatar from a file or the sample, as on the
    /// registration tab, first as it is what a new user does first, and the avatar to use, the same setting as on
    /// the avatar page.
    /// Where it is shown is left to the desktop mascot's tab, as it does not change the stream.
    /// </summary>
    public sealed class QuickAvatarCard : VisualElement
    {
        public const string UssClass = "vv-quick-avatar";

        private readonly IAvatarService _avatars;
        private readonly AvatarOperations _operations;
        private readonly AvatarRegistering _registering;
        private readonly KeyedText _problemText;
        private readonly Label _problem;
        private UiServices _services;

        /// <param name="avatars">The avatars.</param>
        /// <param name="files">The file screen; null disables adding a model file.</param>
        /// <param name="sample">The sample model shipped with the application; null hides "Use the sample avatar".</param>
        /// <param name="operations">Runs avatar operations one at a time with the screen's other Cards; null for this Card's own.</param>
        public QuickAvatarCard(IAvatarService avatars, IFileDialog files = null, string sample = null, AvatarOperations operations = null)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            _operations = operations ?? new AvatarOperations();
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.Title);
            Add(card);
            Status = Ui.Chip(StatusKind.Idle, AvatarStrings.StateNone);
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

            // Added here, as on the registration tab, rather than on another page (user's request, 2026-12-29). The
            // file button is Secondary: the page's one Primary is "Go to the live screen".
            _registering = new AvatarRegistering(avatars, files, sample, _operations, ButtonVariant.Secondary);
            card.Add(Ui.ControlRow(QuickSettingsStrings.Add, _registering.Buttons, helpKey: AvatarStrings.RegisterHelp));

            Choice = Ui.Select(null);
            Choice.RegisterValueChangedCallback(evt => _ = SelectAsync(string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
            card.Add(Ui.ControlRow(AvatarStrings.Use, Choice, helpKey: AvatarStrings.UseHelp));

            PanelLifetime.WhileAttached(this, Attach);
        }

        public QuickStep Step { get; }

        public StatusChip Status { get; }

        /// <summary>The problem's explanation as shown, for tests.</summary>
        public string ProblemKey => _problemText.Key;

        /// <summary>The avatar to use.</summary>
        public SelectField Choice { get; }

        /// <summary>Registers a model file, as on the registration tab.</summary>
        public ActionButton FileButton => _registering.FileButton;

        /// <summary>Registers the shipped sample; hidden without one.</summary>
        public ActionButton SampleButton => _registering.SampleButton;

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _registering.Attach(services);
            var subscriptions = new List<IDisposable>
            {
                _avatars.Avatars.Subscribe(_ => Show()),
                _avatars.CurrentAvatarId.Subscribe(_ => Show()),
                _avatars.State.Subscribe(_ => Show()),
                _avatars.Problem.Subscribe(_ => Show()),
                _operations.Follow(Show),
            };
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
            _registering.Show();

            Step.Notify();
        }

        private Task SelectAsync(string avatarId)
        {
            return _operations.RunAsync(() => _avatars.SelectAsync(avatarId, CancellationToken.None), _services);
        }
    }
}
