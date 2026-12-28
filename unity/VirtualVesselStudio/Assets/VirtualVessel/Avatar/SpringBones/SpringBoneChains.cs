using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Collections;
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

        // Passes over each wide panel: each takes a point at least halfway out (SpringPanels.MinLever), and a push
        // off one collider can bring the panel against another.
        private const int PanelPasses = 3;

        private readonly FastSpringBoneBufferCombiner _combiner = new FastSpringBoneBufferCombiner();
        private readonly FastSpringBoneScheduler _scheduler;
        private FastSpringBoneBuffer _buffer;

        // Each moving joint with the values the format gave, which the user's tuning starts from, and the
        // part its chain belongs to.
        private readonly (Transform Joint, BlittableJointMutable Values, string Part)[] _joints;

        // Each of _joints' rest pose under its parent and the direction to its tail in its own space, for
        // drawing its swing (DrawnSway).
        private readonly (Quaternion RestLocal, Vector3 Axis)[] _rests;
        private readonly HashSet<Transform> _moving;
        private readonly Panel[] _panels;
        private readonly Transform _root;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private bool _placed;

        // The joints whose swing the user's tuning widens and rings for the frame shown.
        private readonly DrawnSway _drawn = new DrawnSway();
        private SwayTuning _tuning = new SwayTuning();
        private bool _tuningPending;

        /// <param name="springs">The chains, each ending in the tail of its last moving joint.</param>
        /// <param name="root">The model's root.</param>
        /// <param name="summary">For diagnostics: how the format's secondary motion turned into chains.</param>
        /// <param name="panels">Joints that move parts wider than their spheres (<see cref="SpringPanelSource"/>); null for none. Read at rest.</param>
        public SpringBoneChains(FastSpringBoneSpring[] springs, Transform root, string summary, IReadOnlyList<SpringPanelSource> panels = null)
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
            _root = root;
            _panels = Panels(springs, panels ?? Array.Empty<SpringPanelSource>());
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
            _drawn.Set(DrawnSway.JointsOf(_joints.Select((j, i) => (j.Joint, j.Values, j.Part, _rests[i].RestLocal, _rests[i].Axis)), _tuning));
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

            _drawn.Restore();

            if (_root != null)
            {
                bool jumped = _placed && Jumped(_lastPosition, _lastRotation, _root.position, _root.rotation);
                if (jumped)
                {
                    _combiner.InitializeJointsLocalRotation(_buffer);
                    _drawn.Reset();
                }

                _lastPosition = _root.position;
                _lastRotation = _root.rotation;
                _placed = true;
            }

            _scheduler.Schedule(Mathf.Min(deltaTime, MaxDeltaTime)).Complete();

            // The jobs collide only a sphere at each joint's tail; a wide panel's sides are kept out here, before
            // the frame is shown.
            if (_panels.Length > 0 && _combiner.Combined is FastSpringBoneCombinedBuffer moved)
            {
                KeepPanelsOut(moved.NextTails, moved.CurrentTails);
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

            // The body's movement over the whole frame throws the swing as drawn; it caps its own step.
            _drawn.Draw(deltaTime);
        }

        // The direction from a joint to its tail in the joint's own space, read in any pose.
        private static Vector3 AxisOf(Transform joint, Transform tail)
        {
            return joint != null && tail != null ? Quaternion.Inverse(joint.rotation) * (tail.position - joint.position) : Vector3.zero;
        }

        // Turns each panel's joint until the panel's points are out of its chain's colliders as far as at rest. The
        // tail keeps its speed but for what went into the collider, as cloth stops against a leg, so the push adds
        // none; the joints below move along with it, speeds and all, instead of being dragged after it.
        private void KeepPanelsOut(NativeArray<float3> next, NativeArray<float3> current)
        {
            foreach (Panel panel in _panels)
            {
                if (panel.Logic >= next.Length || panel.Bone == null || panel.Body == null)
                {
                    continue;
                }

                for (int pass = 0; pass < PanelPasses; pass++)
                {
                    Vector3 head = panel.Bone.position;
                    Vector3 tail = next[panel.Logic];
                    float radius = panel.Place();
                    Vector3 push = SpringPanels.Push(head, tail, panel.WorldPoints, radius, panel.WorldColliders, panel.Allowed);
                    if (push == Vector3.zero)
                    {
                        break;
                    }

                    Vector3 to = head + ((tail + push - head).normalized * (tail - head).magnitude);
                    float3 delta = to - tail;
                    Vector3 speed = tail - (Vector3)current[panel.Logic];
                    Vector3 way = push.normalized;
                    Vector3 kept = speed - (Mathf.Min(0f, Vector3.Dot(speed, way)) * way);
                    next[panel.Logic] = to;
                    current[panel.Logic] = to - kept;
                    for (int below = panel.Logic + 1; below < panel.End; below++)
                    {
                        next[below] += delta;
                        current[below] += delta;
                    }

                    panel.Bone.rotation = Quaternion.FromToRotation(tail - head, to - head) * panel.Bone.rotation;
                }
            }
        }

        // The panels of moving joints, with the overlap of their points with their chains' colliders at rest.
        // Reads the transforms.
        private static Panel[] Panels(FastSpringBoneSpring[] springs, IReadOnlyList<SpringPanelSource> sources)
        {
            var found = new Dictionary<Transform, (int Logic, int End, FastSpringBoneCollider[] Colliders)>();
            int logic = 0;
            foreach (FastSpringBoneSpring spring in springs)
            {
                int end = logic + Math.Max(0, spring.joints.Length - 1);
                for (int i = 0; i + 1 < spring.joints.Length; i++, logic++)
                {
                    found.TryAdd(spring.joints[i].Transform, (logic, end, spring.colliders ?? Array.Empty<FastSpringBoneCollider>()));
                }
            }

            var panels = new List<Panel>();
            foreach (SpringPanelSource source in sources)
            {
                if (source.Bone != null && source.Body != null && source.Points != null && found.TryGetValue(source.Bone, out (int Logic, int End, FastSpringBoneCollider[] Colliders) joint))
                {
                    FastSpringBoneCollider[] colliders = joint.Colliders
                        .Where(c => c.Transform != null && (c.Collider.colliderType == BlittableColliderType.Sphere || c.Collider.colliderType == BlittableColliderType.Capsule))
                        .ToArray();
                    if (colliders.Length > 0)
                    {
                        panels.Add(new Panel(joint.Logic, joint.End, source, colliders));
                    }
                }
            }

            return panels.ToArray();
        }

        /// <summary>Whether a root moved or turned so far in a frame that it was placed there (<see cref="JumpMeters"/>). Pure.</summary>
        internal static bool Jumped(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation)
        {
            return Vector3.Distance(fromPosition, toPosition) > JumpMeters || Quaternion.Angle(fromRotation, toRotation) > JumpDegrees;
        }

        // A wide panel at work: where its points and its chain's colliders are this frame, kept in arrays of its own
        // so a frame allocates nothing (CLAUDE.md 15.1: reused buffers in a per-frame path).
        private sealed class Panel
        {
            private readonly Vector3[] _points;
            private readonly float _radius;
            private readonly FastSpringBoneCollider[] _colliders;

            public Panel(int logic, int end, SpringPanelSource source, FastSpringBoneCollider[] colliders)
            {
                Logic = logic;
                End = end;
                Bone = source.Bone;
                Body = source.Body;
                _points = source.Points;
                _radius = source.Radius;
                _colliders = colliders;
                WorldPoints = new Vector3[_points.Length];
                WorldColliders = new SpringCapsule[_colliders.Length];
                float radius = Place();
                Allowed = SpringPanels.Allowed(WorldPoints, radius, WorldColliders);
            }

            public int Logic { get; }

            // Past the last joint of the panel's chain in the jobs' buffer: the joints from Logic + 1 hang below it.
            public int End { get; }

            public Transform Bone { get; }

            public Transform Body { get; }

            public Vector3[] WorldPoints { get; }

            public SpringCapsule[] WorldColliders { get; }

            public float[] Allowed { get; }

            // Puts the points and the colliders where their transforms are now and returns the points' radius in
            // world space, scaled as the jobs scale a collider: by the largest axis of its transform's scale.
            public float Place()
            {
                Matrix4x4 body = Body.localToWorldMatrix;
                for (int i = 0; i < _points.Length; i++)
                {
                    WorldPoints[i] = body.MultiplyPoint3x4(_points[i]);
                }

                for (int i = 0; i < _colliders.Length; i++)
                {
                    Transform transform = _colliders[i].Transform;
                    BlittableCollider collider = _colliders[i].Collider;
                    Matrix4x4 matrix = transform.localToWorldMatrix;
                    Vector3 a = matrix.MultiplyPoint3x4(collider.offset);
                    Vector3 b = collider.colliderType == BlittableColliderType.Capsule ? matrix.MultiplyPoint3x4(collider.tailOrNormal) : a;
                    WorldColliders[i] = new SpringCapsule(a, b, collider.radius * Largest(transform.lossyScale));
                }

                return _radius * Largest(Body.lossyScale);
            }

            private static float Largest(Vector3 scale)
            {
                return Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            }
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
