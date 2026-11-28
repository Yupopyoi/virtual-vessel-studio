using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// One VRChat avatar built from its package (VRChat avatar import detailed design 8.2): the model's
    /// objects, its normalized skeleton, and the materials and textures made for it. Expressions, gaze, and
    /// secondary motion come in later steps (18). Disposing destroys everything it made.
    /// </summary>
    internal sealed class VrchatAvatarModel : IAvatarModel
    {
        private readonly FbxSceneObjects _objects;
        private readonly HumanoidRig _rig;
        private readonly List<Object> _created;

        // Renderers the prefab leaves on; SetVisible never turns on one the prefab turned off.
        private readonly List<Renderer> _shown = new List<Renderer>();

        public VrchatAvatarModel(FbxSceneObjects objects, HumanoidRig rig, AvatarModelInfo info, List<Object> created)
        {
            _objects = objects ?? throw new ArgumentNullException(nameof(objects));
            _rig = rig ?? throw new ArgumentNullException(nameof(rig));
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

        public IAvatarExpressions Expressions { get; } = new NoExpressions();

        public IAvatarFaceShapes FaceShapes => null;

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
            if (_objects.Root != null)
            {
                _rig.Apply();
            }
        }

        public void Dispose()
        {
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

        /// <summary>No expressions until step 3 reads the visemes, blinks, and gaze.</summary>
        private sealed class NoExpressions : IAvatarExpressions
        {
            public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

            public bool Has(AvatarExpression expression)
            {
                return false;
            }

            public void SetWeight(AvatarExpression expression, float weight)
            {
            }

            public void SetLook(float yaw, float pitch)
            {
            }
        }
    }
}
