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
    /// <remarks>Main thread only; allocates nothing per frame.</remarks>
    public sealed class AvatarController
    {
        /// <summary>How fast a hand placed near the body (7.10) follows: after this long, about two thirds of the way.</summary>
        public const float PlacementFollowSeconds = 0.16f;

        private readonly IAvatarRig _rig;
        private readonly AvatarBodyShape _shape;
        private readonly bool _hasNeck;
        private readonly bool _hasUpperChest;
        private readonly IdleMotion _idle;
        private readonly FaceMotion _face;
        private readonly BodyMotion _body;
        private readonly HandMotion _hands = new HandMotion();
        private readonly BodyTarget _withHands = new BodyTarget();
        private readonly BodyTarget _placedTarget = new BodyTarget();
        private readonly AddedTurnMotion _placement = new AddedTurnMotion(PlacementFollowSeconds);
        private readonly HandSide _left;
        private readonly HandSide _right;
        private ArmContacts _contacts;
        private readonly ClearanceMotion _clearance;
        private readonly SteadyMotion _steady = new SteadyMotion();
        private readonly BodyTarget _shown = new BodyTarget();
        private readonly float _fingerReach;
        private readonly float _palm;
        private float _tipsMeet;
        private double _updatedAt = double.NaN;
        private readonly Quaternion[] _fingerRotations = new Quaternion[FingerPose.FingerCount * FingerPose.JointCount];

        public AvatarController(IAvatarModel model, ExpressionMapping mapping)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            _rig = model.Rig;
            _shape = model.BodyShape;
            _hasNeck = _rig.Has(AvatarBone.Neck);
            _hasUpperChest = _rig.Has(AvatarBone.UpperChest);
            _idle = new IdleMotion(model.BodyShape);
            _face = new FaceMotion(mapping);
            _body = new BodyMotion(_rig.Has(AvatarBone.UpperChest));
            _clearance = new ClearanceMotion(model.BodyShape);
            _clearance.Current.CopyFrom(_body.Current);
            _steady.Current.CopyFrom(_body.Current);
            _shown.CopyFrom(_body.Current);
            _left = new HandSide(model.BodyShape, ArmSide.Left);
            _right = new HandSide(model.BodyShape, ArmSide.Right);
            _fingerReach = HandRetargeting.FingerReach(model.BodyShape);
            _palm = HandRetargeting.Palm(model.BodyShape);
            Expressions = new ExpressionController(model.Expressions, model.FaceShapes);
        }

        public ExpressionController Expressions { get; }

        /// <summary>What the face shows this frame.</summary>
        public FaceTarget Face => _face.Current;

        /// <summary>What the upper body shows this frame, with the arms kept out of the head (avatar detailed design 7.6).</summary>
        public BodyTarget Body => _shown;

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

            // The hands, inferred apart from the body, turn on the arms the body set; a hand near the body
            // goes where the person's is for the avatar's build, and a seen wrist where the camera saw it
            // across and up (7.10), from a body tracked without depth too: placed only by the arms there,
            // the hands of a heart by the face were kept out of the head each on its own, one up to the eyes
            // and the other down to the chin (the user's report, 2026-12-27).
            // A hand turns from its forearm only as far as its arm is back from hanging (7.7).
            float leftHand = HandShown(_hands.LeftPresence, _body.LeftArmPresence);
            float rightHand = HandShown(_hands.RightPresence, _body.RightArmPresence);
            _withHands.CopyFrom(_body.Current);
            _left.Twist = HandRetargeting.Apply(ArmSide.Left, _hands.LeftPalm, leftHand, _withHands, _left.Twist);
            _right.Twist = HandRetargeting.Apply(ArmSide.Right, _hands.RightPalm, rightHand, _withHands, _right.Twist);
            float elapsed = double.IsNaN(_updatedAt) ? 0f : Mathf.Max(0f, (float)(now - _updatedAt));
            _updatedAt = now;

            // Hands touching each other are held by the face and kept out of the body as one, so their
            // fingertips can meet, as far as the arms hold them bent: straight arms raised with the hands
            // touching above the head stay as they point (7.10).
            float held = ArmPlacement.Held(_body.Current);
            float touching = frame == null ? 0f : HandPose.Touching(frame.LeftHand, frame.RightHand) * held;
            float tipsMeet = frame == null ? 0f : FingerRetargeting.TipsMeet(frame.LeftHand, frame.RightHand) * held;
            _tipsMeet = Mathf.MoveTowards(_tipsMeet, tipsMeet, HandRetargeting.TipsMeetPerSecond * elapsed);
            float together = frame == null ? 0f : Mathf.Max(touching, _tipsMeet);

            // A hand resting on the body turns before it twists its forearm, so the forearm twists for the
            // resting palm and the wrist is not wrung (7.10).
            float leftWeight = Tracked(_body.LeftArmPresence);
            float rightWeight = Tracked(_body.RightArmPresence);
            SeenWrists seen = SeenWrists.Of(frame, mirror, face.Head);
            var arms = new ArmInput(leftWeight, rightWeight, seen, _contacts.Front, depthTracked: !armsInFront);
            _contacts = ArmPlacement.Contacts(_shape, _body.Current, arms);
            Quaternion torso = _body.Current.TorsoTop;
            (Quaternion leftPalm, float leftPresence) = ArmContact.RestingPalm(_contacts, true, _hands.LeftPalm, _hands.LeftPresence, torso);
            (Quaternion rightPalm, float rightPresence) = ArmContact.RestingPalm(_contacts, false, _hands.RightPalm, _hands.RightPresence, torso);
            _placedTarget.CopyFrom(_body.Current);
            _left.PlacedTwist = HandRetargeting.Apply(ArmSide.Left, leftPalm, Mathf.Min(leftPresence, HandShown(1f, _body.LeftArmPresence)), _placedTarget, _left.PlacedTwist);
            _right.PlacedTwist = HandRetargeting.Apply(ArmSide.Right, rightPalm, Mathf.Min(rightPresence, HandShown(1f, _body.RightArmPresence)), _placedTarget, _right.PlacedTwist);
            FaceHold hold = ArmPlacement.Place(_shape, _placedTarget, arms, _placedTarget).Hold;

            ArmContact.Fingers(_contacts, true, _hands.LeftPresence, _hands.LeftFingers, _left.Fingers);
            ArmContact.Fingers(_contacts, false, _hands.RightPresence, _hands.RightFingers, _right.Fingers);
            _left.Thumb.Update(frame == null ? null : FingerRetargeting.ThumbFromIndex(HandRetargeting.PersonHand(frame, ArmSide.Left, mirror), mirror), elapsed);
            _right.Thumb.Update(frame == null ? null : FingerRetargeting.ThumbFromIndex(HandRetargeting.PersonHand(frame, ArmSide.Right, mirror), mirror), elapsed);

            // A hand by the face keeps its place there through the hands' turning, and touching hands keep
            // touching there (7.10).
            MeetFingertips(frame, touching, elapsed, _placedTarget);
            FacePlacement.Hold(_shape, _placedTarget, seen, hold, together, _placedTarget);

            // Placing moves a hand as soon as a fold or a hand on the hips is recognised; what it adds is
            // followed over time, so the hand glides there (7.11). Meeting touching hands is followed with
            // it: the fingertips it meets carry the fingers' small shakes, which moved the wrists back and
            // forth every few frames.
            _placement.Update(_withHands, _placedTarget, now, _placedTarget);
            _withHands.CopyFrom(_placedTarget);

            Quaternion neck = HeadPose.Neck(_withHands.TorsoTop, face.Head);
            _clearance.Update(_withHands, neck, face.Head, armsInFront, now, hold, together);
            _steady.Update(_clearance.Current, now);

            // Last, the hands are kept out of the face, from the pose shown alone: kept out where they were
            // placed, the hands followed over time trailed back into the face as they moved (7.10).
            if (AvatarFace.Of(_shape, _steady.Current, face.Head) is AvatarFace shownFace)
            {
                FacePlacement.InFront(_shape, _steady.Current, shownFace, new HandFingers(_left.Rest, _left.Fingers), new HandFingers(_right.Rest, _right.Fingers), together, _shown);
            }
            else
            {
                _shown.CopyFrom(_steady.Current);
            }

            BodyTarget body = _shown;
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
                _rig.SetRotation(AvatarBone.Neck, neck);
            }

            _rig.SetRotation(AvatarBone.Head, face.Head);
            MeetThumbs(frame, body);
            SetFingers(_left, body);
            SetFingers(_right, body);
            Expressions.Apply(face);
        }

        /// <summary>
        /// How far a hand at <paramref name="hand"/> presence turns from its forearm: no further than its arm,
        /// with the forearm, is shown back from hanging. A hand is often found before its arm, as an arm
        /// raised into the camera image is, and turned on a forearm still hanging it bent back along it and
        /// swept round as the arm came back.
        /// </summary>
        private static float HandShown(float hand, BodyMotion.ArmPresence arm)
        {
            return Mathf.Min(hand, BodyMotion.Eased(arm.Arm) * BodyMotion.Eased(arm.Forearm));
        }

        /// <summary>How much of an arm, with its forearm, is as tracked rather than hanging or held.</summary>
        private static float Tracked(BodyMotion.ArmPresence presence)
        {
            return presence.Arm * presence.Forearm;
        }

        // Touching hands lean so their fingertips meet in depth where the arms put the wrists, and the arms
        // then bring the fingertips together where the person's meet (7.10).
        private void MeetFingertips(TrackingFrame frame, float touching, float elapsed, BodyTarget into)
        {
            // The turns for the thumbs are held only while the hands keep turning for them.
            float leftHeld = _left.ThumbTurn;
            float rightHeld = _right.ThumbTurn;
            _left.ThumbTurn = float.NaN;
            _right.ThumbTurn = float.NaN;
            if ((touching <= 0f && _tipsMeet <= 0f)
                || !(HandRetargeting.WristAt(_shape, into, ArmSide.Left) is Vector3 leftWrist)
                || !(HandRetargeting.WristAt(_shape, into, ArmSide.Right) is Vector3 rightWrist))
            {
                return;
            }

            (into[ArmSide.Left.Hand], into[ArmSide.Right.Hand]) = HandRetargeting.FingertipsMeet(
                into[ArmSide.Left.Hand], into[ArmSide.Right.Hand], leftWrist, rightWrist, _fingerReach, touching);

            // The meeting is followed over time, so it may still be letting go after the hands part.
            if (_tipsMeet <= 0f
                || !(FingerRetargeting.Tips(_shape, _left.Rest, ArmSide.Left, leftWrist, into[ArmSide.Left.Hand], _left.Fingers) is Vector3 leftTip)
                || !(FingerRetargeting.Tips(_shape, _right.Rest, ArmSide.Right, rightWrist, into[ArmSide.Right.Hand], _right.Fingers) is Vector3 rightTip))
            {
                return;
            }

            Vector3 by = HandRetargeting.TipsTogether(leftTip, rightTip, _fingerReach * HandRetargeting.MostTipsMove, _tipsMeet);
            ArmPlacement.WristsMoved(_shape, into, by, -by, into);

            // Hands whose thumbs meet as well turn about their index fingertips, as far as looks natural, so
            // the thumbs can reach where the person's are from them (7.10).
            float thumbs = _tipsMeet * Mathf.Clamp01(FingerRetargeting.ThumbsMeet(frame.LeftHand, frame.RightHand) / Mathf.Max(HandPose.Touching(frame.LeftHand, frame.RightHand), 1e-4f));
            if (thumbs > 0f)
            {
                Vector3 leftBy = TurnForThumb(_left, thumbs, leftHeld, elapsed, into);
                Vector3 rightBy = TurnForThumb(_right, thumbs, rightHeld, elapsed, into);
                ArmPlacement.WristsMoved(_shape, into, leftBy, rightBy, into);
            }
        }

        // Turns the hand of side in into about its index fingertip for its thumb, from the last turn (held,
        // NaN for none; the new one kept in side) held within a band and changed at a limited rate; returns
        // how far that moves the wrist.
        private Vector3 TurnForThumb(HandSide side, float weight, float held, float elapsed, BodyTarget into)
        {
            ArmSide arm = side.Side;
            Quaternion hand = into[arm.Hand];
            if (!(side.Thumb.Shown is Vector2 person)
                || !(HandRetargeting.WristAt(_shape, into, arm) is Vector3 wrist)
                || !(FingerRetargeting.Tip(_shape, side.Rest, arm, wrist, hand, side.Fingers, Finger.Index) is Vector3 index)
                || !(FingerRetargeting.Tip(_shape, side.Rest, arm, wrist, hand, side.Fingers, Finger.Thumb) is Vector3 thumb))
            {
                return Vector3.zero;
            }

            float target = HandRetargeting.ThumbTurn(new Vector2(thumb.x - index.x, thumb.y - index.y), person, HandRetargeting.MaxThumbTurnDegrees);
            float turned = HandRetargeting.HeldTurn(held, target, elapsed);
            side.ThumbTurn = turned;
            float degrees = turned * weight;
            Quaternion turn = Quaternion.AngleAxis(degrees, Vector3.forward);
            into[arm.Hand] = turn * hand;
            return index + (turn * (wrist - index)) - wrist;
        }

        // Touching hands point their thumbs where the person's are from the index fingertips, and thumbs
        // that meet show them meeting (7.5), from where the arms put the hands.
        private void MeetThumbs(TrackingFrame frame, BodyTarget body)
        {
            float touching = frame == null ? 0f : HandPose.Touching(frame.LeftHand, frame.RightHand);
            if (touching <= 0f
                || !(FingerRetargeting.Thumb(_shape, body, ArmSide.Left) is (Vector3 leftBase, float length))
                || !(FingerRetargeting.Thumb(_shape, body, ArmSide.Right) is (Vector3 rightBase, _)))
            {
                return;
            }

            // The aim lets go as a thumb tucks in, so the thumbs follow the person's as far as both follow theirs.
            FingerPose leftFingers = _left.Fingers;
            FingerPose rightFingers = _right.Fingers;
            float follow = Mathf.Min(leftFingers.ThumbAim, rightFingers.ThumbAim) / 100f;
            float meet = FingerRetargeting.ThumbsMeet(frame.LeftHand, frame.RightHand);
            Vector3 left;
            Vector3 right;
            if (ThumbTarget(body, _left, leftBase, length) is Vector3 leftTarget
                && ThumbTarget(body, _right, rightBase, length) is Vector3 rightTarget
                && HandRetargeting.WristAt(_shape, body, ArmSide.Left) is Vector3 leftWrist
                && HandRetargeting.WristAt(_shape, body, ArmSide.Right) is Vector3 rightWrist)
            {
                (leftTarget, rightTarget) = FingerRetargeting.TargetsMeeting(leftTarget, rightTarget, meet / touching);
                left = FingerRetargeting.ThumbToward(_shape, _left.Rest, ArmSide.Left, leftWrist, body[ArmSide.Left.Hand], leftFingers, leftFingers.ThumbDirection, leftTarget, touching * follow);
                right = FingerRetargeting.ThumbToward(_shape, _right.Rest, ArmSide.Right, rightWrist, body[ArmSide.Right.Hand], rightFingers, rightFingers.ThumbDirection, rightTarget, touching * follow);
            }
            else
            {
                (left, right) = FingerRetargeting.Meeting(leftBase, leftFingers.ThumbDirection, rightBase, rightFingers.ThumbDirection, length, meet * follow);
            }

            leftFingers.ThumbDirection = left;
            rightFingers.ThumbDirection = right;
        }

        // Where the thumb tip of side goes: from the model's index fingertip the way the person's is from theirs.
        private Vector3? ThumbTarget(BodyTarget body, HandSide side, Vector3 thumbBase, float length)
        {
            ArmSide arm = side.Side;
            return _palm > 0f
                && side.Thumb.Shown is Vector2 apart
                && HandRetargeting.WristAt(_shape, body, arm) is Vector3 wrist
                && FingerRetargeting.Tip(_shape, side.Rest, arm, wrist, body[arm.Hand], side.Fingers, Finger.Index) is Vector3 index
                ? FingerRetargeting.ThumbTarget(thumbBase, length, index, new Vector3(apart.x, apart.y, 0f) * _palm)
                : (Vector3?)null;
        }

        // The person's thumb from their index fingertip (FingerRetargeting.ThumbFromIndex) steadied while still,
        // as the fingers are (FingerSmoothing): read anew each frame, it shook the shown thumbs in a heart held
        // still, 0.6–0.7 mm against 0.4 mm for the steadied fingers (recording "1215", 2026-12-18).
        private sealed class SteadiedThumb
        {
            private FingerSmoothing.Track _x;
            private FingerSmoothing.Track _y;

            public Vector2? Shown { get; private set; }

            public void Update(Vector2? measured, float elapsed)
            {
                if (!(measured is Vector2 value))
                {
                    Shown = null;
                    return;
                }

                if (!(Shown is Vector2 shown))
                {
                    _x = FingerSmoothing.Track.From(value.x);
                    _y = FingerSmoothing.Track.From(value.y);
                    Shown = value;
                    return;
                }

                Shown = FingerSmoothing.Step(shown, value, elapsed, ref _x, ref _y, FingerSmoothing.DegreesPerPalm);
            }
        }

        private void SetFingers(HandSide side, BodyTarget body)
        {
            FingerRetargeting.Rotations(side.Rest, body[side.Side.Hand], side.Fingers, _fingerRotations);
            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                for (int joint = 0; joint < FingerPose.JointCount; joint++)
                {
                    _rig.SetRotation(FingerRetargeting.Bone(side.Side, finger, joint), _fingerRotations[((int)finger * FingerPose.JointCount) + joint]);
                }
            }
        }

        // What is kept for one hand from frame to frame.
        private sealed class HandSide
        {
            public HandSide(AvatarBodyShape shape, ArmSide side)
            {
                Side = side;
                Rest = FingerRest.Of(shape, side);
            }

            public ArmSide Side { get; }

            /// <summary>The model's fingers at rest.</summary>
            public FingerRest Rest { get; }

            /// <summary>The fingers shown: as tracked, or as folded arms and hands on the hips hold them (7.10).</summary>
            public FingerPose Fingers { get; } = new FingerPose();

            public SteadiedThumb Thumb { get; } = new SteadiedThumb();

            /// <summary>The hand's turn for its thumb held from the last frame (TurnForThumb); NaN for none.</summary>
            public float ThumbTurn { get; set; } = float.NaN;

            /// <summary>The palm's twist read last for the hand as tracked (HandRetargeting.Apply); NaN for none.</summary>
            public float Twist { get; set; } = float.NaN;

            /// <summary>The palm's twist read last for the hand as placed; NaN for none.</summary>
            public float PlacedTwist { get; set; } = float.NaN;
        }
    }
}
