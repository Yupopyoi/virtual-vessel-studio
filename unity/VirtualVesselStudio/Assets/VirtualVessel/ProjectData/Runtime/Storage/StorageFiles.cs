using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// Measures and deletes the app's folders (project data detailed design 6.1). Links (junctions and symbolic links)
    /// are never followed: a link is measured as nothing and deleted as the link alone, so what it points to, which may be
    /// the user's own, is never touched.
    /// </summary>
    public static class StorageFiles
    {
        /// <summary>The bytes of a file, or of every file under a folder; 0 for what is not there.</summary>
        /// <exception cref="OperationCanceledException">Cancelled.</exception>
        public static long SizeOf(string path, CancellationToken cancellationToken)
        {
            if (File.Exists(path))
            {
                return new FileInfo(path).Length;
            }

            if (!Directory.Exists(path) || IsLink(new DirectoryInfo(path)))
            {
                return 0;
            }

            long total = 0;
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(path));
            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DirectoryInfo folder = pending.Pop();
                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = folder.EnumerateFileSystemInfos();
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (FileSystemInfo entry in entries)
                {
                    if (entry is DirectoryInfo directory)
                    {
                        if (!IsLink(directory))
                        {
                            pending.Push(directory);
                        }
                    }
                    else if (entry is FileInfo file && !IsLink(file))
                    {
                        total += file.Length;
                    }
                }
            }

            return total;
        }

        /// <summary>
        /// Deletes a file, or a folder with everything in it. What cannot be deleted, such as a file another program
        /// has open, is left and named in the result; the rest is still deleted.
        /// </summary>
        public static IReadOnlyList<string> Delete(string path)
        {
            var left = new List<string>();
            Delete(path, left);
            return left;
        }

        /// <summary>
        /// Deletes the files under a folder and the folders that become empty, keeping the folder itself. Files in use,
        /// such as the log being written, are left and named in the result.
        /// </summary>
        public static IReadOnlyList<string> DeleteContents(string folder)
        {
            var left = new List<string>();
            if (!Directory.Exists(folder))
            {
                return left;
            }

            foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                Delete(entry.FullName, left);
            }

            return left;
        }

        private static void Delete(string path, List<string> left)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    return;
                }

                if (!Directory.Exists(path))
                {
                    return;
                }

                var folder = new DirectoryInfo(path);
                if (!IsLink(folder))
                {
                    int before = left.Count;
                    foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos())
                    {
                        Delete(entry.FullName, left);
                    }

                    // A folder still holding what could not be deleted stays; those are named already.
                    if (left.Count > before)
                    {
                        return;
                    }
                }

                // Not recursive: for a link this removes the link and leaves its target.
                Directory.Delete(path, recursive: false);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                left.Add(path);
            }
        }

        private static bool IsLink(FileSystemInfo entry)
        {
            return (entry.Attributes & FileAttributes.ReparsePoint) != 0;
        }
    }
}
