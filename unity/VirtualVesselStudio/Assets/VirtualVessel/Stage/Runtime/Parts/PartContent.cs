using System;
using System.Globalization;
using System.Text;

namespace VirtualVessel.Stage
{
    /// <summary>The strings a design can insert (stream parts detailed design 3.2, 6).</summary>
    public readonly struct PartValues
    {
        public PartValues(string time, string seconds, string date, string weekday, string elapsed, string text)
        {
            Time = time;
            Seconds = seconds;
            Date = date;
            Weekday = weekday;
            Elapsed = elapsed;
            Text = text;
        }

        public string Time { get; }

        public string Seconds { get; }

        public string Date { get; }

        public string Weekday { get; }

        public string Elapsed { get; }

        public string Text { get; }
    }

    /// <summary>What a part's texts say now (stream parts detailed design 3.2, 6). Pure functions.</summary>
    public static class PartContent
    {
        private static readonly string[] s_japaneseDays = { "日", "月", "火", "水", "木", "金", "土" };
        private static readonly string[] s_englishDays = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

        // Japan has no daylight saving time, so this does not depend on the time zones Windows knows.
        private static readonly TimeSpan s_japanOffset = TimeSpan.FromHours(9);

        /// <summary>What a clock of <paramref name="zone"/> says at a moment.</summary>
        public static DateTime TimeIn(PartClockZone zone, DateTimeOffset now)
        {
            return zone switch
            {
                PartClockZone.Japan => now.ToOffset(s_japanOffset).DateTime,
                PartClockZone.Utc => now.UtcDateTime,
                _ => now.LocalDateTime,
            };
        }

        public static PartValues Values(StreamPart part, DateTimeOffset now, TimeSpan elapsed)
        {
            DateTime local = TimeIn(part.Zone, now);
            string[] days = part.Weekday == PartWeekday.English ? s_englishDays : s_japaneseDays;
            return new PartValues(
                local.ToString("H:mm", CultureInfo.InvariantCulture),
                local.ToString("ss", CultureInfo.InvariantCulture),
                local.ToString("M/d", CultureInfo.InvariantCulture),
                days[(int)local.DayOfWeek],
                Elapsed(elapsed),
                part.Text);
        }

        /// <summary><c>H:MM:SS</c>; the hours go on past a day.</summary>
        public static string Elapsed(TimeSpan elapsed)
        {
            long seconds = Math.Max(0, (long)elapsed.TotalSeconds);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
        }

        /// <summary>
        /// <paramref name="template"/> with its insertions filled in. Once only: braces in what is inserted, such as the
        /// user's text, stay as they are, and so does a name that is not known.
        /// </summary>
        public static string Fill(string template, PartValues values)
        {
            if (template.IndexOf('{') < 0)
            {
                return template;
            }

            var filled = new StringBuilder(template.Length + 32);
            int at = 0;
            while (at < template.Length)
            {
                int open = template.IndexOf('{', at);
                int close = open < 0 ? -1 : template.IndexOf('}', open);
                if (close < 0)
                {
                    break;
                }

                string value = Value(template.Substring(open + 1, close - open - 1), values);
                if (value == null)
                {
                    // The brace alone, so that "{{time}" still fills the second one.
                    filled.Append(template, at, open + 1 - at);
                    at = open + 1;
                    continue;
                }

                filled.Append(template, at, open - at).Append(value);
                at = close + 1;
            }

            return filled.Append(template, at, template.Length - at).ToString();
        }

        /// <summary>A text of several lines as one, for a text that flows.</summary>
        public static string OneLine(string text)
        {
            return string.Join("\u3000", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// How far apart the copies of a flowing text are: the next one follows after <paramref name="gap"/>, but never
        /// shows beside the one before when a short text would leave room for both.
        /// </summary>
        public static double FlowPeriod(double text, double room, double gap)
        {
            return Math.Max(text + gap, room);
        }

        /// <summary>How far a flowing text has moved, <paramref name="pixels"/> after <paramref name="offset"/>: from 0 up to the period.</summary>
        public static double FlowOffset(double offset, double pixels, double period)
        {
            return period > 0 ? (offset + pixels) % period : 0;
        }

        public static bool Shows(PartShowWhen when, bool live)
        {
            return when switch
            {
                PartShowWhen.Live => live,
                PartShowWhen.NotLive => !live,
                _ => true,
            };
        }

        /// <summary>Everything about a part's look that changes by itself, as one string: the same means nothing to draw again.</summary>
        public static string Signature(PartDesign design, PartValues values, bool live)
        {
            var signature = new StringBuilder();
            Append(signature, design.Root, values, live);
            return signature.ToString();
        }

        private static void Append(StringBuilder signature, PartElement element, PartValues values, bool live)
        {
            bool shows = Shows(element.ShowWhen, live);
            signature.Append(shows ? '\u0001' : '\u0002');
            if (!shows)
            {
                return;
            }

            if (element.Type == PartElementType.Text)
            {
                signature.Append(Fill(element.Content, values));
            }

            foreach (PartElement child in element.Children)
            {
                Append(signature, child, values, live);
            }
        }

        private static string Value(string name, PartValues values)
        {
            return name switch
            {
                "time" => values.Time,
                "seconds" => values.Seconds,
                "date" => values.Date,
                "weekday" => values.Weekday,
                "elapsed" => values.Elapsed,
                "text" => values.Text,
                _ => null,
            };
        }
    }
}
