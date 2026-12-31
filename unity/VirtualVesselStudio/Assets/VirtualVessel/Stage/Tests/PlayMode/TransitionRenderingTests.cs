using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Video;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Video;

namespace VirtualVessel.Stage.Tests
{
    /// <summary>The transitions between scenes on the stream video (Stage detailed design 7.8).</summary>
    public sealed class TransitionRenderingTests
    {
        private const int Width = 320;
        private const int Height = 180;

        private string _directory;
        private GameObject _cameraObject;
        private VideoService _video;
        private StageService _stage;
        private FrameLoop _loop;
        private FakeSounds _sounds;
        private string _second;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _cameraObject = new GameObject("TestMainCamera");
            _loop = new FrameLoop();
            _sounds = new FakeSounds();
            var time = new UtcSystemClock();
            var clock = new StopwatchMonotonicClock();
            _video = new VideoService(new VideoSettings { Width = Width, Height = Height, BackgroundColor = Color.black }, _cameraObject.AddComponent<Camera>(), _loop, clock, null, null);
            _video.InitializeAsync(CancellationToken.None).Wait();
            _stage = new StageService(new NoSources(), _video, _loop, StageService.CreateStore(Path.Combine(_directory, "Project"), time), clock, null, transitions: new StageTransitionInputs(time, Path.Combine(_directory, "Transitions"), _sounds));
            _stage.InitializeAsync(CancellationToken.None).Wait();

            // Two scenes with backdrops that cannot be taken for each other.
            _stage.Backdrop.UseSample(BackdropKind.ImageSample, "night");
            _second = _stage.Scenes.Add("B").Value.Id;
            _stage.Backdrop.UseSample(BackdropKind.ImageSample, "pastel");
        }

        [TearDown]
        public void TearDown()
        {
            Task closing = _stage.ShutdownAsync(CancellationToken.None);
            _stage.Dispose();
            closing.Wait();
            _video.Dispose();
            UnityEngine.Object.DestroyImmediate(_cameraObject);
            for (int attempt = 0; attempt < 20 && Directory.Exists(_directory); attempt++)
            {
                try
                {
                    Directory.Delete(_directory, recursive: true);
                }
                catch (IOException)
                {
                    // Windows lets go of a video's file a little after its player is gone.
                    Thread.Sleep(100);
                }
            }
        }

