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

        /// <summary>Adds a part in front of the other videos; the id of <paramref name="part"/> is ignored.</summary>
        CrudResult<StreamPart> Add(StreamPart part);

        /// <summary>
        /// Adds a picture part from a PNG or JPEG file, copied into the project's folder. Fails with
        /// <see cref="CrudError.Invalid"/> for a file that is too large or no picture.
        /// </summary>
        Task<CrudResult<StreamPart>> AddPictureAsync(string path);

        /// <summary>Replaces the part with the same id. Its kind cannot change.</summary>
        CrudResult Update(StreamPart part);

        /// <summary>Removes a part, and the copy of a picture with it.</summary>
        CrudResult Remove(string id);
    }
}
