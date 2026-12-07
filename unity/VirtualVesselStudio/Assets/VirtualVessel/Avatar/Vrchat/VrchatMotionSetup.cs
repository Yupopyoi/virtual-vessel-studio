using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// A transform of the avatar: a node of the model by its file ID, or an object the prefab adds
    /// (<see cref="VrchatMotionSetup.Added"/>) by its index. <see cref="IsNone"/> when it could not be found.
    /// </summary>
    public readonly struct SpringObject
    {
        private SpringObject(long modelFileId, int added)
        {
            ModelFileId = modelFileId;
            Added = added;
        }

        public long ModelFileId { get; }

        /// <summary>The index in <see cref="VrchatMotionSetup.Added"/>, or -1.</summary>
        public int Added { get; }

        public bool IsNone => ModelFileId == 0 && Added < 0;

        public static SpringObject None => new SpringObject(0, -1);

        public static SpringObject Model(long fileId) => new SpringObject(fileId, -1);

        public static SpringObject AddedObject(int index) => new SpringObject(0, index);
    }

    /// <summary>An object the prefab adds to the model, such as a collider placed under a bone: its name, parent, and local transform.</summary>
    public sealed class AddedObject
    {
        public AddedObject(string name, SpringObject parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            Name = name;
            Parent = parent;
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }

        public string Name { get; }

        public SpringObject Parent { get; }

        public Vector3 Position { get; }

        public Quaternion Rotation { get; }

        public Vector3 Scale { get; }
    }

    /// <summary>The PhysBone values this application uses (VRChat avatar import detailed design 6.6).</summary>
    public sealed class PhysBoneSetup
    {
        public SpringObject Root { get; set; }
        public List<SpringObject> Ignored { get; } = new List<SpringObject>();
        public Vector3 Endpoint { get; set; }

        /// <summary>0 ignore, 1 first, 2 average: what a root with several children does.</summary>
        public int MultiChild { get; set; }

        /// <summary>0 simplified, 1 advanced; stiffness counts only in advanced.</summary>
        public int Integration { get; set; }
        public float Pull { get; set; }
        public float Spring { get; set; }
        public float Stiffness { get; set; }
        public float Gravity { get; set; }
        public float Immobile { get; set; }
        public float Radius { get; set; }

        /// <summary>0 none, 1 angle, 2 hinge, 3 polar.</summary>
        public int LimitType { get; set; }
        public float MaxAngleX { get; set; }
        public float MaxAngleZ { get; set; }
        public Vector3 LimitRotation { get; set; }

        /// <summary>Indices in <see cref="VrchatMotionSetup.Colliders"/>.</summary>
        public List<int> Colliders { get; } = new List<int>();
    }

    /// <summary>A PhysBone collider: shape 0 sphere, 1 capsule (along its Y), 2 plane.</summary>
    public sealed class ColliderSetup
    {
        public SpringObject Transform { get; set; }
        public int Shape { get; set; }
        public float Radius { get; set; }
        public float Height { get; set; }
        public Vector3 Position { get; set; }
        public Quaternion Rotation { get; set; } = Quaternion.identity;
        public bool Inside { get; set; }
    }

    /// <summary>
    /// A Unity rotation constraint (VRChat avatar import detailed design 6.14): the constrained object, its
    /// sources with their weights, and the Inspector's values (angles in degrees, as Unity's Euler angles).
    /// </summary>
    public sealed class RotationConstraintSetup
    {
        public SpringObject Target { get; set; }

        public List<(SpringObject Source, float Weight)> Sources { get; } = new List<(SpringObject, float)>();

        public float Weight { get; set; } = 1f;

        public Vector3 RotationAtRest { get; set; }

        public Vector3 RotationOffset { get; set; }

        public bool AffectX { get; set; } = true;

        public bool AffectY { get; set; } = true;

        public bool AffectZ { get; set; } = true;
    }

    /// <summary>
    /// What moves an avatar after its pose and face, read from the prefab and its sources (VRChat avatar
    /// import detailed design 6.6, 6.14): PhysBones and their colliders, and Unity rotation constraints, with
    /// the transforms they refer to: model nodes by file ID, and objects the prefab adds by their local
    /// transforms, so loading can create them. Reading only; no Unity objects.
    /// </summary>
    public sealed class VrchatMotionSetup
    {
        /// <summary>Unity's class ID of RotationConstraint in scene and prefab files.</summary>
        public const int UnityRotationConstraintClass = 1818360609;

        // Prefab objects nest at most this deep under a model node; deeper ones are left out.
        private const int MaxAddedDepth = 16;

        private readonly Dictionary<(string, long), int> _addedIndex = new Dictionary<(string, long), int>();
        private readonly Dictionary<(string, long), int> _colliderIndex = new Dictionary<(string, long), int>();

        public List<PhysBoneSetup> PhysBones { get; } = new List<PhysBoneSetup>();

        public List<ColliderSetup> Colliders { get; } = new List<ColliderSetup>();

        public List<AddedObject> Added { get; } = new List<AddedObject>();

        public List<RotationConstraintSetup> RotationConstraints { get; } = new List<RotationConstraintSetup>();

        /// <summary>PhysBones whose root is not on this model, left out.</summary>
        public int Unresolved { get; private set; }

        public static VrchatMotionSetup None { get; } = new VrchatMotionSetup();

        /// <summary>Reads every PhysBone of <paramref name="documents"/> (the prefab and its sources) on the model <paramref name="modelGuid"/>.</summary>
        public static VrchatMotionSetup Read(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents,
            string modelGuid)
        {
            var setup = new VrchatMotionSetup();
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                if (VrchatComponents.Classify(document.Value, assets) == VrchatComponent.PhysBone)
                {
                    setup.ReadPhysBone(resolver, document.Key, document.Value.Body, modelGuid);
                }
                else if (document.Value.ClassId == UnityRotationConstraintClass && !document.Value.Stripped)
                {
                    setup.ReadRotationConstraint(resolver, document.Key, document.Value.Body, modelGuid);
                }
            }

            return setup;
        }

        private void ReadPhysBone(PrefabResolver resolver, string prefabGuid, YamlNode body, string modelGuid)
        {
            SpringObject root = Find(resolver, prefabGuid, body, "rootTransform", modelGuid);
            if (root.IsNone)
            {
                root = Find(resolver, prefabGuid, body, "m_GameObject", modelGuid);
            }

            if (root.IsNone)
            {
                Unresolved++;
                return;
            }

            var physBone = new PhysBoneSetup
            {
                Root = root,
                Endpoint = Vector(body["endpointPosition"]),
                MultiChild = Int(body, "multiChildType"),
                Integration = Int(body, "integrationType"),
                Pull = Float(body, "pull"),
                Spring = Float(body, "spring"),
                Stiffness = Float(body, "stiffness"),
                Gravity = Float(body, "gravity"),
                Immobile = Float(body, "immobile"),
                Radius = Float(body, "radius"),
                LimitType = Int(body, "limitType"),
                MaxAngleX = Float(body, "maxAngleX"),
                MaxAngleZ = Float(body, "maxAngleZ"),
                LimitRotation = Vector(body["limitRotation"]),
            };

            foreach (YamlNode ignored in body["ignoreTransforms"]?.Items ?? new YamlNode[0])
            {
                SpringObject found = FindRef(resolver, prefabGuid, ignored, modelGuid);
                if (!found.IsNone)
                {
                    physBone.Ignored.Add(found);
                }
            }

            foreach (YamlNode collider in body["colliders"]?.Items ?? new YamlNode[0])
            {
                int index = ReadCollider(resolver, prefabGuid, collider, modelGuid);
                if (index >= 0)
                {
                    physBone.Colliders.Add(index);
                }
            }

            PhysBones.Add(physBone);
        }

        private void ReadRotationConstraint(PrefabResolver resolver, string prefabGuid, YamlNode body, string modelGuid)
        {
            // An inactive or disabled constraint does nothing in Unity either.
            if (Int(body, "m_Enabled", 1) == 0 || Int(body, "m_Active", 1) == 0)
            {
                return;
            }

            SpringObject target = Find(resolver, prefabGuid, body, "m_GameObject", modelGuid);
            if (target.IsNone)
            {
                return;
            }

            var constraint = new RotationConstraintSetup
            {
                Target = target,
                Weight = body["m_Weight"] != null ? Float(body, "m_Weight") : 1f,
                RotationAtRest = Vector(body["m_RotationAtRest"]),
                RotationOffset = Vector(body["m_RotationOffset"]),
                AffectX = Int(body, "m_AffectRotationX", 1) != 0,
                AffectY = Int(body, "m_AffectRotationY", 1) != 0,
                AffectZ = Int(body, "m_AffectRotationZ", 1) != 0,
            };
            foreach (YamlNode source in body["m_Sources"]?.Items ?? new YamlNode[0])
            {
                SpringObject found = FindRef(resolver, prefabGuid, source["sourceTransform"], modelGuid);
                if (!found.IsNone)
                {
                    constraint.Sources.Add((found, source["weight"] != null ? Float(source, "weight") : 1f));
                }
            }

            if (constraint.Sources.Count > 0)
            {
                RotationConstraints.Add(constraint);
            }
        }

        private int ReadCollider(PrefabResolver resolver, string prefabGuid, YamlNode reference, string modelGuid)
        {
            if (reference == null || !reference.TryGetObjectRef(out UnityObjectRef r))
            {
                return -1;
            }

            ResolvedObject resolved = resolver.Resolve(prefabGuid, r);
            if (resolved.Kind != ResolvedKind.Prefab || resolved.Document == null)
            {
                return -1;
            }

            if (_colliderIndex.TryGetValue((resolved.AssetGuid, resolved.FileId), out int known))
            {
                return known;
            }

            YamlNode body = resolved.Document.Body;
            SpringObject transform = Find(resolver, resolved.AssetGuid, body, "rootTransform", modelGuid);
            if (transform.IsNone)
            {
                transform = Find(resolver, resolved.AssetGuid, body, "m_GameObject", modelGuid);
            }

            if (transform.IsNone)
            {
                return -1;
            }

            var collider = new ColliderSetup
            {
                Transform = transform,
                Shape = Int(body, "shapeType"),
                Radius = Float(body, "radius"),
                Height = Float(body, "height"),
                Position = Vector(body["position"]),
                Rotation = Rotation(body["rotation"]),
                Inside = Int(body, "insideBounds") == 1,
            };
            int index = Colliders.Count;
            Colliders.Add(collider);
            _colliderIndex.Add((resolved.AssetGuid, resolved.FileId), index);
            return index;
        }

        /// <summary>
        /// The object <paramref name="reference"/> (written in <paramref name="prefabGuid"/>) points at: a node of
        /// the model, or a prefab object under one, which is registered in <see cref="Added"/> so loading creates
        /// it. Other readers of the same prefab (outfits' Modular Avatar components) use it to share those objects.
        /// </summary>
        public SpringObject FindObject(PrefabResolver resolver, string prefabGuid, YamlNode reference, string modelGuid)
        {
            return FindRef(resolver, prefabGuid, reference, modelGuid);
        }

        private SpringObject Find(PrefabResolver resolver, string prefabGuid, YamlNode body, string field, string modelGuid)
        {
            return FindRef(resolver, prefabGuid, body?[field], modelGuid);
        }

        private SpringObject FindRef(PrefabResolver resolver, string prefabGuid, YamlNode reference, string modelGuid)
        {
            if (reference == null || !reference.TryGetObjectRef(out UnityObjectRef r))
            {
                return SpringObject.None;
            }

            return Locate(resolver, resolver.Resolve(prefabGuid, r), modelGuid, 0);
        }

        /// <summary>
        /// A model node of <paramref name="modelGuid"/>, or a prefab object under one (a GameObject or its
        /// Transform), registered in <see cref="Added"/> with its parents first.
        /// </summary>
        private SpringObject Locate(PrefabResolver resolver, ResolvedObject resolved, string modelGuid, int depth)
        {
            if (resolved.Kind == ResolvedKind.Model)
            {
                return resolved.AssetGuid == modelGuid ? SpringObject.Model(resolved.FileId) : SpringObject.None;
            }

            if (resolved.Kind != ResolvedKind.Prefab || resolved.Document == null || depth > MaxAddedDepth)
            {
                return SpringObject.None;
            }

            UnityYamlDocument transform = TransformOf(resolver, resolved);
            if (transform == null)
            {
                return SpringObject.None;
            }

            if (_addedIndex.TryGetValue((resolved.AssetGuid, transform.FileId), out int known))
            {
                return SpringObject.AddedObject(known);
            }

            YamlNode body = transform.Body;
            SpringObject parent = body["m_Father"] != null && body["m_Father"].TryGetObjectRef(out UnityObjectRef father)
                ? Locate(resolver, resolver.Resolve(resolved.AssetGuid, father), modelGuid, depth + 1)
                : SpringObject.None;
            if (parent.IsNone)
            {
                return SpringObject.None;
            }

            string name = string.Empty;
            if (body["m_GameObject"] != null && body["m_GameObject"].TryGetObjectRef(out UnityObjectRef owner))
            {
                ResolvedObject gameObject = resolver.Resolve(resolved.AssetGuid, owner);
                name = gameObject.Document?.Body["m_Name"]?.AsString() ?? string.Empty;
            }

            Vector3 scale = body["m_LocalScale"] != null ? Vector(body["m_LocalScale"]) : Vector3.one;
            int index = Added.Count;
            Added.Add(new AddedObject(name, parent, Vector(body["m_LocalPosition"]), Rotation(body["m_LocalRotation"]), scale));
            _addedIndex.Add((resolved.AssetGuid, transform.FileId), index);
            return SpringObject.AddedObject(index);
        }

        /// <summary>The Transform document of a prefab GameObject, Transform, or component.</summary>
        private static UnityYamlDocument TransformOf(PrefabResolver resolver, ResolvedObject resolved)
        {
            UnityYamlDocument document = resolved.Document;
            if (document.ClassId == 4)
            {
                return document;
            }

            if (document.ClassId != 1 && document.Body["m_GameObject"] != null && document.Body["m_GameObject"].TryGetObjectRef(out UnityObjectRef owner))
            {
                ResolvedObject gameObject = resolver.Resolve(resolved.AssetGuid, owner);
                return gameObject.Kind == ResolvedKind.Prefab && gameObject.Document != null && gameObject.Document.ClassId == 1
                    ? TransformOf(resolver, gameObject)
                    : null;
            }

            foreach (YamlNode component in document.Body["m_Component"]?.Items ?? new YamlNode[0])
            {
                if (component["component"] != null && component["component"].TryGetObjectRef(out UnityObjectRef reference))
                {
                    ResolvedObject candidate = resolver.Resolve(resolved.AssetGuid, reference);
                    if (candidate.Kind == ResolvedKind.Prefab && candidate.Document != null && candidate.Document.ClassId == 4)
                    {
                        return candidate.Document;
                    }
                }
            }

            return null;
        }

        private static Vector3 Vector(YamlNode node)
        {
            return node == null ? Vector3.zero : new Vector3(Float(node, "x"), Float(node, "y"), Float(node, "z"));
        }

        private static Quaternion Rotation(YamlNode node)
        {
            return node == null ? Quaternion.identity : VrchatReferencePose.Normalized(new Quaternion(Float(node, "x"), Float(node, "y"), Float(node, "z"), Float(node, "w")));
        }

        private static float Float(YamlNode node, string field)
        {
            return node[field] != null && node[field].TryGetFloat(out float value) ? value : 0f;
        }

        private static int Int(YamlNode node, string field, int otherwise = 0)
        {
            return node[field] != null && node[field].TryGetLong(out long value) ? (int)value : otherwise;
        }
    }
}
