using System;
using System.Text.RegularExpressions;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Video
{
    /// <summary>How heavily the stream video is drawn (video detailed design 6.3).</summary>
    public enum VideoQualityLevel
    {
        /// <summary>1920×1080 from the streaming profile, ambient occlusion, and four shadow cascades.</summary>
        Standard,

        /// <summary>720 lines, no ambient occlusion, and one light shadow cascade: for integrated GPUs.</summary>
        Light,
    }

    /// <summary>
    /// The picture quality chosen on this PC, as written in video-quality-settings.json in the application's
    /// settings folder: a GPU's matter, not a project's.
    /// </summary>
    public sealed class VideoQualitySettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "video-quality-settings.json";

        /// <summary><see cref="VideoQuality.Standard"/>, <see cref="VideoQuality.Light"/>, or null for automatic.</summary>
        public string Quality { get; set; }

        public VideoQualitySettings Clone()
        {
            return (VideoQualitySettings)MemberwiseClone();
        }
    }

    /// <summary>The rules of the picture quality (video detailed design 6.3). Pure.</summary>
    public static class VideoQuality
    {
        public const string Auto = "auto";
        public const string Standard = "standard";
        public const string Light = "light";

        /// <summary>The Unity quality levels in ProjectSettings/QualitySettings.asset, with their render pipeline assets.</summary>
        public const string StandardLevelName = "PC";
        public const string LightLevelName = "Light";

        /// <summary>The lines of the light stream video. On a laptop's Intel UHD Graphics 720p alone took the GPU from 95 to 50 ms a frame.</summary>
        public const int LightHeight = 720;

        // Intel's discrete cards are Arc A and B followed by a number (A770, B580); its integrated GPUs are UHD, Iris,
        // HD, and Arc without one (Arc Graphics, Arc 140V). AMD's discrete cards are RX, Pro, and the older R5-R9 and
        // HD numbers; its integrated GPUs are "Radeon Graphics", Vega, and 680M-style names.
        private static readonly Regex s_intelDiscrete = new Regex(@"\bArc\(TM\)\s+[AB]\d{3}|\bArc\s+[AB]\d{3}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex s_amdDiscrete = new Regex(@"\bRX\b|\bPro\b|\bR[5-9]\s|\bHD\s+\d{4}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The choice as written, or <see cref="Auto"/> for null and anything unknown. Pure.</summary>
        public static string ChoiceOf(string saved)
        {
            return saved == Standard || saved == Light ? saved : Auto;
        }

        /// <summary>The level for a choice on a GPU of this name. Pure.</summary>
        public static VideoQualityLevel Resolve(string choice, string gpuName)
        {
            return ChoiceOf(choice) switch
            {
                Standard => VideoQualityLevel.Standard,
                Light => VideoQualityLevel.Light,
                _ => Automatic(gpuName),
            };
        }

        /// <summary>What the automatic choice is on a GPU of this name: light on an integrated one. Pure.</summary>
        public static VideoQualityLevel Automatic(string gpuName)
        {
            return IsIntegratedGpu(gpuName) ? VideoQualityLevel.Light : VideoQualityLevel.Standard;
        }

        /// <summary>
        /// Whether the name is an integrated GPU's, or Windows' software renderer's. Only the name is known
        /// for sure on every vendor: the memory Unity reports includes the shared memory of an integrated GPU
        /// (3961 MB on a laptop with 8 GB). An unknown name counts as discrete, which keeps today's picture. Pure.
        /// </summary>
        public static bool IsIntegratedGpu(string gpuName)
        {
            if (string.IsNullOrWhiteSpace(gpuName))
            {
                return false;
            }

            if (gpuName.IndexOf("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (gpuName.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return !s_intelDiscrete.IsMatch(gpuName);
            }

            if (gpuName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return !s_amdDiscrete.IsMatch(gpuName);
            }

            return false;
        }

        /// <summary>
        /// The stream video's size at a level: light brings it down to <see cref="LightHeight"/> lines in the same
        /// shape, with an even width for the encoder; a smaller size stays. Pure.
        /// </summary>
        public static (int Width, int Height) SizeFor(VideoQualityLevel level, int width, int height)
        {
            if (level != VideoQualityLevel.Light || height <= LightHeight || width <= 0 || height <= 0)
            {
                return (width, height);
            }

            int scaled = (int)Math.Round(width * (double)LightHeight / height / 2.0, MidpointRounding.AwayFromZero) * 2;
            return (Math.Max(scaled, 2), LightHeight);
        }

        /// <summary>The Unity quality level of a level. Pure.</summary>
        public static string LevelNameOf(VideoQualityLevel level)
        {
            return level == VideoQualityLevel.Light ? LightLevelName : StandardLevelName;
        }
    }

    /// <summary>The picture quality for the settings screen: what is chosen, what this run uses, and what automatic means here.</summary>
    public interface IVideoQuality
    {
        /// <summary><see cref="VideoQuality.Auto"/>, <see cref="VideoQuality.Standard"/>, or <see cref="VideoQuality.Light"/>.</summary>
        IReadOnlyObservable<string> Chosen { get; }

        /// <summary>The level of this run, fixed at startup: the stream size is handed to recording and streaming then.</summary>
        VideoQualityLevel Active { get; }

        /// <summary>The level the automatic choice gives on this PC.</summary>
        VideoQualityLevel Automatic { get; }

        /// <summary>Saves a choice for the next start.</summary>
        void Choose(string choice);
    }

    /// <summary>The picture quality chosen on this PC and saved in its settings file; read once at startup.</summary>
    public sealed class VideoQualityChoice : IVideoQuality
    {
        private readonly ConfigFileStore<VideoQualitySettings> _store;
        private readonly ILog _log;
        private readonly ObservableValue<string> _chosen;
        private VideoQualitySettings _settings;

        /// <param name="store">Where the choice is saved; null keeps it for this run only, as in tests.</param>
        public VideoQualityChoice(VideoQualitySettings settings, ConfigFileStore<VideoQualitySettings> store, string gpuName, ILog log)
        {
            _settings = settings?.Clone() ?? new VideoQualitySettings();
            _store = store;
            _log = log;
            _chosen = new ObservableValue<string>(VideoQuality.ChoiceOf(_settings.Quality));
            Automatic = VideoQuality.Automatic(gpuName);
            Active = VideoQuality.Resolve(_chosen.Value, gpuName);
            _log?.Information($"Picture quality {Active} ({_chosen.Value}; automatic is {Automatic} on '{gpuName}').");
        }

        public IReadOnlyObservable<string> Chosen => _chosen;

        public VideoQualityLevel Active { get; }

        public VideoQualityLevel Automatic { get; }

        public static ConfigFileStore<VideoQualitySettings> CreateStore(string directory, ISystemClock clock)
        {
            return new ConfigFileStore<VideoQualitySettings>(directory, VideoQualitySettings.FileName, VideoQualitySettings.SchemaVersion, () => new VideoQualitySettings(), clock);
        }

        public void Choose(string choice)
        {
            string next = VideoQuality.ChoiceOf(choice);
            if (!_chosen.Set(next))
            {
                return;
            }

            _settings = _settings.Clone();
            _settings.Quality = next == VideoQuality.Auto ? null : next;
            _log?.Information($"Picture quality {next} chosen; it applies from the next start.");
            if (_store == null)
            {
                return;
            }

            try
            {
                _store.Save(_settings);
            }
            catch (Exception exception)
            {
                // Only the next start's quality is lost; this run goes on as it is.
                _log?.Warning($"Failed to save the picture quality to {_store.FilePath}.", exception);
            }
        }
    }
}
