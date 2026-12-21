using System;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The face of a motion (avatar detailed design 7.12) written as tracking would see it on a person, so
    /// <see cref="AvatarController"/> shows it on every kind of face model the way it does a tracked face.
    /// A motion without a face smiles now and then and blinks. Pure, apart from filling the caller's face,
    /// which is reused every frame (CLAUDE.md 15.1, 23).
    /// </summary>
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
        /// About how often a motion without a face smiles, seconds, how long a smile lasts at least and at most,
        /// and how long it takes to come and go.
        /// </summary>
        public const float SmileEvery = 8f;
        public const float SmileShortest = 1.5f;
        public const float SmileLongest = 2.5f;
        public const float SmileTurn = 0.25f;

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
                // A full smile with raised cheeks, or none: many models close the eyes in their smile, so a
                // smile held part way left the lids half down, and a blink over it closed them unevenly
                // (user's remark, 2026-12-20). The smiles are short, as the eyes close in them.
                Array.Clear(into.Shapes, 0, FacePose.ShapeCount);
                float smile = SmileAt(seconds);
                float blink = Blink(seconds) * (1f - smile);
                into[FaceShape.EyeBlinkLeft] = blink;
                into[FaceShape.EyeBlinkRight] = blink;
                into[FaceShape.MouthSmileLeft] = smile;
                into[FaceShape.MouthSmileRight] = smile;
                into[FaceShape.CheekSquintLeft] = smile;
                into[FaceShape.CheekSquintRight] = smile;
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
        /// How much a motion without a face smiles at <paramref name="seconds"/>: once in each span of
        /// <see cref="SmileEvery"/> seconds, starting and lasting differently in each, eased in and out. Pure.
        /// </summary>
        public static float SmileAt(double seconds)
        {
            double span = Math.Floor(seconds / SmileEvery);
            float start = 0.3f * Fraction(Math.Sin((span * 78.233) + 1.7) * 43758.5453) * SmileEvery;
            float length = Mathf.Lerp(SmileShortest, SmileLongest, Fraction(Math.Sin((span * 39.346) + 4.1) * 24634.6345));
            float into = (float)(seconds - (span * SmileEvery)) - start;
            if (into <= 0f || into >= length)
            {
                return 0f;
            }

            float edge = Mathf.Min(into, length - into);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / SmileTurn));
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

        public MotionPlayer(IAvatarModel model)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            _rig = model.Rig;
            AvatarBodyShape shape = model.BodyShape;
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
            Apply(motion, pose, null, 1f);
        }

        /// <summary>
        /// As <see cref="Apply(HumanMotion, HumanPose)"/>, while <paramref name="motion"/> blends from
        /// <paramref name="leaving"/> (null for none) by <paramref name="share"/> (<see cref="MotionShuffle.Share"/>).
        /// </summary>
        public void Apply(HumanMotion motion, HumanPose pose, HumanMotion leaving, float share)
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
                if (_leftLeg.HasValue && pose.LeftReach > 0f)
                {
                    Reach(_leftLeg.Value, true, hips, hipsTurn, Place(rootAt, root, _leftLeg.Value.Ankle, pose.LeftAnkle, scale), root * pose.LeftFoot, pose.LeftReach);
                }

                if (_rightLeg.HasValue && pose.RightReach > 0f)
                {
                    Reach(_rightLeg.Value, false, hips, hipsTurn, Place(rootAt, root, _rightLeg.Value.Ankle, pose.RightAnkle, scale), root * pose.RightFoot, pose.RightReach);
                }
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
                if (_moved[i] && (held || fromMotion > 0f || _reach[i] > 0f))
                {
                    _rig.SetRotation(bone, turn);
                }
            }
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

        // Notes the leg's reach for Apply's pass over the bones, which turns the leg toward it by the weight; below
        // full reach (only while motions blend), the leg turns between its bones' rotations and the reach.
        private void Reach(in LegRest leg, bool left, Vector3 hips, Quaternion hipsTurn, Vector3 ankle, Quaternion foot, float weight)
        {
            Vector3 hip = LegReach.Hip(leg, _restHips, hips, hipsTurn);
            LegTurn turn = LegTo(leg, hip, ankle, foot);
            int upper = (int)(left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg);
            int lower = (int)(left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg);
            int footBone = (int)(left ? AvatarBone.LeftFoot : AvatarBone.RightFoot);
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
