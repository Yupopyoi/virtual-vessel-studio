using System;
using System.Collections.Generic;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>One scene of the stream, such as for a game or for talking (system design 11.18).</summary>
    public readonly struct StageScene : IEquatable<StageScene>
    {
        public StageScene(string id, string name, string transition = null, string shortcut = null)
        {
            Id = id;
            Name = name ?? string.Empty;
            Transition = transition;
            Shortcut = shortcut;
        }

        public string Id { get; }

        /// <summary>The user's name for it; empty for the first scene until it is named.</summary>
        public string Name { get; }

        /// <summary>The transition it comes with (<see cref="IStageTransitions"/>); null until chosen, which is the fade.</summary>
        public string Transition { get; }

        /// <summary>The keys that go to it from any app, as the UI wrote them; null for none.</summary>
        public string Shortcut { get; }

        public bool Equals(StageScene other)
        {
            return Id == other.Id && Name == other.Name && Transition == other.Transition && Shortcut == other.Shortcut;
        }

        public override bool Equals(object obj)
        {
            return obj is StageScene other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Name, Transition, Shortcut);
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

        /// <summary>
        /// The id of the scene asked for last: the one on the stream, or the one on its way there while a transition covers
        /// the stream (7.8).
        /// </summary>
        IReadOnlyObservable<string> Target { get; }

        /// <summary>Raised before another scene comes, so that an edit under way is confirmed in the scene it was made in.</summary>
        event Action Changing;

        /// <summary>Puts a scene on the stream, with its transition.</summary>
        CrudResult Use(string id);

        /// <summary>Adds a copy of the current scene at the end and goes to it.</summary>
        CrudResult<StageScene> Add(string name);

        CrudResult Rename(string id, string name);

        /// <summary>Chooses the transition a scene comes with.</summary>
        CrudResult SetTransition(string id, string transition);

        /// <summary>Chooses the same transition for every scene there is.</summary>
        CrudResult SetTransitionOfAll(string transition);

        /// <summary>Gives a scene the keys that go to it; null or an empty text for none.</summary>
        CrudResult SetShortcut(string id, string shortcut);

        /// <summary>Moves a scene by <paramref name="step"/> places in the order, as far as it goes.</summary>
        CrudResult Move(string id, int step);

        /// <summary>Deletes a scene; the one next to it comes when it is the current one. The last scene cannot be deleted.</summary>
        CrudResult Delete(string id);
    }
}
