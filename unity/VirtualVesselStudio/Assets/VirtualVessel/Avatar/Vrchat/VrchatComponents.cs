using System.Collections.Generic;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>What the script components of an avatar prefab amount to.</summary>
    public sealed class ComponentReading
    {
        public ComponentReading(
            IReadOnlyList<PhysBoneInfo> physBones,
            int unresolvedPhysBoneRoots,
            int colliders,
            int constraints,
            IReadOnlyList<VrchatConstraintKind> unsupportedConstraints,
            int contacts,
            int otherToolComponents,
            IReadOnlyCollection<string> otherToolScripts)
        {
            PhysBones = physBones;
            UnresolvedPhysBoneRoots = unresolvedPhysBoneRoots;
            Colliders = colliders;
            Constraints = constraints;
            UnsupportedConstraints = unsupportedConstraints;
            Contacts = contacts;
            OtherToolComponents = otherToolComponents;
            OtherToolScripts = otherToolScripts;
        }

        public IReadOnlyList<PhysBoneInfo> PhysBones { get; }

        /// <summary>PhysBones whose root could not be found; they are left out of <see cref="PhysBones"/>.</summary>
        public int UnresolvedPhysBoneRoots { get; }

        public int Colliders { get; }

        /// <summary>Constraints this application applies: Unity's rotation constraints.</summary>
        public int Constraints { get; }

        public IReadOnlyList<VrchatConstraintKind> UnsupportedConstraints { get; }

        public int Contacts { get; }

        public int OtherToolComponents { get; }

        /// <summary>The script GUIDs of other tools' components, for the developer log.</summary>
        public IReadOnlyCollection<string> OtherToolScripts { get; }
    }

    /// <summary>
    /// Reads the VRChat components of an avatar prefab and its sources: PhysBones, colliders, constraints,
    /// contacts, and other tools' components ([2] of VRChat avatar import detailed design; 6.6, 6.14).
    /// Works on a <see cref="PrefabResolver"/> and creates no Unity objects.
    /// </summary>
    public static class VrchatComponents
    {
        public static ComponentReading Read(
            PrefabResolver resolver,
            IReadOnlyDictionary<string, UnityAsset> assets,
            IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            var physBones = new List<PhysBoneInfo>();
            var unsupported = new List<VrchatConstraintKind>();
            var otherTools = new HashSet<string>();
            int unresolved = 0, colliders = 0, constraints = 0, contacts = 0, otherToolCount = 0;
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                YamlNode body = document.Value.Body;
                if (document.Value.ClassId == VrchatMotionSetup.UnityRotationConstraintClass && !document.Value.Stripped)
                {
                    constraints++;
                }

                switch (Classify(document.Value, assets))
                {
                    case VrchatComponent.PhysBone:
                        PhysBoneInfo physBone = ReadPhysBone(resolver, document.Key, body);
                        if (physBone == null)
                        {
                            unresolved++;
                        }
                        else
                        {
                            physBones.Add(physBone);
                        }

                        break;
                    case VrchatComponent.PhysBoneCollider:
                        colliders++;
                        break;
                    case VrchatComponent.Contact:
                        contacts++;
                        break;
                    case VrchatComponent.Constraint:
                        VrchatConstraintKind kind = VrchatScripts.ConstraintKind(body);
                        if (VrchatScripts.IsSupported(kind))
                        {
                            constraints++;
                        }
                        else
                        {
                            unsupported.Add(kind);
                        }

                        break;
                    case VrchatComponent.OtherTool:
                        body["m_Script"].TryGetObjectRef(out UnityObjectRef script);
                        otherTools.Add(script.Guid);
                        otherToolCount++;
                        break;
                }
            }

            return new ComponentReading(physBones, unresolved, colliders, constraints, unsupported, contacts, otherToolCount, otherTools);
        }

        /// <summary>What a document is, telling scripts of the package (an author's own) from other tools'.</summary>
        public static VrchatComponent Classify(UnityYamlDocument document, IReadOnlyDictionary<string, UnityAsset> assets)
        {
            bool inPackage = document.Body["m_Script"] != null && document.Body["m_Script"].TryGetObjectRef(out UnityObjectRef script)
                && script.Guid != null && assets.ContainsKey(script.Guid);
            return VrchatScripts.Classify(document, inPackage);
        }

        // A chain starts at rootTransform, or at the component's GameObject when that is not set. Null when the
        // root is neither a model bone nor a prefab object.
        private static PhysBoneInfo ReadPhysBone(PrefabResolver resolver, string prefabGuid, YamlNode body)
        {
            ResolvedObject root = VrchatDescriptor.Resolve(resolver, prefabGuid, body, "rootTransform");
            if (root.Kind == ResolvedKind.None)
            {
                root = VrchatDescriptor.Resolve(resolver, prefabGuid, body, "m_GameObject");
            }

            bool inModel = root.Kind == ResolvedKind.Model && root.ModelObject != null;
            if (!inModel && root.Kind != ResolvedKind.Prefab)
            {
                return null;
            }

            return new PhysBoneInfo(
                resolver.Describe(prefabGuid, root),
                inModel,
                Float(body, "pull"),
                Float(body, "spring"),
                Float(body, "stiffness"),
                Float(body, "gravity"),
                Float(body, "immobile"),
                Float(body, "radius"));
        }

        private static float Float(YamlNode body, string field)
        {
            return body[field] != null && body[field].TryGetFloat(out float value) ? value : 0f;
        }
    }
}
