using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace VirtualVessel.Application.Updates
{
    /// <summary>The downloaded package: checked against its manifest, and unpacked for the updater.</summary>
    public static class UpdatePackage
    {
        /// <summary>The list of a package's files, which the updater replaces and nothing else (native/updater/src/file_list.h).</summary>
        public const string FileListName = "package-files.txt";

        /// <summary>The folder everything in the ZIP is in.</summary>
        public const string RootFolder = "VirtualVesselStudio";

        // Mono and Unity open paths of up to 260 characters; the updater moves the files one folder deeper.
        private const int MaxPath = 259;

        /// <summary>Whether the file is the one the manifest names, by size and SHA-256.</summary>
        public static bool Matches(string zipPath, UpdateManifest manifest)
        {
            if (new FileInfo(zipPath).Length != manifest.Size)
            {
                return false;
            }

            using FileStream file = File.OpenRead(zipPath);
            using SHA256 sha256 = SHA256.Create();
            string hash = BitConverter.ToString(sha256.ComputeHash(file)).Replace("-", string.Empty).ToLowerInvariant();
            return hash == manifest.Sha256;
        }

        /// <summary>
        /// An entry's path inside the application's folder, with '/' between folders: null for a folder's own entry.
        /// Pure.
        /// </summary>
        /// <exception cref="InvalidDataException">It is outside the package's folder, or could leave the application's.</exception>
        public static string RelativePathOf(string entryName)
        {
            string name = entryName.Replace('\\', '/');
            if (!name.StartsWith(RootFolder + "/", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The package has an entry outside {RootFolder}.");
            }

            string relative = name.Substring(RootFolder.Length + 1);
            if (relative.Length == 0 || relative.EndsWith("/", StringComparison.Ordinal))
            {
                return null;
            }

            if (relative.Split('/').Any(part => part.Length == 0 || part == "." || part == ".." || part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal))
                || relative.Any(c => c < 32 || ":*?\"<>|".IndexOf(c) >= 0))
            {
                throw new InvalidDataException("The package has an entry with an unsafe path.");
            }

            return relative;
        }

        /// <summary>Unpacks the package's files into <paramref name="folder"/> and checks them against its own list.</summary>
        /// <exception cref="InvalidDataException">The package is not a whole application.</exception>
        public static void Unpack(string zipPath, string folder, string executable, CancellationToken cancellationToken)
        {
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string relative = RelativePathOf(entry.FullName);
                    if (relative == null)
                    {
                        continue;
                    }

                    string target = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
                    if (target.Length > MaxPath)
                    {
                        throw new PathTooLongException("The application's folder is too deep for an update.");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, overwrite: false);
                    written.Add(relative);
                }
            }

            string list = Path.Combine(folder, FileListName);
            if (!File.Exists(list) || !written.Contains(executable))
            {
                throw new InvalidDataException("The package has no file list or no application.");
            }

            string[] listed = File.ReadAllLines(list).Where(line => line.Length > 0).ToArray();
            if (!written.SetEquals(listed))
            {
                throw new InvalidDataException("The package's files are not those of its list.");
            }
        }
    }
}
