using System;
using System.Collections.Generic;
using VirtualVessel.Core.State;

namespace VirtualVessel.Audio
{
    /// <summary>What a source is for (audio detailed design 4; BGM and SE detailed design 6.2).</summary>
    public enum AudioSourceRole
    {
        Microphone,
        GameAudio,

        /// <summary>BGM, played from the deck; it has no device.</summary>
        Music,

        /// <summary>Sound effects, played from the voices; it has no device.</summary>
        SoundEffect,
    }

    /// <summary>Where a source is (audio detailed design 5).</summary>
    public enum AudioSourceState
    {
        /// <summary>No device chosen.</summary>
        Off,
        Starting,
        Running,

        /// <summary>The device is missing or unplugged; it opens again when it is back.</summary>
        Unavailable,

        /// <summary>The device cannot be opened; <see cref="AudioProblem"/> says why.</summary>
        Error,
    }

    /// <summary>Why a source is in error, so the user is told what to do (audio detailed design 12).</summary>
    public enum AudioProblem
    {
        None,

        /// <summary>Another application uses the device exclusively.</summary>
        InUse,

        /// <summary>Windows' privacy settings deny microphone access.</summary>
        AccessDenied,

        Failed,
    }

    /// <summary>An audio device as the user sees it.</summary>
    public readonly struct AudioDevice : IEquatable<AudioDevice>
    {
        public AudioDevice(string id, string name, bool isDefault)
        {
            Id = id;
            Name = name;
            IsDefault = isDefault;
        }

        /// <summary>
        /// The endpoint ID, stable across restarts; what the profile saves. Windows can still give a device a
        /// new one, as after a driver update, so the profile also saves the name (audio detailed design 10).
        /// </summary>
        public string Id { get; }

        public string Name { get; }

        /// <summary>Windows' default input device.</summary>
        public bool IsDefault { get; }

        public bool Equals(AudioDevice other)
        {
            return Id == other.Id && Name == other.Name && IsDefault == other.IsDefault;
        }

        public override bool Equals(object obj)
        {
            return obj is AudioDevice other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Name, IsDefault);
        }
    }

    /// <summary>What the user sets for a source (audio detailed design 5, 10).</summary>
    public readonly struct AudioSourceOptions : IEquatable<AudioSourceOptions>
    {
        public const float MinGainDb = -60f;
        public const float MaxGainDb = 12f;

        public AudioSourceOptions(string deviceId, float gainDb, bool muted, float streamSendDb, float monitorSendDb = float.NegativeInfinity, bool denoise = false)
        {
            DeviceId = deviceId;
            GainDb = gainDb;
            Muted = muted;
            StreamSendDb = streamSendDb;
            MonitorSendDb = monitorSendDb;
            Denoise = denoise;
        }

        /// <summary>The endpoint ID; null turns the source off.</summary>
        public string DeviceId { get; }

        public float GainDb { get; }

        public bool Muted { get; }

        /// <summary>How much reaches the stream bus (recording, streaming), in dB; negative infinity for none.</summary>
        public float StreamSendDb { get; }

        /// <summary>How much reaches the user's own monitor, in dB; negative infinity for none.</summary>
        public float MonitorSendDb { get; }

        /// <summary>Whether the user hears this source.</summary>
        public bool Monitored => !float.IsNegativeInfinity(MonitorSendDb);

        /// <summary>
        /// Noise removal as the source is captured (audio detailed design 8.6), with or without voice conversion.
        /// On by default for the microphone (the user's decision, 2026-11-11).
        /// </summary>
        public bool Denoise { get; }

        public AudioSourceOptions WithDevice(string deviceId)
        {
            return new AudioSourceOptions(string.IsNullOrEmpty(deviceId) ? null : deviceId, GainDb, Muted, StreamSendDb, MonitorSendDb, Denoise);
        }

        public AudioSourceOptions WithGain(float gainDb)
        {
            return new AudioSourceOptions(DeviceId, Math.Max(MinGainDb, Math.Min(MaxGainDb, gainDb)), Muted, StreamSendDb, MonitorSendDb, Denoise);
        }

        public AudioSourceOptions WithMuted(bool muted)
        {
            return new AudioSourceOptions(DeviceId, GainDb, muted, StreamSendDb, MonitorSendDb, Denoise);
        }

        public AudioSourceOptions WithMonitored(bool monitored)
        {
            return new AudioSourceOptions(DeviceId, GainDb, Muted, StreamSendDb, monitored ? 0f : float.NegativeInfinity, Denoise);
        }

        public AudioSourceOptions WithDenoise(bool denoise)
        {
            return new AudioSourceOptions(DeviceId, GainDb, Muted, StreamSendDb, MonitorSendDb, denoise);
        }

        public bool Equals(AudioSourceOptions other)
        {
            return DeviceId == other.DeviceId && GainDb.Equals(other.GainDb) && Muted == other.Muted && StreamSendDb.Equals(other.StreamSendDb) && MonitorSendDb.Equals(other.MonitorSendDb) && Denoise == other.Denoise;
        }

        public override bool Equals(object obj)
        {
            return obj is AudioSourceOptions other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(DeviceId, GainDb, Muted, StreamSendDb, MonitorSendDb, Denoise);
        }
    }

    /// <summary>What the user sets for their own monitor (audio detailed design 5, 10).</summary>
    public readonly struct AudioMonitorOptions : IEquatable<AudioMonitorOptions>
    {
        public AudioMonitorOptions(string deviceId, float gainDb, bool muted)
        {
            DeviceId = deviceId;
            GainDb = gainDb;
            Muted = muted;
        }

        /// <summary>The output's endpoint ID; null turns the monitor off.</summary>
        public string DeviceId { get; }

        public float GainDb { get; }

        public bool Muted { get; }

        public AudioMonitorOptions WithDevice(string deviceId)
        {
            return new AudioMonitorOptions(string.IsNullOrEmpty(deviceId) ? null : deviceId, GainDb, Muted);
        }

        public AudioMonitorOptions WithGain(float gainDb)
        {
            return new AudioMonitorOptions(DeviceId, Math.Max(AudioSourceOptions.MinGainDb, Math.Min(AudioSourceOptions.MaxGainDb, gainDb)), Muted);
        }

        public AudioMonitorOptions WithMuted(bool muted)
        {
            return new AudioMonitorOptions(DeviceId, GainDb, muted);
        }

        public bool Equals(AudioMonitorOptions other)
        {
            return DeviceId == other.DeviceId && GainDb.Equals(other.GainDb) && Muted == other.Muted;
        }

        public override bool Equals(object obj)
        {
            return obj is AudioMonitorOptions other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(DeviceId, GainDb, Muted);
        }
    }

    /// <summary>What the user hears: the monitor bus on an output device, apart from the stream (system design 9.4).</summary>
    public interface IAudioMonitor
    {
        IReadOnlyObservable<AudioSourceState> State { get; }

        IReadOnlyObservable<AudioProblem> Problem { get; }

        IReadOnlyObservable<AudioMonitorOptions> Options { get; }

        /// <summary>Applied at once and saved in the project's audio profile.</summary>
        void SetOptions(AudioMonitorOptions options);

        /// <summary>The highest level of the last tenth of a second, in dBFS.</summary>
        float PeakDb { get; }
    }

    /// <summary>One source of sound: a device, its gain and mute, and its level (audio detailed design 5).</summary>
    public interface IAudioSource
    {
        string Id { get; }

        AudioSourceRole Role { get; }

        IReadOnlyObservable<AudioSourceState> State { get; }

        IReadOnlyObservable<AudioProblem> Problem { get; }

        IReadOnlyObservable<AudioSourceOptions> Options { get; }

        /// <summary>Applied at once and saved in the project's audio profile.</summary>
        void SetOptions(AudioSourceOptions options);

        /// <summary>The highest level of the last tenth of a second, after the gain and before mute, in dBFS.</summary>
        float PeakDb { get; }
    }

    /// <summary>The stream bus for the encoder, as plain values (vv_audio_stream_tap), so Video needs no link to Audio.</summary>
    public readonly struct AudioStreamTap
    {
        public AudioStreamTap(IntPtr context, IntPtr read)
        {
            Context = context;
            Read = read;
        }

        public IntPtr Context { get; }

        /// <summary>A native function pointer: int32_t (*)(void*, float*, int32_t, int64_t, int64_t*).</summary>
        public IntPtr Read { get; }

        public bool IsValid => Context != IntPtr.Zero && Read != IntPtr.Zero;
    }

    /// <summary>
    /// Where a stage's audio waits between the microphone and the monitor, in milliseconds (vv_audio_stage_delay).
    /// The rings and the output buffer are averages over about the last half second; the devices are what
    /// Windows reports. The hardware's own delay (USB, Bluetooth, the converters) is not included.
    /// </summary>
    public readonly struct AudioStageDelay
    {
        public AudioStageDelay(double captureDeviceMs, double stageInputMs, double stageOutputMs, double monitorMs, double outputBufferMs, double outputDeviceMs)
        {
            CaptureDeviceMs = captureDeviceMs;
            StageInputMs = stageInputMs;
            StageOutputMs = stageOutputMs;
            MonitorMs = monitorMs;
            OutputBufferMs = outputBufferMs;
            OutputDeviceMs = outputDeviceMs;
        }

        /// <summary>The input device, before its packets arrive.</summary>
        public double CaptureDeviceMs { get; }

        /// <summary>Captured, waiting for the stage to read it.</summary>
        public double StageInputMs { get; }

        /// <summary>Written by the stage, waiting for the mix.</summary>
        public double StageOutputMs { get; }

        /// <summary>Mixed, waiting for the monitor output.</summary>
        public double MonitorMs { get; }

        /// <summary>In the output device's buffer.</summary>
        public double OutputBufferMs { get; }

        /// <summary>The output device, after its buffer.</summary>
        public double OutputDeviceMs { get; }
    }

    /// <summary>
    /// A processing stage on the microphone, such as voice conversion (audio detailed design 8.3). The
    /// stage works on its own schedule, so a slow one can never hold up the mix.
    /// </summary>
    public interface IAudioStage
    {
        /// <summary>False with no microphone source, or an engine without stages.</summary>
        bool IsAvailable { get; }

        /// <summary>Whether the microphone is delivering audio; false with no device chosen.</summary>
        bool IsCapturing { get; }

        void SetEnabled(bool enabled);

        /// <summary>
        /// Whether the microphone's noise removal is on. What <see cref="Read"/> gives is cleaned already; a stage
        /// that feeds a file in its place cleans it with <see cref="Denoise"/> to sound the same.
        /// </summary>
        bool Denoises { get; }

        /// <summary>
        /// Removes noise from mono audio in place, keeping its state between calls. A whole number of
        /// 480-sample frames, from one thread (audio detailed design 8.3).
        /// </summary>
        void Denoise(float[] samples, int count);

        /// <summary>Interleaved stereo frames waiting since the last read; returns how many.</summary>
        int Read(float[] frames, int capacity);

        /// <summary>Interleaved stereo frames for the mix, in place of what was captured.</summary>
        void Write(float[] frames, int count);

        /// <summary>Where the audio waits outside the stage; zeros when unknown.</summary>
        AudioStageDelay Delay { get; }
    }

    /// <summary>The sources, the devices, and the stream bus (audio detailed design 5).</summary>
    public interface IAudioService
    {
        /// <summary>The microphone, then the game audio; more come with BGM and SE.</summary>
        IReadOnlyList<IAudioSource> Sources { get; }

        IReadOnlyObservable<IReadOnlyList<AudioDevice>> InputDevices { get; }

        IReadOnlyObservable<IReadOnlyList<AudioDevice>> OutputDevices { get; }

        /// <summary>The user's own monitor.</summary>
        IAudioMonitor Monitor { get; }

        /// <summary>Lists the devices again, such as when the user opens the device choice.</summary>
        void RefreshDevices();

        /// <summary>How far the stream bus is behind the moment the sound was heard (audio detailed design 8.4).</summary>
        TimeSpan StreamLatency { get; }

        /// <summary>
        /// How much later recording and streaming get the sound, so the voice meets the avatar's motion,
        /// which tracking delays (audio detailed design 8.5). What the user hears is not delayed.
        /// </summary>
        IReadOnlyObservable<TimeSpan> StreamDelay { get; }

        /// <summary>Kept within 0 to <see cref="AudioSettings.MaxStreamDelayMs"/> ms and saved in the audio profile.</summary>
        void SetStreamDelay(TimeSpan delay);

        /// <summary>How BGM is mixed: ducking and the crossfade (BGM and SE detailed design 5).</summary>
        IReadOnlyObservable<BgmMixOptions> BgmMix { get; }

        /// <summary>Applied at once and saved in the audio profile.</summary>
        void SetBgmMix(BgmMixOptions options);

        /// <summary>Whether BGM is lowered under the voice now, read every tenth of a second (BGM and SE detailed design 8.4).</summary>
        IReadOnlyObservable<bool> Ducking { get; }

        /// <summary>The stream bus for recording; it keeps its own place, apart from <see cref="StreamingTap"/>.</summary>
        AudioStreamTap RecordingTap { get; }

        /// <summary>The stream bus for streaming, which can run alongside a recording.</summary>
        AudioStreamTap StreamingTap { get; }
    }
}
