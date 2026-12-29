using NUnit.Framework;
using VirtualVessel.Application.Startup;
using VirtualVessel.Tracking;
using VirtualVessel.Video;

namespace VirtualVessel.Application.Tests
{
    public sealed class FirstTrackingSettingsTests
    {
        [Test]
        public void AFirstProfile_AtTheLightQuality_StartsWithoutTheHands()
        {
            TrackingSettings first = ApplicationComposition.FirstTrackingSettings(new TrackingSettings(), true, VideoQualityLevel.Light);

            Assert.That(first.Regions, Is.EqualTo(TrackingRegions.Face | TrackingRegions.Body));
        }

        [Test]
        public void SavedSettingsAndTheStandardQuality_StayAsTheyAre()
        {
            var saved = new TrackingSettings();

            Assert.That(ApplicationComposition.FirstTrackingSettings(saved, false, VideoQualityLevel.Light).Regions, Is.EqualTo(TrackingRegions.All), "The user's choice wins.");
            Assert.That(ApplicationComposition.FirstTrackingSettings(saved, true, VideoQualityLevel.Standard).Regions, Is.EqualTo(TrackingRegions.All));
            Assert.That(saved.Regions, Is.EqualTo(TrackingRegions.All), "Not changed in place.");
        }
    }
}
