using System;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace VirtualVessel.Updates.Tests
{
    public sealed class ReleaseReadingTests
    {
        [TestCase("1.2.3", true)]
        [TestCase("v1.2.3", true)]
        [TestCase("v1.2", false)]
        [TestCase("v1.2.3-beta", false)]
        [TestCase("v1.2.-3", false)]
        [TestCase("voice-components-v0.1", false)]
        [TestCase("v99999999999.0.0", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void OnlyAReleasesNumber_IsAVersion(string text, bool expected)
        {
            Assert.That(ReleaseVersion.TryParse(text, out _), Is.EqualTo(expected));
        }

        [Test]
        public void Versions_CompareByNumber()
        {
            Assert.That(TestRelease.Parse("0.10.0").CompareTo(TestRelease.Parse("0.9.9")), Is.Positive);
            Assert.That(TestRelease.Parse("v1.0.0"), Is.EqualTo(TestRelease.Parse("1.0.0")));
        }

        [Test]
        public void TheNewestFullRelease_IsFound_WhateverTheOrder()
        {
            string json = List(TestRelease.Json("v1.0.1"), TestRelease.Json("v1.10.0"), TestRelease.Json("v1.9.0"), TestRelease.Json("voice-components-v2.0"));

            AppRelease release = AppReleases.Newest(json, TestRelease.Parse("1.0.0"));

            Assert.That(release.Version.ToString(), Is.EqualTo("1.10.0"));
            Assert.That(release.HasPackage, Is.True);
        }

        [Test]
        public void DraftsPreReleasesAndOldVersions_AreNotOffered()
        {
            string json = List(TestRelease.Json("v3.0.0", draft: true), TestRelease.Json("v2.0.0", prerelease: true), TestRelease.Json("v1.0.0"), TestRelease.Json("v0.9.0"));

            Assert.That(AppReleases.Newest(json, TestRelease.Parse("1.0.0")), Is.Null);
        }

        [Test]
        public void LinksElsewhere_AreNotTaken()
        {
            Assert.That(AppReleases.Newest(List(TestRelease.Json("v2.0.0", repository: "https://example.com/")), TestRelease.Parse("1.0.0")), Is.Null);
        }

        [Test]
        public void AReleaseWithoutTheUpdatesFiles_IsOfferedByItsPageOnly()
        {
            string json = List($"{{\"tag_name\":\"v2.0.0\",\"html_url\":\"{AppReleases.Repository}releases/tag/v2.0.0\",\"draft\":false,\"prerelease\":false,\"assets\":[]}}");

            AppRelease release = AppReleases.Newest(json, TestRelease.Parse("1.0.0"));

            Assert.That(release.HasPackage, Is.False);
            Assert.That(release.PageUrl, Does.EndWith("v2.0.0"));
        }

        [TestCase("")]
        [TestCase("{\"message\":\"API rate limit exceeded\"}")]
        [TestCase("<html>")]
        [TestCase("[{\"draft\":{}}]")]
        public void AnotherReply_IsAFormatError(string json)
        {
            Assert.That(() => AppReleases.Newest(json, default), Throws.InstanceOf<FormatException>());
        }

        [Test]
        public void TheHighlights_AreThoseOfTheLanguage()
        {
            const string Notes = "intro\r\n\r\n## v1.0.0 の主な変更\r\n\r\n- **自動更新**: `更新`できます\r\n- もう一つ\r\n\r\n> 注意\r\n- 対象外\r\n\r\n## What's new in v1.0.0\n\n- Updates\n\n## Commits\n- abc";

            Assert.That(ReleaseHighlights.Of(Notes, japanese: true), Is.EqualTo(new[] { "自動更新: 更新できます", "もう一つ" }));
            Assert.That(ReleaseHighlights.Of(Notes, japanese: false), Is.EqualTo(new[] { "Updates" }));
            Assert.That(ReleaseHighlights.Of("no list", japanese: true), Is.Empty);
            Assert.That(ReleaseHighlights.Of(null, japanese: true), Is.Empty);
        }

        [Test]
        public void ASignature_IsValidOnlyForItsContentAndKey()
        {
            byte[] content = Encoding.UTF8.GetBytes("content");
            string signature = TestRelease.Sign("content");
            var other = new UpdateKey(Convert.ToBase64String(Enumerable.Repeat((byte)0xC5, 384).ToArray()), "AQAB");

            Assert.That(UpdateSignature.IsValid(content, signature + "\n", new[] { other, TestRelease.Key }), Is.True);
            Assert.That(UpdateSignature.IsValid(content, signature, new[] { other }), Is.False);
            Assert.That(UpdateSignature.IsValid(content, signature, Array.Empty<UpdateKey>()), Is.False);
            Assert.That(UpdateSignature.IsValid(Encoding.UTF8.GetBytes("Content"), signature, new[] { TestRelease.Key }), Is.False);
            Assert.That(UpdateSignature.IsValid(content, "not base64!", new[] { TestRelease.Key }), Is.False);
            Assert.That(UpdateSignature.IsValid(content, string.Empty, new[] { TestRelease.Key }), Is.False);
        }

        [Test]
        public void TheAcceptedKeys_AreWhole()
        {
            Assert.That(UpdateKeys.Accepted, Is.Not.Empty);
            foreach (UpdateKey key in UpdateKeys.Accepted)
            {
                // A key cut short or changed while it was pasted would refuse every update.
                byte[] modulus = Convert.FromBase64String(key.Modulus);
                Assert.That(modulus, Has.Length.EqualTo(3072 / 8));
                Assert.That(modulus[0] & 0x80, Is.Not.Zero);
                Assert.That(modulus[modulus.Length - 1] & 1, Is.EqualTo(1));
                Assert.That(key.Exponent, Is.EqualTo("AQAB"));
            }
        }

        [Test]
        public void AManifest_IsReadWithFieldsOfLaterVersions()
        {
            UpdateManifest manifest = UpdateManifest.Parse(Encoding.UTF8.GetBytes(TestRelease.ManifestOf("1.2.3", new byte[5], ",\"later\":1")));

            Assert.That(manifest.Version.ToString(), Is.EqualTo("1.2.3"));
            Assert.That(manifest.Size, Is.EqualTo(5));
        }

        [TestCase("\"schemaVersion\":1", "\"schemaVersion\":2")]
        [TestCase("\"version\":\"1.2.3\"", "\"version\":\"1.2.4\"")]
        [TestCase("\"size\":5", "\"size\":-5")]
        [TestCase("\"size\":5", "\"size\":\"many\"")]
        [TestCase("\"sha256\":\"", "\"sha256\":\"..")]
        [TestCase("{", "")]
        public void AManifestThatDoesNotFit_IsAFormatError(string from, string to)
        {
            string text = TestRelease.ManifestOf("1.2.3", new byte[5]).Replace(from, to);

            Assert.That(() => UpdateManifest.Parse(Encoding.UTF8.GetBytes(text)), Throws.InstanceOf<FormatException>());
        }

        private static string List(params string[] releases)
        {
            return "[" + string.Join(",", releases) + "]";
        }
    }
}
