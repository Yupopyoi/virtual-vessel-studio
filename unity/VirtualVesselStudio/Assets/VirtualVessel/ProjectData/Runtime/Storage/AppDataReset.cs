using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// Resets the parts of the app's data the user chose (project data detailed design 6.1). Asked for while running, it
    /// is done at the next start, before anything opens a file: while the app runs, its logs and services hold files open.
    /// </summary>
    public static class AppDataReset
    {
        /// <summary>In the application data folder: a line "part &lt;id&gt;" per part, and "keep &lt;file&gt;" per Config file kept.</summary>
        public const string MarkerFileName = "reset-pending.txt";

        private const string PartLine = "part ";
        private const string KeepLine = "keep ";

        public static string MarkerPath(string applicationDataDirectory)
        {
            return Path.Combine(applicationDataDirectory, MarkerFileName);
        }

        /// <summary>Asks for these parts to be reset at the next start, keeping these files of the Config folder.</summary>
        public static CrudResult Request(string applicationDataDirectory, IEnumerable<string> partIds, IEnumerable<string> keepConfigFiles)
        {
            List<string> parts = (partIds ?? Enumerable.Empty<string>()).Distinct(StringComparer.Ordinal).ToList();
            List<string> keep = (keepConfigFiles ?? Enumerable.Empty<string>()).ToList();
            if (parts.Count == 0)
            {
                return CrudResult.Fail(CrudError.Invalid, "No part of the data was chosen.");
            }

            if (parts.Any(id => !IsPlainName(id)) || keep.Any(name => !IsPlainName(name)))
            {
                return CrudResult.Fail(CrudError.Invalid, "A part or a file to keep must be a plain name.");
            }

            return CrudResult.Run(() =>
            {
                Directory.CreateDirectory(applicationDataDirectory);
                File.WriteAllLines(MarkerPath(applicationDataDirectory), parts.Select(id => PartLine + id).Concat(keep.Select(name => KeepLine + name)));
            }, "Asking for a reset");
        }

        /// <summary>The paths of the chosen parts, in the parts' order; may read folders, as the parts' paths may.</summary>
        public static IReadOnlyList<string> Plan(IEnumerable<AppDataPart> parts, IEnumerable<string> chosen, AppDataLocations locations)
        {
            var wanted = new HashSet<string>(chosen ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return parts.Where(part => wanted.Contains(part.Id)).SelectMany(part => part.Paths(locations)).ToList();
        }

        /// <summary>
        /// Does a reset asked for, if any: each chosen part's files, then what has to change with them, then the request.
        /// Not done when the request cannot be read or is not valid, so a file it would keep is never lost by mistake.
        /// </summary>
        public static AppDataResetResult RunPending(DataRootResolver resolver, string dataRootOverride, IReadOnlyList<AppDataPart> parts)
        {
            string marker = MarkerPath(resolver.ApplicationDataDirectory);
            if (!File.Exists(marker))
            {
                return AppDataResetResult.NotAsked;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(marker).Where(line => line.Length > 0).ToArray();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return AppDataResetResult.Failed(new[] { marker }, "The reset request could not be read: " + exception.Message);
            }

            (IReadOnlyList<string> chosen, IReadOnlyList<string> keep) = Parse(lines);
            if (chosen == null)
            {
                return AppDataResetResult.Failed(StorageFiles.Delete(marker), "The reset request was not valid, so nothing was reset.");
            }

            var locations = new AppDataLocations(resolver.ApplicationDataDirectory, resolver.ConfigDirectory, DataRootOf(resolver, dataRootOverride), keep);
            var left = new List<string>();
            var failed = new List<string>();
            foreach (AppDataPart part in (parts ?? Array.Empty<AppDataPart>()).Where(part => chosen.Contains(part.Id)))
            {
                foreach (string path in part.Paths(locations))
                {
                    left.AddRange(StorageFiles.Delete(path));
                }

                if (part.After != null && !part.After(locations))
                {
                    failed.Add(part.Id);
                }
            }

            // Last, so a start that stopped half way resets again; a file that cannot be deleted at all is reported once.
            left.AddRange(StorageFiles.Delete(marker));
            return new AppDataResetResult(true, true, chosen, left, failed, null);
        }

        /// <summary>The parts and the kept files of a request; null parts when it is not valid. Pure.</summary>
        public static (IReadOnlyList<string> Parts, IReadOnlyList<string> Keep) Parse(IEnumerable<string> lines)
        {
            var parts = new List<string>();
            var keep = new List<string>();
            foreach (string line in lines)
            {
                if (line.StartsWith(PartLine, StringComparison.Ordinal) && IsPlainName(line.Substring(PartLine.Length)))
                {
                    parts.Add(line.Substring(PartLine.Length));
                }
                else if (line.StartsWith(KeepLine, StringComparison.Ordinal) && IsPlainName(line.Substring(KeepLine.Length)))
                {
                    keep.Add(line.Substring(KeepLine.Length));
                }
                else
                {
                    return (null, null);
                }
            }

            return parts.Count == 0 ? (null, null) : (parts, keep);
        }

        /// <summary>Whether a reset of the settings deletes this Config entry: all but those kept, by name in any case. Pure.</summary>
        public static bool IsDeletedConfig(string entry, IReadOnlyCollection<string> keep)
        {
            string name = Path.GetFileName(entry);
            return !keep.Any(kept => string.Equals(kept, name, StringComparison.OrdinalIgnoreCase));
        }

        private static string DataRootOf(DataRootResolver resolver, string dataRootOverride)
        {
            (string dataRoot, _, _) = DataRootResolver.Choose(dataRootOverride, BootstrapSettings.Read(resolver.BootstrapFilePath), resolver.DefaultDataRootPath);
            try
            {
                return Path.GetFullPath(dataRoot);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                // Its folders cannot be found; the rest is still reset, and the start reports the path.
                return resolver.DefaultDataRootPath;
            }
        }

        private static bool IsPlainName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != "..";
        }
    }

    /// <summary>How a reset at start went; <see cref="Problem"/> is for developers.</summary>
    public readonly struct AppDataResetResult
    {
        public static readonly AppDataResetResult NotAsked = new AppDataResetResult(false, false, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), null);

        public AppDataResetResult(bool asked, bool done, IReadOnlyList<string> parts, IReadOnlyList<string> left, IReadOnlyList<string> failedParts, string problem)
        {
            Asked = asked;
            Done = done;
            Parts = parts;
            Left = left;
            FailedParts = failedParts;
            Problem = problem;
        }

        /// <summary>A reset was asked for.</summary>
        public bool Asked { get; }

        /// <summary>It was done, perhaps leaving <see cref="Left"/>.</summary>
        public bool Done { get; }

        /// <summary>The parts asked for.</summary>
        public IReadOnlyList<string> Parts { get; }

        /// <summary>What could not be deleted.</summary>
        public IReadOnlyList<string> Left { get; }

        /// <summary>The parts whose change after deleting failed, such as stream keys not removed.</summary>
        public IReadOnlyList<string> FailedParts { get; }

        public string Problem { get; }

        public static AppDataResetResult Failed(IReadOnlyList<string> left, string problem)
        {
            return new AppDataResetResult(true, false, Array.Empty<string>(), left, Array.Empty<string>(), problem);
        }
    }
}
