using System.Collections.Generic;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>A design a part can use: its id, the kind it is for, and its own colors.</summary>
    public readonly struct PartDesignInfo
    {
        public PartDesignInfo(string id, StreamPartKind kind, PartColors colors = null)
        {
            Id = id;
            Kind = kind;
            Colors = colors ?? PartColors.None;
        }

        public string Id { get; }

        public StreamPartKind Kind { get; }

        /// <summary>What shows where the user set no color; null for a color the design does not use.</summary>
        public PartColors Colors { get; }
    }

    /// <summary>
    /// The parts laid over the stream video: a clock, the elapsed time, telops, pictures (system design 11.17). Main thread only.
    /// </summary>
    public interface IStreamParts
    {
        /// <summary>The parts in the order they were added.</summary>
        IReadOnlyObservable<IReadOnlyList<StreamPart>> Parts { get; }

        /// <summary>
        /// The parts as videos for the placement editor, each with its part's id. A new list whenever a part comes, goes,
        /// or changes between its own name and its kind's.
        /// </summary>
        IReadOnlyObservable<IReadOnlyList<IFrameSource>> Screens { get; }

        /// <summary>The designs to choose from, the first of each kind being its default.</summary>
        IReadOnlyList<PartDesignInfo> Designs { get; }

        /// <summary>What the user registered, for every project, in the order they were registered.</summary>
        IReadOnlyObservable<IReadOnlyList<SavedPart>> Saved { get; }

        /// <summary>
        /// Registers a part and puts it in front of the other videos; the id of <paramref name="part"/> is ignored, and a
        /// name another registration has gets a number.
        /// </summary>
        CrudResult<StreamPart> Add(StreamPart part);

        /// <summary>
        /// Registers and adds a picture part from a PNG or JPEG file, which is copied. Fails with
        /// <see cref="CrudError.Invalid"/> for a file that is too large or no picture.
        /// </summary>
        Task<CrudResult<StreamPart>> AddPictureAsync(string path);

        /// <summary>Puts a registered part on the stream, where it was last and in front of the other videos. Fails when it is there already.</summary>
        Task<CrudResult<StreamPart>> AddSavedAsync(string savedId);

        /// <summary>Deletes a registration, and takes its parts off the stream.</summary>
        Task<CrudResult> DeleteSavedAsync(string savedId);

        /// <summary>
        /// Changes the part with the same id, its registration, and the other parts of that. Its kind cannot change.
        /// </summary>
        CrudResult Update(StreamPart part);

        /// <summary>Takes a part off the stream. Its registration stays, to put it back.</summary>
        CrudResult Remove(string id);
    }
}
