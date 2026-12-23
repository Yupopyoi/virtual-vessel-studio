using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF;
using UniGLTF.SpringBoneJobs.Blittables;
using UnityEngine;
using UniVRM10;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Vrm
{
    /// <summary>
    /// One VRM avatar built by UniVRM. UniVRM's own per-frame update is turned off so that
    /// <see cref="Apply"/> runs it after the pose is set and secondary motion follows the pose
    /// (avatar detailed design 8.3).
    /// </summary>
    internal sealed class VrmAvatarModel : IAvatarModel, IAvatarSway
    {
        // UniVRM builds its combined spring buffer over the first frames after loading; a tuning set before
        // it exists is lost, so it is written again for this many frames.
        private const int TuningFrames = 3;

        private readonly Vrm10Instance _instance;
        private readonly RuntimeGltfInstance _gltf;
        private readonly VrmAvatarRig _rig;
        private readonly BlendShapeFaceShapes _faceShapes;
        // Each moving joint with the part its spring belongs to; a joint in two springs keeps the first.
        private readonly (VRM10SpringBoneJoint Joint, string Part)[] _joints;

        // Each joint that has a tail (every one but a spring's last), with its part, its rest pose under its
        // parent, and the direction to its tail in its own space, for widening its swing (SwayWidening).
        private readonly (VRM10SpringBoneJoint Joint, string Part, Quaternion RestLocal, Vector3 Axis)[] _heads;

        // The heads whose swing the user's tuning widens, by index into _heads, with their tuned values.
        private (int Index, float Gain, float Stiffness, float Gravity, Vector3 GravityDir)[] _widened = Array.Empty<(int, float, float, float, Vector3)>();

        // Whether the springs move in Apply (UniVRM's standalone runtime, outside play) rather than later in
        // UniVRM's service, after which VrmSwayWidener widens them.
        private readonly bool _springsInApply;

        // Where the springs left each joint widened for the frame shown, put back before they run again, and
        // whether the springs have moved since Apply did that.
        private readonly List<(Transform Joint, Quaternion Local)> _springsLeft = new List<(Transform, Quaternion)>();
        private bool _widenPending;
        private SwayTuning _sway = new SwayTuning();
        private int _swayFrames;

        public VrmAvatarModel(Vrm10Instance instance, AvatarModelInfo info)
        {
            _instance = instance != null ? instance : throw new ArgumentNullException(nameof(instance));
            _gltf = instance.GetComponent<RuntimeGltfInstance>();
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _instance.UpdateType = Vrm10Instance.UpdateTypes.None;
            _instance.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
            Vrm10Runtime runtime = _instance.Runtime;
            _rig = new VrmAvatarRig(runtime.ControlRig, _instance.transform);
            Expressions = new VrmAvatarExpressions(runtime, _instance.Vrm != null ? _instance.Vrm.LookAt : null);
            var faceShapes = new BlendShapeFaceShapes(_instance.GetComponentsInChildren<SkinnedMeshRenderer>(true));
            _faceShapes = faceShapes.Names.Count > 0 ? faceShapes : null;
            var springs = _instance.SpringBone != null
                ? _instance.SpringBone.Springs.Select(s => s.Joints.Where(j => j != null).ToArray()).Where(j => j.Length > 0).ToArray()
                : Array.Empty<VRM10SpringBoneJoint[]>();
            _joints = springs
                .SelectMany(joints => joints.Select(j => (Joint: j, Part: global::VirtualVessel.Avatar.SwayParts.KeyOf(joints[0].name))))
                .GroupBy(j => j.Joint)
                .Select(g => g.First())
                .ToArray();
            SwayParts = global::VirtualVessel.Avatar.SwayParts.Of(springs.Select(joints => joints[0].name));
            _heads = springs
                .SelectMany(joints => joints.Take(joints.Length - 1).Select((j, i) => (
                    Joint: j,
                    Part: global::VirtualVessel.Avatar.SwayParts.KeyOf(joints[0].name),
                    RestLocal: j.transform.localRotation,
                    Axis: Quaternion.Inverse(j.transform.rotation) * (joints[i + 1].transform.position - j.transform.position))))
                .GroupBy(h => h.Joint)
                .Select(g => g.First())
                .ToArray();
            _springsInApply = runtime.SpringBone is Vrm10FastSpringboneRuntimeStandalone;
            if (!_springsInApply && _heads.Length > 0)
            {
                _instance.gameObject.AddComponent<VrmSwayWidener>().Drive(this);
            }

            // Before anything poses it, while the meshes and the rig are in the reference pose.
            BodyShape = MeasureBody();
        }

        public Transform Root => _instance != null ? _instance.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions { get; }

        public IAvatarFaceShapes FaceShapes => _faceShapes;

        public AvatarBodyShape BodyShape { get; }

        public AvatarModelInfo Info { get; }

        /// <summary>
        /// One of the model's own bones, for tests. UniVRM points the Animator at its control rig, so the
        /// Animator's bones are the rig's, which UniVRM copies onto these before gaze moves the eyes.
        /// </summary>
        internal Transform ModelBone(HumanBodyBones bone)
        {
            return _instance != null ? _instance.Humanoid.GetBoneTransform(bone) : null;
        }

        /// <summary>Measures the body as it is now; right after loading, the reference pose. Also timed by tests.</summary>
        internal AvatarBodyShape MeasureBody()
        {
            Vrm10RuntimeControlRig rig = _instance.Runtime.ControlRig;
            var swaying = new HashSet<Transform>(_joints.Select(j => j.Joint.transform));
            return rig == null ? null : AvatarBodyMeasure.Measure(_instance.transform, bone => rig.GetBoneTransform((HumanBodyBones)bone), bone => _instance.Humanoid.GetBoneTransform((HumanBodyBones)bone), sways: swaying.Contains);
        }

        public void SetVisible(bool visible)
        {
            if (_gltf == null)
            {
                return;
            }

            foreach (Renderer renderer in _gltf.VisibleRenderers)
            {
                renderer.enabled = visible;
            }
        }

        public void Apply()
        {
            if (_instance == null)
            {
                return;
            }

            SwayWidening.Restore(_springsLeft);
            _rig.Apply();
            _instance.Runtime.Process();
            if (_swayFrames > 0)
            {
                _swayFrames--;
                foreach ((VRM10SpringBoneJoint joint, string part) in _joints)
                {
                    _instance.Runtime.SpringBone.SetJointLevel(joint.transform, SpringBoneChains.Tuned(joint.Blittable, _sway.For(part)));
                }
            }

            _widenPending = true;
            if (_springsInApply)
            {
                WidenSway();
            }

            // After UniVRM, which sets the shapes its expressions use, so the face parts win.
            _faceShapes?.Apply();
        }

        /// <summary>
        /// Widens the swing the user's tuning asks for, right after the springs have moved the joints; once
        /// for each <see cref="Apply"/>, which first puts the joints back where the springs left them.
        /// </summary>
        internal void WidenSway()
        {
            if (_instance == null || !_widenPending)
            {
                return;
            }

            _widenPending = false;

            // In spring order, each joint after its parent: a joint lower down rests under its widened parent.
            foreach ((int index, float gain, float stiffness, float gravity, Vector3 gravityDir) in _widened)
            {
                SwayWidening.Widen(_heads[index].Joint.transform, _heads[index].RestLocal, _heads[index].Axis, stiffness, gravity, gravityDir, gain, _springsLeft);
            }
        }

        public bool HasSway => _joints.Length > 0;

        public IReadOnlyList<string> SwayParts { get; }

        public void SetSway(SwayTuning tuning)
        {
            _sway = SwayTuning.Normalized(tuning);
            _swayFrames = TuningFrames;
            _widened = SpringBoneChains.Widened(_heads.Select(h => (h.Joint.transform, h.Joint.Blittable, h.Part)).ToArray(), _sway);
        }

        public void Dispose()
        {
            // Destroying the root lets RuntimeGltfInstance destroy the meshes, textures, and materials it made.
            if (_gltf != null)
            {
                _gltf.Dispose();
            }
            else if (_instance != null)
            {
                UnityObjectDestroyer.DestroyRuntimeOrEditor(_instance.gameObject);
            }
        }
    }
}
