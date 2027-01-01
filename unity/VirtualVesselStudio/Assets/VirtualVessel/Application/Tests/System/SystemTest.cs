using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>
    /// What the system tests share. Each starts the application anew. They are explicit, as each takes long and needs
    /// ffmpeg; <c>tools/system-test/run-system-tests.ps1</c> runs them.
    /// </summary>
    public abstract class SystemTest
    {
        protected const string WhyExplicit = "Runs the whole application; use tools/system-test/run-system-tests.ps1.";

        internal SystemApp App { get; private set; }

        [UnitySetUp]
        public IEnumerator StartApplication()
        {
            Media.RequireTools();
            App = new SystemApp();
            yield return App.Start();
        }

        [UnityTearDown]
        public IEnumerator StopApplication()
        {
            LocalServer.StopAll();
            if (App != null)
            {
                yield return App.Stop();
                App.Delete();
            }
        }

        /// <summary>Starts a recording from the live screen into <paramref name="folder"/>.</summary>
        internal IEnumerator StartRecording(string folder = null)
        {
            IRecordingService recording = App.Services.Recording;
            recording.SetOptions(recording.Options.Value.WithFolder(folder ?? App.Files));
            SystemApp.Press(App.Live.Record.StartButton);
            yield return SystemApp.Until(() => recording.State.Value == RecordingState.Recording || recording.State.Value == RecordingState.Failed, 20, "the recording starts");
            Assert.That(recording.State.Value, Is.EqualTo(RecordingState.Recording), recording.Problem.Value.ToString());
        }

        /// <summary>Ends the recording from the live screen; <see cref="IRecordingService.LastFile"/> is then the file.</summary>
        internal IEnumerator StopRecording()
        {
            IRecordingService recording = App.Services.Recording;
            RecordControl control = App.Live.Record;
            SystemApp.Press(control.StopButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => recording.State.Value == RecordingState.Idle, 30, "the recording is finished");
        }

        internal IEnumerator Record(double seconds, string folder = null)
        {
            yield return StartRecording(folder);
            yield return SystemApp.Seconds(seconds);
            yield return StopRecording();
        }
    }
}
