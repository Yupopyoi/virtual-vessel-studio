using System;

namespace VirtualVessel.UI.Controls
{
    /// <summary>
    /// Evens out the lines of wrapped text (ui-guidelines.md): Japanese wraps at any character, so text a
    /// little longer than its box left one or two characters alone on the last line ("しま" / "す",
    /// user's remark, 2026-12-30). The narrowest width that keeps the same number of lines spreads the
    /// characters over them instead. Pure.
    /// </summary>
    public static class TextBalance
    {
        // Widths closer than this are the same, pixels.
        private const float Precision = 1f;

        /// <summary>
        /// The narrowest width, at most <paramref name="width"/>, at which the text is no taller than at
        /// <paramref name="width"/>. <paramref name="heightAt"/> gives the text's height at a width and must
        /// not grow as the width grows. Text on one line keeps <paramref name="width"/>.
        /// </summary>
        public static float Width(Func<float, float> heightAt, float width, float lineHeight)
        {
            if (heightAt == null)
            {
                throw new ArgumentNullException(nameof(heightAt));
            }

            float height = heightAt(width);
            if (width <= Precision || lineHeight <= 0f || height < lineHeight * 1.5f)
            {
                return width;
            }

            // At the width divided by the lines, the text cannot fit them; the answer is between that and the width.
            int lines = Math.Max(2, (int)Math.Round(height / lineHeight));
            float low = width / lines;
            float high = width;
            while (high - low > Precision)
            {
                float middle = (low + high) * 0.5f;
                if (heightAt(middle) <= height + (lineHeight * 0.25f))
                {
                    high = middle;
                }
                else
                {
                    low = middle;
                }
            }

            return high;
        }
    }
}
