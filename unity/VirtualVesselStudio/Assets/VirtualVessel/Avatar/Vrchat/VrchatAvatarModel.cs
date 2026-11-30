using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// What moves a VRChat avatar on top of its skeleton, in the order of a frame (avatar detailed design 8.3):
    /// the expressions and gaze, the face shapes by name (null when the model has none), the constraints, and
    /// secondary motion.
    /// </summary>
    internal sealed class VrchatAvatarMotion
    {
        public VrchatAvatarMotion(VrchatAvatarExpressions expressions, BlendShapeFaceShapes faceShapes, VrchatConstraints constraints, VrchatSpringBones springs)
        {
            Expressions = expressions ?? throw new ArgumentNullException(nameof(expressions));
            FaceShapes = faceShapes;
            Constraints = constraints ?? throw new ArgumentNullException(nameof(constraints));
            Springs = springs ?? throw new ArgumentNullException(nameof(springs));
        }

        public VrchatAvatarExpressions Expressions { get; }

        public BlendShapeFaceShapes FaceShapes { get; }

        public VrchatConstraints Constraints { get; }

        public VrchatSpringBones Springs { get; }
    }

    /// <summary>
    /// One VRChat avatar built from its package (VRChat avatar import detailed design 8.2): the model's
    /// objects, its normalized skeleton, its expressions and gaze, and the materials and textures made for
    /// it, and its secondary motion. Disposing destroys everything it made.
    /// </summary>
    internal sealed class VrchatAvatarModel : IAvatarModel, IAvatarSway
    {
        private readonly FbxSceneObjects _objects;
        private readonly HumanoidRig _rig;
        private readonly VrchatAvatarMotion _motion;
        private readonly List<Object> _created;

        // Renderers the prefab leaves on; SetVisible never turns on one the prefab turned off.
        private readonly List<Renderer> _shown = new List<Renderer>();

        public VrchatAvatarModel(FbxSceneObjects objects, HumanoidRig rig, VrchatAvatarMotion motion, AvatarModelInfo info, List<Object> created)
        {
            _objects = objects ?? throw new ArgumentNullException(nameof(objects));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
            _motion = motion ?? throw new ArgumentNullException(nameof(motion));
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _created = created ?? new List<Object>();
            foreach (Renderer renderer in objects.Root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled)
                {
                    _shown.Add(renderer);
                }
            }

            // Before anything poses or hides it: the loader hands it over in the T pose, as the prefab shows it.
            // Only what the prefab shows counts; an outfit it hides would make the body look wider than it is.
            BodyShape = AvatarBodyMeasure.Measure(
                objects.Root.transform, rig.BoneTransform, rig.BoneTransform, renderer => renderer.enabled && renderer.gameObject.activeInHierarchy);
        }

        public Transform Root => _objects.Root != null ? _objects.Root.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions => _motion.Expressions;

        public IAvatarFaceShapes FaceShapes => _motion.FaceShapes;

        /// <summary>Measured when built, in the T pose (avatar detailed design 7.6); null when it could not be.</summary>
        public AvatarBodyShape BodyShape { get; }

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
            // The pose first, then the face on it, then the constraints and secondary motion on the posed bones;
            // the face shapes set part by part win over the expressions (avatar detailed design 8.3).
            if (_objects.Root != null)
            {
                _rig.Apply();
                _motion.Expressions.Apply();
                _motion.FaceShapes?.Apply();
                _motion.Constraints.Apply();
                _motion.Springs.Process(Time.deltaTime);
            }
        }

        public bool HasSway => _motion.Springs.HasSway;

        public void SetSway(SwayTuning tuning)
        {
            _motion.Springs.SetSway(tuning);
        }

        /// <summary>For diagnostics and tests: the secondary motion.</summary>
        internal VrchatSpringBones Springs => _motion.Springs;

        /// <summary>For diagnostics and tests: the constraints.</summary>
        internal VrchatConstraints Constraints => _motion.Constraints;

        public void Dispose()
        {
            // The jobs read the bones; they stop before the objects go.
            _motion.Springs.Dispose();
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
