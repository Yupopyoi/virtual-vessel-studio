using System;
using System.IO;
using NUnit.Framework;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Video.Tests
{
    public sealed class VideoQualityTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "vv-video-quality-tests-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [TestCase("Intel(R) UHD Graphics")]
        [TestCase("Intel(R) UHD Graphics 620")]
        [TestCase("Intel(R) HD Graphics 520")]
        [TestCase("Intel(R) Iris(R) Xe Graphics")]
        [TestCase("Intel(R) Arc(TM) Graphics")]
        [TestCase("Intel(R) Arc(TM) 140V GPU (16GB)")]
        [TestCase("AMD Radeon(TM) Graphics")]
        [TestCase("AMD Radeon(TM) 780M Graphics")]
        [TestCase("AMD Radeon(TM) Vega 8 Graphics")]
        [TestCase("Microsoft Basic Render Driver")]
        public void IntegratedGpus_AreRecognized(string name)
        {
            Assert.That(VideoQuality.IsIntegratedGpu(name), Is.True);
            Assert.That(VideoQuality.Automatic(name), Is.EqualTo(VideoQualityLevel.Light));
        }

        [TestCase("NVIDIA GeForce RTX 4070")]
        [TestCase("NVIDIA GeForce GTX 1650")]
        [TestCase("Intel(R) Arc(TM) A770 Graphics")]
        [TestCase("Intel(R) Arc(TM) B580 Graphics")]
        [TestCase("AMD Radeon RX 7800 XT")]
        [TestCase("AMD Radeon(TM) RX 6600")]
        [TestCase("AMD Radeon Pro W6800")]
        [TestCase("AMD Radeon R9 200 Series")]
        [TestCase("AMD Radeon HD 7900 Series")]
        [TestCase("Some Future GPU")]
        [TestCase("")]
        [TestCase(null)]
        public void DiscreteAndUnknownGpus_KeepTheStandardQuality(string name)
        {
            Assert.That(VideoQuality.IsIntegratedGpu(name), Is.False);
            Assert.That(VideoQuality.Automatic(name), Is.EqualTo(VideoQualityLevel.Standard));
        }

        [Test]
        public void AChoice_WinsOverTheGpu()
        {
            Assert.That(VideoQuality.Resolve(VideoQuality.Standard, "Intel(R) UHD Graphics"), Is.EqualTo(VideoQualityLevel.Standard));
            Assert.That(VideoQuality.Resolve(VideoQuality.Light, "NVIDIA GeForce RTX 4070"), Is.EqualTo(VideoQualityLevel.Light));
            Assert.That(VideoQuality.Resolve(null, "Intel(R) UHD Graphics"), Is.EqualTo(VideoQualityLevel.Light));
            Assert.That(VideoQuality.Resolve("ultra", "NVIDIA GeForce RTX 4070"), Is.EqualTo(VideoQualityLevel.Standard), "Unknown reads as automatic.");
            Assert.That(VideoQuality.ChoiceOf("ultra"), Is.EqualTo(VideoQuality.Auto));
        }

        [Test]
        public void TheLightSize_Has720LinesInTheSameShape()
        {
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Light, 1920, 1080), Is.EqualTo((1280, 720)));
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Light, 2560, 1440), Is.EqualTo((1280, 720)));
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Light, 1080, 1920), Is.EqualTo((406, 720)), "Upright, with an even width.");
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Light, 1280, 720), Is.EqualTo((1280, 720)));
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Light, 640, 360), Is.EqualTo((640, 360)), "Never made larger.");
            Assert.That(VideoQuality.SizeFor(VideoQualityLevel.Standard, 1920, 1080), Is.EqualTo((1920, 1080)));
        }

        [Test]
        public void EachLevel_HasItsUnityQualityLevel()
        {
            Assert.That(VideoQuality.LevelNameOf(VideoQualityLevel.Standard), Is.EqualTo("PC"));
            Assert.That(VideoQuality.LevelNameOf(VideoQualityLevel.Light), Is.EqualTo("Light"));
            Assert.That(UnityEngine.QualitySettings.names, Does.Contain(VideoQuality.StandardLevelName).And.Contain(VideoQuality.LightLevelName), "Both are in ProjectSettings/QualitySettings.asset.");
        }

        [Test]
        public void AChoice_IsSavedForTheNextStart_AndThisRunKeepsItsLevel()
        {
            ConfigFileStore<VideoQualitySettings> store = VideoQualityChoice.CreateStore(_folder, new FixedClock());
            var choice = new VideoQualityChoice(store.Load().Value, store, "Intel(R) UHD Graphics", null);
            Assert.That(choice.Chosen.Value, Is.EqualTo(VideoQuality.Auto));
            Assert.That(choice.Active, Is.EqualTo(VideoQualityLevel.Light));

            choice.Choose(VideoQuality.Standard);

            Assert.That(choice.Chosen.Value, Is.EqualTo(VideoQuality.Standard));
            Assert.That(choice.Active, Is.EqualTo(VideoQualityLevel.Light), "Fixed at startup.");
            var next = new VideoQualityChoice(store.Load().Value, store, "Intel(R) UHD Graphics", null);
            Assert.That(next.Active, Is.EqualTo(VideoQualityLevel.Standard));

            next.Choose(VideoQuality.Auto);
            Assert.That(store.Load().Value.Quality, Is.Null, "Automatic is saved as no choice.");
        }

        [Test]
        public void WithoutAStore_AChoiceStaysForThisRun()
        {
            var choice = new VideoQualityChoice(null, null, "NVIDIA GeForce RTX 4070", null);
            choice.Choose(VideoQuality.Light);
            Assert.That(choice.Chosen.Value, Is.EqualTo(VideoQuality.Light));
            Assert.That(choice.Active, Is.EqualTo(VideoQualityLevel.Standard));
        }

        private sealed class FixedClock : ISystemClock
        {
            public DateTimeOffset UtcNow => new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
