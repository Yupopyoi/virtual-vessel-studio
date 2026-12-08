using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>Limits for extracting an untrusted package (VRChat avatar import detailed design 10).</summary>
    public readonly struct UnityPackageLimits
    {
        public UnityPackageLimits(long maxTotalBytes, long maxEntryBytes, int maxEntries, int maxRatio, int maxTextBytes)
        {
            MaxTotalBytes = maxTotalBytes;
            MaxEntryBytes = maxEntryBytes;
            MaxEntries = maxEntries;
            MaxRatio = maxRatio;
            MaxTextBytes = maxTextBytes;
        }

        /// <summary>4 GB in total, 512 MB per asset, 100,000 entries, 1:200 compression, 1 MB per meta or path.</summary>
        public static UnityPackageLimits Default => new UnityPackageLimits(4L << 30, 512L << 20, 100000, 200, 1 << 20);

        public long MaxTotalBytes { get; }

        public long MaxEntryBytes { get; }

        public int MaxEntries { get; }

        /// <summary>The largest allowed ratio of extracted to compressed bytes, against compression bombs.</summary>
        public int MaxRatio { get; }

        /// <summary>The largest .meta or pathname entry kept in memory.</summary>
        public long MaxTextBytes { get; }
    }

    /// <summary>Thrown when a package is not a readable unitypackage or exceeds <see cref="UnityPackageLimits"/>.</summary>
    public sealed class UnityPackageException : Exception
    {
        public UnityPackageException(string message)
            : base(message)
        {
        }
    }

    /// <summary>One asset of a package: its GUID, original path, meta text, and extracted body.</summary>
    public sealed class UnityAsset
    {
        public UnityAsset(string guid, string pathName, string metaText, string bodyFile, long bodyLength)
        {
            Guid = guid;
            PathName = pathName;
            MetaText = metaText;
            BodyFile = bodyFile;
            BodyLength = bodyLength;
        }

        public string Guid { get; }

        /// <summary>The path in the author's project, such as "Assets/Avatar/Avatar.prefab". For display and identification only; never used as a file path.</summary>
        public string PathName { get; }

        /// <summary>The .meta text, or null.</summary>
        public string MetaText { get; }

        /// <summary>The extracted body under the cache folder, or null for folders and assets without a body.</summary>
        public string BodyFile { get; }

        public long BodyLength { get; }

        /// <summary>The lower-case extension of <see cref="PathName"/>, such as ".prefab".</summary>
        public string Extension => PathName == null ? string.Empty : System.IO.Path.GetExtension(PathName).ToLowerInvariant();
    }

    /// <summary>
    /// Extracts a .unitypackage (a gzip-compressed tar of "&lt;guid&gt;/asset", "asset.meta", and
    /// "pathname" entries) into a cache folder and indexes it by GUID (VRChat avatar import detailed design
    /// 6.1, 13). Entry names are used only after they match that pattern, and bodies are written only to
    /// "&lt;cache&gt;/&lt;guid&gt;/asset".
    /// </summary>
    public sealed class UnityPackageReader
    {
        private const int BlockSize = 512;

        private UnityPackageReader(IReadOnlyDictionary<string, UnityAsset> assets, int skippedEntries)
        {
            Assets = assets;
            SkippedEntries = skippedEntries;
        }

        /// <summary>Assets by lower-case GUID.</summary>
        public IReadOnlyDictionary<string, UnityAsset> Assets { get; }

        /// <summary>Entries that were not part of the asset pattern and were ignored.</summary>
        public int SkippedEntries { get; }

        /// <summary>Extracts <paramref name="packagePath"/> into <paramref name="cacheFolder"/>, which must be empty or missing.</summary>
        /// <exception cref="UnityPackageException">Not a unitypackage, or over a limit.</exception>
        public static UnityPackageReader Extract(string packagePath, string cacheFolder, UnityPackageLimits limits)
        {
            if (packagePath == null)
            {
                throw new ArgumentNullException(nameof(packagePath));
            }

            if (cacheFolder == null)
            {
                throw new ArgumentNullException(nameof(cacheFolder));
            }

            using (FileStream file = File.OpenRead(packagePath))
            {
                return Extract(file, cacheFolder, limits);
            }
        }

        /// <summary>Extracts from a stream positioned at the gzip header.</summary>
        public static UnityPackageReader Extract(Stream compressed, string cacheFolder, UnityPackageLimits limits)
        {
            Directory.CreateDirectory(cacheFolder);
            var metas = new Dictionary<string, string>();
            var paths = new Dictionary<string, string>();
            var bodies = new Dictionary<string, long>();
            int skipped = 0;
            int entries = 0;
            long total = 0;
            var counter = new CountingStream(compressed);
            try
            {
                using (var gzip = new GZipStream(counter, CompressionMode.Decompress))
                {
                    var header = new byte[BlockSize];
                    while (true)
                    {
                        if (!ReadExactly(gzip, header, BlockSize))
                        {
                            break;
                        }

                        if (IsZeroBlock(header))
                        {
                            break;
                        }

                        if (++entries > limits.MaxEntries)
                        {
                            throw new UnityPackageException("The package has too many entries.");
                        }

                        TarEntry entry = ReadHeader(header);
                        if (entry.Size > limits.MaxEntryBytes)
                        {
                            throw new UnityPackageException("An entry of the package is too large.");
                        }

                        total += entry.Size;
                        if (total > limits.MaxTotalBytes)
                        {
                            throw new UnityPackageException("The package is too large when extracted.");
                        }

                        // The ratio is checked after each entry is extracted, not on the declared size: a
                        // large real asset at the start would otherwise look like a bomb.
                        long padded = (entry.Size + BlockSize - 1) / BlockSize * BlockSize;
                        bool regular = entry.Type == '0' || entry.Type == '\0';
                        if (entry.Type == '5')
                        {
                            // The "<guid>/" folder entries carry nothing.
                            Skip(gzip, padded);
                            continue;
                        }

                        if (!regular || !TryClassify(entry.Name, out string guid, out string part))
                        {
                            Skip(gzip, padded);
                            skipped++;
                            CheckRatio(total, counter.BytesRead, limits);
                            continue;
                        }

                        if (part == "asset")
                        {
                            string folder = System.IO.Path.Combine(cacheFolder, guid);
                            Directory.CreateDirectory(folder);
                            using (FileStream output = File.Create(System.IO.Path.Combine(folder, "asset")))
                            {
                                Copy(gzip, output, entry.Size);
                            }

                            Skip(gzip, padded - entry.Size);
                            bodies[guid] = entry.Size;
                        }
                        else if (part == "asset.meta" || part == "pathname")
                        {
                            if (entry.Size > limits.MaxTextBytes)
                            {
                                throw new UnityPackageException("A meta or path entry of the package is too large.");
                            }

                            var buffer = new byte[entry.Size];
                            if (!ReadExactly(gzip, buffer, buffer.Length))
                            {
                                throw new UnityPackageException("The package ends inside an entry.");
                            }

                            Skip(gzip, padded - entry.Size);
                            string text = DecodeText(buffer);
                            if (part == "pathname")
                            {
                                paths[guid] = FirstLine(text);
                            }
                            else
                            {
                                metas[guid] = text;
                            }
                        }
                        else
                        {
                            // preview.png: the Unity Editor's thumbnail, not needed.
                            Skip(gzip, padded);
                        }

                        CheckRatio(total, counter.BytesRead, limits);
                    }
                }
            }
            catch (InvalidDataException e)
            {
                throw new UnityPackageException("The package is not a valid gzip file: " + e.Message);
            }
            catch (EndOfStreamException)
            {
                throw new UnityPackageException("The package ends inside an entry.");
            }
            catch (IOException e) when (!(e is CacheWriteException))
            {
                // Mono's GZipStream reports corrupt data as a plain IOException.
                throw new UnityPackageException("The package data is corrupt: " + e.Message);
            }

            var assets = new Dictionary<string, UnityAsset>();
            var guids = new HashSet<string>(paths.Keys);
            guids.UnionWith(metas.Keys);
            guids.UnionWith(bodies.Keys);
            foreach (string guid in guids)
            {
                paths.TryGetValue(guid, out string path);
                metas.TryGetValue(guid, out string meta);
                bool hasBody = bodies.TryGetValue(guid, out long length);
                string bodyFile = hasBody ? System.IO.Path.Combine(cacheFolder, guid, "asset") : null;
                assets[guid] = new UnityAsset(guid, path, meta, bodyFile, length);
            }

            return new UnityPackageReader(assets, skipped);
        }

        /// <summary>
        /// Splits "&lt;guid&gt;/&lt;part&gt;" (optionally after "./"). The GUID must be 32 hexadecimal
        /// digits and the part one of asset, asset.meta, pathname, preview.png. Pure.
        /// </summary>
        public static bool TryClassify(string name, out string guid, out string part)
        {
            guid = null;
            part = null;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            string trimmed = name.StartsWith("./", StringComparison.Ordinal) ? name.Substring(2) : name;
            string[] pieces = trimmed.Split('/');
            if (pieces.Length != 2 || !IsGuid(pieces[0]))
            {
                return false;
            }

            switch (pieces[1])
            {
                case "asset":
                case "asset.meta":
                case "pathname":
                case "preview.png":
                    guid = pieces[0].ToLowerInvariant();
                    part = pieces[1];
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>True for exactly 32 hexadecimal digits. Pure.</summary>
        public static bool IsGuid(string text)
        {
            if (text == null || text.Length != 32)
            {
                return false;
            }

            foreach (char c in text)
            {
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Reads the text body of an asset (a prefab, material, or similar) up to <paramref name="maxBytes"/>.</summary>
        public static string ReadText(UnityAsset asset, long maxBytes)
        {
            if (asset?.BodyFile == null)
            {
                return null;
            }

            if (asset.BodyLength > maxBytes)
            {
                throw new UnityPackageException("An asset is too large to read as text.");
            }

            return DecodeText(File.ReadAllBytes(asset.BodyFile));
        }

        private readonly struct TarEntry
        {
            public TarEntry(string name, long size, char type)
            {
                Name = name;
                Size = size;
                Type = type;
            }

            public string Name { get; }

            public long Size { get; }

            public char Type { get; }
        }

        private static TarEntry ReadHeader(byte[] header)
        {
            string name = ReadString(header, 0, 100);
            string prefix = ReadString(header, 345, 155);
            bool ustar = ReadString(header, 257, 5) == "ustar";
            if (ustar && prefix.Length > 0)
            {
                name = prefix + "/" + name;
            }

            long size = ReadSize(header, 124, 12);
            char type = (char)header[156];
            return new TarEntry(name, size, type);
        }

        private static long ReadSize(byte[] header, int offset, int length)
        {
            // GNU base-256 for sizes over 8 GB; such entries are over any limit anyway.
            if ((header[offset] & 0x80) != 0)
            {
                return long.MaxValue;
            }

            string text = ReadString(header, offset, length).Trim(' ', '\0');
            if (text.Length == 0)
            {
                return 0;
            }

            try
            {
                return Convert.ToInt64(text, 8);
            }
            catch (FormatException)
            {
                throw new UnityPackageException("The package has a broken entry header.");
            }
        }

        private static string ReadString(byte[] data, int offset, int length)
        {
            int end = offset;
            while (end < offset + length && data[end] != 0)
            {
                end++;
            }

            return Encoding.UTF8.GetString(data, offset, end - offset);
        }

        private static bool IsZeroBlock(byte[] block)
        {
            foreach (byte value in block)
            {
                if (value != 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static void CheckRatio(long extracted, long compressed, UnityPackageLimits limits)
        {
            // Small packages are allowed any ratio; a bomb needs volume to do harm.
            if (extracted > (64L << 20) && extracted > compressed * limits.MaxRatio)
            {
                throw new UnityPackageException("The package expands too much when extracted.");
            }
        }

        private static string DecodeText(byte[] bytes)
        {
            int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
        }

        private static string FirstLine(string text)
        {
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            return end < 0 ? text : text.Substring(0, end);
        }

        private static bool ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n == 0)
                {
                    if (read == 0)
                    {
                        return false;
                    }

                    throw new EndOfStreamException();
                }

                read += n;
            }

            return true;
        }

        private static void Skip(Stream stream, long count)
        {
            var buffer = new byte[81920];
            while (count > 0)
            {
                int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
                if (n == 0)
                {
                    throw new EndOfStreamException();
                }

                count -= n;
            }
        }

        private static void Copy(Stream source, Stream destination, long count)
        {
            var buffer = new byte[81920];
            while (count > 0)
            {
                int n = source.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
                if (n == 0)
                {
                    throw new EndOfStreamException();
                }

                try
                {
                    destination.Write(buffer, 0, n);
                }
                catch (IOException e)
                {
                    throw new CacheWriteException(e);
                }

                count -= n;
            }
        }

        // A failure to write the cache (for example a full disk), kept apart from corrupt package data.
        private sealed class CacheWriteException : IOException
        {
            public CacheWriteException(IOException inner)
                : base("The extracted asset could not be written: " + inner.Message, inner)
            {
            }
        }

        // Counts compressed bytes so the expansion ratio can be checked while extracting.
        private sealed class CountingStream : Stream
        {
            private readonly Stream _inner;

            public CountingStream(Stream inner)
            {
                _inner = inner;
            }

            public long BytesRead { get; private set; }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = _inner.Read(buffer, offset, count);
                BytesRead += n;
                return n;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            protected override void Dispose(bool disposing)
            {
                // The caller owns the inner stream.
            }
        }
    }
}
