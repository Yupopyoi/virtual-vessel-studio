using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using VirtualVessel.Application.Build;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Logging;
using VirtualVessel.Application.Startup;
using VirtualVessel.Audio;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Diagnostics.Performance;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.UI;
using VirtualVessel.Video;

namespace VirtualVessel.Application.Tests
{
    /// <summary>
    /// Runs the real composition so that the logging hand-over is tested end to end.
    /// </summary>
    public sealed class ApplicationLoggingIntegrationTests
    {
        private string _tempDirectory;

        [SetUp]
        public void SetUp()
        {
            _tempDirectory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }

        [Test]
        public void Composition_StartsWithRequiredLogging()
        {
            var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor));

            Assert.That(descriptors[0].Name, Is.EqualTo(LoggingService.ServiceName));
            Assert.That(descriptors[0].Criticality, Is.EqualTo(ServiceCriticality.Required));
        }

        [Test]
        public void Composition_AddsOptionalPerformanceMetricsAfterLogging()
        {
            var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor));

            Assert.That(descriptors[1].Name, Is.EqualTo(PerformanceMetricsService.ServiceName));
            Assert.That(descriptors[1].Criticality, Is.EqualTo(ServiceCriticality.Optional));
            Assert.That(descriptors[1].DependsOn, Is.EqualTo(new[] { LoggingService.ServiceName }));
        }

        [Test]
        public void Composition_AddsOptionalUiLast_OnlyWithAUiRoot()
        {
            Assert.That(ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor)).Select(d => d.Name), Has.No.Member(UiApplicationService.ServiceName));

            var host = new UnityEngine.GameObject(nameof(Composition_AddsOptionalUiLast_OnlyWithAUiRoot));
            try
            {
                UiRoot root = host.AddComponent<UiRoot>();
                var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor, root));

                ApplicationServiceDescriptor ui = descriptors[descriptors.Count - 1];
                Assert.That(ui.Name, Is.EqualTo(UiApplicationService.ServiceName), "The UI is built after every other service.");
                Assert.That(ui.Criticality, Is.EqualTo(ServiceCriticality.Optional), "A broken UI does not stop the services.");
                Assert.That(ui.DependsOn, Is.EqualTo(new[] { LoggingService.ServiceName }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Composition_AddsOptionalCapture_OnlyWithAFrameLoop()
        {
            Assert.That(ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor)).Select(d => d.Name), Has.No.Member(CaptureService.ServiceName));

            var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor, frameLoop: new FrameLoop()));
            ApplicationServiceDescriptor capture = descriptors.Single(d => d.Name == CaptureService.ServiceName);

            Assert.That(capture.Criticality, Is.EqualTo(ServiceCriticality.Optional), "Missing capture hardware does not stop the application.");
            Assert.That(capture.DependsOn, Is.EqualTo(new[] { LoggingService.ServiceName }));
        }

        [Test]
        public void Composition_AddsOptionalVideo_OnlyWithAMainCamera()
        {
            Assert.That(ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor, frameLoop: new FrameLoop())).Select(d => d.Name), Has.No.Member(VideoService.ServiceName));

            var host = new UnityEngine.GameObject(nameof(Composition_AddsOptionalVideo_OnlyWithAMainCamera));
            try
            {
                UnityEngine.Camera camera = host.AddComponent<UnityEngine.Camera>();
                var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor, frameLoop: new FrameLoop(), mainCamera: camera));
                ApplicationServiceDescriptor video = descriptors.Single(d => d.Name == VideoService.ServiceName);

                Assert.That(video.Criticality, Is.EqualTo(ServiceCriticality.Optional), "Without a stream video everything else runs.");
                Assert.That(video.DependsOn, Is.EqualTo(new[] { LoggingService.ServiceName }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Composition_WithEverything_ListsEachServiceOnce_InStartOrder_WithItsDependencies()
        {
            var host = new UnityEngine.GameObject(nameof(Composition_WithEverything_ListsEachServiceOnce_InStartOrder_WithItsDependencies));
            try
            {
                UnityEngine.Camera camera = host.AddComponent<UnityEngine.Camera>();
                UiRoot ui = host.AddComponent<UiRoot>();
                var descriptors = ApplicationComposition.Create(CreateContext(RuntimeEnvironment.Editor, ui, new FrameLoop(), camera));
                string listed = string.Join("\n", descriptors.Select(d => $"{d.Name} {d.Criticality} [{string.Join(",", d.DependsOn)}]"));

                Assert.That(listed, Is.EqualTo(string.Join("\n",
                    "Logging Required []",
                    "PerformanceMetrics Optional [Logging]",
                    "Capture Optional [Logging]",
                    "Audio Optional [Logging]",
                    "BGM Optional [Logging,Audio]",
                    "SoundEffects Optional [Logging,Audio,BGM]",
                    "SoundCues Optional [Logging,Audio]",
                    "GlobalShortcuts Optional [Logging]",
                    "SoundEffectShortcuts Optional [Logging,SoundEffects,GlobalShortcuts]",
                    "BuiltInAudio Optional [Logging,BGM,SoundEffects]",
                    "Voice Optional [Logging,Audio]",
                    "Video Optional [Logging]",
                    "Recording Optional [Logging,Video]",
                    "Streaming Optional [Logging,Video,Recording]",
                    "Stage Optional [Logging,Capture,Video]",
                    "SceneShortcuts Optional [Logging,Stage,GlobalShortcuts]",
                    "Tracking Optional [Logging,Capture]",
                    "TrackingRecordings Optional [Logging,Tracking]",
                    "Avatar Optional [Logging,Video,Stage]",
                    "BuiltInMotions Optional [Logging,Avatar]",
                    "DesktopMascot Optional [Logging,Video,Stage,Avatar]",
                    "AppUpdates Optional [Logging]",
                    "UI Optional [Logging]")));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public async Task Runtime_WithAFrameLoop_StartsCapture_AndRemovesItsFrameWorkOnStop()
        {
            var frameLoop = new FrameLoop();
            var runtime = new ApplicationRuntime(
                new ApplicationStartupOptions(Path.Combine(_tempDirectory, "Data"), TimeSpan.FromSeconds(10)),
                new BuildInfo("0.0.0-test", UnityEngine.Application.unityVersion, null, "test"),
                RuntimeEnvironment.Editor,
                new DataRootResolver(Path.Combine(_tempDirectory, "LocalAppData")),
                new StopwatchMonotonicClock(),
                new UtcSystemClock(),
                new MainThreadDispatcher(),
                new BufferedApplicationLog(() => DateTimeOffset.UtcNow, null),
                ApplicationComposition.Create,
                frameLoop: frameLoop);

            await runtime.StartAsync();
            try
            {
                Assert.That(runtime.State, Is.EqualTo(ApplicationState.Running));
                // Audio follows its sources every frame too, where its plugin is built (not on CI's runners).
                bool audio = runtime.Host.Services.Any(status => status.Name == AudioService.ServiceName && status.State == ApplicationServiceState.Running);
                Assert.That(frameLoop.Count, Is.EqualTo(audio ? 3 : 2), "Capture updates its sources and Tracking its frame every frame.");

                // Every source starts stopped and tracking is off, so a frame opens no device.
                frameLoop.Tick(exception => Assert.Fail(exception.ToString()));
            }
            finally
            {
                await runtime.StopAsync();
            }

            Assert.That(frameLoop.Count, Is.EqualTo(0), "Stopping removes the per-frame work.");
        }

        [TestCase(RuntimeEnvironment.Editor, true)]
        [TestCase(RuntimeEnvironment.Player, false)]
        public void PerformanceSettings_DetailedDefaultsByEnvironment(RuntimeEnvironment environment, bool expected)
        {
            Assert.That(ApplicationComposition.CreatePerformanceSettings(environment).DetailedEnabled, Is.EqualTo(expected));
        }

        [TestCase(RuntimeEnvironment.Editor, "Editor")]
        [TestCase(RuntimeEnvironment.Player, "Application")]
        public void GetLogDirectory_SeparatesEditorAndPlayer(RuntimeEnvironment environment, string expectedFolder)
        {
            IDataRoot dataRoot = new DataRootResolver(Path.Combine(_tempDirectory, "LocalAppData")).Resolve(Path.Combine(_tempDirectory, "Data")).DataRoot;

            string directory = ApplicationComposition.GetLogDirectory(dataRoot, environment);

            Assert.That(Path.GetFileName(directory), Is.EqualTo(expectedFolder));
            Assert.That(Path.GetDirectoryName(directory), Is.EqualTo(dataRoot.GetDirectory(DataRootDirectory.Logs)));
        }

        [TestCase(RuntimeEnvironment.Editor, @"C:\repo\unity\VirtualVesselStudio\Assets", null)]
        [TestCase(RuntimeEnvironment.Player, @"C:\Apps\VirtualVesselStudio\VirtualVesselStudio_Data", @"C:\Apps\VirtualVesselStudio\.update")]
        public void OnlyABuild_ReplacesItself_InItsOwnFolder(RuntimeEnvironment environment, string dataPath, string expected)
        {
            Assert.That(ApplicationComposition.GetUpdateFolder(environment, dataPath)?.Path, Is.EqualTo(expected));
        }

        [TestCase(RuntimeEnvironment.Editor, @"C:\repo\unity\VirtualVesselStudio\Assets", @"C:\repo")]
        [TestCase(RuntimeEnvironment.Player, @"C:\Apps\VirtualVesselStudio\VirtualVesselStudio_Data", @"C:\Apps\VirtualVesselStudio")]
        public void GetCreditFolder_IsTheRepositoryInTheEditor_AndTheApplicationFolderInABuild(RuntimeEnvironment environment, string dataPath, string expected)
        {
            Assert.That(ApplicationComposition.GetCreditFolder(environment, dataPath), Is.EqualTo(expected));
        }

        // Where build-release.ps1 puts the sample (Samples/otoha-chan.vrm), and where the repository keeps it.
        [TestCase(RuntimeEnvironment.Editor, @"C:\repo\unity\VirtualVesselStudio\Assets", @"C:\repo\tests\samples\otoha-chan.vrm")]
        [TestCase(RuntimeEnvironment.Player, @"C:\Apps\VirtualVesselStudio\VirtualVesselStudio_Data", @"C:\Apps\VirtualVesselStudio\Samples\otoha-chan.vrm")]
        public void GetSampleAvatar_IsTheRepositorysCopyInTheEditor_AndTheShippedOneInABuild(RuntimeEnvironment environment, string dataPath, string expected)
        {
            Assert.That(ApplicationComposition.GetSampleAvatar(environment, dataPath), Is.EqualTo(expected));
        }

        [Test]
        public async Task Runtime_WithRealComposition_WritesFoundationLogsToFile()
        {
            var foundationLog = new BufferedApplicationLog(() => DateTimeOffset.UtcNow, null);
            var runtime = new ApplicationRuntime(
                new ApplicationStartupOptions(Path.Combine(_tempDirectory, "Data"), TimeSpan.FromSeconds(10)),
                new BuildInfo("0.0.0-test", UnityEngine.Application.unityVersion, null, "test"),
                RuntimeEnvironment.Editor,
                new DataRootResolver(Path.Combine(_tempDirectory, "LocalAppData")),
                new StopwatchMonotonicClock(),
                new UtcSystemClock(),
                new MainThreadDispatcher(),
                foundationLog,
                ApplicationComposition.Create);

            await runtime.StartAsync();
            Assert.That(runtime.State, Is.EqualTo(ApplicationState.Running));
            await runtime.StopAsync();

            string logDirectory = ApplicationComposition.GetLogDirectory(runtime.DataRoot, RuntimeEnvironment.Editor);
            string file = Directory.GetFiles(logDirectory, "*.jsonl").Single();
            string[] lines = File.ReadAllLines(file);

            Assert.That(lines[0], Does.Contain(runtime.Session.SessionId));
            Assert.That(lines.Any(l => l.Contains("\"mod\":\"Application\"") && l.Contains("Data Root:")), Is.True, "Entries from before logging started are replayed.");
            Assert.That(lines.Any(l => l.Contains("Application started in")), Is.True, "Entries after logging started are forwarded.");
            Assert.That(lines.Any(l => l.Contains("Performance metrics started.")), Is.True, "Metrics start after logging and log through it.");
            Assert.That(lines.Last(), Does.Contain("Logging stopped."));
        }

        private ApplicationCompositionContext CreateContext(RuntimeEnvironment environment, UiRoot uiRoot = null, IFrameLoop frameLoop = null, UnityEngine.Camera mainCamera = null)
        {
            IDataRoot dataRoot = new DataRootResolver(Path.Combine(_tempDirectory, "LocalAppData")).Resolve(Path.Combine(_tempDirectory, "Data")).DataRoot;
            return new ApplicationCompositionContext(
                dataRoot,
                new Session.SessionInfo(Session.SessionInfo.NewSessionId(), DateTimeOffset.UtcNow, null),
                new BuildInfo("0.0.0", "test", null, "test"),
                environment,
                new StopwatchMonotonicClock(),
                new UtcSystemClock(),
                new MainThreadDispatcher(),
                new BufferedApplicationLog(() => DateTimeOffset.UtcNow, null),
                Path.Combine(_tempDirectory, "LocalAppData", "Config"),
                uiRoot,
                frameLoop,
                mainCamera);
        }
    }
}
