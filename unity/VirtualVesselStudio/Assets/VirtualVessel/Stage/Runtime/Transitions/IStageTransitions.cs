using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>What covers the stream while a scene changes (Stage detailed design 7.8).</summary>
    public enum TransitionKind
    {
        /// <summary>The next scene comes at once.</summary>
        None,

        /// <summary>The scene before, as it last looked, gives way to the next one.</summary>
        Fade,

        /// <summary>A registered picture comes, stays, and goes.</summary>
        Picture,

        /// <summary>A registered video plays once, with its sound.</summary>
        Video,
    }

    /// <summary>A picture or video the user registered for changing scenes, usable in every project. Immutable.</summary>
    public sealed class SavedTransition
    {
        public SavedTransition(string id, TransitionKind kind, string name, string file, double seconds, double swapAt, float gainDb, bool hasSound, DateTimeOffset addedAt)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Kind = kind;
            Name = name ?? string.Empty;
            File = file ?? throw new ArgumentNullException(nameof(file));
            Seconds = seconds;
            SwapAt = swapAt;
            GainDb = gainDb;
            HasSound = hasSound;
            AddedAt = addedAt;
        }

        /// <summary><c>transition-</c> and a GUID; also its folder's name.</summary>
        public string Id { get; }

        public TransitionKind Kind { get; }

        public string Name { get; }

        /// <summary>The name of the copy in its folder.</summary>
        public string File { get; }

        /// <summary>How long a picture is on the stream, from coming to gone; a video's own length.</summary>
        public double Seconds { get; }

        /// <summary>When in a video the scenes change places, in seconds: when it covers the whole screen.</summary>
        public double SwapAt { get; }

        /// <summary>The volume of a video's sound.</summary>
        public float GainDb { get; }

        /// <summary>Whether its sound could be taken from the video.</summary>
        public bool HasSound { get; }

        public DateTimeOffset AddedAt { get; }

        public SavedTransition With(string name = null, double? seconds = null, double? swapAt = null, float? gainDb = null)
        {
            return new SavedTransition(Id, Kind, name ?? Name, File, seconds ?? Seconds, swapAt ?? SwapAt, gainDb ?? GainDb, HasSound, AddedAt);
        }
    }

    /// <summary>Why a file could not be registered.</summary>
    public enum TransitionProblem
    {
        None,

        /// <summary>Neither a picture nor a video that can be played, such as a WebM in VP9.</summary>
        Unreadable,

        TooLarge,

        /// <summary>A video longer than <see cref="TransitionRules.MaxVideoSeconds"/>.</summary>
        TooLong,

        /// <summary>The copy could not be written.</summary>
        StorageFailed,
    }

    /// <summary>What came of registering a file.</summary>
    public readonly struct TransitionRegistration
    {
        public TransitionRegistration(SavedTransition item, bool soundLost)
        {
            Item = item;
            SoundLost = soundLost;
            Problem = TransitionProblem.None;
            Detail = string.Empty;
        }

        public TransitionRegistration(TransitionProblem problem, string detail)
        {
            Item = null;
            SoundLost = false;
            Problem = problem;
            Detail = detail ?? string.Empty;
        }

        /// <summary>Null when there is a <see cref="Problem"/>.</summary>
        public SavedTransition Item { get; }

        /// <summary>The video has a sound that cannot be read, such as Opus, and plays without it.</summary>
        public bool SoundLost { get; }

        public TransitionProblem Problem { get; }

        /// <summary>For developers.</summary>
        public string Detail { get; }
    }

    /// <summary>
    /// The transitions between scenes: those the user registered, for every project, and the project's usual one. A
    /// choice is <see cref="TransitionRules.None"/>, <see cref="TransitionRules.Fade"/>, or a registration's id. A
    /// scene's own choice is in <see cref="IStageScenes"/>. Main thread only.
    /// </summary>
    public interface IStageTransitions
    {
        /// <summary>In the order they were registered.</summary>
        IReadOnlyObservable<IReadOnlyList<SavedTransition>> Items { get; }

        /// <summary>The choice for scenes without their own.</summary>
        IReadOnlyObservable<string> Usual { get; }

        CrudResult SetUsual(string choice);

        /// <summary>Copies a picture or video and registers it; a video's sound is read by playing it once, unheard.</summary>
        Task<TransitionRegistration> RegisterAsync(string path);

        /// <summary>Takes the name, length, swap time, and volume of a registration.</summary>
        CrudResult Update(SavedTransition item);

        /// <summary>Deletes a registration; where it was chosen, the usual one is used, or the fade.</summary>
        Task<CrudResult> DeleteAsync(string id);

        /// <summary>Plays a choice over the stream without changing the scene.</summary>
        CrudResult Try(string choice);
    }

    /// <summary>
    /// Plays the sounds of transitions into the stream's audio. Stage does not know Audio, so the application connects
    /// them. Main thread only.
    /// </summary>
    public interface ITransitionSounds
    {
        /// <summary>Gets a WAV file ready to play at once.</summary>
        void Load(string path);

        void Unload(string path);

        /// <summary>Plays a file from its start; nothing when it is not loaded.</summary>
        void Play(string path, float gainDb);
    }
}
