using System.Collections.Generic;
using System.Linq;
using UMT;
using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Smooths the bones the rigid bodies move, after the PMX reader's runtime has written them (its order is
    /// 10000). Some models' cloth never settles under the reader's solver: it shakes by a few millimeters
    /// every step, or two pieces of it touch and part again several times a second. A short time constant
    /// takes out most of that while the sway keeps its shape. Only what is shown changes: the reader samples
    /// every bone at the start of its update, so the rotations it solved are put back before then; otherwise
    /// the smoothed pose would feed into the next step.
    /// </summary>
    [DefaultExecutionOrder(10001)]
    internal sealed class MmdSwaySmoothing : MonoBehaviour
    {
        /// <summary>
        /// Seconds. Measured with a recorded tracking session on a model whose coat never settles (MMD model
        /// import decisions): 70 ms cut the coat's worst piece to about a seventh, where 35 ms cut it to a
        /// quarter; at 120 ms hair swung after the head more than without smoothing. The sway lags by about
        /// this much.
        /// </summary>
        public const float DefaultTimeConstant = 0.07f;

        /// <summary>Past this frame time the bones are taken as they are, as after a pause.</summary>
        private const float MaxSmoothedDeltaTime = 0.1f;

        private Transform[] _bones = System.Array.Empty<Transform>();
        private Quaternion[] _shown = System.Array.Empty<Quaternion>();
        private Quaternion[] _solved = System.Array.Empty<Quaternion>();
        private Quaternion[] _rootSpace = System.Array.Empty<Quaternion>();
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

        /// <param name="bones">The bones physics moves; they are smoothed parents first.</param>
        public void Watch(Transform[] bones)
        {
            _bones = (bones ?? System.Array.Empty<Transform>()).Where(b => b != null).OrderBy(Depth).ToArray();
            _shown = new Quaternion[_bones.Length];
            _solved = new Quaternion[_bones.Length];
            _rootSpace = new Quaternion[_bones.Length];
            _started = false;
        }

        // Update runs before every LateUpdate, so before the reader samples the bones.
        private void Update()
        {
            if (!_started)
            {
                return;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _solved[i];
            }
        }

        // The rotations are smoothed relative to the model, not to each bone's parent: physics turns a bone
        // against its parent to keep it hanging as the parent moves, and smoothing that turn would make hair
        // swing after the head.
        private void LateUpdate()
        {
            float weight = _started ? Weight(Time.deltaTime, TimeConstant) : 1f;
            _started = true;
            Quaternion toRoot = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < _bones.Length; i++)
            {
                _solved[i] = _bones[i].localRotation;
                _rootSpace[i] = toRoot * _bones[i].rotation;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                _shown[i] = weight >= 1f ? _rootSpace[i] : Quaternion.Slerp(_shown[i], _rootSpace[i], weight);
                _bones[i].rotation = transform.rotation * _shown[i];
            }
        }

        private static int Depth(Transform bone)
        {
            int depth = 0;
            for (Transform t = bone.parent; t != null; t = t.parent)
            {
                depth++;
            }

            return depth;
        }
    }
}
