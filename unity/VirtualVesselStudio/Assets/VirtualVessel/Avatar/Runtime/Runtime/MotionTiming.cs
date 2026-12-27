using System;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The timing the face and the body share (avatar detailed design 7.3, 8.4): moving from what is shown
    /// toward the newest observation over one observation interval, and how much of what is tracked is
    /// shown when it is lost and found again. Pure.
    /// </summary>
    public static class MotionTiming
    {
        /// <summary>A lost part keeps its last values this long before it starts going back.</summary>
        public const double HoldSeconds = 0.5;

        /// <summary>The time to go from the tracked values back to the rest.</summary>
        public const double FadeOutSeconds = 1.0;

        /// <summary>The time to come back to the tracked values once found again.</summary>
        public const double FadeInSeconds = 0.2;

        // Bounds of the interval moved over: at least one 120 Hz frame, and at most a short pause, so a
        // late observation does not drag the avatar along slowly.
        public const double MinInterval = 1.0 / 120.0;
        public const double MaxInterval = 0.2;

        /// <summary>
        /// How far along from what is shown to the newest observation: 0 when it arrived, 1 one interval
        /// later, and held at 1 when the next one is late (no guessing ahead).
        /// </summary>
        public static float Progress(double now, double arrivedAt, double interval)
        {
            return interval > 0.0 ? Mathf.Clamp01((float)((now - arrivedAt) / interval)) : 1f;
        }

        /// <summary>
        /// The next presence: up over <see cref="FadeInSeconds"/> while tracked, held for
        /// <see cref="HoldSeconds"/> after the part is lost, then down over <see cref="FadeOutSeconds"/>.
        /// </summary>
        public static float NextPresence(float presence, bool usable, double lostSeconds, float elapsedSeconds)
        {
            return NextPresence(presence, usable, lostSeconds, elapsedSeconds, HoldSeconds, FadeOutSeconds);
        }

        /// <summary>
        /// The next presence with its own times: up over <paramref name="fadeInSeconds"/> while tracked, held
        /// for <paramref name="holdSeconds"/> after the part is lost (infinity to keep it), then down over
        /// <paramref name="fadeOutSeconds"/>.
        /// </summary>
        public static float NextPresence(float presence, bool usable, double lostSeconds, float elapsedSeconds, double holdSeconds, double fadeOutSeconds, double fadeInSeconds = FadeInSeconds)
        {
            if (usable)
            {
                return Mathf.Min(1f, presence + (float)(elapsedSeconds / fadeInSeconds));
            }

            if (lostSeconds <= holdSeconds)
            {
                return presence;
            }

            return Mathf.Max(0f, presence - (float)(elapsedSeconds / fadeOutSeconds));
        }

        /// <summary>How many of the latest intervals between observations the move is timed by.</summary>
        public const int IntervalSpan = 4;

        /// <summary>
        /// How much longer than the average interval the move takes, so it is still going when the next
        /// observation comes a little late instead of standing still until it does.
        /// </summary>
        public const double IntervalStretch = 1.3;

        /// <summary>
        /// The interval to move over toward an observation taken at <paramref name="observedAt"/>: the
        /// average time between the observations since <paramref name="earlierObservedAt"/>,
        /// <paramref name="gaps"/> observations before it, times <see cref="IntervalStretch"/>, within the
        /// bounds; the shortest when there is none to move from.
        /// </summary>
        /// <remarks>
        /// Not the time since the one before alone: on the user's recording of 2026-12-09 the camera gave
        /// about 18 images a second, but their times often came 70 and 25 ms apart in turn, so the arm dashed to an
        /// observation in 25 ms, stood still until the next, and jumped up to 9 cm a frame in fast swings.
        /// Averaged and stretched, the largest jump there was 5 cm, the frames standing still in fast swings
        /// were halved twice, and the avatar followed about 8 ms later.
        /// </remarks>
        public static double Interval(bool fresh, double observedAt, double earlierObservedAt, int gaps)
        {
            if (fresh || gaps <= 0)
            {
                return MinInterval;
            }

            return Math.Min(MaxInterval, Math.Max(MinInterval, IntervalStretch * (observedAt - earlierObservedAt) / gaps));
        }
    }
}
