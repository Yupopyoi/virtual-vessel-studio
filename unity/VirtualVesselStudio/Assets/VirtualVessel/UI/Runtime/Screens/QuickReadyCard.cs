using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Commands;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The last Card of the quick settings (setup.md 16.7): whether the steps needed to stream are ready, which
    /// are not, and the way to the live screen.
    /// </summary>
    public sealed class QuickReadyCard : VisualElement
    {
        public const string UssClass = "vv-quick-ready";
        public const string MessageClass = UssClass + "__message";

        private readonly IReadOnlyList<QuickStep> _steps;
        private ILocalizer _localizer;

        /// <param name="steps">The steps above, in order, numbered already.</param>
        /// <param name="openLive">Opens the live screen; null leaves out the button.</param>
        public QuickReadyCard(IReadOnlyList<QuickStep> steps, Action openLive)
        {
            _steps = steps ?? throw new ArgumentNullException(nameof(steps));
            AddToClassList(UssClass);
            Card card = Ui.Card(QuickSettingsStrings.ReadyTitle);
            Add(card);
            Status = Ui.Chip(StatusKind.Warning, QuickSettingsStrings.Ready);
            card.HeaderEnd.Add(Status);

            Message = new Label();
            Message.AddToClassList(MessageClass);
            Message.AddToClassList("vv-text-body");
            card.Add(Message);

            if (openLive != null)
            {
                GoLive = Ui.Button(QuickSettingsStrings.GoLive, ButtonVariant.Primary).Bind(new UiCommand(openLive));
                card.Add(GoLive);
            }

            PanelLifetime.WhileAttached(this, Attach);
            PanelLifetime.OnLocaleChanged(this, Show);
        }

        public StatusChip Status { get; }

        /// <summary>That all is ready, or the steps not ready yet.</summary>
        public Label Message { get; }

        /// <summary>Opens the live screen; absent without a way there.</summary>
        public ActionButton GoLive { get; }

        /// <summary>The indexes of the steps needed to stream that are not ready, in order. Pure.</summary>
        public static IReadOnlyList<int> MissingSteps(IEnumerable<(bool Required, bool Ready)> steps)
        {
            return steps.Select((step, index) => (step, index)).Where(s => s.step.Required && !s.step.Ready).Select(s => s.index).ToList();
        }

        /// <summary>
        /// The message: that all is ready, or "Not set yet: STEP 1 Avatar, STEP 5 Streaming". <paramref name="text"/>
        /// gives a string's text, with its values; without one the keys and numbers stand as they are. Pure.
        /// </summary>
        public static string MessageOf(IReadOnlyList<(string Number, string TitleKey)> missing, Func<string, (string Name, object Value)[], string> text)
        {
            if (missing.Count == 0)
            {
                return text(QuickSettingsStrings.ReadyText, Array.Empty<(string, object)>());
            }

            string separator = text(QuickSettingsStrings.Separator, Array.Empty<(string, object)>());
            string steps = string.Join(separator, missing.Select(step => step.Number + " " + text(step.TitleKey, Array.Empty<(string, object)>())));
            return text(QuickSettingsStrings.Missing, new (string, object)[] { ("steps", steps) });
        }

        private IDisposable Attach(UiServices services)
        {
            _localizer = services?.Localizer;
            foreach (QuickStep step in _steps)
            {
                step.Changed += Show;
            }

            Show();
            return new DisposeAction(() =>
            {
                foreach (QuickStep step in _steps)
                {
                    step.Changed -= Show;
                }
            });
        }

        private void Show()
        {
            IReadOnlyList<int> missing = MissingSteps(_steps.Select(step => (step.Required, step.Ready)));
            Status.Status = missing.Count == 0 ? StatusKind.Success : StatusKind.Warning;
            Status.TextKey = missing.Count == 0 ? QuickSettingsStrings.Ready : QuickSettingsStrings.NotReady;

            Message.text = MessageOf(missing.Select(index => (StepIndicator.NumberText(_localizer, _steps[index].Index), _steps[index].Card.TitleKey)).ToList(), Text);
        }

        private string Text(string key, (string Name, object Value)[] args)
        {
            if (_localizer == null)
            {
                return key;
            }

            return args.Length == 0 ? _localizer.Get(key) : _localizer.Get(key, args);
        }
    }
}
