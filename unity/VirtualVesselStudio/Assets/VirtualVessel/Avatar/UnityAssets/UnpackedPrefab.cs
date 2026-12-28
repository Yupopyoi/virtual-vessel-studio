using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>
    /// A prefab unpacked from a model (avatar outfits detailed design 6.4): its objects are written out in full
    /// instead of as a prefab instance of the model, while its meshes still come from the model. Each object at
    /// a path the model has stands for the model's object there, so the loader can build the model and apply
    /// the prefab's values to it, as for a prefab instance. Pure.
    /// </summary>
    public static class UnpackedPrefab
    {
        /// <summary>
        /// The model a prefab is built from (<paramref name="documents"/>: the prefab and its sources, by GUID): the
        /// first model its prefab instances show, or, for a prefab unpacked from its model, the model its renderers
        /// take meshes from most, with the GUID of the prefab whose own renderers use it. <paramref name="isModel"/>
        /// says which of the package's models count. (null, null) when it shows none.
        /// </summary>
        public static (string ModelGuid, string UnpackedPrefab) FindModel(IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents, Func<string, bool> isModel)
        {
            foreach (KeyValuePair<string, UnityYamlDocument> document in documents)
            {
                if (document.Value.ClassId == 1001 && document.Value.Body["m_SourcePrefab"] != null
                    && document.Value.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source)
                    && isModel(source.Guid))
                {
                    return (source.Guid, null);
                }
            }

            string model = MeshModel(documents.Select(d => d.Value), isModel);
            if (model == null)
            {
                return (null, null);
            }

            string unpacked = documents
                .Where(d => (d.Value.ClassId == 137 || d.Value.ClassId == 33) && !d.Value.Stripped
                    && d.Value.Body["m_Mesh"] != null && d.Value.Body["m_Mesh"].TryGetObjectRef(out UnityObjectRef mesh) && mesh.Guid == model)
                .Select(d => d.Key)
                .FirstOrDefault();
            return (model, unpacked);
        }

        /// <summary>
        /// The model a prefab's renderers take their meshes from most, or null when none of them uses a model of
        /// the package.
        /// </summary>
        public static string MeshModel(IEnumerable<UnityYamlDocument> documents, Func<string, bool> isModel)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (UnityYamlDocument document in documents)
            {
                if ((document.ClassId == 137 || document.ClassId == 33) && !document.Stripped
                    && document.Body["m_Mesh"] != null && document.Body["m_Mesh"].TryGetObjectRef(out UnityObjectRef mesh)
                    && mesh.Guid != null && isModel(mesh.Guid))
                {
                    counts[mesh.Guid] = counts.TryGetValue(mesh.Guid, out int n) ? n + 1 : 1;
                }
            }

            return counts.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key).FirstOrDefault();
        }

        /// <summary>
        /// The model file ID each object of the prefab stands for: its GameObject, Transform, and renderer at a
        /// path below the root that <paramref name="modelPaths"/> has ("Armature/Hips"), and the root itself.
        /// Objects the model lacks are left out; they are the prefab's own.
        /// </summary>
        public static Dictionary<long, long> Aliases(IReadOnlyDictionary<long, UnityYamlDocument> documents, ISet<string> modelPaths)
        {
            var result = new Dictionary<long, long>();
            foreach ((UnityYamlDocument transform, List<string> path) in Transforms(documents))
            {
                string joined = string.Join("/", path);
                if (path.Count > 0 && !modelPaths.Contains(joined))
                {
                    continue;
                }

                result[transform.FileId] = UnityFileId.FromKey(UnityFileId.ComponentKey(path, "Transform"));
                if (!TryRef(transform.Body, "m_GameObject", out long gameObjectId) || !documents.TryGetValue(gameObjectId, out UnityYamlDocument gameObject))
                {
                    continue;
                }

                result[gameObjectId] = UnityFileId.FromKey(UnityFileId.GameObjectKey(path));
                foreach (YamlNode item in gameObject.Body["m_Component"]?.Items ?? Array.Empty<YamlNode>())
                {
                    if (item["component"] != null && item["component"].TryGetObjectRef(out UnityObjectRef component)
                        && documents.TryGetValue(component.FileId, out UnityYamlDocument c) && TypeName(c.ClassId) is string type)
                    {
                        result[component.FileId] = UnityFileId.FromKey(UnityFileId.ComponentKey(path, type));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// The prefab's values on the objects that stand for the model's (<see cref="Aliases"/>), as the
        /// modifications a prefab instance would write: transforms, which objects show, renderers' materials and
        /// blend shape weights.
        /// </summary>
        public static IReadOnlyList<ModelModification> Modifications(IReadOnlyDictionary<long, UnityYamlDocument> documents, IReadOnlyDictionary<long, long> aliases)
        {
            var result = new List<ModelModification>();
            foreach (KeyValuePair<long, long> alias in aliases)
            {
                if (!documents.TryGetValue(alias.Key, out UnityYamlDocument document))
                {
                    continue;
                }

                YamlNode body = document.Body;
                switch (document.ClassId)
                {
                    case 1:
                        Add(result, alias.Value, "m_IsActive", body["m_IsActive"]);
                        break;
                    case 4:
                        AddVector(result, alias.Value, "m_LocalPosition", body["m_LocalPosition"], "x", "y", "z");
                        AddVector(result, alias.Value, "m_LocalRotation", body["m_LocalRotation"], "x", "y", "z", "w");
                        AddVector(result, alias.Value, "m_LocalScale", body["m_LocalScale"], "x", "y", "z");
                        break;
                    case 137:
                    case 23:
                        Add(result, alias.Value, "m_Enabled", body["m_Enabled"]);
                        IReadOnlyList<YamlNode> materials = body["m_Materials"]?.Items ?? Array.Empty<YamlNode>();
                        for (int i = 0; i < materials.Count; i++)
                        {
                            if (materials[i].TryGetObjectRef(out UnityObjectRef material))
                            {
                                result.Add(new ModelModification(alias.Value, "m_Materials.Array.data[" + i + "]", string.Empty, material));
                            }
                        }

                        IReadOnlyList<YamlNode> weights = body["m_BlendShapeWeights"]?.Items ?? Array.Empty<YamlNode>();
                        for (int i = 0; i < weights.Count; i++)
                        {
                            Add(result, alias.Value, "m_BlendShapeWeights.Array.data[" + i + "]", weights[i]);
                        }

                        break;
                }
            }

            return result;
        }

        /// <summary>Every Transform of the prefab with its path below the prefab's root (names of its GameObjects).</summary>
        private static IEnumerable<(UnityYamlDocument Transform, List<string> Path)> Transforms(IReadOnlyDictionary<long, UnityYamlDocument> documents)
        {
            foreach (UnityYamlDocument document in documents.Values)
            {
                if (document.ClassId != 4 || document.Stripped)
                {
                    continue;
                }

                var path = new List<string>();
                bool complete = false;
                UnityYamlDocument current = document;
                for (int depth = 0; depth < 64 && current != null; depth++)
                {
                    if (!TryRef(current.Body, "m_Father", out long father) || father == 0)
                    {
                        complete = true;
                        break;
                    }

                    path.Insert(0, NameOf(documents, current));
                    current = documents.TryGetValue(father, out UnityYamlDocument parent) && parent.ClassId == 4 && !parent.Stripped ? parent : null;
                }

                if (complete)
                {
                    yield return (document, path);
                }
            }
        }

        private static string NameOf(IReadOnlyDictionary<long, UnityYamlDocument> documents, UnityYamlDocument transform)
        {
            return TryRef(transform.Body, "m_GameObject", out long id) && documents.TryGetValue(id, out UnityYamlDocument gameObject)
                ? gameObject.Body["m_Name"]?.AsString() ?? string.Empty
                : string.Empty;
        }

        private static string TypeName(int classId)
        {
            switch (classId)
            {
                case 137: return "SkinnedMeshRenderer";
                case 23: return "MeshRenderer";
                case 33: return "MeshFilter";
                default: return null;
            }
        }

        private static bool TryRef(YamlNode body, string field, out long fileId)
        {
            fileId = 0;
            if (body[field] == null || !body[field].TryGetObjectRef(out UnityObjectRef reference))
            {
                return false;
            }

            fileId = reference.FileId;
            return true;
        }

        private static void Add(List<ModelModification> result, long fileId, string property, YamlNode value)
        {
            if (value?.AsString() is string text)
            {
                result.Add(new ModelModification(fileId, property, text, default));
            }
        }

        private static void AddVector(List<ModelModification> result, long fileId, string property, YamlNode vector, params string[] axes)
        {
            foreach (string axis in axes)
            {
                Add(result, fileId, property + "." + axis, vector?[axis]);
            }
        }
    }
}
