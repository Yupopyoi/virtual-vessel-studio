using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.State;

namespace VirtualVessel.Avatar
{
    public enum AvatarState
    {
        /// <summary>No avatar is chosen.</summary>
        None,

        Loading,

        Ready,

        /// <summary>The chosen avatar could not be loaded; <see cref="IAvatarService.Problem"/> says why.</summary>
        Error,
    }

    /// <summary>
    /// What other modules use (avatar detailed design 5.1): the registered avatars and the one in use.
    /// All members are used on the main thread; file work runs on other threads.
    /// </summary>
    public interface IAvatarService
    {
        /// <summary>Registered avatars, oldest first, including ones that cannot be loaded.</summary>
        IReadOnlyObservable<IReadOnlyList<AvatarEntry>> Avatars { get; }

        /// <summary>The avatar in use, or null.</summary>
        IReadOnlyObservable<string> CurrentAvatarId { get; }

        IReadOnlyObservable<AvatarState> State { get; }

        /// <summary>The latest problem to show; None after a success.</summary>
        IReadOnlyObservable<AvatarProblem> Problem { get; }

        /// <summary>
        /// The avatar on the stream's height, from its feet to the top of its head in the reference pose, in meters;
        /// null without one (avatar detailed design 6.5). Stage frames the avatar with it.
        /// </summary>
        IReadOnlyObservable<float?> Height { get; }

        /// <summary>File extensions that can be registered, such as ".vrm", for the file-picking screen.</summary>
        IReadOnlyList<string> Extensions { get; }

        /// <summary>
        /// Registers a model file (avatar detailed design 6.2). <paramref name="confirm"/> is shown the
        /// model's information and conditions before it is registered; false declines. The first avatar
        /// registered is put into use.
        /// </summary>
        /// <param name="choose">Asks which avatar to register when the file holds several usable ones; a null answer cancels. Null takes the first.</param>
        Task<AvatarImportResult> ImportAsync(
            string path,
            Func<AvatarModelInfo, Task<bool>> confirm,
            CancellationToken cancellationToken,
            Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null);

        /// <summary>
        /// Loads the avatar and puts it on the stream in place of the current one, which stays if loading
        /// fails. Null takes the current avatar away.
        /// </summary>
        Task SelectAsync(string avatarId, CancellationToken cancellationToken);

        /// <summary>Unregisters the avatar and deletes its folder; the UI asks first.</summary>
        Task RemoveAsync(string avatarId, CancellationToken cancellationToken);

        /// <summary>How strongly the user's face moves the avatar (avatar detailed design 7.4). Never null.</summary>
        IReadOnlyObservable<FaceTuning> FaceTuning { get; }

        /// <summary>Applies <paramref name="tuning"/> from the next observation and saves it.</summary>
        void SetFaceTuning(FaceTuning tuning);

        /// <summary>
        /// What the user can change on the avatar on the stream, kept in its avatar-profile.json (VRChat avatar
        /// import detailed design 6.11): its secondary motion and which clips its expressions show. Null
        /// without an avatar on the stream.
        /// </summary>
        IReadOnlyObservable<AvatarAdjustments> Adjustments { get; }

        /// <summary>Applies to the avatar on the stream at once and saves it with that avatar; nothing without one.</summary>
        void SetSway(SwayTuning tuning);

        /// <summary>Shows <paramref name="clip"/> (null for none) for <paramref name="expression"/> and saves it with the avatar.</summary>
        void SetExpressionClip(AvatarExpression expression, string clip);

        /// <summary>Draws the material <paramref name="key"/> with <paramref name="change"/> (null for the author's) and saves it with the avatar.</summary>
        void SetMaterialLook(string key, MaterialLookOverride change);

        /// <summary>Shows or hides the mesh at <paramref name="path"/> and saves it with the avatar.</summary>
        void SetMeshShown(string path, bool shown);

        /// <summary>How strongly the user's fingers bend the avatar's; the user's, kept when the avatar changes.</summary>
        IReadOnlyObservable<FingerTuning> FingerTuning { get; }

        /// <summary>Applies at once and is saved.</summary>
        void SetFingerTuning(FingerTuning tuning);

        /// <summary>
        /// What the avatar's face shows this frame, for showing the result of tuning; null without an
        /// avatar. Rewritten every frame, so read it within the frame and do not keep it.
        /// </summary>
        FaceTarget Face { get; }

        /// <summary>
        /// What the avatar's upper body shows this frame, for comparing it with tracking on the Diagnostics
        /// screen; null without an avatar. Rewritten every frame, so read it within the frame and do not keep it.
        /// </summary>
        BodyTarget Body { get; }
    }

    /// <summary>Where the avatar goes on the stream: its Unity layer (Video) and spawn point (Stage).</summary>
    public readonly struct AvatarPlacement
    {
        public AvatarPlacement(int layer, Pose spawn)
        {
            Layer = layer;
            Spawn = spawn;
        }

        public int Layer { get; }

        public Pose Spawn { get; }
    }
}
