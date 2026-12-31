using System;
using System.Collections.Generic;
using VirtualVessel.Core.State;

namespace VirtualVessel.Video
{
    /// <summary>The stream video's size and output frame rate, as the streaming profile keeps them (video detailed design 6.1).</summary>
    public readonly struct VideoFormat : IEquatable<VideoFormat>
    {
        public VideoFormat(int width, int height, int frameRate)
        {
            Width = width;
            Height = height;
            FrameRate = frameRate;
        }

        public int Width { get; }

        public int Height { get; }

        public int FrameRate { get; }

        public VideoFormat WithSize(int width, int height)
        {
            return new VideoFormat(width, height, FrameRate);
        }

        public VideoFormat WithFrameRate(int frameRate)
        {
            return new VideoFormat(Width, Height, frameRate);
        }

        public bool Equals(VideoFormat other)
        {
            return Width == other.Width && Height == other.Height && FrameRate == other.FrameRate;
        }

        public override bool Equals(object obj)
        {
            return obj is VideoFormat other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Width, Height, FrameRate);
        }

        public override string ToString()
        {
            return $"{Width}x{Height} at {FrameRate} fps";
        }
    }

    /// <summary>
    /// The sizes and frame rates the user chooses from (video detailed design 6.1; user's decision, 2026-12-30: a
    /// list rather than numbers, so a size a destination refuses cannot be typed). Pure.
    /// </summary>
    public static class VideoFormats
    {
        /// <summary>16:9 sizes from 720p to 1440p; YouTube and Twitch take each of them.</summary>
        public static IReadOnlyList<(int Width, int Height)> Sizes { get; } = new[] { (1280, 720), (1600, 900), (1920, 1080), (2560, 1440) };

        public static IReadOnlyList<int> FrameRates { get; } = new[] { 30, 60 };

        /// <summary>The id of a size in a list of choices, such as "1920x1080". Pure.</summary>
        public static string SizeId(int width, int height)
        {
            return width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "x" + height.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The size of an id from <see cref="SizeId"/>; null for anything else. Pure.</summary>
        public static (int Width, int Height)? SizeOf(string id)
        {
            foreach ((int width, int height) in Sizes)
            {
                if (SizeId(width, height) == id)
                {
                    return (width, height);
                }
            }

            return null;
        }

        /// <summary>Whether a format is one of the choices. Pure.</summary>
        public static bool IsChoice(VideoFormat format)
        {
            bool size = false;
            foreach ((int width, int height) in Sizes)
            {
                size |= width == format.Width && height == format.Height;
            }

            return size && Array.IndexOf((int[])FrameRates, format.FrameRate) >= 0;
        }
    }

    /// <summary>
    /// The stream video's format for the settings screen: the one this run started with, and the one saved for
    /// the next start. The stream video is made once at startup, so a choice waits for the next start.
    /// </summary>
    public interface IVideoFormat
    {
        /// <summary>The format saved in the streaming profile; the next start uses it.</summary>
        IReadOnlyObservable<VideoFormat> Chosen { get; }

        /// <summary>The format this run started with, before the light picture quality makes it smaller.</summary>
        VideoFormat Started { get; }

        /// <summary>Saves a format for the next start; one that is not a choice is ignored.</summary>
        void Choose(VideoFormat format);
    }
}
