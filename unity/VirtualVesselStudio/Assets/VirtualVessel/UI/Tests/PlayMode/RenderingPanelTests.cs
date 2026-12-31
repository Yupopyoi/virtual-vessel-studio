using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The rendering Card on the setup screen inside the real UI root (setup.md 18).</summary>
    public sealed class RenderingPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeQuality _quality;
        private FakeFormat _format;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _quality = new FakeQuality();
            _format = new FakeFormat(new VideoFormat(1920, 1080, 30));
            _host = new GameObject(nameof(RenderingPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { VideoQuality = _quality, VideoFormat = _format }));
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_host);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator AChoice_IsSent_AndTheRowSaysItWaitsForTheNextStart()
        {
            _root.Shell.Open("setup");
            yield return null;
            RenderingCard card = _root.Content.Q<RenderingCard>();
            Assert.That(card, Is.Not.Null);
            Assert.That(card.Choice.value, Is.EqualTo(VideoQuality.Auto));
            Assert.That(card.Row.DescriptionKey, Is.Null);

            card.Choice.value = VideoQuality.Standard;
            yield return null;

            Assert.That(_quality.Chosen.Value, Is.EqualTo(VideoQuality.Standard));
            Assert.That(card.Row.DescriptionKey, Is.EqualTo(RenderingCardStrings.NextStart));

            card.Choice.value = VideoQuality.Light;
            yield return null;
            Assert.That(card.Row.DescriptionKey, Is.Null, "Light is what this run already uses.");
        }

        [UnityTest]
        public IEnumerator TheSizeAndFrameRate_AreChosenFromTheList_AndWaitForTheNextStart()
        {
            _root.Shell.Open("setup");
            yield return null;

            // The output page's: a Card elsewhere may show the quality alone.
            RenderingCard card = _root.Content.Query<RenderingCard>().Where(c => c.Size != null).First();
            Assert.That(card.Size.value, Is.EqualTo("1920x1080"));
            Assert.That(card.SizeRow.DescriptionKey, Is.Null);

            card.Size.value = "1280x720";
            yield return null;
            Assert.That(_format.Chosen.Value, Is.EqualTo(new VideoFormat(1280, 720, 30)));
            Assert.That(card.SizeRow.DescriptionKey, Is.EqualTo(RenderingCardStrings.NextStart));
            Assert.That(card.FrameRateRow.DescriptionKey, Is.Null);

            card.FrameRate.value = 1;
            yield return null;
            Assert.That(_format.Chosen.Value, Is.EqualTo(new VideoFormat(1280, 720, 60)));
            Assert.That(card.FrameRateRow.DescriptionKey, Is.EqualTo(RenderingCardStrings.NextStart));

            card.Size.value = "1920x1080";
            card.FrameRate.value = 0;
            yield return null;
            Assert.That(card.SizeRow.DescriptionKey, Is.Null, "Back to this run's format.");
            Assert.That(card.FrameRateRow.DescriptionKey, Is.Null);
        }

        internal sealed class FakeFormat : IVideoFormat
        {
            private readonly ObservableValue<VideoFormat> _chosen;

            public FakeFormat(VideoFormat started)
            {
                Started = started;
                _chosen = new ObservableValue<VideoFormat>(started);
            }

            public IReadOnlyObservable<VideoFormat> Chosen => _chosen;

            public VideoFormat Started { get; }

            public void Choose(VideoFormat format)
            {
                _chosen.Set(format);
            }
        }

        internal sealed class FakeQuality : IVideoQuality
        {
            private readonly ObservableValue<string> _chosen = new ObservableValue<string>(VideoQuality.Auto);

            public IReadOnlyObservable<string> Chosen => _chosen;

            public VideoQualityLevel Active => VideoQualityLevel.Light;

            public VideoQualityLevel Automatic => VideoQualityLevel.Light;

            public void Choose(string choice)
            {
                _chosen.Set(choice);
            }
        }
    }
}
