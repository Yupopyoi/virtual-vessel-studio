using System;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Drives one avatar from tracking every frame (avatar detailed design 4, 8.3): the upper body (torso,
    /// shoulders, arms, and the hands' turn with the forearms' twist), and the face, its expressions and
    /// gaze, and the head's turn shared between the neck and the head on top of the torso, and the fingers
    /// on the hands (avatar detailed design 7.5), and the small movements of standing still: breathing,
    /// the weight moving between the feet, and the hips following the torso (avatar detailed design 7.9).
    /// </summary>
    /// <remarks>
    /// Main thread only; allocates nothing per frame. The arms and hands over time, from where the body and
    /// the hands are tracked to what is shown, are <see cref="ArmMotion"/>; this sets what they show on the rig.
    /// </remarks>
    public sealed class AvatarController
    {
        /// <summary>How fast a hand placed near the body (7.10) follows: after this long, about two thirds of the way.</summary>
        public const float PlacementFollowSeconds = ArmMotion.PlacementFollowSeconds;

        private readonly IAvatarRig _rig;
        private readonly bool _hasNeck;
        private readonly bool _hasUpperChest;
        private readonly IdleMotion _idle;
        private readonly FaceMotion _face;
        private readonly BodyMotion _body;
        private readonly HandMotion _hands;
        private readonly ArmMotion _arms;
        private readonly Quaternion[] _fingerRotations = new Quaternion[FingerPose.FingerCount * FingerPose.JointCount];

        public AvatarController(IAvatarModel model, ExpressionMapping mapping)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            _rig = model.Rig;
            _hasNeck = _rig.Has(AvatarBone.Neck);
            _hasUpperChest = _rig.Has(AvatarBone.UpperChest);
            _idle = new IdleMotion(model.BodyShape);
            _face = new FaceMotion(mapping);
            _body = new BodyMotion(_rig.Has(AvatarBone.UpperChest));
            _hands = new HandMotion(model.BodyShape);
            _arms = new ArmMotion(model.BodyShape, _body, _hands);
            Expressions = new ExpressionController(model.Expressions, model.FaceShapes);
        }

        public ExpressionController Expressions { get; }

        /// <summary>What the face shows this frame.</summary>
        public FaceTarget Face => _face.Current;

        /// <summary>What the upper body shows this frame, with the arms kept out of the head (avatar detailed design 7.6).</summary>
        public BodyTarget Body => _arms.Shown;

        /// <summary>What the left hand's fingers show this frame (avatar detailed design 7.5).</summary>
        public FingerPose LeftFingers => _hands.LeftFingers;

        public FingerPose RightFingers => _hands.RightFingers;

        /// <summary>The user's finger strength.</summary>
        public FingerTuning FingerTuning
        {
            get => _hands.Tuning;
            set => _hands.Tuning = value;
        }

        /// <summary>How the tracked face turns into expressions; changed as the user tunes the face.</summary>
        public ExpressionMapping Mapping
        {
            get => _face.Mapping;
            set => _face.Mapping = value;
        }

        /// <summary>The user's amount of each movement of standing still.</summary>
        public IdleTuning IdleTuning
        {
            get => _idle.Tuning;
            set => _idle.Tuning = IdleTuning.Normalized(value);
        }

        /// <summary>
        /// Sets this frame's upper body, head, expressions, and gaze. The caller then applies the model
        /// (<see cref="IAvatarModel.Apply"/>).
        /// </summary>
        /// <param name="frame">The tracking source's current frame; null without tracking, which shows a neutral face.</param>
        /// <param name="now">Seconds on the clock of the tracking timestamps.</param>
        /// <param name="armsInFront">
        /// Keeps the arms in front of the body: tracking's 2D body (tracking detailed design 8.6) has no depth
        /// to tell front from back by (avatar detailed design 7.6), nor folds and hands on the hips (7.10).
        /// </param>
        public void Update(TrackingFrame frame, bool mirror, double now, bool armsInFront = false)
        {
            _face.Update(frame?.Face, mirror, now);
            _body.Update(frame?.Body, mirror, now);
            _hands.Update(frame, mirror, now);
            _hands.FollowForearms(_body.Current);
            FaceTarget face = _face.Current;
            _arms.Update(frame, mirror, now, armsInFront, face.Head);

            BodyTarget body = _arms.Shown;
            float amount = IdlePose.Clamp(_idle.Tuning.Breathing);
            float breath = IdlePose.Breath(now);
            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                // Bones the model lacks are ignored by the rig. Breathing turns the chest and shoulders in
                // their own frames; the arms are set in the root's space, so they keep pointing where tracked.
                var bone = (UpperBodyBone)i;
                _rig.SetRotation(BodyTarget.ToAvatarBone(bone), body.Rotations[i] * IdlePose.Breathing(bone, breath, amount, _hasUpperChest));
            }

            _idle.Apply(_rig, body.TorsoTop, now);

            // Rotations are in the root's space, so the head keeps the whole turn and the neck takes its
            // share of the way from the top of the torso.
            if (_hasNeck)
            {
                _rig.SetRotation(AvatarBone.Neck, _arms.Neck);
            }

            _rig.SetRotation(AvatarBone.Head, face.Head);
            SetFingers(ArmSide.Left);
            SetFingers(ArmSide.Right);
            Expressions.Apply(face);
        }

        private void SetFingers(ArmSide side)
        {
            _arms.FingerRotations(side, _fingerRotations);
            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    _rig.SetRotation(FingerRetargeting.Bone(side, finger, joint), _fingerRotations[((int)finger * FingerPose.JointCount) + joint]);
                }
            }
        }
    }
}
