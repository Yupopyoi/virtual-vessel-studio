using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The arms and hands over time (avatar detailed design 7.5, 7.6, 7.10, 7.11): the hands turned on the
    /// arms the body set, placed where the person's are for the avatar's build, touching hands met at the
    /// fingertips and thumbs, the arms kept out of the body, and the hands kept out of the face, from the
    /// upper body <see cref="BodyMotion"/> follows and the hands <see cref="HandMotion"/> follows.
    /// </summary>
    /// <remarks>
    /// The state lives here; the placing and clearing are the pure <see cref="ArmPlacement"/>,
    /// <see cref="FacePlacement"/>, <see cref="HandRetargeting"/>, <see cref="FingerRetargeting"/>, and
    /// <see cref="ArmClearance"/>. Buffers are reused, so a frame allocates nothing (CLAUDE.md 23).
    /// </remarks>
    internal sealed class ArmMotion
    {
        /// <summary>How fast a hand placed near the body (7.10) follows: after this long, about two thirds of the way.</summary>
        public const float PlacementFollowSeconds = 0.16f;

        /// <summary>
        /// How fast what fingers and thumbs add to the tracked ones to meet the other hand's follows: after this long,
        /// about two thirds of the way. The person's own motion is shown at once, and the addition changes slowly
        /// under it: added as read, the thumbs of a heart jumped by up to a palm whenever the hands came together
        /// or tracking lost one for a moment, which looked like the fingers being moved into place (the user's
        /// report, 2027-01-01).
        /// </summary>
        public const float MeetFollowSeconds = 0.3f;

        private readonly AvatarBodyShape _shape;
        private readonly BodyMotion _body;
        private readonly HandMotion _hands;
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

        /// <param name="body">The upper body as tracked, updated before each <see cref="Update"/>.</param>
        /// <param name="hands">The hands as tracked, updated before each <see cref="Update"/>.</param>
        public ArmMotion(AvatarBodyShape shape, BodyMotion body, HandMotion hands)
        {
            _shape = shape;
            _body = body;
            _hands = hands;
            _clearance = new ClearanceMotion(shape);
            _clearance.Current.CopyFrom(body.Current);
            _steady.Current.CopyFrom(body.Current);
            _shown.CopyFrom(body.Current);
            _left = new HandSide(shape, ArmSide.Left);
            _right = new HandSide(shape, ArmSide.Right);
            _fingerReach = HandRetargeting.FingerReach(shape);
            _palm = HandRetargeting.Palm(shape);
        }

        /// <summary>What the upper body shows this frame, with the arms kept out of the head (7.6).</summary>
        public BodyTarget Shown => _shown;

        /// <summary>The neck's rotation in the root's space this frame, from the top of the torso and the head.</summary>
        public Quaternion Neck { get; private set; } = Quaternion.identity;

        /// <param name="frame">The tracking source's current frame; null without tracking.</param>
        /// <param name="now">Seconds on the clock of the tracking timestamps.</param>
        /// <param name="armsInFront">Keeps the arms in front of the body, for a body tracked without depth (2D).</param>
        /// <param name="head">The head's rotation in the root's space this frame.</param>
        public void Update(TrackingFrame frame, bool mirror, double now, bool armsInFront, Quaternion head)
        {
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
            float held = PersonArm.Held(_body.Current);
            float touching = frame == null ? 0f : HandPose.Touching(frame.LeftHand, frame.RightHand) * held;
            float tipsMeet = frame == null ? 0f : FingerRetargeting.TipsMeet(frame.LeftHand, frame.RightHand) * held;
            _tipsMeet = Mathf.MoveTowards(_tipsMeet, tipsMeet, HandRetargeting.TipsMeetPerSecond * elapsed);
            float together = frame == null ? 0f : Mathf.Max(touching, _tipsMeet);

            // A hand resting on the body turns before it twists its forearm, so the forearm twists for the
            // resting palm and the wrist is not wrung (7.10).
            float leftWeight = Tracked(_body.LeftArmPresence);
            float rightWeight = Tracked(_body.RightArmPresence);
            SeenWrists seen = SeenWrists.Of(frame, mirror, head);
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
            _left.Thumb.Update(frame == null ? null : FingerRetargeting.ThumbFromIndex(HandRetargeting.PersonHand(frame, ArmSide.Left, mirror), mirror, touching), elapsed);
            _right.Thumb.Update(frame == null ? null : FingerRetargeting.ThumbFromIndex(HandRetargeting.PersonHand(frame, ArmSide.Right, mirror), mirror, touching), elapsed);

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

            Neck = HeadPose.Neck(_withHands.TorsoTop, head);
            _clearance.Update(_withHands, Neck, head, armsInFront, now, hold, together);
            _steady.Update(_clearance.Current, now);

            // Last, the hands are kept out of the face, from the pose shown alone: kept out where they were
            // placed, the hands followed over time trailed back into the face as they moved (7.10).
            if (AvatarFace.Of(_shape, _steady.Current, head) is AvatarFace shownFace)
            {
                FacePlacement.InFront(_shape, _steady.Current, shownFace, new HandFingers(_left.Rest, _left.Fingers), new HandFingers(_right.Rest, _right.Fingers), together, _shown);
            }
            else
            {
                _shown.CopyFrom(_steady.Current);
            }

            MeetFingers(_shown, elapsed);
            MeetThumbs(frame, _shown, elapsed);
        }

        /// <summary>
        /// Writes the finger bones' rotations of <paramref name="side"/>'s hand as shown into
        /// <paramref name="into"/> (<see cref="FingerRetargeting.Rotations"/>).
        /// </summary>
        public void FingerRotations(ArmSide side, Quaternion[] into)
        {
            HandSide hand = side.IsLeft ? _left : _right;
            FingerRetargeting.Rotations(hand.Rest, _shown[side.Hand], hand.Fingers, into);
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
            ArmReach.WristsMoved(_shape, into, by, -by, into);

            // Hands whose thumbs meet as well turn about their index fingertips, as far as looks natural, so
            // the thumbs can reach where the person's are from them (7.10).
            float thumbs = _tipsMeet * Mathf.Clamp01(FingerRetargeting.ThumbsMeet(frame.LeftHand, frame.RightHand) / Mathf.Max(HandPose.Touching(frame.LeftHand, frame.RightHand), 1e-4f));
            if (thumbs > 0f)
            {
                Vector3 leftBy = TurnForThumb(_left, thumbs, leftHeld, elapsed, into);
                Vector3 rightBy = TurnForThumb(_right, thumbs, rightHeld, elapsed, into);
                ArmReach.WristsMoved(_shape, into, leftBy, rightBy, into);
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

        // The hands are brought together by the middle of their index and middle fingertips (MeetFingertips), and a
        // model's fingers are not as long as the person's for each other: in the user's hearts the middle fingers
        // met while the index fingers, nearest the viewer, stayed 0.1–0.2 palms apart. Each pair is met by
        // bending the fingers a little.
        private void MeetFingers(BodyTarget body, float elapsed)
        {
            if (_palm <= 0f
                || (_tipsMeet <= 0f && !_left.BendsAdded && !_right.BendsAdded)
                || !(HandRetargeting.WristAt(_shape, body, ArmSide.Left) is Vector3 leftWrist)
                || !(HandRetargeting.WristAt(_shape, body, ArmSide.Right) is Vector3 rightWrist))
            {
                return;
            }

            Vector3 across = new Vector3(rightWrist.x - leftWrist.x, rightWrist.y - leftWrist.y, 0f).normalized;
            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                if (FingerRetargeting.Tip(_shape, _left.Rest, ArmSide.Left, leftWrist, body[ArmSide.Left.Hand], _left.Fingers, finger) is Vector3 leftTip
                    && FingerRetargeting.Tip(_shape, _right.Rest, ArmSide.Right, rightWrist, body[ArmSide.Right.Hand], _right.Fingers, finger) is Vector3 rightTip)
                {
                    float half = Vector3.Dot(rightTip - leftTip, across) * 0.5f;
                    BendToMeet(_left, finger, body, leftWrist, leftTip, across, half, elapsed);
                    BendToMeet(_right, finger, body, rightWrist, rightTip, across, -half, elapsed);
                }
            }
        }

        private void BendToMeet(HandSide side, Finger finger, BodyTarget body, Vector3 wrist, Vector3 tip, Vector3 across, float by, float elapsed)
        {
            const float probe = 5f;
            float bend = side.Fingers.Bend(finger, 1);
            side.Fingers.SetBend(finger, 1, bend + probe);
            float perDegree = FingerRetargeting.Tip(_shape, side.Rest, side.Side, wrist, body[side.Side.Hand], side.Fingers, finger) is Vector3 moved
                ? Vector3.Dot(moved - tip, across) / probe
                : 0f;
            float added = FingerRetargeting.FollowedBend(side.AddedBends[(int)finger], FingerRetargeting.MeetBend(by, perDegree, _palm) * _tipsMeet, elapsed, MeetFollowSeconds);
            side.AddedBends[(int)finger] = added;
            side.Fingers.SetBend(finger, 1, Mathf.Clamp(bend + added, 0f, FingerRetargeting.MaxMiddleBend));
        }

        // Touching hands point their thumbs where the person's are from the index fingertips, and thumbs
        // that meet show them meeting (7.5), from where the arms put the hands.
        private void MeetThumbs(TrackingFrame frame, BodyTarget body, float elapsed)
        {
            (Vector3 left, Vector3 right) = ThumbsMeeting(frame, body);
            FollowThumb(_left, left, body[ArmSide.Left.Hand], elapsed);
            FollowThumb(_right, right, body[ArmSide.Right.Hand], elapsed);
        }

        // Shows the thumb of side as tracked with only what its way to direction adds followed over time, in the
        // hand's own space.
        private static void FollowThumb(HandSide side, Vector3 direction, Quaternion hand, float elapsed)
        {
            FingerPose fingers = side.Fingers;
            Quaternion added = Quaternion.Inverse(hand) * Quaternion.FromToRotation(fingers.ThumbDirection, direction) * hand;
            side.AddedThumb = AddedTurnMotion.Follow(side.AddedThumb, added, elapsed, MeetFollowSeconds);
            fingers.ThumbDirection = hand * (side.AddedThumb.Turn * (Quaternion.Inverse(hand) * fingers.ThumbDirection));
        }

        // Where the thumbs point: as tracked while the hands do not touch.
        private (Vector3 Left, Vector3 Right) ThumbsMeeting(TrackingFrame frame, BodyTarget body)
        {
            float touching = frame == null ? 0f : HandPose.Touching(frame.LeftHand, frame.RightHand);
            if (touching <= 0f
                || !(FingerRetargeting.Thumb(_shape, body, ArmSide.Left) is (Vector3 leftBase, float length))
                || !(FingerRetargeting.Thumb(_shape, body, ArmSide.Right) is (Vector3 rightBase, _)))
            {
                return (_left.Fingers.ThumbDirection, _right.Fingers.ThumbDirection);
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
                Vector3 leftOwn = leftTarget;
                Vector3 rightOwn = rightTarget;
                (leftTarget, rightTarget) = FingerRetargeting.TargetsMeeting(leftTarget, rightTarget, meet / touching);
                if (FingerRetargeting.Tip(_shape, _left.Rest, ArmSide.Left, leftWrist, body[ArmSide.Left.Hand], leftFingers, Finger.Thumb) is Vector3 leftTip
                    && FingerRetargeting.Tip(_shape, _right.Rest, ArmSide.Right, rightWrist, body[ArmSide.Right.Hand], rightFingers, Finger.Thumb) is Vector3 rightTip
                    && FingerRetargeting.Tip(_shape, _left.Rest, ArmSide.Left, leftWrist, body[ArmSide.Left.Hand], leftFingers, Finger.Index) is Vector3 leftIndex
                    && FingerRetargeting.Tip(_shape, _right.Rest, ArmSide.Right, rightWrist, body[ArmSide.Right.Hand], rightFingers, Finger.Index) is Vector3 rightIndex)
                {
                    // From the bent thumbs' own reach: turning a thumb at its base leaves the tip as far from it. Only
                    // as far as the other fingertips meet too, as in a heart: other touching hands keep their thumbs.
                    Vector3 reached = FingerRetargeting.ThumbsReach(leftBase, Vector3.Distance(leftBase, leftTip), rightBase, Vector3.Distance(rightBase, rightTip), (leftIndex + PersonsThumb(_left) + rightIndex + PersonsThumb(_right)) * 0.5f, (leftIndex + rightIndex) * 0.5f);
                    float share = _tipsMeet * Mathf.Clamp01(meet / touching);
                    leftTarget = Vector3.Lerp(leftTarget, reached, share);
                    rightTarget = Vector3.Lerp(rightTarget, reached, share);
                }

                leftTarget = FingerRetargeting.Near(leftOwn, leftTarget, FingerRetargeting.MostThumbMove * _palm);
                rightTarget = FingerRetargeting.Near(rightOwn, rightTarget, FingerRetargeting.MostThumbMove * _palm);
                left = FingerRetargeting.ThumbToward(_shape, _left.Rest, ArmSide.Left, leftWrist, body[ArmSide.Left.Hand], leftFingers, leftFingers.ThumbDirection, leftTarget, touching * follow);
                right = FingerRetargeting.ThumbToward(_shape, _right.Rest, ArmSide.Right, rightWrist, body[ArmSide.Right.Hand], rightFingers, rightFingers.ThumbDirection, rightTarget, touching * follow);
            }
            else
            {
                (left, right) = FingerRetargeting.Meeting(leftBase, leftFingers.ThumbDirection, rightBase, rightFingers.ThumbDirection, length, meet * follow);
            }

            return (left, right);
        }

        // The person's thumb tip from their index fingertip, at the model's size.
        private Vector3 PersonsThumb(HandSide side)
        {
            return side.Thumb.Shown is Vector2 apart ? new Vector3(apart.x, apart.y, 0f) * _palm : Vector3.zero;
        }

        // Where the thumb tip of side goes: from the model's index fingertip the way the person's is from theirs.
        private Vector3? ThumbTarget(BodyTarget body, HandSide side, Vector3 thumbBase, float length)
        {
            ArmSide arm = side.Side;
            return _palm > 0f
                && side.Thumb.Shown != null
                && HandRetargeting.WristAt(_shape, body, arm) is Vector3 wrist
                && FingerRetargeting.Tip(_shape, side.Rest, arm, wrist, body[arm.Hand], side.Fingers, Finger.Index) is Vector3 index
                ? FingerRetargeting.ThumbTarget(thumbBase, length, index, PersonsThumb(side))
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

            /// <summary>How much more each finger bends for its tip to meet the other hand's (BendToMeet), in degrees.</summary>
            public float[] AddedBends { get; } = new float[(int)Finger.Little + 1];

            /// <summary>Whether any finger still bends more to meet the other hand's.</summary>
            public bool BendsAdded
            {
                get
                {
                    foreach (float bend in AddedBends)
                    {
                        if (bend != 0f)
                        {
                            return true;
                        }
                    }

                    return false;
                }
            }

            /// <summary>The thumb's turn beyond the tracked one while the hands touch, in the hand's own space (FollowThumb).</summary>
            public FollowedTurn AddedThumb { get; set; } = FollowedTurn.At(Quaternion.identity);

            /// <summary>The palm's twist read last for the hand as tracked (HandRetargeting.Apply); NaN for none.</summary>
            public float Twist { get; set; } = float.NaN;

            /// <summary>The palm's twist read last for the hand as placed; NaN for none.</summary>
            public float PlacedTwist { get; set; } = float.NaN;
        }
    }
}
