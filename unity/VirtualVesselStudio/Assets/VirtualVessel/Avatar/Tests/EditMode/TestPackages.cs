using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Builds small unitypackages (gzip-compressed ustar) in memory for tests.</summary>
    internal static class TestPackages
    {
        internal readonly struct Entry
        {
            public Entry(string name, byte[] data, char type, string linkTarget)
            {
                Name = name;
                Data = data;
                Type = type;
                LinkTarget = linkTarget;
            }

            public string Name { get; }

            public byte[] Data { get; }

            public char Type { get; }

            public string LinkTarget { get; }
        }

        public static Entry FileEntry(string name, string text)
        {
            return FileEntry(name, Encoding.UTF8.GetBytes(text));
        }

        public static Entry FileEntry(string name, byte[] data)
        {
            return new Entry(name, data, '0', null);
        }

        public static Entry DirEntry(string name)
        {
            return new Entry(name, new byte[0], '5', null);
        }

        public static Entry LinkEntry(string name, string target)
        {
            return new Entry(name, new byte[0], '2', target);
        }

        /// <summary>The three entries Unity writes for one asset.</summary>
        public static IEnumerable<Entry> Asset(string guid, string pathName, string meta, string body)
        {
            yield return FileEntry(guid + "/pathname", pathName);
            if (meta != null)
            {
                yield return FileEntry(guid + "/asset.meta", meta);
            }

            if (body != null)
            {
                yield return FileEntry(guid + "/asset", body);
            }
        }

        /// <summary>The same for a binary body, such as an FBX file or an image.</summary>
        public static IEnumerable<Entry> Asset(string guid, string pathName, string meta, byte[] body)
        {
            yield return FileEntry(guid + "/pathname", pathName);
            yield return FileEntry(guid + "/asset.meta", meta);
            yield return FileEntry(guid + "/asset", body);
        }

        public static byte[] Package(IEnumerable<Entry> entries)
        {
            return Gzip(Tar(entries));
        }

        public static byte[] Package(params Entry[] entries)
        {
            return Gzip(Tar(entries));
        }

        public static byte[] Gzip(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionMode.Compress))
                {
                    gzip.Write(data, 0, data.Length);
                }

                return output.ToArray();
            }
        }

        // Writes a minimal ustar archive, as Unity's exporter does.
        public static byte[] Tar(IEnumerable<Entry> entries)
        {
            using (var output = new MemoryStream())
            {
                foreach (Entry entry in entries)
                {
                    var header = new byte[512];
                    WriteText(header, 0, entry.Name, 100);
                    WriteText(header, 100, "0000644", 8);
                    WriteText(header, 124, Convert.ToString(entry.Data.Length, 8).PadLeft(11, '0'), 12);
                    header[156] = (byte)entry.Type;
                    if (entry.LinkTarget != null)
                    {
                        WriteText(header, 157, entry.LinkTarget, 100);
                    }

                    WriteText(header, 257, "ustar", 6);
                    for (int i = 148; i < 156; i++)
                    {
                        header[i] = (byte)' ';
                    }

                    int sum = 0;
                    foreach (byte value in header)
                    {
                        sum += value;
                    }

                    WriteText(header, 148, Convert.ToString(sum, 8).PadLeft(6, '0'), 7);
                    output.Write(header, 0, header.Length);
                    output.Write(entry.Data, 0, entry.Data.Length);
                    int padding = (512 - (entry.Data.Length % 512)) % 512;
                    output.Write(new byte[padding], 0, padding);
                }

                output.Write(new byte[1024], 0, 1024);
                return output.ToArray();
            }
        }

        private static void WriteText(byte[] block, int offset, string text, int length)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Array.Copy(bytes, 0, block, offset, Math.Min(bytes.Length, length));
        }
    }
}
