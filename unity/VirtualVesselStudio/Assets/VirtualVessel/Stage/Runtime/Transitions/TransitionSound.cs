using System;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// A transition video's sound as a file of its own (Stage detailed design 7.8): it rises from nothing at the start and
    /// falls back to it at the end (the user's request, 2026-12-30). Made once, when the video is registered. Pure functions.
    /// </summary>
    public static class TransitionSound
    {
        /// <summary>The copy's file name in a registration's folder.</summary>
        public const string FileName = "sound.wav";

        /// <summary>The longest rise and fall; a short video's take a quarter of it each.</summary>
        public const double MaxFadeSeconds = 1.0;

        private const int HeaderBytes = 44;

        /// <summary>The interleaved samples, cut to <paramref name="seconds"/>, with the rise and the fall.</summary>
        public static float[] Faded(float[] samples, int count, int channels, int rate, double seconds)
        {
            int frames = Math.Min(count / channels, (int)Math.Round(seconds * rate));
            int fade = Math.Max(1, (int)(Math.Min(MaxFadeSeconds, frames / (double)rate / 4) * rate));
            var faded = new float[frames * channels];
            for (int frame = 0; frame < frames; frame++)
            {
                float gain = Gain(frame, frames, fade);
                for (int channel = 0; channel < channels; channel++)
                {
                    int i = (frame * channels) + channel;
                    faded[i] = samples[i] * gain;
                }
            }

            return faded;
        }

        /// <summary>A WAV file of 16-bit samples, which Windows reads everywhere.</summary>
        public static byte[] ToWave(float[] samples, int channels, int rate)
        {
            var bytes = new byte[HeaderBytes + (samples.Length * 2)];
            Text("RIFF", 0);
            Number(bytes.Length - 8, 4, 4);
            Text("WAVEfmt ", 8);
            Number(16, 16, 4);
            Number(1, 20, 2);
            Number(channels, 22, 2);
            Number(rate, 24, 4);
            Number(rate * channels * 2, 28, 4);
            Number(channels * 2, 32, 2);
            Number(16, 34, 2);
            Text("data", 36);
            Number(samples.Length * 2, 40, 4);
            for (int i = 0; i < samples.Length; i++)
            {
                Number((int)Math.Round(Math.Max(-1f, Math.Min(1f, samples[i])) * short.MaxValue), HeaderBytes + (i * 2), 2);
            }

            return bytes;

            void Text(string text, int at)
            {
                for (int i = 0; i < text.Length; i++)
                {
                    bytes[at + i] = (byte)text[i];
                }
            }

            void Number(int value, int at, int size)
            {
                for (int i = 0; i < size; i++)
                {
                    bytes[at + i] = (byte)(value >> (8 * i));
                }
            }
        }

        // A quarter of a sine from silence to full: even to the ear, with no corner where it ends.
        private static float Gain(int frame, int frames, int fade)
        {
            double share = Math.Min(1.0, Math.Min(frame, frames - 1 - frame) / (double)fade);
            return (float)Math.Sin(share * Math.PI / 2);
        }
    }
}
