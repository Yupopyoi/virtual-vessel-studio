using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Loads one model format (avatar detailed design 4, system design 7.3). The only place that knows a
    /// format's library; the rest of Avatar sees <see cref="IAvatarModel"/>.
    /// </summary>
    public interface IAvatarLoader
    {
        /// <summary>Such as "vrm"; written to the profile.</summary>
        string Format { get; }

        /// <summary>File extensions with the dot, in lower case, such as ".vrm".</summary>
        IReadOnlyList<string> Extensions { get; }

        /// <summary>
        /// Builds the avatar from a file, hidden. Starts on the main thread and spreads the work over
        /// several frames.
        /// </summary>
        /// <exception cref="AvatarLoadException">The file cannot be loaded; nothing is left behind.</exception>
        /// <exception cref="OperationCanceledException">Canceled; nothing is left behind.</exception>
        Task<IAvatarModel> LoadAsync(string path, CancellationToken cancellationToken);
    }

    /// <summary>What went wrong with an avatar, as shown to the user (avatar detailed design 11).</summary>
    public enum AvatarProblem
    {
        None,

        /// <summary>The file is not a model this application reads.</summary>
        NotVrm,

        TooLarge,

        /// <summary>The model lacks a required humanoid bone (8.2).</summary>
        MissingBones,

        LoadFailed,

        /// <summary>The same file is already registered.</summary>
        AlreadyImported,

        /// <summary>The avatar's files could not be written or read; check free space at the save location.</summary>
        StorageFailed,

        /// <summary>A unitypackage that cannot be read: broken, or not a unitypackage.</summary>
        NotPackage,

        /// <summary>A package with no avatar in it.</summary>
        NoAvatar,

        /// <summary>The avatar's model has no Humanoid mapping, so it cannot move with tracking.</summary>
        NotHumanoid,
    }

    /// <summary>
    /// A loader whose files may hold several avatars, such as a unitypackage with a full and a Quest version
    /// (VRChat avatar import detailed design 6.2). Registering lists them and keeps the user's choice in the
    /// profile; loading builds the one chosen.
    /// </summary>
    public interface IAvatarVariantLoader
    {
        /// <summary>The avatars in the file, the full versions first.</summary>
        Task<IReadOnlyList<AvatarCandidate>> FindVariantsAsync(string path, CancellationToken cancellationToken);

        /// <summary>Builds the avatar <paramref name="variant"/> (an <see cref="AvatarCandidate.Id"/>); null builds the first full one.</summary>
        Task<IAvatarModel> LoadAsync(string path, string variant, CancellationToken cancellationToken);
    }

    /// <summary>A model that cannot be loaded, with the problem to show.</summary>
    public sealed class AvatarLoadException : Exception
    {
        public AvatarLoadException(AvatarProblem problem, string message, Exception innerException = null)
            : base(message, innerException)
        {
            Problem = problem;
        }

        public AvatarProblem Problem { get; }
    }
}
