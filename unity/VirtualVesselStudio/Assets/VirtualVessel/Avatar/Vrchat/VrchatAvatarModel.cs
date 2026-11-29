using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// One VRChat avatar built from its package (VRChat avatar import detailed design 8.2): the model's
    /// objects, its normalized skeleton, its expressions and gaze, and the materials and textures made for
    /// it, and its secondary motion. Disposing destroys everything it made.
    /// </summary>
    internal sealed class VrchatAvatarModel : IAvatarModel
    {
        private readonly FbxSceneObjects _objects;
        private readonly HumanoidRig _rig;
        private readonly VrchatAvatarExpressions _expressions;
        private readonly BlendShapeFaceShapes _faceShapes;
        private readonly VrchatSpringBones _springs;
        private readonly List<Object> _created;

        // Renderers the prefab leaves on; SetVisible never turns on one the prefab turned off.
        private readonly List<Renderer> _shown = new List<Renderer>();

        /// <param name="faceShapes">The model's face shapes by name; null when it has none.</param>
        public VrchatAvatarModel(
            FbxSceneObjects objects,
            HumanoidRig rig,
            VrchatAvatarExpressions expressions,
            BlendShapeFaceShapes faceShapes,
            VrchatSpringBones springs,
            AvatarModelInfo info,
            List<Object> created)
        {
            _objects = objects ?? throw new ArgumentNullException(nameof(objects));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
            _expressions = expressions ?? throw new ArgumentNullException(nameof(expressions));
            _faceShapes = faceShapes;
            _springs = springs ?? throw new ArgumentNullException(nameof(springs));
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _created = created ?? new List<Object>();
            foreach (Renderer renderer in objects.Root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled)
                {
                    _shown.Add(renderer);
                }
            }
        }

        public Transform Root => _objects.Root != null ? _objects.Root.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions => _expressions;

        public IAvatarFaceShapes FaceShapes => _faceShapes;

        /// <summary>Not measured yet; the arms move as tracked (avatar detailed design 7.6).</summary>
        public AvatarBodyShape BodyShape => null;

        public AvatarModelInfo Info { get; }

        public void SetVisible(bool visible)
        {
            foreach (Renderer renderer in _shown)
            {
                if (renderer != null)
                {
                    renderer.enabled = visible;
                }
            }
        }

        public void Apply()
        {
            // The pose first, then the face on it, then secondary motion on the posed bones; the face shapes set
            // part by part win over the expressions (avatar detailed design 8.3).
            if (_objects.Root != null)
            {
                _rig.Apply();
                _expressions.Apply();
                _faceShapes?.Apply();
                _springs.Process(Time.deltaTime);
            }
        }

        /// <summary>For diagnostics and tests: the secondary motion.</summary>
        internal VrchatSpringBones Springs => _springs;

        public void Dispose()
        {
            // The jobs read the bones; they stop before the objects go.
            _springs.Dispose();
            _objects.Dispose();
            foreach (Object o in _created)
            {
                if (o != null)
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

            _created.Clear();
        }
    }
}
