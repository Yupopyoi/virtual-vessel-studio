using System;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the color input (docs/&lt;lang&gt;/ui/screens/setup.md 15).</summary>
    [StringKeys]
    public static class ColorInputStrings
    {
        public const string PickTip = "color.pick.tip";
        public const string Code = "color.code";
        public const string CodeHelp = "color.code.help";
        public const string CodeInvalid = "color.code.invalid";
        public const string Channels = "color.channels";
        public const string ChannelsHelp = "color.channels.help";
        public const string ChannelsRgb = "color.channels.rgb";
        public const string ChannelsHsv = "color.channels.hsv";
        public const string Red = "color.rgb.r";
        public const string Green = "color.rgb.g";
        public const string Blue = "color.rgb.b";
        public const string RgbHelp = "color.rgb.help";
        public const string Hue = "color.hsv.h";
        public const string Saturation = "color.hsv.s";
        public const string Value = "color.hsv.v";
        public const string HsvHelp = "color.hsv.help";
    }

    /// <summary>
    /// A color of the user's own, by its code or by three sliders as RGB or HSV (user's request, 2026-11-22). Used by the
    /// lighting Card and the stream parts Card.
    /// </summary>
    public sealed class ColorInput : VisualElement
    {
        public const string UssClass = "vv-color-input";
        public const string HowClass = UssClass + "__how";

        private const string RgbMode = "rgb";
        private const string HsvMode = "hsv";

        private Color _color = Color.white;
        private bool _hsv;

        public ColorInput()
        {
            AddToClassList(UssClass);
            var how = new VisualElement();
            how.AddToClassList(HowClass);
            Add(how);

            // The code applies on leaving the field or on Enter, not on each key: half a code is not a color.
            CodeField = Ui.TextField(null);
            CodeField.MaxLength = 7;
            CodeField.RegisterCallback<FocusOutEvent>(_ => ApplyCode());
            CodeField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    ApplyCode();
                }
            });
            how.Add(Ui.ControlRow(ColorInputStrings.Code, CodeField, helpKey: ColorInputStrings.CodeHelp));

            // Not saved, as it only changes how the same color is set.
            ChannelMode = Ui.Select(null);
            ChannelMode.SetChoices(new[] { SelectChoice.FromKey(RgbMode, ColorInputStrings.ChannelsRgb), SelectChoice.FromKey(HsvMode, ColorInputStrings.ChannelsHsv) });
            ChannelMode.SetValueWithoutNotify(RgbMode);
            ChannelMode.RegisterValueChangedCallback(evt =>
            {
                _hsv = evt.newValue == HsvMode;
                ShowChannels();
            });
            how.Add(Ui.ControlRow(ColorInputStrings.Channels, ChannelMode, helpKey: ColorInputStrings.ChannelsHelp));
            FirstSlider = Channel(0);
            SecondSlider = Channel(1);
            ThirdSlider = Channel(2);
            ShowChannels();
        }

        /// <summary>Raised with the color code ("#RRGGBB") the user set.</summary>
        public event Action<string> Changed;

        public TextInput CodeField { get; }

        /// <summary>RGB or HSV for the sliders.</summary>
        public SelectField ChannelMode { get; }

        /// <summary>Red, or hue.</summary>
        public ValueSlider FirstSlider { get; }

        /// <summary>Green, or saturation.</summary>
        public ValueSlider SecondSlider { get; }

        /// <summary>Blue, or value.</summary>
        public ValueSlider ThirdSlider { get; }

        /// <summary>Shows a color without raising <see cref="Changed"/>; the code is left alone while the user types in it.</summary>
        public void Show(Color color)
        {
            _color = color;
            if (!(CodeField.focusController?.focusedElement is VisualElement focused && CodeField.Contains(focused)))
            {
                CodeField.SetValueWithoutNotify(StageLightColors.ToCode(color));
                CodeField.ErrorKey = null;
            }

            ShowChannels();
        }

        /// <summary>Whether the color can be set; when not, each control says why.</summary>
        public void SetAvailable(bool available, string reasonKey)
        {
            string reason = available ? null : reasonKey;
            CodeField.SetEnabled(available);
            CodeField.TooltipKey = reason;
            ChannelMode.SetEnabled(available);
            ChannelMode.TooltipKey = reason;
            foreach (ValueSlider slider in new[] { FirstSlider, SecondSlider, ThirdSlider })
            {
                slider.SetEnabled(available);
                slider.TooltipKey = reason;
            }
        }

        /// <summary>
        /// <paramref name="color"/> with one 0–255 channel (0 red, 1 green, 2 blue) set to <paramref name="value"/>,
        /// as a color code. Pure.
        /// </summary>
        public static string WithChannel(Color color, int channel, int value)
        {
            int r = StageLightColors.Byte(color.r);
            int g = StageLightColors.Byte(color.g);
            int b = StageLightColors.Byte(color.b);
            return StageLightColors.ToCode(StageLightColors.FromBytes(channel == 0 ? value : r, channel == 1 ? value : g, channel == 2 ? value : b));
        }

        /// <summary>
        /// <paramref name="color"/> as hue (0–360), saturation (0–100), and value (0–100), the sliders' units in HSV. Pure.
        /// </summary>
        public static Vector3 ToHsv(Color color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            return new Vector3(Mathf.Round(h * 360f), Mathf.Round(s * 100f), Mathf.Round(v * 100f));
        }

        /// <summary>
        /// <paramref name="color"/> with one HSV channel (0 hue in degrees, 1 saturation and 2 value in percent) set to
        /// <paramref name="value"/>, as a color code. Pure.
        /// </summary>
        public static string WithHsvChannel(Color color, int channel, float value)
        {
            Vector3 hsv = ToHsv(color);
            hsv[channel] = value;
            Color result = Color.HSVToRGB(Mathf.Repeat(hsv.x, 360f) / 360f, Mathf.Clamp01(hsv.y / 100f), Mathf.Clamp01(hsv.z / 100f));
            return StageLightColors.ToCode(result);
        }

        private ValueSlider Channel(int channel)
        {
            ValueSlider slider = Ui.Slider(null, 0f, 255f);
            slider.Step = 1f;
            slider.RegisterValueChangedCallback(evt => Changed?.Invoke(_hsv
                ? WithHsvChannel(_color, channel, evt.newValue)
                : WithChannel(_color, channel, (int)evt.newValue)));
            Add(slider);
            return slider;
        }

        // The three sliders as R, G, B (0–255) or H (0–360°), S and V (0–100%).
        private void ShowChannels()
        {
            ValueSlider[] sliders = { FirstSlider, SecondSlider, ThirdSlider };
            string[] rgbKeys = { ColorInputStrings.Red, ColorInputStrings.Green, ColorInputStrings.Blue };
            string[] hsvKeys = { ColorInputStrings.Hue, ColorInputStrings.Saturation, ColorInputStrings.Value };
            Vector3 values = _hsv ? ToHsv(_color) : new Vector3(StageLightColors.Byte(_color.r), StageLightColors.Byte(_color.g), StageLightColors.Byte(_color.b));
            for (int i = 0; i < sliders.Length; i++)
            {
                ValueSlider slider = sliders[i];
                slider.LabelKey = _hsv ? hsvKeys[i] : rgbKeys[i];
                slider.HelpKey = _hsv ? ColorInputStrings.HsvHelp : ColorInputStrings.RgbHelp;
                slider.Unit = _hsv ? (i == 0 ? "°" : "%") : null;
                slider.HighValue = _hsv ? (i == 0 ? 360f : 100f) : 255f;
                slider.SetValueWithoutNotify(values[i]);
            }
        }

        private void ApplyCode()
        {
            if (!StageLightColors.TryParse(CodeField.value, out Color color))
            {
                CodeField.ErrorKey = ColorInputStrings.CodeInvalid;
                return;
            }

            CodeField.ErrorKey = null;
            Changed?.Invoke(StageLightColors.ToCode(color));
        }
    }
}
