using System.Collections.Generic;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>What the backdrop behind the avatar shows (Stage detailed design 7.5).</summary>
    public enum BackdropKind
    {
        /// <summary>The picture drawn in code (<see cref="DefaultBackdrop"/>).</summary>
        Default,

        /// <summary>A picture file the user added (PNG or JPEG).</summary>
        Image,

        /// <summary>A video file the user added, looped without sound.</summary>
        Video,

        /// <summary>A moving picture drawn by one of the app's shaders.</summary>
        Animated,
    }

    /// <summary>Why the backdrop could not show what was chosen; it shows the default picture meanwhile.</summary>
    public enum BackdropProblem
    {
        None,

        /// <summary>The file cannot be read as a picture or a video.</summary>
        Unreadable,

        /// <summary>The file is larger than the backdrop takes.</summary>
        TooLarge,

        /// <summary>The copy in the project's folder cannot be written or is gone.</summary>
        StorageFailed,
    }

    /// <summary>The backdrop as the settings screen shows it.</summary>
    public readonly struct BackdropState
    {
        public BackdropState(BackdropKind kind, string imageName, string videoName, string animatedId, BackdropProblem problem)
        {
            Kind = kind;
            ImageName = imageName;
            VideoName = videoName;
            AnimatedId = animatedId;
            Problem = problem;
        }

        public BackdropKind Kind { get; }

        /// <summary>The name of the picture file as the user chose it; null before one was added.</summary>
        public string ImageName { get; }

        /// <summary>The name of the video file as the user chose it; null before one was added.</summary>
        public string VideoName { get; }

        /// <summary>The moving picture's id (<see cref="BackdropRules.AnimatedIds"/>).</summary>
        public string AnimatedId { get; }

        public BackdropProblem Problem { get; }
    }

    /// <summary>
    /// The backdrop behind the avatar, until Stage Scenes bring their own (Stage detailed design 7.5). It can be
    /// changed while streaming (system design 11.9). Main thread only.
    /// </summary>
    public interface IStageBackdrop
    {
        IReadOnlyObservable<BackdropState> State { get; }

        /// <summary>
        /// Copies a picture or video file into the project's folder and shows it. Invalid for another kind or
        /// extension, StorageFailed when the copy cannot be made; a file that cannot be shown sets the problem.
        /// </summary>
        Task<CrudResult> AddFileAsync(BackdropKind kind, string path);

        /// <summary>Shows a kind; the picture and video need a file added before (NotFound otherwise).</summary>
        CrudResult Use(BackdropKind kind);

        /// <summary>Shows one of the moving pictures; Invalid for an unknown id.</summary>
        CrudResult UseAnimated(string id);
    }
}
