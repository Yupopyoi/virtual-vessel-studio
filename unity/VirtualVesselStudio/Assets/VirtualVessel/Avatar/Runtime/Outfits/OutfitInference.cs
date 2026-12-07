using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>
    /// How an outfit without Modular Avatar is fitted (avatar outfits detailed design 6.4): its object named
    /// like the avatar's hips, apart from a prefix and suffix, is its hips, and its parent is matched to the
    /// avatar's hips' parent, as Modular Avatar's InferPrefixSuffix does. Pure.
    /// </summary>
    public static class OutfitInference
    {
        // An outfit's hips sit near its root ("Armature/Hips", "Armature.001/Armature/Hips"); some outfits nest
        // their armature a few times ("Armature/Armature_1/Armature_2/Armature_3/Hips").
        private const int MaxDepth = 6;

        /// <summary>
        /// The merge for an outfit whose objects are at <paramref name="outfitPaths"/> (under its root), onto an
        /// avatar whose hips are at <paramref name="avatarHipsPath"/>; null when the outfit has no such hips. When
        /// the outfit has several (a stub chain holding colliders beside its armature), the one under which most
        /// bones fit the avatar's objects at <paramref name="avatarPaths"/> wins, then the one nearest the root.
        /// </summary>
        public static OutfitMerge Infer(IEnumerable<string> outfitPaths, string avatarHipsPath, IReadOnlyCollection<string> avatarPaths = null)
        {
            if (outfitPaths == null || string.IsNullOrEmpty(avatarHipsPath))
            {
                return null;
            }

            string hips = Name(avatarHipsPath);
            string avatarParent = Parent(avatarHipsPath);
            List<string> all = outfitPaths.Where(p => !string.IsNullOrEmpty(p)).ToList();
            List<string> shallow = all.Where(p => Depth(p) <= MaxDepth).ToList();
            ISet<string> avatar = avatarPaths == null ? null : AsSet(avatarPaths);
            OutfitMerge MergeAt(string found)
            {
                string name = Name(found);
                int at = name.IndexOf(hips, StringComparison.Ordinal);
                return new OutfitMerge(Parent(found), avatarParent, name.Substring(0, at), name.Substring(at + hips.Length));
            }

            int Matches(string found) => avatar == null ? 0 : Matched(all, MergeAt(found), avatar);

            // The same name first, then one that contains it. Names match exactly, as bones are matched by exact name.
            string best = Best(shallow.Where(p => Name(p) == hips), Matches)
                ?? Best(shallow.Where(p => Name(p).IndexOf(hips, StringComparison.Ordinal) >= 0), Matches);
            return best == null ? null : MergeAt(best);
        }

        private static string Best(IEnumerable<string> found, Func<string, int> matches)
        {
            return found
                .OrderByDescending(matches).ThenBy(Depth).ThenBy(p => p.Length).ThenBy(p => p, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        /// <summary>
        /// The share of the outfit's bones under <paramref name="merge"/> that fit an object of the avatar's at
        /// <paramref name="avatarPaths"/>, 0 to 1 (see <see cref="MatchedCount"/>).
        /// </summary>
        public static float Match(IEnumerable<string> outfitPaths, OutfitMerge merge, IReadOnlyCollection<string> avatarPaths)
        {
            if (merge == null || outfitPaths == null || avatarPaths == null)
            {
                return 0f;
            }

            int bones = Below(outfitPaths, merge.OutfitPath).Count();
            return bones == 0 ? 0f : (float)MatchedCount(outfitPaths, merge, avatarPaths) / bones;
        }

        /// <summary>
        /// How many of the outfit's bones under <paramref name="merge"/> fit an avatar object as
        /// <see cref="OutfitAssembler"/> matches them: each name along the way, without the prefix and suffix, is
        /// the name of the avatar's object at the same place below the merge's target.
        /// </summary>
        public static int MatchedCount(IEnumerable<string> outfitPaths, OutfitMerge merge, IReadOnlyCollection<string> avatarPaths)
        {
            return merge == null || outfitPaths == null || avatarPaths == null ? 0 : Matched(outfitPaths, merge, AsSet(avatarPaths));
        }

        private static int Matched(IEnumerable<string> outfitPaths, OutfitMerge merge, ISet<string> avatarPaths)
        {
            string root = merge.OutfitPath;
            string target = merge.AvatarPath ?? string.Empty;
            int count = 0;
            foreach (string path in Below(outfitPaths, root))
            {
                string[] below = (root.Length == 0 ? path : path.Substring(root.Length + 1)).Split('/');
                string[] stripped = below.Select(n => OutfitAssembler.StripName(n, merge.Prefix, merge.Suffix)).ToArray();
                if (stripped.All(n => n != null) && avatarPaths.Contains(target.Length == 0 ? string.Join("/", stripped) : target + "/" + string.Join("/", stripped)))
                {
                    count++;
                }
            }

            return count;
        }

        private static ISet<string> AsSet(IReadOnlyCollection<string> paths)
        {
            return paths as ISet<string> ?? new HashSet<string>(paths, StringComparer.Ordinal);
        }

        private static IEnumerable<string> Below(IEnumerable<string> paths, string root)
        {
            return paths.Where(p => root.Length == 0 ? p.Length > 0 : p.StartsWith(root + "/", StringComparison.Ordinal));
        }

        public static string Name(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash < 0 ? path : path.Substring(slash + 1);
        }

        public static string Parent(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash < 0 ? string.Empty : path.Substring(0, slash);
        }

        private static int Depth(string path)
        {
            return path.Count(c => c == '/') + 1;
        }
    }
}
