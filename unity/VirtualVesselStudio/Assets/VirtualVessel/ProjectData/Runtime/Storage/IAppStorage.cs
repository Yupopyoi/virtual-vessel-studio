using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// The space the app's data uses, deleting its logs, and resetting the parts of it the user chooses (project data
    /// detailed design 6.1; UI setup.md 19). Voice Lab's environment is Voice Lab's own (IVoiceLab) and is not part of this.
    /// </summary>
    public interface IAppStorage
    {
        /// <summary>The parts a reset can delete, as <see cref="AppDataPartIds"/>, in the order they are shown.</summary>
        IReadOnlyList<string> Parts { get; }

        /// <summary>The bytes a part uses; 0 for one that has no files, such as the stream keys. Measured off the main thread.</summary>
        Task<long> SizeOfAsync(string partId, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the logs now, off the main thread. The ones being written stay; that is not a failure. A CRUD delete
        /// (system design 6.31): StorageFailed only when the logs' folder cannot be read.
        /// </summary>
        Task<CrudResult> DeleteLogsAsync();

        /// <summary>
        /// Asks for these parts to be reset and ends the app: they are deleted at the next start, before anything is read.
        /// Invalid for no part or one not known; StorageFailed when the request cannot be saved, and the app keeps running.
        /// </summary>
        CrudResult ResetAndQuit(IEnumerable<string> partIds);
    }
}
