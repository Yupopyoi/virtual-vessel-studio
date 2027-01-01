using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>Makes the media files the tests need and looks into those the application wrote, with ffmpeg.</summary>
    internal static class Media
    {
        private const int TimeoutMs = 60_000;

        public static void RequireTools()
        {
            try
            {
                Run("ffmpeg", "-hide_banner -version");
                Run("ffprobe", "-hide_banner -version");
            }
            catch (Win32Exception)
            {
                Assert.Ignore("ffmpeg and ffprobe are not on the PATH.");
            }
        }

        /// <summary>A file of ffmpeg's own test sources: <paramref name="arguments"/> without the output.</summary>
        public static string Make(string path, string arguments)
        {
            (int exitCode, string text) = Run("ffmpeg", $"-hide_banner -loglevel error -y {arguments} \"{path}\"");
            Assert.That(exitCode, Is.Zero, text);
            return path;
        }

        /// <summary>A value of the first stream of <paramref name="kind"/> ("v" or "a"), or null without such a stream.</summary>
        public static string StreamValue(string path, string kind, string name)
        {
            return ValueOf(path, $"-select_streams {kind}:0 -show_entries stream={name}");
        }

        public static double Seconds(string path)
        {
            return double.Parse(ValueOf(path, "-show_entries format=duration") ?? "0", CultureInfo.InvariantCulture);
        }

        /// <summary>Plays the file to its end without showing it. Returns what the decoder complained about; empty when it is fine.</summary>
        public static string Faults(string path)
        {
            return Run("ffmpeg", $"-hide_banner -nostats -loglevel error -i \"{path}\" -f null -").Text.Trim();
        }

        /// <summary>The loudest sample in decibels; very low for silence.</summary>
        public static double PeakDb(string path)
        {
            string text = Run("ffmpeg", $"-hide_banner -nostats -i \"{path}\" -vn -af volumedetect -f null -").Text;
            Match peak = Regex.Match(text, @"max_volume:\s*(-?[\d.]+|-inf) dB");
            Assert.That(peak.Success, Is.True, $"{Path.GetFileName(path)} has no sound.");
            return peak.Groups[1].Value == "-inf" ? double.NegativeInfinity : double.Parse(peak.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        /// <summary>The file has video and sound, can be decoded to the end, and is about as long as it should be.</summary>
        public static void AssertPlays(string path, double seconds, double tolerance = 1.5)
        {
            Assert.That(File.Exists(path), Is.True, $"There is no file {path}.");
            Assert.That(StreamValue(path, "v", "codec_name"), Is.Not.Null, "The file has no video.");
            Assert.That(StreamValue(path, "a", "codec_name"), Is.Not.Null, "The file has no sound.");
            Assert.That(Faults(path), Is.Empty);
            Assert.That(Seconds(path), Is.EqualTo(seconds).Within(tolerance), "The length is wrong.");
        }

        private static string ValueOf(string path, string what)
        {
            string text = Run("ffprobe", $"-hide_banner -loglevel error {what} -of default=noprint_wrappers=1:nokey=1 \"{path}\"").Text.Trim();
            return text.Length == 0 ? null : text.Split('\n')[0].Trim();
        }

        private static (int ExitCode, string Text) Run(string file, string arguments)
        {
            using (Process process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }))
            {
                // Both are read at once: a full pipe nobody reads would stop ffmpeg.
                System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
                string output = process.StandardOutput.ReadToEnd();
                if (!process.WaitForExit(TimeoutMs))
                {
                    process.Kill();
                    throw new TimeoutException($"{file} did not finish: {arguments}");
                }

                return (process.ExitCode, output + errors.Result);
            }
        }
    }
}
