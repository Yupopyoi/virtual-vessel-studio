using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// One moment of a motion (avatar detailed design 7.12), independent of the file it came from: where the
    /// motion's root stands and faces, how far the hips are from where they stand, the bones' rotations, the
    /// feet's targets, and the face. Rotations are from the reference pose (the T pose, 7.2) in the motion
    /// root's space, which faces +Z; places are in meters for a body <see cref="HumanMotion.Height"/> tall.
    /// </summary>
    public sealed class HumanPose
    {
        private static readonly AvatarBone[] s_leftLeg = { AvatarBone.LeftUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.LeftFoot };
        private static readonly AvatarBone[] s_rightLeg = { AvatarBone.RightUpperLeg, AvatarBone.RightLowerLeg, AvatarBone.RightFoot };

        // Each bone's nearest possible parent (AvatarBones.ParentCandidates), -1 for the hips, and the bones each
        // after its parent, for blending a bone's turn from its parent (Blend).
        private static readonly int[] s_parents = FirstParents();
        private static readonly int[] s_parentsFirst = ParentsFirst(s_parents);

        // Which leg a bone is in: -1 the left, 1 the right, 0 neither (Legs).
        private static readonly int[] s_legSides = LegSides();

        public HumanPose()
        {
            for (int i = 0; i < Rotations.Length; i++)
            {
                Rotations[i] = Quaternion.identity;
            }
        }

        /// <summary>Where the whole body stands, from where it started.</summary>
        public Vector3 RootPosition { get; set; }

        /// <summary>Which way the whole body faces.</summary>
        public Quaternion RootRotation { get; set; } = Quaternion.identity;

        /// <summary>How far the hips are from where they stand, in the root's space.</summary>
        public Vector3 Hips { get; set; }

        /// <summary>Per <see cref="AvatarBone"/>, in the root's space; only the motion's own bones (<see cref="HumanMotion.Bones"/>) mean anything.</summary>
        public Quaternion[] Rotations { get; } = new Quaternion[AvatarBones.Count];

        /// <summary>How far each ankle is from where it stands, in the root's space, while the leg reaches for it.</summary>
        public Vector3 LeftAnkle { get; set; }

        public Vector3 RightAnkle { get; set; }

        /// <summary>The feet's rotations in the root's space while the legs reach for the ankles.</summary>
        public Quaternion LeftFoot { get; set; } = Quaternion.identity;

        public Quaternion RightFoot { get; set; } = Quaternion.identity;

        /// <summary>
        /// How much each leg reaches for its ankle, 0 to 1: 1 reaches, 0 takes its bones' rotations, and between them,
        /// while one motion blends into another that moves its legs the other way, the leg turns between the two.
        /// </summary>
        public float LeftReach { get; set; } = 1f;

        public float RightReach { get; set; } = 1f;

        /// <summary>The face's shapes, per <see cref="FaceShape"/>, 0 to 1, as tracking reads a face.</summary>
        public float[] Face { get; } = new float[FacePose.ShapeCount];

        public void CopyFrom(HumanPose other)
        {
            RootPosition = other.RootPosition;
            RootRotation = other.RootRotation;
            Hips = other.Hips;
            Array.Copy(other.Rotations, Rotations, Rotations.Length);
            LeftAnkle = other.LeftAnkle;
            RightAnkle = other.RightAnkle;
            LeftFoot = other.LeftFoot;
            RightFoot = other.RightFoot;
            LeftReach = other.LeftReach;
            RightReach = other.RightReach;
            Array.Copy(other.Face, Face, Face.Length);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> the pose <paramref name="t"/> of the way from <paramref name="from"/>
        /// to <paramref name="to"/>: places and the face linearly, rotations along the shortest arc, and whether
        /// the legs reach from the nearer pose. <paramref name="into"/> may be either input. Pure apart from writing
        /// the caller's buffer.
        /// </summary>
        public static void Lerp(HumanPose from, HumanPose to, float t, HumanPose into)
        {
            t = Mathf.Clamp01(t);
            into.RootPosition = Vector3.Lerp(from.RootPosition, to.RootPosition, t);
            into.RootRotation = Quaternion.Slerp(from.RootRotation, to.RootRotation, t);
            into.Hips = Vector3.Lerp(from.Hips, to.Hips, t);
            for (int i = 0; i < into.Rotations.Length; i++)
            {
                into.Rotations[i] = Quaternion.Slerp(from.Rotations[i], to.Rotations[i], t);
            }

            Legs(from, to, t, true, into);
            Legs(from, to, t, false, into);
            for (int i = 0; i < into.Face.Length; i++)
            {
                into.Face[i] = Mathf.Lerp(from.Face[i], to.Face[i], t);
            }
        }

        /// <summary>
        /// As <see cref="Lerp"/>, for one motion blending into another: each bone turns from its parent's blended
        /// turn by the blend of its own turns from its parent, so a limb moves as a whole, and each turn keeps going
        /// the way round it went in <paramref name="shown"/>, the pose shown the frame before (null for none: the
        /// shorter way). Blending each bone's turn in the root's space on its own took the shorter way round for each,
        /// and a hand that two motions held about half a turn apart, the arms down in one and up in the other,
        /// flipped over in a frame; so did a hand the motion turned on past half a turn from the idle's while the
        /// blend went on, as the shorter way changed sides (registered motions on the sheep and rabbit avatars, up to
        /// 178° in a frame, 2026-12-23). A bone at the same turn in both stays at it, as one only either motion moves
        /// (<see cref="MotionShuffle.HoldOwnBones"/>), and a leg's bones come only from the motions that turn them,
        /// as in <see cref="Lerp"/>. <paramref name="into"/> must be no other argument. Pure apart from writing the
        /// caller's buffer.
        /// </summary>
        public static void Blend(HumanPose from, HumanPose to, float t, HumanPose shown, HumanPose into)
        {
            Lerp(from, to, t, into);
            t = Mathf.Clamp01(t);
            float leftLeg = Share(1f - from.LeftReach, 1f - to.LeftReach, t);
            float rightLeg = Share(1f - from.RightReach, 1f - to.RightReach, t);
            foreach (int i in s_parentsFirst)
            {
                Quaternion a = from.Rotations[i];
                Quaternion b = to.Rotations[i];
                if (a == b)
                {
                    continue;
                }

                int parent = s_parents[i];
                Quaternion frame = parent >= 0 ? into.Rotations[parent] : Quaternion.identity;
                Quaternion fromLocal = parent >= 0 ? Quaternion.Inverse(from.Rotations[parent]) * a : a;
                Quaternion toLocal = parent >= 0 ? Quaternion.Inverse(to.Rotations[parent]) * b : b;
                float share = s_legSides[i] < 0 ? leftLeg : s_legSides[i] > 0 ? rightLeg : t;
                Quaternion shorter = Quaternion.Slerp(fromLocal, toLocal, share);
                Quaternion turn = shorter;
                if (shown != null)
                {
                    Quaternion near = Quaternion.Inverse(frame) * shown.Rotations[i];
                    Quaternion longer = Longer(fromLocal, toLocal, share);
                    if (Quaternion.Angle(longer, near) < Quaternion.Angle(shorter, near))
                    {
                        turn = longer;
                    }
                }

                into.Rotations[i] = frame * turn;
            }
        }

        // The turn t of the way from a to b the longer way round (Quaternion.Slerp always takes the shorter). Pure.
        private static Quaternion Longer(Quaternion a, Quaternion b, float t)
        {
            float dot = (a.x * b.x) + (a.y * b.y) + (a.z * b.z) + (a.w * b.w);
            if (dot >= 0f)
            {
                b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
                dot = -dot;
            }

            float angle = Mathf.Acos(Mathf.Max(dot, -1f));
            float sin = Mathf.Sin(angle);
            if (sin < 1e-4f)
            {
                // The shorter way is no way at all; the longer, a whole turn, is not taken.
                return Quaternion.Slerp(a, b, t);
            }

            float fromA = Mathf.Sin((1f - t) * angle) / sin;
            float fromB = Mathf.Sin(t * angle) / sin;
            return Quaternion.Normalize(new Quaternion(
                (fromA * a.x) + (fromB * b.x),
                (fromA * a.y) + (fromB * b.y),
                (fromA * a.z) + (fromB * b.z),
                (fromA * a.w) + (fromB * b.w)));
        }

        private static int[] LegSides()
        {
            var sides = new int[AvatarBones.Count];
            foreach (AvatarBone bone in s_leftLeg)
            {
                sides[(int)bone] = -1;
            }

            foreach (AvatarBone bone in s_rightLeg)
            {
                sides[(int)bone] = 1;
            }

            return sides;
        }

        private static int[] FirstParents()
        {
            var parents = new int[AvatarBones.Count];
            for (int i = 0; i < parents.Length; i++)
            {
                AvatarBone[] candidates = AvatarBones.ParentCandidates((AvatarBone)i);
                parents[i] = candidates.Length > 0 ? (int)candidates[0] : -1;
            }

            return parents;
        }

        private static int[] ParentsFirst(int[] parents)
        {
            var depths = new int[parents.Length];
            for (int i = 0; i < parents.Length; i++)
            {
                for (int parent = parents[i]; parent >= 0; parent = parents[parent])
                {
                    depths[i]++;
                }
            }

            var order = new int[parents.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort((int[])depths.Clone(), order);
            return order;
        }

        /// <summary>
        /// The share of <paramref name="t"/> taken from the motion a value comes to, when each side counts only as much
        /// as it uses the value (<paramref name="fromUse"/>, <paramref name="toUse"/>, 0 to 1): a side that does not use
        /// it gives nothing. Plain <paramref name="t"/> when neither does. Pure.
        /// </summary>
        public static float Share(float fromUse, float toUse, float t)
        {
            float from = fromUse * (1f - t);
            float to = toUse * t;
            return from + to > 1e-6f ? to / (from + to) : t;
        }

        // A leg blends how much it reaches; its ankle and foot only from the motions that reach for them, and its
        // bones only from the ones that turn them, so a motion whose legs reach never lends its unused bones (the
        // idle's) and the other never lends its unused ankle.
        private static void Legs(HumanPose from, HumanPose to, float t, bool left, HumanPose into)
        {
            float fromReach = left ? from.LeftReach : from.RightReach;
            float toReach = left ? to.LeftReach : to.RightReach;
            float reach = Share(fromReach, toReach, t);
            float turn = Share(1f - fromReach, 1f - toReach, t);
            if (left)
            {
                into.LeftReach = Mathf.Lerp(fromReach, toReach, t);
                into.LeftAnkle = Vector3.Lerp(from.LeftAnkle, to.LeftAnkle, reach);
                into.LeftFoot = Quaternion.Slerp(from.LeftFoot, to.LeftFoot, reach);
            }
            else
            {
                into.RightReach = Mathf.Lerp(fromReach, toReach, t);
                into.RightAnkle = Vector3.Lerp(from.RightAnkle, to.RightAnkle, reach);
                into.RightFoot = Quaternion.Slerp(from.RightFoot, to.RightFoot, reach);
            }

            foreach (AvatarBone bone in left ? s_leftLeg : s_rightLeg)
            {
                into.Rotations[(int)bone] = Quaternion.Slerp(from.Rotations[(int)bone], to.Rotations[(int)bone], turn);
            }
        }
    }

    /// <summary>
    /// A motion the user added (avatar detailed design 7.12), turned from its file into poses at a fixed rate
    /// once, when it is read, so playing it only blends two poses. Independent of the file's format: a reader
    /// for each format (VMD first) makes one.
    /// </summary>
    public sealed class HumanMotion
    {
        /// <summary>How many poses a second the motion keeps.</summary>
        public const float FramesPerSecond = 30f;

        private readonly HumanPose[] _frames;

        // A motion made as it plays (the app's own idle, StandingIdle) samples this rather than keeping poses.
        private readonly Action<float, HumanPose> _live;
        private readonly float _liveSeconds;
        private readonly bool[] _moves;

        /// <param name="frames">The poses, one per 1/<see cref="FramesPerSecond"/> second; at least one.</param>
        /// <param name="bones">The bones the motion moves; the others keep what the avatar does without it.</param>
        /// <param name="height">How tall a body the motion's places are for, meters.</param>
        /// <param name="hasFace">Whether the motion moves the face.</param>
        /// <param name="hipsHeight">How high the motion's hips stand at rest, meters; 0 when the motion does not say.</param>
        public HumanMotion(HumanPose[] frames, IReadOnlyList<AvatarBone> bones, float height, bool hasFace, float hipsHeight = 0f)
        {
            if (frames == null || frames.Length == 0)
            {
                throw new ArgumentException("A motion needs at least one pose.", nameof(frames));
            }

            _frames = frames;
            Bones = bones ?? Array.Empty<AvatarBone>();
            _moves = MaskOf(Bones);
            Height = height > 0f ? height : AvatarBodyShape.TypicalHeight;
            HasFace = hasFace;
            HipsHeight = hipsHeight > 0f && float.IsFinite(hipsHeight) ? hipsHeight : 0f;
        }

        private HumanMotion(Action<float, HumanPose> live, float seconds, IReadOnlyList<AvatarBone> bones, float height)
        {
            _live = live ?? throw new ArgumentNullException(nameof(live));
            _liveSeconds = Mathf.Max(0f, seconds);
            Bones = bones ?? Array.Empty<AvatarBone>();
            _moves = MaskOf(Bones);
            Height = height > 0f ? height : AvatarBodyShape.TypicalHeight;
        }

        /// <summary>
        /// A motion made as it plays by <paramref name="sample"/>, which writes the pose at a time from the start
        /// into the pose given; it has no face of its own.
        /// </summary>
        public static HumanMotion Live(Action<float, HumanPose> sample, float seconds, IReadOnlyList<AvatarBone> bones, float height)
        {
            return new HumanMotion(sample, seconds, bones, height);
        }

        public IReadOnlyList<AvatarBone> Bones { get; }

        /// <summary>Whether <paramref name="bone"/> is one of the motion's own (<see cref="Bones"/>).</summary>
        public bool Moves(AvatarBone bone)
        {
            return _moves[(int)bone];
        }

        public float Height { get; }

        public bool HasFace { get; }

        /// <summary>
        /// How high the motion's hips stand at rest, meters; 0 when unknown. When known, places scale by the hips
        /// rather than the height, so the feet stay on the floor for an avatar of other proportions.
        /// </summary>
        public float HipsHeight { get; }

        /// <summary>How many poses the motion keeps; 0 for one made as it plays.</summary>
        public int FrameCount => _frames?.Length ?? 0;

        /// <summary>How long the motion plays, seconds.</summary>
        public float Seconds => _live != null ? _liveSeconds : (_frames.Length - 1) / FramesPerSecond;

        private static bool[] MaskOf(IReadOnlyList<AvatarBone> bones)
        {
            var mask = new bool[AvatarBones.Count];
            foreach (AvatarBone bone in bones)
            {
                mask[(int)bone] = true;
            }

            return mask;
        }

        public HumanPose Frame(int index)
        {
            return _frames[index];
        }

        /// <summary>Writes the pose at <paramref name="seconds"/> from the start into <paramref name="into"/>, held at both ends.</summary>
        public void Sample(float seconds, HumanPose into)
        {
            if (_live != null)
            {
                _live(Mathf.Clamp(seconds, 0f, _liveSeconds), into);
                return;
            }

            float at = Mathf.Clamp(seconds * FramesPerSecond, 0f, _frames.Length - 1);
            int index = Mathf.Min((int)at, _frames.Length - 1);
            int next = Mathf.Min(index + 1, _frames.Length - 1);
            HumanPose.Lerp(_frames[index], _frames[next], at - index, into);
        }
    }
}
