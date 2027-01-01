using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.Settings;
using VirtualVessel.UI.Theme;
using VirtualVessel.Voice;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The "App settings" card: language, palette, background, UI size, reduced motion, which notices show,
    /// Voice Lab with the voice conversion, and Developer Mode (UI foundation detailed design 7.7, 7.8.1). Temporarily the whole Setup screen.
    /// </summary>
    /// <remarks>
    /// Choices go straight to <see cref="UiSettingsService"/>, which applies and saves them. A change
    /// made elsewhere is mirrored without raising change events, so the controls never echo it back.
    /// </remarks>
    public sealed class AppSettingsCard : VisualElement
    {
        /// <summary>The choice id of the automatic UI size.</summary>
        public const string AutoScaleId = "auto";

        private static readonly string[] s_scaleKeys = { ScreenStrings.Scale100, ScreenStrings.Scale110, ScreenStrings.Scale125, ScreenStrings.Scale150, ScreenStrings.Scale175, ScreenStrings.Scale200 };

        private readonly UiSettingsService _settings;
        private readonly IVoiceConversion _voice;

        /// <param name="voice">Optional; turned off with Voice Lab, as its Card hides too.</param>
        public AppSettingsCard(UiSettingsService settings, IEnumerable<LocaleInfo> languages, ThemeAssets theme, IVoiceConversion voice = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _voice = voice;
            if (theme == null)
            {
                throw new ArgumentNullException(nameof(theme));
            }

            Card card = Ui.Card(ScreenStrings.AppSettingsTitle);
            Add(card);

            Language = Ui.Select(null);
            Language.SetChoices(languages.Select(locale => SelectChoice.FromText(locale.Code, locale.DisplayName)));
            Language.RegisterValueChangedCallback(evt => _settings.SetLanguage(evt.newValue));
            card.Add(Ui.ControlRow(ScreenStrings.Language, Language, helpKey: ScreenStrings.LanguageHelp));

            Palette = Ui.Select(null);
            Palette.SetChoices(theme.PaletteIds.Select(id => SelectChoice.FromText(id, theme.GetPaletteName(id) ?? id)));
            Palette.RegisterValueChangedCallback(evt => _settings.SetPalette(evt.newValue));
            card.Add(Ui.ControlRow(ScreenStrings.Palette, Palette, helpKey: ScreenStrings.PaletteHelp));

            Background = Ui.Segmented(ScreenStrings.Dark, ScreenStrings.Light);
            Background.RegisterValueChangedCallback(evt => _settings.SetBackground(evt.newValue == 1 ? ThemeBackground.Light : ThemeBackground.Dark));
            card.Add(Ui.ControlRow(ScreenStrings.Background, Background, helpKey: ScreenStrings.BackgroundHelp));

            // Automatic and six steps, and a long "Match Windows settings": dropdowns, as components.md 3.18
            // asks for five or more choices or long labels.
            Scale = Ui.Select(null);
            Scale.SetChoices(new[] { SelectChoice.FromKey(ScaleId(UiPanelScale.Auto), ScreenStrings.ScaleAuto) }
                .Concat(s_scaleKeys.Select((key, index) => SelectChoice.FromKey(ScaleId(UiSettingsResolver.UiScales[index]), key))));
            Scale.RegisterValueChangedCallback(evt => _settings.SetUiScale(ParseScaleId(evt.newValue)));
            card.Add(Ui.ControlRow(ScreenStrings.Scale, Scale, helpKey: ScreenStrings.ScaleHelp));

            Motion = Ui.Select(null);
            Motion.SetChoices(new[]
            {
                SelectChoice.FromKey(UiSettingsResolver.MotionSystem, ScreenStrings.MotionSystem),
                SelectChoice.FromKey(UiSettingsResolver.MotionOn, ScreenStrings.MotionOn),
                SelectChoice.FromKey(UiSettingsResolver.MotionOff, ScreenStrings.MotionOff),
            });
            Motion.RegisterValueChangedCallback(evt => _settings.SetReducedMotion(ParseMotionId(evt.newValue)));
            card.Add(Ui.ControlRow(ScreenStrings.Motion, Motion, helpKey: ScreenStrings.MotionHelp));

            Notices = Ui.Select(null);
            Notices.SetChoices(new[]
            {
                SelectChoice.FromKey(UiSettingsResolver.NoticesAll, ScreenStrings.NoticesAll),
                SelectChoice.FromKey(UiSettingsResolver.NoticesWarnings, ScreenStrings.NoticesWarnings),
                SelectChoice.FromKey(UiSettingsResolver.NoticesErrors, ScreenStrings.NoticesErrors),
            });
            Notices.RegisterValueChangedCallback(evt => _settings.SetNoticeLevel(ParseNoticeLevelId(evt.newValue)));
            card.Add(Ui.ControlRow(ScreenStrings.Notices, Notices, helpKey: ScreenStrings.NoticesHelp));

            VoiceLab = new SwitchToggle();
            VoiceLab.RegisterValueChangedCallback(evt => OnVoiceLabChanged(evt.newValue));
            card.Add(Ui.ControlRow(ScreenStrings.VoiceLab, VoiceLab, helpKey: ScreenStrings.VoiceLabHelp));

            Developer = new SwitchToggle();
            Developer.RegisterValueChangedCallback(evt => _settings.SetDeveloperMode(evt.newValue));
            card.Add(Ui.ControlRow(ScreenStrings.Developer, Developer, helpKey: ScreenStrings.DeveloperHelp));

            Show(settings.Current);
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Show(_settings.Current);
                _settings.Changed += Show;
            });
            RegisterCallback<DetachFromPanelEvent>(_ => _settings.Changed -= Show);
        }

        public SelectField Language { get; }

        public SelectField Palette { get; }

        public Segmented Background { get; }

        public SelectField Scale { get; }

        public SelectField Motion { get; }

        public SelectField Notices { get; }

        /// <summary>Whether Voice Lab and the voice conversion show.</summary>
        public SwitchToggle VoiceLab { get; }

        public SwitchToggle Developer { get; }

        /// <summary>The choice id of a scale step, such as "1.25", or "auto". Pure.</summary>
        public static string ScaleId(float scale)
        {
            return UiPanelScale.IsAuto(scale) ? AutoScaleId : scale.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>The scale step of a choice id; 1 for anything else. Pure.</summary>
        public static float ParseScaleId(string id)
        {
            if (id == AutoScaleId)
            {
                return UiPanelScale.Auto;
            }

            return double.TryParse(id, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value > 0
                ? UiSettingsResolver.FindScale(value) ?? 1f
                : 1f;
        }

        /// <summary>The reduce-motion choice of a choice id ("system", "on", "off"). Pure.</summary>
        public static ReducedMotionMode ParseMotionId(string id)
        {
            return id switch
            {
                UiSettingsResolver.MotionOn => ReducedMotionMode.On,
                UiSettingsResolver.MotionOff => ReducedMotionMode.Off,
                _ => ReducedMotionMode.System,
            };
        }

        /// <summary>The notice level of a choice id ("all", "warnings", "errors"). Pure.</summary>
        public static NoticeLevel ParseNoticeLevelId(string id)
        {
            return id switch
            {
                UiSettingsResolver.NoticesWarnings => NoticeLevel.WarningsAndErrors,
                UiSettingsResolver.NoticesErrors => NoticeLevel.ErrorsOnly,
                _ => NoticeLevel.All,
            };
        }

        // Hidden, the conversion would change the voice with nothing on screen to say so or to stop it, so it is turned off
        // as well. One's own voice then reaches the stream, so that is asked first.
        private async void OnVoiceLabChanged(bool on)
        {
            if (on || _voice == null || _voice.State.Value == VoiceConversionState.Off)
            {
                _settings.SetVoiceLab(on);
                return;
            }

            UiServices services = UiServices.Find(this);
            try
            {
                if (services?.Dialogs != null && !await services.Dialogs.ConfirmAsync(ScreenStrings.VoiceLabOffTitle, ScreenStrings.VoiceLabOffBody, ScreenStrings.VoiceLabOffConfirm))
                {
                    VoiceLab.SetValueWithoutNotify(_settings.Current.VoiceLab);
                    return;
                }

                // A voice being tried in Voice Lab ends first: turning off during a trial is not saved.
                _voice.EndTrial();
                _voice.SetEnabled(false);
                _settings.SetVoiceLab(false);
            }
            catch (Exception exception)
            {
                services?.Log?.Error("Turning off Voice Lab and the voice conversion failed.", exception);
                VoiceLab.SetValueWithoutNotify(_settings.Current.VoiceLab);
            }
        }

        private void Show(ResolvedUiSettings settings)
        {
            Language.SetValueWithoutNotify(settings.Language);
            Palette.SetValueWithoutNotify(settings.Theme.Palette);
            Background.SetValueWithoutNotify(settings.Theme.Background == ThemeBackground.Light ? 1 : 0);
            Scale.SetValueWithoutNotify(ScaleId(settings.UiScale));
            Motion.SetValueWithoutNotify(UiSettingsResolver.ToText(settings.ReducedMotionMode));
            Notices.SetValueWithoutNotify(UiSettingsResolver.ToText(settings.NoticeLevel));
            VoiceLab.SetValueWithoutNotify(settings.VoiceLab);
            Developer.SetValueWithoutNotify(settings.DeveloperMode);
        }
    }
}
