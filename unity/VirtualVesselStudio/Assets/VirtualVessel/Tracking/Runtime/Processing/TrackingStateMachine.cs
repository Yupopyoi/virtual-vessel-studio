using System;

namespace VirtualVessel.Tracking.Processing
{
    /// <summary>The tracking state of one part between observations.</summary>
    public readonly struct PartTracking
    {
        public PartTracking(TrackingStatus status, int observedInARow, double lastObserved, double lastArrived, double interval)
        {
            Status = status;
            ObservedInARow = observedInARow;
            LastObserved = lastObserved;
            LastArrived = lastArrived;
            Interval = interval;
        }

        /// <summary>Not seen yet.</summary>
        public static PartTracking Initial => new PartTracking(TrackingStatus.Lost, 0, double.NegativeInfinity, double.NegativeInfinity, 0);

        public TrackingStatus Status { get; }

        public int ObservedInARow { get; }

        /// <summary>Image time of the last observation.</summary>
        public double LastObserved { get; }

        /// <summary>When the last observation arrived, on the same clock: an image's time plus the inference's delay.</summary>
        public double LastArrived { get; }

        /// <summary>The usual time between observations as they arrive; 0 until two have.</summary>
        public double Interval { get; }
    }

    /// <summary>Thresholds of <see cref="TrackingStateMachine"/>.</summary>
    public readonly struct TrackingThresholds
    {
        public TrackingThresholds(float lowConfidence, double lostAfter, int trackedAfter, double missedObservations, double maxLostAfter)
        {
            LowConfidence = lowConfidence;
            LostAfter = lostAfter;
            TrackedAfter = trackedAfter;
            MissedObservations = missedObservations;
            MaxLostAfter = maxLostAfter;
        }

        /// <summary>
        /// Confidence 0.5, lost after 0.2 s, tracked again after 2 observations (tracking detailed design 7.3); where
        /// observations come further apart, lost only after 2.5 intervals without one, up to 0.5 s.
        /// </summary>
        public static TrackingThresholds Default => new TrackingThresholds(0.5f, 0.2, 2, 2.5, 0.5);

        public float LowConfidence { get; }

        /// <summary>Seconds without an observation before a part is lost, where observations come often.</summary>
        public double LostAfter { get; }

        public int TrackedAfter { get; }

        /// <summary>How many usual intervals without an observation make a part lost, where that is longer than <see cref="LostAfter"/>.</summary>
        public double MissedObservations { get; }

        /// <summary>The longest wait before a part is lost, however far apart observations come.</summary>
        public double MaxLostAfter { get; }
    }

    /// <summary>
    /// Decides each part's status (tracking detailed design 7.3). It goes Lost by the time since the last
    /// observation arrived and back to Tracked only after observations in a row, so a loss of a frame or
    /// two does not flicker. Pure.
    /// </summary>
    public static class TrackingStateMachine
    {
        /// <param name="observed">Whether a new observation of the part arrived.</param>
        /// <param name="observedAt">Its image time.</param>
        /// <param name="now">The current time on the same clock.</param>
        public static PartTracking Next(
            PartTracking current,
            bool supported,
            bool enabled,
            bool observed,
            float confidence,
            double observedAt,
            double now,
            in TrackingThresholds thresholds)
        {
            if (!supported)
            {
                return new PartTracking(TrackingStatus.NotSupported, 0, current.LastObserved, current.LastArrived, current.Interval);
            }

            if (!enabled)
            {
                return new PartTracking(TrackingStatus.Disabled, 0, current.LastObserved, current.LastArrived, current.Interval);
            }

            if (observed)
            {
                int inARow = current.ObservedInARow + 1;
                bool wasUsable = current.Status == TrackingStatus.Tracked || current.Status == TrackingStatus.LowConfidence;
                TrackingStatus status = wasUsable || inARow >= thresholds.TrackedAfter
                    ? (confidence >= thresholds.LowConfidence ? TrackingStatus.Tracked : TrackingStatus.LowConfidence)
                    : TrackingStatus.Lost;
                double interval = NextInterval(current, now, thresholds);
                return new PartTracking(status, inARow, observedAt, now, interval);
            }

            if (current.Status == TrackingStatus.Disabled || current.Status == TrackingStatus.NotSupported)
            {
                return new PartTracking(TrackingStatus.Lost, 0, current.LastObserved, current.LastArrived, current.Interval);
            }

            // Timed from the arrival, not from the image: on a laptop the inference took 150 ms on average, so an image
            // was already older than 0.2 s when the next one arrived, and every part flickered between lost and found
            // (the user's report, 2026-12-28).
            return now - current.LastArrived > LostAfter(current.Interval, thresholds)
                ? new PartTracking(TrackingStatus.Lost, 0, current.LastObserved, current.LastArrived, current.Interval)
                : current;
        }

        /// <summary>Seconds without an observation before a part is lost, for observations <paramref name="interval"/> apart. Pure.</summary>
        public static double LostAfter(double interval, in TrackingThresholds thresholds)
        {
            return Math.Min(Math.Max(thresholds.LostAfter, interval * thresholds.MissedObservations), thresholds.MaxLostAfter);
        }

        // A moving average of the time between arrivals. A gap longer than a part is ever kept, such as while the
        // person was out of view, says nothing about how often observations come and is left out.
        private static double NextInterval(in PartTracking current, double now, in TrackingThresholds thresholds)
        {
            double gap = now - current.LastArrived;
            if (double.IsInfinity(gap) || gap <= 0 || gap > thresholds.MaxLostAfter)
            {
                return current.Interval;
            }

            return current.Interval <= 0 ? gap : current.Interval + (gap - current.Interval) * 0.2;
        }
    }
}
