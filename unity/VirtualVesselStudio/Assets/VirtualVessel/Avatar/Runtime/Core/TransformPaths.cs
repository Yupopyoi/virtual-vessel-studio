using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>Paths of objects in a built avatar, as prefabs, clips, and outfits name them.</summary>
    public static class TransformPaths
    {
        /// <summary>
        /// The names from below <paramref name="root"/> down to <paramref name="transform"/>, joined by "/"
        /// ("Armature/Hips"); empty for the root itself. Reads the hierarchy only.
        /// </summary>
        public static string PathUnder(Transform transform, Transform root)
        {
            var names = new List<string>();
            for (Transform t = transform; t != null && t != root; t = t.parent)
            {
                names.Insert(0, t.name);
            }

            return string.Join("/", names);
        }
    }
}
