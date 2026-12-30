using System;
using System.Collections.Generic;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>One scene of the stream, such as for a game or for talking (system design 11.18).</summary>
    public readonly struct StageScene : IEquatable<StageScene>
    {
        public StageScene(string id, string name)
        {
            Id = id;
            Name = name ?? string.Empty;
        }

        public string Id { get; }

        /// <summary>The user's name for it; empty for the first scene until it is named.</summary>
        public string Name { get; }

        public bool Equals(StageScene other)
        {
            return Id == other.Id && Name == other.Name;
        }

        public override bool Equals(object obj)
        {
            return obj is StageScene other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Name);
        }
    }

    /// <summary>
    /// The project's scenes: each its own placements, parts, and backdrop. The current one is on the stream and is what
    /// the placement editors change (Stage detailed design 7.7). There is always one. Main thread only.
    /// </summary>
    public interface IStageScenes
    {
        /// <summary>In the user's order.</summary>
        IReadOnlyObservable<IReadOnlyList<StageScene>> Scenes { get; }

        /// <summary>The id of the scene on the stream.</summary>
        IReadOnlyObservable<string> Current { get; }

        /// <summary>Raised before another scene comes, so that an edit under way is confirmed in the scene it was made in.</summary>
        event Action Changing;

        /// <summary>Puts a scene on the stream.</summary>
        CrudResult Use(string id);

        /// <summary>Adds a copy of the current scene at the end and goes to it.</summary>
        CrudResult<StageScene> Add(string name);

        CrudResult Rename(string id, string name);

        /// <summary>Moves a scene by <paramref name="step"/> places in the order, as far as it goes.</summary>
        CrudResult Move(string id, int step);

        /// <summary>Deletes a scene; the one next to it comes when it is the current one. The last scene cannot be deleted.</summary>
        CrudResult Delete(string id);
    }
}
