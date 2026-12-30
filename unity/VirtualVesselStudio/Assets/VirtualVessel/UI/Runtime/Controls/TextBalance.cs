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

        /// <summary>
        /// The width for text in the flow of a screen, at most <paramref name="width"/>: the same width unless the
        /// last line would hold less than a third of a line (a character or two alone, user's remark, 2026-12-30).
        /// Then it narrows only so far that the last line holds about half a line, keeping the number of lines, or
        /// to <see cref="Width"/> when that cannot keep them. Unlike a tooltip, which is a box of its own, text in a
        /// card keeps most of its width. <paramref name="oneLineWidth"/> is the text's width on one line; text
        /// with line breaks of its own keeps its width. Pure.
        /// </summary>
        public static float Pretty(Func<float, float> heightAt, float oneLineWidth, float width, float lineHeight)
        {
            if (heightAt == null)
            {
                throw new ArgumentNullException(nameof(heightAt));
            }

            if (width <= Precision || lineHeight <= 0f || float.IsNaN(oneLineWidth))
            {
                return width;
            }

            float height = heightAt(width);
            int lines = (int)Math.Round(height / lineHeight);
            if (lines < 2)
            {
                return width;
            }

            // Full lines before it; the last holds the rest.
            float last = oneLineWidth - ((lines - 1) * width);
            if (last >= width / 3f)
            {
                return width;
            }

            float target = oneLineWidth / (lines - 0.5f);
            if (target < width && heightAt(target) <= height + (lineHeight * 0.25f))
            {
                return target;
            }

            return Width(heightAt, width, lineHeight);
        }

        /// <summary>
        /// The text with a line break after each sentence but the last, for help of two or more sentences
        /// (user's request, 2026-12-30): each thought starts on a line of its own instead of running on. Only
        /// Japanese, whose sentences end with 。: English wraps between words, and a sentence on a line of its own
        /// often left one word alone on its last line. Short text, and text with line breaks of its own, is
        /// returned as it is. Pure.
        /// </summary>
        public static string BreakSentences(string text, int minLength = 40)
        {
            if (string.IsNullOrEmpty(text) || text.Length < minLength || text.IndexOf('\n') >= 0)
            {
                return text;
            }

            var result = new System.Text.StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool more = i + 1 < text.Length;
                if (c == '。' && more && !IsClosing(text[i + 1]))
                {
                    result.Append(c).Append('\n');
                }
                else
                {
                    result.Append(c);
                }
            }

            return result.ToString();
        }

        // A closing bracket after 。 belongs with the sentence it ends.
        private static bool IsClosing(char c)
        {
            return c == '」' || c == '』' || c == '）' || c == ')' || c == '】';
        }
    }
}
