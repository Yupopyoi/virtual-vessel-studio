using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Application.Startup;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Avatar;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Stage;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>Chapter AP: what stays after a restart, notices, and resetting.</summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class AppSystemTests : SystemTest
    {
        [UnityTest]
        [Timeout(300_000)]
        [Covers("AP-01")]
        public IEnumerator WhatWasSet_IsThereAfterARestart()
        {
            yield return UseSampleAvatar();
            yield return AddBgm();
            Assert.That(App.Services.Scenes.Add("Second").Ok, Is.True);
            Assert.That(App.Services.StreamParts.Add(new StreamPart(null, StreamPartKind.Telop, text: "Kept")).Ok, Is.True);
            Assert.That(App.Services.Backdrop.UseSample(BackdropKind.ImageSample, "pastel").Ok, Is.True);
            IAudioSource music = Music();
            music.SetOptions(music.Options.Value.WithGain(-9));
            App.Services.Streaming.SetOptions(App.Services.Streaming.Options.Value.WithDestination(StreamDestinationKind.Twitch));
            Assert.That(App.Services.Streaming.SetStreamKey(LocalServer.Key), Is.True);
            string avatar = App.Services.Avatars.CurrentAvatarId.Value;
            int tracks = App.Services.AudioClips.List(AudioClipKind.Bgm).Value.Count;
            string scene = App.Services.Scenes.Current.Value;

            yield return App.Restart();

            yield return SystemApp.Until(() => App.Services.Avatars.State.Value == AvatarState.Ready, 60, "the avatar is back");
            Assert.That(App.Services.Avatars.CurrentAvatarId.Value, Is.EqualTo(avatar));
            Assert.That(App.Services.AudioClips.List(AudioClipKind.Bgm).Value.Count, Is.EqualTo(tracks));
            Assert.That(App.Services.Scenes.Scenes.Value.Count, Is.EqualTo(2));
            Assert.That(App.Services.Scenes.Current.Value, Is.EqualTo(scene));
            Assert.That(App.Services.StreamParts.Parts.Value.Select(part => part.Text), Is.EqualTo(new[] { "Kept" }));
            Assert.That(App.Services.Backdrop.State.Value.ImageSample, Is.EqualTo("pastel"));
            Assert.That(Music().Options.Value.GainDb, Is.EqualTo(-9f));
            Assert.That(App.Services.Streaming.Options.Value.Destination, Is.EqualTo(StreamDestinationKind.Twitch));
            Assert.That(App.Services.Streaming.Options.Value.KeyRegistered, Is.True);
        }

        [UnityTest]
        [Covers("AP-06")]
        public IEnumerator Notices_FollowTheirLevel()
        {
            App.Ui.Settings.SetNoticeLevel(NoticeLevel.ErrorsOnly);
            yield return null;
            int shown = 0;
            yield return CountNotices(count => shown = count);
            Assert.That(shown, Is.Zero);
            App.Ui.Settings.SetNoticeLevel(NoticeLevel.All);
            yield return null;
            yield return CountNotices(count => shown = count);
            Assert.That(shown, Is.GreaterThan(0));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("AP-09")]
        public IEnumerator ResettingOnePart_LeavesTheOthers()
        {
            yield return UseSampleAvatar();
            yield return AddBgm();
            yield return Reset(danger => danger.Includes[AppDataPartIds.Bgm].value = true);
            yield return App.Restart();
            Assert.That(App.Services.AudioClips.List(AudioClipKind.Bgm).Value, Is.Empty);
            Assert.That(App.Services.Avatars.Avatars.Value.Count, Is.EqualTo(1));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("AP-10")]
        public IEnumerator ResettingEverything_LeavesOnlyTheRecordings()
        {
            yield return UseSampleAvatar();
            yield return AddBgm();
            Assert.That(App.Services.Streaming.SetStreamKey(LocalServer.Key), Is.True);
            yield return Record(2);
            string file = App.Services.Recording.LastFile;
            string root = App.DataRoot.RootPath;
            yield return Reset(danger => SystemApp.Press(danger.SelectAllButton));
            yield return App.Stop();

            // The start after this would choose the microphone and the speakers of Windows, so only its first step runs.
            AppDataResetResult reset = AppDataReset.RunPending(new DataRootResolver(App.AppData), null, AppDataParts.Create(() => App.Credentials.RemoveAll().Status == ProjectData.Credentials.CredentialStatus.Ok));
            Assert.That(reset.Done, Is.True, reset.Problem);
            Assert.That(reset.Left, Is.Empty);
            Assert.That(reset.FailedParts, Is.Empty);
            string config = Path.Combine(App.AppData, DataRootResolver.ApplicationFolderName, DataRootResolver.ConfigFolderName);
            Assert.That(Directory.Exists(config) ? Directory.GetFileSystemEntries(config) : new string[0], Is.Empty);
            foreach (string folder in new[] { "Avatars", "Motions", "StreamParts", "Projects", "Profiles", "Cache", "Logs" })
            {
                string path = Path.Combine(root, folder);
                Assert.That(Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : new string[0], Is.Empty, folder);
            }

            Media.AssertPlays(file, 2);
        }

        private IAudioSource Music()
        {
            return App.Services.Audio.Sources.Single(source => source.Role == AudioSourceRole.Music);
        }

        private IEnumerator UseSampleAvatar()
        {
            SystemApp.Press(App.OpenSetup(SetupScreen.QuickPage).Q<QuickAvatarCard>().SampleButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => App.Services.Avatars.State.Value == AvatarState.Ready, 60, "the avatar is ready");
        }

        private IEnumerator AddBgm()
        {
            yield return SystemApp.Finish(App.Services.AudioSamples.AddMissingAsync(AudioClipKind.Bgm, System.Threading.CancellationToken.None), 60, "the samples are added");
            Assert.That(App.Services.AudioClips.List(AudioClipKind.Bgm).Value, Is.Not.Empty);
        }

        private IEnumerator CountNotices(System.Action<int> counted)
        {
            int most = 0;
            yield return StartRecording();
            double end = UnityEngine.Time.realtimeSinceStartupAsDouble + 2;
            while (UnityEngine.Time.realtimeSinceStartupAsDouble < end)
            {
                most = System.Math.Max(most, App.Ui.Notifications.Visible.Count);
                yield return null;
            }

            yield return StopRecording();
            yield return SystemApp.Seconds(1);
            counted(System.Math.Max(most, App.Ui.Notifications.Visible.Count));
        }

        private IEnumerator Reset(System.Action<DangerZoneCard> choose)
        {
            DangerZoneCard danger = App.OpenSetup(SetupScreen.AppPage).Q<DangerZoneCard>();
            danger.Expanded = true;
            yield return null;
            choose(danger);
            yield return null;
            SystemApp.Press(danger.ResetButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => App.QuitAsked, 10, "the application ends");
        }
    }
}
