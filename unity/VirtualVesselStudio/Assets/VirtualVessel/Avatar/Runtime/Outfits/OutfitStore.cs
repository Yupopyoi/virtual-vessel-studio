using System;
using System.IO;
using System.Threading;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>
    /// The outfits' folders of an avatar (avatar outfits detailed design 6.1, system design 7.11):
    /// <c>Avatars/&lt;AvatarId&gt;/outfits/&lt;OutfitId&gt;/source.unitypackage</c>. The package is kept as
    /// distributed and assembled on every load. Removing the avatar's folder removes its outfits with it.
    /// </summary>
    /// <remarks>Every call touches the file system; call it off the main thread where it may take long.</remarks>
    public sealed class OutfitStore
    {
        public const string FolderName = "outfits";
        public const string PackageFileName = "source.unitypackage";

        private readonly AvatarStore _avatars;

        public OutfitStore(AvatarStore avatars)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
        }

        public string FolderOf(string avatarId, string outfitId)
        {
            // Ids come from profiles too; one that is not an id could point outside the folder.
            if (!AvatarStore.IsId(outfitId))
            {
                throw new ArgumentException($"'{outfitId}' is not an outfit id.", nameof(outfitId));
            }

            return Path.Combine(_avatars.FolderOf(avatarId), FolderName, outfitId);
        }

        public string PackagePathOf(string avatarId, string outfitId)
        {
            return Path.Combine(FolderOf(avatarId, outfitId), PackageFileName);
        }

        public bool Exists(string avatarId, string outfitId)
        {
            return AvatarStore.IsId(outfitId) && File.Exists(PackagePathOf(avatarId, outfitId));
        }

        /// <summary>Copies the picked package in as the outfit's and returns its SHA-256.</summary>
        public string CopyIn(string sourcePath, string avatarId, string outfitId, CancellationToken cancellationToken)
        {
            string folder = FolderOf(avatarId, outfitId);
            Directory.CreateDirectory(folder);
            return AvatarStore.CopyHashed(sourcePath, Path.Combine(folder, PackageFileName), cancellationToken);
        }

        public void Delete(string avatarId, string outfitId)
        {
            string folder = FolderOf(avatarId, outfitId);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
