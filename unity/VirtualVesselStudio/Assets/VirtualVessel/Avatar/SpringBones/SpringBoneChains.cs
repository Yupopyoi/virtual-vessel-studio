using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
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

        private readonly FastSpringBoneBufferCombiner _combiner = new FastSpringBoneBufferCombiner();
        private readonly FastSpringBoneScheduler _scheduler;
        private FastSpringBoneBuffer _buffer;

        // Each moving joint with the values the format gave, which the user's tuning starts from, and the
        // part its chain belongs to.
        private readonly (Transform Joint, BlittableJointMutable Values, string Part)[] _joints;

        // Each of _joints' rest pose under its parent and the direction to its tail in its own space, for
        // widening its swing (SwayWidening).
        private readonly (Quaternion RestLocal, Vector3 Axis)[] _rests;
        private readonly HashSet<Transform> _moving;

        // The joints whose swing the user's tuning widens, by index into _joints, with their tuned values.
        private (int Index, float Gain, float Stiffness, float Gravity, Vector3 GravityDir)[] _widened = Array.Empty<(int, float, float, float, Vector3)>();

        // Where the springs left each joint widened for the frame shown, put back before they run again.
        private readonly List<(Transform Joint, Quaternion Local)> _springsLeft = new List<(Transform, Quaternion)>();
        private SwayTuning _tuning = new SwayTuning();
        private bool _tuningPending;

        /// <param name="springs">The chains, each ending in the tail of its last moving joint.</param>
        /// <param name="root">The model's root.</param>
        /// <param name="summary">For diagnostics: how the format's secondary motion turned into chains.</param>
        public SpringBoneChains(FastSpringBoneSpring[] springs, Transform root, string summary)
        {
            springs ??= Array.Empty<FastSpringBoneSpring>();
            _scheduler = new FastSpringBoneScheduler(_combiner);
            Summary = summary;
            SpringCount = springs.Length;
            _joints = springs
                .SelectMany(s => s.joints.Take(s.joints.Length - 1).Select(j => (j.Transform, j.Joint, SwayParts.KeyOf(PartName(s)))))
                .ToArray();
            _rests = springs
                .SelectMany(s => s.joints.Take(s.joints.Length - 1).Select((j, i) => (j.DefaultLocalRotation, AxisOf(j.Transform, s.joints[i + 1].Transform))))
                .ToArray();
            Parts = SwayParts.Of(springs.Where(s => s.joints.Length > 1).Select(PartName));
            _moving = new HashSet<Transform>(_joints.Select(j => j.Joint));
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
            _widened = Widened(_joints, _tuning);
            _tuningPending = true;
        }

        /// <summary>The joints <paramref name="tuning"/> widens the swing of (<see cref="SwayTuning.SwingOf"/>), by index, with their tuned values. Pure.</summary>
        internal static (int Index, float Gain, float Stiffness, float Gravity, Vector3 GravityDir)[] Widened(
            IReadOnlyList<(Transform Joint, BlittableJointMutable Values, string Part)> joints, SwayTuning tuning)
        {
            var result = new List<(int, float, float, float, Vector3)>();
            for (int i = 0; i < joints.Count; i++)
            {
                float gain = tuning.SwingOf(joints[i].Part);
                if (gain > 1f)
                {
                    BlittableJointMutable tuned = Tuned(joints[i].Values, tuning.For(joints[i].Part));
                    result.Add((i, gain, tuned.stiffnessForce, tuned.gravityPower, tuned.gravityDir));
                }
            }

            return result.ToArray();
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

            SwayWidening.Restore(_springsLeft);
            _scheduler.Schedule(Mathf.Min(deltaTime, MaxDeltaTime)).Complete();

            // The combined buffer exists once a frame has run; the tuning waits for it.
            if (_tuningPending && _combiner.Combined is FastSpringBoneCombinedBuffer combined)
            {
                foreach ((Transform joint, BlittableJointMutable values, string part) in _joints)
                {
                    combined.SetJointLevel(joint, Tuned(values, _tuning.For(part)));
                }

                _tuningPending = false;
            }

            // In chain order, each joint after its parent: a joint lower down rests under its widened parent.
            foreach ((int index, float gain, float stiffness, float gravity, Vector3 gravityDir) in _widened)
            {
                SwayWidening.Widen(_joints[index].Joint, _rests[index].RestLocal, _rests[index].Axis, stiffness, gravity, gravityDir, gain, _springsLeft);
            }
        }

        // The direction from a joint to its tail in the joint's own space, read in any pose.
        private static Vector3 AxisOf(Transform joint, Transform tail)
        {
            return joint != null && tail != null ? Quaternion.Inverse(joint.rotation) * (tail.position - joint.position) : Vector3.zero;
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
