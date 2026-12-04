using System;

namespace VirtualVessel.UI.Notifications
{
    /// <summary>
    /// Long work followed by a notice (UI foundation detailed design 7.8.3): it shows a bar while the work
    /// runs, and is replaced by the result when the work ends. Main thread only.
    /// </summary>
    /// <remarks>
    /// The handle works the same whether or not the notice shows: at a level that hides progress, reports
    /// change nothing on screen, and the result still shows if its own kind passes the level.
    /// </remarks>
    public sealed class NoticeProgress
    {
        private readonly Action<NoticeProgress, NoticeKind?, NoticeText, NoticeText> _end;

        internal NoticeProgress(Action<NoticeProgress, NoticeKind?, NoticeText, NoticeText> end)
        {
            _end = end;
        }

        /// <summary>Raised when the fraction or the detail changes.</summary>
        public event Action Changed;

        /// <summary>From 0 to 1, or null while how far the work is cannot be told.</summary>
        public float? Fraction { get; private set; }

        /// <summary>Where the work is, such as "Step 2 of 5"; null for none.</summary>
        public NoticeText Detail { get; private set; }

        public bool Ended { get; private set; }

        public void Report(float? fraction, NoticeText detail = null)
        {
            if (Ended)
            {
                return;
            }

            Fraction = fraction.HasValue ? Math.Max(0f, Math.Min(1f, fraction.Value)) : (float?)null;
            Detail = detail;
            Changed?.Invoke();
        }

        /// <summary>Ends the work and shows its result in place of the progress.</summary>
        public void Finish(NoticeKind kind, NoticeText title, NoticeText body = null)
        {
            End(kind, title, body);
        }

        /// <summary>Ends the work without a result to show, such as when the user stopped it.</summary>
        public void Dismiss()
        {
            End(null, null, null);
        }

        private void End(NoticeKind? kind, NoticeText title, NoticeText body)
        {
            if (Ended)
            {
                return;
            }

            Ended = true;
            _end?.Invoke(this, kind, title, body);
        }
    }
}
