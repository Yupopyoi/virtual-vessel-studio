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

        /// <summary>Whether each leg reaches for its ankle; otherwise it takes its bones' rotations.</summary>
        public bool LeftReaches { get; set; } = true;

        public bool RightReaches { get; set; } = true;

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
            LeftReaches = other.LeftReaches;
            RightReaches = other.RightReaches;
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

            into.LeftAnkle = Vector3.Lerp(from.LeftAnkle, to.LeftAnkle, t);
            into.RightAnkle = Vector3.Lerp(from.RightAnkle, to.RightAnkle, t);
            into.LeftFoot = Quaternion.Slerp(from.LeftFoot, to.LeftFoot, t);
            into.RightFoot = Quaternion.Slerp(from.RightFoot, to.RightFoot, t);
            into.LeftReaches = t < 0.5f ? from.LeftReaches : to.LeftReaches;
            into.RightReaches = t < 0.5f ? from.RightReaches : to.RightReaches;
            for (int i = 0; i < into.Face.Length; i++)
            {
                into.Face[i] = Mathf.Lerp(from.Face[i], to.Face[i], t);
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
            Height = height > 0f ? height : AvatarBodyShape.TypicalHeight;
            HasFace = hasFace;
            HipsHeight = hipsHeight > 0f && float.IsFinite(hipsHeight) ? hipsHeight : 0f;
        }

        private HumanMotion(Action<float, HumanPose> live, float seconds, IReadOnlyList<AvatarBone> bones, float height)
        {
            _live = live ?? throw new ArgumentNullException(nameof(live));
            _liveSeconds = Mathf.Max(0f, seconds);
            Bones = bones ?? Array.Empty<AvatarBone>();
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
