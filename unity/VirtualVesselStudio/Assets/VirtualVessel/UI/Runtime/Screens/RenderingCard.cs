using System;
using System.Collections.Generic;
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
        public const string Size = "setup.rendering.size";
        public const string SizeHelp = "setup.rendering.size.help";
        public const string FrameRate = "setup.rendering.frame-rate";
        public const string FrameRateHelp = "setup.rendering.frame-rate.help";
        public const string FrameRate30 = "setup.rendering.frame-rate.30";
        public const string FrameRate60 = "setup.rendering.frame-rate.60";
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
        private readonly IVideoFormat _format;

        /// <param name="format">The stream video's size and frame rate; null leaves their rows out.</param>
        public RenderingCard(IVideoQuality quality, IVideoFormat format = null)
        {
            _format = format;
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

            if (format != null)
            {
                // A list rather than numbers, so a size a destination refuses cannot be chosen (user's decision, 2026-12-30).
                Size = Ui.Select(null);
                Size.SetChoices(SizeChoices(format.Started));
                Size.RegisterValueChangedCallback(evt => ChooseSize(evt.newValue));
                SizeRow = Ui.ControlRow(RenderingCardStrings.Size, Size, helpKey: RenderingCardStrings.SizeHelp);
                Card.Add(SizeRow);

                FrameRate = Ui.Segmented(RenderingCardStrings.FrameRate30, RenderingCardStrings.FrameRate60);
                FrameRate.RegisterValueChangedCallback(evt => Choose(_format.Chosen.Value.WithFrameRate(FrameRateAt(evt.newValue))));
                FrameRateRow = Ui.ControlRow(RenderingCardStrings.FrameRate, FrameRate, helpKey: RenderingCardStrings.FrameRateHelp);
                Card.Add(FrameRateRow);
            }

            PanelLifetime.WhileAttached(this, _ => new DisposeAll(new List<IDisposable>
            {
                _quality.Chosen.Subscribe(_ => Show()),
                _format?.Chosen.Subscribe(_ => Show()) ?? new DisposeAction(() => { }),
            }));
            Show();
        }

        /// <summary>The stream video's size; null without the format.</summary>
        public SelectField Size { get; }

        public SettingRow SizeRow { get; }

        /// <summary>30 fps (0) or 60 fps (1); null without the format.</summary>
        public Segmented FrameRate { get; }

        public SettingRow FrameRateRow { get; }

        /// <summary>The frame rate of a choice of <see cref="FrameRate"/>. Pure.</summary>
        public static int FrameRateAt(int index)
        {
            return VideoFormats.FrameRates[Math.Max(0, Math.Min(index, VideoFormats.FrameRates.Count - 1))];
        }

        /// <summary>The choice of <see cref="FrameRate"/> for a frame rate; the nearest below for one not in the list. Pure.</summary>
        public static int FrameRateIndex(int frameRate)
        {
            return frameRate >= VideoFormats.FrameRates[1] ? 1 : 0;
        }

        /// <summary>The sizes to choose from, with this run's own when it is not one of them (edited in the file). Pure.</summary>
        public static SelectChoice[] SizeChoices(VideoFormat started)
        {
            var choices = new List<SelectChoice>();
            foreach ((int width, int height) in VideoFormats.Sizes)
            {
                choices.Add(SelectChoice.FromText(VideoFormats.SizeId(width, height), SizeText(width, height)));
            }

            if (VideoFormats.SizeOf(VideoFormats.SizeId(started.Width, started.Height)) == null)
            {
                choices.Add(SelectChoice.FromText(VideoFormats.SizeId(started.Width, started.Height), SizeText(started.Width, started.Height)));
            }

            return choices.ToArray();
        }

        /// <summary>A size as the user reads it, such as "1920×1080"; numbers, the same in every language. Pure.</summary>
        public static string SizeText(int width, int height)
        {
            return width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "×" + height.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void ChooseSize(string id)
        {
            (int Width, int Height)? size = VideoFormats.SizeOf(id);
            if (size.HasValue)
            {
                Choose(_format.Chosen.Value.WithSize(size.Value.Width, size.Value.Height));
            }
        }

        // Shown at once too: a Card not on a panel follows no changes.
        private void Choose(VideoFormat format)
        {
            _format.Choose(format);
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
            if (_format == null)
            {
                return;
            }

            VideoFormat format = _format.Chosen.Value;
            VideoFormat started = _format.Started;
            Size.SetValueWithoutNotify(VideoFormats.SizeId(format.Width, format.Height));
            SizeRow.DescriptionKey = format.Width != started.Width || format.Height != started.Height ? RenderingCardStrings.NextStart : null;
            FrameRate.SetValueWithoutNotify(FrameRateIndex(format.FrameRate));
            FrameRateRow.DescriptionKey = format.FrameRate != started.FrameRate ? RenderingCardStrings.NextStart : null;
        }
    }
}
