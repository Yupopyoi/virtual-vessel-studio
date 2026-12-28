using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The upper arm about the shoulder, carrying the forearm and hand without turning them: the upper arm
    /// against the head, and the forearm and hand against the torso. A head the shoulder is already in is
    /// left out, as no turn about it would help.
    /// </summary>
    internal readonly struct UpperArmHit : ITurnHit
    {
        private readonly PlacedBody _body;
        private readonly Vector3 _upperArm;
        private readonly Vector3 _forearm;
        private readonly Vector3 _hand;
        private readonly ArmShape _thickness;
        private readonly int _parts;

        public UpperArmHit(PlacedBody body, Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
        {
            _body = body;
            Pivot = shoulder;
            _upperArm = upperArm;
            _forearm = forearm;
            _hand = hand;
            _thickness = thickness;
            _parts = 0;
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = body[i];
                if (part.Exists && !(part.Round && part.Hits(shoulder, shoulder, thickness.UpperRadius)))
                {
                    _parts |= 1 << i;
                }
            }
        }

        public Vector3 Pivot { get; }

        public Vector3 Direction => _upperArm;

        public bool Hits(Quaternion turn, out Vector3 center)
        {
            Vector3 elbow = Pivot + (turn * _upperArm);
            Vector3 wrist = elbow + _forearm;
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = _body[i];
                bool hit = (_parts & (1 << i)) != 0
                    && (part.Round
                        ? part.Hits(Pivot, elbow, _thickness.UpperRadius)
                        : part.Hits(elbow, elbow, _thickness.LowerRadius));
                if (hit)
                {
                    center = part.Center;
                    return true;
                }
            }

            center = default;
            return false;
        }
    }

    /// <summary>
    /// The forearm and hand about the elbow, against the head and torso. A part the elbow is in is left
    /// out, and the head when <c>leaveHead</c> (a hand held on the face).
    /// </summary>
    internal readonly struct ForearmHit : ITurnHit
    {
        private readonly PlacedBody _body;
        private readonly Vector3 _forearm;
        private readonly Vector3 _hand;
        private readonly ArmShape _thickness;
        private readonly int _parts;

        public ForearmHit(PlacedBody body, Vector3 elbow, Vector3 forearm, Vector3 hand, ArmShape thickness, bool leaveHead = false)
        {
            _body = body;
            Pivot = elbow;
            _forearm = forearm;
            _hand = hand;
            _thickness = thickness;
            _parts = 0;
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = body[i];
                if (part.Exists && !(leaveHead && part.Round) && !part.Hits(elbow, elbow, thickness.LowerRadius))
                {
                    _parts |= 1 << i;
                }
            }
        }

        public Vector3 Pivot { get; }

        public Vector3 Direction => _forearm;

        public bool Hits(Quaternion turn, out Vector3 center)
        {
            Vector3 wrist = Pivot + (turn * _forearm);
            Vector3 tip = wrist + (turn * _hand);
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = _body[i];
                if ((_parts & (1 << i)) != 0 && (part.Hits(Pivot, wrist, _thickness.LowerRadius) || part.Hits(wrist, tip, _thickness.HandRadius)))
                {
                    center = part.Center;
                    return true;
                }
            }

            center = default;
            return false;
        }
    }

    /// <summary>The whole arm about the shoulder, the forearm and hand carried unturned, against the head alone.</summary>
    internal readonly struct RaisedArmHit : ITurnHit
    {
        private readonly PlacedPart _head;
        private readonly Vector3 _upperArm;
        private readonly Vector3 _forearm;
        private readonly Vector3 _hand;
        private readonly ArmShape _thickness;

        public RaisedArmHit(PlacedPart head, Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
        {
            _head = head;
            Pivot = shoulder;
            _upperArm = upperArm;
            _forearm = forearm;
            _hand = hand;
            _thickness = thickness;
        }

        public Vector3 Pivot { get; }

        public Vector3 Direction => _upperArm + _forearm;

        public bool Hits(Quaternion turn, out Vector3 center)
        {
            Vector3 elbow = Pivot + (turn * _upperArm);
            Vector3 wrist = elbow + (turn * _forearm);
            Vector3 tip = wrist + (turn * _hand);
            center = _head.Center;
            return _head.Hits(Pivot, elbow, _thickness.UpperRadius) || _head.Hits(elbow, wrist, _thickness.LowerRadius) || _head.Hits(wrist, tip, _thickness.HandRadius);
        }
    }

    /// <summary>
    /// An arm's forearm and hand against the hips and skirt from every side: turned about the shoulder, the
    /// upper arm carries them without turning them; with no upper arm, they turn about the elbow, and a
    /// band the elbow is in is left out, as no turn about it would help.
    /// </summary>
    internal readonly struct HipsHit : ITurnHit
    {
        private readonly PlacedBody _hips;
        private readonly Vector3 _upperArm;
        private readonly Vector3 _forearm;
        private readonly Vector3 _hand;
        private readonly ArmShape _thickness;
        private readonly int _parts;

        public HipsHit(PlacedBody hips, Vector3 pivot, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness)
        {
            _hips = hips;
            Pivot = pivot;
            _upperArm = upperArm;
            _forearm = forearm;
            _hand = hand;
            _thickness = thickness;
            _parts = 0;
            bool aboutElbow = upperArm.sqrMagnitude <= 0f;
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = hips[i];
                if (part.Exists && !(aboutElbow && part.HitsAnySide(pivot, pivot, thickness.LowerRadius, out _)))
                {
                    _parts |= 1 << i;
                }
            }
        }

        public Vector3 Pivot { get; }

        public Vector3 Direction => _upperArm.sqrMagnitude > 0f ? _upperArm : _forearm;

        public bool Hits(Quaternion turn, out Vector3 center)
        {
            return Reaches(turn, out center, out _);
        }

        /// <summary>Whether the limb reaches in as it is, and where across the first band it comes nearest the axis.</summary>
        public bool Nearest(out Vector2 nearest)
        {
            return Reaches(Quaternion.identity, out _, out nearest);
        }

        private bool Reaches(Quaternion turn, out Vector3 center, out Vector2 nearest)
        {
            bool whole = _upperArm.sqrMagnitude > 0f;
            Vector3 elbow = Pivot + (turn * _upperArm);
            Vector3 wrist = elbow + (whole ? _forearm : turn * _forearm);
            Vector3 tip = wrist + (whole ? _hand : turn * _hand);
            for (int i = 0; i < PlacedBody.Count; i++)
            {
                PlacedPart part = _hips[i];
                if ((_parts & (1 << i)) != 0
                    && (part.HitsAnySide(elbow, wrist, _thickness.LowerRadius, out nearest) || part.HitsAnySide(wrist, tip, _thickness.HandRadius, out nearest)))
                {
                    center = part.Center;
                    return true;
                }
            }

            center = default;
            nearest = default;
            return false;
        }
    }

    /// <summary>
    /// One arm against the other's forearm and hand (not hand against hand): turned about the shoulder, the
    /// upper arm carries the forearm and hand without turning them; with no upper arm, the forearm and hand
    /// turn about the elbow.
    /// </summary>
    internal readonly struct CrossHit : ITurnHit
    {
        private readonly Vector3 _upperArm;
        private readonly Vector3 _forearm;
        private readonly Vector3 _hand;
        private readonly ArmShape _thickness;
        private readonly Vector3 _otherElbow;
        private readonly Vector3 _otherForearm;
        private readonly Vector3 _otherHand;
        private readonly ArmShape _otherThickness;

        public CrossHit(Vector3 pivot, Vector3 upperArm, Vector3 forearm, Vector3 hand, ArmShape thickness, Vector3 otherElbow, Vector3 otherForearm, Vector3 otherHand, ArmShape otherThickness)
        {
            Pivot = pivot;
            _upperArm = upperArm;
            _forearm = forearm;
            _hand = hand;
            _thickness = thickness;
            _otherElbow = otherElbow;
            _otherForearm = otherForearm;
            _otherHand = otherHand;
            _otherThickness = otherThickness;
        }

        public Vector3 Pivot { get; }

        public Vector3 Direction => _upperArm.sqrMagnitude > 0f ? _upperArm : _forearm;

        public bool Hits(Quaternion turn, out Vector3 center)
        {
            center = _otherElbow + (_otherForearm * 0.5f);
            return _upperArm.sqrMagnitude > 0f
                ? ArmCrossing.Crosses(Pivot + (turn * _upperArm), _forearm, _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, ArmCrossing.MarginMeters, otherHandTucked: true)
                : ArmCrossing.Crosses(Pivot, turn * _forearm, turn * _hand, _thickness, _otherElbow, _otherForearm, _otherHand, _otherThickness, ArmCrossing.MarginMeters, otherHandTucked: true);
        }
    }
}
