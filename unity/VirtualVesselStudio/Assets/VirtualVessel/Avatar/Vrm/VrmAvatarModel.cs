using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF;
using UniGLTF.SpringBoneJobs.Blittables;
using UnityEngine;
using UniVRM10;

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

            _rig.Apply();
            _instance.Runtime.Process();
            if (_swayFrames > 0)
            {
                _swayFrames--;
                foreach ((VRM10SpringBoneJoint joint, string part) in _joints)
                {
                    _instance.Runtime.SpringBone.SetJointLevel(joint.transform, Tuned(joint.Blittable, _sway.For(part)));
                }
            }

            // After UniVRM, which sets the shapes its expressions use, so the face parts win.
            _faceShapes?.Apply();
        }

        public bool HasSway => _joints.Length > 0;

        public IReadOnlyList<string> SwayParts { get; }

        public void SetSway(SwayTuning tuning)
        {
            _sway = SwayTuning.Normalized(tuning);
            _swayFrames = TuningFrames;
        }

        /// <summary>
        /// A joint's values as its VRM file gives them, changed by the user's tuning; the angle limits and
        /// radius stay. The same as the VRChat avatar's (the math is <see cref="SwayTuning.Apply"/>). Pure.
        /// </summary>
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
