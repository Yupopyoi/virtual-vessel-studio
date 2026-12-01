using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>One property a prefab changes on an object of a model, as written in m_Modifications.</summary>
    public sealed class ModelModification
    {
        public ModelModification(long fileId, string propertyPath, string value, UnityObjectRef objectReference)
        {
            FileId = fileId;
            PropertyPath = propertyPath ?? string.Empty;
            Value = value ?? string.Empty;
            ObjectReference = objectReference;
        }

        /// <summary>The model object's file ID (detailed design 6.4).</summary>
        public long FileId { get; }

        /// <summary>Such as "m_LocalPosition.x", "m_IsActive", or "m_BlendShapeWeights.Array.data[3]".</summary>
        public string PropertyPath { get; }

        public string Value { get; }

        /// <summary>For object properties such as materials; none for plain values.</summary>
        public UnityObjectRef ObjectReference { get; }
    }

    /// <summary>
    /// The changes a prefab makes to the objects of one model, through its prefab instances and the
    /// prefabs those come from (VRChat avatar import detailed design 8.2), in the order Unity applies them:
    /// the innermost prefab first, so an outer prefab's value wins. Changes to the prefab's own objects
    /// (added GameObjects and components) are left out.
    /// </summary>
    public static class PrefabModifications
    {
        private const int MaxDepth = 32;

        public static IReadOnlyList<ModelModification> Collect(PrefabResolver resolver, string prefabGuid, string modelGuid)
        {
            if (resolver == null)
            {
                throw new ArgumentNullException(nameof(resolver));
            }

            var result = new List<ModelModification>();
            Collect(resolver, prefabGuid, modelGuid, 0, new HashSet<string>(), result);
            return result;
        }

        private static void Collect(PrefabResolver resolver, string prefabGuid, string modelGuid, int depth, HashSet<string> open, List<ModelModification> result)
        {
            IReadOnlyDictionary<long, UnityYamlDocument> documents = depth <= MaxDepth && prefabGuid != null ? resolver.Prefab(prefabGuid) : null;

            // A prefab that (through a broken package) instantiates itself is followed once.
            if (documents == null || !open.Add(prefabGuid))
            {
                return;
            }

            foreach (UnityYamlDocument document in documents.Values)
            {
                if (document.ClassId != 1001)
                {
                    continue;
                }

                if (document.Body["m_SourcePrefab"] != null && document.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source)
                    && source.Guid != null && source.Guid != modelGuid)
                {
                    Collect(resolver, source.Guid, modelGuid, depth + 1, open, result);
                }

                foreach (YamlNode item in document.Body.Path("m_Modification/m_Modifications")?.Items ?? Array.Empty<YamlNode>())
                {
                    if (item["target"] == null || !item["target"].TryGetObjectRef(out UnityObjectRef target))
                    {
                        continue;
                    }

                    ResolvedObject resolved = resolver.Resolve(prefabGuid, target);
                    if (resolved.Kind != ResolvedKind.Model || resolved.AssetGuid != modelGuid)
                    {
                        continue;
                    }

                    UnityObjectRef reference = default;
                    if (item["objectReference"] == null || !item["objectReference"].TryGetObjectRef(out reference))
                    {
                        reference = default;
                    }

                    result.Add(new ModelModification(resolved.FileId, item["propertyPath"]?.AsString(), item["value"]?.AsString(), reference));
                }
            }

            open.Remove(prefabGuid);
        }
    }
}
