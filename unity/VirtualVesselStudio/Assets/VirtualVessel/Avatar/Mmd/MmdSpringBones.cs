using System;
using System.Collections.Generic;
using System.Linq;
using UMT;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// An MMD model's swaying parts run as VRM SpringBones on UniVRM's job system (MMD model import detailed
    /// design chapter 7): the bones of the rigid bodies physics moves become chains of joints, with values
    /// mapped from their rigid bodies and joints by <see cref="ToJoint"/>, and the rigid bodies that follow
    /// bones become the colliders of the chains they collide with. Unity MMD Tools' Bullet physics stays off:
    /// stepping at 120 Hz against the frame rate, it made braids judder. Main thread only.
    /// </summary>
    internal sealed class MmdSpringBones : IDisposable, IAvatarSway
    {
        // Longer frames are cut to this, so a hitch does not throw hair across the scene.
        private const float MaxDeltaTime = 1f / 20f;

        // A joint that lets its part turn this far holds it only by its spring.
        private const float FreeTurnDegrees = 120f;

        private readonly FastSpringBoneBufferCombiner _combiner = new FastSpringBoneBufferCombiner();
        private readonly FastSpringBoneScheduler _scheduler;
        private FastSpringBoneBuffer _buffer;

        // Each moving joint with the values its rigid body gave, which the user's tuning starts from.
        private readonly (Transform Joint, BlittableJointMutable Values)[] _joints;
        private SwayTuning _tuning = new SwayTuning();
        private bool _tuningPending;

        private MmdSpringBones(FastSpringBoneSpring[] springs, Transform root, string summary)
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

        /// <summary>For diagnostics: how the rigid bodies turned into chains.</summary>
        internal string Summary { get; }

        public bool HasSway => _joints.Length > 0;

        public void SetSway(SwayTuning tuning)
        {
            _tuning = SwayTuning.Normalized(tuning);
            _tuningPending = true;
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

        /// <summary>Whether physics moves <paramref name="body"/> rather than its bone. Pure.</summary>
        internal static bool Sways(PMXRigidBody body)
        {
            return body.mode != PMXRigidBody.Mode.Kinetic;
        }

        /// <summary>
        /// SpringBone values for a bone physics moves (provisional, detailed design chapter 7). In MMD a part is
        /// held mostly by how far its joint lets it turn: ears allowed 5° stand still, braids allowed 120°
        /// swing freely though their springs are strong. So the force back to the rest direction comes mostly
        /// from the joint's widest allowed turn, and a little from its rotation spring on a log
        /// scale; the rigid body's angular damping becomes the drag; a little gravity, in step with the
        /// stiffness, keeps the part hanging as the body leans; the radius is the rigid body's. The limits are
        /// not mapped as SpringBone angle limits: MMD limits are per axis in the joint's own frame, often not
        /// around the rest pose, and the colliders keep parts out of the body. Pure.
        /// </summary>
        /// <param name="joint">The joint that hangs the body from its parent; null for none.</param>
        internal static BlittableJointMutable ToJoint(PMXRigidBody body, PMXJoint? joint)
        {
            float spring = joint.HasValue ? math.cmax(math.abs(joint.Value.springRotation)) : 0f;
            float turn = joint.HasValue
                ? math.degrees(math.max(math.cmax(math.abs(joint.Value.rotationLimitMin)), math.cmax(math.abs(joint.Value.rotationLimitMax))))
                : FreeTurnDegrees;
            float held = 1f - Mathf.Clamp01(turn / FreeTurnDegrees);
            float stiffness = 0.3f + (0.8f * held) + (0.3f * Mathf.Clamp01(Mathf.Log10(1f + spring) / Mathf.Log10(501f)));
            float drag = 0.2f + (0.4f * Mathf.Clamp01(body.angularDamping));
            return new BlittableJointMutable(
                stiffnessForce: stiffness,
                gravityPower: 0.25f * stiffness,
                gravityDir: new float3(0f, -1f, 0f),
                dragForce: drag,
                radius: Radius(body));
        }

        /// <summary>The radius of a rigid body's shape, as a joint's or a collider's thickness. Pure.</summary>
        internal static float Radius(PMXRigidBody body)
        {
            float3 size = math.abs(body.size);
            switch (body.shape)
            {
                case PMXRigidBody.Shape.Sphere:
                case PMXRigidBody.Shape.Capsule:
                    return size.x;
                default:
                    // A box's middle half extent: neither its thickness nor its length.
                    return size.x + size.y + size.z - math.cmax(size) - math.cmin(size);
            }
        }

        /// <summary>
        /// A SpringBone collider for a rigid body that follows its bone, in the rigid body's own space: a
        /// sphere, a capsule along its Y with the round ends added, or a box as a capsule along its longest
        /// side. Pure.
        /// </summary>
        internal static BlittableCollider ToCollider(PMXRigidBody body)
        {
            float3 size = math.abs(body.size);
            float radius = Radius(body);
            float3 half;
            switch (body.shape)
            {
                case PMXRigidBody.Shape.Sphere:
                    return new BlittableCollider(offset: float3.zero, radius: radius, colliderType: BlittableColliderType.Sphere);
                case PMXRigidBody.Shape.Capsule:
                    half = new float3(0f, size.y * 0.5f, 0f);
                    break;
                default:
                    int longest = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
                    half = float3.zero;
                    half[longest] = math.max(0f, size[longest] - radius);
                    break;
            }

            return new BlittableCollider(offset: -half, radius: radius, tailOrNormal: half, colliderType: BlittableColliderType.Capsule);
        }

        /// <summary>Whether Bullet would let two rigid bodies collide: each one's mask holds the other's group. Pure.</summary>
        internal static bool Collide(PMXRigidBody a, PMXRigidBody b)
        {
            return (a.collisionGroupMask & (1 << b.groupIndex)) != 0 && (b.collisionGroupMask & (1 << a.groupIndex)) != 0;
        }

        /// <summary>
        /// The chains of the swaying bones, each a list of bone indices from the bone nearest the body: a
        /// chain follows a bone's first swaying child, and its other swaying children start chains of their
        /// own. Pure.
        /// </summary>
        /// <param name="parents">Each bone's parent index, -1 for none.</param>
        /// <param name="swaying">Whether physics moves each bone.</param>
        internal static List<List<int>> Chains(IReadOnlyList<int> parents, IReadOnlyList<bool> swaying)
        {
            var children = new List<int>[parents.Count];
            for (int i = 0; i < parents.Count; i++)
            {
                int parent = parents[i];
                if (swaying[i] && parent >= 0 && parent < parents.Count)
                {
                    (children[parent] ??= new List<int>()).Add(i);
                }
            }

            var chains = new List<List<int>>();
            var starts = new Stack<int>();
            for (int i = parents.Count - 1; i >= 0; i--)
            {
                int parent = parents[i];
                if (swaying[i] && (parent < 0 || parent >= parents.Count || !swaying[parent]))
                {
                    starts.Push(i);
                }
            }

            while (starts.Count > 0)
            {
                var chain = new List<int>();
                for (int bone = starts.Pop(); bone >= 0;)
                {
                    chain.Add(bone);
                    List<int> next = children[bone];
                    if (next == null)
                    {
                        break;
                    }

                    for (int i = next.Count - 1; i >= 1; i--)
                    {
                        starts.Push(next[i]);
                    }

                    bone = next[0];
                }

                chains.Add(chain);
            }

            return chains;
        }

        /// <summary>
        /// Builds the chains of a model read by Unity MMD Tools. <paramref name="created"/> receives the
        /// objects made for chain ends, destroyed with the model.
        /// </summary>
        /// <param name="bodyTransforms">The objects Unity MMD Tools made for the rigid bodies, by index; they follow their bones.</param>
        internal static MmdSpringBones Build(PMXModel model, Transform[] bones, Transform[] bodyTransforms, Transform root, List<Object> created)
        {
            PMXRigidBody[] bodies = model.rigidBodies ?? Array.Empty<PMXRigidBody>();
            var bodyOfBone = new int[bones.Length];
            for (int i = 0; i < bodyOfBone.Length; i++)
            {
                bodyOfBone[i] = -1;
            }

            for (int i = 0; i < bodies.Length; i++)
            {
                int bone = bodies[i].relatedBoneIndex;
                if (Sways(bodies[i]) && bone >= 0 && bone < bones.Length && bodyOfBone[bone] < 0)
                {
                    bodyOfBone[bone] = i;
                }
            }

            var parents = model.bones.Take(bones.Length).Select(b => b.parentBoneIndex).ToArray();
            var swaying = bodyOfBone.Select(b => b >= 0).ToArray();
            var springs = new List<FastSpringBoneSpring>();
            var collidersOf = new Dictionary<int, FastSpringBoneCollider[]>();
            int jointCount = 0;
            foreach (List<int> chain in Chains(parents, swaying))
            {
                Transform end = Tail(model, bones, chain[chain.Count - 1], root, created);
                if (end == null || chain.Any(b => bones[b] == null))
                {
                    continue;
                }

                var joints = new FastSpringBoneJoint[chain.Count + 1];
                for (int i = 0; i < chain.Count; i++)
                {
                    int body = bodyOfBone[chain[i]];
                    Transform bone = bones[chain[i]];
                    joints[i] = new FastSpringBoneJoint { Transform = bone, Joint = ToJoint(bodies[body], JointOf(model, body)), DefaultLocalRotation = bone.localRotation };
                }

                joints[chain.Count] = new FastSpringBoneJoint { Transform = end, Joint = joints[chain.Count - 1].Joint, DefaultLocalRotation = end.localRotation };
                int first = bodyOfBone[chain[0]];
                if (!collidersOf.TryGetValue(first, out FastSpringBoneCollider[] colliders))
                {
                    colliders = Colliders(bodies, bodyTransforms, bodies[first]);
                    collidersOf[first] = colliders;
                }

                springs.Add(new FastSpringBoneSpring { center = null, joints = joints, colliders = colliders });
                jointCount += chain.Count;
            }

            string summary = $"{bodies.Count(Sways)} swaying rigid bodies, {springs.Count} chains of {jointCount} joints";
            return new MmdSpringBones(springs.ToArray(), root, summary);
        }

        private static PMXJoint? JointOf(PMXModel model, int body)
        {
            PMXJoint[] joints = model.joints ?? Array.Empty<PMXJoint>();
            foreach (PMXJoint joint in joints)
            {
                if (joint.rigidBodyBIndex == body)
                {
                    return joint;
                }
            }

            foreach (PMXJoint joint in joints)
            {
                if (joint.rigidBodyAIndex == body)
                {
                    return joint;
                }
            }

            return null;
        }

        private static FastSpringBoneCollider[] Colliders(PMXRigidBody[] bodies, Transform[] bodyTransforms, PMXRigidBody swaying)
        {
            var result = new List<FastSpringBoneCollider>();
            for (int i = 0; i < bodies.Length && i < bodyTransforms.Length; i++)
            {
                if (!Sways(bodies[i]) && bodies[i].relatedBoneIndex >= 0 && bodyTransforms[i] != null && Collide(swaying, bodies[i]))
                {
                    result.Add(new FastSpringBoneCollider { Transform = bodyTransforms[i], Collider = ToCollider(bodies[i]) });
                }
            }

            return result.ToArray();
        }

        // Where a chain's last bone points: its first child bone, the bone or offset the model gives as its
        // tip, or else on along the bone from its parent.
        private static Transform Tail(PMXModel model, Transform[] bones, int last, Transform root, List<Object> created)
        {
            Transform bone = bones[last];
            if (bone == null)
            {
                return null;
            }

            for (int i = 0; i < bones.Length && i < model.bones.Length; i++)
            {
                if (model.bones[i].parentBoneIndex == last && bones[i] != null)
                {
                    return bones[i];
                }
            }

            PMXBone data = model.bones[last];
            Vector3 position;
            int tip = data.connectionBoneIndex;
            if ((data.flags & PMXBone.Flags.HasConnection) != 0 && tip >= 0 && tip < bones.Length && bones[tip] != null && bones[tip] != bone)
            {
                position = bones[tip].position;
            }
            else if ((data.flags & PMXBone.Flags.HasConnection) == 0 && math.lengthsq(data.positionOffset) > 1e-12f)
            {
                position = bone.position + (root.rotation * (Vector3)data.positionOffset);
            }
            else if (bone.parent != null && (bone.position - bone.parent.position).sqrMagnitude > 1e-12f)
            {
                position = bone.position + (bone.position - bone.parent.position);
            }
            else
            {
                return null;
            }

            var end = new GameObject(bone.name + "_end");
            end.transform.SetParent(bone, false);
            end.transform.position = position;
            created.Add(end);
            return end.transform;
        }
    }
}
