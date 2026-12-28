using System;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The face of a motion (avatar detailed design 7.12) written as tracking would see it on a person, so
    /// <see cref="AvatarController"/> shows it on every kind of face model the way it does a tracked face.
    /// A motion without a face keeps a soft smile and shows a little moment now and then (<see cref="FaceBeat"/>),
    /// and blinks. Pure, apart from filling the caller's face,
    /// which is reused every frame (CLAUDE.md 15.1, 23).
    /// </summary>
    /// <summary>The little moments the made-up face of a motion without one shows now and then.</summary>
    public enum FaceBeat
    {
        /// <summary>Only the soft smile kept between moments.</summary>
        Calm,

        /// <summary>A full smile with raised cheeks.</summary>
        Beam,

        /// <summary>One eye closed with a smile.</summary>
        Wink,

        /// <summary>Brows up a little and a small round mouth.</summary>
        Curious,

        /// <summary>Pursed lips.</summary>
        Pout,

        /// <summary>An open smile with the eyes open.</summary>
        Delight,
    }

    public static class MotionFace
    {
        /// <summary>
        /// How long a blink of a motion without a face takes, seconds, and about how often one comes. A blink
        /// closes quickly, stays shut a moment, and opens more slowly, as a person's does.
        /// </summary>
        public const float BlinkSeconds = 0.25f;
        public const float BlinkEvery = 3.6f;
        private const float BlinkClosing = 0.07f;
        private const float BlinkShut = 0.03f;

        /// <summary>
        /// About how often a motion without a face shows a moment (<see cref="FaceBeat"/>), seconds, and how long
        /// one takes to come and go.
        /// </summary>
        public const float BeatEvery = 6f;
        public const float BeatTurn = 0.25f;

        // The soft smile kept between moments: the corners raised with the mouth closed. Without raised cheeks it
        // does not become a whole-face smile (ExpressionMapping.Motion), which closes many models' eyes.
        private const float CalmSmile = 0.35f;

        // How the moments are chosen: their shares, in FaceBeat order, adding to 1.
        private static readonly float[] s_beatShares = { 0.25f, 0.2f, 0.15f, 0.15f, 0.1f, 0.15f };

        /// <summary>
        /// The eyes look toward the viewer while the head turns less than the first angle from them, degrees, and
        /// straight ahead with the head beyond the second; eyes held at the side while the body spins look strained.
        /// </summary>
        public const float GazeHoldDegrees = 35f;
        public const float GazeReleaseDegrees = 60f;

        /// <summary>
        /// The look angle a whole share of the eye range stands for, degrees: the input range most VRM models map
        /// onto the eyes' full turn (UniVRM's default), as the face's look is read in shares (avatar detailed design 7.4).
        /// </summary>
        public const float GazeRangeDegrees = 90f;

        // How far the tracked face's eye shapes go for a whole share of the look (ExpressionMapping.GazeFullScale).
        private const float GazeShapeScale = 0.5f;

        public static void Write(HumanPose pose, bool hasFace, double seconds, FacePose into)
        {
            if (hasFace)
            {
                Array.Copy(pose.Face, into.Shapes, FacePose.ShapeCount);
            }
            else
            {
                // Smiling all the time, or smiling fully now and then, looked plain (user's remark, 2026-12-21:
                // the face can be cuter, without holding to the smile preset). A whole-face smile still comes
                // only in full, with raised cheeks: many models close the eyes in it, so one held part way left
                // the lids half down (2026-12-20).
                (FaceBeat beat, float weight, bool leftEye) = BeatAt(seconds);
                WriteBeat(beat, weight, leftEye, into);
                float blink = Blink(seconds) * (1f - (ClosesEyes(beat) ? weight : 0f));
                into[FaceShape.EyeBlinkLeft] = Mathf.Max(into[FaceShape.EyeBlinkLeft], blink);
                into[FaceShape.EyeBlinkRight] = Mathf.Max(into[FaceShape.EyeBlinkRight], blink);
            }

            // A person streaming looks at the screen, so tracked eyes meet the viewer; the motion's head does not
            // know where the viewer is, and eyes fixed in the head looked away or half closed (2026-12-20).
            (float yaw, float pitch) = Gaze(pose.RootRotation * pose.Rotations[(int)AvatarBone.Head]);
            WriteGaze(yaw, pitch, into);
            into.HeadRotation = Quaternion.identity;
            into.SupportedShapes = (1UL << FacePose.ShapeCount) - 1UL;
            into.LeftEyeGaze = Vector2.zero;
            into.RightEyeGaze = Vector2.zero;
            into.Status = TrackingStatus.Tracked;
            into.Confidence = 1f;
            into.Timestamp = seconds;
        }

        /// <summary>
        /// Where the eyes look, as shares of the eye range (positive toward the avatar's right and up), for a head
        /// turned by <paramref name="head"/> from the reference in the avatar's space, which faces the viewer
        /// along +Z. Pure.
        /// </summary>
        public static (float Yaw, float Pitch) Gaze(Quaternion head)
        {
            Vector3 toViewer = Quaternion.Inverse(head) * Vector3.forward;
            float away = Vector3.Angle(Vector3.forward, toViewer);
            float hold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GazeHoldDegrees, GazeReleaseDegrees, away));
            if (hold <= 0f)
            {
                return (0f, 0f);
            }

            float yaw = Mathf.Atan2(toViewer.x, toViewer.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(toViewer.y, new Vector2(toViewer.x, toViewer.z).magnitude) * Mathf.Rad2Deg;
            return (Mathf.Clamp(yaw / GazeRangeDegrees, -1f, 1f) * hold, Mathf.Clamp(pitch / GazeRangeDegrees, -1f, 1f) * hold);
        }

        // The look as the tracked eye shapes give it: looking in is toward the nose, so the left eye looks in
        // and the right eye out toward the avatar's right.
        private static void WriteGaze(float yaw, float pitch, FacePose into)
        {
            float across = Mathf.Abs(yaw) * GazeShapeScale;
            float upDown = Mathf.Abs(pitch) * GazeShapeScale;
            into[FaceShape.EyeLookInLeft] = yaw > 0f ? across : 0f;
            into[FaceShape.EyeLookOutRight] = yaw > 0f ? across : 0f;
            into[FaceShape.EyeLookOutLeft] = yaw < 0f ? across : 0f;
            into[FaceShape.EyeLookInRight] = yaw < 0f ? across : 0f;
            into[FaceShape.EyeLookUpLeft] = pitch > 0f ? upDown : 0f;
            into[FaceShape.EyeLookUpRight] = pitch > 0f ? upDown : 0f;
            into[FaceShape.EyeLookDownLeft] = pitch < 0f ? upDown : 0f;
            into[FaceShape.EyeLookDownRight] = pitch < 0f ? upDown : 0f;
        }

        /// <summary>
        /// The moment a motion without a face shows at <paramref name="seconds"/>, how far it has come (eased in
        /// and out), and for a wink, whether it is the avatar's left eye: one moment in each span of
        /// <see cref="BeatEvery"/> seconds, chosen, placed, and lasting differently in each. Pure.
        /// </summary>
        public static (FaceBeat Beat, float Weight, bool LeftEye) BeatAt(double seconds)
        {
            double span = Math.Floor(seconds / BeatEvery);
            FaceBeat beat = Choose(Fraction(Math.Sin((span * 91.137) + 2.3) * 51734.2917));
            (float shortest, float longest) = LengthOf(beat);
            float length = Mathf.Lerp(shortest, longest, Fraction(Math.Sin((span * 39.346) + 4.1) * 24634.6345));
            float start = Fraction(Math.Sin((span * 78.233) + 1.7) * 43758.5453) * (BeatEvery - length - 0.5f);
            bool leftEye = Fraction(Math.Sin((span * 17.531) + 0.9) * 31871.1373) < 0.5f;
            float into = (float)(seconds - (span * BeatEvery)) - start;
            if (beat == FaceBeat.Calm || into <= 0f || into >= length)
            {
                return (FaceBeat.Calm, 0f, leftEye);
            }

            float edge = Mathf.Min(into, length - into);
            float turn = beat == FaceBeat.Wink ? 0.12f : BeatTurn;
            return (beat, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / turn)), leftEye);
        }

        /// <summary>The moment a number from 0 to below 1 picks, by the moments' shares. Pure.</summary>
        public static FaceBeat Choose(float random)
        {
            float sum = 0f;
            for (int i = 0; i < s_beatShares.Length; i++)
            {
                sum += s_beatShares[i];
                if (random < sum)
                {
                    return (FaceBeat)i;
                }
            }

            return FaceBeat.Calm;
        }

        /// <summary>
        /// Writes the face of <paramref name="beat"/> shown by <paramref name="weight"/> over the soft smile kept
        /// between moments, the gaze and blinks left at 0. Pure apart from filling the caller's face.
        /// </summary>
        public static void WriteBeat(FaceBeat beat, float weight, bool leftEye, FacePose into)
        {
            Array.Clear(into.Shapes, 0, FacePose.ShapeCount);
            float calm = 1f - weight;
            float smile = CalmSmile * calm;
            float jaw = 0f;
            switch (beat)
            {
                case FaceBeat.Beam:
                    // Smiling with the whole face: the cheeks raised, the eyes closing in many models' smile. The
                    // mouth opens a little, so it shows on faces moved part by part, which have no smiling eyes.
                    smile += weight;
                    jaw += 0.22f * weight;
                    into[FaceShape.CheekSquintLeft] = weight;
                    into[FaceShape.CheekSquintRight] = weight;
                    break;
                case FaceBeat.Wink:
                    smile += 0.8f * weight;
                    jaw += 0.08f * weight;
                    into[leftEye ? FaceShape.EyeBlinkLeft : FaceShape.EyeBlinkRight] = weight;
                    break;
                case FaceBeat.Curious:
                    // Brows up a little and a small round mouth, as in "oh?".
                    into[FaceShape.BrowInnerUp] = 0.2f * weight;
                    into[FaceShape.BrowOuterUpLeft] = 0.2f * weight;
                    into[FaceShape.BrowOuterUpRight] = 0.2f * weight;
                    into[FaceShape.EyeWideLeft] = 0.08f * weight;
                    into[FaceShape.EyeWideRight] = 0.08f * weight;
                    into[FaceShape.MouthFunnel] = 0.6f * weight;
                    jaw += 0.2f * weight;
                    break;
                case FaceBeat.Pout:
                    into[FaceShape.MouthPucker] = 0.9f * weight;
                    jaw += 0.1f * weight;
                    break;
                case FaceBeat.Delight:
                    // An open smile with the eyes open, as in "wow".
                    smile += 0.9f * weight;
                    jaw += 0.35f * weight;
                    into[FaceShape.BrowInnerUp] = 0.15f * weight;
                    break;
            }

            into[FaceShape.MouthSmileLeft] = smile;
            into[FaceShape.MouthSmileRight] = smile;
            into[FaceShape.JawOpen] = jaw;
        }

        /// <summary>Whether <paramref name="beat"/> closes an eye, so a blink does not come over it. Pure.</summary>
        public static bool ClosesEyes(FaceBeat beat)
        {
            return beat == FaceBeat.Beam || beat == FaceBeat.Wink;
        }

        // How long each moment lasts, at least and at most, seconds; a wink is quick.
        private static (float Shortest, float Longest) LengthOf(FaceBeat beat)
        {
            switch (beat)
            {
                case FaceBeat.Beam:
                    return (1.5f, 2.5f);
                case FaceBeat.Wink:
                    return (0.7f, 1.0f);
                case FaceBeat.Curious:
                    return (1.4f, 2.2f);
                case FaceBeat.Pout:
                    return (1.2f, 1.8f);
                case FaceBeat.Delight:
                    return (1.2f, 2.0f);
                default:
                    return (1f, 1f);
            }
        }

        /// <summary>How far the eyes are closed at <paramref name="seconds"/>: a quick blink now and then, not evenly spaced.</summary>
        public static float Blink(double seconds)
        {
            // Each span of BlinkEvery seconds has one blink at a place of its own, so blinks do not tick like a clock.
            double span = Math.Floor(seconds / BlinkEvery);
            float at = 0.2f + (0.6f * Fraction(Math.Sin(span * 12.9898) * 43758.5453));
            float into = (float)(seconds - (span * BlinkEvery)) - (at * BlinkEvery);
            if (into <= 0f || into >= BlinkSeconds)
            {
                return 0f;
            }

            if (into < BlinkClosing)
            {
                return Mathf.SmoothStep(0f, 1f, into / BlinkClosing);
            }

            float opening = into - BlinkClosing - BlinkShut;
            return opening <= 0f ? 1f : Mathf.SmoothStep(1f, 0f, opening / (BlinkSeconds - BlinkClosing - BlinkShut));
        }

        private static float Fraction(double value)
        {
            return (float)(value - Math.Floor(value));
        }
    }

    /// <summary>
    /// Puts a pose of a motion (<see cref="HumanPose"/>) on one avatar (avatar detailed design 7.12): the
    /// motion's bones over what <see cref="AvatarController"/> set, the body moved and turned as the motion's
    /// root is, its places scaled to the avatar's height, and the legs reaching for the motion's ankles where
    /// it says so. A bone the motion does not move keeps the turn the controller gave it from its parent, so
    /// fingers and an upper chest go along with the hand and chest the motion moves; while motions blend, a
    /// bone only one of them moves is handed over between the two by the blend's share.
    /// </summary>
    /// <remarks>Main thread only; allocates nothing per frame.</remarks>
    public sealed class MotionPlayer
    {
        // A straight leg cannot tell where its knee faces; the knee bends a hair toward the foot's front.
        private const float ReachShare = 0.999f;

        private readonly IAvatarRig _rig;
        private readonly float _height;
        private readonly bool _hasHips;
        private readonly Vector3 _restHips;
        private readonly LegRest? _leftLeg;
        private readonly LegRest? _rightLeg;

        // The bones the model has, parents first, and each one's nearest parent the model has (-1 for none).
        private readonly int[] _order;
        private readonly int[] _parents;

        // Per bone, for one call of Apply: what the controller set (or what following its parent gives), what
        // is set now, whether that differs from the controller's, and the legs' reach.
        private readonly Quaternion[] _held = new Quaternion[AvatarBones.Count];
        private readonly Quaternion[] _applied = new Quaternion[AvatarBones.Count];
        private readonly bool[] _moved = new bool[AvatarBones.Count];
        private readonly Quaternion[] _reached = new Quaternion[AvatarBones.Count];
        private readonly float[] _reach = new float[AvatarBones.Count];

        // Whether a bone is set this frame, and its turn before the arms were kept out of the body.
        private readonly bool[] _sets = new bool[AvatarBones.Count];
        private readonly Quaternion[] _unkept = new Quaternion[AvatarBones.Count];

        // Keeping the arms out of the head and torso, in the hips' space: the clearance knows the body at rest
        // about the hips, while a motion bends and turns the whole body.
        private readonly AvatarBodyShape _shape;
        private readonly ClearanceMotion _clearance;
        private readonly BodyTarget _upper = new BodyTarget();
        private readonly BodyTarget _kept = new BodyTarget();
        private ArmClearance.ClearanceSides _sides;

        public MotionPlayer(IAvatarModel model)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            _rig = model.Rig;
            AvatarBodyShape shape = model.BodyShape;
            _shape = shape;
            _clearance = new ClearanceMotion(shape);
            _height = AvatarBodyShape.HeightOf(shape);
            _hasHips = shape != null && shape.Has(AvatarBone.Hips);
            _restHips = _hasHips ? shape.Rest(AvatarBone.Hips) : Vector3.zero;
            _leftLeg = _hasHips ? LegRest.Of(shape, left: true) : null;
            _rightLeg = _hasHips ? LegRest.Of(shape, left: false) : null;
            _parents = Parents(_rig.Has);
            _order = ParentsFirst(_parents, _rig.Has);
        }

        /// <summary>Each bone's nearest parent that <paramref name="has"/> says the model has, -1 for none. Pure.</summary>
        public static int[] Parents(Func<AvatarBone, bool> has)
        {
            var parents = new int[AvatarBones.Count];
            for (int i = 0; i < parents.Length; i++)
            {
                parents[i] = -1;
                foreach (AvatarBone candidate in AvatarBones.ParentCandidates((AvatarBone)i))
                {
                    if (has(candidate))
                    {
                        parents[i] = (int)candidate;
                        break;
                    }
                }
            }

            return parents;
        }

        /// <summary>The bones <paramref name="has"/> says the model has, each after its parent. Pure.</summary>
        public static int[] ParentsFirst(int[] parents, Func<AvatarBone, bool> has)
        {
            var depths = new int[parents.Length];
            int count = 0;
            for (int i = 0; i < parents.Length; i++)
            {
                for (int parent = parents[i]; parent >= 0; parent = parents[parent])
                {
                    depths[i]++;
                }

                count += has((AvatarBone)i) ? 1 : 0;
            }

            var order = new int[count];
            int next = 0;
            for (int depth = 0; next < count; depth++)
            {
                for (int i = 0; i < parents.Length; i++)
                {
                    if (depths[i] == depth && has((AvatarBone)i))
                    {
                        order[next++] = i;
                    }
                }
            }

            return order;
        }

        /// <summary>
        /// How much of a bone's turn comes from the motions rather than from the controller: all of it for a bone
        /// both move or the only motion moves, the blend's <paramref name="share"/> for one only the motion blended
        /// into moves, the rest for one only the motion left moves. Pure.
        /// </summary>
        public static float MotionShare(bool moved, bool leavingMoved, bool blending, float share)
        {
            if (!blending)
            {
                return moved ? 1f : 0f;
            }

            return (moved ? share : 0f) + (leavingMoved ? 1f - share : 0f);
        }

        /// <summary>
        /// A bone's turn when its parent turns by <paramref name="parent"/> where the controller turned it by
        /// <paramref name="heldParent"/>: the controller's <paramref name="held"/> carried along. Pure.
        /// </summary>
        public static Quaternion Follow(Quaternion parent, Quaternion heldParent, Quaternion held)
        {
            return parent * Quaternion.Inverse(heldParent) * held;
        }

        /// <summary>How much <paramref name="motion"/>'s places grow on this avatar (<see cref="Scale"/>).</summary>
        public float ScaleOf(HumanMotion motion)
        {
            return Scale(motion, _height, _restHips.y);
        }

        /// <summary>Sets every bone <paramref name="motion"/> moves to <paramref name="pose"/>, over what the controller set.</summary>
        public void Apply(HumanMotion motion, HumanPose pose)
        {
            Apply(motion, pose, null, 1f, double.NaN);
        }

        /// <summary>
        /// As <see cref="Apply(HumanMotion, HumanPose)"/>, while <paramref name="motion"/> blends from
        /// <paramref name="leaving"/> (null for none) by <paramref name="share"/> (<see cref="MotionShuffle.Share"/>), at
        /// <paramref name="now"/> seconds: the turn that keeps the arms out of the body is followed over time, as for
        /// tracking (<see cref="ClearanceMotion"/>); NaN applies it at once.
        /// </summary>
        public void Apply(HumanMotion motion, HumanPose pose, HumanMotion leaving, float share, double now)
        {
            float scale = ScaleOf(motion);
            Quaternion root = pose.RootRotation;
            Vector3 rootAt = pose.RootPosition * scale;
            Array.Clear(_reach, 0, _reach.Length);
            Vector3 hips = Vector3.zero;
            if (_hasHips)
            {
                hips = Place(rootAt, root, _restHips, pose.Hips, scale);
                _rig.SetRootPosition(hips);
                Quaternion hipsTurn = root * pose.Rotations[(int)AvatarBone.Hips];
                Reach(true, hips, hipsTurn, root, rootAt, scale, pose);
                Reach(false, hips, hipsTurn, root, rootAt, scale, pose);
            }

            bool blending = leaving != null;
            foreach (int i in _order)
            {
                var bone = (AvatarBone)i;
                int parent = _parents[i];
                bool held = _rig.TryGetRotation(bone, out Quaternion heldTurn);

                // A bone the controller left alone hangs from its parent as in the reference pose.
                _held[i] = held ? heldTurn : parent >= 0 ? _held[parent] : Quaternion.identity;
                bool parentMoved = parent >= 0 && _moved[parent];
                Quaternion follow = parentMoved ? Follow(_applied[parent], _held[parent], _held[i]) : _held[i];
                float fromMotion = MotionShare(motion.Moves(bone), blending && leaving.Moves(bone), blending, share);
                Quaternion turn = fromMotion <= 0f ? follow
                    : fromMotion >= 1f ? root * pose.Rotations[i]
                    : Quaternion.Slerp(follow, root * pose.Rotations[i], fromMotion);
                if (_reach[i] > 0f)
                {
                    turn = Toward(turn, _reached[i], _reach[i]);
                }

                _moved[i] = fromMotion > 0f || parentMoved || _reach[i] > 0f;
                _applied[i] = turn;

                // A bone neither the controller nor the motion sets is left to the model, which keeps it on its
                // parent (eyes are turned by the model's own look).
                _sets[i] = _moved[i] && (held || fromMotion > 0f || _reach[i] > 0f);
            }

            KeepArmsOut(now);
            foreach (int i in _order)
            {
                if (_sets[i])
                {
                    _rig.SetRotation((AvatarBone)i, _applied[i]);
                }
            }
        }

        // Motions are made on bodies other than the avatar's, so their arms pass through a fuller chest, a big head,
        // or a wide skirt (the user's remark, 2026-12-22). The arms are turned out of them as tracked arms are
        // (ArmClearance, avatar detailed design 7.6), and what hangs from a turned bone, the fingers, goes along.
        private void KeepArmsOut(double now)
        {
            if (_shape == null || !_hasHips)
            {
                return;
            }

            Quaternion hips = _applied[(int)AvatarBone.Hips];
            Quaternion toHips = Quaternion.Inverse(hips);
            for (int i = 0; i < BodyTarget.BoneCount; i++)
            {
                _upper.Rotations[i] = toHips * TurnOf(BodyTarget.ToAvatarBone((UpperBodyBone)i));
            }

            Quaternion neck = toHips * TurnOf(AvatarBone.Neck);
            Quaternion head = toHips * TurnOf(AvatarBone.Head);
            if (double.IsNaN(now))
            {
                _sides = ArmClearance.Apply(_shape, _upper, neck, head, _sides, false, _kept);
            }
            else
            {
                _clearance.Update(_upper, neck, head, false, now);
                _kept.CopyFrom(_clearance.Current);
            }

            Array.Copy(_applied, _unkept, _applied.Length);
            foreach (UpperBodyBone limb in ArmSide.LimbBones)
            {
                int bone = (int)BodyTarget.ToAvatarBone(limb);
                if (_rig.Has((AvatarBone)bone))
                {
                    _applied[bone] = hips * _kept[limb];
                    _sets[bone] = true;
                }
            }

            // The bones below a turned limb keep their turn from it.
            foreach (int i in _order)
            {
                int parent = _parents[i];
                if (parent >= 0 && !IsLimb(i) && _applied[parent] != _unkept[parent])
                {
                    _applied[i] = Follow(_applied[parent], _unkept[parent], _unkept[i]);
                }
            }
        }

        // A bone's turn this frame, or its nearest parent's when the model lacks it.
        private Quaternion TurnOf(AvatarBone bone)
        {
            int i = (int)bone;
            while (i >= 0 && !_rig.Has((AvatarBone)i))
            {
                i = _parents[i];
            }

            return i >= 0 ? _applied[i] : Quaternion.identity;
        }

        private static bool IsLimb(int bone)
        {
            foreach (UpperBodyBone limb in ArmSide.LimbBones)
            {
                if ((int)BodyTarget.ToAvatarBone(limb) == bone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// How much the motion's places grow for this avatar: by the hips when the motion knows its own and the
        /// avatar has them, otherwise by the height. Pure.
        /// </summary>
        public static float Scale(HumanMotion motion, float avatarHeight, float avatarHips)
        {
            return motion.HipsHeight > 0f && avatarHips > 0f ? avatarHips / motion.HipsHeight : avatarHeight / motion.Height;
        }

        /// <summary>
        /// Where a joint resting at <paramref name="rest"/> goes when the motion moves it by
        /// <paramref name="offset"/> (for a body <see cref="HumanMotion.Height"/> tall) and its root stands at
        /// <paramref name="rootAt"/> turned by <paramref name="root"/>, in the avatar root's space. Pure.
        /// </summary>
        public static Vector3 Place(Vector3 rootAt, Quaternion root, Vector3 rest, Vector3 offset, float scale)
        {
            return rootAt + (root * (rest + (offset * scale)));
        }

        /// <summary>
        /// The leg's turn that puts its ankle at <paramref name="ankle"/>, or as near as the leg reaches, with
        /// the knee toward where the foot faces. Pure.
        /// </summary>
        public static LegTurn LegTo(in LegRest leg, Vector3 hip, Vector3 ankle, Quaternion foot)
        {
            Vector3 toAnkle = ankle - hip;
            float reach = leg.Reach * ReachShare;
            Vector3 reached = toAnkle.sqrMagnitude > reach * reach ? hip + (toAnkle.normalized * reach) : ankle;
            Vector3 forward = foot * Vector3.forward;
            return LegReach.Turn(leg, hip, reached, forward);
        }

        /// <summary>
        /// Where a leg reaching by <paramref name="reach"/> reaches for, and how its foot turns: the reaching
        /// motion's <paramref name="ankle"/> and <paramref name="foot"/> at a full reach; below it, while a motion
        /// that reaches for its ankles blends with one that turns the leg's bones, that share of the way from where
        /// the <paramref name="turned"/> bones, from the hip joint at <paramref name="hip"/>, put the ankle, and from
        /// the <paramref name="turnedFoot"/>. Reaching for the idle's ankles alone while a motion took the hips most
        /// of a metre away, sliding or bowing, swung the leg round its hip until it flipped over (avatar A in two of
        /// the registered motions, 72° in a frame, 2026-12-23). Pure.
        /// </summary>
        public static (Vector3 Ankle, Quaternion Foot) ReachTarget(in LegRest leg, Vector3 hip, LegTurn turned, Quaternion turnedFoot, Vector3 ankle, Quaternion foot, float reach)
        {
            if (reach >= 1f)
            {
                return (ankle, foot);
            }

            Vector3 turnedAnkle = hip + (turned.Upper * (leg.Knee - leg.Hip)) + (turned.Lower * (leg.Ankle - leg.Knee));
            return (Vector3.Lerp(turnedAnkle, ankle, reach), Quaternion.Slerp(turnedFoot, foot, reach));
        }

        // Notes a leg's reach for Apply's pass over the bones, which turns the leg toward it by the pose's reach;
        // below a full reach (only while motions blend), the leg turns between its bones' rotations and the reach,
        // which goes over to where those bones put the ankle (ReachTarget).
        private void Reach(bool left, Vector3 hips, Quaternion hipsTurn, Quaternion root, Vector3 rootAt, float scale, HumanPose pose)
        {
            LegRest? rest = left ? _leftLeg : _rightLeg;
            float weight = left ? pose.LeftReach : pose.RightReach;
            if (!rest.HasValue || weight <= 0f)
            {
                return;
            }

            LegRest leg = rest.Value;
            int upper = (int)(left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg);
            int lower = (int)(left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg);
            int footBone = (int)(left ? AvatarBone.LeftFoot : AvatarBone.RightFoot);
            Vector3 hip = LegReach.Hip(leg, _restHips, hips, hipsTurn);
            (Vector3 ankle, Quaternion foot) = ReachTarget(
                leg,
                hip,
                new LegTurn(root * pose.Rotations[upper], root * pose.Rotations[lower]),
                root * pose.Rotations[footBone],
                Place(rootAt, root, leg.Ankle, left ? pose.LeftAnkle : pose.RightAnkle, scale),
                root * (left ? pose.LeftFoot : pose.RightFoot),
                weight);
            LegTurn turn = LegTo(leg, hip, ankle, foot);
            (_reached[upper], _reach[upper]) = (turn.Upper, weight);
            (_reached[lower], _reach[lower]) = (turn.Lower, weight);
            (_reached[footBone], _reach[footBone]) = (foot, weight);
        }

        private static Quaternion Toward(Quaternion turned, Quaternion reached, float weight)
        {
            return weight >= 1f ? reached : Quaternion.Slerp(turned, reached, weight);
        }
    }
}
