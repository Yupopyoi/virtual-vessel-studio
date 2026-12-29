using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// Resets the app to its state after installing (project data detailed design 6.1). Asked for while running, it is
    /// done at the next start, before anything opens a file: while the app runs, its logs and services hold files open.
    /// </summary>
    public static class AppDataReset
    {
        /// <summary>In the application data folder; one line per settings file to keep.</summary>
        public const string MarkerFileName = "reset-pending.txt";

        public static string MarkerPath(string applicationDataDirectory)
        {
            return Path.Combine(applicationDataDirectory, MarkerFileName);
        }

        /// <summary>Asks for a reset at the next start, keeping these files of the Config folder.</summary>
        public static CrudResult Request(string applicationDataDirectory, IEnumerable<string> keepConfigFiles)
        {
            List<string> keep = (keepConfigFiles ?? Enumerable.Empty<string>()).ToList();
            if (keep.Any(name => !IsPlainFileName(name)))
            {
                return CrudResult.Fail(CrudError.Invalid, "A file to keep must be a file name in the Config folder.");
            }

            return CrudResult.Run(() =>
            {
                Directory.CreateDirectory(applicationDataDirectory);
                File.WriteAllLines(MarkerPath(applicationDataDirectory), keep);
            }, "Asking for a reset");
        }

        /// <summary>
        /// What a reset deletes: the Data Root (the folder itself only when it is the default one, as a folder the user
        /// chose may hold their own files too), every file and folder of Config but those kept, and bootstrap.json.
        /// Never the application data folder itself, nor what else is in it, such as Voice Lab's environment. Pure.
        /// </summary>
        public static IReadOnlyList<string> Plan(string applicationDataDirectory, string dataRootPath, IEnumerable<string> configEntries, IReadOnlyCollection<string> keepConfigFiles)
        {
            var paths = new List<string>();
            string defaultRoot = Path.Combine(applicationDataDirectory, DataRootResolver.DefaultDataFolderName);
            if (SamePath(dataRootPath, defaultRoot))
            {
                paths.Add(defaultRoot);
            }
            else
            {
                foreach (DataRootDirectory folder in (DataRootDirectory[])Enum.GetValues(typeof(DataRootDirectory)))
                {
                    paths.Add(Path.Combine(dataRootPath, folder.ToString()));
                }
            }

            foreach (string entry in configEntries)
            {
                string name = Path.GetFileName(entry);
                if (!keepConfigFiles.Any(keep => string.Equals(keep, name, StringComparison.OrdinalIgnoreCase)))
                {
                    paths.Add(entry);
                }
            }

            paths.Add(Path.Combine(applicationDataDirectory, BootstrapSettings.FileName));
            return paths;
        }

        /// <summary>
        /// Does a reset asked for, if any: the files, then the secrets through <paramref name="removeSecrets"/>, then
        /// the request. Not done when the request cannot be read, so a file it would keep is never lost by mistake.
        /// </summary>
        public static AppDataResetResult RunPending(DataRootResolver resolver, string dataRootOverride, Func<bool> removeSecrets)
        {
            string marker = MarkerPath(resolver.ApplicationDataDirectory);
            if (!File.Exists(marker))
            {
                return AppDataResetResult.NotAsked;
            }

            string[] keep;
            try
            {
                keep = File.ReadAllLines(marker).Where(line => line.Length > 0).ToArray();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return new AppDataResetResult(true, false, new[] { marker }, false, "The reset request could not be read: " + exception.Message);
            }

            if (keep.Any(name => !IsPlainFileName(name)))
            {
                return new AppDataResetResult(true, false, StorageFiles.Delete(marker), false, "The reset request was not valid, so nothing was reset.");
            }

            (string dataRoot, _, _) = DataRootResolver.Choose(dataRootOverride, BootstrapSettings.Read(resolver.BootstrapFilePath), resolver.DefaultDataRootPath);
            try
            {
                dataRoot = Path.GetFullPath(dataRoot);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                // The Data Root's own folders cannot be found; the rest is still reset, and the start reports the path.
                dataRoot = resolver.DefaultDataRootPath;
            }

            IEnumerable<string> config = Directory.Exists(resolver.ConfigDirectory) ? Directory.EnumerateFileSystemEntries(resolver.ConfigDirectory) : Enumerable.Empty<string>();
            var left = new List<string>();
            foreach (string path in Plan(resolver.ApplicationDataDirectory, dataRoot, config.ToList(), keep))
            {
                left.AddRange(StorageFiles.Delete(path));
            }

            bool secretsRemoved = removeSecrets == null || removeSecrets();

            // Last, so a start that stopped half way resets again; a file that cannot be deleted at all is reported once.
            left.AddRange(StorageFiles.Delete(marker));
            return new AppDataResetResult(true, true, left, secretsRemoved, null);
        }

        private static bool IsPlainFileName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != "..";
        }

        private static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>How a reset at start went; <see cref="Problem"/> is for developers.</summary>
    public readonly struct AppDataResetResult
    {
        public static readonly AppDataResetResult NotAsked = new AppDataResetResult(false, false, Array.Empty<string>(), true, null);

        public AppDataResetResult(bool asked, bool done, IReadOnlyList<string> left, bool secretsRemoved, string problem)
        {
            Asked = asked;
            Done = done;
            Left = left;
            SecretsRemoved = secretsRemoved;
            Problem = problem;
        }

        /// <summary>A reset was asked for.</summary>
        public bool Asked { get; }

        /// <summary>It was done, perhaps leaving <see cref="Left"/>.</summary>
        public bool Done { get; }

        /// <summary>What could not be deleted.</summary>
        public IReadOnlyList<string> Left { get; }

        public bool SecretsRemoved { get; }

        public string Problem { get; }
    }
}
