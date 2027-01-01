using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video;
using VirtualVessel.Video.Recording;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>
    /// Chapter PF without devices: streaming to this PC and recording for VV_SOAK_MINUTES minutes, 2 when it is not set.
    /// Each minute's frame rate and memory go to VV_SOAK_REPORT, a CSV file, when it is set.
    /// </summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class LongRunTests : SystemTest
    {
        private const double LeastFrameRate = 0.95;
        private const double MostGrowth = 1.10;
        private const int WarmUpMinutes = 60;
        private const double SampleSeconds = 60;

        [UnityTest]
        [Timeout(6 * 60 * 60 * 1000)]
        [Covers("PF-01")]
        [Covers("PF-02")]
        [Covers("PF-03")]
        [Covers("PF-05")]
        public IEnumerator StreamingAndRecording_GoOnSteadily()
        {
            double minutes = Minutes(Environment.GetEnvironmentVariable("VV_SOAK_MINUTES"));
            SystemApp.Press(App.OpenSetup(SetupScreen.QuickPage).Q<QuickAvatarCard>().SampleButton);
            yield return App.Confirm();
            yield return SystemApp.Until(() => App.Services.Avatars.State.Value == AvatarState.Ready, 60, "the avatar is ready");

            IStreamingService streaming = App.Services.Streaming;
            streaming.SetOptions(streaming.Options.Value.WithDestination(StreamDestinationKind.CustomRtmp));
            streaming.SetOptions(streaming.Options.Value.WithServerUrl(LocalServer.Url));
            Assert.That(streaming.SetStreamKey(LocalServer.Key), Is.True);
            LocalServer.Start(Path.Combine(App.Files, "stream.flv"));
            yield return SystemApp.Until(() => LocalServer.Listening, 15, "the server listens");
            yield return StartRecording();
            double began = Time.realtimeSinceStartupAsDouble;
            streaming.Start();
            yield return SystemApp.Until(() => streaming.State.Value == StreamingState.Live, 30, "the stream is live");

            var samples = new List<(double Minute, double Fraction, double Megabytes)>();
            while ((Time.realtimeSinceStartupAsDouble - began) / 60 < minutes)
            {
                yield return SystemApp.Seconds(Math.Min(SampleSeconds, minutes * 60 / 2));
                PreviewStats stats = App.Services.StreamPreview.Stats.Value;
                samples.Add(((Time.realtimeSinceStartupAsDouble - began) / 60, stats.FramesPerSecond / stats.TargetFramesPerSecond, Profiler.GetTotalAllocatedMemoryLong() / 1048576.0));
                Assert.That(streaming.State.Value, Is.EqualTo(StreamingState.Live), "The stream stopped.");
                Assert.That(App.Services.Recording.State.Value, Is.EqualTo(RecordingState.Recording), "The recording stopped.");
            }

            int reconnects = streaming.Stats.Reconnects;
            long dropped = streaming.Stats.DroppedFrames;
            double length = Time.realtimeSinceStartupAsDouble - began;
            streaming.Stop();
            yield return StopRecording();
            string report = Environment.GetEnvironmentVariable("VV_SOAK_REPORT");
            if (!string.IsNullOrEmpty(report))
            {
                File.WriteAllLines(report, new[] { "minute,frame_rate_fraction,memory_mb" }.Concat(samples.Select(sample => FormattableString.Invariant($"{sample.Minute:0.0},{sample.Fraction:0.000},{sample.Megabytes:0}"))));
            }

            Debug.Log(FormattableString.Invariant($"Ran {length / 60:0.0} min: least frame rate {samples.Min(sample => sample.Fraction):P1}, {dropped} dropped, {reconnects} reconnects."));
            Assert.That(reconnects, Is.Zero);
            Assert.That(samples.Min(sample => sample.Fraction), Is.GreaterThanOrEqualTo(LeastFrameRate));
            Media.AssertPlays(App.Services.Recording.LastFile, length);
            List<double> warm = samples.Where(sample => sample.Minute >= WarmUpMinutes).Select(sample => sample.Megabytes).ToList();
            if (warm.Count > 1)
            {
                Assert.That(warm[warm.Count - 1], Is.LessThanOrEqualTo(warm[0] * MostGrowth), "Memory grows.");
            }
        }

        private static double Minutes(string text)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double minutes) && minutes > 0 ? minutes : 2;
        }
    }
}
