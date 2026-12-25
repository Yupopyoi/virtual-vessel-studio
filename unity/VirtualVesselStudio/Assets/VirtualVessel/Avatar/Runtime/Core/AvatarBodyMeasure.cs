using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Measures a model's <see cref="AvatarBodyShape"/> right after it loads, while it is still in the
    /// reference pose (avatar detailed design 7.6): the bones in the reference pose, and each point of the
    /// meshes shown, in the reference pose, grouped by the nearest humanoid bone that the bone moving it most
    /// is or hangs from, so a sleeve goes with its arm and the hair with the head, not with the chest above
    /// them. Shared by the formats; reads the objects and changes nothing.
    /// </summary>
    public static class AvatarBodyMeasure
    {
        private static readonly AvatarBone[] s_measured =
        {
            AvatarBone.Head,
            AvatarBone.Hips,
            AvatarBone.LeftUpperLeg,
            AvatarBone.RightUpperLeg,
            AvatarBone.Spine,
            AvatarBone.Chest,
            AvatarBone.UpperChest,
            AvatarBone.LeftUpperArm,
            AvatarBone.LeftLowerArm,
            AvatarBone.LeftHand,
            AvatarBone.RightUpperArm,
            AvatarBone.RightLowerArm,
            AvatarBone.RightHand,
        };

        /// <param name="root">The avatar's root, facing +Z.</param>
        /// <param name="restBone">Each standard bone in the reference pose (VRM: UniVRM's control rig), or null.</param>
        /// <param name="modelBone">Each standard bone of the model's own skeleton, which its meshes are skinned to, or null.</param>
        /// <param name="counts">Whether a renderer's mesh is part of the body; every one when null.</param>
        /// <param name="sways">
        /// Whether a bone is moved by the model's sway (spring bones); none when null. What hangs from such a
        /// bone is left out of the torso and the hips, though not the head or arms: a cape or a swaying skirt
        /// is cloth the sway moves, which hangs outside the arms or gives way, not a body the arms must keep
        /// out of. A cape skinned to the chest made one model's chest 79 cm wide, reaching 61 cm below its
        /// bone, and its hips 44 cm, so hanging arms were swung out (the user's screen recording, 2026-12-09).
        /// </param>
        public static AvatarBodyShape Measure(Transform root, Func<AvatarBone, Transform> restBone, Func<AvatarBone, Transform> modelBone, Func<Renderer, bool> counts = null, Func<Transform, bool> sways = null)
        {
            if (root == null || restBone == null || modelBone == null)
            {
                return null;
            }

            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                Transform bone = restBone((AvatarBone)i);
                if (bone != null)
                {
                    rest[i] = root.InverseTransformPoint(bone.position);
                    has[i] = true;
                }
            }

            // Every humanoid bone of the model's own groups the points under it, so the neck and shoulders
            // stop the chest from taking theirs; the head takes its eyes and jaw, a hand its fingers.
            var groups = new Dictionary<Transform, AvatarBone>();
            for (int i = 0; i < AvatarBones.Count; i++)
            {
                Transform transform = modelBone((AvatarBone)i);
                if (transform != null)
                {
                    groups[transform] = Region((AvatarBone)i);
                }
            }

            var points = new Dictionary<AvatarBone, List<Vector3>>();
            foreach (AvatarBone bone in s_measured)
            {
                points[bone] = new List<Vector3>();
            }

            // The head's points that no swaying bone moves: the face and skull without the hair that sways.
            var still = new List<Vector3>();

            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (counts == null || counts(renderer))
                {
                    AddSkinned(renderer, groups, sways, toRoot, points, still);
                }
            }

            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Renderer renderer = filter.GetComponent<Renderer>();
                bool counted = counts == null || (renderer != null && counts(renderer));
                if (counted && filter.sharedMesh != null && Group(filter.transform, groups, sways, out bool swaying) is AvatarBone bone && points.ContainsKey(bone))
                {
                    Matrix4x4 toRootSpace = toRoot * filter.transform.localToWorldMatrix;
                    foreach (Vector3 vertex in filter.sharedMesh.vertices)
                    {
                        Vector3 point = toRootSpace.MultiplyPoint3x4(vertex);
                        points[bone].Add(point);
                        if (bone == AvatarBone.Head && !swaying)
                        {
                            still.Add(point);
                        }
                    }
                }
            }

            var found = new Dictionary<AvatarBone, IReadOnlyList<Vector3>>();
            foreach (KeyValuePair<AvatarBone, List<Vector3>> pair in points)
            {
                found[pair.Key] = pair.Value;
            }

            return AvatarBodyShape.Measure(rest, has, found, still);
        }

        private static void AddSkinned(SkinnedMeshRenderer renderer, Dictionary<Transform, AvatarBone> groups, Func<Transform, bool> sways, Matrix4x4 toRoot, Dictionary<AvatarBone, List<Vector3>> points, List<Vector3> still)
        {
            Mesh mesh = renderer.sharedMesh;
            Transform[] bones = renderer.bones;
            if (mesh == null || bones == null || bones.Length == 0)
            {
                return;
            }

            // Per bone, once: the group it belongs to and the matrix from the mesh's bind space to the root's.
            Matrix4x4[] bindposes = mesh.bindposes;
            var boneGroups = new AvatarBone?[bones.Length];
            var boneSways = new bool[bones.Length];
            var toRootSpace = new Matrix4x4[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length && i < bindposes.Length; i++)
            {
                bool swaying = false;
                boneGroups[i] = bones[i] != null && Group(bones[i], groups, sways, out swaying) is AvatarBone group && points.ContainsKey(group) ? group : (AvatarBone?)null;
                boneSways[i] = swaying;
                if (boneGroups[i] != null)
                {
                    toRootSpace[i] = toRoot * bones[i].localToWorldMatrix * bindposes[i];
                    any = true;
                }
            }

            if (!any)
            {
                return;
            }

            Vector3[] vertices = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            int count = Mathf.Min(vertices.Length, weights.Length);
            for (int v = 0; v < count; v++)
            {
                int strongest = Strongest(weights[v]);
                if (strongest < boneGroups.Length && boneGroups[strongest] is AvatarBone bone)
                {
                    Vector3 point = toRootSpace[strongest].MultiplyPoint3x4(vertices[v]);
                    points[bone].Add(point);
                    if (bone == AvatarBone.Head && !boneSways[strongest])
                    {
                        still.Add(point);
                    }
                }
            }
        }

        /// <summary>The group a humanoid bone's points go to: a finger's go to its hand, the eyes' and jaw's to the head.</summary>
        private static AvatarBone Region(AvatarBone bone)
        {
            if (bone >= AvatarBone.LeftThumbProximal && bone <= AvatarBone.LeftLittleDistal)
            {
                return AvatarBone.LeftHand;
            }

            if (bone >= AvatarBone.RightThumbProximal && bone <= AvatarBone.RightLittleDistal)
            {
                return AvatarBone.RightHand;
            }

            return bone == AvatarBone.LeftEye || bone == AvatarBone.RightEye || bone == AvatarBone.Jaw ? AvatarBone.Head : bone;
        }

        private static int Strongest(BoneWeight weight)
        {
            int index = weight.boneIndex0;
            float most = weight.weight0;
            if (weight.weight1 > most)
            {
                index = weight.boneIndex1;
                most = weight.weight1;
            }

            if (weight.weight2 > most)
            {
                index = weight.boneIndex2;
                most = weight.weight2;
            }

            return weight.weight3 > most ? weight.boneIndex3 : index;
        }

        /// <summary>
        /// The group of the first humanoid bone <paramref name="transform"/> is or hangs from; null for none, or
        /// for a part of the torso or hips reached through a bone that <paramref name="sways"/>; and whether a
        /// bone on the way there sways (<paramref name="swaying"/>).
        /// </summary>
        private static AvatarBone? Group(Transform transform, Dictionary<Transform, AvatarBone> groups, Func<Transform, bool> sways, out bool swaying)
        {
            swaying = false;
            for (Transform current = transform; current != null; current = current.parent)
            {
                if (groups.TryGetValue(current, out AvatarBone bone))
                {
                    return swaying && OfTorsoOrHips(bone) ? (AvatarBone?)null : bone;
                }

                swaying |= sways != null && sways(current);
            }

            return null;
        }

        private static bool OfTorsoOrHips(AvatarBone bone)
        {
            return bone == AvatarBone.Hips || bone == AvatarBone.Spine || bone == AvatarBone.Chest || bone == AvatarBone.UpperChest
                || bone == AvatarBone.LeftUpperLeg || bone == AvatarBone.RightUpperLeg;
        }
    }
}
