using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>
    /// The outfits of the avatar on the stream (avatar outfits detailed design 5, 8): adding, removing, wearing, and
    /// body shape choices, each saved to the avatar's profile and put on by loading the avatar again, and the rows
    /// the avatar card shows.
    /// </summary>
    /// <remarks>Main thread only; reading packages and deleting folders run on other threads.</remarks>
    internal sealed class StreamedOutfits
    {
        /// <summary>What the outfits need of the avatar on the stream, owned by the avatar service.</summary>
        public interface IHost
        {
            /// <summary>Whether <paramref name="avatarId"/> is on the stream and not loading, so its outfits can change.</summary>
            bool IsOnStream(string avatarId);

            IAvatarModel Model { get; }

            StreamedAvatarProfile Profile { get; }

            /// <summary>The loader of the avatar on the stream if it can put outfits on, or null.</summary>
            IAvatarOutfitLoader OutfitLoader { get; }

            /// <summary>Loads the avatar again, wearing what its profile says.</summary>
            Task ReloadAsync(string avatarId, CancellationToken cancellationToken);
        }

        private readonly OutfitStore _store;
        private readonly OutfitImporter _importer;
        private readonly ILog _log;
        private readonly ObservableValue<IReadOnlyList<AvatarOutfitView>> _views = new ObservableValue<IReadOnlyList<AvatarOutfitView>>(Array.Empty<AvatarOutfitView>());
        private readonly ObservableValue<bool> _canWear = new ObservableValue<bool>(false);

        public StreamedOutfits(AvatarStore store, ISystemClock systemClock, ILog log)
        {
            _store = new OutfitStore(store);
            _importer = new OutfitImporter(_store, systemClock, log);
            _log = log;
        }

        public IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Views => _views;

        public IReadOnlyObservable<bool> CanWear => _canWear;

        /// <summary>The worn outfits of <paramref name="entry"/> to put on while it loads.</summary>
        public IReadOnlyList<OutfitRequest> RequestsOf(AvatarEntry entry)
        {
            return AvatarOutfits.Requests(entry.Profile, id => _store.PackagePathOf(entry.Id, id), id => _store.Exists(entry.Id, id));
        }

        /// <summary>
        /// Whether a change to the outfit <paramref name="outfitId"/> of <paramref name="avatarId"/> can be made:
        /// only to the avatar on the stream (<paramref name="onStream"/>) and an outfit of its profile. Pure.
        /// </summary>
        public static CrudResult CanChange(string avatarId, string outfitId, bool onStream, AvatarProfile profile)
        {
            if (!onStream)
            {
                return CrudResult.Fail(CrudError.Busy, $"Avatar {avatarId} is not on the stream.");
            }

            return AvatarOutfits.Find(profile, outfitId) == null
                ? CrudResult.Fail(CrudError.NotFound, $"Avatar {avatarId} has no outfit {outfitId}.")
                : CrudResult.Success;
        }

        public async Task<OutfitImportResult> AddAsync(
            IHost host,
            string avatarId,
            string path,
            Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
            Func<OutfitInfo, Task<bool>> confirm,
            CancellationToken cancellationToken)
        {
            // Outfits are fitted to the bones of the avatar as it is on the stream.
            IAvatarOutfitLoader loader = host.OutfitLoader;
            if (!host.IsOnStream(avatarId) || loader == null)
            {
                return OutfitImportResult.Failed(OutfitProblem.NoAvatar);
            }

            (OutfitImportResult result, AvatarOutfit outfit) = await _importer.AddAsync(
                host.Profile.Profile, loader, OutfitTarget.Of(host.Model), path, choose, confirm, cancellationToken);
            if (!result.Added)
            {
                return result;
            }

            if (!host.IsOnStream(avatarId))
            {
                // The avatar left the stream while the user decided; its profile is no longer kept here.
                _importer.TryDelete(avatarId, outfit.OutfitId);
                return OutfitImportResult.Failed(OutfitProblem.NoAvatar);
            }

            host.Profile.Save(AvatarOutfits.With(host.Profile.Profile, outfit), host.Model);
            await host.ReloadAsync(avatarId, cancellationToken);
            return result;
        }

        public async Task<CrudResult> RemoveAsync(IHost host, string avatarId, string outfitId, CancellationToken cancellationToken)
        {
            CrudResult result = await ChangeAsync(host, avatarId, outfitId, profile => AvatarOutfits.Without(profile, outfitId), cancellationToken);
            if (!result.Ok)
            {
                return result;
            }

            // After reloading, so no load reads the package while it is deleted.
            return await Task.Run(() => CrudResult.Run(() => _store.Delete(avatarId, outfitId), $"Deleting outfit {outfitId}"));
        }

        /// <summary>Saves the change and reloads the avatar wearing what it says; an outfit that then fails shows on its row.</summary>
        public async Task<CrudResult> ChangeAsync(IHost host, string avatarId, string outfitId, Func<AvatarProfile, AvatarProfile> change, CancellationToken cancellationToken)
        {
            CrudResult found = CanChange(avatarId, outfitId, host.IsOnStream(avatarId), host.Profile.Profile);
            if (!found.Ok)
            {
                return found;
            }

            host.Profile.Save(change(host.Profile.Profile), host.Model);
            await host.ReloadAsync(avatarId, cancellationToken);
            return CrudResult.Success;
        }

        /// <summary>Shows the outfits of <paramref name="profile"/> as <paramref name="model"/> wears them; none without a profile.</summary>
        public void Show(AvatarProfile profile, IAvatarModel model, bool canWear)
        {
            string avatarId = profile?.AvatarId;
            _canWear.Value = canWear && model != null && profile != null;
            _views.Value = avatarId == null
                ? Array.Empty<AvatarOutfitView>()
                : AvatarOutfits.Views(profile, (model as IAvatarOutfits)?.Outfits, id => _store.Exists(avatarId, id));
        }

        /// <summary>Records how each outfit went when the avatar came on the stream.</summary>
        public void Log(string avatarId, IAvatarModel model)
        {
            foreach (OutfitLoadState state in (model as IAvatarOutfits)?.Outfits ?? Array.Empty<OutfitLoadState>())
            {
                if (state.Loaded)
                {
                    _log?.Information($"Avatar {avatarId} wears outfit {state.OutfitId}: {state.MatchedBones} bones matched, {state.UnmatchedBones} its own, {state.Shapes.Count} body shapes.");
                }
                else
                {
                    _log?.Warning($"Avatar {avatarId} shows without outfit {state.OutfitId}, which could not be put on: {state.Detail}");
                }
            }
        }
    }
}
