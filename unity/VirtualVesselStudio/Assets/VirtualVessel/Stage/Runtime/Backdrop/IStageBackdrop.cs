using System.Collections.Generic;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>What the backdrop behind the avatar shows (Stage detailed design 7.5).</summary>
    public enum BackdropKind
    {
        /// <summary>One of the app's pictures, drawn in code (<see cref="DefaultBackdrop"/>); the first is the default.</summary>
        ImageSample,

        /// <summary>One of the app's moving pictures, drawn by its shaders.</summary>
        VideoSample,

        /// <summary>A picture file the user added (PNG or JPEG).</summary>
        Image,

        /// <summary>A video file the user added, looped without sound.</summary>
        Video,
    }

    /// <summary>Why the backdrop could not show what was chosen; it shows the default picture sample meanwhile.</summary>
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
        public BackdropState(BackdropKind kind, string imageName, string videoName, string imageSample, string videoSample, BackdropProblem problem)
        {
            Kind = kind;
            ImageName = imageName;
            VideoName = videoName;
            ImageSample = imageSample;
            VideoSample = videoSample;
            Problem = problem;
        }

        public BackdropKind Kind { get; }

        /// <summary>The name of the picture file as the user chose it; null when there is none.</summary>
        public string ImageName { get; }

        /// <summary>The name of the video file as the user chose it; null when there is none.</summary>
        public string VideoName { get; }

        /// <summary>The picture sample's id (<see cref="BackdropRules.ImageSampleIds"/>).</summary>
        public string ImageSample { get; }

        /// <summary>The moving sample's id (<see cref="BackdropRules.VideoSampleIds"/>).</summary>
        public string VideoSample { get; }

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

        /// <summary>Shows one of the samples of <paramref name="kind"/> (a sample kind); Invalid for another kind or an unknown id.</summary>
        CrudResult UseSample(BackdropKind kind, string id);

        /// <summary>
        /// Deletes the copy of the picture or video file; NotFound when there is none. When that kind was shown,
        /// the default picture sample shows instead. The user's own file is never touched.
        /// </summary>
        CrudResult RemoveFile(BackdropKind kind);
    }
}
