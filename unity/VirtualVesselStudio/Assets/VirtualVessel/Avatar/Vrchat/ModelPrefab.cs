using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// A prefab that shows a model set up as a Unity Humanoid without the avatar descriptor, such as Unity-chan's
    /// (VRChat avatar import detailed design 6.2; user's decision, 2026-12-20). Its model is the one its prefab
    /// instance shows or, for a prefab saved unpacked as older Unity versions did, the one its renderers draw. The
    /// face comes from the names of the model's BlendShapes (<see cref="FaceShapeGuess"/>). Pure apart from reading
    /// the package's extracted files.
    /// </summary>
    public static class ModelPrefab
    {
        private const int MeshRendererClass = 23;
        private const int SkinnedMeshRendererClass = 137;

        /// <summary>
        /// The humanoid model a prefab without the descriptor shows and, when the prefab was saved unpacked, the GUID
        /// of the prefab whose own renderers draw it (<see cref="UnpackedPrefab.FindModel"/>); nulls when it shows none.
        /// </summary>
        public static (string ModelGuid, string UnpackedPrefab) ModelOf(PrefabResolver resolver, IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            (string model, string unpacked) = UnpackedPrefab.FindModel(documents, guid => resolver.Model(guid)?.IsHumanoid == true);

            // An avatar is skinned: a prefab that draws the model's meshes only rigidly (Unity-chan's
            // BoxUnityChan, boxes on the bones) shows no avatar.
            bool skinned = unpacked == null || documents.Any(d => d.Value.ClassId == SkinnedMeshRendererClass && !d.Value.Stripped
                && d.Value.Body["m_Mesh"] != null && d.Value.Body["m_Mesh"].TryGetObjectRef(out UnityObjectRef mesh) && mesh.Guid == model);
            return skinned ? (model, unpacked) : (null, null);
        }

        /// <summary>
        /// The prefab <paramref name="unpacked"/>'s values on the objects that stand for the model's, as changes a
        /// prefab instance would write (<see cref="UnpackedPrefab.Modifications"/>), and makes references to those
        /// objects resolve to the model's. Avatars and outfits unpacked from their models alike.
        /// </summary>
        public static IReadOnlyList<ModelModification> Unpack(PrefabResolver resolver, string unpacked, string modelGuid, ModelScenePaths paths)
        {
            IReadOnlyDictionary<long, UnityYamlDocument> prefab = resolver.Prefab(unpacked);
            Dictionary<long, long> aliases = UnpackedPrefab.Aliases(prefab, new HashSet<string>(paths.Paths, StringComparer.Ordinal));
            resolver.Alias(unpacked, modelGuid, aliases);
            return UnpackedPrefab.Modifications(prefab, aliases);
        }

        /// <summary>How many renderers the prefab's own objects have: the fuller of a package's prefabs comes first.</summary>
        public static int RendererCount(IReadOnlyList<KeyValuePair<string, UnityYamlDocument>> documents)
        {
            return documents.Count(d => d.Value.ClassId == SkinnedMeshRendererClass || d.Value.ClassId == MeshRendererClass);
        }

        /// <summary>The model's skinned meshes with BlendShapes, by their paths under the model's root, for the face guess.</summary>
        public static IReadOnlyList<MeshShapes> ShapesOf(FbxScene scene)
        {
            var result = new List<MeshShapes>();
            for (int i = 0; i < scene.Nodes.Count; i++)
            {
                FbxNode node = scene.Nodes[i];
                if (node.Mesh < 0 || node.Mesh >= scene.Meshes.Count || scene.Meshes[node.Mesh].BlendShapes.Length == 0)
                {
                    continue;
                }

                var path = new List<string>();
                for (int n = i; n >= 0; n = scene.Nodes[n].Parent)
                {
                    path.Insert(0, scene.Nodes[n].Name);
                }

                result.Add(new MeshShapes(path, scene.Meshes[node.Mesh].BlendShapes.Select(b => b.Name).ToList()));
            }

            return result;
        }

        /// <summary>The face a guess gives, by the file IDs of the model's renderers, for <see cref="VrchatAvatarExpressions"/>.</summary>
        public static VrchatFaceSetup FaceOf(FaceGuess guess)
        {
            if (guess == null)
            {
                return VrchatFaceSetup.None;
            }

            long mouth = guess.MouthPath != null ? RendererId(guess.MouthPath) : 0;
            long eyelids = guess.Blinks.Count > 0 ? RendererId(guess.Blinks[0].Path) : 0;
            int blink = guess.Blinks.Count > 0 ? guess.Blinks[0].Shape : -1;
            List<(long Mesh, int Shape)> more = guess.Blinks.Skip(1).Select(b => (RendererId(b.Path), b.Shape)).ToList();
            return new VrchatFaceSetup(mouth, guess.MouthShapes, eyelids, blink, 0, 0, default, default, more);
        }

        private static long RendererId(IReadOnlyList<string> path)
        {
            return UnityFileId.FromKey(UnityFileId.ComponentKey(path, "SkinnedMeshRenderer"));
        }
    }
}
