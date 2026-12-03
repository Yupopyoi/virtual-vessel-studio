using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// A VRChat avatar's PhysBones, run as VRM SpringBones on UniVRM's job system (VRChat avatar import
    /// detailed design 6.6, system design 7.3): each PhysBone becomes chains of joints with values mapped by
    /// <see cref="ToJoint"/>, and its colliders become SpringBone colliders. Runs after the pose and the
    /// face, as VRM's secondary motion does (avatar detailed design 8.3). Main thread only.
    /// </summary>
    internal sealed class VrchatSpringBones : IDisposable, IAvatarSway
    {
        // Longer frames are cut to this, so a hitch does not throw hair across the scene.
        private const float MaxDeltaTime = 1f / 20f;

        private readonly FastSpringBoneBufferCombiner _combiner = new FastSpringBoneBufferCombiner();
        private readonly FastSpringBoneScheduler _scheduler;
        private FastSpringBoneBuffer _buffer;

        // Each moving joint with the values its PhysBone gave, which the user's tuning starts from.
        private readonly (Transform Joint, BlittableJointMutable Values)[] _joints;
        private SwayTuning _tuning = new SwayTuning();
        private bool _tuningPending;

        private VrchatSpringBones(FastSpringBoneSpring[] springs, Transform root, string summary)
        {
            _scheduler = new FastSpringBoneScheduler(_combiner);
            Summary = summary;
            SpringCount = springs.Length;
            _joints = springs
                .SelectMany(s => s.joints.Take(s.joints.Length - 1))
                .Select(j => (j.Transform, j.Joint))
                .ToArray();
            if (springs.Length > 0)
            {
                _buffer = new FastSpringBoneBuffer(root, springs);
                _combiner.Register(add: _buffer, remove: null);
            }
        }

        /// <summary>How many chains run.</summary>
        public int SpringCount { get; }

        /// <summary>For diagnostics: how the PhysBones turned into chains.</summary>
        internal string Summary { get; }

        public bool HasSway => _joints.Length > 0;

        /// <summary>The tuning in use, for tests.</summary>
        internal SwayTuning Tuning => _tuning;

        /// <summary>Changes every joint's values by <paramref name="tuning"/>, from the next frame.</summary>
        public void SetSway(SwayTuning tuning)
        {
            _tuning = SwayTuning.Normalized(tuning);
            _tuningPending = true;
        }

        /// <summary>A joint's values changed by the user's tuning; the angle limits and radius stay. Pure.</summary>
        internal static BlittableJointMutable Tuned(BlittableJointMutable joint, SwayTuning tuning)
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

            _scheduler.Schedule(Mathf.Min(deltaTime, MaxDeltaTime)).Complete();

            // The combined buffer exists once a frame has run; the tuning waits for it.
            if (_tuningPending && _combiner.Combined is FastSpringBoneCombinedBuffer combined)
            {
                foreach ((Transform joint, BlittableJointMutable values) in _joints)
                {
                    combined.SetJointLevel(joint, Tuned(values, _tuning));
                }

                _tuningPending = false;
            }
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

        /// <summary>
        /// SpringBone values for a PhysBone (provisional; detailed design 6.6, decision record): pull and,
        /// in the advanced integration, stiffness become the force back to the rest direction; spring (the
        /// PhysBone's momentum) lowers the drag, and immobile raises it, as nothing else in a SpringBone
        /// holds a bone against the body's movement; gravity pulls down, strong enough at 1 to hang against
        /// the stiffness; angle limits become UniVRM's (cone, hinge, spherical). Pure.
        /// </summary>
        /// <param name="scale">The root's largest world scale: a PhysBone radius is in its space, a joint radius in the world's.</param>
        internal static BlittableJointMutable ToJoint(PhysBoneSetup physBone, float scale)
        {
            float stiffness = 4f * Mathf.Clamp01(physBone.Pull) + (physBone.Integration == 1 ? 2f * Mathf.Clamp01(physBone.Stiffness) : 0f);
            float drag = Mathf.Clamp(1f - Mathf.Clamp01(physBone.Spring), 0.05f, 0.95f);
            drag += (0.95f - drag) * 0.5f * Mathf.Clamp01(physBone.Immobile);
            float gravity = Mathf.Clamp01(physBone.Gravity) * 2f * Mathf.Max(1f, stiffness);
            (AnglelimitTypes limit, float limit1, float limit2) = Limit(physBone.LimitType, physBone.MaxAngleX, physBone.MaxAngleZ);
            return new BlittableJointMutable(
                stiffnessForce: stiffness,
                gravityPower: gravity,
                gravityDir: new float3(0f, -1f, 0f),
                dragForce: drag,
                radius: Mathf.Max(0f, physBone.Radius) * scale,
                angleLimitType: (float)limit,
                angleLimit1: limit1,
                angleLimit2: limit2,
                angleLimitOffset: Quaternion.Euler(physBone.LimitRotation));
        }

        /// <summary>The UniVRM limit for a PhysBone limit type (0 none, 1 angle, 2 hinge, 3 polar), in radians. Pure.</summary>
        internal static (AnglelimitTypes Type, float Limit1, float Limit2) Limit(int limitType, float maxAngleX, float maxAngleZ)
        {
            float x = Mathf.Clamp(maxAngleX, 0f, 180f) * Mathf.Deg2Rad;
            float z = Mathf.Clamp(maxAngleZ, 0f, 180f) * Mathf.Deg2Rad;
            switch (limitType)
            {
                case 1:
                    return (AnglelimitTypes.Cone, x, 0f);
                case 2:
                    return (AnglelimitTypes.Hinge, x, 0f);
                case 3:
                    return (AnglelimitTypes.Spherical, x, z);
                default:
                    return (AnglelimitTypes.None, 0f, 0f);
            }
        }

        /// <summary>
        /// The chains of a PhysBone's tree, each a list of transforms whose last is the tail of the one
        /// before. A node with several children ends the chain above it as its tail, and each child starts a
        /// chain; the root with several children joins its first child's chain unless
        /// <paramref name="multiChild"/> is 0 (ignore). A leaf is a tail, or with an endpoint the joint
        /// before <paramref name="endpointOf"/>'s tail. Chains of one transform move nothing and are left out.
        /// </summary>
        internal static List<List<Transform>> Chains(Transform root, ICollection<Transform> ignored, int multiChild, Func<Transform, Transform> endpointOf)
        {
            var chains = new List<List<Transform>>();
            var pending = new Stack<Transform>();
            List<Transform> rootChildren = Children(root, ignored);
            if (rootChildren.Count <= 1 || multiChild != 0)
            {
                pending.Push(root);
            }
            else
            {
                for (int i = rootChildren.Count - 1; i >= 0; i--)
                {
                    pending.Push(rootChildren[i]);
                }
            }

            while (pending.Count > 0)
            {
                Transform start = pending.Pop();
                var chain = new List<Transform> { start };
                Transform current = start;
                while (true)
                {
                    List<Transform> children = Children(current, ignored);
                    if (children.Count == 0)
                    {
                        Transform end = endpointOf?.Invoke(current);
                        if (end != null)
                        {
                            chain.Add(end);
                        }

                        break;
                    }

                    if (children.Count > 1 && !(current == root && current == start && multiChild != 0))
                    {
                        for (int i = children.Count - 1; i >= 0; i--)
                        {
                            pending.Push(children[i]);
                        }

                        break;
                    }

                    if (children.Count > 1)
                    {
                        // The root follows its first child; the others start their own chains.
                        for (int i = children.Count - 1; i >= 1; i--)
                        {
                            pending.Push(children[i]);
                        }
                    }

                    current = children[0];
                    chain.Add(current);
                }

                if (chain.Count > 1)
                {
                    chains.Add(chain);
                }
            }

            return chains;
        }

        private static List<Transform> Children(Transform node, ICollection<Transform> ignored)
        {
            var children = new List<Transform>();
            for (int i = 0; i < node.childCount; i++)
            {
                Transform child = node.GetChild(i);
                if (ignored == null || !ignored.Contains(child))
                {
                    children.Add(child);
                }
            }

            return children;
        }

        /// <summary>
        /// Builds the chains of <paramref name="setup"/> on a built model. <paramref name="find"/> gives the
        /// transform of a <see cref="SpringObject"/>; <paramref name="created"/> receives the objects made
        /// for endpoints, destroyed with the model.
        /// </summary>
        internal static VrchatSpringBones Build(VrchatMotionSetup setup, Transform root, Func<SpringObject, Transform> find, List<Object> created)
        {
            return Build(new[] { (setup, find) }, root, created);
        }

        /// <summary>
        /// The same for several setups, each with how it finds its objects: the avatar's and its worn outfits'
        /// (avatar outfits detailed design 7). A bone already moved by an earlier setup stays with it.
        /// </summary>
        internal static VrchatSpringBones Build(IReadOnlyList<(VrchatMotionSetup Setup, Func<SpringObject, Transform> Find)> parts, Transform root, List<Object> created)
        {
            var springs = new List<FastSpringBoneSpring>();
            var claimed = new HashSet<Transform>();
            int skipped = 0, physBones = 0, colliders = 0;
            foreach ((VrchatMotionSetup setup, Func<SpringObject, Transform> find) in parts)
            {
                skipped += AddSprings(setup, find, springs, claimed, created);
                physBones += setup.PhysBones.Count;
                colliders += setup.Colliders.Count;
            }

            int jointCount = springs.Sum(s => s.joints.Length - 1);
            string summary = $"{physBones} PhysBones, {springs.Count} chains of {jointCount} joints, {colliders} colliders, {skipped} left out";
            return new VrchatSpringBones(springs.ToArray(), root, summary);
        }

        private static int AddSprings(VrchatMotionSetup setup, Func<SpringObject, Transform> find, List<FastSpringBoneSpring> springs, HashSet<Transform> claimed, List<Object> created)
        {
            int skipped = 0;
            foreach (PhysBoneSetup physBone in setup.PhysBones)
            {
                Transform start = find(physBone.Root);
                if (start == null)
                {
                    skipped++;
                    continue;
                }

                var ignored = new HashSet<Transform>();
                foreach (SpringObject o in physBone.Ignored)
                {
                    Transform t = find(o);
                    if (t != null)
                    {
                        ignored.Add(t);
                    }
                }

                FastSpringBoneCollider[] colliders = Colliders(setup, physBone, find);
                float scale = MaxScale(start.lossyScale);
                BlittableJointMutable joint = ToJoint(physBone, scale);
                Func<Transform, Transform> endpointOf = physBone.Endpoint.sqrMagnitude > 1e-12f
                    ? leaf => Endpoint(leaf, physBone.Endpoint, created)
                    : (Func<Transform, Transform>)null;
                foreach (List<Transform> chain in Chains(start, ignored, physBone.MultiChild, endpointOf))
                {
                    // A bone moved by two PhysBones would be fought over; the first one keeps it.
                    if (chain.GetRange(0, chain.Count - 1).Exists(claimed.Contains))
                    {
                        skipped++;
                        continue;
                    }

                    var joints = new FastSpringBoneJoint[chain.Count];
                    for (int i = 0; i < chain.Count; i++)
                    {
                        joints[i] = new FastSpringBoneJoint { Transform = chain[i], Joint = joint, DefaultLocalRotation = chain[i].localRotation };
                        if (i < chain.Count - 1)
                        {
                            claimed.Add(chain[i]);
                        }
                    }

                    springs.Add(new FastSpringBoneSpring { center = null, joints = joints, colliders = colliders });
                }
            }

            return skipped + setup.Unresolved;
        }

        private static FastSpringBoneCollider[] Colliders(VrchatMotionSetup setup, PhysBoneSetup physBone, Func<SpringObject, Transform> find)
        {
            var result = new List<FastSpringBoneCollider>();
            foreach (int index in physBone.Colliders)
            {
                ColliderSetup collider = setup.Colliders[index];
                Transform transform = find(collider.Transform);
                if (transform != null && ToCollider(collider) is BlittableCollider blittable)
                {
                    result.Add(new FastSpringBoneCollider { Transform = transform, Collider = blittable });
                }
            }

            return result.ToArray();
        }

        /// <summary>
        /// A SpringBone collider for a PhysBone collider, in the collider transform's space: a sphere at its
        /// position, or a capsule along its rotated Y whose height includes the round ends. Planes are not
        /// mapped (detailed design 6.6). Pure.
        /// </summary>
        internal static BlittableCollider? ToCollider(ColliderSetup collider)
        {
            float radius = Mathf.Max(0f, collider.Radius);
            switch (collider.Shape)
            {
                case 0:
                    return new BlittableCollider(
                        offset: collider.Position,
                        radius: radius,
                        colliderType: collider.Inside ? BlittableColliderType.SphereInside : BlittableColliderType.Sphere);
                case 1:
                    Vector3 half = collider.Rotation * Vector3.up * Mathf.Max(0f, collider.Height * 0.5f - radius);
                    return new BlittableCollider(
                        offset: collider.Position - half,
                        radius: radius,
                        tailOrNormal: collider.Position + half,
                        colliderType: collider.Inside ? BlittableColliderType.CapsuleInside : BlittableColliderType.Capsule);
                default:
                    return null;
            }
        }

        private static Transform Endpoint(Transform leaf, Vector3 position, List<Object> created)
        {
            var end = new GameObject(leaf.name + "_end");
            end.transform.SetParent(leaf, false);
            end.transform.localPosition = position;
            created.Add(end);
            return end.transform;
        }

        private static float MaxScale(Vector3 scale)
        {
            return Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        }
    }
}
