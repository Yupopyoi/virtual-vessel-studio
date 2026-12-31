using System;
using System.IO;
using NUnit.Framework;
using VirtualVessel.Audio;
using VirtualVessel.Stage;

namespace VirtualVessel.Application.Tests
{
    /// <summary>What Stage writes of a transition's sound, Audio can play (Stage detailed design 7.8).</summary>
    public sealed class TransitionSoundsTests
    {
        [Test]
        public void ATransitionsSound_IsReadByTheAudioPlugin()
        {
            const int Rate = 48000;
            var samples = new float[2 * Rate];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (float)Math.Sin(i / 2 * 0.06) * 0.5f;
            }

            string path = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N") + ".wav");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                File.WriteAllBytes(path, TransitionSound.ToWave(TransitionSound.Faded(samples, samples.Length, 2, Rate, 1.0), 2, Rate));
                AudioFileInfo info = AudioFile.Probe(path);
                Assert.That((info.Rate, info.Channels, Math.Round(info.Duration.TotalSeconds, 2)), Is.EqualTo((Rate, 2, 1.0)));
                float[] mono = AudioFile.ReadMono(path, out int rate);
                Assert.That((rate, mono.Length), Is.EqualTo((Rate, Rate)));
                Assert.That(Peak(mono, Rate / 2), Is.EqualTo(0.5f).Within(0.02f));
                Assert.That(Peak(mono, 0), Is.LessThan(0.05f), "Rising from nothing.");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static float Peak(float[] samples, int from)
        {
            float peak = 0f;
            for (int i = from; i < from + 480; i++)
            {
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }

            return peak;
        }
    }
}
