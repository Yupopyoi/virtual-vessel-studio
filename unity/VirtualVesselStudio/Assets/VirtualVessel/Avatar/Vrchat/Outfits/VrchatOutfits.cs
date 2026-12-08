using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Avatar.UnityAssets;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>One worn outfit read from its package, before any Unity object exists; or why it could not be.</summary>
    internal sealed class PreparedOutfit
    {
        public OutfitRequest Request;
        public VrchatOutfitSource Source;
        public PreparedLooks Looks;

        /// <summary>Why it could not be read, for the developer log; null when it was.</summary>
        public Exception Failure;
    }

    /// <summary>One outfit put on the avatar: what the avatar's motion and look take from it.</summary>
    internal sealed class BuiltOutfit
    {
        public OutfitLoadState State;
        public VrchatMotionSetup Motion;
        public Func<SpringObject, Transform> Find;
        public Dictionary<string, Material> Materials;
        public IReadOnlyDictionary<string, MaterialLook> Looks;
        public Dictionary<string, Texture2D> Textures;
        public OutfitShapeSyncs Syncs;
    }

    /// <summary>The avatar an outfit is put on, while it is being built.</summary>
    internal sealed class OutfitHost
    {
        public OutfitAvatar Avatar;

        /// <summary>The avatar's own objects and hips, taken before any outfit, to infer merges by bone names.</summary>
        public OutfitTarget Target;
        public Func<string, Shader> FindShader;
    }

    /// <summary>
    /// Puts worn outfits on a VRChat avatar while it loads (avatar outfits detailed design 8.2): each outfit's
    /// package is read off the main thread, its model is built and the prefab's changes applied as for an avatar,
    /// and <see cref="OutfitAssembler"/> fits it by the plan read from its Modular Avatar components, or by its bone
    /// names. An outfit that fails is left off and the avatar loads without it (12).
    /// </summary>
    internal static class VrchatOutfits
    {
        /// <summary>Reads each requested outfit into its own folder under <paramref name="folder"/>. Off the main thread.</summary>
        public static IReadOnlyList<PreparedOutfit> Prepare(IReadOnlyList<OutfitRequest> requests, string folder, CancellationToken cancellationToken)
        {
            var prepared = new List<PreparedOutfit>();
            for (int i = 0; i < (requests?.Count ?? 0); i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var outfit = new PreparedOutfit { Request = requests[i] };
                try
                {
                    UnityPackageReader package = UnityPackageReader.Extract(requests[i].Path, Path.Combine(folder, "outfit" + i), UnityPackageLimits.Default);
                    var resolver = new PrefabResolver(package.Assets, UnityYamlLimits.Default, VrchatPackageScanner.MaxTextBytes);
                    outfit.Source = VrchatOutfitSource.Read(resolver, package.Assets, requests[i].PrefabGuid, guid =>
                    {
                        ModelImporterSettings model = resolver.Model(guid);
                        return FbxReader.Read(package.Assets[guid].BodyFile, new FbxReadOptions(model.Meshes.GlobalScale, model.Meshes.UseFileScale));
                    }) ?? throw new AvatarLoadException(AvatarProblem.NoAvatar, "The outfit's prefab or model is not in its package.");

                    var references = new List<UnityObjectRef>(outfit.Source.Model.MaterialRemaps.Values);
                    references.AddRange(outfit.Source.Changes.Where(c => VrchatModelOverrides.Parse(c.PropertyPath, out _) == ModelProperty.Material).Select(c => c.ObjectReference));
                    outfit.Looks = VrchatLook.Read(package.Assets, references);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    outfit.Source = null;
                    outfit.Failure = exception;
                }

                prepared.Add(outfit);
            }

            return prepared;
        }

        /// <summary>
        /// Builds <paramref name="prepared"/> and fits it to the avatar, which is in the pose its prefab shows.
        /// On failure nothing of the outfit is left on the avatar. Main thread.
        /// </summary>
        public static BuiltOutfit Build(PreparedOutfit prepared, OutfitHost host)
        {
            List<Object> created = host.Avatar.Created;
            VrchatOutfitSource source = prepared.Source;
            Dictionary<string, Material> materials = VrchatLook.Build(prepared.Looks, host.FindShader, created, out Dictionary<string, Texture2D> textures);
            IReadOnlyDictionary<string, UnityObjectRef> remaps = source.Model.MaterialRemaps;
            FbxSceneObjects objects = FbxSceneLoader.Build(source.Scene, source.Name, source.Model.Meshes.SortHierarchyByName, name =>
                remaps.TryGetValue(name, out UnityObjectRef remap) && remap.Guid != null && materials.TryGetValue(remap.Guid, out Material m) ? m : null);
            created.AddRange(objects.Meshes);
            Transform root = objects.Root.transform;
            Transform[] own = root.GetComponentsInChildren<Transform>(true);
            try
            {
                // Found by the names the model gives, before the prefab renames anything.
                Dictionary<long, Component> byId = VrchatModelOverrides.ObjectsById(objects);
                ModelOverrideResult result = VrchatModelOverrides.Apply(source.Changes, objects);
                foreach (KeyValuePair<(Renderer Renderer, int Slot), UnityObjectRef> slot in result.Materials)
                {
                    Material[] shared = slot.Key.Renderer.sharedMaterials;
                    shared[slot.Key.Slot] = slot.Value.Guid != null && materials.TryGetValue(slot.Value.Guid, out Material m) ? m : null;
                    slot.Key.Renderer.sharedMaterials = shared;
                }

                Transform[] added = VrchatAvatarLoader.CreateAddedObjects(source.Motion, byId, created);
                own = root.GetComponentsInChildren<Transform>(true);
                Func<SpringObject, Transform> find = o => VrchatAvatarLoader.Find(o, byId, added);
                OutfitPlan plan = ModularAvatarReader.ToPlan(
                    source.ModularAvatar,
                    o => find(o) is Transform t ? PathUnder(t, root) : null,
                    o => find(o) is Transform t && t.gameObject.activeInHierarchy,
                    root.name);
                plan = plan.WithMerges(OutfitScanner.Merges(plan, own.Where(t => t != root).Select(t => PathUnder(t, root)).ToList(), host.Target));
                OutfitAssembly assembly = OutfitAssembler.Apply(host.Avatar, root, plan, prepared.Request.Shapes);
                return new BuiltOutfit
                {
                    State = new OutfitLoadState(prepared.Request.OutfitId, true, assembly.Matched, assembly.Unmatched, assembly.Shapes),
                    Motion = source.Motion,
                    Find = find,
                    Materials = materials,
                    Looks = prepared.Looks.Materials,
                    Textures = textures,
                    Syncs = assembly.Syncs,
                };
            }
            catch
            {
                // Its bones may already sit under the avatar's; every object it brought goes.
                foreach (Transform t in own)
                {
                    if (t != null)
                    {
                        Object.DestroyImmediate(t.gameObject);
                    }
                }

                throw;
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
    }
}
