using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>Sound and recording: chapters AU and RS, and the recording's folder in ER.</summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class OutputSystemTests : SystemTest
    {
        [UnityTest]
        [Timeout(300_000)]
        [Covers("AU-02")]
        [Covers("AU-06")]
        public IEnumerator BgmAndEffects_ArePlayedAndRecorded()
        {
            SetupScreen setup = App.OpenSetup(SetupScreen.AudioPage);
            yield return null;
            List<AudioClipCard> cards = setup.Query<AudioClipCard>().ToList().Where(card => InPage(card, setup)).ToList();
            IAudioClipLibrary library = App.Services.AudioClips;
            string wav = Media.Make(Path.Combine(App.Files, "tone.wav"), "-f lavfi -i sine=frequency=440 -t 20");
            string mp3 = Media.Make(Path.Combine(App.Files, "tone.mp3"), "-f lavfi -i sine=frequency=660 -t 20");
            foreach ((AudioClipKind kind, AudioClipCard card) in new[] { (AudioClipKind.Bgm, cards[0]), (AudioClipKind.SoundEffect, cards[1]) })
            {
                SystemApp.Press(card.SamplesButton);
                yield return SystemApp.Until(() => App.Services.AudioSamples.MissingCount(kind) == 0, 60, "the samples are added");
                yield return Add(kind, wav);
                yield return Add(kind, mp3);
                IReadOnlyList<AudioClipRecord> clips = library.List(kind).Value;
                string last = clips[clips.Count - 1].Id;
                Assert.That(library.Move(last, 0).Ok, Is.True);
                Assert.That(library.List(kind).Value[0].Id, Is.EqualTo(last));
            }

            foreach (AudioClipRecord track in library.List(AudioClipKind.Bgm).Value)
            {
                App.Services.Bgm.Play(new SingleTrack(track.Id, loop: false));
                yield return SystemApp.Until(() => IsPlaying(track.Id), 20, $"BGM {track.Id} plays");
            }

            App.Services.Bgm.Stop();
            foreach (AudioClipRecord effect in library.List(AudioClipKind.SoundEffect).Value)
            {
                yield return SystemApp.Until(() => App.Services.SoundEffects.IsReady(effect.Id), 20, $"the sound effect {effect.Id} is ready");
                App.Services.SoundEffects.Play(effect.Id);
                yield return null;
            }

            App.Services.SoundEffects.StopAll();
            string tone = library.List(AudioClipKind.Bgm).Value.First(track => track.File.OriginalName == "tone.wav").Id;
            App.Services.Bgm.Play(new SingleTrack(tone, loop: true));
            yield return SystemApp.Until(() => IsPlaying(tone), 20, "the tone plays");
            yield return SystemApp.Seconds(3); // Past the crossfade.
            double heard = 0;
            double quieter = 0;
            double muted = 0;
            IAudioSource music = App.Services.Audio.Sources.Single(source => source.Role == AudioSourceRole.Music);
            AudioSourceOptions normal = music.Options.Value;
            yield return Peak(value => heard = value);
            music.SetOptions(normal.WithGain(normal.GainDb - 20));
            yield return Peak(value => quieter = value);
            music.SetOptions(normal.WithMuted(true));
            yield return Peak(value => muted = value);
            Assert.That(heard, Is.GreaterThan(-40));
            Assert.That(quieter, Is.EqualTo(heard - 20).Within(2));
            Assert.That(muted, Is.LessThan(-80));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("RS-01")]
        [Covers("RS-03")]
        public IEnumerator Recordings_PlayInEveryFormat()
        {
            IRecordingService recording = App.Services.Recording;
            string folder = Path.Combine(App.Files, "録画 フォルダ");
            Assert.That(recording.Options.Value.Av1Available, Is.True, "This PC cannot encode AV1; check H.264 by hand.");
            foreach (RecordingCodec codec in new[] { RecordingCodec.Av1, RecordingCodec.H264 })
            {
                foreach (RecordingQuality quality in new[] { RecordingQuality.Standard, RecordingQuality.High })
                {
                    recording.SetOptions(recording.Options.Value.WithCodec(codec).WithQuality(quality));
                    double length = 0;
                    yield return StartRecording(folder);
                    yield return SystemApp.Seconds(5);
                    length = recording.Elapsed.TotalSeconds;
                    yield return StopRecording();
                    Assert.That(Path.GetDirectoryName(recording.LastFile), Is.EqualTo(folder));
                    Media.AssertPlays(recording.LastFile, length);
                    Assert.That(Media.StreamValue(recording.LastFile, "v", "codec_name"), Is.EqualTo(codec == RecordingCodec.Av1 ? "av1" : "h264"));
                }
            }

            Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(4));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("RS-04")]
        public IEnumerator TheFormatChosen_AppliesFromTheNextStart()
        {
            foreach (VideoFormat format in new[] { new VideoFormat(2560, 1440, 60), new VideoFormat(1280, 720, 30) })
            {
                SetupScreen setup = App.OpenSetup(SetupScreen.OutputPage);
                yield return null;
                RenderingCard card = setup.Query<RenderingCard>().ToList().Single(found => found.Size != null && InPage(found, setup));
                VideoFormat before = App.Services.VideoFormat.Started;
                card.Size.value = VideoFormats.SizeId(format.Width, format.Height);
                card.FrameRate.value = VideoFormats.FrameRates.ToList().IndexOf(format.FrameRate);
                Assert.That(App.Services.VideoFormat.Chosen.Value, Is.EqualTo(format));
                Assert.That(App.Services.VideoFormat.Started, Is.EqualTo(before));
                yield return App.Restart();
                Assert.That(App.Services.VideoFormat.Started, Is.EqualTo(format));
                yield return Record(3);
                string file = App.Services.Recording.LastFile;
                Assert.That(Media.StreamValue(file, "v", "width"), Is.EqualTo(format.Width.ToString()));
                Assert.That(Media.StreamValue(file, "v", "height"), Is.EqualTo(format.Height.ToString()));
                Assert.That(Media.StreamValue(file, "v", "r_frame_rate"), Is.EqualTo(format.FrameRate + "/1"));
            }
        }

        [UnityTest]
        [Covers("ER-11")]
        public IEnumerator WithoutTheRecordingsDrive_TheReasonShows()
        {
            string missing = Enumerable.Range('D', 'Z' - 'D' + 1).Select(letter => (char)letter + @":\").First(root => !Directory.Exists(root));
            IRecordingService recording = App.Services.Recording;
            recording.SetOptions(recording.Options.Value.WithFolder(Path.Combine(missing, "Recordings")));
            RecordControl control = App.Live.Record;
            SystemApp.Press(control.StartButton);
            yield return SystemApp.Until(() => recording.State.Value == RecordingState.Failed, 20, "the recording is refused");
            Assert.That(recording.Problem.Value, Is.EqualTo(RecordingProblem.FolderUnavailable));
            yield return null;
            Assert.That(control.Problem.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(control.Problem.text, Is.EqualTo(App.Ui.Localizer.Get(RecordControl.ProblemKey(RecordingProblem.FolderUnavailable))));
            yield return Record(2);
            Media.AssertPlays(recording.LastFile, 2);
        }

        private bool IsPlaying(string id)
        {
            BgmStatus status = App.Services.Bgm.Status.Value;
            return status.TrackId == id && status.State == BgmPlayState.Playing;
        }

        private IEnumerator Peak(System.Action<double> found)
        {
            yield return SystemApp.Seconds(1);
            yield return Record(2);
            found(Media.PeakDb(App.Services.Recording.LastFile));
        }

        private IEnumerator Add(AudioClipKind kind, string path)
        {
            Task<CrudResult<AudioClipRecord>> add = App.Services.AudioClips.AddAsync(kind, path, Path.GetFileName(path), null, CancellationToken.None);
            yield return SystemApp.Finish(add, 30, "the sound is added");
            Assert.That(add.Result.Ok, Is.True, add.Result.ToString());
        }

        // The quick settings have some of the same Cards; only the page shown is meant.
        private static bool InPage(VisualElement element, VisualElement screen)
        {
            for (VisualElement at = element; at != null && at != screen; at = at.parent)
            {
                if (at.style.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
