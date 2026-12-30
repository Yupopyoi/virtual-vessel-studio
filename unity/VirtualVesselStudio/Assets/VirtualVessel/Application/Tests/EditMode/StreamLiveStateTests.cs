using System;
using NUnit.Framework;
using VirtualVessel.Application.Startup;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;

namespace VirtualVessel.Application.Tests
{
    /// <summary>What the parts on the stream call live (stream parts detailed design 6).</summary>
    public sealed class StreamLiveStateTests
    {
        [TestCase(StreamingState.Idle, false)]
        [TestCase(StreamingState.Connecting, false)]
        [TestCase(StreamingState.Live, true)]
        [TestCase(StreamingState.Reconnecting, true)]
        [TestCase(StreamingState.Stopping, false)]
        [TestCase(StreamingState.Failed, false)]
        public void OnlyAStreamTheViewersSee_IsLive(StreamingState state, bool live)
        {
            StreamLiveState result = ApplicationComposition.LiveStateOf(state, TimeSpan.FromSeconds(9));
            Assert.That(result.Live, Is.EqualTo(live));
            Assert.That(result.Elapsed, Is.EqualTo(live ? TimeSpan.FromSeconds(9) : TimeSpan.Zero));
        }
    }
}
