using System.Collections.Generic;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>A design a part can use: its id and the kind it is for.</summary>
    public readonly struct PartDesignInfo
    {
        public PartDesignInfo(string id, StreamPartKind kind)
        {
            Id = id;
            Kind = kind;
        }

        public string Id { get; }

        public StreamPartKind Kind { get; }
    }

    /// <summary>
    /// The parts laid over the stream video: a clock, the elapsed time, telops (system design 11.17). Main thread only.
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

        /// <summary>Replaces the part with the same id. Its kind cannot change.</summary>
        CrudResult Update(StreamPart part);

        CrudResult Remove(string id);
    }
}
