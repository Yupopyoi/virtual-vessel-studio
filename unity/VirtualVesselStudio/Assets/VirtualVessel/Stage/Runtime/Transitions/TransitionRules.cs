using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>How a transition looks at one moment.</summary>
    public readonly struct TransitionMoment
    {
        public TransitionMoment(float opacity, bool swapped, bool done)
        {
            Opacity = opacity;
            Swapped = swapped;
            Done = done;
        }

        public float Opacity { get; }

        /// <summary>Whether the next scene is behind it by now.</summary>
        public bool Swapped { get; }

        public bool Done { get; }
    }

    /// <summary>The rules of the transitions and their form in the file (Stage detailed design 7.8). Pure functions.</summary>
    public static class TransitionRules
    {
        public const string None = "none";
        public const string Fade = "fade";
        public const string IdPrefix = "transition-";

        public const double FadeSeconds = 0.5;

        /// <summary>How long a picture takes to come and to go, unless its whole time is too short for it.</summary>
        public const double PictureFadeSeconds = 0.3;

        public const double DefaultPictureSeconds = 1.5;
        public const double MinPictureSeconds = 0.5;
        public const double MaxPictureSeconds = 5.0;

        /// <summary>The longest sound the audio engine holds in memory (VV_AUDIO_MAX_EFFECT_SECONDS).</summary>
        public const double MaxVideoSeconds = 30.0;

        public const float MinGainDb = -60f;
        public const float MaxGainDb = 12f;
        public const int MaxNameLength = 50;

        /// <summary>How far behind its own time a video may fall before the scenes change without it.</summary>
        public const double VideoLateSeconds = 1.0;

        private const string PictureKind = "picture";
        private const string VideoKind = "video";

        public static IReadOnlyList<string> PictureExtensions => BackdropRules.ImageExtensions;

        public static IReadOnlyList<string> VideoExtensions { get; } = new[] { ".mp4", ".webm" };

        public static string NewId(Guid guid)
        {
            return IdPrefix + guid.ToString("N");
        }

        /// <summary>Whether a name is one <see cref="NewId"/> gives: no other folder is ever read or deleted.</summary>
        public static bool IsId(string id)
        {
            return id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal) && Guid.TryParseExact(id.Substring(IdPrefix.Length), "N", out _);
        }

        /// <summary>What a file can be registered as by its extension; <see cref="TransitionKind.None"/> for others.</summary>
        public static TransitionKind KindOf(string path)
        {
            string extension = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            return PictureExtensions.Contains(extension) ? TransitionKind.Picture
                : VideoExtensions.Contains(extension) ? TransitionKind.Video
                : TransitionKind.None;
        }

        public static long MaxBytes(TransitionKind kind)
        {
            return BackdropRules.MaxBytes(kind == TransitionKind.Video ? BackdropKind.Video : BackdropKind.Image);
        }

        /// <summary>The project's usual choice: the fade until one is chosen, and when what was chosen is gone.</summary>
        public static string UsualOf(string saved, IEnumerable<string> registered)
        {
            return IsChoice(saved, registered) ? saved : Fade;
        }

        /// <summary>What a scene comes with: its own choice, or the usual one without one or when that is gone.</summary>
        public static string ChoiceOf(string own, string usual, IReadOnlyCollection<string> registered)
        {
            return IsChoice(own, registered) ? own : UsualOf(usual, registered);
        }

        public static bool IsChoice(string choice, IEnumerable<string> registered)
        {
            return choice == None || choice == Fade || (choice != null && registered.Contains(choice));
        }

        /// <summary>The scene before gives way at once and fades over the next one, which is there from the start.</summary>
        public static TransitionMoment FadeAt(double time)
        {
            return new TransitionMoment(1f - Smooth(time / FadeSeconds), true, time >= FadeSeconds);
        }

        /// <summary>A picture comes, stays, and goes; the scenes change places as soon as it is fully there.</summary>
        public static TransitionMoment PictureAt(double time, double seconds)
        {
            double fade = Math.Min(PictureFadeSeconds, seconds / 3);
            float opacity = Mathf.Min(Smooth(time / fade), Smooth((seconds - time) / fade));
            return new TransitionMoment(opacity, time >= fade, time >= seconds);
        }

        /// <summary>
        /// A video covers what its frames cover. The scenes change places at its own time, and by the clock when it falls
        /// behind or stops, so that the stream is never left covered.
        /// </summary>
        /// <param name="time">The video's own time.</param>
        /// <param name="clock">Since it was started.</param>
        /// <param name="ended">Whether it played to its end or failed.</param>
        public static TransitionMoment VideoAt(double time, double clock, bool ended, double seconds, double swapAt)
        {
            bool done = ended || clock >= seconds + VideoLateSeconds;
            return new TransitionMoment(1f, done || time >= swapAt || clock >= swapAt + VideoLateSeconds, done);
        }

        /// <summary>The middle part of a picture that covers a screen of another shape without being stretched.</summary>
        public static NormalizedRect CoveringCrop(double aspect, double screenAspect)
        {
            if (!(aspect > 0) || !(screenAspect > 0))
            {
                return NormalizedRect.Full;
            }

            double width = Math.Min(1, screenAspect / aspect);
            double height = Math.Min(1, aspect / screenAspect);
            return new NormalizedRect((1 - width) / 2, (1 - height) / 2, width, height);
        }

        /// <summary>A registration with every value within its limits.</summary>
        public static SavedTransition Normalized(SavedTransition item)
        {
            double seconds = item.Kind == TransitionKind.Picture ? Clamp(item.Seconds, MinPictureSeconds, MaxPictureSeconds, DefaultPictureSeconds) : item.Seconds;
            return item.With(
                StreamPartRules.Cut(item.Name, MaxNameLength),
                seconds,
                Clamp(item.SwapAt, 0, seconds, seconds / 2),
                (float)Clamp(item.GainDb, MinGainDb, MaxGainDb, 0));
        }

        public static TransitionSettings ToSettings(SavedTransition item)
        {
            return new TransitionSettings
            {
                AddedAtUtc = item.AddedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                Kind = item.Kind == TransitionKind.Video ? VideoKind : PictureKind,
                Name = item.Name,
                File = item.File,
                Seconds = item.Seconds,
                SwapAt = item.SwapAt,
                GainDb = item.GainDb,
                HasSound = item.HasSound,
            };
        }

        /// <summary>The registration a file describes; null when this version cannot show it.</summary>
        public static SavedTransition ToSaved(string id, TransitionSettings settings)
        {
            TransitionKind kind = settings?.Kind == PictureKind ? TransitionKind.Picture : settings?.Kind == VideoKind ? TransitionKind.Video : TransitionKind.None;

            // The file name is only ever one beside the settings: a changed one never reaches another folder.
            if (kind == TransitionKind.None || string.IsNullOrEmpty(settings.File) || Path.GetFileName(settings.File) != settings.File || KindOf(settings.File) != kind)
            {
                return null;
            }

            double seconds = settings.Seconds ?? 0;
            if (kind == TransitionKind.Video && !(seconds > 0 && seconds <= MaxVideoSeconds))
            {
                return null;
            }

            DateTimeOffset.TryParse(settings.AddedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset added);
            return Normalized(new SavedTransition(id, kind, settings.Name, settings.File, seconds, settings.SwapAt ?? seconds / 2, settings.GainDb ?? 0f, settings.HasSound, added));
        }

        private static double Clamp(double value, double min, double max, double fallback)
        {
            return double.IsNaN(value) ? fallback : Math.Max(min, Math.Min(max, value));
        }

        private static float Smooth(double share)
        {
            return Mathf.SmoothStep(0f, 1f, (float)Math.Max(0, Math.Min(1, share)));
        }
    }
}
