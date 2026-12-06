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
        /// quarter. The sway relative to the part it hangs from lags by about this much.
        /// </summary>
        public const float DefaultTimeConstant = 0.07f;

        /// <summary>
        /// Seconds. How slowly the parts the swaying chains hang from move as physics sees them: physics swings the
        /// chains for the slow, large moves of the head and the hips, not for every small one tracking makes.
        /// </summary>
        public const float DefaultAnchorTimeConstant = 0.15f;

        /// <summary>Past this frame time the bones are taken as they are, as after a pause.</summary>
        private const float MaxSmoothedDeltaTime = 0.1f;

        private Transform[] _bones = System.Array.Empty<Transform>();
        private Quaternion[] _shown = System.Array.Empty<Quaternion>();
        private Quaternion[] _solved = System.Array.Empty<Quaternion>();
        private Quaternion[] _anchorSpace = System.Array.Empty<Quaternion>();
        private Transform[] _anchors = System.Array.Empty<Transform>();
        private Transform[] _filtered = System.Array.Empty<Transform>();
        private Quaternion[] _filteredRotation = System.Array.Empty<Quaternion>();
        private Vector3[] _filteredPosition = System.Array.Empty<Vector3>();
        private Quaternion[] _trueLocalRotation = System.Array.Empty<Quaternion>();
        private Vector3[] _trueLocalPosition = System.Array.Empty<Vector3>();
        private bool _started;
        private bool _anchorsStarted;
        private bool _anchorsMoved;

        /// <summary>Seconds; 0 turns the smoothing off.</summary>
        public float TimeConstant { get; set; } = DefaultTimeConstant;

        /// <summary>Seconds; 0 lets physics see the parts the chains hang from as they are.</summary>
        public float AnchorTimeConstant { get; set; } = DefaultAnchorTimeConstant;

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
            _anchorSpace = new Quaternion[_bones.Length];
            var swaying = new HashSet<Transform>(_bones);
            _anchors = _bones.Select(b => Anchor(b, swaying)).ToArray();
            _filtered = _anchors.Where(a => a != transform).Distinct().OrderBy(Depth).ToArray();
            _filteredRotation = new Quaternion[_filtered.Length];
            _filteredPosition = new Vector3[_filtered.Length];
            _trueLocalRotation = new Quaternion[_filtered.Length];
            _trueLocalPosition = new Vector3[_filtered.Length];
            _started = false;
            _anchorsStarted = false;
        }

        // Update runs after the application has posed the model and before every LateUpdate, so before the
        // reader samples the bones and steps physics.
        private void Update()
        {
            if (_started)
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].localRotation = _solved[i];
                }
            }

            ShowAnchorsToPhysics();
        }

        // Physics sees the parts the chains hang from moving slowly; LateUpdate puts them back where tracking put
        // them, and the chains hang from those as physics swung them from the slow ones.
        private void ShowAnchorsToPhysics()
        {
            float weight = _anchorsStarted ? Weight(Time.deltaTime, AnchorTimeConstant) : 1f;
            _anchorsStarted = true;
            Quaternion root = transform.rotation;
            Quaternion inverseRoot = Quaternion.Inverse(root);
            for (int i = 0; i < _filtered.Length; i++)
            {
                Transform anchor = _filtered[i];
                _trueLocalRotation[i] = anchor.localRotation;
                _trueLocalPosition[i] = anchor.localPosition;
                Quaternion rotation = inverseRoot * anchor.rotation;
                Vector3 position = transform.InverseTransformPoint(anchor.position);
                _filteredRotation[i] = weight >= 1f ? rotation : Quaternion.Slerp(_filteredRotation[i], rotation, weight);
                _filteredPosition[i] = weight >= 1f ? position : Vector3.Lerp(_filteredPosition[i], position, weight);
            }

            for (int i = 0; i < _filtered.Length; i++)
            {
                _filtered[i].SetPositionAndRotation(transform.TransformPoint(_filteredPosition[i]), root * _filteredRotation[i]);
            }

            _anchorsMoved = true;
        }

        private void PutAnchorsBack()
        {
            if (!_anchorsMoved)
            {
                return;
            }

            _anchorsMoved = false;
            for (int i = 0; i < _filtered.Length; i++)
            {
                _filtered[i].SetLocalPositionAndRotation(_trueLocalPosition[i], _trueLocalRotation[i]);
            }
        }

        // Each rotation is smoothed relative to the part of the body its chain hangs from (the nearest parent
        // physics does not move, such as the head for hair), not to its own parent nor to the model. Physics
        // turns a bone against its parent to keep it hanging, and smoothing that turn makes hair swing after
        // the head; smoothing relative to the model leaves a braid behind when the head turns.
        private void LateUpdate()
        {
            float weight = _started ? Weight(Time.deltaTime, TimeConstant) : 1f;
            _started = true;
            for (int i = 0; i < _bones.Length; i++)
            {
                _solved[i] = _bones[i].localRotation;
                _anchorSpace[i] = Quaternion.Inverse(_anchors[i].rotation) * _bones[i].rotation;
            }

            PutAnchorsBack();

            for (int i = 0; i < _bones.Length; i++)
            {
                _shown[i] = weight >= 1f ? _anchorSpace[i] : Quaternion.Slerp(_shown[i], _anchorSpace[i], weight);
                _bones[i].rotation = _anchors[i].rotation * _shown[i];
            }
        }

        /// <summary>The nearest parent of <paramref name="bone"/> that physics does not move.</summary>
        private Transform Anchor(Transform bone, HashSet<Transform> swaying)
        {
            Transform anchor = bone.parent;
            while (anchor != null && swaying.Contains(anchor))
            {
                anchor = anchor.parent;
            }

            return anchor != null ? anchor : transform;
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
