using System;
using System.Collections.Generic;
using System.Text;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>
    /// The local file IDs Unity's model importer gives to the objects of a model (FBX), so that prefab
    /// references such as <c>{fileID: 2634419584593543479, guid: &lt;fbx&gt;}</c> can be resolved without
    /// Unity (VRChat avatar import detailed design 6.4). Pure.
    /// </summary>
    /// <remarks>
    /// Since Unity 2019.1 an ID is XXH64 (seed 0) of a key, read as a signed 64-bit integer. The key is
    /// "Type:&lt;type&gt;->&lt;identifier&gt;&lt;collision number&gt;". The rule was confirmed against
    /// Unity 6000.6 on five FBX files (decision record avatar-vrchat-import.md).
    /// </remarks>
    public static class UnityFileId
    {
        /// <summary>The identifier of the model's root object (the prefab root).</summary>
        public const string RootIdentifier = "//RootNode/root";

        /// <summary>The fixed ID a prefab instance uses to point at the source prefab asset itself.</summary>
        public const long PrefabAssetId = 100100000;

        /// <summary>
        /// The identifier of the GameObject at <paramref name="pathBelowRoot"/>: the names below the root,
        /// from the root downward. An empty path is the root.
        /// </summary>
        public static string GameObjectIdentifier(IReadOnlyList<string> pathBelowRoot)
        {
            if (pathBelowRoot == null)
            {
                throw new ArgumentNullException(nameof(pathBelowRoot));
            }

            var text = new StringBuilder(RootIdentifier);
            foreach (string name in pathBelowRoot)
            {
                text.Append('/').Append(name);
            }

            return text.ToString();
        }

        /// <summary>The key of the GameObject at <paramref name="pathBelowRoot"/>, before the collision number.</summary>
        public static string GameObjectKey(IReadOnlyList<string> pathBelowRoot)
        {
            return "Type:GameObject->" + GameObjectIdentifier(pathBelowRoot);
        }

        /// <summary>
        /// The key of the component of <paramref name="typeName"/> (such as "Transform" or
        /// "SkinnedMeshRenderer") on the GameObject at <paramref name="pathBelowRoot"/>.
        /// </summary>
        public static string ComponentKey(IReadOnlyList<string> pathBelowRoot, string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                throw new ArgumentException("A type name is required.", nameof(typeName));
            }

            return "Type:" + typeName + "->" + GameObjectIdentifier(pathBelowRoot) + "/" + typeName;
        }

        /// <summary>The key of the mesh named <paramref name="meshName"/>; meshes are keyed by name, not path.</summary>
        public static string MeshKey(string meshName)
        {
            return "Type:Mesh->" + (meshName ?? string.Empty);
        }

        /// <summary>The ID of <paramref name="key"/> with collision number <paramref name="collision"/> (usually 0).</summary>
        public static long FromKey(string key, int collision = 0)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            if (collision < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(collision));
            }

            byte[] bytes = Encoding.UTF8.GetBytes(key + collision.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return unchecked((long)Xxh64.Hash(bytes));
        }

        /// <summary>
        /// The IDs an object of a nested prefab instance may have in the instance's source, from its ID in the
        /// prefab holding the instance: Unity writes <c>(source ID ^ instance ID) &amp; long.MaxValue</c>, which loses
        /// the top bit, and IDs of model objects are hashes that may have it set; so both are returned. Pure.
        /// </summary>
        public static (long Clear, long Set) InSource(long idInPrefab, long instanceId)
        {
            long clear = (idInPrefab ^ instanceId) & long.MaxValue;
            return (clear, clear | long.MinValue);
        }

        /// <summary>
        /// The ID of <paramref name="key"/> that is not yet in <paramref name="taken"/>, starting at collision
        /// number 0, as Unity does while it walks a model. Adds the ID to <paramref name="taken"/>, which the
        /// caller owns for one model.
        /// </summary>
        public static long Assign(string key, ISet<long> taken)
        {
            if (taken == null)
            {
                throw new ArgumentNullException(nameof(taken));
            }

            for (int collision = 0; ; collision++)
            {
                long id = FromKey(key, collision);
                if (taken.Add(id))
                {
                    return id;
                }
            }
        }
    }
}
