using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Avatar.SpringBones;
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
        public VrchatAvatarMotion(
            VrchatAvatarExpressions expressions, BlendShapeFaceShapes faceShapes, VrchatConstraints constraints, SpringBoneChains springs, OutfitShapeSyncs outfitShapes = null)
        {
            Expressions = expressions ?? throw new ArgumentNullException(nameof(expressions));
            FaceShapes = faceShapes;
            Constraints = constraints ?? throw new ArgumentNullException(nameof(constraints));
            Springs = springs ?? throw new ArgumentNullException(nameof(springs));
            OutfitShapes = outfitShapes ?? OutfitShapeSyncs.None;
        }

        public VrchatAvatarExpressions Expressions { get; }

        public BlendShapeFaceShapes FaceShapes { get; }

        public VrchatConstraints Constraints { get; }

        public SpringBoneChains Springs { get; }

        /// <summary>The face shapes worn outfits follow (avatar outfits detailed design 6.3).</summary>
        public OutfitShapeSyncs OutfitShapes { get; }
    }

    /// <summary>
    /// One VRChat avatar built from its package (VRChat avatar import detailed design 8.2): the model's
    /// objects, its normalized skeleton, its expressions and gaze, and the materials and textures made for
    /// it, and its secondary motion. Disposing destroys everything it made.
    /// </summary>
    internal sealed class VrchatAvatarModel : IAvatarModel, IAvatarSway, IAvatarAppearance, IAvatarOutfits
    {
        private readonly FbxSceneObjects _objects;
        private readonly HumanoidRig _rig;
        private readonly VrchatAvatarMotion _motion;
        private readonly VrchatAppearance _appearance;
        private readonly List<Object> _created;

        public VrchatAvatarModel(
            FbxSceneObjects objects,
            HumanoidRig rig,
            VrchatAvatarMotion motion,
            VrchatAppearance appearance,
            AvatarModelInfo info,
            List<Object> created,
            IReadOnlyList<OutfitLoadState> outfits = null)
        {
            Outfits = outfits ?? Array.Empty<OutfitLoadState>();
            _appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));
            _objects = objects ?? throw new ArgumentNullException(nameof(objects));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
            _motion = motion ?? throw new ArgumentNullException(nameof(motion));
            Info = info ?? throw new ArgumentNullException(nameof(info));
            _created = created ?? new List<Object>();

            // Before anything poses or hides it: the loader hands it over in the T pose, as the prefab shows it.
            // Only what the prefab shows counts; an outfit it hides would make the body look wider than it is.
            BodyShape = AvatarBodyMeasure.Measure(
                objects.Root.transform, rig.BoneTransform, rig.BoneTransform, renderer => renderer.enabled && renderer.gameObject.activeInHierarchy, motion.Springs.Moves);
        }

        public Transform Root => _objects.Root != null ? _objects.Root.transform : null;

        public IAvatarRig Rig => _rig;

        public IAvatarExpressions Expressions => _motion.Expressions;

        public IAvatarFaceShapes FaceShapes => _motion.FaceShapes;

        /// <summary>Measured when built, in the T pose (avatar detailed design 7.6); null when it could not be.</summary>
        public AvatarBodyShape BodyShape { get; }

        public AvatarModelInfo Info { get; }

        /// <summary>How each worn outfit went (avatar outfits detailed design 12).</summary>
        public IReadOnlyList<OutfitLoadState> Outfits { get; }

        /// <summary>Shows or hides the avatar; each mesh shows as the prefab or the user chose.</summary>
        public void SetVisible(bool visible)
        {
            _appearance.SetVisible(visible);
        }

        public IReadOnlyList<AvatarMaterialState> Materials => _appearance.Materials;

        public IReadOnlyList<AvatarMeshState> Meshes => _appearance.Meshes;

        public void SetMaterial(string key, MaterialLookOverride change)
        {
            _appearance.SetMaterial(key, change);
        }

        public void SetMeshShown(string path, bool shown)
        {
            _appearance.SetMeshShown(path, shown);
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
                _motion.OutfitShapes.Apply();
                _motion.Constraints.Apply();
                _motion.Springs.Process(Time.deltaTime);
            }
        }

        public bool HasSway => _motion.Springs.HasSway;

        public IReadOnlyList<string> SwayParts => _motion.Springs.Parts;

        public void SetSway(SwayTuning tuning)
        {
            _motion.Springs.SetSway(tuning);
        }

        /// <summary>For diagnostics and tests: the secondary motion.</summary>
        internal SpringBoneChains Springs => _motion.Springs;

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
