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
    /// are not, and the ways to the stream screen editor and the live screen.
    /// </summary>
    public sealed class QuickReadyCard : VisualElement
    {
        public const string UssClass = "vv-quick-ready";
        public const string MessageClass = UssClass + "__message";
        public const string WaysClass = UssClass + "__ways";

        private readonly IReadOnlyList<QuickStep> _steps;
        private ILocalizer _localizer;

        /// <param name="steps">The steps above, in order, numbered already.</param>
        /// <param name="openLive">Opens the live screen; null leaves out the button.</param>
        /// <param name="openEditor">Opens the stream screen editor; null leaves out the button.</param>
        public QuickReadyCard(IReadOnlyList<QuickStep> steps, Action openLive, Action openEditor = null)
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

            var ways = new VisualElement();
            ways.AddToClassList(WaysClass);
            card.Add(ways);
            if (openEditor != null)
            {
                // First, as the stream is arranged before it starts (user's request, 2026-12-30).
                GoEditor = Ui.Button(QuickSettingsStrings.GoEditor).Bind(new UiCommand(openEditor));
                ways.Add(GoEditor);
            }

            if (openLive != null)
            {
                GoLive = Ui.Button(QuickSettingsStrings.GoLive, ButtonVariant.Primary).Bind(new UiCommand(openLive));
                ways.Add(GoLive);
            }

            PanelLifetime.WhileAttached(this, Attach);
            PanelLifetime.OnLocaleChanged(this, Show);
        }

        public StatusChip Status { get; }

        /// <summary>That all is ready, or the steps not ready yet.</summary>
        public Label Message { get; }

        /// <summary>Opens the stream screen editor; absent without a way there.</summary>
        public ActionButton GoEditor { get; }

        /// <summary>Opens the live screen; absent without a way there.</summary>
        public ActionButton GoLive { get; }

        /// <summary>The steps it looks at, in the order shown.</summary>
        public IReadOnlyList<QuickStep> Steps => _steps;

        /// <summary>The indexes of the steps of <paramref name="need"/> that are not ready, in order. Pure.</summary>
        public static IReadOnlyList<int> NotReady(IEnumerable<(QuickStepNeed Need, bool Ready)> steps, QuickStepNeed need)
        {
            return steps.Select((step, index) => (step, index)).Where(s => s.step.Need == need && !s.step.Ready).Select(s => s.index).ToList();
        }

        /// <summary>
        /// The message: "Not set yet: STEP 1 Avatar, STEP 5 Streaming" while a required step is not ready; that all is
        /// ready, naming the recommended steps streaming goes on without, if any; or only that all is ready.
        /// <paramref name="text"/> gives a string's text, with its values; without one the keys and numbers stand as
        /// they are. Pure.
        /// </summary>
        public static string MessageOf(IReadOnlyList<(string Number, string TitleKey)> missing, IReadOnlyList<(string Number, string TitleKey)> without, Func<string, (string Name, object Value)[], string> text)
        {
            if (missing.Count > 0)
            {
                return text(QuickSettingsStrings.Missing, new (string, object)[] { ("steps", StepsOf(missing, text)) });
            }

            return without.Count > 0
                ? text(QuickSettingsStrings.ReadyWithout, new (string, object)[] { ("steps", StepsOf(without, text)) })
                : text(QuickSettingsStrings.ReadyText, Array.Empty<(string, object)>());
        }

        private static string StepsOf(IReadOnlyList<(string Number, string TitleKey)> steps, Func<string, (string Name, object Value)[], string> text)
        {
            string separator = text(QuickSettingsStrings.Separator, Array.Empty<(string, object)>());
            return string.Join(separator, steps.Select(step => step.Number + " " + text(step.TitleKey, Array.Empty<(string, object)>())));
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
            var steps = _steps.Select(step => (step.Need, step.Ready)).ToList();
            IReadOnlyList<int> missing = NotReady(steps, QuickStepNeed.Required);
            IReadOnlyList<int> without = NotReady(steps, QuickStepNeed.Recommended);
            Status.Status = missing.Count == 0 ? StatusKind.Success : StatusKind.Warning;
            Status.TextKey = missing.Count == 0 ? QuickSettingsStrings.Ready : QuickSettingsStrings.NotReady;
            Message.text = MessageOf(Named(missing), Named(without), Text);
        }

        private List<(string Number, string TitleKey)> Named(IReadOnlyList<int> indexes)
        {
            return indexes.Select(index => (StepIndicator.NumberText(_localizer, _steps[index].Index), _steps[index].Card.TitleKey)).ToList();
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
