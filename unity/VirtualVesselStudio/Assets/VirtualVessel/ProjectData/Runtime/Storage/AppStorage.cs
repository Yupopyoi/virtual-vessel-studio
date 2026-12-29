using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>The app's own folders, measured and deleted as <see cref="IAppStorage"/> says.</summary>
    public sealed class AppStorage : IAppStorage
    {
        private readonly string _applicationDataDirectory;
        private readonly string _configDirectory;
        private readonly IDataRoot _dataRoot;
        private readonly Func<IReadOnlyCollection<string>> _keepConfigFiles;
        private readonly Action _quit;

        /// <param name="configDirectory">The Config folder; the application data folder is the one it is in.</param>
        /// <param name="keepConfigFiles">
        /// The Config files a reset keeps, asked when it is asked for: another module's record of what it keeps elsewhere,
        /// such as Voice Lab's environment, which would be left behind unknown without it.
        /// </param>
        /// <param name="quit">Ends the app the normal way, without asking.</param>
        public AppStorage(string configDirectory, IDataRoot dataRoot, Func<IReadOnlyCollection<string>> keepConfigFiles, Action quit)
        {
            _configDirectory = configDirectory ?? throw new ArgumentNullException(nameof(configDirectory));
            _applicationDataDirectory = Path.GetDirectoryName(Path.GetFullPath(configDirectory).TrimEnd(Path.DirectorySeparatorChar));
            _dataRoot = dataRoot ?? throw new ArgumentNullException(nameof(dataRoot));
            _keepConfigFiles = keepConfigFiles ?? (() => Array.Empty<string>());
            _quit = quit ?? throw new ArgumentNullException(nameof(quit));
        }

        private string Logs => _dataRoot.GetDirectory(DataRootDirectory.Logs);

        public Task<long> DataSizeAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                IEnumerable<string> config = Directory.Exists(_configDirectory) ? Directory.EnumerateFileSystemEntries(_configDirectory) : Enumerable.Empty<string>();
                return AppDataReset.Plan(_applicationDataDirectory, _dataRoot.RootPath, config.ToList(), _keepConfigFiles())
                    .Sum(path => StorageFiles.SizeOf(path, cancellationToken));
            }, cancellationToken);
        }

        public Task<long> LogSizeAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() => StorageFiles.SizeOf(Logs, cancellationToken), cancellationToken);
        }

        public Task<CrudResult> DeleteLogsAsync()
        {
            return Task.Run(() => CrudResult.Run(() => StorageFiles.DeleteContents(Logs), "Deleting the logs"));
        }

        public CrudResult ResetAndQuit()
        {
            CrudResult asked = AppDataReset.Request(_applicationDataDirectory, _keepConfigFiles());
            if (asked.Ok)
            {
                _quit();
            }

            return asked;
        }
    }
}
