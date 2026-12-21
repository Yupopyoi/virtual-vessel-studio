using System.Collections.Generic;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// One registered avatar's avatar-profile.json (avatar detailed design 6.3). Property names become
    /// the camelCase JSON field names. Fields this version does not know, such as later settings, are
    /// kept by the store.
    /// </summary>
    public sealed class AvatarProfile
    {
        public const int SchemaVersion = 1;
        public const string FileName = "avatar-profile.json";

        public string AvatarId { get; set; }

        /// <summary>The model's name from the file at registration; the user may change it.</summary>
        public string DisplayName { get; set; }

        public string Format { get; set; }

        public string FormatVersion { get; set; }

        public bool Converted { get; set; }

        /// <summary>The picked file's name, for reference only; never used to load (system design 7.11).</summary>
        public string SourceFileName { get; set; }

        public string Sha256 { get; set; }

        /// <summary>UTC, ISO 8601.</summary>
        public string ImportedAt { get; set; }

        /// <summary>The thumbnail's file name in the avatar's folder, or null when there is none.</summary>
        public string Thumbnail { get; set; }

        public AvatarLicense License { get; set; } = new AvatarLicense();

        /// <summary>The user's change to the avatar's secondary motion; neutral in profiles written before it existed.</summary>
        public SwayTuning Sway { get; set; } = new SwayTuning();

        /// <summary>
        /// The user's amount of each movement of standing still (avatar detailed design 7.9); profiles written
        /// before it existed take the defaults.
        /// </summary>
        public IdleTuning Idle { get; set; } = new IdleTuning();

        /// <summary>What only a VRChat avatar keeps (VRChat avatar import detailed design 6.11); null for other formats.</summary>
        public AvatarVrchatProfile Vrchat { get; set; }

        /// <summary>The user's change to each material's look, by material key (6.11); a material left out keeps the author's.</summary>
        public Dictionary<string, MaterialLookOverride> Appearance { get; set; } = new Dictionary<string, MaterialLookOverride>();

        /// <summary>The outfits added to this avatar, oldest first (avatar outfits detailed design 6.2); empty in older profiles.</summary>
        public List<AvatarOutfit> Outfits { get; set; } = new List<AvatarOutfit>();

        public AvatarProfile Clone()
        {
            var copy = (AvatarProfile)MemberwiseClone();
            copy.License = License?.Clone() ?? new AvatarLicense();
            copy.Sway = SwayTuning.Normalized(Sway);
            copy.Idle = IdleTuning.Normalized(Idle);
            copy.Vrchat = Vrchat?.Clone();
            copy.Appearance = new Dictionary<string, MaterialLookOverride>();
            foreach (KeyValuePair<string, MaterialLookOverride> pair in Appearance ?? new Dictionary<string, MaterialLookOverride>())
            {
                if (pair.Value != null)
                {
                    copy.Appearance[pair.Key] = pair.Value.Clone();
                }
            }

            copy.Outfits = new List<AvatarOutfit>();
            foreach (AvatarOutfit outfit in Outfits ?? new List<AvatarOutfit>())
            {
                if (outfit != null)
                {
                    copy.Outfits.Add(outfit.Clone());
                }
            }

            return copy;
        }
    }

    /// <summary>
    /// One outfit added to an avatar, in its avatar-profile.json (avatar outfits detailed design 6.2). Its package
    /// is kept in <c>outfits/&lt;OutfitId&gt;/source.unitypackage</c> of the avatar's folder. Which of its meshes show
    /// is kept with the avatar's own meshes (<see cref="AvatarVrchatProfile.Meshes"/>).
    /// </summary>
    public sealed class AvatarOutfit
    {
        /// <summary>A GUID in the N format, like avatar ids, so it is a safe folder name.</summary>
        public string OutfitId { get; set; }

        /// <summary>The outfit's prefab name at adding.</summary>
        public string DisplayName { get; set; }

        /// <summary>The picked file's name, for reference only.</summary>
        public string SourceFileName { get; set; }

        public string Sha256 { get; set; }

        /// <summary>UTC, ISO 8601.</summary>
        public string ImportedAt { get; set; }

        /// <summary>The outfit's prefab in the package.</summary>
        public string PrefabGuid { get; set; }

        /// <summary>Whether the avatar wears it.</summary>
        public bool Worn { get; set; } = true;

        /// <summary>The user's choice for the body shapes the outfit changes: 0 leaves a shape as the avatar has it.</summary>
        public Dictionary<string, float> Shapes { get; set; } = new Dictionary<string, float>();

        public AvatarOutfit Clone()
        {
            var copy = (AvatarOutfit)MemberwiseClone();
            copy.Shapes = new Dictionary<string, float>(Shapes ?? new Dictionary<string, float>());
            return copy;
        }
    }

    /// <summary>The "vrchat" part of a VRChat avatar's profile (VRChat avatar import detailed design 6.11).</summary>
    public sealed class AvatarVrchatProfile
    {
        /// <summary>
        /// The clip the user chose for each expression, by the expression's name in lower case ("happy");
        /// an empty name shows none. An expression left out shows the clip guessed from the names.
        /// </summary>
        public Dictionary<string, string> Expressions { get; set; } = new Dictionary<string, string>();

        /// <summary>Whether each mesh shows, by its path under the avatar, where the user chose; others show as the prefab does.</summary>
        public Dictionary<string, bool> Meshes { get; set; } = new Dictionary<string, bool>();

        /// <summary>The avatar of the package the user registered (its prefab's GUID); null for the first full one.</summary>
        public string PrefabGuid { get; set; }

        public AvatarVrchatProfile Clone()
        {
            return new AvatarVrchatProfile
            {
                PrefabGuid = PrefabGuid,
                Expressions = new Dictionary<string, string>(Expressions ?? new Dictionary<string, string>()),
                Meshes = new Dictionary<string, bool>(Meshes ?? new Dictionary<string, bool>()),
            };
        }

        /// <summary>The key of <paramref name="expression"/> in <see cref="Expressions"/>. Pure.</summary>
        public static string KeyOf(AvatarExpression expression)
        {
            return expression.ToString().ToLowerInvariant();
        }
    }

    /// <summary>What moves the avatar (avatar detailed design 7.12).</summary>
    public enum AvatarMotion
    {
        /// <summary>The person, through tracking.</summary>
        Tracking,

        /// <summary>The automatic motion, without tracking.</summary>
        Auto,
    }

    /// <summary>The avatar to use, as written in avatar-settings.json (avatar detailed design 10).</summary>
    public sealed class AvatarSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "avatar-settings.json";

        /// <summary>No avatar is shown when null.</summary>
        public string CurrentAvatarId { get; set; }

        /// <summary>
        /// How strongly the user's face moves the avatar (avatar detailed design 7.4). The user's, not an
        /// avatar's, so it stays when the avatar changes. Files written before it existed read the defaults.
        /// </summary>
        public FaceTuning Face { get; set; } = new FaceTuning();

        /// <summary>How strongly the user's fingers bend the avatar's (avatar detailed design 7.5). The same; files without it read the defaults.</summary>
        public FingerTuning Fingers { get; set; } = new FingerTuning();

        /// <summary>What moves the avatar (avatar detailed design 7.12); files without it read tracking, as before it existed.</summary>
        public AvatarMotion Motion { get; set; } = AvatarMotion.Tracking;

        public AvatarSettings Clone()
        {
            var copy = (AvatarSettings)MemberwiseClone();
            copy.Face = Face?.Clone() ?? new FaceTuning();
            copy.Fingers = FingerTuning.Normalized(Fingers);
            return copy;
        }
    }

    /// <summary>A registered avatar as listed for the user.</summary>
    public sealed class AvatarEntry
    {
        public AvatarEntry(string id, AvatarProfile profile, string thumbnailPath)
        {
            Id = id;
            Profile = profile;
            ThumbnailPath = thumbnailPath;
        }

        public string Id { get; }

        /// <summary>Null when avatar-profile.json could not be read; the avatar cannot be loaded then (6.1).</summary>
        public AvatarProfile Profile { get; }

        public bool IsUsable => Profile != null;

        /// <summary>The thumbnail's full path, or null when there is none.</summary>
        public string ThumbnailPath { get; }

        public string DisplayName => Profile?.DisplayName ?? string.Empty;
    }

    internal static class AvatarEntries
    {
        /// <summary>The registered avatar with <paramref name="sha256"/>, or null. Pure.</summary>
        public static AvatarEntry FindBySha256(IReadOnlyList<AvatarEntry> entries, string sha256)
        {
            foreach (AvatarEntry entry in entries)
            {
                if (entry.Profile?.Sha256 != null && string.Equals(entry.Profile.Sha256, sha256, System.StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>The avatar with <paramref name="id"/>, or null. Pure.</summary>
        public static AvatarEntry Find(IReadOnlyList<AvatarEntry> entries, string id)
        {
            if (id == null)
            {
                return null;
            }

            foreach (AvatarEntry entry in entries)
            {
                if (entry.Id == id)
                {
                    return entry;
                }
            }

            return null;
        }
    }
}
