using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The copies of the user's files in the project's folder, and the pictures among them: shared by the backdrop
    /// (Stage detailed design 7.5) and the picture parts (stream parts detailed design 3.3).
    /// </summary>
    internal static class PictureFiles
    {
        /// <summary>Copies a file off the main thread, making the folder when it is not there.</summary>
        public static Task<CrudResult> CopyAsync(string source, string copy)
        {
            return Task.Run(() => CrudResult.Run(
                () =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.Copy(source, copy, overwrite: false);
                },
                "Copying the file"));
        }

        /// <summary>A file's size, or why it cannot be read.</summary>
        public static CrudResult<long> LengthOf(string path)
        {
            return CrudResult<long>.Run(() => new FileInfo(path).Length, "Reading the file failed");
        }

        /// <summary>The picture in a file, read off the main thread; null when it is not there or not a picture.</summary>
        public static async Task<Texture2D> ReadAsync(string path, string name)
        {
            byte[] bytes;
            try
            {
                bytes = await Task.Run(() => File.ReadAllBytes(path));
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return null;
            }

            return Decode(bytes, name);
        }

        public static Texture2D Read(string path, string name)
        {
            try
            {
                return Decode(File.ReadAllBytes(path), name);
            }
            catch (Exception exception) when (CrudResult.IsStorage(exception))
            {
                return null;
            }
        }

        /// <summary>Deletes a copy no longer used. One left behind takes space but changes nothing shown.</summary>
        public static void Delete(string path, ILog log)
        {
            CrudResult deleted = CrudResult.Run(() => File.Delete(path), "Deleting a copy");
            if (!deleted.Ok)
            {
                log?.Warning($"The copy {Path.GetFileName(path)} could not be deleted. {deleted.Detail}");
            }
        }

        /// <summary>
        /// Deletes the copies in a folder that <paramref name="orphans"/> picks from its file names. The folder is listed
        /// now, so a file added meanwhile is never taken for one; the deleting is off the main thread.
        /// </summary>
        public static Task PruneAsync(string folder, Func<IReadOnlyList<string>, IReadOnlyList<string>> orphans, ILog log)
        {
            CrudResult<List<string>> listed = CrudResult<List<string>>.Run(
                () => Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Select(Path.GetFileName).ToList() : new List<string>(),
                "Listing the copies");
            if (!listed.Ok)
            {
                log?.Warning(listed.Detail);
                return Task.CompletedTask;
            }

            IReadOnlyList<string> names = orphans(listed.Value);
            if (names.Count == 0)
            {
                return Task.CompletedTask;
            }

            return Task.Run(() =>
            {
                foreach (string name in names)
                {
                    log?.Information($"Deleting {name}, a copy no longer used.");
                    Delete(Path.Combine(folder, name), log);
                }
            });
        }

        // Decoding needs the main thread; mipmaps keep a large picture smooth when drawn smaller.
        private static Texture2D Decode(byte[] bytes, string name)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            if (!picture.LoadImage(bytes, markNonReadable: true))
            {
                StageObjects.Destroy(picture);
                return null;
            }

            return picture;
        }
    }
}
