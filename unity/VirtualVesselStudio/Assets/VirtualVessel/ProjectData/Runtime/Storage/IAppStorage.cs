using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// The space the app's data uses, deleting its logs, and resetting it (project data detailed design 6.1; UI
    /// setup.md 19). Voice Lab's environment is Voice Lab's own (IVoiceLab) and is not part of this.
    /// </summary>
    public interface IAppStorage
    {
        /// <summary>The bytes a reset deletes: settings and data, logs included. Measured off the main thread.</summary>
        Task<long> DataSizeAsync(CancellationToken cancellationToken);

        /// <summary>The bytes of the logs. Measured off the main thread.</summary>
        Task<long> LogSizeAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the logs, off the main thread. The ones being written stay; that is not a failure. A CRUD delete
        /// (system design 6.31): StorageFailed only when the logs' folder cannot be read.
        /// </summary>
        Task<CrudResult> DeleteLogsAsync();

        /// <summary>
        /// Asks for a reset and ends the app: the data is deleted at the next start, before anything is read.
        /// StorageFailed when the request cannot be saved; the app then keeps running as it was.
        /// </summary>
        CrudResult ResetAndQuit();
    }
}
