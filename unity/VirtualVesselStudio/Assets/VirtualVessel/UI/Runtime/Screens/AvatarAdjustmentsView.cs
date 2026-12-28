using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The parts of the avatar card for the avatar on the stream that the user can change
    /// (<see cref="IAvatarService.Adjustments"/>; setup.md 5): how much it moves while standing still, the
    /// sway of its hair and clothes, and which clip each expression shows. Each section but the first shows
    /// only when the avatar offers it.
    /// </summary>
    public sealed class AvatarAdjustmentsView : VisualElement
    {
        public const string UssClass = "vv-avatar-adjustments";
        public const string SectionClass = UssClass + "__section";
        public const string TitleClass = UssClass + "__title";

        // The sliders run in percent of the tuning's range, in steps of 10.
        private const float PercentPerUnit = 100f;

        private static readonly Dictionary<AvatarExpression, string> s_expressionKeys = new Dictionary<AvatarExpression, string>
        {
            [AvatarExpression.Happy] = AvatarStrings.ExpressionHappy,
            [AvatarExpression.Angry] = AvatarStrings.ExpressionAngry,
            [AvatarExpression.Sad] = AvatarStrings.ExpressionSad,
            [AvatarExpression.Surprised] = AvatarStrings.ExpressionSurprised,
        };

        private readonly IAvatarService _avatars;
        private readonly VisualElement _motion;
        private readonly VisualElement _sway;
        private readonly VisualElement _swayPart;
        private SwayTuning _shownSway = new SwayTuning();
        private readonly VisualElement _expressions;
        private readonly VisualElement _expressionRows;
        private readonly Dictionary<AvatarExpression, SelectField> _selects = new Dictionary<AvatarExpression, SelectField>();

        public AvatarAdjustmentsView(IAvatarService avatars)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            AddToClassList(UssClass);

            // Every avatar moves while standing still, so this section shows for each one.
            _motion = Section(AvatarStrings.Motion, AvatarStrings.MotionHelp);
            Breathing = MotionSlider(AvatarStrings.MotionBreathing, AvatarStrings.MotionBreathingHelp);
            Shift = MotionSlider(AvatarStrings.MotionShift, AvatarStrings.MotionShiftHelp);
            Follow = MotionSlider(AvatarStrings.MotionFollow, AvatarStrings.MotionFollowHelp);
            Add(_motion);

            _sway = Section(AvatarStrings.Sway, AvatarStrings.SwayHelp);
            Softness = Slider(AvatarStrings.SwaySoftness, AvatarStrings.SwaySoftnessHelp, value => SetSway(value, Weight.value));
            Weight = Slider(AvatarStrings.SwayWeight, AvatarStrings.SwayWeightHelp, value => SetSway(Softness.value, value));
            _sway.Add(Softness);
            _sway.Add(Weight);

            // Each part's change on top of the whole, one part at a time so a model with many parts stays short.
            _swayPart = new VisualElement();
            SwayPart = Ui.Select(null);
            SwayPart.RegisterValueChangedCallback(_ => ShowSwayPart());
            _swayPart.Add(Ui.ControlRow(AvatarStrings.SwayPart, SwayPart, helpKey: AvatarStrings.SwayPartHelp));
            PartSoftness = Slider(AvatarStrings.SwaySoftness, AvatarStrings.SwayPartSoftnessHelp, value => SetSwayPart(value, PartWeight.value));
            PartWeight = Slider(AvatarStrings.SwayWeight, AvatarStrings.SwayPartWeightHelp, value => SetSwayPart(PartSoftness.value, value));
            _swayPart.Add(PartSoftness);
            _swayPart.Add(PartWeight);
            PartReset = Ui.Button(AvatarStrings.SwayPartReset).WithTooltip(AvatarStrings.SwayPartResetHelp);
            PartReset.clicked += () => SetSwayPart(0f, 0f);
            var resetRow = new VisualElement();
            resetRow.AddToClassList(AvatarLookView.ResetRowClass);
            resetRow.Add(PartReset);
            _swayPart.Add(resetRow);
            _sway.Add(_swayPart);
            Add(_sway);

            _expressions = Section(AvatarStrings.Expressions, AvatarStrings.ExpressionsHelp);
            _expressionRows = new VisualElement();
            _expressions.Add(_expressionRows);
            Add(_expressions);

            Look = new AvatarLookView(avatars);
            Add(Look);
            Show(null);
        }

        /// <summary>How much the avatar breathes, in percent.</summary>
        public ValueSlider Breathing { get; }

        /// <summary>How much the avatar shifts its weight between the feet, in percent.</summary>
        public ValueSlider Shift { get; }

        /// <summary>How much the hips follow the torso, in percent.</summary>
        public ValueSlider Follow { get; }

        public ValueSlider Softness { get; }

        public ValueSlider Weight { get; }

        /// <summary>The swaying part whose own change <see cref="PartSoftness"/> and <see cref="PartWeight"/> show.</summary>
        public SelectField SwayPart { get; }

        public ValueSlider PartSoftness { get; }

        public ValueSlider PartWeight { get; }

        public ActionButton PartReset { get; }

        /// <summary>The look and meshes of the avatar in use.</summary>
        public AvatarLookView Look { get; }

        /// <summary>The clip choice of each expression the avatar offers, for tests.</summary>
        public IReadOnlyDictionary<AvatarExpression, SelectField> ExpressionChoices => _selects;

        /// <summary>
        /// The choices of an expression's list: "none" first, then the avatar's clips by the names their
        /// authors gave, which are not translated. Pure.
        /// </summary>
        public static IReadOnlyList<SelectChoice> ClipChoices(IReadOnlyList<string> clips)
        {
            var choices = new List<SelectChoice> { SelectChoice.FromKey(string.Empty, AvatarStrings.ExpressionNone) };
            foreach (string clip in clips ?? Array.Empty<string>())
            {
                choices.Add(SelectChoice.FromText(clip, clip));
            }

            return choices;
        }

        /// <summary>Shows what <paramref name="adjustments"/> offers; nothing for null (no avatar on the stream).</summary>
        public void Show(AvatarAdjustments adjustments)
        {
            Look?.Show(adjustments);
            _motion.style.display = adjustments != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (adjustments != null)
            {
                Breathing.SetValueWithoutNotify(adjustments.Idle.Breathing * PercentPerUnit);
                Shift.SetValueWithoutNotify(adjustments.Idle.Shift * PercentPerUnit);
                Follow.SetValueWithoutNotify(adjustments.Idle.Follow * PercentPerUnit);
            }

            bool sway = adjustments != null && adjustments.HasSway;
            _sway.style.display = sway ? DisplayStyle.Flex : DisplayStyle.None;
            if (sway)
            {
                _shownSway = adjustments.Sway;
                Softness.SetValueWithoutNotify(adjustments.Sway.Softness * PercentPerUnit);
                Weight.SetValueWithoutNotify(adjustments.Sway.Weight * PercentPerUnit);
                ShowSwayParts(adjustments.SwayParts);
            }

            bool expressions = adjustments != null && adjustments.Choosable.Count > 0 && adjustments.Clips.Count > 0;
            _expressions.style.display = expressions ? DisplayStyle.Flex : DisplayStyle.None;
            if (!expressions)
            {
                return;
            }

            IReadOnlyList<SelectChoice> choices = ClipChoices(adjustments.Clips);
            foreach (AvatarExpression expression in adjustments.Choosable)
            {
                if (!_selects.TryGetValue(expression, out SelectField select))
                {
                    if (!s_expressionKeys.TryGetValue(expression, out string key))
                    {
                        continue;
                    }

                    AvatarExpression chosenFor = expression;
                    select = Ui.Select(null);
                    select.RegisterValueChangedCallback(evt => _avatars.SetExpressionClip(chosenFor, string.IsNullOrEmpty(evt.newValue) ? null : evt.newValue));
                    _selects.Add(expression, select);
                    _expressionRows.Add(Ui.ControlRow(key, select));
                }

                select.SetChoices(choices);
                select.SetValueWithoutNotify(adjustments.Chosen.TryGetValue(expression, out string clip) && clip != null ? clip : string.Empty);
            }
        }

        // A part is worth choosing only when there are two: one part sways as the whole.
        private void ShowSwayParts(IReadOnlyList<string> parts)
        {
            bool several = parts.Count > 1;
            _swayPart.style.display = several ? DisplayStyle.Flex : DisplayStyle.None;
            if (!several)
            {
                return;
            }

            // Part names are the bones' names the model's author gave; they are not translated. The one part
            // the app names (SwayParts.Other) is shown in the user's language.
            string chosen = parts.Contains(SwayPart.value) ? SwayPart.value : parts[0];
            SwayPart.SetChoices(parts.Select(part => part == SwayParts.Other
                ? SelectChoice.FromKey(part, AvatarStrings.SwayPartOther)
                : SelectChoice.FromText(part, part)));
            SwayPart.SetValueWithoutNotify(chosen);
            ShowSwayPart();
        }

        private void ShowSwayPart()
        {
            SwayTuning own = _shownSway.PartOf(SwayPart.value);
            PartSoftness.SetValueWithoutNotify(own.Softness * PercentPerUnit);
            PartWeight.SetValueWithoutNotify(own.Weight * PercentPerUnit);
            PartReset.SetEnabled(!own.IsNeutral);
        }

        private ValueSlider MotionSlider(string labelKey, string helpKey)
        {
            ValueSlider slider = Ui.Slider(labelKey, 0f, IdlePose.MaxAmount * PercentPerUnit, "%");
            slider.HelpKey = helpKey;
            slider.Step = 10f;
            slider.RegisterValueChangedCallback(_ => SetIdle());
            _motion.Add(slider);
            return slider;
        }

        private void SetIdle()
        {
            _avatars.SetIdle(new IdleTuning
            {
                Breathing = Breathing.value / PercentPerUnit,
                Shift = Shift.value / PercentPerUnit,
                Follow = Follow.value / PercentPerUnit,
            });
        }

        private void SetSway(float softness, float weight)
        {
            _avatars.SetSway(_shownSway.WithWhole(softness / PercentPerUnit, weight / PercentPerUnit));
        }

        private void SetSwayPart(float softness, float weight)
        {
            _avatars.SetSway(_shownSway.WithPart(SwayPart.value, softness / PercentPerUnit, weight / PercentPerUnit));
        }

        /// <summary>A section with a bold heading and its help hint, shared with <see cref="AvatarLookView"/>.</summary>
        internal static VisualElement Section(string titleKey, string helpKey)
        {
            var section = new VisualElement();
            section.AddToClassList(SectionClass);
            var heading = new VisualElement();
            heading.AddToClassList(TitleClass);
            heading.Add(Ui.Text(titleKey, "vv-bold"));
            heading.Add(new HelpHint(helpKey));
            section.Add(heading);
            return section;
        }

        private static ValueSlider Slider(string labelKey, string helpKey, Action<float> changed)
        {
            ValueSlider slider = Ui.Slider(labelKey, SwayTuning.Min * PercentPerUnit, SwayTuning.Max * PercentPerUnit);
            slider.HelpKey = helpKey;
            slider.Step = 10f;
            slider.Signed = true;
            slider.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return slider;
        }
    }
}
