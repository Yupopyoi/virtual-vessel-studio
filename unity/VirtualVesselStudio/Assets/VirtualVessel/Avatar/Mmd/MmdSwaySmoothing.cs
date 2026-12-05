using System.Collections.Generic;
using UMT;
using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Smooths the bones the rigid bodies move, after the PMX reader's runtime has written them (its order is
    /// 10000). Some models' cloth never settles under the reader's solver and shakes by a few millimeters
    /// every step, and tracking's small noise at the hips makes it shake more. A short time constant takes
    /// out most of the shake while the sway keeps its shape. Only what is shown changes: the reader computes
    /// the next step from its own rigid bodies, not from these bones.
    /// </summary>
    [DefaultExecutionOrder(10001)]
    internal sealed class MmdSwaySmoothing : MonoBehaviour
    {
        /// <summary>
        /// Seconds. Measured on a model whose coat never settles (MMD model import decisions): 35 ms cut the
        /// shake at rest to a quarter and under noisy tracking to about 60%, where 20 ms did nearly as well
        /// under tracking; the sway lags by about this much.
        /// </summary>
        public const float DefaultTimeConstant = 0.035f;

        /// <summary>Past this frame time the bones are taken as they are, as after a pause.</summary>
        private const float MaxSmoothedDeltaTime = 0.1f;

        private Transform[] _bones = System.Array.Empty<Transform>();
        private Quaternion[] _shown = System.Array.Empty<Quaternion>();
        private bool _started;

        /// <summary>Seconds; 0 turns the smoothing off.</summary>
        public float TimeConstant { get; set; } = DefaultTimeConstant;

        /// <summary>The bones of the model's rigid bodies that physics moves. Pure.</summary>
        public static List<int> SwayingBones(IReadOnlyList<PMXRigidBody> rigidBodies, int boneCount)
        {
            var bones = new List<int>();
            foreach (PMXRigidBody body in rigidBodies)
            {
                if (body.mode != PMXRigidBody.Mode.Kinetic && body.relatedBoneIndex >= 0 && body.relatedBoneIndex < boneCount && !bones.Contains(body.relatedBoneIndex))
                {
                    bones.Add(body.relatedBoneIndex);
                }
            }

            return bones;
        }

        /// <summary>
        /// How far toward the new rotation the shown one moves in a frame: an exponential average whose time
        /// constant does not depend on the frame rate. Pure.
        /// </summary>
        public static float Weight(float deltaTime, float timeConstant)
        {
            if (timeConstant <= 0f || deltaTime >= MaxSmoothedDeltaTime)
            {
                return 1f;
            }

            return deltaTime <= 0f ? 0f : 1f - Mathf.Exp(-deltaTime / timeConstant);
        }

        public void Watch(Transform[] bones)
        {
            _bones = bones ?? System.Array.Empty<Transform>();
            _shown = new Quaternion[_bones.Length];
            _started = false;
        }

        private void LateUpdate()
        {
            float weight = _started ? Weight(Time.deltaTime, TimeConstant) : 1f;
            _started = true;
            for (int i = 0; i < _bones.Length; i++)
            {
                Transform bone = _bones[i];
                if (bone == null)
                {
                    continue;
                }

                _shown[i] = weight >= 1f ? bone.localRotation : Quaternion.Slerp(_shown[i], bone.localRotation, weight);
                bone.localRotation = _shown[i];
            }
        }
    }
}
