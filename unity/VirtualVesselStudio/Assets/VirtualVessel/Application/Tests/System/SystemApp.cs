using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Application.Startup;
using VirtualVessel.Audio;
using VirtualVessel.Capture;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.ProjectData.Credentials;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.Tracking;
using VirtualVessel.UI;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>
    /// The whole application, started from its scene on a copy of <c>tests/system/seed</c>: the user's data, stream
    /// keys, camera, microphone, and speakers are not used.
    /// </summary>
    internal sealed class SystemApp
    {
        private const string SceneName = "Persistent";
        private const float StartSeconds = 60f;
        private const int PictureWidth = 320;
        private const int PictureHeight = 180;

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "VirtualVesselSystemTests", Guid.NewGuid().ToString("N"));
        private string _previousAppData;
        private ApplicationBootstrap _bootstrap;

        public SystemApp()
        {
            AppData = Path.Combine(_folder, "AppData");
            Files = Path.Combine(_folder, "Files");
            Directory.CreateDirectory(Files);
            CopyFolder(Path.Combine(Repository, "tests", "system", "seed"), AppData);
        }

        public static string Repository => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", ".."));

        /// <summary>What stands in for %LOCALAPPDATA%.</summary>
        public string AppData { get; }

        /// <summary>For the files a test makes, apart from the application's data.</summary>
        public string Files { get; }

        /// <summary>The stream keys of these tests, apart from the user's.</summary>
        public WindowsCredentialStore Credentials => new WindowsCredentialStore(WindowsCredentialStore.PrefixFor(AppData));

        public UiRoot Ui { get; private set; }

        public ScreenServices Services => Ui.Screens;

        public IDataRoot DataRoot => _bootstrap.Runtime.DataRoot;

        /// <summary>Whether the application asked to end; the test run itself goes on.</summary>
        public bool QuitAsked { get; private set; }

        public LiveScreen Live => Open<LiveScreen>("live");

        public SetupScreen Setup => Open<SetupScreen>("setup");

        public IEnumerator Start()
        {
            _previousAppData = Environment.GetEnvironmentVariable(ApplicationStartupOptions.AppDataEnvironmentVariable);
            Environment.SetEnvironmentVariable(ApplicationStartupOptions.AppDataEnvironmentVariable, AppData);
            QuitAsked = false;
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            _bootstrap = Object.FindAnyObjectByType<ApplicationBootstrap>();
            _bootstrap.QuitApplication = () => QuitAsked = true;
            Ui = Object.FindAnyObjectByType<UiRoot>();
            yield return Until(() => _bootstrap.State != ApplicationState.NotStarted && _bootstrap.State != ApplicationState.Starting, StartSeconds, "the application starts");
            Assert.That(_bootstrap.State, Is.EqualTo(ApplicationState.Running));
            Assert.That(DataRoot.RootPath, Does.StartWith(_folder), "The test must not run on the user's data.");
            RequireNoDevices();
        }

        public IEnumerator Stop()
        {
            if (_bootstrap == null)
            {
                yield break;
            }

            Task stop = _bootstrap.ShutdownAsync();
            while (!stop.IsCompleted)
            {
                yield return null;
            }

            Scene application = SceneManager.GetSceneByName(SceneName);
            SceneManager.CreateScene("AfterSystemTest" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.UnloadSceneAsync(application);
            _bootstrap = null;
            Environment.SetEnvironmentVariable(ApplicationStartupOptions.AppDataEnvironmentVariable, _previousAppData);
        }

        public IEnumerator Restart()
        {
            yield return Stop();
            yield return Start();
        }

        public void Delete()
        {
            Credentials.RemoveAll();
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        /// <summary>The settings page <paramref name="page"/>, such as <see cref="SetupScreen.AudioPage"/>.</summary>
        public SetupScreen OpenSetup(int page)
        {
            SetupScreen setup = Setup;
            setup.Tabs.value = page;
            return setup;
        }

        /// <summary>Presses a button as Enter on it does; it must be one the user could press.</summary>
        public static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            Assert.That(button.panel, Is.Not.Null, "The button is not on screen.");
            Assert.That(button.enabledInHierarchy, Is.True, "The button cannot be pressed.");
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        /// <summary>Waits for a question and answers it with its confirm button.</summary>
        public IEnumerator Confirm()
        {
            yield return Until(() => Ui.Dialogs.IsOpen, 20, "the application asks");
            ConfirmDialog dialog = Ui.Dialogs.Current;
            yield return null;
            Press(dialog.Confirm);
            yield return Until(() => Ui.Dialogs.Current != dialog, 10, "the question closes");
        }

        /// <summary>Waits for <paramref name="condition"/>, and fails after <paramref name="seconds"/>.</summary>
        public static IEnumerator Until(Func<bool> condition, double seconds, string what)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), $"Waited {seconds} s until {what}.");
                yield return null;
            }
        }

        public static IEnumerator Finish(Task task, double seconds, string what)
        {
            yield return Until(() => task.IsCompleted, seconds, what);
            task.GetAwaiter().GetResult();
        }

        public static IEnumerator Seconds(double seconds)
        {
            double end = Time.realtimeSinceStartupAsDouble + seconds;
            while (Time.realtimeSinceStartupAsDouble < end)
            {
                yield return null;
            }
        }

        /// <summary>The stream video as it is now, made small.</summary>
        public Color32[] Picture()
        {
            Texture video = Services.StreamPreview.Video.Value;
            Assert.That(video, Is.Not.Null, "There is no stream video.");
            RenderTexture small = RenderTexture.GetTemporary(PictureWidth, PictureHeight, 0, RenderTextureFormat.ARGB32);
            RenderTexture before = RenderTexture.active;
            var copy = new Texture2D(PictureWidth, PictureHeight, TextureFormat.RGBA32, mipChain: false);
            try
            {
                Graphics.Blit(video, small);
                RenderTexture.active = small;
                copy.ReadPixels(new Rect(0, 0, PictureWidth, PictureHeight), 0, 0);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(small);
                Object.Destroy(copy);
            }
        }

        /// <summary>How much of two pictures differs clearly, from 0 to 1. Pure.</summary>
        public static double Difference(Color32[] a, Color32[] b)
        {
            const int Clear = 16;
            int different = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i].r - b[i].r) > Clear || Math.Abs(a[i].g - b[i].g) > Clear || Math.Abs(a[i].b - b[i].b) > Clear)
                {
                    different++;
                }
            }

            return different / (double)a.Length;
        }

        /// <summary>Every text the UI holds now, hidden pages included.</summary>
        public IReadOnlyList<string> Texts()
        {
            return Ui.GetComponent<UIDocument>().rootVisualElement.Query<TextElement>().ToList().Select(element => element.text ?? string.Empty).ToList();
        }

        private T Open<T>(string id)
            where T : VisualElement
        {
            Ui.Shell.Open(id);
            var screen = Ui.Shell.Host.GetScreen(id) as T;
            Assert.That(screen, Is.Not.Null, $"The screen '{id}' did not open.");
            return screen;
        }

        // The seed chooses no device. If that ever fails, no test may go on with the user's camera or microphone.
        private void RequireNoDevices()
        {
            foreach (IAudioSource source in Services.Audio?.Sources ?? Array.Empty<IAudioSource>())
            {
                Assert.That(source.Options.Value.DeviceId, Is.Null.Or.Empty, $"The {source.Role} source has a device.");
            }

            Assert.That(Services.Audio?.Monitor?.Options.Value.DeviceId, Is.Null.Or.Empty, "The monitor has a device.");
            Assert.That(Services.Tracking?.State.Value, Is.Not.EqualTo(TrackingState.Running), "Tracking runs.");
            foreach (ICaptureDeviceSource source in (Services.Captures?.Sources ?? Array.Empty<IVideoCaptureSource>()).OfType<ICaptureDeviceSource>())
            {
                Assert.That(source.SelectedDeviceId, Is.Null.Or.Empty, $"{source.Id} has a device.");
            }
        }

        private static void CopyFolder(string from, string to)
        {
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
            }
        }
    }
}
