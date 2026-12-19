using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// MMD's motions (VMD), alone or in a zip with their readme, for the motion library (avatar detailed design
    /// 7.12). A zip is untrusted input: only its VMD files are read, each and all of them within limits, and
    /// nothing is extracted to disk.
    /// </summary>
    public sealed class VmdMotionFormat : IMotionFormat
    {
        /// <summary>The extension the library keeps motion files with.</summary>
        public const string MotionExtension = ".vmd";

        /// <summary>The most read from one zip, bytes: far above a few dances with their faces and cameras.</summary>
        public const long MaxZipBytes = 256L * 1024 * 1024;

        private static readonly string[] s_extensions = { MotionExtension, ".zip" };

        public IReadOnlyList<string> FileExtensions => s_extensions;

        public MotionSource Open(string path, CancellationToken cancellationToken)
        {
            string extension = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            if (extension == MotionExtension)
            {
                if (new FileInfo(path).Length > VmdMotionReader.MaxBytes)
                {
                    throw new MotionFormatException("The VMD file is larger than the limit.");
                }

                return new MotionSource(new[] { new MotionFile(Path.GetFileName(path), File.ReadAllBytes(path)) }, null);
            }

            if (extension == ".zip")
            {
                return OpenZip(path, cancellationToken);
            }

            throw new MotionFormatException($"'{extension}' is not a motion file.");
        }

        public string Check(byte[] bytes)
        {
            return VmdMotionReader.Check(bytes);
        }

        public Func<HumanMotion> Parse(byte[] bytes)
        {
            return VmdMotionReader.Parse(bytes);
        }

        private static MotionSource OpenZip(string path, CancellationToken cancellationToken)
        {
            var motions = new List<MotionFile>();
            var names = new List<string>();
            long total = 0;

            // Latin-1 keeps each byte of a name as one char, so a name not marked as UTF-8 can be decoded again.
            using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Read, Encoding.GetEncoding("iso-8859-1")))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string name = MmdPackage.DecodeName(entry.FullName).Replace('\\', '/');
                    if (name.EndsWith("/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    names.Add(name);
                    if (!string.Equals(Path.GetExtension(name), MotionExtension, StringComparison.OrdinalIgnoreCase) || motions.Count >= MotionLibrary.MaxPerSource)
                    {
                        continue;
                    }

                    byte[] bytes = ReadLimited(entry, Math.Min(VmdMotionReader.MaxBytes, MaxZipBytes - total));
                    if (bytes == null)
                    {
                        // Too large to read, alone or with the others: left out, as a file that cannot be read.
                        motions.Add(new MotionFile(Path.GetFileName(name), Array.Empty<byte>()));
                        continue;
                    }

                    total += bytes.Length;
                    motions.Add(new MotionFile(Path.GetFileName(name), bytes));
                }
            }

            return new MotionSource(motions, MmdPackage.Describe(names).TermsFiles);
        }

        // The entry's bytes, or null when it holds more than limit; its stated length is not trusted.
        private static byte[] ReadLimited(ZipArchiveEntry entry, long limit)
        {
            if (limit <= 0 || entry.Length > limit)
            {
                return null;
            }

            using (Stream stream = entry.Open())
            using (var read = new MemoryStream())
            {
                byte[] buffer = new byte[81920];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (read.Length + count > limit)
                    {
                        return null;
                    }

                    read.Write(buffer, 0, count);
                }

                return read.ToArray();
            }
        }
    }
}
