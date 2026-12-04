using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Avatar.Outfits;

namespace VirtualVessel.Avatar
{
    /// <summary>How an added outfit of the avatar on the stream stands, for its row on the avatar card.</summary>
    public enum AvatarOutfitStatus
    {
        /// <summary>Worn and on the avatar.</summary>
        Worn,

        /// <summary>Added but taken off.</summary>
        Off,

        /// <summary>Worn, but it could not be put on; the avatar shows without it (avatar outfits detailed design 12).</summary>
        Failed,

        /// <summary>Its stored file is gone; the row suggests removing it (12).</summary>
        Missing,

        /// <summary>Worn, and the avatar is being loaded again to put it on; not a failure yet.</summary>
        Loading,
    }

    /// <summary>One body shape an outfit changes, and the user's choice for it.</summary>
    public sealed class AvatarOutfitShapeView
    {
        public AvatarOutfitShapeView(string shape, bool deletes, bool on)
        {
            Shape = shape ?? string.Empty;
            Deletes = deletes;
            On = on;
        }

        /// <summary>The avatar's BlendShape name.</summary>
        public string Shape { get; }

        /// <summary>True when the outfit hides the skin under it; false when it only bends the body.</summary>
        public bool Deletes { get; }

        public bool On { get; }
    }

    /// <summary>One added outfit of the avatar on the stream, for the avatar card.</summary>
    public sealed class AvatarOutfitView
    {
        public AvatarOutfitView(string outfitId, string displayName, AvatarOutfitStatus status, IReadOnlyList<AvatarOutfitShapeView> shapes)
        {
            OutfitId = outfitId;
            DisplayName = displayName ?? string.Empty;
            Status = status;
            Shapes = shapes ?? Array.Empty<AvatarOutfitShapeView>();
        }

        public string OutfitId { get; }

        public string DisplayName { get; }

        public AvatarOutfitStatus Status { get; }

        /// <summary>The body shapes it changes; empty unless it is on the avatar.</summary>
        public IReadOnlyList<AvatarOutfitShapeView> Shapes { get; }
    }

    /// <summary>
    /// The outfits of an avatar's profile and what changes them (avatar outfits detailed design 6.2). Every
    /// change returns a new profile; nothing here touches files or the avatar. Pure.
    /// </summary>
    public static class AvatarOutfits
    {
        /// <summary>The outfit <paramref name="outfitId"/> of <paramref name="profile"/>, or null.</summary>
        public static AvatarOutfit Find(AvatarProfile profile, string outfitId)
        {
            return profile?.Outfits?.FirstOrDefault(o => o != null && o.OutfitId == outfitId);
        }

        /// <summary>A copy of <paramref name="profile"/> with <paramref name="outfit"/> added last.</summary>
        public static AvatarProfile With(AvatarProfile profile, AvatarOutfit outfit)
        {
            AvatarProfile copy = profile.Clone();
            copy.Outfits.Add(outfit.Clone());
            return copy;
        }

        /// <summary>A copy of <paramref name="profile"/> without the outfit <paramref name="outfitId"/>.</summary>
        public static AvatarProfile Without(AvatarProfile profile, string outfitId)
        {
            AvatarProfile copy = profile.Clone();
            copy.Outfits.RemoveAll(o => o.OutfitId == outfitId);
            return copy;
        }

        /// <summary>A copy of <paramref name="profile"/> with the outfit <paramref name="outfitId"/> put on or taken off.</summary>
        public static AvatarProfile Worn(AvatarProfile profile, string outfitId, bool worn)
        {
            AvatarProfile copy = profile.Clone();
            AvatarOutfit outfit = Find(copy, outfitId);
            if (outfit != null)
            {
                outfit.Worn = worn;
            }

            return copy;
        }

        /// <summary>
        /// A copy of <paramref name="profile"/> with the user's choice for <paramref name="shape"/> of the outfit: on
        /// keeps the outfit's change (the default, so it is not kept), off leaves the avatar's shape as it is (0).
        /// </summary>
        public static AvatarProfile WithShape(AvatarProfile profile, string outfitId, string shape, bool on)
        {
            AvatarProfile copy = profile.Clone();
            AvatarOutfit outfit = Find(copy, outfitId);
            if (outfit != null && shape != null)
            {
                if (on)
                {
                    outfit.Shapes.Remove(shape);
                }
                else
                {
                    outfit.Shapes[shape] = 0f;
                }
            }

            return copy;
        }

        /// <summary>Whether a choice of <see cref="AvatarOutfit.Shapes"/> keeps the outfit's change of the shape.</summary>
        public static bool IsOn(IReadOnlyDictionary<string, float> shapes, string shape)
        {
            return shapes == null || !shapes.TryGetValue(shape, out float value) || value > 0f;
        }

        /// <summary>
        /// The worn outfits of <paramref name="profile"/> to put on while loading, oldest first; ones whose file
        /// <paramref name="exists"/> says is gone are left out.
        /// </summary>
        public static IReadOnlyList<OutfitRequest> Requests(AvatarProfile profile, Func<string, string> packagePathOf, Func<string, bool> exists)
        {
            var requests = new List<OutfitRequest>();
            foreach (AvatarOutfit outfit in profile?.Outfits ?? new List<AvatarOutfit>())
            {
                if (outfit != null && outfit.Worn && AvatarStore.IsId(outfit.OutfitId) && exists(outfit.OutfitId))
                {
                    requests.Add(new OutfitRequest(outfit.OutfitId, packagePathOf(outfit.OutfitId), outfit.PrefabGuid, outfit.Shapes));
                }
            }

            return requests;
        }

        /// <summary>
        /// The rows of the avatar card: each outfit of <paramref name="profile"/> with how loading went
        /// (<paramref name="states"/>, from the model) and whether its file <paramref name="exists"/>. A worn outfit the
        /// model has no state for was put on after the model loaded, so it is loading, not failed.
        /// </summary>
        public static IReadOnlyList<AvatarOutfitView> Views(AvatarProfile profile, IReadOnlyList<OutfitLoadState> states, Func<string, bool> exists)
        {
            var views = new List<AvatarOutfitView>();
            foreach (AvatarOutfit outfit in profile?.Outfits ?? new List<AvatarOutfit>())
            {
                if (outfit == null)
                {
                    continue;
                }

                OutfitLoadState state = states?.FirstOrDefault(s => s.OutfitId == outfit.OutfitId);
                AvatarOutfitStatus status = !exists(outfit.OutfitId) ? AvatarOutfitStatus.Missing
                    : !outfit.Worn ? AvatarOutfitStatus.Off
                    : state == null ? AvatarOutfitStatus.Loading
                    : state.Loaded ? AvatarOutfitStatus.Worn
                    : AvatarOutfitStatus.Failed;
                IReadOnlyList<AvatarOutfitShapeView> shapes = status == AvatarOutfitStatus.Worn
                    ? state.Shapes.Select(s => new AvatarOutfitShapeView(s.Shape, s.Delete, s.Applied)).ToList()
                    : (IReadOnlyList<AvatarOutfitShapeView>)Array.Empty<AvatarOutfitShapeView>();
                views.Add(new AvatarOutfitView(outfit.OutfitId, outfit.DisplayName, status, shapes));
            }

            return views;
        }
    }
}
