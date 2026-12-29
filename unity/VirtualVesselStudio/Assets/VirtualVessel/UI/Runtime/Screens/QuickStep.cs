using System;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>How much streaming needs a step (setup.md 16.1).</summary>
    public enum QuickStepNeed
    {
        /// <summary>Streaming waits for it: the ready Card says it is not ready.</summary>
        Required,

        /// <summary>Marked "Optional" as streaming goes on without it, but the ready Card names it (the microphone, user's request, 2026-12-29).</summary>
        Recommended,

        /// <summary>Marked "Optional" and never named by the ready Card.</summary>
        Optional,
    }

    /// <summary>
    /// One numbered step of the quick settings (setup.md 16.1): it puts "STEP n" before its Card's title, says
    /// "Optional" after it for a step streaming goes on without, and tells the ready Card when its state changes.
    /// </summary>
    public sealed class QuickStep
    {
        public const string NumberClass = "vv-quick-step__number";
        public const string OptionalClass = "vv-quick-step__optional";

        private readonly Label _number;
        private int _index;

        /// <param name="card">The step's Card, whose title band gets the number.</param>
        /// <param name="status">The step's state at the right of the title band; null for a step without one.</param>
        /// <param name="need">How much streaming needs the step.</param>
        public QuickStep(Card card, StatusChip status, QuickStepNeed need)
        {
            Card = card ?? throw new ArgumentNullException(nameof(card));
            Status = status;
            Need = need;

            _number = new Label();
            _number.AddToClassList(NumberClass);
            _number.AddToClassList("vv-mono");
            card.Header.Insert(1, _number);
            if (ShowsOptional(need))
            {
                Label optional = Ui.Text(QuickSettingsStrings.Optional, OptionalClass);
                card.Header.Insert(3, optional);
            }

            card.RegisterCallback<AttachToPanelEvent>(_ => ShowNumber());
            PanelLifetime.OnLocaleChanged(card, ShowNumber);
            ShowNumber();
        }

        /// <summary>Raised after the step's state may have changed.</summary>
        public event Action Changed;

        public Card Card { get; }

        public StatusChip Status { get; }

        public QuickStepNeed Need { get; }

        /// <summary>Whether the title band says "Optional": for every step streaming goes on without. Pure.</summary>
        public static bool ShowsOptional(QuickStepNeed need)
        {
            return need != QuickStepNeed.Required;
        }

        /// <summary>The step's place among those shown, from 0; shown as "STEP 1" for 0.</summary>
        public int Index
        {
            get => _index;
            set
            {
                _index = value;
                ShowNumber();
            }
        }

        /// <summary>The number as shown, for tests.</summary>
        public string NumberText => _number.text;

        /// <summary>Whether the step is ready: its state is Success (setup.md 16.1).</summary>
        public bool Ready => IsReady(Status?.Status);

        /// <summary>Whether a step with this state is ready to stream; a step without a state never is. Pure.</summary>
        public static bool IsReady(StatusKind? status)
        {
            return status == StatusKind.Success;
        }

        /// <summary>Tells the ready Card to look again; the step's Card calls it after showing its state.</summary>
        public void Notify()
        {
            Changed?.Invoke();
        }

        private void ShowNumber()
        {
            _number.text = StepIndicator.NumberText(UiServices.Find(Card)?.Localizer, _index);
        }
    }
}
