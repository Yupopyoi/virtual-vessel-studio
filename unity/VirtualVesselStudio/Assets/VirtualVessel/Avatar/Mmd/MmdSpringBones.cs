using System;
using System.Collections.Generic;
using System.Linq;
using UMT;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using Unity.Mathematics;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// An MMD model's swaying parts as VRM SpringBones (<see cref="SpringBoneChains"/>; MMD model import detailed
    /// design chapter 7): the bones of the rigid bodies physics moves become chains of joints, with values
    /// mapped from their rigid bodies and joints by <see cref="ToJoint"/>, and the rigid bodies that follow
    /// bones become the colliders of the chains they collide with. Unity MMD Tools' Bullet physics stays off:
    /// stepping at 120 Hz against the frame rate, it made braids judder. Main thread only.
    /// </summary>
    internal static class MmdSpringBones
    {
        // A joint that lets its part turn this far holds it only by its spring.
        private const float FreeTurnDegrees = 120f;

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
        internal static SpringBoneChains Build(PMXModel model, Transform[] bones, Transform[] bodyTransforms, Transform root, List<Object> created)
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
                FastSpringBoneCollider[] colliders = Colliders(bodies, bodyTransforms, chain.Select(b => bodyOfBone[b]).ToArray());
                springs.Add(new FastSpringBoneSpring { center = null, joints = joints, colliders = colliders });
                jointCount += chain.Count;
            }

            string summary = $"{bodies.Count(Sways)} swaying rigid bodies, {springs.Count} chains of {jointCount} joints";
            List<(Transform, Transform)> ties = TiedBones(model.joints ?? Array.Empty<PMXJoint>(), bodies, bodyOfBone, parents)
                .Select(t => (bones[t.A], bones[t.B]))
                .ToList();
            return new SpringBoneChains(springs.ToArray(), root, summary, ties);
        }

        /// <summary>
        /// The bones whose swaying rigid bodies a joint ties side by side, as a coat's hem panels to each other: both
        /// bodies sway and move their bones, and neither bone hangs from the other, which the chains already keep
        /// together. Pure.
        /// </summary>
        /// <param name="bodyOfBone">The swaying rigid body that moves each bone; -1 for none.</param>
        /// <param name="parents">Each bone's parent; -1 for none.</param>
        internal static List<(int A, int B)> TiedBones(IReadOnlyList<PMXJoint> joints, IReadOnlyList<PMXRigidBody> bodies, IReadOnlyList<int> bodyOfBone, IReadOnlyList<int> parents)
        {
            var result = new List<(int, int)>();
            foreach (PMXJoint joint in joints)
            {
                int a = BoneOf(joint.rigidBodyAIndex, bodies, bodyOfBone);
                int b = BoneOf(joint.rigidBodyBIndex, bodies, bodyOfBone);
                if (a >= 0 && b >= 0 && a != b && parents[a] != b && parents[b] != a)
                {
                    result.Add((a, b));
                }
            }

            return result;
        }

        // The bone a swaying rigid body moves; -1 when it moves none.
        private static int BoneOf(int body, IReadOnlyList<PMXRigidBody> bodies, IReadOnlyList<int> bodyOfBone)
        {
            if (body < 0 || body >= bodies.Count || !Sways(bodies[body]))
            {
                return -1;
            }

            int bone = bodies[body].relatedBoneIndex;
            return bone >= 0 && bone < bodyOfBone.Count && bodyOfBone[bone] == body ? bone : -1;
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

        private static FastSpringBoneCollider[] Colliders(PMXRigidBody[] bodies, Transform[] bodyTransforms, int[] chain)
        {
            var result = new List<FastSpringBoneCollider>();
            foreach (int i in ColliderBodies(bodies, chain))
            {
                if (i < bodyTransforms.Length && bodyTransforms[i] != null)
                {
                    result.Add(new FastSpringBoneCollider { Transform = bodyTransforms[i], Collider = ToCollider(bodies[i]) });
                }
            }

            return result.ToArray();
        }

        /// <summary>
        /// The rigid bodies a chain of the swaying bodies <paramref name="chain"/> collides with: those any of its
        /// bodies would collide with in Bullet (<see cref="Collide"/>), as a coat's hem whose first body collides with
        /// nothing and the rest with the legs. Those that follow their bones, and those other swaying parts move, of
        /// another group, so a cape rests on the skirt and long hair on the cape instead of passing through. A
        /// swaying part's collider moves with its bone, as the springs left it the frame before. Only swaying parts
        /// near the colliding body at rest (<see cref="Near"/>) are taken: parts pass through what they lie on, and
        /// on a model with hundreds of hair bodies taking all of them made the springs about six times slower. Pure.
        /// </summary>
        internal static List<int> ColliderBodies(IReadOnlyList<PMXRigidBody> bodies, IReadOnlyList<int> chain)
        {
            var result = new List<int>();
            for (int i = 0; i < bodies.Count; i++)
            {
                PMXRigidBody body = bodies[i];
                if (body.relatedBoneIndex < 0)
                {
                    continue;
                }

                for (int j = 0; j < chain.Count; j++)
                {
                    PMXRigidBody link = bodies[chain[j]];
                    bool takes = Collide(link, body) && (!Sways(body) || (body.groupIndex != link.groupIndex && Near(link, body)));
                    if (takes)
                    {
                        result.Add(i);
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Whether two rigid bodies at rest are no farther apart than one and a half times the sum of their reaches
        /// (the radius of a sphere around each). Pure.
        /// </summary>
        internal static bool Near(PMXRigidBody a, PMXRigidBody b)
        {
            return math.distance(a.position, b.position) <= NearFactor * (Reach(a) + Reach(b));
        }

        private const float NearFactor = 1.5f;

        // The radius of a sphere around a rigid body at its position: a box's size is its half extents.
        private static float Reach(PMXRigidBody body)
        {
            float3 size = math.abs(body.size);
            switch (body.shape)
            {
                case PMXRigidBody.Shape.Sphere:
                    return size.x;
                case PMXRigidBody.Shape.Capsule:
                    return size.x + size.y * 0.5f;
                default:
                    return math.length(size);
            }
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
