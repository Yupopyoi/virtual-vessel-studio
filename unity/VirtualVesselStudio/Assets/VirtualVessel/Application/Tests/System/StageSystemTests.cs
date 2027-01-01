using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>Chapter SC: parts, backdrops, scenes, and transitions, seen on the stream video and in a recording.</summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class StageSystemTests : SystemTest
    {
        private const string NoTransition = "none";
        private const string Fade = "fade";

        [UnityTest]
        [Timeout(300_000)]
        [Covers("SC-02")]
        [Covers("SC-03")]
        public IEnumerator Parts_ShowOnTheStream_AndStayRegisteredWhenTakenOff()
        {
            IStreamParts parts = App.Services.StreamParts;
            string picture = Media.Make(Path.Combine(App.Files, "picture.png"), "-f lavfi -i color=red:size=400x300 -frames:v 1");
            foreach (StreamPartKind kind in new[] { StreamPartKind.Clock, StreamPartKind.Elapsed, StreamPartKind.Telop })
            {
                yield return Shows(() => parts.Add(new StreamPart(null, kind, text: "System test")));
            }

            yield return Shows(() => parts.AddPictureAsync(picture));
            Assert.That(parts.Parts.Value.Count, Is.EqualTo(4));

            StreamPart clock = parts.Parts.Value[0];
            string savedId = parts.Saved.Value[0].Id;
            Assert.That(parts.Remove(clock.Id).Ok, Is.True);
            Assert.That(parts.Parts.Value.Count, Is.EqualTo(3));
            Assert.That(parts.Saved.Value.Count, Is.EqualTo(4));
            yield return Shows(() => parts.AddSavedAsync(savedId));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("SC-04")]
        public IEnumerator Backdrops_ShowOnTheStream()
        {
            IStageBackdrop backdrop = App.Services.Backdrop;
            string picture = Media.Make(Path.Combine(App.Files, "picture.png"), "-f lavfi -i color=red:size=1280x720 -frames:v 1");
            string video = Media.Make(Path.Combine(App.Files, "video.mp4"), "-f lavfi -i testsrc2=size=640x360:rate=30 -t 1 -pix_fmt yuv420p -c:v libx264");
            yield return Shows(() => backdrop.UseSample(BackdropKind.ImageSample, "sunset"));
            yield return Shows(() => backdrop.UseSample(BackdropKind.VideoSample, "aurora"));
            yield return Shows(() => backdrop.AddFileAsync(BackdropKind.Image, picture));
            Assert.That(backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Image));
            yield return Shows(() => backdrop.AddFileAsync(BackdropKind.Video, video));
            Assert.That(backdrop.State.Value.Kind, Is.EqualTo(BackdropKind.Video));

            // A one-second video still moves after three seconds: it loops.
            yield return SystemApp.Seconds(3);
            Color32[] before = App.Picture();
            yield return SystemApp.Until(() => SystemApp.Difference(before, App.Picture()) > 0.01, 5, "the video goes on");
            yield return Shows(() => backdrop.Use(BackdropKind.None));
        }

        [UnityTest]
        [Timeout(300_000)]
        [Covers("SC-05")]
        [Covers("SC-06")]
        [Covers("SC-08")]
        public IEnumerator Scenes_KeepTheirOwn_AndChangeWhileRecording()
        {
            IStageScenes scenes = App.Services.Scenes;
            IStageBackdrop backdrop = App.Services.Backdrop;
            string[] backdrops = { "night", "sunset", "pastel" };
            Assert.That(scenes.Add("Second").Ok && scenes.Add("Third").Ok, Is.True);
            Assert.That(scenes.SetTransitionOfAll(NoTransition).Ok, Is.True);
            for (int i = 0; i < backdrops.Length; i++)
            {
                yield return Change(i);
                Assert.That(backdrop.UseSample(BackdropKind.ImageSample, backdrops[i]).Ok, Is.True);
                foreach (StreamPart part in App.Services.StreamParts.Parts.Value.ToList())
                {
                    App.Services.StreamParts.Remove(part.Id);
                }

                for (int n = 0; n < i; n++)
                {
                    Assert.That(App.Services.StreamParts.Add(new StreamPart(null, StreamPartKind.Telop, text: $"Scene {i}")).Ok, Is.True);
                }
            }

            for (int i = 0; i < backdrops.Length; i++)
            {
                yield return Change(i);
                Assert.That(backdrop.State.Value.ImageSample, Is.EqualTo(backdrops[i]));
                Assert.That(App.Services.StreamParts.Parts.Value.Count, Is.EqualTo(i));
            }

            string video = Media.Make(Path.Combine(App.Files, "transition.mp4"), "-f lavfi -i testsrc2=size=640x360:rate=30 -f lavfi -i sine=frequency=880 -t 1 -pix_fmt yuv420p -c:v libx264 -c:a aac");
            string picture = Media.Make(Path.Combine(App.Files, "transition.png"), "-f lavfi -i color=white:size=640x360 -frames:v 1");
            string withVideo = null;
            string withPicture = null;
            yield return Register(video, id => withVideo = id);
            yield return Register(picture, id => withPicture = id);
            Assert.That(App.Services.Transitions.Items.Value.Single(item => item.Id == withVideo).HasSound, Is.True);

            yield return StartRecording();
            double began = Time.realtimeSinceStartupAsDouble;
            foreach (string transition in new[] { Fade, withPicture, withVideo })
            {
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(scenes.SetTransitionOfAll(transition).Ok, Is.True);
                    yield return Change(i);
                    yield return SystemApp.Seconds(1);
                }
            }

            Assert.That(App.Services.StreamParts.Add(new StreamPart(null, StreamPartKind.Clock)).Ok, Is.True);
            yield return SystemApp.Seconds(1);
            Assert.That(App.Services.Recording.State.Value, Is.EqualTo(RecordingState.Recording));
            double length = Time.realtimeSinceStartupAsDouble - began;
            yield return StopRecording();
            string file = App.Services.Recording.LastFile;
            Media.AssertPlays(file, length);
            Assert.That(Media.PeakDb(file), Is.GreaterThan(-40), "The transition's sound is not in the recording.");
        }

        private IEnumerator Register(string path, System.Action<string> id)
        {
            Task<TransitionRegistration> registration = App.Services.Transitions.RegisterAsync(path);
            yield return SystemApp.Finish(registration, 30, "the transition is registered");
            Assert.That(registration.Result.Problem, Is.EqualTo(TransitionProblem.None), registration.Result.Detail);
            id(registration.Result.Item.Id);
        }

        // By the live screen's button, as the user does it.
        private IEnumerator Change(int index)
        {
            IStageScenes scenes = App.Services.Scenes;
            SceneButtons buttons = App.Live.Scenes;
            yield return SystemApp.Until(() => buttons.Buttons.Count == scenes.Scenes.Value.Count, 5, "the scenes' buttons show");
            string id = scenes.Scenes.Value[index].Id;
            if (scenes.Current.Value != id)
            {
                SystemApp.Press(buttons.Buttons[index]);
            }

            yield return SystemApp.Until(() => scenes.Current.Value == id, 15, "the scene changes");
        }

        private IEnumerator Shows(System.Func<CrudResult> change)
        {
            yield return Shows(() => Task.FromResult(change()));
        }

        private IEnumerator Shows(System.Func<CrudResult<StreamPart>> change)
        {
            yield return Shows(() => Task.FromResult(change().WithoutValue));
        }

        private IEnumerator Shows(System.Func<Task<CrudResult<StreamPart>>> change)
        {
            async Task<CrudResult> Changed()
            {
                return (await change()).WithoutValue;
            }

            yield return Shows(Changed);
        }

        private IEnumerator Shows(System.Func<Task<CrudResult>> change)
        {
            yield return SystemApp.Seconds(0.5);
            Color32[] before = App.Picture();
            Task<CrudResult> changing = change();
            yield return SystemApp.Finish(changing, 30, "the change is made");
            Assert.That(changing.Result.Ok, Is.True, changing.Result.ToString());
            yield return SystemApp.Until(() => SystemApp.Difference(before, App.Picture()) > 0.001, 10, "the stream shows the change");
        }
    }
}
