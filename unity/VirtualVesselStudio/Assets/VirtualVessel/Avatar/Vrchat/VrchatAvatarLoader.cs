using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Avatar.UnityAssets;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// Builds a VRChat avatar from its unitypackage (VRChat avatar import detailed design 8.2): the package
    /// read, the avatar's prefab and model resolved, the FBX built as Unity would, the prefab's changes
    /// applied, its materials drawn with lilToon, and the normalized skeleton. Reading runs off the main thread; Unity
    /// objects are made on it. The package is extracted into a temporary folder that is deleted afterwards.
    /// </summary>
    public sealed class VrchatAvatarLoader : IAvatarLoader, IAvatarVariantLoader, IAvatarOutfitLoader
    {
        public const string FormatName = "vrchat";

        private static readonly string[] s_extensions = { ".unitypackage" };

        private readonly string _temporaryRoot;

        /// <param name="temporaryRoot">Where packages are extracted while loading; the system's temporary folder by default.</param>
        public VrchatAvatarLoader(string temporaryRoot = null)
        {
            _temporaryRoot = temporaryRoot ?? Path.Combine(Path.GetTempPath(), "VirtualVesselStudio", "vrchat");
        }

        public string Format => FormatName;

        public IReadOnlyList<string> Extensions => s_extensions;

        /// <summary>
        /// Builds the package's first full avatar (Quest and other lightweight versions come last,
        /// <see cref="VrchatPackageScanner"/>). Until the profile records the user's choice (detailed design
        /// 6.2, 6.11), this is the avatar a package with several is loaded as.
        /// </summary>
        public Task<IAvatarModel> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, null, cancellationToken);
        }

        /// <summary>
        /// The avatars of the package, full versions first, each with its report (detailed design 6.2). The package
        /// is extracted into a temporary folder that is deleted afterwards.
        /// </summary>
        public async Task<IReadOnlyList<AvatarCandidate>> FindVariantsAsync(string path, CancellationToken cancellationToken)
        {
            string folder = Path.Combine(_temporaryRoot, Guid.NewGuid().ToString("N"));
            try
            {
                return await Task.Run(() =>
                {
                    try
                    {
                        return VrchatPackageScanner.Scan(path, folder, UnityPackageLimits.Default);
                    }
                    catch (UnityPackageException exception)
                    {
                        throw new AvatarLoadException(AvatarProblem.NotPackage, "The file is not a readable unitypackage.", exception);
                    }
                    catch (UnityYamlException exception)
                    {
                        throw new AvatarLoadException(AvatarProblem.LoadFailed, "An asset of the package is not readable Unity text.", exception);
                    }
                }, cancellationToken);
            }
            finally
            {
                await Task.Run(() => DeleteQuietly(folder));
            }
        }

        /// <param name="avatarId">The prefab GUID of the avatar (<see cref="AvatarCandidate.Id"/>); null for the first full one.</param>
        public Task<IAvatarModel> LoadAsync(string path, string avatarId, CancellationToken cancellationToken)
        {
            return LoadAsync(path, avatarId, null, cancellationToken);
        }

        /// <summary>
        /// The outfits of a package that fit the avatar <paramref name="target"/> (avatar outfits detailed design
        /// 8.1). The package is extracted into a temporary folder that is deleted afterwards.
        /// </summary>
        public async Task<OutfitScan> FindOutfitsAsync(string path, OutfitTarget target, CancellationToken cancellationToken)
        {
            string folder = Path.Combine(_temporaryRoot, Guid.NewGuid().ToString("N"));
            try
            {
                return await Task.Run(() =>
                {
                    try
                    {
                        return OutfitScanner.Scan(path, folder, target, UnityPackageLimits.Default);
                    }
                    catch (UnityPackageException exception)
                    {
                        throw new AvatarLoadException(AvatarProblem.NotPackage, "The file is not a readable unitypackage.", exception);
                    }
                }, cancellationToken);
            }
            finally
            {
                await Task.Run(() => DeleteQuietly(folder));
            }
        }

        /// <param name="avatarId">The prefab GUID of the avatar (<see cref="AvatarCandidate.Id"/>); null for the first full one.</param>
        /// <param name="outfits">The outfits to put on (avatar outfits detailed design 8.2); one that fails is left off.</param>
        public async Task<IAvatarModel> LoadAsync(string path, string avatarId, IReadOnlyList<OutfitRequest> outfits, CancellationToken cancellationToken)
        {
            string folder = Path.Combine(_temporaryRoot, Guid.NewGuid().ToString("N"));
            try
            {
                Prepared prepared;
                try
                {
                    prepared = await Task.Run(() =>
                    {
                        Prepared avatar = Prepare(path, folder, avatarId, cancellationToken);
                        avatar.Outfits = VrchatOutfits.Prepare(outfits, folder, cancellationToken);
                        return avatar;
                    }, cancellationToken);
                }
                catch (UnityYamlException exception)
                {
                    throw new AvatarLoadException(AvatarProblem.LoadFailed, "An asset of the package is not readable Unity text.", exception);
                }

                cancellationToken.ThrowIfCancellationRequested();
                return Build(prepared);
            }
            finally
            {
                // The avatar's files stay only in the user's copy of the package (detailed design 6.1, 13).
                await Task.Run(() => DeleteQuietly(folder));
            }
        }

        /// <summary>Everything read from the package, before any Unity object exists.</summary>
        private sealed class Prepared
        {
            public string Name;
            public AvatarImportReport Report;
            public IReadOnlyList<string> TermsFiles;
            public VrchatAvatarDescription Description;
            public ModelImporterSettings Model;
            public FbxScene Scene;
            public IReadOnlyList<ModelModification> Changes;
            public PreparedLooks Looks;
            public IReadOnlyList<ExpressionClip> Clips;
            public VrchatMotionSetup Motion;
            public IReadOnlyList<PreparedOutfit> Outfits = Array.Empty<PreparedOutfit>();
        }

        private static Prepared Prepare(string path, string folder, string avatarId, CancellationToken cancellationToken)
        {
            UnityPackageReader package;
            try
            {
                package = UnityPackageReader.Extract(path, Path.Combine(folder, "avatar"), UnityPackageLimits.Default);
            }
            catch (UnityPackageException exception)
            {
                throw new AvatarLoadException(AvatarProblem.NotPackage, "The file is not a readable unitypackage.", exception);
            }
            catch (IOException exception)
            {
                throw new AvatarLoadException(AvatarProblem.StorageFailed, "The package could not be read or extracted.", exception);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var resolver = new PrefabResolver(package.Assets, UnityYamlLimits.Default, VrchatPackageScanner.MaxTextBytes);
            string id = avatarId;
            if (id == null)
            {
                AvatarCandidate first = VrchatPackageScanner.FindCandidates(package.Assets).FirstOrDefault();
                id = first?.Id ?? throw new AvatarLoadException(AvatarProblem.NoAvatar, "The package has no avatar.");
            }

            // A prefab without the avatar descriptor shows a humanoid model (ModelPrefab); its file is read once,
            // for the face guess and the avatar.
            FbxScene scene = null;
            string unpacked = null;
            (VrchatAvatarDescription description, AvatarImportReport report) = VrchatAvatarReader.Read(resolver, package.Assets, id, VrchatPackageScanner.MaxTextBytes);
            bool modelPrefab = description == null;
            if (modelPrefab)
            {
                string shownModel;
                (shownModel, unpacked) = ModelPrefab.ModelOf(resolver, resolver.DocumentsWithSources(id).ToList());
                ModelImporterSettings shownSettings = resolver.Model(shownModel);
                if (shownSettings != null && package.Assets.TryGetValue(shownModel, out UnityAsset shownAsset) && shownAsset.BodyFile != null)
                {
                    scene = ReadScene(shownAsset, shownSettings);
                }

                (description, report) = VrchatAvatarReader.ReadModelPrefab(resolver, package.Assets, id, VrchatPackageScanner.MaxTextBytes, scene);
            }

            if (description == null || description.ModelGuid == null || !package.Assets.TryGetValue(description.ModelGuid, out UnityAsset modelAsset) || modelAsset.BodyFile == null)
            {
                throw new AvatarLoadException(AvatarProblem.NoAvatar, "The avatar's prefab or model is not in the package.");
            }

            ModelImporterSettings model = resolver.Model(description.ModelGuid);
            if (model == null || !model.IsHumanoid)
            {
                throw new AvatarLoadException(AvatarProblem.NotHumanoid, "The model has no Humanoid mapping.");
            }

            IReadOnlyList<AvatarBone> missing = AvatarBones.MissingRequired(description.HumanBones.ContainsKey);
            if (missing.Count > 0)
            {
                throw new AvatarLoadException(AvatarProblem.MissingBones, $"The model lacks the required bones {string.Join(", ", missing)}.");
            }

            scene = scene ?? ReadScene(modelAsset, model);
            cancellationToken.ThrowIfCancellationRequested();
            var changes = new List<ModelModification>(PrefabModifications.Collect(resolver, id, description.ModelGuid));
            if (unpacked != null)
            {
                // A prefab saved unpacked keeps its materials and the rest on its own objects rather than as changes
                // to the model's (outfits detailed design 6.4).
                changes.AddRange(ModelPrefab.Unpack(resolver, unpacked, description.ModelGuid, ModelScenePaths.Of(scene)));
            }

            var references = new List<UnityObjectRef>(model.MaterialRemaps.Values);
            references.AddRange(changes.Where(c => VrchatModelOverrides.Parse(c.PropertyPath, out _) == ModelProperty.Material).Select(c => c.ObjectReference));
            return new Prepared
            {
                Name = Path.GetFileNameWithoutExtension(package.Assets.TryGetValue(id, out UnityAsset prefab) ? prefab.PathName : id),
                Report = report,
                TermsFiles = VrchatPackageScanner.TermsFiles(package.Assets),
                Description = description,
                Model = model,
                Scene = scene,
                Changes = changes,
                Looks = VrchatLook.Read(package.Assets, references),
                Clips = VrchatExpressionClips.Read(package.Assets, UnityYamlLimits.Default, VrchatPackageScanner.MaxTextBytes),
                Motion = VrchatMotionSetup.Read(resolver, package.Assets, resolver.DocumentsWithSources(id).ToList(), description.ModelGuid),
            };
        }

        private static FbxScene ReadScene(UnityAsset modelAsset, ModelImporterSettings model)
        {
            try
            {
                return FbxReader.Read(modelAsset.BodyFile, new FbxReadOptions(model.Meshes.GlobalScale, model.Meshes.UseFileScale));
            }
            catch (FbxReadException exception)
            {
                throw new AvatarLoadException(
                    exception.Problem == FbxReadProblem.TooLarge ? AvatarProblem.TooLarge : AvatarProblem.LoadFailed, "The avatar's FBX could not be read.", exception);
            }
        }

        private static IAvatarModel Build(Prepared prepared)
        {
            var created = new List<Object>();
            FbxSceneObjects objects = null;
            SpringBoneChains springs = null;
            try
            {
                AvatarShaderCatalog catalog = AvatarShaderCatalog.Load();
                Func<string, Shader> findShader = name => AvatarShaderCatalog.Find(catalog, name);
                Dictionary<string, Material> materials = VrchatLook.Build(prepared.Looks, findShader, created, out Dictionary<string, Texture2D> textures);
                IReadOnlyDictionary<string, UnityObjectRef> remaps = prepared.Model.MaterialRemaps;
                objects = FbxSceneLoader.Build(prepared.Scene, prepared.Name, prepared.Model.Meshes.SortHierarchyByName, name =>
                    remaps.TryGetValue(name, out UnityObjectRef remap) && remap.Guid != null && materials.TryGetValue(remap.Guid, out Material m) ? m : null);
                ModelOverrideResult result = VrchatModelOverrides.Apply(prepared.Changes, objects);
                foreach (KeyValuePair<(Renderer Renderer, int Slot), UnityObjectRef> slot in result.Materials)
                {
                    Material[] shared = slot.Key.Renderer.sharedMaterials;
                    shared[slot.Key.Slot] = slot.Value.Guid != null && materials.TryGetValue(slot.Value.Guid, out Material m) ? m : null;
                    slot.Key.Renderer.sharedMaterials = shared;
                }

                HumanoidRig rig = CreateRig(objects, prepared);

                // Outfits are fitted in the pose the prefab shows, which they were made in (avatar outfits detailed design 8.2).
                List<BuiltOutfit> outfits = BuildOutfits(prepared, objects, rig, findShader, created, out IReadOnlyList<OutfitLoadState> outfitStates);
                rig.ResetPose();
                Dictionary<long, Component> objectsById = VrchatModelOverrides.ObjectsById(objects);
                VrchatAvatarExpressions expressions = VrchatAvatarExpressions.Build(
                    prepared.Description.Face, prepared.Clips, objectsById, RenderersByPath(objects), rig);
                var faceShapes = new BlendShapeFaceShapes(objects.Renderers.OfType<SkinnedMeshRenderer>());

                // The chains take their rest rotations now, in the T pose with the prefab's changes applied.
                Transform[] added = CreateAddedObjects(prepared.Motion, objectsById, created);
                Func<SpringObject, Transform> find = o => Find(o, objectsById, added);
                var parts = new List<(VrchatMotionSetup Setup, Func<SpringObject, Transform> Find)> { (prepared.Motion, find) };
                parts.AddRange(outfits.Select(o => (o.Motion, o.Find)));
                VrchatConstraints constraints = VrchatConstraints.Build(parts);
                springs = VrchatSpringBones.Build(parts, objects.Root.transform, created);
                var motion = new VrchatAvatarMotion(
                    expressions, faceShapes.Names.Count > 0 ? faceShapes : null, constraints, springs, OutfitShapeSyncs.Combine(outfits.Select(o => o.Syncs)));
                var looks = new Dictionary<string, MaterialLook>(prepared.Looks.Materials, StringComparer.Ordinal);
                foreach (BuiltOutfit outfit in outfits)
                {
                    AddMissing(materials, outfit.Materials);
                    AddMissing(looks, outfit.Looks);
                    AddMissing(textures, outfit.Textures);
                }

                var appearance = new VrchatAppearance(objects.Root.transform, materials, looks, textures, findShader, created);
                var model = new VrchatAvatarModel(
                    objects,
                    rig,
                    motion,
                    appearance,
                    new AvatarModelInfo(prepared.Name, FormatName, "1", converted: false, new AvatarLicense(), null, prepared.Report, prepared.TermsFiles),
                    created,
                    outfitStates);

                // Hidden until placed, as VRM avatars are (avatar detailed design 8.2).
                model.SetVisible(false);
                return model;
            }
            catch
            {
                springs?.Dispose();
                objects?.Dispose();
                foreach (Object o in created)
                {
                    Object.DestroyImmediate(o);
                }

                throw;
            }
        }

        /// <summary>
        /// Puts each prepared outfit on the avatar; one that cannot be read or built is left off, with its state
        /// saying so (avatar outfits detailed design 12).
        /// </summary>
        private static List<BuiltOutfit> BuildOutfits(
            Prepared prepared, FbxSceneObjects objects, HumanoidRig rig, Func<string, Shader> findShader, List<Object> created, out IReadOnlyList<OutfitLoadState> states)
        {
            var built = new List<BuiltOutfit>();
            var stateList = new List<OutfitLoadState>();
            Transform root = objects.Root.transform;
            Transform hips = rig.BoneTransform(AvatarBone.Hips);
            var host = new OutfitHost
            {
                Avatar = new OutfitAvatar(root, bone => rig.Has(bone) ? rig.BoneTransform(bone) : null, created),
                Target = new OutfitTarget(
                    root.GetComponentsInChildren<Transform>(true).Where(t => t != root).Select(t => PathUnder(t, root)).ToList(),
                    hips != null ? PathUnder(hips, root) : null),
                FindShader = findShader,
            };
            foreach (PreparedOutfit outfit in prepared.Outfits)
            {
                if (outfit.Source == null)
                {
                    stateList.Add(OutfitLoadState.Failed(outfit.Request.OutfitId, Describe(outfit.Failure)));
                    continue;
                }

                try
                {
                    BuiltOutfit result = VrchatOutfits.Build(outfit, host);
                    built.Add(result);
                    stateList.Add(result.State);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    stateList.Add(OutfitLoadState.Failed(outfit.Request.OutfitId, Describe(exception)));
                }
            }

            states = stateList;
            return built;
        }

        private static string Describe(Exception exception)
        {
            return exception == null ? null : exception.GetType().Name + ": " + exception.Message;
        }

        private static void AddMissing<TValue>(Dictionary<string, TValue> into, IReadOnlyDictionary<string, TValue> from)
        {
            foreach (KeyValuePair<string, TValue> pair in from ?? new Dictionary<string, TValue>())
            {
                if (!into.ContainsKey(pair.Key))
                {
                    into.Add(pair.Key, pair.Value);
                }
            }
        }

        private static string PathUnder(Transform t, Transform root)
        {
            var names = new List<string>();
            for (Transform p = t; p != null && p != root; p = p.parent)
            {
                names.Insert(0, p.name);
            }

            return string.Join("/", names);
        }

        private static HumanoidRig CreateRig(FbxSceneObjects objects, Prepared prepared)
        {
            // Bone names are unique in the checked avatars; the first node of a name is taken, as the
            // skeleton of the .meta names nodes by name only.
            var byName = new Dictionary<string, Transform>();
            foreach (Transform node in objects.Nodes)
            {
                if (!byName.ContainsKey(node.name))
                {
                    byName.Add(node.name, node);
                }
            }

            var bones = new Dictionary<AvatarBone, Transform>();
            foreach (KeyValuePair<AvatarBone, string> bone in prepared.Description.HumanBones)
            {
                if (bone.Value != null && byName.TryGetValue(bone.Value, out Transform t))
                {
                    bones[bone.Key] = t;
                }
            }

            IReadOnlyList<AvatarBone> missing = AvatarBones.MissingRequired(bones.ContainsKey);
            if (missing.Count > 0)
            {
                throw new AvatarLoadException(AvatarProblem.MissingBones, $"The model's FBX lacks the mapped bones {string.Join(", ", missing)}.");
            }

            // Older .meta files leave the skeleton's parents unnamed; the file's own tree names them.
            Func<string, string> parentOf = name => byName.TryGetValue(name, out Transform t) && t.parent != null && t.parent != objects.Root.transform ? t.parent.name : null;
            return new HumanoidRig(objects.Root.transform, bones, VrchatReferencePose.Rotations(prepared.Model.Skeleton, prepared.Description.HumanBones, parentOf));
        }

        /// <summary>
        /// Creates the objects the prefab adds under the model that PhysBones and colliders use, parents
        /// first (<see cref="VrchatMotionSetup.Added"/> keeps that order); one whose parent is missing is null.
        /// </summary>
        internal static Transform[] CreateAddedObjects(VrchatMotionSetup setup, Dictionary<long, Component> objectsById, List<Object> created)
        {
            var result = new Transform[setup.Added.Count];
            for (int i = 0; i < result.Length; i++)
            {
                AddedObject added = setup.Added[i];
                Transform parent = Find(added.Parent, objectsById, result);
                if (parent == null)
                {
                    continue;
                }

                var gameObject = new GameObject(added.Name);
                gameObject.transform.SetParent(parent, false);
                gameObject.transform.localPosition = added.Position;
                gameObject.transform.localRotation = added.Rotation;
                gameObject.transform.localScale = added.Scale;
                created.Add(gameObject);
                result[i] = gameObject.transform;
            }

            return result;
        }

        internal static Transform Find(SpringObject o, Dictionary<long, Component> objectsById, Transform[] added)
        {
            if (o.Added >= 0)
            {
                return o.Added < added.Length ? added[o.Added] : null;
            }

            return o.ModelFileId != 0 && objectsById.TryGetValue(o.ModelFileId, out Component c) && c != null ? c.transform : null;
        }

        /// <summary>The skinned renderers by their path under the model's root ("Body", "Armature/Hair"), as clips name them.</summary>
        private static Dictionary<string, SkinnedMeshRenderer> RenderersByPath(FbxSceneObjects objects)
        {
            var result = new Dictionary<string, SkinnedMeshRenderer>(StringComparer.Ordinal);
            var path = new List<string>();
            foreach (SkinnedMeshRenderer renderer in objects.Renderers.OfType<SkinnedMeshRenderer>())
            {
                path.Clear();
                for (Transform t = renderer.transform; t != null && t != objects.Root.transform; t = t.parent)
                {
                    path.Insert(0, t.name);
                }

                // Sibling names are unique (FbxReader renames duplicates as Unity does), so paths are too.
                result[string.Join("/", path)] = renderer;
            }

            return result;
        }

        private static void DeleteQuietly(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Left for the system's temporary-file cleanup; nothing else reads it.
            }
        }
    }
}
