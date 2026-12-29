using NUnit.Framework;
using VirtualVessel.Core.State;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video;

namespace VirtualVessel.UI.Tests
{
    public sealed class RenderingCardTests
    {
        [Test]
        public void AChoiceOfAnotherLevel_WaitsForTheNextStart()
        {
            Assert.That(RenderingCard.WaitsForNextStart(VideoQuality.Auto, VideoQualityLevel.Light, VideoQualityLevel.Light), Is.False);
            Assert.That(RenderingCard.WaitsForNextStart(VideoQuality.Light, VideoQualityLevel.Light, VideoQualityLevel.Light), Is.False, "Automatic already gives light.");
            Assert.That(RenderingCard.WaitsForNextStart(VideoQuality.Standard, VideoQualityLevel.Light, VideoQualityLevel.Light), Is.True);
            Assert.That(RenderingCard.WaitsForNextStart(VideoQuality.Auto, VideoQualityLevel.Standard, VideoQualityLevel.Light), Is.True);
        }

        [Test]
        public void TheCard_ShowsTheChoice()
        {
            var card = new RenderingCard(new FakeQuality(VideoQualityLevel.Light, VideoQualityLevel.Light));

            Assert.That(card.Choice.value, Is.EqualTo(VideoQuality.Auto));
            Assert.That(card.Row.DescriptionKey, Is.Null, "Nothing waits for the next start.");
        }

        internal sealed class FakeQuality : IVideoQuality
        {
            private readonly ObservableValue<string> _chosen = new ObservableValue<string>(VideoQuality.Auto);

            public FakeQuality(VideoQualityLevel active, VideoQualityLevel automatic)
            {
                Active = active;
                Automatic = automatic;
            }

            public IReadOnlyObservable<string> Chosen => _chosen;

            public VideoQualityLevel Active { get; }

            public VideoQualityLevel Automatic { get; }

            public void Choose(string choice)
            {
                _chosen.Set(choice);
            }
        }
    }
}
