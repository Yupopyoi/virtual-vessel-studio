using System;
using System.Collections.Generic;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Audio
{
    /// <summary>
    /// The project's audio profile (audio detailed design 10): the sources as a list, so BGM, SE, and more
    /// microphones join without changing the format. A source of a role this version does not know is kept.
    /// </summary>
    public sealed class AudioSettings
    {
        public const int SchemaVersion = 1;

        /// <summary>The name when the file is not a project's profile, such as in tests.</summary>
        public const string FileName = "audio-settings.json";

        public const string MicrophoneRole = "microphone";
        public const string GameAudioRole = "gameAudio";
        public const string MusicRole = "music";
        public const string SoundEffectRole = "soundEffect";
        public const string StreamBus = "stream";
        public const string MonitorBus = "monitor";

        /// <summary>A send at or below this is none: JSON cannot write negative infinity.</summary>
        public const float NoSendDb = -120f;

        /// <summary>The game audio starts a little lower than the voice, so talking over a game stays clear.</summary>
        public const float GameAudioGainDb = -6f;

        /// <summary>BGM starts lower than the voice, so it stays behind the talk (BGM and SE detailed design 6.2).</summary>
        public const float MusicGainDb = -6f;

        /// <summary>The user's choice of a default (2026-10-29): the avatar's motion was measured at least 0.2 s behind the voice.</summary>
        public const int DefaultStreamDelayMs = 300;

        public const int MaxStreamDelayMs = 1000;

        public List<AudioSourceSettings> Sources { get; set; } = new List<AudioSourceSettings>();

        /// <summary>
        /// How much later recording and streaming get the sound (audio detailed design 8.5). Added in version 1
        /// without a step: a file without it reads as the default.
        /// </summary>
        public int StreamDelayMs { get; set; } = DefaultStreamDelayMs;

        /// <summary>
        /// What the user hears (audio detailed design 10). Added in version 1 without a step: a file without it
        /// starts on Windows' default output.
        /// </summary>
        public AudioMonitorSettings Monitor { get; set; }

        /// <summary>
        /// How BGM is mixed (BGM and SE detailed design 6.2). Added in version 1 without a step: a file without it reads
        /// the defaults.
        /// </summary>
        public BgmMixSettings Bgm { get; set; }

        public static IReadOnlyList<ConfigMigration> Migrations { get; } = Array.Empty<ConfigMigration>();

        public AudioSettings Clone()
        {
            var clone = new AudioSettings { Sources = new List<AudioSourceSettings>(), StreamDelayMs = StreamDelayMs, Monitor = Monitor?.Clone(), Bgm = Bgm?.Clone() };
            foreach (AudioSourceSettings source in Sources ?? new List<AudioSourceSettings>())
            {
                clone.Sources.Add(source?.Clone());
            }

            return clone;
        }

        /// <summary>
        /// The settings with a microphone, a game audio, a BGM, and an SE source, adding those missing: the microphone on
        /// Windows' default input device, the game audio on none, since a capture board must be chosen
        /// (audio detailed design 10), BGM and SE with no device (BGM and SE detailed design 6.2). Other sources are
        /// kept as they are. Pure.
        /// </summary>
        public static AudioSettings Prepared(AudioSettings settings, IReadOnlyList<AudioDevice> devices, Func<string> newId, IReadOnlyList<AudioDevice> outputs = null)
        {
            AudioSettings next = (settings ?? new AudioSettings()).Clone();
            next.Sources.RemoveAll(source => source == null);
            if (next.Sources.Find(source => source.Role == MicrophoneRole) == null)
            {
                next.Sources.Insert(0, new AudioSourceSettings { Id = newId(), Role = MicrophoneRole, DeviceId = DefaultOf(devices) });
            }

            if (next.Sources.Find(source => source.Role == GameAudioRole) == null)
            {
                next.Sources.Add(new AudioSourceSettings { Id = newId(), Role = GameAudioRole, GainDb = GameAudioGainDb });
            }

            if (next.Sources.Find(source => source.Role == MusicRole) == null)
            {
                next.Sources.Add(new AudioSourceSettings { Id = newId(), Role = MusicRole, GainDb = MusicGainDb });
            }

            if (next.Sources.Find(source => source.Role == SoundEffectRole) == null)
            {
                next.Sources.Add(new AudioSourceSettings { Id = newId(), Role = SoundEffectRole });
            }

            foreach (AudioSourceSettings source in next.Sources)
            {
                source.Id = string.IsNullOrEmpty(source.Id) ? newId() : source.Id;
                source.Sends ??= new Dictionary<string, float>();
                if (!source.Sends.ContainsKey(StreamBus))
                {
                    source.Sends[StreamBus] = 0f;
                }

                // The user hears the game, BGM, and SE; their own voice, echoed back or into a microphone from speakers, not.
                if (!source.Sends.ContainsKey(MonitorBus))
                {
                    source.Sends[MonitorBus] = source.Role == MicrophoneRole ? NoSendDb : 0f;
                }
            }

            next.Monitor ??= new AudioMonitorSettings { DeviceId = DefaultOf(outputs) };
            return next;
        }

        /// <summary>Windows' default device of <paramref name="devices"/>, or null. Pure.</summary>
        private static string DefaultOf(IReadOnlyList<AudioDevice> devices)
        {
            string found = null;
            foreach (AudioDevice device in devices ?? Array.Empty<AudioDevice>())
            {
                found = device.IsDefault ? device.Id : found;
            }

            return found;
        }

        /// <summary>
        /// The settings with each device found again: a saved device that is not listed now is replaced by the
        /// one listed device of the same name, when there is exactly one (Windows can give a device a new ID).
        /// Then the names of the listed devices are recorded. Players and program sounds have no device. Pure.
        /// </summary>
        public static AudioSettings FollowDevices(AudioSettings settings, IReadOnlyList<AudioDevice> inputs, IReadOnlyList<AudioDevice> outputs)
        {
            AudioSettings next = settings.Clone();
            foreach (AudioSourceSettings source in next.Sources)
            {
                if (source != null && !(RoleOf(source.Role) is AudioSourceRole role && IsPlayer(role)))
                {
                    source.DeviceId = Followed(source.DeviceId, source.DeviceName, inputs);
                }
            }

            if (next.Monitor != null)
            {
                next.Monitor.DeviceId = Followed(next.Monitor.DeviceId, next.Monitor.DeviceName, outputs);
            }

            return WithDeviceNames(next, inputs, outputs);
        }

        /// <summary>The settings with the name of each saved device that is listed now; others keep their saved name. Pure.</summary>
        public static AudioSettings WithDeviceNames(AudioSettings settings, IReadOnlyList<AudioDevice> inputs, IReadOnlyList<AudioDevice> outputs)
        {
            AudioSettings next = settings.Clone();
            foreach (AudioSourceSettings source in next.Sources)
            {
                if (source != null)
                {
                    source.DeviceName = NameOf(source.DeviceId, inputs) ?? source.DeviceName;
                }
            }

            if (next.Monitor != null)
            {
                next.Monitor.DeviceName = NameOf(next.Monitor.DeviceId, outputs) ?? next.Monitor.DeviceName;
            }

            return next;
        }

        /// <summary>Whether the two settings choose the same devices under the same names. Pure.</summary>
        public static bool SameDevices(AudioSettings a, AudioSettings b)
        {
            if (a.Sources.Count != b.Sources.Count || (a.Monitor?.DeviceId, a.Monitor?.DeviceName) != (b.Monitor?.DeviceId, b.Monitor?.DeviceName))
            {
                return false;
            }

            for (int i = 0; i < a.Sources.Count; i++)
            {
                if ((a.Sources[i]?.DeviceId, a.Sources[i]?.DeviceName) != (b.Sources[i]?.DeviceId, b.Sources[i]?.DeviceName))
                {
                    return false;
                }
            }

            return true;
        }

        private static string Followed(string id, string name, IReadOnlyList<AudioDevice> devices)
        {
            if (string.IsNullOrEmpty(id) || AudioApplication.IsApplication(id) || string.IsNullOrEmpty(name) || NameOf(id, devices) != null)
            {
                return id;
            }

            string found = null;
            foreach (AudioDevice device in devices ?? Array.Empty<AudioDevice>())
            {
                if (device.Name == name)
                {
                    if (found != null)
                    {
                        // Two devices of the same name: which one was meant is unknown, so the user chooses.
                        return id;
                    }

                    found = device.Id;
                }
            }

            return found ?? id;
        }

        private static string NameOf(string id, IReadOnlyList<AudioDevice> devices)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            foreach (AudioDevice device in devices ?? Array.Empty<AudioDevice>())
            {
                if (device.Id == id)
                {
                    return device.Name;
                }
            }

            return null;
        }

        /// <summary>A delay in range, in whole milliseconds. Pure.</summary>
        public static int ClampDelayMs(double milliseconds)
        {
            return double.IsNaN(milliseconds) ? DefaultStreamDelayMs : (int)Math.Round(Math.Max(0, Math.Min(MaxStreamDelayMs, milliseconds)));
        }

        /// <summary>Whether a source plays from a player, with no device to choose. Pure.</summary>
        public static bool IsPlayer(AudioSourceRole role)
        {
            return role == AudioSourceRole.Music || role == AudioSourceRole.SoundEffect;
        }

        /// <summary>The role of a saved source, or null for one this version does not know. Pure.</summary>
        public static AudioSourceRole? RoleOf(string role)
        {
            return role switch
            {
                MicrophoneRole => AudioSourceRole.Microphone,
                GameAudioRole => AudioSourceRole.GameAudio,
                MusicRole => AudioSourceRole.Music,
                SoundEffectRole => AudioSourceRole.SoundEffect,
                _ => null,
            };
        }
    }

    /// <summary>How BGM is mixed, in the audio profile; a field left out reads its default.</summary>
    public sealed class BgmMixSettings
    {
        public bool? Ducking { get; set; }

        public float? DuckDepthDb { get; set; }

        public float? DuckThresholdDb { get; set; }

        public float? CrossfadeSeconds { get; set; }

        public BgmMixSettings Clone()
        {
            return (BgmMixSettings)MemberwiseClone();
        }

        /// <summary>What the user sees, in range. Null settings are the defaults. Pure.</summary>
        public static BgmMixOptions ToOptions(BgmMixSettings settings)
        {
            BgmMixOptions defaults = BgmMixOptions.Default;
            return settings == null
                ? defaults
                : new BgmMixOptions(settings.Ducking ?? defaults.Ducking, settings.DuckDepthDb ?? defaults.DuckDepthDb, settings.DuckThresholdDb ?? defaults.DuckThresholdDb, settings.CrossfadeSeconds ?? defaults.CrossfadeSeconds);
        }

        /// <summary>The settings for the user's options. Pure.</summary>
        public static BgmMixSettings Of(BgmMixOptions options)
        {
            return new BgmMixSettings { Ducking = options.Ducking, DuckDepthDb = options.DuckDepthDb, DuckThresholdDb = options.DuckThresholdDb, CrossfadeSeconds = options.CrossfadeSeconds };
        }
    }

    /// <summary>The monitor in the audio profile.</summary>
    public sealed class AudioMonitorSettings
    {
        /// <summary>The output's endpoint ID; null for none.</summary>
        public string DeviceId { get; set; }

        /// <summary>
        /// The output's name when it was last seen, to find it again under a new ID (<see cref="AudioSettings.FollowDevices"/>).
        /// Added in version 1 without a step: null, as in a file from before, finds nothing.
        /// </summary>
        public string DeviceName { get; set; }

        public float GainDb { get; set; }

        public bool Muted { get; set; }

        public AudioMonitorSettings Clone()
        {
            return (AudioMonitorSettings)MemberwiseClone();
        }

        /// <summary>What the user sees. Pure.</summary>
        public AudioMonitorOptions ToOptions()
        {
            return new AudioMonitorOptions(string.IsNullOrEmpty(DeviceId) ? null : DeviceId, 0f, Muted).WithGain(float.IsNaN(GainDb) ? 0f : GainDb);
        }

        /// <summary>A copy with the user's options. Pure.</summary>
        public static AudioMonitorSettings Of(AudioMonitorOptions options)
        {
            return new AudioMonitorSettings { DeviceId = options.DeviceId, GainDb = options.GainDb, Muted = options.Muted };
        }

        /// <summary>A copy with the user's options, keeping the saved device name when the device is the same. Pure.</summary>
        public AudioMonitorSettings With(AudioMonitorOptions options)
        {
            AudioMonitorSettings next = Of(options);
            next.DeviceName = options.DeviceId == DeviceId ? DeviceName : null;
            return next;
        }
    }

    /// <summary>One source in the audio profile.</summary>
    public sealed class AudioSourceSettings
    {
        public string Id { get; set; }

        public string Role { get; set; }

        /// <summary>The endpoint ID; null for none.</summary>
        public string DeviceId { get; set; }

        /// <summary>
        /// The device's name when it was last seen, to find it again under a new ID (<see cref="AudioSettings.FollowDevices"/>).
        /// Added in version 1 without a step: null, as in a file from before, finds nothing.
        /// </summary>
        public string DeviceName { get; set; }

        public float GainDb { get; set; }

        public bool Muted { get; set; }

        /// <summary>
        /// Noise removal as it is captured (audio detailed design 8.6). Added in version 1 without a step: null, as in
        /// a file from before, is on for the microphone and off for the others.
        /// </summary>
        public bool? Denoise { get; set; }

        /// <summary>Per bus, in dB; a bus not listed gets none. Negative infinity cannot be written to JSON, so -120 or below is none.</summary>
        public Dictionary<string, float> Sends { get; set; } = new Dictionary<string, float>();

        public AudioSourceSettings Clone()
        {
            AudioSourceSettings clone = (AudioSourceSettings)MemberwiseClone();
            clone.Sends = Sends != null ? new Dictionary<string, float>(Sends) : new Dictionary<string, float>();
            return clone;
        }

        /// <summary>What the user sees of this source. Pure.</summary>
        public AudioSourceOptions ToOptions()
        {
            return new AudioSourceOptions(string.IsNullOrEmpty(DeviceId) ? null : DeviceId, ClampGain(GainDb), Muted, SendOf(AudioSettings.StreamBus), SendOf(AudioSettings.MonitorBus), Denoise ?? Role == AudioSettings.MicrophoneRole);
        }

        /// <summary>A copy with the user's options; other buses' sends are kept. Pure.</summary>
        public AudioSourceSettings With(AudioSourceOptions options)
        {
            AudioSourceSettings next = Clone();
            next.DeviceName = options.DeviceId == DeviceId ? DeviceName : null;
            next.DeviceId = options.DeviceId;
            next.GainDb = ClampGain(options.GainDb);
            next.Muted = options.Muted;
            next.Denoise = options.Denoise;
            next.Sends[AudioSettings.StreamBus] = Saved(options.StreamSendDb);
            next.Sends[AudioSettings.MonitorBus] = Saved(options.MonitorSendDb);
            return next;
        }

        private static float Saved(float sendDb)
        {
            return float.IsNegativeInfinity(sendDb) ? AudioSettings.NoSendDb : sendDb;
        }

        private float SendOf(string bus)
        {
            return Sends != null && Sends.TryGetValue(bus, out float db) && db > AudioSettings.NoSendDb ? db : float.NegativeInfinity;
        }

        private static float ClampGain(float db)
        {
            return float.IsNaN(db) ? 0f : Math.Max(AudioSourceOptions.MinGainDb, Math.Min(AudioSourceOptions.MaxGainDb, db));
        }
    }
}
