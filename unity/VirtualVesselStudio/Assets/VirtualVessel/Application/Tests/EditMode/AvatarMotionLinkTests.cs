using NUnit.Framework;
using VirtualVessel.Application.Startup;
using VirtualVessel.Avatar;
using VirtualVessel.Tracking;

namespace VirtualVessel.Application.Tests
{
    /// <summary>The camera stops for the automatic motion and starts again for tracking (avatar detailed design 7.12).</summary>
    public sealed class AvatarMotionLinkTests
    {
        [Test]
        public void TheAutomaticMotion_StopsRunningTracking_AndTrackingStartsStoppedTracking()
        {
            Assert.That(AvatarMotionLink.ShouldTrack(AvatarMotion.Auto, TrackingState.Running), Is.False);
            Assert.That(AvatarMotionLink.ShouldTrack(AvatarMotion.Auto, TrackingState.Unavailable), Is.False, "A camera waited for stops waiting.");
            Assert.That(AvatarMotionLink.ShouldTrack(AvatarMotion.Auto, TrackingState.Stopped), Is.Null);
            Assert.That(AvatarMotionLink.ShouldTrack(AvatarMotion.Tracking, TrackingState.Stopped), Is.True);
            Assert.That(AvatarMotionLink.ShouldTrack(AvatarMotion.Tracking, TrackingState.Running), Is.Null);
        }
    }
}
