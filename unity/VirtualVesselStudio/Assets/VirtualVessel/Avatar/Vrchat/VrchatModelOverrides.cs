using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>A model property a prefab may change, of the ones the loader applies (detailed design 8.2).</summary>
    public enum ModelProperty
    {
        Unsupported,
        Name,
        Active,
        PositionX,
        PositionY,
        PositionZ,
        RotationX,
        RotationY,
        RotationZ,
        RotationW,
        ScaleX,
        ScaleY,
        ScaleZ,
        Enabled,
        BlendShapeWeight,
        Material,
    }

    /// <summary>What applying a prefab's changes did, for the report and the look.</summary>
    public sealed class ModelOverrideResult
    {
        public ModelOverrideResult(int applied, int unsupported, IReadOnlyList<ModelModification> missing, IReadOnlyDictionary<(Renderer, int), UnityObjectRef> materials)
        {
            Applied = applied;
            Unsupported = unsupported;
            Missing = missing;
            Materials = materials;
        }

        public int Applied { get; }

        /// <summary>Changes to properties the loader does not use, or with values it cannot apply.</summary>
        public int Unsupported { get; }

        /// <summary>Changes to objects the built model does not have: a sign that its file IDs differ from Unity's.</summary>
        public IReadOnlyList<ModelModification> Missing { get; }

        /// <summary>The material a prefab puts in a renderer's slot.</summary>
        public IReadOnlyDictionary<(Renderer, int), UnityObjectRef> Materials { get; }
    }

    /// <summary>
    /// Applies a prefab's changes (<see cref="PrefabModifications"/>) to a model built by
    /// <see cref="FbxSceneLoader"/>: names, which objects are shown, transforms, renderers, blend shape
    /// weights, and materials (VRChat avatar import detailed design 8.2). Objects are found by the file IDs
    /// Unity gives them (6.4), computed from the built tree. Changes that cannot be applied are skipped, as
    /// Unity does. Main thread.
    /// </summary>
    public static class VrchatModelOverrides
    {
        public static ModelOverrideResult Apply(IReadOnlyList<ModelModification> modifications, FbxSceneObjects model)
        {
            if (modifications == null || model == null)
            {
                throw new ArgumentNullException(modifications == null ? nameof(modifications) : nameof(model));
            }

            Dictionary<long, Component> objects = ObjectsById(model);
            var transforms = new Dictionary<Transform, (Vector3 Position, Quaternion Rotation, Vector3 Scale)>();
            var active = new Dictionary<GameObject, bool>();
            var materials = new Dictionary<(Renderer, int), UnityObjectRef>();
            var missing = new List<ModelModification>();
            int applied = 0;
            int unsupported = 0;
            foreach (ModelModification change in modifications)
            {
                if (!objects.TryGetValue(change.FileId, out Component target))
                {
                    missing.Add(change);
                    continue;
                }

                ModelProperty property = Parse(change.PropertyPath, out int index);
                if (property != ModelProperty.Unsupported && Apply(change, property, index, target, transforms, active, materials))
                {
                    applied++;
                }
                else
                {
                    unsupported++;
                }
            }

            foreach (KeyValuePair<Transform, (Vector3 Position, Quaternion Rotation, Vector3 Scale)> t in transforms)
            {
                t.Key.localPosition = t.Value.Position;
                t.Key.localRotation = Normalized(t.Value.Rotation);
                t.Key.localScale = t.Value.Scale;
            }

            foreach (KeyValuePair<GameObject, bool> a in active)
            {
                a.Key.SetActive(a.Value);
            }

            return new ModelOverrideResult(applied, unsupported, missing, materials);
        }

        /// <summary>The property a path names, and the array index for blend shape weights and materials. Pure.</summary>
        public static ModelProperty Parse(string propertyPath, out int index)
        {
            index = -1;
            switch (propertyPath)
            {
                case "m_Name": return ModelProperty.Name;
                case "m_IsActive": return ModelProperty.Active;
                case "m_LocalPosition.x": return ModelProperty.PositionX;
                case "m_LocalPosition.y": return ModelProperty.PositionY;
                case "m_LocalPosition.z": return ModelProperty.PositionZ;
                case "m_LocalRotation.x": return ModelProperty.RotationX;
                case "m_LocalRotation.y": return ModelProperty.RotationY;
                case "m_LocalRotation.z": return ModelProperty.RotationZ;
                case "m_LocalRotation.w": return ModelProperty.RotationW;
                case "m_LocalScale.x": return ModelProperty.ScaleX;
                case "m_LocalScale.y": return ModelProperty.ScaleY;
                case "m_LocalScale.z": return ModelProperty.ScaleZ;
                case "m_Enabled": return ModelProperty.Enabled;
            }

            if (TryIndex(propertyPath, "m_BlendShapeWeights.Array.data[", out index))
            {
                return ModelProperty.BlendShapeWeight;
            }

            if (TryIndex(propertyPath, "m_Materials.Array.data[", out index))
            {
                return ModelProperty.Material;
            }

            index = -1;
            return ModelProperty.Unsupported;
        }

        /// <summary>
        /// The model's objects by file ID: each node's GameObject, Transform, and renderer components, the
        /// root (the FBX file itself) included. The names are the built objects' (Unity's) names.
        /// </summary>
        internal static Dictionary<long, Component> ObjectsById(FbxSceneObjects model)
        {
            var result = new Dictionary<long, Component>();
            Add(result, model.Root.transform, Array.Empty<string>());

            // Unity puts an Animator on the root; the loader has none, so changes to it count as not used.
            result[UnityFileId.FromKey(UnityFileId.ComponentKey(Array.Empty<string>(), "Animator"))] = model.Root.transform;
            var path = new List<string>();
            foreach (Transform node in model.Nodes)
            {
                path.Clear();
                for (Transform t = node; t != null && t != model.Root.transform; t = t.parent)
                {
                    path.Insert(0, t.name);
                }

                Add(result, node, path);
            }

            return result;
        }

        private static void Add(Dictionary<long, Component> result, Transform node, IReadOnlyList<string> path)
        {
            result[UnityFileId.FromKey(UnityFileId.GameObjectKey(path))] = node;
            result[UnityFileId.FromKey(UnityFileId.ComponentKey(path, "Transform"))] = node;
            foreach (Component component in node.GetComponents<Component>())
            {
                if (component is SkinnedMeshRenderer || component is MeshRenderer || component is MeshFilter)
                {
                    result[UnityFileId.FromKey(UnityFileId.ComponentKey(path, component.GetType().Name))] = component;
                }
            }
        }

        private static bool Apply(
            ModelModification change, ModelProperty property, int index, Component target,
            Dictionary<Transform, (Vector3 Position, Quaternion Rotation, Vector3 Scale)> transforms,
            Dictionary<GameObject, bool> active, Dictionary<(Renderer, int), UnityObjectRef> materials)
        {
            switch (property)
            {
                case ModelProperty.Name:
                    target.gameObject.name = change.Value;
                    return true;
                case ModelProperty.Active:
                    active[target.gameObject] = change.Value != "0";
                    return true;
                case ModelProperty.Enabled:
                    if (target is Renderer renderer)
                    {
                        renderer.enabled = change.Value != "0";
                        return true;
                    }

                    return false;
                case ModelProperty.BlendShapeWeight:
                    if (target is SkinnedMeshRenderer skinned && skinned.sharedMesh != null && index < skinned.sharedMesh.blendShapeCount
                        && TryFloat(change.Value, out float weight))
                    {
                        skinned.SetBlendShapeWeight(index, weight);
                        return true;
                    }

                    return false;
                case ModelProperty.Material:
                    if (target is Renderer slotted && index < slotted.sharedMaterials.Length)
                    {
                        materials[(slotted, index)] = change.ObjectReference;
                        return true;
                    }

                    return false;
            }

            if (!(target is Transform transform) || !TryFloat(change.Value, out float value))
            {
                return false;
            }

            if (!transforms.TryGetValue(transform, out (Vector3 Position, Quaternion Rotation, Vector3 Scale) local))
            {
                local = (transform.localPosition, transform.localRotation, transform.localScale);
            }

            switch (property)
            {
                case ModelProperty.PositionX: local.Position.x = value; break;
                case ModelProperty.PositionY: local.Position.y = value; break;
                case ModelProperty.PositionZ: local.Position.z = value; break;
                case ModelProperty.RotationX: local.Rotation.x = value; break;
                case ModelProperty.RotationY: local.Rotation.y = value; break;
                case ModelProperty.RotationZ: local.Rotation.z = value; break;
                case ModelProperty.RotationW: local.Rotation.w = value; break;
                case ModelProperty.ScaleX: local.Scale.x = value; break;
                case ModelProperty.ScaleY: local.Scale.y = value; break;
                case ModelProperty.ScaleZ: local.Scale.z = value; break;
            }

            transforms[transform] = local;
            return true;
        }

        private static bool TryIndex(string path, string prefix, out int index)
        {
            index = -1;
            return path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith("]", StringComparison.Ordinal)
                && int.TryParse(path.Substring(prefix.Length, path.Length - prefix.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out index);
        }

        private static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return length > 1e-6f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }
    }
}
