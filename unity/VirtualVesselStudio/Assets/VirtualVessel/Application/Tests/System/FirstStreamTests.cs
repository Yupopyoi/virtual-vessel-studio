using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Avatar;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>From an empty application to a stream: chapters IN and QS, and streaming in RS and ER.</summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class FirstStreamTests : SystemTest
    {
        [UnityTest]
        [Covers("IN-03")]
        [Covers("IN-05")]
        public IEnumerator TheFirstStart_ShowsTheStepsAndNothingUnasked()
        {
            SetupScreen setup = App.OpenSetup(SetupScreen.QuickPage);
            yield return null;
            QuickReadyCard ready = setup.Q<QuickReadyCard>();
            Assert.That(ready.Steps.Select(step => step.Index), Is.EqualTo(Enumerable.Range(0, ready.Steps.Count)));
            Assert.That(ready.Steps.Count, Is.EqualTo(7));
            Assert.That(ready.Status.Status, Is.EqualTo(StatusKind.Warning));
            foreach (QuickStep step in ready.Steps.Where(step => step.Need == QuickStepNeed.Required))
            {
                Assert.That(ready.Message.text, Does.Contain(App.Ui.Localizer.Get(step.Card.TitleKey)));
            }

            Assert.That(App.Services.AudioClips.List(AudioClipKind.Bgm).Value, Is.Empty);
            Assert.That(App.Services.AudioClips.List(AudioClipKind.SoundEffect).Value, Is.Empty);
            Assert.That(App.Ui.Shell.IsOn(VoiceLabScreen.Id), Is.False);
            Assert.That(App.Ui.Shell.DeveloperMode, Is.False);
            App.OpenSetup(SetupScreen.AudioPage);
            yield return null;
            Assert.That(setup.Q<VoiceCard>()?.resolvedStyle.display ?? DisplayStyle.None, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("QS-01")]
        [Covers("QS-05")]
        [Covers("QS-06")]
        [Covers("QS-07")]
        [Covers("QS-08")]
        [Covers("AP-08")]
        public IEnumerator FromTheQuickSettings_ToAStream()
        {
            SetupScreen setup = App.OpenSetup(SetupScreen.QuickPage);
            yield return SystemApp.Seconds(1);
            Color32[] empty = App.Picture();

            SystemApp.Press(setup.Q<QuickAvatarCard>().SampleButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => App.Services.Avatars.State.Value == AvatarState.Ready, 60, "the avatar is ready");
            yield return SystemApp.Seconds(1);
            Assert.That(SystemApp.Difference(empty, App.Picture()), Is.GreaterThan(0.02), "The avatar is not on the stream.");

            IStreamingService streaming = App.Services.Streaming;
            QuickStreamingCard card = setup.Q<QuickStreamingCard>();
            card.Destination.value = StreamingCard.DestinationIndex(StreamDestinationKind.CustomRtmp);
            streaming.SetOptions(streaming.Options.Value.WithServerUrl(LocalServer.Url));
            SystemApp.Press(card.RegisterButton);
            yield return SystemApp.Until(() => App.Ui.Dialogs.IsOpen, 10, "the key is asked for");
            TextInput field = App.Ui.Dialogs.Current.Q<TextInput>();
            Assert.That(field.Masked, Is.True);
            field.value = LocalServer.Key;
            yield return App.Confirm();
            yield return SystemApp.Until(() => streaming.Options.Value.KeyRegistered, 10, "the key is registered");
            Assert.That(App.Texts(), Has.None.Contains(LocalServer.Key));

            LocalServer tested = LocalServer.Start(Path.Combine(App.Files, "test.flv"));
            yield return SystemApp.Until(() => LocalServer.Listening, 15, "the server listens");
            SystemApp.Press(card.TestButton);
            string worked = App.Ui.Localizer.Get(StreamingCardStrings.TestOk);
            yield return SystemApp.Until(() => card.TestResult.text == worked, 20, "the connection test succeeds");
            tested.Stop();

            QuickReadyCard ready = setup.Q<QuickReadyCard>();
            Assert.That(ready.Status.Status, Is.EqualTo(StatusKind.Warning), "Without a camera the avatar has nothing to move by.");
            App.Services.Avatars.SetMotion(AvatarMotion.Auto);
            yield return SystemApp.Until(() => ready.Status.Status == StatusKind.Success, 10, "all steps are ready");
            SystemApp.Press(ready.GoEditor);
            Assert.That(App.Ui.Shell.Host.Current, Is.EqualTo("stream-screen"));

            string file = Path.Combine(App.Files, "stream.flv");
            yield return GoLive(file);
            StreamControl control = App.Live.Stream;
            yield return SystemApp.Seconds(5);
            Assert.That(control.Chip.Status, Is.EqualTo(StatusKind.Live));
            Assert.That(control.Chip.Number, Is.Not.Null.And.Not.EqualTo("00:00"));
            yield return EndStream();
            yield return SystemApp.Seconds(1);
            Assert.That(Media.StreamValue(file, "v", "codec_name"), Is.Not.Null);
            Assert.That(Media.StreamValue(file, "a", "codec_name"), Is.EqualTo("aac"));
            Assert.That(Media.Faults(file), Is.Empty);

            yield return App.Stop();
            AssertKeyIsNowhere();
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("RS-07")]
        [Covers("RS-08")]
        public IEnumerator WithARecording_TheStreamEndsFirst()
        {
            yield return RegisterServer();
            yield return StartRecording();
            double began = Time.realtimeSinceStartupAsDouble;
            yield return GoLive(Path.Combine(App.Files, "stream.flv"));

            DangerZoneCard danger = App.OpenSetup(SetupScreen.AppPage).Q<DangerZoneCard>();
            yield return null;
            Assert.That(danger.IsLive, Is.True);
            Assert.That(danger.LiveChip.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(danger.SelectAllButton.enabledInHierarchy, Is.False);
            Assert.That(danger.ResetButton.enabledInHierarchy, Is.False);
            Assert.That(danger.LogButton.enabledInHierarchy, Is.False);

            yield return EndStream();
            Assert.That(App.Services.Recording.State.Value, Is.EqualTo(RecordingState.Recording));
            yield return SystemApp.Seconds(2);
            double length = Time.realtimeSinceStartupAsDouble - began;
            yield return StopRecording();
            Media.AssertPlays(App.Services.Recording.LastFile, length);
            Assert.That(danger.IsLive, Is.False);
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("ER-06")]
        public IEnumerator WhenTheServerGoesAway_TheStreamComesBackAndTheRecordingGoesOn()
        {
            yield return RegisterServer();
            yield return StartRecording();
            LocalServer server = null;
            yield return GoLive(Path.Combine(App.Files, "before.flv"), started => server = started);
            yield return SystemApp.Seconds(3);
            server.Stop();
            IStreamingService streaming = App.Services.Streaming;
            yield return SystemApp.Until(() => streaming.State.Value == StreamingState.Reconnecting, 30, "the lost connection is noticed");
            Assert.That(App.Live.Stream.Chip.TextKey, Is.EqualTo(StreamStrings.Reconnecting));
            Assert.That(App.Services.Recording.State.Value, Is.EqualTo(RecordingState.Recording));

            string after = Path.Combine(App.Files, "after.flv");
            LocalServer.Start(after);
            yield return SystemApp.Until(() => streaming.State.Value == StreamingState.Live, 60, "the stream is back");
            yield return SystemApp.Seconds(3);
            yield return EndStream();
            yield return StopRecording();
            yield return SystemApp.Seconds(1);
            Assert.That(Media.StreamValue(after, "v", "codec_name"), Is.Not.Null);
            Assert.That(Media.Faults(App.Services.Recording.LastFile), Is.Empty);
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("RS-09")]
        public IEnumerator QuittingWhileStreamingAndRecording_AsksAndKeepsTheRecording()
        {
            yield return RegisterServer();
            yield return StartRecording();
            double began = Time.realtimeSinceStartupAsDouble;
            yield return GoLive(Path.Combine(App.Files, "stream.flv"));
            yield return SystemApp.Seconds(2);
            SystemApp.Press(App.Ui.Shell.QuitItem);
            yield return SystemApp.Until(() => App.Ui.Dialogs.IsOpen, 10, "the application asks");
            Assert.That(App.Texts(), Has.Some.EqualTo(App.Ui.Localizer.Get(QuitConfirmation.Request(streaming: true, recording: true).BodyKey)));
            yield return App.Confirm();
            Assert.That(App.QuitAsked, Is.True);
            double length = Time.realtimeSinceStartupAsDouble - began;
            yield return App.Stop();
            string file = Directory.GetFiles(App.Files).Single(path => Path.GetFileName(path) != "stream.flv");
            Media.AssertPlays(file, length, tolerance: 2);
        }

        private IEnumerator RegisterServer()
        {
            IStreamingService streaming = App.Services.Streaming;
            streaming.SetOptions(streaming.Options.Value.WithDestination(StreamDestinationKind.CustomRtmp));
            streaming.SetOptions(streaming.Options.Value.WithServerUrl(LocalServer.Url));
            Assert.That(streaming.SetStreamKey(LocalServer.Key), Is.True);
            yield return null;
        }

        private IEnumerator GoLive(string file, System.Action<LocalServer> started = null)
        {
            LocalServer server = LocalServer.Start(file);
            started?.Invoke(server);
            yield return SystemApp.Until(() => LocalServer.Listening, 15, "the server listens");
            SystemApp.Press(App.Live.Stream.StartButton);
            yield return App.Confirm();
            IStreamingService streaming = App.Services.Streaming;
            yield return SystemApp.Until(() => streaming.State.Value == StreamingState.Live || streaming.State.Value == StreamingState.Failed, 30, "the stream is live");
            Assert.That(streaming.State.Value, Is.EqualTo(StreamingState.Live), streaming.Problem.Value.ToString());
        }

        private IEnumerator EndStream()
        {
            SystemApp.Press(App.Live.Stream.StopButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => App.Services.Streaming.State.Value == StreamingState.Idle, 20, "the stream ends");
        }

        private void AssertKeyIsNowhere()
        {
            string[] files = Directory.GetFiles(App.AppData, "*", SearchOption.AllDirectories)
                .Where(path => new[] { ".json", ".jsonl", ".log", ".txt", ".lock" }.Contains(Path.GetExtension(path))).ToArray();
            Assert.That(files, Has.Some.EndsWith(".jsonl"), "There are no logs to look through.");
            Assert.That(files.Where(path => File.ReadAllText(path).Contains(LocalServer.Key)), Is.Empty);
        }
    }
}
