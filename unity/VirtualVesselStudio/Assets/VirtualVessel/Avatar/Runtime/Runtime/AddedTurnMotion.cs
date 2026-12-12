using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// A turn added to the tracked arms (keeping them out of the body, placing the hands near it), followed
    /// over time (avatar detailed design 7.11): the tracked motion is shown at once, and only what is added
    /// on top of it moves like a critically damped spring, so a change of what is added starts and stops
    /// moving smoothly instead of setting off at full speed. Easing by a share of the way each frame, as
    /// before, set off at full speed whenever what was added changed: on the user's recording "1213" an arm
    /// moved up to 8 cm more than tracked in a frame, which looked like motion snapping in.
    /// </summary>
    /// <remarks>
    /// The state lives here; the step is the pure <see cref="Follow"/>. Nothing is allocated per frame.
    /// </remarks>
    public sealed class AddedTurnMotion
    {
        /// <summary>Closer than this, and nearly still, the turn is where it is going.</summary>
        public const float SettledDegrees = 0.01f;

        // The critically damped spring's rate: its distance left is (1 + w t) e^(-w t), a third after w t = 2.15.
        private const float ThirdLeft = 2.15f;

        private readonly float _seconds;
        private readonly FollowedTurn[] _added = new FollowedTurn[ArmSide.LimbBones.Length];
        private readonly FrameClock _clock = new FrameClock();

        /// <param name="seconds">How fast the added turn follows: after this long, it has come about two thirds of the way.</param>
        public AddedTurnMotion(float seconds)
        {
            _seconds = seconds;
            for (int i = 0; i < _added.Length; i++)
            {
                _added[i] = FollowedTurn.At(Quaternion.identity);
            }
        }

        /// <summary>
        /// Writes <paramref name="target"/> into <paramref name="into"/> with each arm bone's turn beyond
        /// <paramref name="tracked"/> followed over time; at once on the first call.
        /// </summary>
        /// <param name="now">Seconds on the clock of the tracking timestamps.</param>
        public void Update(BodyTarget tracked, BodyTarget target, double now, BodyTarget into)
        {
            float elapsed = _clock.Tick(now, out bool first);
            if (first)
            {
                elapsed = float.PositiveInfinity;
            }

            into.CopyFrom(target);
            for (int i = 0; i < ArmSide.LimbBones.Length; i++)
            {
                UpperBodyBone bone = ArmSide.LimbBones[i];
                _added[i] = Follow(_added[i], target[bone] * Quaternion.Inverse(tracked[bone]), elapsed, _seconds);
                into[bone] = _added[i].Turn * tracked[bone];
            }
        }

        /// <summary>
        /// <paramref name="from"/> after <paramref name="elapsed"/> seconds of following <paramref name="to"/>
        /// as a critically damped spring that comes about two thirds of the way in <paramref name="seconds"/>,
        /// solved exactly, so any frame time is stable. At once when <paramref name="elapsed"/> is infinite
        /// (the first frame), and exactly once within <see cref="SettledDegrees"/> and nearly still, so a
        /// still arm ends just clear rather than a hair inside. Pure.
        /// </summary>
        public static FollowedTurn Follow(FollowedTurn from, Quaternion to, float elapsed, float seconds)
        {
            if (float.IsPositiveInfinity(elapsed) || seconds <= 0f)
            {
                return FollowedTurn.At(to);
            }

            // The distance left as a rotation vector, radians: from = exp(x) * to.
            Vector3 x = RotationVector(from.Turn * Quaternion.Inverse(to));
            Vector3 v = from.Velocity;
            float w = ThirdLeft / seconds;
            float decay = Mathf.Exp(-w * elapsed);
            Vector3 c = v + (w * x);
            Vector3 left = (x + (c * elapsed)) * decay;
            Vector3 velocity = (v - (w * elapsed * c)) * decay;
            float settled = SettledDegrees * Mathf.Deg2Rad;
            if (left.magnitude < settled && velocity.magnitude * seconds < settled)
            {
                return FollowedTurn.At(to);
            }

            return new FollowedTurn(FromRotationVector(left) * to, velocity);
        }

        /// <summary>The shortest turn <paramref name="q"/> as its axis times its angle in radians. Pure.</summary>
        internal static Vector3 RotationVector(Quaternion q)
        {
            if (q.w < 0f)
            {
                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            }

            var axis = new Vector3(q.x, q.y, q.z);
            float sine = axis.magnitude;
            if (sine < 1e-7f)
            {
                return axis * 2f;
            }

            float angle = 2f * Mathf.Atan2(sine, q.w);
            return axis * (angle / sine);
        }

        /// <summary>The turn about <paramref name="vector"/> by its length in radians. Pure.</summary>
        internal static Quaternion FromRotationVector(Vector3 vector)
        {
            float angle = vector.magnitude;
            if (angle < 1e-7f)
            {
                return new Quaternion(vector.x * 0.5f, vector.y * 0.5f, vector.z * 0.5f, 1f).normalized;
            }

            return Quaternion.AngleAxis(angle * Mathf.Rad2Deg, vector / angle);
        }
    }

    /// <summary>A turn being followed, and how fast it is turning (axis times radians a second).</summary>
    public readonly struct FollowedTurn
    {
        public FollowedTurn(Quaternion turn, Vector3 velocity)
        {
            Turn = turn;
            Velocity = velocity;
        }

        public Quaternion Turn { get; }

        /// <summary>How fast the distance left changes, as a rotation vector a second.</summary>
        public Vector3 Velocity { get; }

        /// <summary>At <paramref name="turn"/>, still.</summary>
        public static FollowedTurn At(Quaternion turn)
        {
            return new FollowedTurn(turn, Vector3.zero);
        }
    }
}
