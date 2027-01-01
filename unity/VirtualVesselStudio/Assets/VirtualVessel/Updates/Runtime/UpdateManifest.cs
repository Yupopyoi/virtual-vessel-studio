using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Updates
{
    /// <summary>
    /// What a release's package must be: update.json, signed with the key only the maintainer has (app update detailed
    /// design 5). The version is in it too, so an old package cannot be offered as a new one.
    /// </summary>
    public sealed class UpdateManifest
    {
        public const int SchemaVersion = 1;

        private const int MaxDepth = 16;

        // Whole numbers stay exact in a double up to here, far above any package.
        private const double MaxSize = 9007199254740991;

        private UpdateManifest(ReleaseVersion version, long size, string sha256, long unpackedSize)
        {
            Version = version;
            Size = size;
            Sha256 = sha256;
            UnpackedSize = unpackedSize;
        }

        public ReleaseVersion Version { get; }

        /// <summary>The package's size in bytes.</summary>
        public long Size { get; }

        /// <summary>The package's SHA-256 in lower-case hexadecimal.</summary>
        public string Sha256 { get; }

        /// <summary>The size of its files together, in bytes.</summary>
        public long UnpackedSize { get; }

        /// <summary>The package's name (tools/release/build-release.ps1). Pure.</summary>
        public static string PackageNameOf(ReleaseVersion version)
        {
            return $"VirtualVesselStudio-v{version}-win-x64.zip";
        }

        /// <summary>Reads a manifest whose signature was checked. Pure.</summary>
        /// <exception cref="FormatException">It is not one this version can use.</exception>
        public static UpdateManifest Parse(byte[] bytes)
        {
            try
            {
                JsonValue json = JsonValue.Parse(Encoding.UTF8.GetString(bytes), MaxDepth);
                string sha256 = json["sha256"]?.AsText();
                double size = json["size"]?.AsNumber() ?? 0;
                double unpacked = json["unpackedSize"]?.AsNumber() ?? 0;
                if (json["schemaVersion"]?.AsNumber() != SchemaVersion
                    || !ReleaseVersion.TryParse(json["version"]?.AsText(), out ReleaseVersion version)
                    || json["package"]?.AsText() != PackageNameOf(version)
                    || sha256 == null || sha256.Length != 64 || !sha256.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))
                    || !IsSize(size) || !IsSize(unpacked))
                {
                    throw new FormatException("The update manifest is not one this version can use.");
                }

                return new UpdateManifest(version, (long)size, sha256, (long)unpacked);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                throw new FormatException("The update manifest could not be read.", exception);
            }
        }

        private static bool IsSize(double value)
        {
            return value >= 1 && value <= MaxSize && Math.Floor(value) == value;
        }
    }

    /// <summary>Checks a manifest's signature: RSA with SHA-256, PKCS #1 v1.5.</summary>
    public static class UpdateSignature
    {
        /// <summary>Whether <paramref name="signature"/> (Base64) is of <paramref name="content"/> by any of <paramref name="keys"/>. Pure.</summary>
        public static bool IsValid(byte[] content, string signature, IReadOnlyList<UpdateKey> keys)
        {
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String((signature ?? string.Empty).Trim());
            }
            catch (FormatException)
            {
                return false;
            }

            foreach (UpdateKey key in keys)
            {
                // A signature is as long as its key. Unity's runtime fails on another length instead of refusing it.
                byte[] modulus = Convert.FromBase64String(key.Modulus);
                if (bytes.Length != modulus.Length)
                {
                    continue;
                }

                using RSA rsa = RSA.Create();
                rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = Convert.FromBase64String(key.Exponent) });
                if (rsa.VerifyData(content, bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The public half of a signing key, its parts in Base64.</summary>
    public sealed class UpdateKey
    {
        public UpdateKey(string modulus, string exponent)
        {
            Modulus = modulus ?? throw new ArgumentNullException(nameof(modulus));
            Exponent = exponent ?? throw new ArgumentNullException(nameof(exponent));
        }

        public string Modulus { get; }

        public string Exponent { get; }
    }
}
