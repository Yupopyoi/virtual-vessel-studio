using System;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the rendering Card (docs/&lt;lang&gt;/ui/screens/setup.md 18).</summary>
    [StringKeys]
    public static class RenderingCardStrings
    {
        public const string Title = "setup.rendering.title";
        public const string Quality = "setup.rendering.quality";
        public const string QualityHelp = "setup.rendering.quality.help";
        public const string AutoStandard = "setup.rendering.auto.standard";
        public const string AutoLight = "setup.rendering.auto.light";
        public const string Standard = "setup.rendering.standard";
        public const string Light = "setup.rendering.light";
        public const string NextStart = "setup.rendering.next-start";
    }

    /// <summary>
    /// The rendering Card on the output page (setup.md 18): automatic, standard, or light picture quality on this
    /// PC (video detailed design 6.3). A choice applies from the next start, and the row says so while it
    /// differs from this run's.
    /// </summary>
    public sealed class RenderingCard : VisualElement
    {
        /// <summary>The quality's row, whose choice "Automatic (light on this PC)" takes more than a control's 260px.</summary>
        public const string QualityClass = "vv-rendering-card__quality";

        private readonly IVideoQuality _quality;

        public RenderingCard(IVideoQuality quality)
        {
            _quality = quality ?? throw new ArgumentNullException(nameof(quality));
            Card = Ui.Card(RenderingCardStrings.Title);
            Add(Card);

            Choice = Ui.Select(null);
            Choice.SetChoices(new[]
            {
                SelectChoice.FromKey(VideoQuality.Auto, quality.Automatic == VideoQualityLevel.Light ? RenderingCardStrings.AutoLight : RenderingCardStrings.AutoStandard),
                SelectChoice.FromKey(VideoQuality.Standard, RenderingCardStrings.Standard),
                SelectChoice.FromKey(VideoQuality.Light, RenderingCardStrings.Light),
            });
            Choice.RegisterValueChangedCallback(evt => _quality.Choose(evt.newValue));
            Row = Ui.ControlRow(RenderingCardStrings.Quality, Choice, helpKey: RenderingCardStrings.QualityHelp);
            Row.AddToClassList(QualityClass);
            Card.Add(Row);

            PanelLifetime.WhileAttached(this, _ => _quality.Chosen.Subscribe(_ => Show()));
            Show();
        }

        /// <summary>The Card, which the quick settings retitle and number (setup.md 16.1).</summary>
        public Card Card { get; }

        public SelectField Choice { get; }

        public SettingRow Row { get; }

        /// <summary>Whether a choice gives another level than this run's, so it waits for the next start. Pure.</summary>
        public static bool WaitsForNextStart(string choice, VideoQualityLevel automatic, VideoQualityLevel active)
        {
            VideoQualityLevel next = VideoQuality.ChoiceOf(choice) switch
            {
                VideoQuality.Standard => VideoQualityLevel.Standard,
                VideoQuality.Light => VideoQualityLevel.Light,
                _ => automatic,
            };
            return next != active;
        }

        private void Show()
        {
            string chosen = _quality.Chosen.Value;
            Choice.SetValueWithoutNotify(chosen);
            Row.DescriptionKey = WaitsForNextStart(chosen, _quality.Automatic, _quality.Active) ? RenderingCardStrings.NextStart : null;
        }
    }
}
