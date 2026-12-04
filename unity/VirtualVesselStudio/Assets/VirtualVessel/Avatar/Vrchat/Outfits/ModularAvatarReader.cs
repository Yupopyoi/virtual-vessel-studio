using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// A path written by Modular Avatar's AvatarObjectReference: relative to the avatar's root, which may run
    /// into the outfit placed under it. <see cref="Target"/> is set when the reference names an object of the
    /// prefab itself instead.
    /// </summary>
    public readonly struct MaObjectReference
    {
        public MaObjectReference(string path, SpringObject target)
        {
            Path = path;
            Target = target;
        }

        /// <summary>Null when unset; empty for the avatar's root.</summary>
        public string Path { get; }

        public SpringObject Target { get; }

        public bool IsNone => Path == null && Target.IsNone;
    }

    /// <summary>One Modular Avatar component as read: its kind, the object it sits on, and its YAML.</summary>
    public sealed class MaComponent
    {
        public MaComponent(MaKind kind, SpringObject owner, string prefabGuid, YamlNode body, IReadOnlyDictionary<YamlNode, SpringObject> targets = null)
        {
            Kind = kind;
            Owner = owner;
            PrefabGuid = prefabGuid;
            Body = body;
            Targets = targets ?? new Dictionary<YamlNode, SpringObject>();
        }

        public MaKind Kind { get; }

        public SpringObject Owner { get; }

        public string PrefabGuid { get; }

        public YamlNode Body { get; }

        /// <summary>The prefab objects its AvatarObjectReferences name by targetObject, by the reference's node.</summary>
        public IReadOnlyDictionary<YamlNode, SpringObject> Targets { get; }
    }

    /// <summary>The Modular Avatar components this application tells apart (avatar outfits detailed design 6.3).</summary>
    public enum MaKind
    {
        MergeArmature,
        BoneProxy,
        BlendshapeSync,
        MeshSettings,
        ShapeChanger,
        ObjectToggle,
        ScaleAdjuster,
        OutfitRoot,
        MenuItem,
        MenuInstaller,
        MergeAnimator,
        Parameters,
        ReplaceObject,
        MaterialSetter,
        MaterialSwap,
        MeshCutter,
    }

    /// <summary>
    /// What an outfit's Modular Avatar components say, with the objects they sit on located in the outfit
    /// (<see cref="SpringObject"/>), before any Unity object exists. <see cref="ModularAvatarReader.ToPlan"/>
    /// turns it into an <see cref="OutfitPlan"/> once the objects have their final names.
    /// </summary>
    public sealed class ModularAvatarReading
    {
        public ModularAvatarReading(IReadOnlyList<MaComponent> components, int otherScripts)
        {
            Components = components;
            OtherScripts = otherScripts;
        }

        public IReadOnlyList<MaComponent> Components { get; }

        /// <summary>Components of other tools on the outfit (not Modular Avatar, not VRChat's own).</summary>
        public int OtherScripts { get; }

        public bool HasMerge => Components.Any(c => c.Kind == MaKind.MergeArmature);

        public static ModularAvatarReading None { get; } = new ModularAvatarReading(Array.Empty<MaComponent>(), 0);
    }

    /// <summary>
    /// Reads the Modular Avatar components of an outfit prefab as data ([2] of avatar outfits detailed design 3,
    /// 6.3). Only this class knows Modular Avatar's script GUIDs, field names, and what their values mean; it
    /// never runs Modular Avatar. The GUIDs and fields are those of bdunderscore/modular-avatar 1.19 (MIT).
    /// </summary>
    public static class ModularAvatarReader
    {
        /// <summary>The value MA writes for a reference to the avatar's root.</summary>
        public const string AvatarRoot = "$$$AVATAR_ROOT$$$";

        /// <summary>MA's default distance a vertex must move to count as moved by a deleted shape.</summary>
        public const float DefaultThreshold = 0.01f;

        private static readonly Dictionary<string, MaKind> s_scripts = new Dictionary<string, MaKind>(StringComparer.Ordinal)
        {
            ["2df373bf91cf30b4bbd495e11cb1a2ec"] = MaKind.MergeArmature,
            ["42581d8044b64899834d3d515ab3a144"] = MaKind.BoneProxy,
            ["6fd7cab7d93b403280f2f9da978d8a4f"] = MaKind.BlendshapeSync,
            ["560fdafd46c74b2db6422fdf0e7f2363"] = MaKind.MeshSettings,
            ["2db441f589c3407bb6fb5f02ff8ab541"] = MaKind.ShapeChanger,
            ["a162bb8ec7e24a5abcf457887f1df3fa"] = MaKind.ObjectToggle,
            ["09a660aa9d4e47d992adcac5a05dd808"] = MaKind.ScaleAdjuster,
            ["1895bf16884f4064f8e9550e7493c205"] = MaKind.OutfitRoot,
            ["3b29d45007c5493d926d2cd45a489529"] = MaKind.MenuItem,
            ["7ef83cb0c23d4d7c9d41021e544a1978"] = MaKind.MenuInstaller,
            ["1bb122659f724ebf85fe095ac02dc339"] = MaKind.MergeAnimator,
            ["71a96d4ea0c344f39e277d82035bf9bd"] = MaKind.Parameters,
            ["7e949680c0864ee7b441d9b2c93b890b"] = MaKind.ReplaceObject,
            ["0adf335711644e34b6c635e94ae61fa7"] = MaKind.MaterialSetter,
            ["b259b73280ead4e4fbbdafc5e29175d1"] = MaKind.MaterialSwap,
            ["762726b8618cac7419e39bdc2b572b3d"] = MaKind.MeshCutter,
        };

        /// <summary>The Modular Avatar component a script GUID is, or null. Pure.</summary>
        public static MaKind? KindOf(string scriptGuid)
        {
            return scriptGuid != null && s_scripts.TryGetValue(scriptGuid, out MaKind kind) ? kind : (MaKind?)null;
        }

        /// <summary>
        /// The Modular Avatar components of <paramref name="documents"/> (the outfit prefab and its sources), with
        /// the objects they sit on located through <paramref name="motion"/>, which registers prefab-only objects so
        /// loading creates them.
        /// </summary>
        public static ModularAvatarReading Read(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents,
            string modelGuid,
            VrchatMotionSetup motion)
        {
            if (resolver == null || assets == null || documents == null || motion == null)
            {
                throw new ArgumentNullException(resolver == null ? nameof(resolver) : assets == null ? nameof(assets) : documents == null ? nameof(documents) : nameof(motion));
            }

            var components = new List<MaComponent>();
            int other = 0;
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                if (document.Value.ClassId != 114 || document.Value.Stripped || document.Value.Body["m_Script"] == null
                    || !document.Value.Body["m_Script"].TryGetObjectRef(out UnityObjectRef script))
                {
                    continue;
                }

                MaKind? kind = KindOf(script.Guid);
                if (kind == null)
                {
                    if (VrchatComponents.Classify(document.Value, assets) == VrchatComponent.OtherTool)
                    {
                        other++;
                    }

                    continue;
                }

                SpringObject owner = motion.FindObject(resolver, document.Key, document.Value.Body["m_GameObject"], modelGuid);
                var targets = new Dictionary<YamlNode, SpringObject>();
                foreach (YamlNode reference in References(document.Value.Body, 0))
                {
                    SpringObject target = motion.FindObject(resolver, document.Key, reference["targetObject"], modelGuid);
                    if (!target.IsNone)
                    {
                        targets[reference] = target;
                    }
                }

                components.Add(new MaComponent(kind.Value, owner, document.Key, document.Value.Body, targets));
            }

            return new ModularAvatarReading(components, other);
        }

        /// <summary>
        /// The plan of <paramref name="reading"/>, with outfit objects named by <paramref name="pathOf"/> (their path
        /// under the outfit's root, null when not built) and avatar references told from outfit ones by
        /// <paramref name="outfitRootName"/>, the name the outfit has under the avatar. A component whose object
        /// <paramref name="isActive"/> says is off does nothing, as in Modular Avatar. Pure.
        /// </summary>
        public static OutfitPlan ToPlan(
            ModularAvatarReading reading,
            Func<SpringObject, string> pathOf,
            Func<SpringObject, bool> isActive,
            string outfitRootName)
        {
            var merges = new List<OutfitMerge>();
            var attachments = new List<OutfitAttachment>();
            var shapeChanges = new List<OutfitShapeChange>();
            var syncs = new List<OutfitShapeSync>();
            var meshSettings = new List<OutfitMeshSettings>();
            var visibility = new List<OutfitVisibility>();
            var scales = new List<OutfitScale>();
            var unreadable = new Dictionary<string, int>(StringComparer.Ordinal);
            void Count(string kind)
            {
                unreadable[kind] = unreadable.TryGetValue(kind, out int n) ? n + 1 : 1;
            }

            if (reading.OtherScripts > 0)
            {
                unreadable["OtherTool"] = reading.OtherScripts;
            }

            foreach (MaComponent component in reading.Components)
            {
                string owner = pathOf(component.Owner);
                YamlNode body = component.Body;
                if (owner == null)
                {
                    Count("MissingObject");
                    continue;
                }

                switch (component.Kind)
                {
                    case MaKind.MergeArmature:
                        MaObjectReference target = Reference(body["mergeTarget"], component.Targets);
                        merges.Add(new OutfitMerge(owner, AvatarPath(target, pathOf, outfitRootName), body["prefix"]?.AsString(), body["suffix"]?.AsString()));
                        break;
                    case MaKind.BoneProxy:
                        OutfitAttachment attachment = Attachment(owner, body);
                        if (attachment != null)
                        {
                            attachments.Add(attachment);
                        }
                        else
                        {
                            Count("BoneProxy");
                        }

                        break;
                    case MaKind.ShapeChanger:
                        if (isActive(component.Owner))
                        {
                            shapeChanges.AddRange(ShapeChanges(body, component.Targets, pathOf, outfitRootName));
                        }

                        break;
                    case MaKind.BlendshapeSync:
                        foreach (YamlNode binding in body["Bindings"]?.Items ?? Array.Empty<YamlNode>())
                        {
                            string mesh = AvatarPath(Reference(binding["ReferenceMesh"], component.Targets), pathOf, outfitRootName);
                            string shape = binding["Blendshape"]?.AsString();
                            if (mesh != null && !string.IsNullOrEmpty(shape))
                            {
                                syncs.Add(new OutfitShapeSync(owner, mesh, shape, binding["LocalBlendshape"]?.AsString()));
                            }
                        }

                        break;
                    case MaKind.MeshSettings:
                        meshSettings.Add(MeshSettings(owner, body, component.Targets, pathOf, outfitRootName));
                        break;
                    case MaKind.ObjectToggle:
                        if (isActive(component.Owner))
                        {
                            foreach (YamlNode toggled in body["m_objects"]?.Items ?? Array.Empty<YamlNode>())
                            {
                                string path = OutfitPath(Reference(toggled["Object"], component.Targets), pathOf, outfitRootName);
                                if (path != null)
                                {
                                    visibility.Add(new OutfitVisibility(path, Int(toggled, "Active", 1) != 0));
                                }
                            }
                        }

                        break;
                    case MaKind.ScaleAdjuster:
                        YamlNode scale = body["m_Scale"];
                        if (scale != null)
                        {
                            scales.Add(new OutfitScale(owner, new Vector3(Float(scale, "x", 1f), Float(scale, "y", 1f), Float(scale, "z", 1f))));
                        }

                        break;
                    case MaKind.OutfitRoot:
                        // A marker that the prefab is an outfit; the Merge Armature under it does the work.
                        break;
                    default:
                        Count(component.Kind.ToString());
                        break;
                }
            }

            return new OutfitPlan(merges, attachments, shapeChanges, syncs, meshSettings, visibility, scales, unreadable);
        }

        // The AvatarObjectReferences in a component: maps with a referencePath or a targetObject.
        private static IEnumerable<YamlNode> References(YamlNode node, int depth)
        {
            if (node == null || depth > 8)
            {
                yield break;
            }

            if (node.Kind == YamlNodeKind.Map && node["targetObject"] != null && node["referencePath"] != null)
            {
                yield return node;
                yield break;
            }

            IEnumerable<YamlNode> children = node.Kind == YamlNodeKind.Map ? node.Entries.Select(e => e.Value) : node.Items;
            foreach (YamlNode child in children)
            {
                foreach (YamlNode found in References(child, depth + 1))
                {
                    yield return found;
                }
            }
        }

        /// <summary>An AvatarObjectReference: its path, and its object when it names one of the prefab. Pure.</summary>
        public static MaObjectReference Reference(YamlNode node, IReadOnlyDictionary<YamlNode, SpringObject> targets = null)
        {
            if (node == null)
            {
                return default;
            }

            SpringObject target = targets != null && targets.TryGetValue(node, out SpringObject found) ? found : default;

            string path = node["referencePath"]?.AsString();
            if (path == AvatarRoot)
            {
                path = string.Empty;
            }
            else if (string.IsNullOrEmpty(path))
            {
                path = null;
            }

            return new MaObjectReference(path, target);
        }

        /// <summary>
        /// The avatar object a reference names, under the avatar's root; null when it names nothing or the
        /// outfit's own objects. Pure.
        /// </summary>
        public static string AvatarPath(MaObjectReference reference, Func<SpringObject, string> pathOf, string outfitRootName)
        {
            if (reference.Path == null || IsUnder(reference.Path, outfitRootName))
            {
                return null;
            }

            return reference.Path;
        }

        /// <summary>The outfit object a reference names, under the outfit's root; null otherwise. Pure.</summary>
        public static string OutfitPath(MaObjectReference reference, Func<SpringObject, string> pathOf, string outfitRootName)
        {
            if (!reference.Target.IsNone)
            {
                return pathOf(reference.Target);
            }

            if (reference.Path == null || !IsUnder(reference.Path, outfitRootName))
            {
                return null;
            }

            return reference.Path.Length == outfitRootName.Length ? string.Empty : reference.Path.Substring(outfitRootName.Length + 1);
        }

        private static bool IsUnder(string path, string rootName)
        {
            return !string.IsNullOrEmpty(rootName)
                && (path == rootName || path.StartsWith(rootName + "/", StringComparison.Ordinal));
        }

        private static OutfitAttachment Attachment(string owner, YamlNode body)
        {
            // HumanBodyBones: 0 to 54; LastBone (55) means none.
            int bone = Int(body, "boneReference", -1);
            if (bone < 0 || bone >= AvatarBones.Count)
            {
                return null;
            }

            OutfitAttachMode mode = Int(body, "attachmentMode", 0) switch
            {
                1 => OutfitAttachMode.AtBone,
                3 => OutfitAttachMode.KeepRotation,
                4 => OutfitAttachMode.KeepPosition,
                _ => OutfitAttachMode.KeepPose,
            };
            return new OutfitAttachment(owner, (AvatarBone)bone, null, body["subPath"]?.AsString(), mode);
        }

        private static IEnumerable<OutfitShapeChange> ShapeChanges(YamlNode body, IReadOnlyDictionary<YamlNode, SpringObject> targets, Func<SpringObject, string> pathOf, string outfitRootName)
        {
            float threshold = body["m_threshold"] != null ? Float(body, "m_threshold", DefaultThreshold) : DefaultThreshold;
            foreach (YamlNode shape in body["m_shapes"]?.Items ?? Array.Empty<YamlNode>())
            {
                string renderer = AvatarPath(Reference(shape["Object"], targets), pathOf, outfitRootName);
                string name = shape["ShapeName"]?.AsString();
                if (renderer == null || string.IsNullOrEmpty(name))
                {
                    continue;
                }

                // ChangeType: 0 Delete, 1 Set.
                bool delete = Int(shape, "ChangeType", 0) == 0;
                yield return new OutfitShapeChange(renderer, name, delete, Float(shape, "Value", 100f), threshold);
            }
        }

        private static OutfitMeshSettings MeshSettings(string owner, YamlNode body, IReadOnlyDictionary<YamlNode, SpringObject> targets, Func<SpringObject, string> pathOf, string outfitRootName)
        {
            // InheritMode: 0 Inherit, 1 Set, 2 DontSet, 3 SetOrInherit; this application has no parent settings to inherit.
            bool Sets(string field) => Int(body, field, 0) == 1 || Int(body, field, 0) == 3;
            string anchor = Sets("InheritProbeAnchor") ? AvatarPath(Reference(body["ProbeAnchor"], targets), pathOf, outfitRootName) : null;
            string rootBone = Sets("InheritBounds") ? AvatarPath(Reference(body["RootBone"], targets), pathOf, outfitRootName) : null;
            Bounds? bounds = null;
            YamlNode b = body["Bounds"];
            if (Sets("InheritBounds") && b != null && b["m_Center"] != null && b["m_Extent"] != null)
            {
                var center = new Vector3(Float(b["m_Center"], "x", 0f), Float(b["m_Center"], "y", 0f), Float(b["m_Center"], "z", 0f));
                var extent = new Vector3(Float(b["m_Extent"], "x", 0f), Float(b["m_Extent"], "y", 0f), Float(b["m_Extent"], "z", 0f));
                bounds = new Bounds(center, extent * 2f);
            }

            return new OutfitMeshSettings(owner, anchor, rootBone, bounds);
        }

        private static int Int(YamlNode node, string field, int otherwise)
        {
            return node?[field] != null && node[field].TryGetLong(out long value) ? (int)value : otherwise;
        }

        private static float Float(YamlNode node, string field, float otherwise)
        {
            return node?[field] != null && node[field].TryGetFloat(out float value) ? value : otherwise;
        }
    }
}
