using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// One MMD model read from its zip: the objects the PMX reader built, the normalized skeleton, the
    /// expressions and gaze, the swaying parts, and everything made for it. The reader's own runtime moves
    /// the bones that follow others (inherited rotation, IK) after this applies the pose, and then the
    /// swaying parts run as SpringBones (<see cref="MmdSpringBones"/>, <see cref="SpringBoneChains"/>). Disposing destroys everything it made.
    /// </summary>
    internal sealed class MmdAvatarModel : IAvatarModel, IAvatarSway
    {
        private readonly GameObject _root;
        private readonly HumanoidRig _rig;
        private readonly MmdExpressions _expressions;
        private readonly BlendShapeFaceShapes _faceShapes;
        private readonly SpringBoneChains _springs;
        private readonly IReadOnlyList<Renderer> _renderers;
        private readonly List<Object> _created;

        public MmdAvatarModel(
            GameObject root, HumanoidRig rig, MmdExpressions expressions, BlendShapeFaceShapes faceShapes, SpringBoneChains springs, IReadOnlyList<Renderer> renderers, AvatarModelInfo info, List<Object> created)
        {
            _root = root != null ? root : throw new ArgumentNullException(nameof(root));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
            _expressions = expressions ?? throw new ArgumentNullException(nameof(expressions));
            _faceShapes = faceShapes;
            _springs = springs ?? throw new ArgumentNullException(nameof(springs));
            _renderers = renderers ?? Array.Empty<Renderer>();
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _created = created ?? new List<Object>();

            // Measured in the T pose, before anything poses it (avatar detailed design 7.6).
            _rig.ResetPose();
            _rig.Apply();
            BodyShape = AvatarBodyMeasure.Measure(root.transform, rig.BoneTransform, rig.BoneTransform, sways: _springs.Moves);
        }

        public Transform Root => _root != null ? _root.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions => _expressions;

        public IAvatarFaceShapes FaceShapes => _faceShapes;

        public AvatarBodyShape BodyShape { get; }

        public AvatarModelInfo Info { get; }

        public bool HasSway => _springs.HasSway;

        public IReadOnlyList<string> SwayParts => _springs.Parts;

        /// <summary>For diagnostics and tests: the swaying parts.</summary>
        internal SpringBoneChains Springs => _springs;

        public void SetSway(SwayTuning tuning)
        {
            _springs.SetSway(tuning);
        }

        public void SetVisible(bool visible)
        {
            foreach (Renderer renderer in _renderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = visible;
                }
            }
        }

        public void Apply()
        {
            if (_root == null)
            {
                return;
            }

            _rig.Apply();
            _expressions.ApplyLook();
            _expressions.Apply();
            _faceShapes?.Apply();
        }

        public void Dispose()
        {
            // The jobs read the bones; they stop before the objects go. Destroying the root stops the reader's
            // runtime, which frees its native physics as it is disabled.
            _springs.Dispose();
            if (_root != null)
            {
                Destroy(_root);
            }

            foreach (Object o in _created)
            {
                if (o != null)
                {
                    Destroy(o);
                }
            }

            _created.Clear();
        }

        internal static void Destroy(Object o)
        {
            if (UnityEngine.Application.isPlaying)
            {
                Object.Destroy(o);
            }
            else
            {
                Object.DestroyImmediate(o);
            }
        }
    }
}
