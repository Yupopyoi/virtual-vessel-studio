using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>What a reference points at after following prefab instances.</summary>
    public enum ResolvedKind
    {
        /// <summary>A null reference.</summary>
        None,

        /// <summary>An object written in a prefab of the package (<see cref="ResolvedObject.Document"/>).</summary>
        Prefab,

        /// <summary>An object of a model (FBX) of the package (<see cref="ResolvedObject.ModelObject"/>, null when the ID is not in the model's table).</summary>
        Model,

        /// <summary>Another asset of the package, such as a material or an animation clip.</summary>
        Asset,

        /// <summary>An asset that is not in the package (a tool's prefab, a shader package, the VRChat SDK).</summary>
        External,

        /// <summary>A reference inside a prefab that names no object of that prefab.</summary>
        Missing,
    }

    /// <summary>The end of a reference: the asset it lives in, and the object itself when known.</summary>
    public sealed class ResolvedObject
    {
        public ResolvedObject(ResolvedKind kind, string assetGuid, long fileId, UnityYamlDocument document, ModelObject modelObject)
        {
            Kind = kind;
            AssetGuid = assetGuid;
            FileId = fileId;
            Document = document;
            ModelObject = modelObject;
        }

        public ResolvedKind Kind { get; }

        public string AssetGuid { get; }

        public long FileId { get; }

        public UnityYamlDocument Document { get; }

        public ModelObject ModelObject { get; }

        public static ResolvedObject None { get; } = new ResolvedObject(ResolvedKind.None, null, 0, null, null);
    }

    /// <summary>
    /// Follows references through the prefabs and models of a package (VRChat avatar import detailed
    /// design 4, 8.2): stripped placeholders to their source objects, nested prefab instances to their
    /// source prefabs, and model objects to node paths. Parsed files are cached per instance; it does not
    /// know VRChat or shaders.
    /// </summary>
    public sealed class PrefabResolver
    {
        private const int MaxDepth = 32;

        private readonly IReadOnlyDictionary<string, UnityAsset> _assets;
        private readonly UnityYamlLimits _limits;
        private readonly long _maxTextBytes;
        private readonly Dictionary<string, Dictionary<long, UnityYamlDocument>> _prefabs = new Dictionary<string, Dictionary<long, UnityYamlDocument>>();
        private readonly Dictionary<string, ModelImporterSettings> _models = new Dictionary<string, ModelImporterSettings>();
        private readonly Dictionary<string, IReadOnlyDictionary<long, ModelObject>> _modelTables = new Dictionary<string, IReadOnlyDictionary<long, ModelObject>>();
        private readonly Dictionary<string, ISet<long>> _modelIds = new Dictionary<string, ISet<long>>();
        private readonly Dictionary<string, (string ModelGuid, IReadOnlyDictionary<long, long> FileIds)> _aliases = new Dictionary<string, (string, IReadOnlyDictionary<long, long>)>();

        public PrefabResolver(IReadOnlyDictionary<string, UnityAsset> assets, UnityYamlLimits limits, long maxTextBytes)
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            _limits = limits;
            _maxTextBytes = maxTextBytes;
        }

        /// <summary>The documents of the prefab <paramref name="prefabGuid"/>, or null when it is not a prefab of the package.</summary>
        public IReadOnlyDictionary<long, UnityYamlDocument> Prefab(string prefabGuid)
        {
            if (prefabGuid == null || !_assets.TryGetValue(prefabGuid, out UnityAsset asset) || asset.Extension != ".prefab" || asset.BodyFile == null)
            {
                return null;
            }

            if (!_prefabs.TryGetValue(prefabGuid, out Dictionary<long, UnityYamlDocument> documents))
            {
                documents = new Dictionary<long, UnityYamlDocument>();
                foreach (UnityYamlDocument document in UnityYaml.Parse(UnityPackageReader.ReadText(asset, _maxTextBytes), _limits))
                {
                    documents[document.FileId] = document;
                }

                _prefabs[prefabGuid] = documents;
            }

            return documents;
        }

        /// <summary>The importer settings of the model <paramref name="modelGuid"/>, or null when it is not a model of the package.</summary>
        public ModelImporterSettings Model(string modelGuid)
        {
            if (modelGuid == null || !_assets.TryGetValue(modelGuid, out UnityAsset asset) || asset.MetaText == null)
            {
                return null;
            }

            if (!_models.TryGetValue(modelGuid, out ModelImporterSettings settings))
            {
                settings = asset.MetaText.Contains("ModelImporter:")
                    ? ModelImporterSettings.Parse(UnityYaml.ParseSingle(asset.MetaText, _limits))
                    : null;
                _models[modelGuid] = settings;
            }

            return settings;
        }

        /// <summary>
        /// Makes the objects of the unpacked prefab <paramref name="prefabGuid"/> stand for the objects of the model
        /// <paramref name="modelGuid"/> given by <paramref name="fileIds"/> (<see cref="UnpackedPrefab.Aliases"/>), so
        /// references to them resolve as references to the model, as for a prefab instance.
        /// </summary>
        public void Alias(string prefabGuid, string modelGuid, IReadOnlyDictionary<long, long> fileIds)
        {
            _aliases[prefabGuid ?? throw new ArgumentNullException(nameof(prefabGuid))] = (modelGuid, fileIds ?? throw new ArgumentNullException(nameof(fileIds)));
        }

        /// <summary>
        /// Tells the IDs of every object of the model <paramref name="modelGuid"/>, as read from its FBX. The .meta
        /// lists only a humanoid model's skeleton, and an object of a nested prefab instance is found only when its
        /// model is known to have it (<see cref="UnityFileId.InSource"/>).
        /// </summary>
        public void KnowModelObjects(string modelGuid, IEnumerable<long> fileIds)
        {
            _modelIds[modelGuid ?? throw new ArgumentNullException(nameof(modelGuid))] = new HashSet<long>(fileIds ?? throw new ArgumentNullException(nameof(fileIds)));
        }

        /// <summary>Resolves <paramref name="reference"/> written in the prefab <paramref name="prefabGuid"/>.</summary>
        public ResolvedObject Resolve(string prefabGuid, UnityObjectRef reference)
        {
            return Resolve(prefabGuid, reference, 0);
        }

        /// <summary>
        /// Every document of the prefab and of the prefabs it instantiates (variants and nested prefabs),
        /// with the prefab each comes from. Models are not expanded.
        /// </summary>
        public IEnumerable<KeyValuePair<string, UnityYamlDocument>> DocumentsWithSources(string prefabGuid)
        {
            var seen = new HashSet<string>();
            var pending = new Queue<string>();
            pending.Enqueue(prefabGuid);
            while (pending.Count > 0 && seen.Count < MaxDepth * 8)
            {
                string guid = pending.Dequeue();
                if (!seen.Add(guid))
                {
                    continue;
                }

                IReadOnlyDictionary<long, UnityYamlDocument> documents = Prefab(guid);
                if (documents == null)
                {
                    continue;
                }

                foreach (UnityYamlDocument document in documents.Values)
                {
                    yield return new KeyValuePair<string, UnityYamlDocument>(guid, document);
                    if (document.ClassId == 1001 && document.Body["m_SourcePrefab"] != null
                        && document.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source) && source.Guid != null)
                    {
                        pending.Enqueue(source.Guid);
                    }
                }
            }
        }

        /// <summary>
        /// A readable name for a resolved object: the node path for model objects, m_Name (or its
        /// GameObject's m_Name) for prefab objects, or the asset path.
        /// </summary>
        public string Describe(string prefabGuid, ResolvedObject resolved)
        {
            switch (resolved.Kind)
            {
                case ResolvedKind.Model:
                    return resolved.ModelObject == null ? "(unknown model object)" : string.Join("/", resolved.ModelObject.Path);
                case ResolvedKind.Prefab:
                    string name = resolved.Document.Body["m_Name"]?.AsString();
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }

                    if (resolved.Document.Body["m_GameObject"] != null && resolved.Document.Body["m_GameObject"].TryGetObjectRef(out UnityObjectRef owner))
                    {
                        ResolvedObject gameObject = Resolve(resolved.AssetGuid, owner);
                        return gameObject.Kind == ResolvedKind.Prefab && gameObject.Document == resolved.Document ? string.Empty : Describe(resolved.AssetGuid, gameObject);
                    }

                    return string.Empty;
                case ResolvedKind.Asset:
                    return _assets.TryGetValue(resolved.AssetGuid, out UnityAsset asset) ? asset.PathName : resolved.AssetGuid;
                default:
                    return string.Empty;
            }
        }

        private ResolvedObject Resolve(string prefabGuid, UnityObjectRef reference, int depth)
        {
            if (reference.IsNone)
            {
                return ResolvedObject.None;
            }

            if (depth > MaxDepth)
            {
                return new ResolvedObject(ResolvedKind.Missing, prefabGuid, reference.FileId, null, null);
            }

            string assetGuid = reference.Guid ?? prefabGuid;
            if (reference.Guid != null && reference.Guid != prefabGuid)
            {
                return ResolveInAsset(assetGuid, reference.FileId, depth);
            }

            IReadOnlyDictionary<long, UnityYamlDocument> documents = Prefab(assetGuid);
            if (documents == null || !documents.TryGetValue(reference.FileId, out UnityYamlDocument document))
            {
                return documents == null ? new ResolvedObject(ResolvedKind.Missing, assetGuid, reference.FileId, null, null)
                    : ResolveInInstances(assetGuid, documents, reference.FileId, depth);
            }

            if (document.Stripped && document.Body["m_CorrespondingSourceObject"] != null
                && document.Body["m_CorrespondingSourceObject"].TryGetObjectRef(out UnityObjectRef source))
            {
                return Resolve(assetGuid, source, depth + 1);
            }

            if (_aliases.TryGetValue(assetGuid, out (string ModelGuid, IReadOnlyDictionary<long, long> FileIds) alias)
                && alias.FileIds.TryGetValue(reference.FileId, out long modelFileId))
            {
                return ResolveInAsset(alias.ModelGuid, modelFileId, depth + 1);
            }

            return new ResolvedObject(ResolvedKind.Prefab, assetGuid, reference.FileId, document, null);
        }

        /// <summary>
        /// An object of a nested prefab instance that the prefab does not write out, as nothing in it refers to
        /// the object (<see cref="UnityFileId.InSource"/>): the instance whose source has the object is the one.
        /// </summary>
        private ResolvedObject ResolveInInstances(string prefabGuid, IReadOnlyDictionary<long, UnityYamlDocument> documents, long fileId, int depth)
        {
            foreach (UnityYamlDocument instance in documents.Values)
            {
                if (instance.ClassId != 1001 || instance.Body["m_SourcePrefab"] == null
                    || !instance.Body["m_SourcePrefab"].TryGetObjectRef(out UnityObjectRef source) || source.Guid == null)
                {
                    continue;
                }

                (long clear, long set) = UnityFileId.InSource(fileId, instance.FileId);
                foreach (long id in new[] { clear, set })
                {
                    ResolvedObject found = ResolveInAsset(source.Guid, id, depth + 1);
                    bool inModel = found.Kind == ResolvedKind.Model
                        && (found.ModelObject != null || (_modelIds.TryGetValue(source.Guid, out ISet<long> known) && known.Contains(id)));
                    if (inModel || found.Kind == ResolvedKind.Prefab)
                    {
                        return found;
                    }
                }
            }

            return new ResolvedObject(ResolvedKind.Missing, prefabGuid, fileId, null, null);
        }

        private ResolvedObject ResolveInAsset(string assetGuid, long fileId, int depth)
        {
            if (!_assets.TryGetValue(assetGuid, out UnityAsset asset))
            {
                return new ResolvedObject(ResolvedKind.External, assetGuid, fileId, null, null);
            }

            if (asset.Extension == ".prefab")
            {
                if (fileId == UnityFileId.PrefabAssetId)
                {
                    return new ResolvedObject(ResolvedKind.Asset, assetGuid, fileId, null, null);
                }

                return Resolve(assetGuid, new UnityObjectRef(fileId, null, 0), depth + 1);
            }

            ModelImporterSettings model = Model(assetGuid);
            if (model != null)
            {
                if (!_modelTables.TryGetValue(assetGuid, out IReadOnlyDictionary<long, ModelObject> table))
                {
                    table = model.BuildObjectTable();
                    _modelTables[assetGuid] = table;
                }

                table.TryGetValue(fileId, out ModelObject modelObject);
                return new ResolvedObject(ResolvedKind.Model, assetGuid, fileId, null, modelObject);
            }

            return new ResolvedObject(ResolvedKind.Asset, assetGuid, fileId, null, null);
        }
    }
}
