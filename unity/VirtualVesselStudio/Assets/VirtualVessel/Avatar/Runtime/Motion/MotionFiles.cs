using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The motion files of every format the app reads (avatar detailed design 7.12): a file alone, or those in
    /// a zip with their readme. A file is told by its contents, not its name, when it is checked and read. A zip
    /// is untrusted input: only the motion files in it are read, each and all of them within limits, and
    /// nothing is extracted to disk.
    /// </summary>
    public sealed class MotionFiles
    {
        public const string ZipExtension = ".zip";

        /// <summary>The most read from one zip, bytes: far above a few dances with their faces and cameras.</summary>
        public const long MaxZipBytes = 256L * 1024 * 1024;

        private readonly IReadOnlyList<IMotionFormat> _formats;
        private readonly IReadOnlyList<IMotionPackage> _packages;
        private readonly Func<string, string> _decodeName;
        private readonly Func<IReadOnlyList<string>, IReadOnlyList<string>> _termsFiles;

        /// <param name="formats">The formats, tried in order.</param>
        /// <param name="decodeName">
        /// A zip entry's name, read as Latin-1, decoded again; zips from Japan often keep names in Shift_JIS
        /// without saying so. Null keeps them as read.
        /// </param>
        /// <param name="termsFiles">The names of the files that look like terms of use among a zip's paths; null finds none.</param>
        /// <param name="packages">The packages whose motions are converted when opened; null for none.</param>
        public MotionFiles(
            IReadOnlyList<IMotionFormat> formats,
            Func<string, string> decodeName = null,
            Func<IReadOnlyList<string>, IReadOnlyList<string>> termsFiles = null,
            IReadOnlyList<IMotionPackage> packages = null)
        {
            if (formats == null || formats.Count == 0)
            {
                throw new ArgumentException("At least one motion format is needed.", nameof(formats));
            }

            _formats = formats;
            _packages = packages ?? Array.Empty<IMotionPackage>();
            _decodeName = decodeName ?? (name => name);
            _termsFiles = termsFiles ?? (_ => Array.Empty<string>());
            MotionExtensions = formats.SelectMany(f => f.FileExtensions).Select(e => e.ToLowerInvariant()).Distinct().ToArray();
            FileExtensions = MotionExtensions.Concat(new[] { ZipExtension })
                .Concat(_packages.SelectMany(p => p.FileExtensions).Select(e => e.ToLowerInvariant()))
                .Distinct()
                .ToArray();
        }

        /// <summary>The extensions offered in a file dialog, with their dots: the motion files, zips of them, and packages.</summary>
        public IReadOnlyList<string> FileExtensions { get; }

        /// <summary>The extensions of the motion files themselves, with their dots.</summary>
        public IReadOnlyList<string> MotionExtensions { get; }

        /// <summary>
        /// The motion files in <paramref name="path"/>: the file itself, those in a zip, or those converted from a
        /// package. Any thread. Throws
        /// <see cref="MotionFormatException"/> for a file it does not take, and IO exceptions when it cannot be read.
        /// </summary>
        public MotionSource Open(string path, CancellationToken cancellationToken)
        {
            string extension = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            if (extension == ZipExtension)
            {
                return OpenZip(path, cancellationToken);
            }

            IMotionPackage package = _packages.FirstOrDefault(p => p.FileExtensions.Any(e => string.Equals(e, extension, StringComparison.OrdinalIgnoreCase)));
            if (package != null)
            {
                return package.Open(path, cancellationToken);
            }

            IMotionFormat format = FormatOf(extension) ?? throw new MotionFormatException($"'{extension}' is not a motion file.");
            if (new FileInfo(path).Length > format.MaxBytes)
            {
                throw new MotionFormatException("The motion file is larger than the limit.");
            }

            return new MotionSource(new[] { new MotionFile(Path.GetFileName(path), File.ReadAllBytes(path)) }, null);
        }

        /// <summary>Null when some format can read <paramref name="bytes"/>, or why the first format cannot. Any thread.</summary>
        public string Check(byte[] bytes)
        {
            (IMotionFormat format, string why) = Reader(bytes);
            return format != null ? null : why;
        }

        /// <summary>The extension, with its dot, a motion with <paramref name="bytes"/> is kept with; null when none reads it. Any thread.</summary>
        public string ExtensionFor(byte[] bytes)
        {
            return Reader(bytes).Format?.FileExtensions[0].ToLowerInvariant();
        }

        /// <summary>
        /// Parses <paramref name="bytes"/> with the format that reads them (see <see cref="IMotionFormat.Parse"/>),
        /// on the main thread. Throws <see cref="MotionFormatException"/> when none does.
        /// </summary>
        public Func<HumanMotion> Parse(byte[] bytes)
        {
            (IMotionFormat format, string why) = Reader(bytes);
            return format != null ? format.Parse(bytes) : throw new MotionFormatException(why);
        }

        private (IMotionFormat Format, string Why) Reader(byte[] bytes)
        {
            string why = null;
            foreach (IMotionFormat format in _formats)
            {
                string problem = bytes == null ? "There are no bytes." : format.Check(bytes);
                if (problem == null)
                {
                    return (format, null);
                }

                why ??= problem;
            }

            return (null, why);
        }

        private IMotionFormat FormatOf(string extension)
        {
            return _formats.FirstOrDefault(f => f.FileExtensions.Any(e => string.Equals(e, extension, StringComparison.OrdinalIgnoreCase)));
        }

        private MotionSource OpenZip(string path, CancellationToken cancellationToken)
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
                    string name = _decodeName(entry.FullName).Replace('\\', '/');
                    if (name.EndsWith("/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    names.Add(name);
                    IMotionFormat format = FormatOf(Path.GetExtension(name));
                    if (format == null || motions.Count >= MotionLibrary.MaxPerSource)
                    {
                        continue;
                    }

                    byte[] bytes = ReadLimited(entry, Math.Min(format.MaxBytes, MaxZipBytes - total));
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

            return new MotionSource(motions, _termsFiles(names));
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
