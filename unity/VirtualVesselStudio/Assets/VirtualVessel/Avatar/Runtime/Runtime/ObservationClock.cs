using System;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The seconds since the last rendered frame, worked out in one place for every step of the avatar's
    /// motion: inside <see cref="ObservationClock"/>, and for the steps that follow every frame rather than
    /// observations, the clearance (avatar detailed design 7.6) and the arms' turning limit (7.8).
    /// </summary>
    public sealed class FrameClock
    {
        private double _lastNow = double.NaN;

        /// <summary>Seconds since the last call, never negative; <paramref name="first"/> on the first call, when it is 0.</summary>
        public float Tick(double now, out bool first)
        {
            first = double.IsNaN(_lastNow);
            float elapsed = first ? 0f : (float)Math.Max(0.0, now - _lastNow);
            _lastNow = now;
            return elapsed;
        }
    }

    /// <summary>
    /// The timing of one tracked part's observations (avatar detailed design 7.3): when the newest was taken
    /// and arrived, and how far along the move toward it is. Shared by the face, the body, and the hands.
    /// </summary>
    public sealed class ObservationClock
    {
        private readonly FrameClock _frames = new FrameClock();
        private double _arrivedAt;
        private double _lastFrame = double.NaN;
        private double _interval = MotionTiming.MinInterval;

        // The times of the latest observations, oldest first once full, for the average interval.
        private readonly double[] _recent = new double[MotionTiming.IntervalSpan + 1];
        private int _recentCount;

        /// <summary>When the newest observation was taken; NaN before the first.</summary>
        public double ObservedAt { get; private set; } = double.NaN;

        public bool HasObserved => !double.IsNaN(ObservedAt);

        /// <summary>Seconds since the last frame, 0 on the first; called once a frame, before <see cref="Arrive"/>.</summary>
        public float Tick(double now)
        {
            float elapsed = _frames.Tick(now, out _);
            _lastFrame = now - elapsed;
            return elapsed;
        }

        /// <summary>Whether an observation taken at <paramref name="timestamp"/> is not the newest one already taken.</summary>
        public bool IsNew(double timestamp)
        {
            return timestamp != ObservedAt;
        }

        /// <summary>
        /// Takes an observation taken at <paramref name="timestamp"/>, arriving <paramref name="now"/>; the move
        /// toward it takes the average time between the latest ones (<see cref="MotionTiming.Interval"/>);
        /// a <paramref name="fresh"/> one starts the count again.
        /// </summary>
        /// <remarks>
        /// The move starts from what the last frame showed, so it is timed from that frame: timed from this
        /// one, every frame an observation arrives would show the last frame again, and 30 observations a
        /// second at 60 frames would move only every other frame.
        /// </remarks>
        public void Arrive(bool fresh, double timestamp, double now)
        {
            if (fresh)
            {
                _recentCount = 0;
            }

            if (_recentCount == _recent.Length)
            {
                Array.Copy(_recent, 1, _recent, 0, _recent.Length - 1);
                _recentCount--;
            }

            _recent[_recentCount++] = timestamp;
            _interval = MotionTiming.Interval(fresh, timestamp, _recent[0], _recentCount - 1);
            ObservedAt = timestamp;
            _arrivedAt = fresh || double.IsNaN(_lastFrame) ? now : _lastFrame;
        }

        /// <summary>How far along the move toward the newest observation is, 0 to 1 (<see cref="MotionTiming.Progress"/>).</summary>
        public float Progress(double now)
        {
            return MotionTiming.Progress(now, _arrivedAt, _interval);
        }
    }
}
