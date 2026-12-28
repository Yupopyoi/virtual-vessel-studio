using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Plays the motions the user enabled one after another in random order (avatar detailed design 7.12): each
    /// to its end, then the next, blended from the last pose over <see cref="BlendSeconds"/>. The next motion is
    /// read while one plays; while none is ready the last pose is held. With an idle, the idle plays first, between
    /// motions, and for as long as no motion is ready, so the avatar waits as a person does rather than standing still.
    /// A motion starts where the body stands: it is shifted across the floor by the difference between where the
    /// last pose stood and where the motion begins, and the idle eases that shift away (see <see cref="ReturnSeconds"/>).
    /// </summary>
    /// <remarks>Main thread only; allocates nothing per frame apart from starting a read.</remarks>
    public sealed class MotionShuffle
    {
        /// <summary>How long one motion blends into the next, seconds.</summary>
        public const float BlendSeconds = 0.8f;

        /// <summary>
        /// How long the idle takes, after its blend, to walk the body back across the floor to where the idle stands,
        /// seconds. Motions are made standing anywhere (Unity-chan's stand 4 to 6 cm from their rest), and some end
        /// elsewhere; moving there within the blend looked like a lurch (user's check, 2026-12-20).
        /// </summary>
        public const float ReturnSeconds = 3f;

        private readonly Func<IReadOnlyList<MotionRecord>> _list;
        private readonly Func<MotionRecord, Task<HumanMotion>> _load;
        private readonly Func<double> _random;
        private readonly Action<string, Exception> _failed;
        private readonly Func<double, HumanMotion> _idle;
        private readonly HashSet<string> _unreadable = new HashSet<string>(StringComparer.Ordinal);
        private readonly HumanPose _from = new HumanPose();
        private readonly HumanPose _to = new HumanPose();

        // The pose last written, so a blend keeps each bone turning the way it went (HumanPose.Blend).
        private readonly HumanPose _shown = new HumanPose();
        private bool _hasShown;
        private HumanMotion _current;
        private HumanMotion _leaving;
        private float _share = 1f;

        // The scale of the motion that plays, and the shift across the floor it is played with, in the avatar's
        // meters (horizontal only).
        private float _scale = 1f;
        private Vector3 _shift;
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

        /// <summary>The motion that plays blends from, while it does; null otherwise.</summary>
        public HumanMotion Leaving => _blending ? _leaving : null;

        /// <summary>
        /// How far the blend from <see cref="Leaving"/> has come, eased, from 0 to 1; 1 when none is under way. A
        /// bone only one of the two motions moves is held at that motion's pose and handed over by this much
        /// (<see cref="MotionPlayer.Apply(HumanMotion, HumanPose, HumanMotion, float, double)"/>).
        /// </summary>
        public float Share => _blending ? _share : 1f;

        /// <summary>The registration of the motion that plays; null while the idle plays.</summary>
        public string CurrentId => _currentId;

        /// <summary>Whether the idle plays.</summary>
        public bool Idling => _idling;

        /// <summary>Starts over with a motion chosen anew, as when the automatic motion is turned on.</summary>
        public void Restart()
        {
            _shift = Vector3.zero;
            _current = null;
            _currentId = null;
            _idling = false;
            _blending = false;
            _leaving = null;
            _hasShown = false;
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
            return Sample(seconds, into, null);
        }

        /// <summary>
        /// As <see cref="Sample(double, HumanPose)"/>, for an avatar on which <paramref name="scaleOf"/> gives how much
        /// a motion's places grow (<see cref="MotionPlayer.ScaleOf"/>); null for 1. Poses of motions of other
        /// scales are blended and shifted in the avatar's meters. The pose is the motion's, in its own scale.
        /// </summary>
        public bool Sample(double seconds, HumanPose into, Func<HumanMotion, float> scaleOf)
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
                    Switch(seconds, scaleOf);
                }

                bool stillEnded = _current == null || seconds - _startedAt >= _current.Seconds;
                if (stillEnded && _idle != null)
                {
                    Begin(_idle(seconds), null, true, seconds, scaleOf);
                }
            }

            if (_current == null)
            {
                return false;
            }

            float at = (float)(seconds - _startedAt);
            _current.Sample(at, into);
            into.RootPosition += ShiftAt(_shift, _idling, at) / _scale;
            if (_blending)
            {
                float t = at / BlendSeconds;
                if (t >= 1f)
                {
                    _blending = false;
                    _leaving = null;
                }
                else
                {
                    _to.CopyFrom(into);
                    HoldOwnBones(_leaving, _current, _from, _to);
                    _share = Smooth(t);
                    HumanPose.Blend(_from, _to, _share, _hasShown ? _shown : null, into);
                }
            }

            _shown.CopyFrom(into);
            _hasShown = true;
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

        /// <summary>
        /// The shift across the floor a motion is played with, <paramref name="at"/> seconds after it began: a
        /// motion keeps all of it, so it moves as it was made from where the body stood, and the idle eases it away
        /// after its blend. Pure.
        /// </summary>
        public static Vector3 ShiftAt(Vector3 shift, bool idling, float at)
        {
            return idling ? shift * (1f - Smooth(Mathf.Clamp01((at - BlendSeconds) / ReturnSeconds))) : shift;
        }

        /// <summary>
        /// Where <paramref name="pose"/> puts the hips across the floor, in the avatar's meters for a motion of
        /// <paramref name="scale"/>; the avatar's own rest is the same for every motion and left out. Pure.
        /// </summary>
        public static Vector3 FloorPlace(HumanPose pose, float scale)
        {
            Vector3 place = (pose.RootPosition + (pose.RootRotation * pose.Hips)) * scale;
            return new Vector3(place.x, 0f, place.z);
        }

        /// <summary>
        /// Writes the places of <paramref name="pose"/> grown by <paramref name="factor"/> back into it, as a pose of
        /// a motion of one scale is put in another's. Pure apart from writing the caller's buffer.
        /// </summary>
        public static void ScalePlaces(HumanPose pose, float factor)
        {
            pose.RootPosition *= factor;
            pose.Hips *= factor;
            pose.LeftAnkle *= factor;
            pose.RightAnkle *= factor;
        }

        /// <summary>
        /// Keeps each bone only one of two motions moves at that motion's pose on both sides of a blend, so blending
        /// does not turn it toward the other's meaningless rotation; the player hands it over instead. Pure apart
        /// from writing the caller's poses.
        /// </summary>
        public static void HoldOwnBones(HumanMotion from, HumanMotion to, HumanPose fromPose, HumanPose toPose)
        {
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                bool inFrom = from.Moves((AvatarBone)i);
                bool inTo = to.Moves((AvatarBone)i);
                if (inFrom && !inTo)
                {
                    toPose.Rotations[i] = fromPose.Rotations[i];
                }
                else if (inTo && !inFrom)
                {
                    fromPose.Rotations[i] = toPose.Rotations[i];
                }
            }
        }

        // Eases in and out, so the blend neither starts nor stops with a jolt.
        private static float Smooth(float t)
        {
            return t * t * (3f - (2f * t));
        }

        private static float ScaleOf(Func<HumanMotion, float> scaleOf, HumanMotion motion)
        {
            float scale = scaleOf?.Invoke(motion) ?? 1f;
            return scale > 0f && !float.IsNaN(scale) && !float.IsInfinity(scale) ? scale : 1f;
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

        private void Switch(double seconds, Func<HumanMotion, float> scaleOf)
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

            Begin(next, nextId, false, seconds, scaleOf);
        }

        private void Begin(HumanMotion next, string id, bool idling, double seconds, Func<HumanMotion, float> scaleOf)
        {
            float scale = ScaleOf(scaleOf, next);
            if (_current != null)
            {
                // The last pose as it was shown, then put in the next motion's scale; the next motion is shifted
                // so that it begins where that pose stood.
                _current.Sample(_current.Seconds, _from);
                Vector3 shown = ShiftAt(_shift, _idling, _current.Seconds);
                Vector3 stood = FloorPlace(_from, _scale) + shown;
                next.Sample(0f, _to);
                _shift = stood - FloorPlace(_to, scale);
                ScalePlaces(_from, _scale / scale);
                _from.RootPosition += shown / scale;
                _leaving = _current;
                _share = 0f;
                _blending = true;
            }
            else
            {
                _shift = Vector3.zero;
            }

            _scale = scale;
            _current = next;
            _currentId = id;
            _idling = idling;
            _startedAt = seconds;
        }
    }
}
