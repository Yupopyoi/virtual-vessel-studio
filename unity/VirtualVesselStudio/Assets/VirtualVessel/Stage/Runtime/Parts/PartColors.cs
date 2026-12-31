using System;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The colors the user gave a part (stream parts detailed design 3.4), as <c>#RRGGBB</c>. Null is the design's own,
    /// and so is a text that is not a color. Immutable.
    /// </summary>
    public sealed class PartColors : IEquatable<PartColors>
    {
        public const int MaxOpacity = 100;

        public PartColors(string background = null, int? backgroundOpacity = null, string text = null, string accent = null)
        {
            Background = CodeOrNull(background);
            BackgroundOpacity = backgroundOpacity is int opacity ? Math.Max(0, Math.Min(MaxOpacity, opacity)) : (int?)null;
            Text = CodeOrNull(text);
            Accent = CodeOrNull(accent);
        }

        public static PartColors None { get; } = new PartColors();

        public string Background { get; }

        /// <summary>0 to 100 percent; 0 shows the texts alone.</summary>
        public int? BackgroundOpacity { get; }

        public string Text { get; }

        public string Accent { get; }

        public PartColors WithBackground(string code) => new PartColors(code, BackgroundOpacity, Text, Accent);

        public PartColors WithBackgroundOpacity(int? percent) => new PartColors(Background, percent, Text, Accent);

        public PartColors WithText(string code) => new PartColors(Background, BackgroundOpacity, code, Accent);

        public PartColors WithAccent(string code) => new PartColors(Background, BackgroundOpacity, Text, code);

        /// <summary>These colors, and <paramref name="other"/>'s for those not set here.</summary>
        public PartColors Or(PartColors other)
        {
            return new PartColors(Background ?? other.Background, BackgroundOpacity ?? other.BackgroundOpacity, Text ?? other.Text, Accent ?? other.Accent);
        }

        public bool Equals(PartColors other)
        {
            return other != null && Background == other.Background && BackgroundOpacity == other.BackgroundOpacity && Text == other.Text && Accent == other.Accent;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as PartColors);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Background, BackgroundOpacity, Text, Accent);
        }

        private static string CodeOrNull(string code)
        {
            return StageLightColors.TryParse(code, out UnityEngine.Color color) ? StageLightColors.ToCode(color) : null;
        }
    }
}