        [UnityTest]
        public IEnumerator TheFade_LeavesTheSceneBeforeLookingTheSame_ThenGivesWay()
        {
            yield return Frames(5);
            Color32[] before = Read();
            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(SceneRules.FirstId), "Behind it at once.");
            yield return Frames(1);
            Assert.That(Difference(Read(), before), Is.LessThan(4f), "It starts from how the stream looked, colors and all.");
            yield return Wait((float)TransitionRules.FadeSeconds + 0.3f);
            Color32[] after = Read();
            Assert.That(Difference(after, before), Is.GreaterThan(20f));
            yield return Frames(5);
            Assert.That(Difference(Read(), after), Is.LessThan(1f), "It is over.");
        }

        [UnityTest]
        public IEnumerator Switching_LeavesTheActiveRenderTexture_AsItWas()
        {
            yield return Frames(5);
            RenderTexture.active = null;
            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That(RenderTexture.active == null, Is.True, "The app's window is drawn into it next: it was black for a frame.");
        }

        [UnityTest]
        public IEnumerator AVideoBackdropOfAnotherScene_WaitsReady_AndShowsAtOnce()
        {
            Task<CrudResult> adding = _stage.Backdrop.AddFileAsync(BackdropKind.Video, Media("half-clear-vp8.webm"));
            yield return Until(() => adding.IsCompleted);
            Assert.That(adding.Result.Ok, Is.True, adding.Result.Detail);
            yield return Until(() => ShowsVideo());

            _stage.Scenes.Use(SceneRules.FirstId);
            yield return Frames(3);
            Assert.That(ShowsVideo(), Is.False);
            VideoPlayer player = _stage.BackdropObject.GetComponent<VideoPlayer>();
            Assert.That((player.isPrepared, player.isPlaying), Is.EqualTo((true, false)), "It waits without decoding.");

            _stage.Scenes.Use(_second);
            Assert.That(ShowsVideo(), Is.True, "In the same frame.");
            yield return Until(() => player.isPlaying);
        }

        [UnityTest]
        public IEnumerator APicture_CoversTheStream_WhileTheScenesChange()
        {
            string id = null;
            yield return Register(Picture(Color.green), item => id = item.Item.Id);
            Assert.That(_stage.Scenes.SetTransition(SceneRules.FirstId, id).Ok, Is.True);
            yield return Frames(20);

            _stage.Scenes.Use(SceneRules.FirstId);
            Assert.That((_stage.Scenes.Current.Value, _stage.Scenes.Target.Value), Is.EqualTo((_second, SceneRules.FirstId)), "Not before it covers.");
            yield return Wait(0.75f);
            Assert.That(Read().All(IsGreen), Is.True);
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(SceneRules.FirstId));
            yield return Wait(1.2f);
            Assert.That(Read().Any(IsGreen), Is.False);
        }

        [UnityTest]
        public IEnumerator AVideo_IsClearWhereItIsClear_AndSoundsOnce()
        {
            TransitionRegistration registered = default;
            yield return Register(Media("half-clear-vp8.webm"), item => registered = item);
            Assert.That((registered.Problem, registered.SoundLost, registered.Item.HasSound), Is.EqualTo((TransitionProblem.None, false, true)));
            Assert.That(registered.Item.Seconds, Is.EqualTo(1.0).Within(0.1));
            Assert.That(registered.Item.Name, Is.EqualTo("half-clear-vp8"));
            AssertSound(Path.Combine(_directory, "Transitions", registered.Item.Id, TransitionSound.FileName));

            Assert.That(_stage.Scenes.SetTransitionOfAll(registered.Item.Id).Ok, Is.True);
            yield return Wait(1f);
            Assert.That(_sounds.Loaded.Count, Is.EqualTo(1));
            Color32[] before = Read();
            _stage.Scenes.Use(SceneRules.FirstId);
            yield return Wait(0.3f);
            Color32[] during = Read();
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(_second), "The scenes change in its middle.");
            Color32 left = during[(Height / 2 * Width) + (Width / 4)];
            Assert.That((left.r > 180, left.g < 70), Is.EqualTo((true, true)), left.ToString());
            int right = (Height / 2 * Width) + (Width * 3 / 4);
            Assert.That(Math.Abs(during[right].r - before[right].r) + Math.Abs(during[right].g - before[right].g), Is.LessThan(8), "Clear.");
            yield return Wait(1.2f);
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(SceneRules.FirstId));
            Assert.That(Read()[(Height / 2 * Width) + (Width / 4)].r, Is.LessThan(180), "It is gone.");
            Assert.That(_sounds.Played.Count, Is.EqualTo(1));

            // Ready again, and deleted with its files.
            _stage.Scenes.Use(_second);
            yield return Frames(3);
            Task<CrudResult> deleting = _stage.Transitions.DeleteAsync(registered.Item.Id);
            while (!deleting.IsCompleted)
            {
                yield return Frames(1);
            }

            Assert.That(deleting.Result.Ok, Is.True, deleting.Result.Detail);
            Assert.That(_sounds.Played.Count, Is.EqualTo(2));
            Assert.That(_sounds.Loaded, Is.Empty);
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(_second), "Its scene came all the same.");
            Assert.That(Directory.Exists(Path.Combine(_directory, "Transitions", registered.Item.Id)), Is.False);
        }

        [UnityTest]
        public IEnumerator AVideoThatCannotBePlayed_IsRefused_AndLeavesNothing()
        {
            LogAssert.ignoreFailingMessages = true;
            TransitionRegistration registered = default;
            yield return Register(Media("vp9.webm"), item => registered = item);
            Assert.That(registered.Problem, Is.EqualTo(TransitionProblem.Unreadable));
            Assert.That(_stage.Transitions.Items.Value, Is.Empty);
            Assert.That(Directory.EnumerateFileSystemEntries(Path.Combine(_directory, "Transitions")), Is.Empty);
        }

        [UnityTest]
        public IEnumerator Trying_PlaysOneNotInUse_WithoutChangingTheScene()
        {
            string id = null;
            yield return Register(Picture(Color.green), item => id = item.Item.Id);
            Assert.That(_stage.Transitions.Try(id).Ok, Is.True);
            yield return Wait(0.8f);
            Assert.That(Read().All(IsGreen), Is.True);
            Assert.That(_stage.Scenes.Current.Value, Is.EqualTo(_second));
            yield return Wait(1.2f);
            Assert.That(Read().Any(IsGreen), Is.False);
        }

        private static bool IsGreen(Color32 color)
        {
            return color.g > 250 && color.r < 5 && color.b < 5;
        }

        // Quiet at both ends and not in the middle.
        private static void AssertSound(string path)
        {
            byte[] wave = File.ReadAllBytes(path);
            int frames = (wave.Length - 44) / 4;
            Assert.That(frames, Is.EqualTo(48000).Within(5000));
            int Loudest(int from, int count) => Enumerable.Range(from, count).Max(frame => Math.Abs((int)BitConverter.ToInt16(wave, 44 + (frame * 4))));
            int middle = Loudest(frames / 2, 1000);
            Assert.That(middle, Is.GreaterThan(1000));
            Assert.That(Loudest(0, 1000), Is.LessThan(middle / 4));
            Assert.That(Loudest(frames - 1000, 1000), Is.LessThan(middle / 4));
        }

        // The files are kept as .bytes, or Unity would import them; a user's are played as they are.
        private bool ShowsVideo()
        {
            return _stage.BackdropMaterial.mainTexture.name == "StageBackdropVideo";
        }

        private static IEnumerator Until(Func<bool> done)
        {
            float until = Time.realtimeSinceStartup + 15f;
            while (!done() && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(done(), Is.True);
        }

        private string Media(string name, [CallerFilePath] string file = null)
        {
            string copy = Path.Combine(_directory, name);
            File.Copy(Path.Combine(Path.GetDirectoryName(file), "Media", name + ".bytes"), copy);
            return copy;
        }

        private string Picture(Color color)
        {
            var picture = new Texture2D(8, 8);
            picture.SetPixels(Enumerable.Repeat(color, 64).ToArray());
            string path = Path.Combine(_directory, "picture.png");
            File.WriteAllBytes(path, picture.EncodeToPNG());
            UnityEngine.Object.Destroy(picture);
            return path;
        }

        private IEnumerator Register(string path, Action<TransitionRegistration> done)
        {
            Task<TransitionRegistration> registering = _stage.Transitions.RegisterAsync(path);
            float until = Time.realtimeSinceStartup + 15f;
            while (!registering.IsCompleted && Time.realtimeSinceStartup < until)
            {
                yield return Frames(1);
            }

            Assert.That(registering.IsCompleted, Is.True);
            done(registering.Result);
        }

        private IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return Frames(1);
            }
        }

        private IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _loop.Tick(null);
                yield return null;
            }
        }

        private static float Difference(Color32[] a, Color32[] b)
        {
            return (float)a.Select((color, i) => (Math.Abs(color.r - b[i].r) + Math.Abs(color.g - b[i].g) + Math.Abs(color.b - b[i].b)) / 3.0).Average();
        }

        private Color32[] Read()
        {
            return StageRenderingTests.ReadBack((RenderTexture)_video.Video.Value);
        }

        private sealed class NoSources : ICaptureSources
        {
            public IReadOnlyList<IVideoCaptureSource> Sources { get; } = Array.Empty<IVideoCaptureSource>();

            public IVideoCaptureSource Find(string id) => null;
        }

        private sealed class FakeSounds : ITransitionSounds
        {
            public HashSet<string> Loaded { get; } = new HashSet<string>();

            public List<string> Played { get; } = new List<string>();

            public void Load(string path) => Loaded.Add(path);

            public void Unload(string path) => Loaded.Remove(path);

            public void Play(string path, float gainDb) => Played.Add(path);
        }
    }
}
