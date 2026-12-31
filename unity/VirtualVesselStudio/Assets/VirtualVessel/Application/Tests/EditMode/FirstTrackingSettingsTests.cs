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
            Assert.That(first.Running, Is.True);
        }

        [Test]
        public void AFirstProfile_StartsTracking_WithEveryPartAtTheStandardQuality()
        {
            TrackingSettings first = ApplicationComposition.FirstTrackingSettings(new TrackingSettings(), true, VideoQualityLevel.Standard);

            Assert.That(first.Running, Is.True, "Choosing a camera is all it takes.");
            Assert.That(first.Regions, Is.EqualTo(TrackingRegions.All));
        }

        [Test]
        public void SavedSettings_StayAsTheyAre()
        {
            var saved = new TrackingSettings();

            TrackingSettings kept = ApplicationComposition.FirstTrackingSettings(saved, false, VideoQualityLevel.Light);
            Assert.That(kept.Regions, Is.EqualTo(TrackingRegions.All), "The user's choice wins.");
            Assert.That(kept.Running, Is.False, "Tracking the user stopped stays stopped.");
            ApplicationComposition.FirstTrackingSettings(saved, true, VideoQualityLevel.Light);
            Assert.That(saved.Regions, Is.EqualTo(TrackingRegions.All), "Not changed in place.");
            Assert.That(saved.Running, Is.False);
        }
    }
}
