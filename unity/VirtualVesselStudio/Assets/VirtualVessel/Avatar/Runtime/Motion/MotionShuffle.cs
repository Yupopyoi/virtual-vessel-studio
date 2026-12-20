using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Plays the motions the user enabled one after another in random order (avatar detailed design 7.12): each
    /// to its end, then the next, blended from the last pose over <see cref="BlendSeconds"/>. The next motion is
    /// read while one plays; while none is ready the last pose is held. With an idle, the idle plays first, between
    /// motions, and for as long as no motion is ready, so the avatar waits as a person does rather than standing still.
    /// </summary>
    /// <remarks>Main thread only; allocates nothing per frame apart from starting a read.</remarks>
    public sealed class MotionShuffle
    {
        /// <summary>How long one motion blends into the next, seconds.</summary>
        public const float BlendSeconds = 0.5f;

        private readonly Func<IReadOnlyList<MotionRecord>> _list;
        private readonly Func<MotionRecord, Task<HumanMotion>> _load;
        private readonly Func<double> _random;
        private readonly Action<string, Exception> _failed;
        private readonly Func<double, HumanMotion> _idle;
        private readonly HashSet<string> _unreadable = new HashSet<string>(StringComparer.Ordinal);
        private readonly HumanPose _from = new HumanPose();
        private readonly HumanPose _to = new HumanPose();
        private HumanMotion _current;
        private bool _idling;
        private string _currentId;
        private double _startedAt;
        private bool _blending;
        private Task<HumanMotion> _next;
        private string _nextId;
        private bool _listChanged = true;

        // Whether choosing again may find a motion: false after a choice found none, until the list changes.
        private bool _mayChoose = true;

        /// <param name="list">The registered motions; read when the next one is chosen.</param>
        /// <param name="load">Reads a motion; may finish later.</param>
        /// <param name="random">A number from 0 to below 1.</param>
        /// <param name="failed">Told about a motion that could not be read, which is not tried again.</param>
        /// <param name="idle">Makes the idle that starts at the time given; null for none.</param>
        public MotionShuffle(Func<IReadOnlyList<MotionRecord>> list, Func<MotionRecord, Task<HumanMotion>> load, Func<double> random, Action<string, Exception> failed = null, Func<double, HumanMotion> idle = null)
        {
            _list = list ?? throw new ArgumentNullException(nameof(list));
            _load = load ?? throw new ArgumentNullException(nameof(load));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _failed = failed;
            _idle = idle;
        }

        /// <summary>The motion that plays, or null before one is ready.</summary>
        public HumanMotion Current => _current;

        /// <summary>The registration of the motion that plays; null while the idle plays.</summary>
        public string CurrentId => _currentId;

        /// <summary>Whether the idle plays.</summary>
        public bool Idling => _idling;

        /// <summary>Starts over with a motion chosen anew, as when the automatic motion is turned on.</summary>
        public void Restart()
        {
            _current = null;
            _currentId = null;
            _idling = false;
            _blending = false;
            _listChanged = true;
        }

        /// <summary>Notes that the registrations changed, so a motion turned off or deleted is not chosen next.</summary>
        public void ListChanged()
        {
            _listChanged = true;
        }

        /// <summary>
        /// Writes the pose at <paramref name="seconds"/> into <paramref name="into"/>; false while no motion is ready,
        /// when the avatar is left as it is without one.
        /// </summary>
        public bool Sample(double seconds, HumanPose into)
        {
            if (_listChanged)
            {
                _listChanged = false;
                if (_next == null || !IsStillEnabled(_nextId))
                {
                    Choose();
                }
            }
            else if (_next == null && _mayChoose)
            {
                Choose();
            }

            bool ended = _current == null || seconds - _startedAt >= _current.Seconds;
            if (ended)
            {
                bool ready = _next != null && _next.IsCompleted;

                // A motion follows the idle, and the idle follows a motion, so motions never run back to back.
                if (ready && (_idle == null || _idling))
                {
                    Switch(seconds);
                }

                bool stillEnded = _current == null || seconds - _startedAt >= _current.Seconds;
                if (stillEnded && _idle != null)
                {
                    Begin(_idle(seconds), null, true, seconds);
                }
            }

            if (_current == null)
            {
                return false;
            }

            float at = (float)(seconds - _startedAt);
            _current.Sample(at, into);
            if (_blending)
            {
                float t = at / BlendSeconds;
                if (t >= 1f)
                {
                    _blending = false;
                }
                else
                {
                    _to.CopyFrom(into);
                    HumanPose.Lerp(_from, _to, Smooth(t), into);
                }
            }

            return true;
        }

        /// <summary>
        /// The registration to play next: a random enabled one that could be read, not <paramref name="lastId"/>
        /// unless it is the only one; null when there is none. <paramref name="random"/> is from 0 to below 1. Pure.
        /// </summary>
        public static MotionRecord ChooseNext(IReadOnlyList<MotionRecord> records, string lastId, ICollection<string> unreadable, double random)
        {
            var choices = new List<MotionRecord>();
            foreach (MotionRecord record in records ?? Array.Empty<MotionRecord>())
            {
                if (record.Enabled && !unreadable.Contains(record.Id))
                {
                    choices.Add(record);
                }
            }

            if (choices.Count > 1)
            {
                choices.RemoveAll(r => r.Id == lastId);
            }

            if (choices.Count == 0)
            {
                return null;
            }

            int index = (int)(Math.Max(0.0, Math.Min(0.999999, random)) * choices.Count);
            return choices[index];
        }

        // Eases in and out, so the blend neither starts nor stops with a jolt.
        private static float Smooth(float t)
        {
            return t * t * (3f - (2f * t));
        }

        private bool IsStillEnabled(string id)
        {
            if (id == null)
            {
                return false;
            }

            foreach (MotionRecord record in _list() ?? Array.Empty<MotionRecord>())
            {
                if (record.Id == id)
                {
                    return record.Enabled;
                }
            }

            return false;
        }

        private void Choose()
        {
            MotionRecord record = ChooseNext(_list(), _currentId, _unreadable, _random());
            _mayChoose = record != null;
            _nextId = record?.Id;

            // The only motion plays again as it was read.
            _next = record == null ? null : record.Id == _currentId && _current != null ? Task.FromResult(_current) : Load(record);
        }

        private async Task<HumanMotion> Load(MotionRecord record)
        {
            try
            {
                return await _load(record);
            }
            catch (Exception exception)
            {
                // Whatever went wrong, the motion is reported once and left out, so it is not read every frame.
                _unreadable.Add(record.Id);
                _failed?.Invoke(record.Id, exception);
                return null;
            }
        }

        private void Switch(double seconds)
        {
            HumanMotion next = _next.Status == TaskStatus.RanToCompletion ? _next.Result : null;
            string nextId = _nextId;
            _next = null;
            _nextId = null;
            if (next == null)
            {
                // Not readable, or the read failed: another is chosen on the next frame.
                return;
            }

            Begin(next, nextId, false, seconds);
        }

        private void Begin(HumanMotion next, string id, bool idling, double seconds)
        {
            if (_current != null)
            {
                _current.Sample(_current.Seconds, _from);
                _blending = true;
            }

            _current = next;
            _currentId = id;
            _idling = idling;
            _startedAt = seconds;
        }
    }
}
