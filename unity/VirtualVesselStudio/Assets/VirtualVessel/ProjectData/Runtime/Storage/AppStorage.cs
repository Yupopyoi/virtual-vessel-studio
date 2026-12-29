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
        private readonly IReadOnlyList<AppDataPart> _parts;
        private readonly Func<IReadOnlyCollection<string>> _keepConfigFiles;
        private readonly Action _quit;

        /// <param name="configDirectory">The Config folder; the application data folder is the one it is in.</param>
        /// <param name="parts">The parts, the same the next start resets with.</param>
        /// <param name="keepConfigFiles">
        /// The Config files a reset keeps, asked when it is asked for: another module's record of what it keeps elsewhere,
        /// such as Voice Lab's environment, which would be left behind unknown without it.
        /// </param>
        /// <param name="quit">Ends the app the normal way, without asking.</param>
        public AppStorage(string configDirectory, IDataRoot dataRoot, IReadOnlyList<AppDataPart> parts, Func<IReadOnlyCollection<string>> keepConfigFiles, Action quit)
        {
            _configDirectory = configDirectory ?? throw new ArgumentNullException(nameof(configDirectory));
            _applicationDataDirectory = Path.GetDirectoryName(Path.GetFullPath(configDirectory).TrimEnd(Path.DirectorySeparatorChar));
            _dataRoot = dataRoot ?? throw new ArgumentNullException(nameof(dataRoot));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _keepConfigFiles = keepConfigFiles ?? (() => Array.Empty<string>());
            _quit = quit ?? throw new ArgumentNullException(nameof(quit));
        }

        public IReadOnlyList<string> Parts => _parts.Select(part => part.Id).ToList();

        private AppDataLocations Locations => new AppDataLocations(_applicationDataDirectory, _configDirectory, _dataRoot.RootPath, _keepConfigFiles());

        public Task<long> SizeOfAsync(string partId, CancellationToken cancellationToken)
        {
            AppDataLocations locations = Locations;
            return Task.Run(() => AppDataReset.Plan(_parts, new[] { partId }, locations).Sum(path => StorageFiles.SizeOf(path, cancellationToken)), cancellationToken);
        }

        public Task<CrudResult> DeleteLogsAsync()
        {
            string logs = _dataRoot.GetDirectory(DataRootDirectory.Logs);
            return Task.Run(() => CrudResult.Run(() => StorageFiles.DeleteContents(logs), "Deleting the logs"));
        }

        public CrudResult ResetAndQuit(IEnumerable<string> partIds)
        {
            List<string> chosen = (partIds ?? Enumerable.Empty<string>()).ToList();
            if (chosen.Any(id => _parts.All(part => part.Id != id)))
            {
                return CrudResult.Fail(CrudError.Invalid, "A part not known was chosen.");
            }

            CrudResult asked = AppDataReset.Request(_applicationDataDirectory, chosen, _keepConfigFiles());
            if (asked.Ok)
            {
                _quit();
            }

            return asked;
        }
    }
}
