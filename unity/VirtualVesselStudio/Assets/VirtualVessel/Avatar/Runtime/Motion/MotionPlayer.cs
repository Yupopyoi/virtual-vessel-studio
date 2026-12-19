using System;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The face of a motion (avatar detailed design 7.12) written as tracking would see it on a person, so
    /// <see cref="AvatarController"/> shows it on every kind of face model the way it does a tracked face.
    /// A motion without a face smiles a little and blinks. Pure, apart from filling the caller's face, which is
    /// reused every frame (CLAUDE.md 15.1, 23).
    /// </summary>
    public static class MotionFace
    {
        /// <summary>The smile of a motion without a face, of a full smile.</summary>
        public const float Smile = 0.35f;

        /// <summary>How long a blink of a motion without a face takes, seconds, and about how often one comes.</summary>
        public const float BlinkSeconds = 0.18f;
        public const float BlinkEvery = 3.6f;

        public static void Write(HumanPose pose, bool hasFace, double seconds, FacePose into)
        {
            if (hasFace)
            {
                Array.Copy(pose.Face, into.Shapes, FacePose.ShapeCount);
            }
            else
            {
                Array.Clear(into.Shapes, 0, FacePose.ShapeCount);
                float blink = Blink(seconds);
                into[FaceShape.EyeBlinkLeft] = blink;
                into[FaceShape.EyeBlinkRight] = blink;
                into[FaceShape.MouthSmileLeft] = Smile;
                into[FaceShape.MouthSmileRight] = Smile;
                into[FaceShape.CheekSquintLeft] = Smile * 0.6f;
                into[FaceShape.CheekSquintRight] = Smile * 0.6f;
            }

            into.HeadRotation = Quaternion.identity;
            into.SupportedShapes = (1UL << FacePose.ShapeCount) - 1UL;
            into.LeftEyeGaze = Vector2.zero;
            into.RightEyeGaze = Vector2.zero;
            into.Status = TrackingStatus.Tracked;
            into.Confidence = 1f;
            into.Timestamp = seconds;
        }

        /// <summary>How far the eyes are closed at <paramref name="seconds"/>: a quick blink now and then, not evenly spaced.</summary>
        public static float Blink(double seconds)
        {
            // Each span of BlinkEvery seconds has one blink at a place of its own, so blinks do not tick like a clock.
            double span = Math.Floor(seconds / BlinkEvery);
            float at = 0.2f + (0.6f * Fraction(Math.Sin(span * 12.9898) * 43758.5453));
            float into = (float)(seconds - (span * BlinkEvery)) - (at * BlinkEvery);
            if (into < 0f || into > BlinkSeconds)
            {
                return 0f;
            }

            return Mathf.Sin(into / BlinkSeconds * Mathf.PI);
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
    /// it says so.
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
        }

        /// <summary>Sets every bone <paramref name="motion"/> moves to <paramref name="pose"/>, over what the controller set.</summary>
        public void Apply(HumanMotion motion, HumanPose pose)
        {
            float scale = Scale(motion, _height, _restHips.y);
            Quaternion root = pose.RootRotation;
            Vector3 rootAt = pose.RootPosition * scale;
            for (int i = 0; i < motion.Bones.Count; i++)
            {
                AvatarBone bone = motion.Bones[i];
                if (_rig.Has(bone))
                {
                    _rig.SetRotation(bone, root * pose.Rotations[(int)bone]);
                }
            }

            if (!_hasHips)
            {
                return;
            }

            Vector3 hips = Place(rootAt, root, _restHips, pose.Hips, scale);
            _rig.SetRootPosition(hips);
            Quaternion hipsTurn = root * pose.Rotations[(int)AvatarBone.Hips];
            if (_leftLeg.HasValue && pose.LeftReaches)
            {
                Reach(_leftLeg.Value, true, hips, hipsTurn, Place(rootAt, root, _leftLeg.Value.Ankle, pose.LeftAnkle, scale), root * pose.LeftFoot);
            }

            if (_rightLeg.HasValue && pose.RightReaches)
            {
                Reach(_rightLeg.Value, false, hips, hipsTurn, Place(rootAt, root, _rightLeg.Value.Ankle, pose.RightAnkle, scale), root * pose.RightFoot);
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

        private void Reach(in LegRest leg, bool left, Vector3 hips, Quaternion hipsTurn, Vector3 ankle, Quaternion foot)
        {
            Vector3 hip = LegReach.Hip(leg, _restHips, hips, hipsTurn);
            LegTurn turn = LegTo(leg, hip, ankle, foot);
            _rig.SetRotation(left ? AvatarBone.LeftUpperLeg : AvatarBone.RightUpperLeg, turn.Upper);
            _rig.SetRotation(left ? AvatarBone.LeftLowerLeg : AvatarBone.RightLowerLeg, turn.Lower);
            _rig.SetRotation(left ? AvatarBone.LeftFoot : AvatarBone.RightFoot, foot);
        }
    }
}
