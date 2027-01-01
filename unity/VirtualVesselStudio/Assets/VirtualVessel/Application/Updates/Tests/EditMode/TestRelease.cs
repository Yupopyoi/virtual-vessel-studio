using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VirtualVessel.Application.Updates.Tests
{
    /// <summary>A release as the release script makes it, signed with a key made for the test, served from memory.</summary>
    internal sealed class TestRelease : IUpdateSource
    {
        public const string Executable = "App.exe";

        private static readonly RSA s_rsa = CreateKey();

        private readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>();

        public TestRelease(string version, IReadOnlyDictionary<string, string> files = null)
        {
            Version = version;
            Package = Zip(files ?? Files());
            Manifest = ManifestOf(version, Package);
            Publish();
        }

        public static UpdateKey Key
        {
            get
            {
                RSAParameters key = s_rsa.ExportParameters(false);
                return new UpdateKey(Convert.ToBase64String(key.Modulus), Convert.ToBase64String(key.Exponent));
            }
        }

        public string Version { get; }

        public byte[] Package { get; set; }

        public string Manifest { get; set; }

        public string Signature { get; set; }

        /// <summary>Thrown by every request; null for none.</summary>
        public Exception Failure { get; set; }

        /// <summary>A download waits for this.</summary>
        public Task Hold { get; set; } = Task.CompletedTask;

        public static IReadOnlyDictionary<string, string> Files()
        {
            return new Dictionary<string, string>
            {
                [Executable] = "new app",
                ["App_Data/データ.bin"] = "new data",
                [UpdatePackage.FileListName] = Executable + "\nApp_Data/データ.bin\n" + UpdatePackage.FileListName + "\n",
            };
        }

        public static byte[] Zip(IReadOnlyDictionary<string, string> files, string root = UpdatePackage.RootFolder + "/")
        {
            using var bytes = new MemoryStream();
            using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (KeyValuePair<string, string> file in files)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(root + file.Key).Open());
                    writer.Write(file.Value);
                }
            }

            return bytes.ToArray();
        }

        public static string ManifestOf(string version, byte[] package, string extra = "")
        {
            using SHA256 sha256 = SHA256.Create();
            string hash = string.Concat(sha256.ComputeHash(package).Select(b => b.ToString("x2")));
            return $"{{\"schemaVersion\":1,\"version\":\"{version}\",\"package\":\"VirtualVesselStudio-v{version}-win-x64.zip\",\"size\":{package.Length},\"sha256\":\"{hash}\",\"unpackedSize\":100{extra}}}";
        }

        public static string Sign(string text)
        {
            return Convert.ToBase64String(s_rsa.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        }

        /// <summary>One release of GitHub's list, with the files of an update.</summary>
        public static string Json(string tag, bool prerelease = false, bool draft = false, string notes = "", string repository = AppReleases.Repository)
        {
            string version = tag.TrimStart('v');
            string Asset(string name) => $"{{\"name\":\"{name}\",\"state\":\"uploaded\",\"browser_download_url\":\"{repository}releases/download/{tag}/{name}\"}}";
            return $"{{\"tag_name\":\"{tag}\",\"html_url\":\"{repository}releases/tag/{tag}\",\"draft\":{(draft ? "true" : "false")},\"prerelease\":{(prerelease ? "true" : "false")},\"body\":\"{notes}\","
                + $"\"assets\":[{Asset($"VirtualVesselStudio-v{version}-win-x64.zip")},{Asset("update.json")},{Asset("update.json.sig")},{Asset("SHA256SUMS.txt")}]}}";
        }

        /// <summary>Puts what the properties hold where the application looks.</summary>
        public void Publish(bool sign = true)
        {
            if (sign)
            {
                Signature = Sign(Manifest);
            }

            string folder = $"{AppReleases.Repository}releases/download/v{Version}/";
            _files[AppReleases.ListUrl] = Encoding.UTF8.GetBytes("[" + Json("v" + Version) + "]");
            _files[folder + UpdateManifest.PackageNameOf(Parse(Version))] = Package;
            _files[folder + AppReleases.ManifestName] = Encoding.UTF8.GetBytes(Manifest);
            _files[folder + AppReleases.SignatureName] = Encoding.ASCII.GetBytes(Signature);
        }

        public static ReleaseVersion Parse(string version)
        {
            ReleaseVersion.TryParse(version, out ReleaseVersion parsed);
            return parsed;
        }

        public Task<byte[]> ReadAsync(string url, int maxBytes, CancellationToken cancellationToken)
        {
            return Failure != null ? Task.FromException<byte[]>(Failure) : Task.FromResult(_files[url]);
        }

        public async Task DownloadAsync(string url, string path, long size, IProgress<long> received, CancellationToken cancellationToken)
        {
            await Task.WhenAny(Hold, Task.Delay(Timeout.Infinite, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllBytes(path, _files[url]);
            received.Report(size);
        }

        private static RSA CreateKey()
        {
            // RSA.Create(int) is not in Unity's runtime; the provider's constructor sets the size.
            return new RSACryptoServiceProvider(2048);
        }
    }
}
