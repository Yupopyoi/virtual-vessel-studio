using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// One MMD model read from its zip: the objects the PMX reader built, the normalized skeleton, the
    /// expressions and gaze, and everything made for it. The reader's own runtime moves what MMD moves on
    /// top of the skeleton (bones that follow others, rigid bodies) after this applies the pose.
    /// Disposing destroys everything it made.
    /// </summary>
    internal sealed class MmdAvatarModel : IAvatarModel
    {
        private readonly GameObject _root;
        private readonly HumanoidRig _rig;
        private readonly MmdExpressions _expressions;
        private readonly BlendShapeFaceShapes _faceShapes;
        private readonly IReadOnlyList<Renderer> _renderers;
        private readonly List<Object> _created;

        public MmdAvatarModel(
            GameObject root, HumanoidRig rig, MmdExpressions expressions, BlendShapeFaceShapes faceShapes, IReadOnlyList<Renderer> renderers, AvatarModelInfo info, List<Object> created)
        {
            _root = root != null ? root : throw new ArgumentNullException(nameof(root));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
            _expressions = expressions ?? throw new ArgumentNullException(nameof(expressions));
            _faceShapes = faceShapes;
            _renderers = renderers ?? Array.Empty<Renderer>();
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _created = created ?? new List<Object>();

            // Measured in the T pose, before anything poses it (avatar detailed design 7.6).
            _rig.ResetPose();
            _rig.Apply();
            BodyShape = AvatarBodyMeasure.Measure(root.transform, rig.BoneTransform, rig.BoneTransform);
        }

        public Transform Root => _root != null ? _root.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions => _expressions;

        public IAvatarFaceShapes FaceShapes => _faceShapes;

        public AvatarBodyShape BodyShape { get; }

        public AvatarModelInfo Info { get; }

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

            _expressions.ApplyLook(_rig);
            _rig.Apply();
            _expressions.Apply();
            _faceShapes?.Apply();
        }

        public void Dispose()
        {
            // Destroying the root stops the reader's runtime, which frees its native physics as it is disabled.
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
