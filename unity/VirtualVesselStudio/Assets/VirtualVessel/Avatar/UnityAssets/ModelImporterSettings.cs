using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>One "boneName → humanName" pair of a model's Humanoid mapping.</summary>
    public readonly struct HumanBoneMapping
    {
        public HumanBoneMapping(string boneName, string humanName)
        {
            BoneName = boneName;
            HumanName = humanName;
        }

        /// <summary>The model's node name, such as "UpperArm.L".</summary>
        public string BoneName { get; }

        /// <summary>Unity's Humanoid bone name, such as "LeftUpperArm".</summary>
        public string HumanName { get; }
    }

    /// <summary>
    /// One node of the reference skeleton Unity stores in a model's .meta: the Humanoid's reference pose
    /// (T pose), as local values in Unity's space (detailed design 6.3).
    /// </summary>
    public readonly struct SkeletonNode
    {
        public SkeletonNode(string name, string parentName)
            : this(name, parentName, 0f, 0f, 0f, 0f, 0f, 0f, 1f)
        {
        }

        public SkeletonNode(
            string name, string parentName, float positionX, float positionY, float positionZ, float rotationX, float rotationY, float rotationZ, float rotationW)
        {
            Name = name;
            ParentName = parentName;
            PositionX = positionX;
            PositionY = positionY;
            PositionZ = positionZ;
            RotationX = rotationX;
            RotationY = rotationY;
            RotationZ = rotationZ;
            RotationW = rotationW;
        }

        public string Name { get; }

        public string ParentName { get; }

        public float PositionX { get; }

        public float PositionY { get; }

        public float PositionZ { get; }

        /// <summary>The local rotation as a quaternion, x, y, z, w.</summary>
        public float RotationX { get; }

        public float RotationY { get; }

        public float RotationZ { get; }

        public float RotationW { get; }
    }

    /// <summary>
    /// One animation clip Unity cuts from a model's take (the "clipAnimations" of its .meta): its name, the
    /// take, and the first and last frames, counted at the file's frame rate (avatar detailed design 7.12).
    /// </summary>
    public readonly struct ModelClip
    {
        public ModelClip(string name, string takeName, float firstFrame, float lastFrame, bool loops)
        {
            Name = name;
            TakeName = takeName;
            FirstFrame = firstFrame;
            LastFrame = lastFrame;
            Loops = loops;
        }

        public string Name { get; }

        public string TakeName { get; }

        public float FirstFrame { get; }

        public float LastFrame { get; }

        /// <summary>Unity's "Loop Time": the clip is made to play over and over.</summary>
        public bool Loops { get; }
    }

    /// <summary>How Unity reads a model's FBX file: the "meshes" settings of its .meta (detailed design 6.5).</summary>
    public readonly struct ModelMeshSettings
    {
        public ModelMeshSettings(float globalScale, bool useFileScale, bool bakeAxisConversion, bool sortHierarchyByName)
        {
            GlobalScale = globalScale;
            UseFileScale = useFileScale;
            BakeAxisConversion = bakeAxisConversion;
            SortHierarchyByName = sortHierarchyByName;
        }

        /// <summary>Unity's defaults for a new model.</summary>
        public static ModelMeshSettings Default => new ModelMeshSettings(1f, true, false, true);

        public float GlobalScale { get; }

        public bool UseFileScale { get; }

        public bool BakeAxisConversion { get; }

        /// <summary>Children are put in name order, ignoring case, instead of file order.</summary>
        public bool SortHierarchyByName { get; }
    }

    /// <summary>
    /// What an importer needs from a model's (FBX) .meta: the Humanoid mapping, the node hierarchy of
    /// the reference skeleton, scale settings, and material remaps (VRChat avatar import detailed design
    /// 6.3, 6.5). Pure parsing of <see cref="UnityYaml"/> output.
    /// </summary>
    public sealed class ModelImporterSettings
    {
        private ModelImporterSettings(
            string guid,
            int animationType,
            IReadOnlyList<HumanBoneMapping> humanBones,
            IReadOnlyList<SkeletonNode> skeleton,
            ModelMeshSettings meshes,
            IReadOnlyDictionary<string, UnityObjectRef> materialRemaps,
            bool hasLegacyIdTable,
            IReadOnlyList<ModelClip> clips)
        {
            Clips = clips;
            Guid = guid;
            AnimationType = animationType;
            HumanBones = humanBones;
            Skeleton = skeleton;
            Meshes = meshes;
            MaterialRemaps = materialRemaps;
            HasLegacyIdTable = hasLegacyIdTable;
        }

        public string Guid { get; }

        /// <summary>Unity's animation type: 0 none, 1 legacy, 2 generic, 3 human.</summary>
        public int AnimationType { get; }

        public bool IsHumanoid => AnimationType == 3 && HumanBones.Count > 0;

        public IReadOnlyList<HumanBoneMapping> HumanBones { get; }

        /// <summary>The clips cut from the takes; empty when the author kept Unity's default, a clip per take.</summary>
        public IReadOnlyList<ModelClip> Clips { get; }

        /// <summary>The reference skeleton: every node of the model, the first being the root.</summary>
        public IReadOnlyList<SkeletonNode> Skeleton { get; }

        public ModelMeshSettings Meshes { get; }

        /// <summary>Materials inside the model replaced by material assets, by material name.</summary>
        public IReadOnlyDictionary<string, UnityObjectRef> MaterialRemaps { get; }

        /// <summary>The model was imported before Unity 2019.1 and keeps a fileIDToRecycleName table.</summary>
        public bool HasLegacyIdTable { get; }

        /// <summary>Reads a model .meta. Null when it is not a ModelImporter meta.</summary>
        public static ModelImporterSettings Parse(YamlNode meta)
        {
            if (meta == null)
            {
                throw new ArgumentNullException(nameof(meta));
            }

            YamlNode importer = meta["ModelImporter"];
            if (importer == null)
            {
                return null;
            }

            var human = new List<HumanBoneMapping>();
            foreach (YamlNode item in importer.Path("humanDescription/human")?.Items ?? new YamlNode[0])
            {
                string bone = item["boneName"]?.AsString();
                string humanName = item["humanName"]?.AsString();
                if (!string.IsNullOrEmpty(bone) && !string.IsNullOrEmpty(humanName))
                {
                    human.Add(new HumanBoneMapping(bone, humanName));
                }
            }

            var skeleton = new List<SkeletonNode>();
            foreach (YamlNode item in importer.Path("humanDescription/skeleton")?.Items ?? new YamlNode[0])
            {
                string name = item["name"]?.AsString();
                if (!string.IsNullOrEmpty(name))
                {
                    YamlNode position = item["position"];
                    YamlNode rotation = item["rotation"];
                    skeleton.Add(new SkeletonNode(
                        name,
                        item["parentName"]?.AsString() ?? string.Empty,
                        ReadFloat(position?["x"], 0f),
                        ReadFloat(position?["y"], 0f),
                        ReadFloat(position?["z"], 0f),
                        ReadFloat(rotation?["x"], 0f),
                        ReadFloat(rotation?["y"], 0f),
                        ReadFloat(rotation?["z"], 0f),
                        ReadFloat(rotation?["w"], 1f)));
                }
            }

            var remaps = new Dictionary<string, UnityObjectRef>();
            foreach (YamlNode item in importer["externalObjects"]?.Items ?? new YamlNode[0])
            {
                YamlNode first = item["first"];
                if (first?["type"]?.AsString() == "UnityEngine:Material"
                    && item["second"] != null
                    && item["second"].TryGetObjectRef(out UnityObjectRef material))
                {
                    remaps[first["name"]?.AsString() ?? string.Empty] = material;
                }
            }

            var clips = new List<ModelClip>();
            foreach (YamlNode item in importer.Path("animations/clipAnimations")?.Items ?? new YamlNode[0])
            {
                string name = item["name"]?.AsString();
                if (!string.IsNullOrEmpty(name))
                {
                    clips.Add(new ModelClip(
                        name,
                        item["takeName"]?.AsString() ?? string.Empty,
                        ReadFloat(item["firstFrame"], 0f),
                        ReadFloat(item["lastFrame"], 0f),
                        ReadInt(item["loopTime"], 0) != 0));
                }
            }

            YamlNode legacy = importer["fileIDToRecycleName"];
            bool hasLegacy = legacy != null && legacy.Kind == YamlNodeKind.Map && legacy.Entries.Count > 0;
            return new ModelImporterSettings(
                meta["guid"]?.AsString(),
                ReadInt(importer["animationType"], 0),
                human,
                skeleton,
                new ModelMeshSettings(
                    ReadFloat(importer.Path("meshes/globalScale"), 1f),
                    ReadInt(importer.Path("meshes/useFileScale"), 1) != 0,
                    ReadInt(importer.Path("meshes/bakeAxisConversion"), 0) != 0,
                    ReadInt(importer.Path("meshes/sortHierarchyByName"), 1) != 0),
                remaps,
                hasLegacy,
                clips);
        }

        /// <summary>
        /// The file IDs of the model's GameObjects and components, from the reference skeleton, mapped to
        /// node paths below the root (empty for the root). Unity names the skeleton root after the
        /// instance (such as "Avatar(Clone)"), so the root is matched by position, not name. A node is left
        /// out when an ancestor's name is repeated, because the skeleton names parents only by name. Pure.
        /// </summary>
        /// <remarks>
        /// The skeleton is saved when the Humanoid mapping is configured and is not always refreshed when
        /// the author re-exports the FBX (one checked avatar kept a renamed mesh under its old name). The
        /// table is an approximation for reports; the FBX itself is the source of truth when loading.
        /// </remarks>
        public IReadOnlyDictionary<long, ModelObject> BuildObjectTable()
        {
            var table = new Dictionary<long, ModelObject>();
            if (Skeleton.Count == 0)
            {
                return table;
            }

            string rootName = Skeleton[0].Name;
            var parents = new Dictionary<string, string>();
            var repeated = new HashSet<string>();
            for (int i = 1; i < Skeleton.Count; i++)
            {
                if (parents.ContainsKey(Skeleton[i].Name))
                {
                    repeated.Add(Skeleton[i].Name);
                }

                parents[Skeleton[i].Name] = Skeleton[i].ParentName;
            }

            Add(table, new string[0]);
            for (int i = 1; i < Skeleton.Count; i++)
            {
                List<string> path = PathOf(Skeleton[i], rootName, parents, repeated);
                if (path != null)
                {
                    Add(table, path);
                }
            }

            return table;
        }

        private static readonly string[] s_componentTypes = { "Transform", "SkinnedMeshRenderer", "MeshRenderer", "MeshFilter", "Animator" };

        private static void Add(Dictionary<long, ModelObject> table, IReadOnlyList<string> path)
        {
            table[UnityFileId.FromKey(UnityFileId.GameObjectKey(path))] = new ModelObject(path, "GameObject");
            foreach (string type in s_componentTypes)
            {
                table[UnityFileId.FromKey(UnityFileId.ComponentKey(path, type))] = new ModelObject(path, type);
            }
        }

        // The node's own entry gives its parent; only ancestors are looked up by name.
        private static List<string> PathOf(SkeletonNode node, string rootName, Dictionary<string, string> parents, HashSet<string> repeated)
        {
            var path = new List<string> { node.Name };
            string parent = node.ParentName;
            for (int guard = 0; guard < 4096; guard++)
            {
                if (parent == rootName)
                {
                    return path;
                }

                if (repeated.Contains(parent) || !parents.TryGetValue(parent, out string grandparent))
                {
                    return null;
                }

                path.Insert(0, parent);
                parent = grandparent;
            }

            return null;
        }

        private static int ReadInt(YamlNode node, int fallback)
        {
            return node != null && node.TryGetLong(out long value) ? (int)value : fallback;
        }

        private static float ReadFloat(YamlNode node, float fallback)
        {
            return node != null && node.TryGetFloat(out float value) ? value : fallback;
        }
    }

    /// <summary>An object of a model: its node path below the root and its type ("GameObject", "Transform", ...).</summary>
    public sealed class ModelObject
    {
        public ModelObject(IReadOnlyList<string> path, string type)
        {
            Path = path;
            Type = type;
        }

        public IReadOnlyList<string> Path { get; }

        public string Type { get; }

        /// <summary>The node's own name, or empty for the root.</summary>
        public string Name => Path.Count == 0 ? string.Empty : Path[Path.Count - 1];
    }
}
