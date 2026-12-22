using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Mathematics;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// Chains of joints run as VRM SpringBones on UniVRM's job system, for the formats whose secondary motion
    /// is mapped to SpringBones (a VRChat avatar's PhysBones, VRChat avatar import detailed design 6.6; an
    /// MMD model's rigid bodies, MMD model import detailed design chapter 7). The format's loader builds the
    /// chains; this runs them and applies the user's tuning (<see cref="SwayTuning"/>). Main thread only.
    /// </summary>
    internal sealed class SpringBoneChains : IDisposable, IAvatarSway
    {
        // Longer frames are cut to this, so a hitch does not throw hair across the scene.
        private const float MaxDeltaTime = 1f / 20f;

        // A root that moves or turns this much in a frame was placed, not moved: the sway starts again from
        // there instead of swinging the parts across (a model turned to face the camera after loading threw its
        // coat over its hips).
        private const float JumpMeters = 0.5f;
        private const float JumpDegrees = 30f;

        private readonly FastSpringBoneBufferCombiner _combiner = new FastSpringBoneBufferCombiner();
        private readonly FastSpringBoneScheduler _scheduler;
        private FastSpringBoneBuffer _buffer;

        // Each moving joint with the values the format gave, which the user's tuning starts from, and the
        // part its chain belongs to.
        private readonly (Transform Joint, BlittableJointMutable Values, string Part)[] _joints;
        private readonly HashSet<Transform> _moving;
        private readonly SpringTie[] _ties;
        private readonly Transform _root;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private bool _placed;
        private SwayTuning _tuning = new SwayTuning();
        private bool _tuningPending;

        /// <param name="springs">The chains, each ending in the tail of its last moving joint.</param>
        /// <param name="root">The model's root.</param>
        /// <param name="summary">For diagnostics: how the format's secondary motion turned into chains.</param>
        /// <param name="ties">Joints of different chains whose tails are held side by side (<see cref="SpringTie"/>); null for none.</param>
        public SpringBoneChains(FastSpringBoneSpring[] springs, Transform root, string summary, IReadOnlyList<(Transform A, Transform B)> ties = null)
        {
            springs ??= Array.Empty<FastSpringBoneSpring>();
            _scheduler = new FastSpringBoneScheduler(_combiner);
            Summary = summary;
            SpringCount = springs.Length;
            _joints = springs
                .SelectMany(s => s.joints.Take(s.joints.Length - 1).Select(j => (j.Transform, j.Joint, SwayParts.KeyOf(PartName(s)))))
                .ToArray();
            Parts = SwayParts.Of(springs.Where(s => s.joints.Length > 1).Select(PartName));
            _moving = new HashSet<Transform>(_joints.Select(j => j.Joint));
            _root = root;
            _ties = Ties(springs, ties ?? Array.Empty<(Transform, Transform)>(), Scale(root));
            if (springs.Length > 0)
            {
                _buffer = new FastSpringBoneBuffer(root, springs);
                _combiner.Register(add: _buffer, remove: null);
            }
        }

        /// <summary>How many chains run.</summary>
        public int SpringCount { get; }

        /// <summary>For diagnostics: how the format's secondary motion turned into chains.</summary>
        public string Summary { get; }

        public bool HasSway => _joints.Length > 0;

        /// <summary>Whether <paramref name="bone"/> is a joint the sway moves (avatar detailed design 7.6).</summary>
        public bool Moves(Transform bone)
        {
            return bone != null && _moving.Contains(bone);
        }

        public IReadOnlyList<string> Parts { get; }

        IReadOnlyList<string> IAvatarSway.SwayParts => Parts;

        /// <summary>The tuning in use, for tests.</summary>
        public SwayTuning Tuning => _tuning;

        /// <summary>Changes every joint's values by <paramref name="tuning"/>, from the next frame.</summary>
        public void SetSway(SwayTuning tuning)
        {
            _tuning = SwayTuning.Normalized(tuning);
            _tuningPending = true;
        }

        /// <summary>A joint's values changed by the user's tuning; the angle limits and radius stay. Pure.</summary>
        public static BlittableJointMutable Tuned(BlittableJointMutable joint, SwayTuning tuning)
        {
            (float stiffness, float drag, float gravity) = SwayTuning.Apply(joint.stiffnessForce, joint.dragForce, joint.gravityPower, tuning);
            return new BlittableJointMutable(
                stiffnessForce: stiffness,
                gravityPower: gravity,
                gravityDir: joint.gravityDir,
                dragForce: drag,
                radius: joint.radius,
                angleLimitType: (float)joint.anglelimitType,
                angleLimit1: joint.anglelimit1,
                angleLimit2: joint.anglelimit2,
                angleLimitOffset: joint.anglelimitOffset);
        }

        /// <summary>Moves the chains by <paramref name="deltaTime"/> seconds.</summary>
        public void Process(float deltaTime)
        {
            if (_buffer == null || deltaTime <= 0f)
            {
                return;
            }

            if (_root != null)
            {
                bool jumped = _placed && Jumped(_lastPosition, _lastRotation, _root.position, _root.rotation);
                if (jumped)
                {
                    _combiner.InitializeJointsLocalRotation(_buffer);
                }

                _lastPosition = _root.position;
                _lastRotation = _root.rotation;
                _placed = true;
            }

            _scheduler.Schedule(Mathf.Min(deltaTime, MaxDeltaTime)).Complete();

            // The tails just moved become the next frame's start, so a tie pulls inside the simulation, a frame
            // before it shows, and the colliders still push the tied parts the next frame.
            if (_ties.Length > 0 && _combiner.Combined is FastSpringBoneCombinedBuffer moved)
            {
                SpringTies.Pull(moved.NextTails, _ties, Scale(_root));
            }

            // The combined buffer exists once a frame has run; the tuning waits for it.
            if (_tuningPending && _combiner.Combined is FastSpringBoneCombinedBuffer combined)
            {
                foreach ((Transform joint, BlittableJointMutable values, string part) in _joints)
                {
                    combined.SetJointLevel(joint, Tuned(values, _tuning.For(part)));
                }

                _tuningPending = false;
            }
        }

        /// <summary>Whether a root moved or turned so far in a frame that it was placed there (<see cref="JumpMeters"/>). Pure.</summary>
        internal static bool Jumped(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation)
        {
            return Vector3.Distance(fromPosition, toPosition) > JumpMeters || Quaternion.Angle(fromRotation, toRotation) > JumpDegrees;
        }

        /// <summary>
        /// The ties between the joints of <paramref name="springs"/>, by their indices in the jobs' buffer (each
        /// chain's joints but its end, in order), with their tails' distance now, at rest, in <paramref name="scale"/>.
        /// Pairs of joints that are not both moving are left out. Reads the transforms' positions.
        /// </summary>
        internal static SpringTie[] Ties(FastSpringBoneSpring[] springs, IReadOnlyList<(Transform A, Transform B)> pairs, float scale)
        {
            var index = new Dictionary<Transform, int>();
            var tail = new Dictionary<Transform, Transform>();
            int logic = 0;
            foreach (FastSpringBoneSpring spring in springs)
            {
                for (int i = 0; i + 1 < spring.joints.Length; i++, logic++)
                {
                    index.TryAdd(spring.joints[i].Transform, logic);
                    tail.TryAdd(spring.joints[i].Transform, spring.joints[i + 1].Transform);
                }
            }

            var ties = new List<SpringTie>();
            foreach ((Transform a, Transform b) in pairs)
            {
                if (a != null && b != null && index.TryGetValue(a, out int ia) && index.TryGetValue(b, out int ib) && ia != ib)
                {
                    ties.Add(new SpringTie(ia, ib, Vector3.Distance(tail[a].position, tail[b].position) / scale));
                }
            }

            return ties.ToArray();
        }

        private static float Scale(Transform root)
        {
            float scale = root != null ? math.cmax(math.abs((float3)root.lossyScale)) : 1f;
            return scale > 0f ? scale : 1f;
        }

        // A chain is named after its first bone.
        private static string PartName(FastSpringBoneSpring spring)
        {
            Transform first = spring.joints.Length > 0 ? spring.joints[0].Transform : null;
            return first != null ? first.name : string.Empty;
        }

        public void Dispose()
        {
            if (_buffer != null)
            {
                _combiner.Register(add: null, remove: _buffer);
                _buffer.Dispose();
                _buffer = null;
            }

            // Disposing the scheduler disposes the combiner too; both may be disposed twice.
            _scheduler.Dispose();
        }
    }
}
