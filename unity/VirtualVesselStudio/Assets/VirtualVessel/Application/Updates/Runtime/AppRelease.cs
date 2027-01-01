using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VirtualVessel.Application.Updates
{
    /// <summary>A release on GitHub newer than the application that runs (app update detailed design 4).</summary>
    public sealed class AppRelease
    {
        public AppRelease(ReleaseVersion version, string pageUrl, string notes, string packageUrl, string manifestUrl, string signatureUrl)
        {
            Version = version;
            PageUrl = pageUrl;
            Notes = notes ?? string.Empty;
            PackageUrl = packageUrl;
            ManifestUrl = manifestUrl;
            SignatureUrl = signatureUrl;
        }

        public ReleaseVersion Version { get; }

        /// <summary>The release's page, for reading and for updating by hand.</summary>
        public string PageUrl { get; }

        /// <summary>The release notes, in Markdown. Not signed: shown as plain text only.</summary>
        public string Notes { get; }

        public string PackageUrl { get; }

        public string ManifestUrl { get; }

        public string SignatureUrl { get; }

        /// <summary>Whether it has everything the application needs to update by itself.</summary>
        public bool HasPackage => PackageUrl != null && ManifestUrl != null && SignatureUrl != null;
    }

    /// <summary>Reads GitHub's list of releases.</summary>
    public static class AppReleases
    {
        public const string Repository = "https://github.com/Yupopyoi/virtual-vessel-studio/";

        // The newest releases come first. The list and not "latest", which would be Voice Lab's components if one of
        // those were ever published as a full release.
        public const string ListUrl = "https://api.github.com/repos/Yupopyoi/virtual-vessel-studio/releases?per_page=30";

        public const string ManifestName = "update.json";
        public const string SignatureName = "update.json.sig";

        /// <summary>
        /// The newest full release in <paramref name="json"/> newer than <paramref name="current"/>; null for none. Drafts,
        /// pre-releases, and releases of anything else are passed over. Pure.
        /// </summary>
        /// <exception cref="FormatException">The reply is not a list of releases.</exception>
        public static AppRelease Newest(string json, ReleaseVersion current)
        {
            try
            {
                return JArray.Parse(json).OfType<JObject>()
                    .Where(release => !release.Value<bool>("draft") && !release.Value<bool>("prerelease"))
                    .Select(Read)
                    .Where(release => release != null && release.Version.CompareTo(current) > 0)
                    .OrderByDescending(release => release.Version)
                    .FirstOrDefault();
            }
            catch (Exception exception) when (exception is JsonException || exception is ArgumentException || exception is FormatException || exception is InvalidCastException)
            {
                throw new FormatException("The list of releases could not be read.", exception);
            }
        }

        private static AppRelease Read(JObject json)
        {
            string tag = json.Value<string>("tag_name");
            string page = json.Value<string>("html_url");
            if (!ReleaseVersion.TryParse(tag, out ReleaseVersion version) || !IsOurs(page))
            {
                return null;
            }

            var assets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JObject asset in (json["assets"] as JArray ?? new JArray()).OfType<JObject>())
            {
                string name = asset.Value<string>("name");
                string url = asset.Value<string>("browser_download_url");

                // "uploaded" is a finished upload; a file still being uploaded would end early.
                if (name != null && IsOurs(url) && asset.Value<string>("state") == "uploaded")
                {
                    assets[name] = url;
                }
            }

            assets.TryGetValue(UpdateManifest.PackageNameOf(version), out string package);
            assets.TryGetValue(ManifestName, out string manifest);
            assets.TryGetValue(SignatureName, out string signature);
            return new AppRelease(version, page, json.Value<string>("body"), package, manifest, signature);
        }

        // The pages are opened in the browser and the files downloaded, so only this project's are taken.
        private static bool IsOurs(string url)
        {
            return url != null && url.StartsWith(Repository, StringComparison.Ordinal);
        }
    }
}
