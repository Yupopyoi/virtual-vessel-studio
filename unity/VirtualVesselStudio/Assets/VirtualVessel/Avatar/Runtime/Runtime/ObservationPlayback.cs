using System;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Plays tracking observations back a short, steady delay after their images were taken (avatar
    /// detailed design 7.3), so each move runs on the clock the images were taken on rather than on when
    /// they happened to arrive. Observations reach Avatar 0 to 40 ms apart from when they were taken; moved
    /// as they arrived, the avatar sped up and stopped with every observation, and long hair and clothes made
    /// that visible as a fine shake.
    /// </summary>
    /// <remarks>
    /// The motion classes run on the playback time this returns, in place of the frame's own time, and
    /// take the parts of <see cref="Current"/>: each part's next observation is handed over once the
    /// playback time reaches the start of the move toward it, so a move runs from one observation's time
    /// to the next one's. A part that is lost is handed over at once, so the avatar holds without waiting.
    /// The state lives here; the delay is the pure <see cref="TargetDelay"/> and <see cref="NextDelay"/>.
    /// Nothing is allocated per frame (CLAUDE.md 23).
    /// </remarks>
    public sealed class ObservationPlayback
    {
        /// <summary>
        /// The share of observations the delay waits for. Measured on the user's camera (2026-12-06, avatar
        /// detailed design 7.3): waiting for 95% of them took the frame-to-frame changes in the head's speed
        /// to 35-39% of moving on arrival, for 18-27 ms more lag.
        /// </summary>
        public const double DelayShare = 0.95;

        /// <summary>Seconds of observations the delay is worked out from.</summary>
        public const double DelayWindowSeconds = 2.0;

        /// <summary>
        /// How fast the delay may change, in seconds a second: the playback runs at most 5% slower or faster
        /// than real time while the delay follows the arrivals, which the eye does not take for a jerk.
        /// </summary>
        public const double MaxDelayChangePerSecond = 0.05;

        /// <summary>The longest delay, so a slow or stalled source does not hold the avatar far behind.</summary>
        public const double MaxDelay = 0.25;

        // A part's observations waiting to be handed over: a few at 30 per second within the longest delay.
        private const int QueueCapacity = 16;

        // The waits seen within the window: about four parts at 30 per second for 2 s.
        private const int SampleCapacity = 256;

        private readonly PartQueue<BodyPose> _body;
        private readonly PartQueue<HandPose> _leftHand;
        private readonly PartQueue<HandPose> _rightHand;
        private readonly PartQueue<FacePose> _face;
        private readonly double[] _sampledAt = new double[SampleCapacity];
        private readonly double[] _samples = new double[SampleCapacity];
        private readonly double[] _scratch = new double[SampleCapacity];
        private int _sampleCount;
        private int _nextSample;
        private double _target = double.NaN;
        private double _lastNow = double.NaN;

        public ObservationPlayback()
        {
            _body = new PartQueue<BodyPose>(Current.Body, (to, from) => to.CopyFrom(from));
            _leftHand = new PartQueue<HandPose>(Current.LeftHand, (to, from) => to.CopyFrom(from));
            _rightHand = new PartQueue<HandPose>(Current.RightHand, (to, from) => to.CopyFrom(from));
            _face = new PartQueue<FacePose>(Current.Face, (to, from) => to.CopyFrom(from));
        }

        /// <summary>The parts as handed over at the playback time.</summary>
        public TrackingFrame Current { get; } = new TrackingFrame();

        /// <summary>Seconds the playback runs behind; 0 before the first observation.</summary>
        public double Delay { get; private set; }

        /// <summary>
        /// Takes this frame's tracking and returns the playback time, which the motion classes use as the
        /// time now; <see cref="Current"/> then holds the parts to show.
        /// </summary>
        /// <param name="live">The tracking source's current frame.</param>
        /// <param name="now">Seconds on the clock of the parts' timestamps.</param>
        public double Update(TrackingFrame live, double now)
        {
            if (live == null)
            {
                throw new ArgumentNullException(nameof(live));
            }

            bool sampled = Take(_body.Take(live.Body, now), now);
            sampled |= Take(_leftHand.Take(live.LeftHand, now), now);
            sampled |= Take(_rightHand.Take(live.RightHand, now), now);
            sampled |= Take(_face.Take(live.Face, now), now);
            bool hadTarget = !double.IsNaN(_target);
            if (sampled)
            {
                _target = TargetDelay(_sampledAt, _samples, _sampleCount, now - DelayWindowSeconds, _scratch);
            }

            double elapsed = double.IsNaN(_lastNow) ? 0.0 : Math.Max(0.0, now - _lastNow);
            _lastNow = now;

            // The first delay is taken at once: nothing has been played back yet to keep steady.
            Delay = hadTarget ? NextDelay(Delay, _target, elapsed) : (double.IsNaN(_target) ? 0.0 : _target);
            double playback = now - Delay;
            _body.Release(playback);
            _leftHand.Release(playback);
            _rightHand.Release(playback);
            _face.Release(playback);
            Current.Sequence = live.Sequence;
            Current.Time = live.Time;
            return playback;
        }

        /// <summary>
        /// The delay that has <see cref="DelayShare"/> of the waits since <paramref name="since"/> handed over
        /// in time, within 0 and <see cref="MaxDelay"/>; NaN when there are none. A wait is from when one
        /// observation was taken to when the next one arrived: the move toward the next starts at the first
        /// one's time, so it has to be there by then. Pure apart from sorting into the caller's
        /// <paramref name="scratch"/>, which keeps the frame free of allocations.
        /// </summary>
        public static double TargetDelay(double[] sampledAt, double[] samples, int count, double since, double[] scratch)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (sampledAt[i] >= since)
                {
                    scratch[n++] = samples[i];
                }
            }

            if (n == 0)
            {
                return double.NaN;
            }

            Array.Sort(scratch, 0, n);
            int index = Math.Min(n - 1, (int)Math.Ceiling(DelayShare * n) - 1);
            return Math.Min(MaxDelay, Math.Max(0.0, scratch[Math.Max(0, index)]));
        }

        /// <summary>
        /// The delay after <paramref name="elapsed"/> seconds: toward <paramref name="target"/> by at most
        /// <see cref="MaxDelayChangePerSecond"/>, or kept when there is no target. Pure.
        /// </summary>
        public static double NextDelay(double delay, double target, double elapsed)
        {
            if (double.IsNaN(target))
            {
                return delay;
            }

            double step = MaxDelayChangePerSecond * elapsed;
            return Math.Max(delay - step, Math.Min(delay + step, target));
        }

        /// <summary>
        /// When the playback hands over an observation taken at <paramref name="timestamp"/>: when the move
        /// toward it starts, one interval (<see cref="MotionTiming.Interval"/>) before it; at once for the
        /// first. Pure.
        /// </summary>
        public static double HandOverAt(double timestamp, double previousTimestamp)
        {
            bool first = double.IsNaN(previousTimestamp);
            return timestamp - MotionTiming.Interval(first, timestamp, previousTimestamp);
        }

        private bool Take(double sample, double now)
        {
            if (double.IsNaN(sample))
            {
                return false;
            }

            _sampledAt[_nextSample] = now;
            _samples[_nextSample] = sample;
            _nextSample = (_nextSample + 1) % SampleCapacity;
            _sampleCount = Math.Min(SampleCapacity, _sampleCount + 1);
            return true;
        }

        /// <summary>One part's observations waiting for the playback, oldest first, and the one handed over.</summary>
        private sealed class PartQueue<T>
            where T : TrackedPart, new()
        {
            private readonly T[] _entries = new T[QueueCapacity];
            private readonly double[] _previous = new double[QueueCapacity];
            private readonly T _shown;
            private readonly Action<T, T> _copy;
            private int _first;
            private int _count;
            private double _newest = double.NaN;

            public PartQueue(T shown, Action<T, T> copy)
            {
                _shown = shown;
                _copy = copy;
                for (int i = 0; i < QueueCapacity; i++)
                {
                    _entries[i] = new T();
                }
            }

            /// <summary>Queues <paramref name="live"/> when it is a new observation; returns its wait, NaN for none.</summary>
            public double Take(T live, double now)
            {
                if (!live.IsUsable)
                {
                    // Lost: handed over at once, so the avatar holds what it shows instead of playing on.
                    _count = 0;
                    _copy(_shown, live);
                    return double.NaN;
                }

                if (!double.IsNaN(_newest) && live.Timestamp <= _newest)
                {
                    return double.NaN;
                }

                if (_count == QueueCapacity)
                {
                    // Only when the playback has stalled; the oldest is the one it would have passed over.
                    _first = (_first + 1) % QueueCapacity;
                    _count--;
                }

                int slot = (_first + _count) % QueueCapacity;
                _copy(_entries[slot], live);
                _previous[slot] = _newest;
                _count++;
                double wait = double.IsNaN(_newest) ? double.NaN : now - _newest;
                _newest = live.Timestamp;
                return wait;
            }

            /// <summary>Hands over every observation whose move has started by <paramref name="playback"/>.</summary>
            public void Release(double playback)
            {
                while (_count > 0 && HandOverAt(_entries[_first].Timestamp, _previous[_first]) <= playback)
                {
                    _copy(_shown, _entries[_first]);
                    _first = (_first + 1) % QueueCapacity;
                    _count--;
                }
            }
        }
    }
}
