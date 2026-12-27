using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Finds the least turn of a limb about a pivot that takes it out of what it reaches into
    /// (<see cref="ITurnHit"/>), for keeping the arms out of the body (avatar detailed design 7.6). Pure.
    /// </summary>
    internal static class ArmTurn
    {
        /// <summary>The most an arm is turned; past it the arm stays where that turn puts it, so it never jumps.</summary>
        public const float MaxDegrees = 60f;

        // How close a limb may be turned to the camera's axis: past it, it would point the other way on the image.
        public const float AxisMarginDegrees = 5f;

        // How far a limb's end must be on the other side of a part's center before the limb changes the side it
        // is turned to. Without it, a hand behind the head at about the head's depth flipped between front and
        // back, and the arm jumped up to 90° in a frame on the recordings (2026-10-24).
        public const float SideMarginMeters = 0.05f;

        // Halvings of the turn: 60° / 2^12 is about 0.015°.
        private const int Halvings = 12;

        /// <summary>
        /// The least turn about the hit's pivot that takes the limb out of every part it reaches, within
        /// the plane of the limb and the camera's axis (+Z), so the limb points where it did on the camera's
        /// image and only its depth changes. It goes toward the side of the part the limb's end is on, kept
        /// from <paramref name="previous"/> (1 front, -1 back, 0 none yet) until the end is clearly on the
        /// other; to the other side only when that one cannot clear; and never across the camera's axis,
        /// where the limb would point the other way on the image. When neither side clears, the most toward
        /// the first. With <paramref name="frontOnly"/>, forward alone. None when the limb is clear or points
        /// along the camera's axis.
        /// </summary>
        /// <remarks>
        /// The camera sees across and up well and depth poorly: tracking places a limb in front of the body
        /// too close to it and one behind it too close as well (tracking detailed design 8.4). So a limb
        /// tracked through the head or chest belongs further toward the side it is on. Turning by the least
        /// angle in any direction turned forearms folded in front of the face up across it, and ones in
        /// front of the chest down (the user's screen recording, 2026-10-24); choosing the side by the least
        /// angle flipped between front and back, and the arm jumped up to 69° in a frame on the recordings.
        /// </remarks>
        public static Quaternion InDepth<T>(T hit, int previous, bool frontOnly, out int side)
            where T : struct, ITurnHit
        {
            side = previous;
            if (!hit.Hits(Quaternion.identity, out Vector3 center))
            {
                return Quaternion.identity;
            }

            Vector3 limb = hit.Direction;
            Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, limb);
            if (limb.sqrMagnitude < 1e-12f || front.sqrMagnitude < 1e-6f)
            {
                return Quaternion.identity;
            }

            float ahead = (hit.Pivot + limb).z - center.z;
            side = frontOnly ? 1 : previous != 0 && ahead * previous > -SideMarginMeters ? previous : (ahead >= 0f ? 1 : -1);

            // Turning forward about this axis brings the limb toward +Z, reaching it after the angle between them.
            Vector3 forward = Vector3.Cross(limb, front).normalized;
            bool inFront = side > 0;
            Vector3 first = inFront ? forward : -forward;
            float firstLimit = Mathf.Min(MaxDegrees, Vector3.Angle(limb, inFront ? Vector3.forward : Vector3.back) - AxisMarginDegrees);
            float secondLimit = Mathf.Min(MaxDegrees, Vector3.Angle(limb, inFront ? Vector3.back : Vector3.forward) - AxisMarginDegrees);
            float angle = firstLimit > 0f ? Clearing(hit, first, firstLimit) : float.PositiveInfinity;
            if (!float.IsPositiveInfinity(angle))
            {
                return Quaternion.AngleAxis(angle, first);
            }

            angle = secondLimit > 0f && !frontOnly ? Clearing(hit, -first, secondLimit) : float.PositiveInfinity;
            if (!float.IsPositiveInfinity(angle))
            {
                // Remembered, so the limb stays on this side while the first cannot clear either.
                side = -side;
                return Quaternion.AngleAxis(angle, -first);
            }

            return Quaternion.AngleAxis(Mathf.Max(0f, firstLimit), first);
        }

        /// <summary>
        /// The least turn about the hit's pivot that clears, in the plane of the limb and
        /// <paramref name="toward"/>, never past <see cref="MaxDegrees"/> or nearer <paramref name="toward"/>
        /// than <see cref="AxisMarginDegrees"/>: the most when none clears, with <paramref name="orNone"/>
        /// null instead. Identity when the limb is clear or points along <paramref name="toward"/>.
        /// </summary>
        public static Quaternion? Toward<T>(T hit, Vector3 toward, bool orNone = false)
            where T : struct, ITurnHit
        {
            Vector3 limb = hit.Direction;
            Vector3 plane = Vector3.ProjectOnPlane(toward, limb);
            if (limb.sqrMagnitude < 1e-12f || plane.sqrMagnitude < 1e-6f || !hit.Hits(Quaternion.identity, out _))
            {
                return orNone ? (Quaternion?)null : Quaternion.identity;
            }

            Vector3 axis = Vector3.Cross(limb, plane).normalized;
            float limit = Mathf.Min(MaxDegrees, Vector3.Angle(limb, toward) - AxisMarginDegrees);
            float angle = limit > 0f ? Clearing(hit, axis, limit) : float.PositiveInfinity;
            if (float.IsPositiveInfinity(angle))
            {
                return orNone ? (Quaternion?)null : limit > 0f ? Quaternion.AngleAxis(limit, axis) : Quaternion.identity;
            }

            return Quaternion.AngleAxis(angle, axis);
        }

        /// <summary>
        /// The least turn about <paramref name="axis"/> (a unit vector) up to <paramref name="limit"/> that
        /// clears, by halving; infinity when even the limit does not.
        /// </summary>
        private static float Clearing<T>(T hit, Vector3 axis, float limit)
            where T : struct, ITurnHit
        {
            if (hit.Hits(Quaternion.AngleAxis(limit, axis), out _))
            {
                return float.PositiveInfinity;
            }

            float hitting = 0f;
            float clear = limit;
            for (int i = 0; i < Halvings; i++)
            {
                float middle = (hitting + clear) * 0.5f;
                if (hit.Hits(Quaternion.AngleAxis(middle, axis), out _))
                {
                    hitting = middle;
                }
                else
                {
                    clear = middle;
                }
            }

            return clear;
        }
    }

    /// <summary>A limb turned about a pivot, and whether it then reaches into a part of the body (<see cref="ArmTurn"/>).</summary>
    internal interface ITurnHit
    {
        Vector3 Pivot { get; }

        /// <summary>Where the limb points from the pivot.</summary>
        Vector3 Direction { get; }

        /// <summary>Whether the limb turned by <paramref name="turn"/> reaches into a part, and that part's center.</summary>
        bool Hits(Quaternion turn, out Vector3 center);
    }
}
