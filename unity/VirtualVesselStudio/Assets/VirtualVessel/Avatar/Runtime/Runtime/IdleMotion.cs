using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Moves the hips and legs the way a person standing still does (avatar detailed design 7.9): the
    /// weight moves from foot to foot and the hips follow part of the torso's turn, while the feet stay
    /// on the floor. Breathing is on the torso, which <see cref="AvatarController"/> sets.
    /// </summary>
    /// <remarks>
    /// Holds only the model's rest measures and the user's amounts; every pose comes from the pure
    /// <see cref="IdlePose"/> and <see cref="LegReach"/>. Main thread only; allocates nothing per frame.
    /// </remarks>
    public sealed class IdleMotion
    {
        private readonly bool _moves;
        private readonly Vector3 _restHips;
        private readonly float _height;
        private readonly LegRest _left;
        private readonly LegRest _right;

        /// <param name="shape">The model's measures; without the hips or a leg the hips stay still.</param>
        public IdleMotion(AvatarBodyShape shape)
        {
            LegRest? left = LegRest.Of(shape, left: true);
            LegRest? right = LegRest.Of(shape, left: false);
            _moves = shape != null && shape.Has(AvatarBone.Hips) && left.HasValue && right.HasValue;
            if (_moves)
            {
                _restHips = shape.Rest(AvatarBone.Hips);
                _height = AvatarBodyShape.HeightOf(shape);
                _left = left.Value;
                _right = right.Value;
            }
        }

        /// <summary>The user's amount of each movement.</summary>
        public IdleTuning Tuning { get; set; } = new IdleTuning();

        /// <summary>Sets the hips and legs for <paramref name="now"/>, following <paramref name="torso"/> (the top of the torso's rotation).</summary>
        /// <param name="now">Seconds on a clock that only moves forward.</param>
        public void Apply(IAvatarRig rig, Quaternion torso, double now)
        {
            if (!_moves)
            {
                return;
            }

            IdleTuning tuning = Tuning ?? new IdleTuning();
            float shift = IdlePose.Clamp(tuning.Shift);
            float weight = IdlePose.Weight(now);
            Quaternion turn = IdlePose.HipsTurn(torso, weight, shift, IdlePose.Clamp(tuning.Follow));
            Vector3 hips = _restHips + IdlePose.HipsShift(weight, shift, _height);
            Vector3 leftHip = LegReach.Hip(_left, _restHips, hips, turn);
            Vector3 rightHip = LegReach.Hip(_right, _restHips, hips, turn);
            Vector3 sink = Vector3.down * Mathf.Max(LegReach.Sink(_left, leftHip), LegReach.Sink(_right, rightHip));

            // The knees point where the hips face, kept level so a lean does not swing them sideways.
            Vector3 forward = turn * Vector3.forward;
            forward.y = 0f;
            LegTurn left = LegReach.Turn(_left, leftHip + sink, forward);
            LegTurn right = LegReach.Turn(_right, rightHip + sink, forward);

            rig.SetRootPosition(hips + sink);
            rig.SetRotation(AvatarBone.Hips, turn);
            rig.SetRotation(AvatarBone.LeftUpperLeg, left.Upper);
            rig.SetRotation(AvatarBone.LeftLowerLeg, left.Lower);
            rig.SetRotation(AvatarBone.RightUpperLeg, right.Upper);
            rig.SetRotation(AvatarBone.RightLowerLeg, right.Lower);

            // The feet stay flat, as they stand in the reference pose.
            rig.SetRotation(AvatarBone.LeftFoot, Quaternion.identity);
            rig.SetRotation(AvatarBone.RightFoot, Quaternion.identity);
        }
    }
}
