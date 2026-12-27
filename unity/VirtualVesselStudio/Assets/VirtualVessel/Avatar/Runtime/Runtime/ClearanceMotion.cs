using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Keeping the arms out of the head and torso over time (avatar detailed design 7.6), as
    /// <see cref="BodyMotion"/> is for the upper body: the side each limb is turned to is remembered, and
    /// the turn <see cref="ArmClearance"/> adds is followed over time (<see cref="AddedTurnMotion"/>), so a
    /// change of side or a limb sliding off a part glides instead of jumping. The tracked motion itself is
    /// followed without delay.
    /// </summary>
    /// <remarks>
    /// The state lives here; the turns are the pure <see cref="ArmClearance"/>. Buffers are reused, so a
    /// frame allocates nothing (CLAUDE.md 23).
    /// </remarks>
    public sealed class ClearanceMotion
    {
        /// <summary>How fast the added turn follows: after this long, it has come about two thirds of the way (<see cref="AddedTurnMotion"/>).</summary>
        public const float FollowSeconds = 0.16f;
        private readonly AvatarBodyShape _shape;
        private readonly BodyTarget _cleared = new BodyTarget();
        private readonly AddedTurnMotion _added = new AddedTurnMotion(FollowSeconds);
        private ArmClearance.ClearanceSides _sides;

        /// <param name="shape">The model's body; null leaves the arms as tracked.</param>
        public ClearanceMotion(AvatarBodyShape shape)
        {
            _shape = shape;
        }

        /// <summary>What the upper body shows this frame.</summary>
        public BodyTarget Current { get; } = new BodyTarget();

        /// <param name="frontOnly">Keeps the arms in front of the body, for a body tracked without depth (2D).</param>
        /// <param name="now">Seconds on the clock of the tracking timestamps.</param>
        /// <param name="hold">How much each hand is held on the face, which it may then lie on (<see cref="ArmClearance.Apply"/>).</param>
        /// <param name="together">How much the hands touch each other, 0 to 1, for them to be kept out as one.</param>
        public void Update(BodyTarget tracked, Quaternion neck, Quaternion head, bool frontOnly, double now, FaceHold hold = default, float together = 0f)
        {
            _sides = ArmClearance.Apply(_shape, tracked, neck, head, _sides, frontOnly, _cleared, hold, together);
            _added.Update(tracked, _cleared, now, Current);
        }
    }
}
