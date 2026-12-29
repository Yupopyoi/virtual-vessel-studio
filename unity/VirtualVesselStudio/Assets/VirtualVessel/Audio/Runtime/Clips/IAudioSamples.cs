using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Audio.Clips
{
    /// <summary>
    /// The BGM and sound effects that come with the app, added to the library only when the user asks (BGM and SE
    /// detailed design 6.3; user's decision, 2026-12-30).
    /// </summary>
    public interface IAudioSamples
    {
        /// <summary>How many samples of the kind are not in the library: never added, or deleted since.</summary>
        int MissingCount(AudioClipKind kind);

        /// <summary>
        /// Adds the samples of the kind that are not in the library, so none is added twice; the value is how many
        /// were added. Busy while another adding runs; StorageFailed when some could not be added, the others staying.
        /// </summary>
        Task<CrudResult<int>> AddMissingAsync(AudioClipKind kind, CancellationToken cancellationToken);
    }
}
