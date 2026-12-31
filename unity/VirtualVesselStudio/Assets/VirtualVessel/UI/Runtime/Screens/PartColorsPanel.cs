using System;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of a part's colors (docs/&lt;lang&gt;/ui/screens/stream-screen.md 4.1).</summary>
    [StringKeys]
    public static class PartColorsStrings
    {
        public const string Color = "stream.parts.color";
        public const string ColorHelp = "stream.parts.color.help";
        public const string Background = "stream.parts.color.background";
        public const string Text = "stream.parts.color.text";
        public const string Accent = "stream.parts.color.accent";
        public const string Opacity = "stream.parts.opacity";
        public const string OpacityHelp = "stream.parts.opacity.help";
        public const string Reset = "stream.parts.color.reset";
        public const string ResetTip = "stream.parts.color.reset.tip";
    }

    /// <summary>
    /// The colors of a stream part (docs/&lt;lang&gt;/ui/screens/stream-screen.md 4.1): one of the background, the text, and
    /// the accent at a time, and how strong the background is.
    /// </summary>
    public sealed class PartColorsPanel : VisualElement
    {
        public const string UssClass = "vv-part-colors";
        public const string TargetClass = UssClass + "__target";

        private const int BackgroundTarget = 0;
        private const int TextTarget = 1;

        private PartColors _own = PartColors.None;
        private PartColors _design = PartColors.None;

        public PartColorsPanel()
        {
            AddToClassList(UssClass);
            Target = Ui.Segmented(PartColorsStrings.Background, PartColorsStrings.Text, PartColorsStrings.Accent);
            Target.RegisterValueChangedCallback(_ => Refresh());
            Swatch = new ColorSwatchButton();
            Swatch.Changed += code => Changed?.Invoke(With(_own, Target.value, code));
            var target = new VisualElement();
            target.AddToClassList(TargetClass);
            target.Add(Swatch);
            target.Add(Target);
            var heading = new VisualElement();
            heading.AddToClassList(SettingRow.UssClass + "__heading");
            heading.Add(Ui.Text(PartColorsStrings.Color, SettingRow.UssClass + "__name", "vv-text-body"));
            heading.Add(new HelpHint(PartColorsStrings.ColorHelp));
            Add(heading);
            Add(target);

            Opacity = Ui.Slider(PartColorsStrings.Opacity, 0f, PartColors.MaxOpacity, "%");
            Opacity.Step = 5f;
            Opacity.HelpKey = PartColorsStrings.OpacityHelp;
            Opacity.RegisterValueChangedCallback(evt => Changed?.Invoke(_own.WithBackgroundOpacity(Mathf.RoundToInt(evt.newValue))));
            Add(Opacity);

            Input = new ColorInput();
            Input.Changed += code => Changed?.Invoke(With(_own, Target.value, code));
            Add(Input);

            ResetButton = Ui.Button(PartColorsStrings.Reset).WithTooltip(PartColorsStrings.ResetTip);
            ResetButton.clicked += () => Changed?.Invoke(PartColors.None);
            Add(ResetButton);
        }

        /// <summary>Raised with the colors the user set.</summary>
        public event Action<PartColors> Changed;

        /// <summary>Which color the controls change: the background, the text, or the accent.</summary>
        public Segmented Target { get; }

        /// <summary>The color; pressing it opens the color picker.</summary>
        public ColorSwatchButton Swatch { get; }

        public ColorInput Input { get; }

        public ValueSlider Opacity { get; }

        public ActionButton ResetButton { get; }

        /// <param name="own">The user's colors.</param>
        /// <param name="design">The design's, which show where the user set none.</param>
        public void Show(PartColors own, PartColors design)
        {
            _own = own;
            _design = design;
            Refresh();
        }

        /// <summary><paramref name="colors"/> with one of them changed. Pure.</summary>
        public static PartColors With(PartColors colors, int target, string code)
        {
            return target switch
            {
                BackgroundTarget => colors.WithBackground(code),
                TextTarget => colors.WithText(code),
                _ => colors.WithAccent(code),
            };
        }

        private static string CodeOf(PartColors colors, int target)
        {
            return target switch
            {
                BackgroundTarget => colors.Background,
                TextTarget => colors.Text,
                _ => colors.Accent,
            };
        }

        private void Refresh()
        {
            PartColors shown = _own.Or(_design);
            Color color = StageLightColors.TryParse(CodeOf(shown, Target.value), out Color parsed) ? parsed : Color.white;
            Swatch.Show(color);
            Input.Show(color);
            Opacity.SetValueWithoutNotify(shown.BackgroundOpacity ?? PartColors.MaxOpacity);
            Opacity.style.display = Target.value == BackgroundTarget ? DisplayStyle.Flex : DisplayStyle.None;
            ResetButton.SetEnabled(!_own.Equals(PartColors.None));
        }
    }
}
