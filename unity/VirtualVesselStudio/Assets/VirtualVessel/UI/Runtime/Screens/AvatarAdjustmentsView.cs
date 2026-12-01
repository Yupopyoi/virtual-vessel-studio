using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The parts of the avatar card for the avatar on the stream that the user can change
    /// (<see cref="IAvatarService.Adjustments"/>; setup.md 5): the sway of its hair and clothes, and which
    /// clip each expression shows. Each section shows only when the avatar offers it.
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
        private readonly VisualElement _sway;
        private readonly VisualElement _expressions;
        private readonly VisualElement _expressionRows;
        private readonly Dictionary<AvatarExpression, SelectField> _selects = new Dictionary<AvatarExpression, SelectField>();

        public AvatarAdjustmentsView(IAvatarService avatars)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            AddToClassList(UssClass);

            _sway = Section(AvatarStrings.Sway, AvatarStrings.SwayHelp);
            Softness = Slider(AvatarStrings.SwaySoftness, AvatarStrings.SwaySoftnessHelp, value => SetSway(value, Weight.value));
            Weight = Slider(AvatarStrings.SwayWeight, AvatarStrings.SwayWeightHelp, value => SetSway(Softness.value, value));
            _sway.Add(Softness);
            _sway.Add(Weight);
            Add(_sway);

            _expressions = Section(AvatarStrings.Expressions, AvatarStrings.ExpressionsHelp);
            _expressionRows = new VisualElement();
            _expressions.Add(_expressionRows);
            Add(_expressions);

            Look = new AvatarLookView(avatars);
            Add(Look);
            Show(null);
        }

        public ValueSlider Softness { get; }

        public ValueSlider Weight { get; }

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
            bool sway = adjustments != null && adjustments.HasSway;
            _sway.style.display = sway ? DisplayStyle.Flex : DisplayStyle.None;
            if (sway)
            {
                Softness.SetValueWithoutNotify(adjustments.Sway.Softness * PercentPerUnit);
                Weight.SetValueWithoutNotify(adjustments.Sway.Weight * PercentPerUnit);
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

        private void SetSway(float softness, float weight)
        {
            _avatars.SetSway(new SwayTuning { Softness = softness / PercentPerUnit, Weight = weight / PercentPerUnit });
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
