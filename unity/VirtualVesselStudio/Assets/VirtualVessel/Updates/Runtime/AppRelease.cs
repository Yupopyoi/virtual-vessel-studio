using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Updates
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

        // A release, its assets, an asset, and its uploader are five levels; text made of brackets is refused.
        private const int MaxDepth = 16;

        /// <summary>
        /// The newest full release in <paramref name="json"/> newer than <paramref name="current"/>; null for none. Drafts,
        /// pre-releases, and releases of anything else are passed over. Pure.
        /// </summary>
        /// <exception cref="FormatException">The reply is not a list of releases.</exception>
        public static AppRelease Newest(string json, ReleaseVersion current)
        {
            try
            {
                return JsonValue.ParseList(json, MaxDepth).Items
                    .Where(release => release.Kind == JsonKind.Object)
                    .Where(release => !IsTrue(release, "draft") && !IsTrue(release, "prerelease"))
                    .Select(Read)
                    .Where(release => release != null && release.Version.CompareTo(current) > 0)
                    .OrderByDescending(release => release.Version)
                    .FirstOrDefault();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is FormatException || exception is InvalidOperationException)
            {
                throw new FormatException("The list of releases could not be read.", exception);
            }
        }

        private static AppRelease Read(JsonValue json)
        {
            string tag = TextOf(json, "tag_name");
            string page = TextOf(json, "html_url");
            if (!ReleaseVersion.TryParse(tag, out ReleaseVersion version) || !IsOurs(page))
            {
                return null;
            }

            var assets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonValue asset in json["assets"]?.Items ?? Enumerable.Empty<JsonValue>())
            {
                string name = TextOf(asset, "name");
                string url = TextOf(asset, "browser_download_url");

                // "uploaded" is a finished upload; a file still being uploaded would end early.
                if (name != null && IsOurs(url) && TextOf(asset, "state") == "uploaded")
                {
                    assets[name] = url;
                }
            }

            assets.TryGetValue(UpdateManifest.PackageNameOf(version), out string package);
            assets.TryGetValue(ManifestName, out string manifest);
            assets.TryGetValue(SignatureName, out string signature);
            return new AppRelease(version, page, TextOf(json, "body"), package, manifest, signature);
        }

        private static bool IsTrue(JsonValue json, string name)
        {
            return json[name]?.AsBool() ?? false;
        }

        // Null for a missing field and for a JSON null, which GitHub gives for a release without notes.
        private static string TextOf(JsonValue json, string name)
        {
            JsonValue value = json[name];
            return value == null || value.Kind == JsonKind.Null ? null : value.AsText();
        }

        // The pages are opened in the browser and the files downloaded, so only this project's are taken.
        private static bool IsOurs(string url)
        {
            return url != null && url.StartsWith(Repository, StringComparison.Ordinal);
        }
    }
}
