using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>What an MMD model's zip holds: the model chosen in it and the files that look like its terms.</summary>
    internal sealed class MmdPackageContents
    {
        public MmdPackageContents(string model, IReadOnlyList<string> models, IReadOnlyList<string> termsFiles)
        {
            Model = model;
            Models = models ?? Array.Empty<string>();
            TermsFiles = termsFiles ?? Array.Empty<string>();
        }

        /// <summary>The PMX file to load, relative to the zip's root; null when the zip has none.</summary>
        public string Model { get; }

        /// <summary>Every PMX file in the zip, relative to its root.</summary>
        public IReadOnlyList<string> Models { get; }

        /// <summary>Names of files that look like the model's terms of use.</summary>
        public IReadOnlyList<string> TermsFiles { get; }
    }

    /// <summary>
    /// Reads an MMD model's zip: a PMX file with its textures, and usually a readme with the model's terms.
    /// The zip is untrusted input: names that leave the folder are skipped, and the size is limited.
    /// </summary>
    internal static class MmdPackage
    {
        /// <summary>Far above real models with their textures (a few hundred MB), and a stop for zip bombs.</summary>
        public const long MaxExtractedBytes = 4L << 30;

        private static readonly string[] s_termsExtensions = { ".txt", ".md", ".pdf", ".html", ".htm", ".rtf" };

        private static readonly string[] s_termsWords =
        {
            "readme", "read me", "license", "licence", "terms", "kiyaku", "利用規約", "規約", "はじめに", "お読みください", "読んで", "ライセンス",
        };

        // Lighter versions of a model are named so; the full one is chosen first.
        private static readonly string[] s_lightWords = { "light", "lite", "軽量", "low" };

        /// <summary>
        /// Extracts <paramref name="zipPath"/> into <paramref name="folder"/>, which must not exist, and says what
        /// is in it. Names are decoded as the zip says, or as Shift_JIS, which Japanese tools use without saying.
        /// </summary>
        public static MmdPackageContents Extract(string zipPath, string folder, CancellationToken cancellationToken)
        {
            string root = Path.GetFullPath(folder);
            Directory.CreateDirectory(root);
            var files = new List<string>();
            long total = 0;

            // Latin-1 keeps each byte of a name as one char, so a name not marked as UTF-8 can be decoded again.
            using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Read, Encoding.GetEncoding("iso-8859-1")))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string name = DecodeName(entry.FullName);
                    if (name.EndsWith("/", StringComparison.Ordinal) || name.EndsWith("\\", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string target = TargetPath(root, name);
                    if (target == null)
                    {
                        continue;
                    }

                    total += entry.Length;
                    if (total > MaxExtractedBytes)
                    {
                        throw new AvatarLoadException(AvatarProblem.TooLarge, "The MMD model's zip holds more than the limit.");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, overwrite: true);
                    files.Add(name.Replace('\\', '/'));
                }
            }

            return Describe(files);
        }

        /// <summary>The model to load and the terms files among <paramref name="files"/> (paths in the zip). Pure.</summary>
        public static MmdPackageContents Describe(IReadOnlyList<string> files)
        {
            List<string> models = files
                .Where(f => string.Equals(Path.GetExtension(f), ".pmx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => IsLight(f) ? 1 : 0)
                .ThenBy(f => f.Count(c => c == '/'))
                .ThenBy(f => f, StringComparer.Ordinal)
                .ToList();
            List<string> terms = files
                .Where(f => s_termsExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(Path.GetFileName)
                .Where(n => s_termsWords.Any(w => n.ToLowerInvariant().Contains(w)))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            return new MmdPackageContents(models.FirstOrDefault(), models, terms);
        }

        /// <summary>
        /// A zip entry's name read as Latin-1 (see <see cref="Extract"/>), decoded again: as it is when the zip
        /// marked it as UTF-8 (then it has chars above Latin-1) or it is ASCII, as UTF-8 when it is valid UTF-8,
        /// and as Shift_JIS otherwise. Pure.
        /// </summary>
        public static string DecodeName(string latin1)
        {
            if (string.IsNullOrEmpty(latin1) || latin1.Any(c => c > 0xFF) || latin1.All(c => c < 0x80))
            {
                return latin1 ?? string.Empty;
            }

            byte[] bytes = latin1.Select(c => (byte)c).ToArray();
            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (ArgumentException)
            {
                return UMT.ShiftJisDecoder.GetString(bytes, 0, bytes.Length);
            }
        }

        /// <summary>Where <paramref name="name"/> goes under <paramref name="root"/>, or null when it would leave it. Pure.</summary>
        public static string TargetPath(string root, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name) || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return null;
            }

            string full = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? root : root + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        private static bool IsLight(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            return s_lightWords.Any(w => name.Contains(w));
        }
    }
}
