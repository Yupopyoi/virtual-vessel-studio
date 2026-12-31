# Audio Detailed Design

## 1. Purpose

The Audio module gathers the sound that goes out with the stream video and mixes it for recording and, later, streaming, and for the user's own monitoring (system design 9.2–9.4, 10.8, 10.9).

More sources and processing will join over time: real-time voice conversion (RVC) on the microphone, background music (BGM), and sound effects (SE) (the user's note, 2026-10-27). So the module is built as **sources**, each with a chain of **stages**, sent to **buses**; a new kind of sound is a new source or stage, and the mix, the buses, and the encoder do not change (system design 9.3).

This first version has two sources, the microphone and the game's audio (both audio input devices; a capture board's audio is an input device), with gain and mute, and the stream bus (the user's decision, 2026-10-27). The rest comes in the steps of chapter 17.

Not in this design: a virtual microphone (system design 9.4).

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Listing audio devices, capturing from input devices, playing to the monitor device | Audio, native `VirtualVessel.Audio.Native` (WASAPI) |
| Sources, their stages, the buses, and the mix; levels for the meters; aligning sources in time | Audio (native engine, managed control) |
| Stages that run in Unity, such as RVC on Inference Engine | Voice (`VoiceService`, a developer prototype), through the managed stage bridge `IAudioStage` (8.3) |
| Saving the sources, devices, gains, and sends | Audio (the project's audio profile) |
| Encoding the stream bus | Video (recording detailed design) |
| The Audio Card and the meters | UI |

## 3. Module Boundaries

- The engine runs in native code: capture, the stages that are native (gain, mute, limiter, later EQ), the mix, the buses. Managed code adds and removes sources, sets their stages and sends, and reads levels a few times a second.
- A stage that must run in Unity (RVC on Inference Engine, system design 9.5) is not moved into native code. It reads its source's audio from the engine and writes the result back through the managed stage bridge (8.3); its latency is declared, and the mix aligns the other sources to it (8.4).
- Other modules see `IAudioService`, the stage bridge `IAudioStage`, the stream tap (5.3), and BGM and SE playback ([BGM and SE detailed design](bgm-se.md)), never WASAPI types.
- Capture's capture board source stays video only; its audio device is chosen here as the "game audio" source (system design 10.21: capture audio is routed through Audio). A game on this PC is the same: Capture takes its window, and its sound is the game audio source's, from that program (8.7).
- Voice (RVC) depends on Audio, not the other way round.

## 4. Main Classes and Interfaces

| Class | Kind | Role |
|---|---|---|
| `IAudioService` | Interface | Sources, devices, buses, the stream tap (5) |
| `IAudioSource` | Interface | One source: state, gain, mute, sends, levels, its stages |
| `AudioSourceRole` | Enum | What a source is for: `Microphone`, `GameAudio`, `Music`, `SoundEffect` |
| `IAudioMonitor` | Interface | The monitor bus the user hears: output device, volume, mute, level |
| `IAudioStage` | Interface | The bridge for a stage that runs in Unity: it reads the microphone's audio and writes back what it made (8.3). From `AudioService.MicrophoneStage` |
| `AudioStreamTap` | Struct | The stream bus's tap (5.3), handed to Video as plain values |
| `IAudioPreview` | Interface | Playback only the user hears (5.5) |
| `AudioFile` | Static Class | Reading audio files (5.4) |
| `AudioClipLibrary`, `BgmPlayer`, `SoundEffectPlayer` | Class | BGM and SE files and playback ([BGM and SE detailed design](bgm-se.md)) |
| `AudioService` | Class | The application service: builds the sources from the profile, opens devices, reports problems |
| `AudioSettings` | Class | The audio profile (10) |
| `NativeAudioEngine` | Class | Wraps `VirtualVessel.Audio.Native` |
| `VirtualVessel.Audio.Native` | Native DLL | Capture, native stages, the mix, the buses, ring buffers, the stream tap, BGM and SE playback |

The buses are native constants (`VV_AUDIO_BUS_STREAM`, `VV_AUDIO_BUS_MONITOR`), not a managed type.

## 5. Public API

```csharp
public interface IAudioService
{
    IReadOnlyList<IAudioSource> Sources { get; }                          // The microphone, the game audio, BGM, SE, in that order
    IReadOnlyObservable<IReadOnlyList<AudioDevice>> InputDevices { get; } // ID, name, and whether it is Windows' default
    IReadOnlyObservable<IReadOnlyList<AudioDevice>> OutputDevices { get; } // Where the monitor can play
    IAudioMonitor Monitor { get; }                      // What the user hears (5.2)
    void RefreshDevices();
    TimeSpan StreamLatency { get; }                     // How far the stream bus is behind (8.4)
    IReadOnlyObservable<TimeSpan> StreamDelay { get; }  // How much later recording and streaming get the sound (8.5)
    void SetStreamDelay(TimeSpan delay);
    IReadOnlyObservable<BgmMixOptions> BgmMix { get; }  // BGM ducking and crossfade (BGM and SE detailed design 5)
    void SetBgmMix(BgmMixOptions options);
    IReadOnlyObservable<bool> Ducking { get; }          // Whether BGM is lowered under the voice now
    AudioStreamTap RecordingTap { get; }                // For the recording encoder (5.3): the context and the function pointer
    AudioStreamTap StreamingTap { get; }                // For the streaming encoder, with its own place apart from recording's
}

public interface IAudioSource
{
    string Id { get; }
    AudioSourceRole Role { get; }
    IReadOnlyObservable<AudioSourceState> State { get; } // Off, Starting, Running, Unavailable, Error
    IReadOnlyObservable<AudioProblem> Problem { get; }   // None, InUse, AccessDenied, Failed
    IReadOnlyObservable<AudioSourceOptions> Options { get; } // Device, gain (-60 to +12 dB), mute, the stream and monitor sends (-inf for none)
    void SetOptions(AudioSourceOptions options);        // Applied at once and saved in the profile
    float PeakDb { get; }                               // The highest of the last 0.1 s, after the gain and before mute, for the meter
}

public interface IAudioMonitor
{
    IReadOnlyObservable<AudioSourceState> State { get; }
    IReadOnlyObservable<AudioProblem> Problem { get; }
    IReadOnlyObservable<AudioMonitorOptions> Options { get; } // Output device, volume, mute, apart from the stream's
    void SetOptions(AudioMonitorOptions options);
    float PeakDb { get; }
}
```

- The user's choices are handled together as `Options` and `SetOptions`, as for tracking and recording, so a change on the setup screen or the live screen shows on both.
- There are four sources from the start: the microphone, the game audio, BGM, and SE. No API adds or removes sources; one comes when it is needed, such as a second microphone.
- The managed stage comes from `AudioService.MicrophoneStage` (`IAudioStage`); Application hands it to Voice when it composes the modules.
- `IAudioEngine` stands between `AudioService` and the native engine (`NativeAudioEngine`); tests give a fake one, so `AudioService` is checked without devices or the plugin.

### 5.2 Sources, Stages, Buses

```text
Microphone ─ capture ─▶ [RVC (managed, prototype)] ─▶ gain/mute ─┬─▶ Stream bus ─▶ limiter ─▶ stream tap ─▶ encoder
Game audio ─ capture ─────────────────────────────▶ gain/mute ─┼─▶ Monitor bus ─▶ limiter ─▶ monitor volume ─▶ output device
BGM / SE   ─ clip player ─────────────────────────▶ gain/mute ─┘
```

- Each source's sends set what reaches each bus, so the microphone can go to the stream only, while BGM goes to both, and game audio goes to the monitor too.
- Defaults: microphone to the stream only; game audio to both; BGM and SE to both. One's own voice is hard to talk over when it comes back, and from speakers it leaks into the microphone, so it is not heard by default.
- A source's mute stops it on both buses.
- The monitor has its own volume, mute, and limiter, apart from the stream bus's (system design 9.4).

### 5.3 The Stream Tap

```c
typedef struct vv_audio_stream_tap
{
    void* context;
    // Copies up to `frames` stereo float frames of the stream bus, ending no later than `until_qpc`,
    // and returns how many; writes the QPC of the first one.
    int32_t (*read)(void* context, float* out, int32_t frames, int64_t until_qpc, int64_t* first_qpc);
} vv_audio_stream_tap;
```

- Managed code gets it from `vv_audio_get_stream_tap` and passes it to the encoder as plain values; Video never links to the audio DLL. Recording and streaming each have a tap with its own place on the bus (`VV_AUDIO_READER_*`, API version 3).
- One reader at a time (recording; streaming shares the same encoded audio).

### 5.4 Reading Audio Files

```c
// Decodes a whole audio file with Media Foundation to mono floats at the file's own rate.
int32_t vv_audio_decode_file(const wchar_t* path, vv_audio_clip** clip, int32_t* rate, int64_t* count, int32_t* error);
int32_t vv_audio_clip_read(const vv_audio_clip* clip, float* samples, int64_t capacity);
void vv_audio_clip_free(vv_audio_clip* clip);
```

- It reads M4A (AAC), MP3, WAV, and the other formats Windows can decode (API version 8). Windows' own decoders do the work, so the plugin carries no codec (system design: Windows' built-in features first).
- It needs no engine and may be called from any thread. Managed code calls the static `AudioFile.ReadMono` off the main thread; it throws `InvalidDataException` for a file it cannot read and `AudioEngineException` when the plugin is missing or older.
- Files are read up to `VV_AUDIO_MAX_FILE_SECONDS` (600 s), so a long file chosen by mistake cannot use up the memory.
- Media Foundation is delay-loaded. On Windows without it (an N edition without the Media Feature Pack) the engine still runs, and only reading a file gives `VV_AUDIO_UNREADABLE`.
- It served Play an audio file in voice conversion (prototype) on the Diagnostics screen, such as an M4A recorded on a phone, until that Card was removed (user's request, 2026-12-30); Voice's `PlayFileAsync` is still there, without a screen. There, WAV is read by Voice's `WavFile`, without the plugin. It also reads the length of BGM and SE files (`AudioFile.Probe`).

### 5.5 Previews to the User

```c
// Plays mono samples on the monitor bus only, never the stream. Playing replaces what plays; it stops at the end.
int32_t vv_audio_preview_play(vv_audio_engine* engine, const float* samples, int64_t count, int32_t rate);
int32_t vv_audio_preview_stop(vv_audio_engine* engine);
int32_t vv_audio_preview_position(vv_audio_engine* engine, int64_t* played, int64_t* length);
```

```csharp
public interface IAudioPreview
{
    Task<bool> PlayAsync(string path);   // Reads the file off the main thread; false when it cannot be read or played
    void Stop();
    float? Progress { get; }             // 0 to 1; null when nothing plays
}
```

- For samples only the user should hear, such as Voice Lab's candidates and timbre previews (system design 14.14, 14.15). They are not heard on the stream or in recordings, even while a stream runs.
- The preview is mixed into the monitor bus before the monitor's limiter, so the monitor volume and mute apply to it (API version 9).
- One at a time; playing another replaces it. The samples are resampled to the engine's rate and copied outside the engine's lock; only the swap takes the lock, so the audio thread does not wait for the copy.
- `AudioService` implements `IAudioPreview` and reads the file with `AudioFile.ReadMono` (5.4). Without the plugin it returns false.

## 6. Data Models

- Format inside: 48 kHz, 32-bit float, stereo. A mono source is copied to both channels.
- Time: each block carries the QPC of its first sample, the same clock as the video frames (recording detailed design 8.1). For a device the QPC comes from WASAPI per packet; a clip player stamps what it plays.

## 7. State and Lifecycle

- `AudioService` starts after Logging and before Video's recording. It builds the sources of the profile and opens their devices; a missing device is `Unavailable`, and the source's thread tries it again every second. Windows' device notifications are not used: a second's delay is enough, and it saves their COM callbacks and threading.
- A source with no device is `Off`; the buses then carry the other sources, or silence.
- Sources can be added and removed while running; the mix picks them up at its next block.
- At shutdown the engine's threads stop and the devices are released.

## 8. Important Sequences

### 8.1 A Block

1. Each device source's capture thread (WASAPI shared mode, event driven, 10 ms) receives packets with their QPC, converts them to 48 kHz float stereo (`AUTOCONVERTPCM`), and writes them to the source's input ring buffer.
2. The mix thread, every 10 ms, takes each source's block for the same time (after its stages), applies gain, mute, and the sends, and adds it to the buses.
3. Each bus is limited to −1 dBFS and written to its ring buffer: the stream bus for the tap, the monitor bus for the output device. The monitor output thread (WASAPI shared mode, event-driven) plays it.
4. The encoder reads the stream bus through the tap (5.3).

### 8.2 Clocks

Devices run on clocks of their own; their drift (a few samples a second) is absorbed at each source's input by dropping or repeating one sample now and then, so no ring buffer runs over or under.

### 8.3 Stages That Run in Unity (RVC)

- A managed stage (`IAudioStage`) turns its source's capture to itself with `SetEnabled`, reads the stereo frames gathered since its last read with `Read`, and writes back what it made with `Write`. The engine gives it a ring buffer of its source's input and takes its output from another, both 48 kHz float. It declares no latency or block size; the engine measures the delay (`vv_audio_get_stage_delay` below).
- The stage's work (for RVC, Inference Engine on the GPU) runs on its own schedule in Unity; the engine only copies blocks in and out, so a slow stage never stalls the mix: if its output is late, the engine plays silence for that source and counts it.
- Removing a stage connects the source straight through again, without reopening the device (system design 9.3, 9.8).
- `vv_audio_get_stage_delay` (API 7) reports how long a stage's audio waits between the microphone and the monitor. For the rings (the stage's input and output, the monitor) and the output device's buffer it keeps the average fill, a moving average over about half a second; by Little's law the average fill is the average wait there. The devices' own latency is what Windows reports (`GetStreamLatency`). USB, Bluetooth, and the converters are not included.

The prototype's results are in the [decision record](../decisions/voice-conversion.md). `vv_audio_set_stage` turns a source's capture to the stage, and `vv_audio_stage_read` and `vv_audio_stage_write` move the audio.

### 8.4 Aligning Sources in Time

- Each source's latency is the sum of its stages' latencies (0 for gain and mute). The mix delays every other source to the largest one, so a converted voice and the game's audio stay together.
- `StreamLatency` reports it; Video delays the stream video by the same amount before encoding, so the mouth and the voice match (system design 10.9). Without RVC it is 30 ms (the 20 ms a source gathers before it plays, and a device period of about 10 ms), and the video is not delayed.
- **Not implemented** (as of 2026-12-11): `StreamLatency` is a fixed 30 ms, and the mix does not delay the other sources for a stage. With voice conversion (a developer prototype) on, the converted voice reaches the stream bus later than the game audio and the video by the stage's delay (about 270 ms). It is to be built before voice conversion reaches users (step 3 in 17).
- The stream bus's times come from its sample count since the first block. The mix thread mixes the blocks the QPC clock says are due, not one per wake, so a late wake does not shift the times.

### 8.5 Delaying the Stream for the Avatar

- The avatar's motion comes later than the voice: the camera, the inference, and the smoothing that keeps it steady take time (tracking detailed design 8). A recording of the user's claps showed the avatar's hands at least 0.2 s after the sound (2026-10-29).
- So recording and streaming get the stream bus later by a delay the user sets (0 to 1000 ms, 300 ms by default, the user's choice): the tap gives each frame as heard that much later (`vv_audio_set_stream_delay`). What the user hears (the monitor bus) is not delayed.
- The delay is not part of `StreamLatency`, which is the cost of processing that Video holds the video for (8.4); this one goes the other way.
- A change while recording shows as a jump in the bus's times; the encoder fills it with silence or leaves out the overlap (recording detailed design 8.1).
- Measuring the avatar's delay and setting it automatically is an open issue (#100).

### 8.6 Noise Removal

- It reduces keyboard, mouse, and other sounds in the microphone while the user is not speaking (RNNoise; decision record 2026-11-01). People who stream with their own voice, without voice conversion, need it too, so it runs in capture, as the processing before conversion (system design 9.3) (the user's decision, 2026-11-11). Before, Voice called it before converting, so it did nothing with conversion off.
- The capture thread gathers the frames from the device into 10 ms frames, makes them mono, removes the noise, and passes them to the mix or to the stage's input (`vv_audio_set_denoise`, API version 10). When the device's packets are not 10 ms, the rest waits for the next. It is mono because it is processing for a voice and RNNoise works in mono.
- It adds about 20 to 30 ms (RNNoise's 20 ms, and the wait to gather 10 ms). This is not part of the stage's delay (`vv_audio_get_stage_delay`): it is small next to the 300 ms stream audio delay (8.5).
- On by default for the microphone, and not on other sources (the user's decision, 2026-11-11): the game audio is not a voice, and RNNoise cuts music and sound effects as noise.
- RNNoise's state is made under the engine's lock the first time it is turned on; the capture thread does not allocate (9). Turned off, the frames waiting to make up 10 ms are passed on as they are.
- When voice conversion plays an audio file in place of the microphone (Diagnostics), Voice cleans the file the same way when the microphone's setting is on (`IAudioStage.Denoises`, `Denoise`), so it sounds as the microphone would.

### 8.7 A Program's Sound (a Game on This PC)

- The sound of a game on this PC is taken from that program alone, through Windows' process loopback (Windows 11; `ActivateAudioInterfaceAsync` with `VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK`), apart from the browser, notifications, and anything else the PC plays. It comes with the game's window as the video (Capture detailed design 8.6; the user's request, 2026-10-31; built 2026-11-20).
- It is not a new kind of source: the game audio's device ID is `app:` and the program's file name, such as `app:game.exe` (`AudioApplication`, API version 12). Where a device would be opened, `OpenSharedClient` opens the program's sound instead, in shared mode as 48 kHz float stereo with event wakes, so the capture thread, the mix, and the sends are the same as a device's.
- The process taken is the one that shows the program's largest window, as Capture chooses the window, followed up through the processes of the same file name that started it; without a window, the first one of that file name that was not started by another of the same name. Its tree comes with it (`PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE`), so a game's helper processes, and a browser's helper that plays a page's sound, are included.
- When the program is not running, the source is `Unavailable`, and its thread tries again every second, as for an unplugged device. The loopback goes quiet when the program exits, without failing, so the thread also waits on the process and ends the capture when it exits.
- The PC plays the game's sound to the user already, so sending it to the monitor too would be heard twice: choosing a window on the setup screen sets the game audio's monitor send to none, and going back to a capture board sets it again (setup screen 3).

## 9. Threading

- One capture thread per device source and one mix thread, native, at above-normal priority (MMCSS "Audio"). No allocation, no lock held while waiting, and no logging on them; counters only.
- Managed stages run in Unity, never on those threads (8.3). Noise removal (8.6) is native and runs on the capture thread: about 0.3 ms per 10 ms frame (decision record 2026-11-01: a median of 3.2 ms per 100 ms block).
- Managed reads levels and states from the main thread every 100 ms.

## 10. Configuration

`Profiles/Audio/<id>.json`, the project's audio profile (project data detailed design 6; system design 6.3):

```json
{
  "schemaVersion": 1,
  "sources": [
    { "id": "...", "role": "microphone", "deviceId": "...", "deviceName": "Microphone (USB)", "gainDb": 0, "muted": false, "denoise": true, "sends": { "stream": 0, "monitor": -120 } },
    { "id": "...", "role": "gameAudio", "deviceId": null, "gainDb": -6, "muted": false, "sends": { "stream": 0, "monitor": 0 } }
  ],
  "monitor": { "deviceId": "...", "deviceName": "Speakers", "gainDb": 0, "muted": false },
  "streamDelayMs": 300
}
```

- Sources are a list, so BGM, SE, and more microphones are added without changing the format. A source of a role this version does not know is kept and not played; unknown fields at the top of the file are kept (CLAUDE.md 25). Unknown fields inside a source are not kept yet.
- JSON cannot hold -inf, so a send of -120 dB or below is none.
- `streamDelayMs` (8.5) was added in schema version 1 without a step: a file without it reads as 300.
- A source's `denoise` (8.6) was also added in schema version 1 without a step: a file without it reads as on for the microphone and off for the others.
- `monitor` and the `monitor` send were added the same way. A file without `monitor` starts on Windows' default output, and a source without the send is heard only if it is the game audio. A `deviceId` of null is the user's choice of none, and stays.
- How BGM is mixed (ducking, the crossfade) is in the top-level `bgm` ([BGM and SE detailed design](bgm-se.md) 6.2).
- The BGM and SE sources (`music`, `soundEffect`) have no device; a file without them gets them with defaults ([BGM and SE detailed design](bgm-se.md) 6.2).
- The microphone defaults to Windows' default input device on first use; the game audio has no default (a capture board must be chosen).
- A `deviceId` of `app:` and a program's file name is that program's sound (8.7). It was added in schema version 1 without a step: an older version of the application does not find such a device and leaves the source unavailable.
- `deviceName` is the device's name when it was last seen. Windows can give a device a new ID, as after a driver update. When the saved `deviceId` is not listed and exactly one device has the same name, the source or monitor moves to it and the profile is saved again, at start and when the device list is read again (`AudioSettings.FollowDevices`). With two or more devices of that name, which one was meant is unknown, so it does not move and the user chooses. It was added in schema version 1 without a step: a file without it is not searched by name (the name is recorded the next time the device is seen).
- `ProfileKind` gains `Audio`.

## 11. Storage

Settings only (10). No audio is stored by this module; recordings are written by Video. Clip files for BGM and SE are imported into the Data Root's `Audio/BGM` and `Audio/SE` (system design 6.10).

## 12. Error Handling and Recovery

- A device unplugged: `Unavailable`; silence in its place; it opens again when plugged in. The same for the monitor's output device, which stops neither the stream nor recording.
- A device in exclusive use by another application: `Error` with "Another application is using this device".
- Microphone access denied by Windows privacy settings: `Error` with "Allow microphone access in Windows Settings > Privacy" and a button that opens that page.
- A managed stage that fails or falls behind: its source plays silence (counted), and the source can be switched back to pass-through (system design 9.13).
- A failure in Audio never stops video or recording; recording notes `AudioUnavailable`.

## 13. Logging and Diagnostics

- Devices opened (name, format), lost, and found again; sources added and removed; stage latencies; problems. Nothing per block.
- Metrics: per source `Audio/<role>.Overruns`, `Underruns`, `DriftCorrections` (roles `Microphone`, `GameAudio`), and the monitor's `Audio/Monitor.Underruns`, `DriftCorrections`. A stage's delay and its late blocks are counted by Voice as `Voice/Delay.*` and `Voice/DroppedBlocks` (voice detailed design); `StreamLatency` is logged at start.
- Devices are logged by name, never by ID.
- Audio is never written to logs or diagnostics (CLAUDE.md 20).

## 14. Testing Strategy

| Kind | Target |
|---|---|
| Native (ctest) | The mix with synthetic signals: gains, mute, sends, limiting, drift correction, ring buffers, the tap's timing, moving audio through a stage, noise removal, the monitor bus (its own sends and volume, and no delay), previews to the user. Audio files: a written WAV's rate and mono mix, and a missing file. BGM and SE playback (`player_tests`) |
| EditMode | `AudioService` with a fake engine: sources from the profile, adding and removing, device loss and return, settings and migration. `AudioFile` (skipped without the plugin) |
| Native (this PC) | A program's sound: a copy of the test under another name plays a tone, the source with `app:` and its name runs and hears it (about -6 dB), and is unavailable once the program has exited. Program IDs and choosing the process (pure) |
| Hardware (manual) | A real microphone and capture board: levels, unplugging, the recording's sync (recording detailed design 14) |

## 15. Performance

- Latency from a device to the stream bus: about 20–30 ms (two 10 ms periods and the mix), plus any stage's own latency.
- Latency from a device to the monitor output, as a target: about 60 ms (30 ms of capture and mix, the monitor's 20 ms of fill, and the output device's period of about 10 ms). A capture board's own latency comes on top.
- CPU: well under 1% of one core for two device sources.

## 16. Directory / Namespace

```text
native/audio/include/vv_audio.h        The C API (version 13: BGM crossfade and ducking; BGM and SE detailed design)
native/audio/src/                      mixer (the mix, the buses, the tap; no threads or devices), frame_ring, fill_tracker (a ring between two clocks),
                                       dsp (gains, limiter), device_loop (a device's thread, WASAPI shared mode), device_source (capture),
                                       device_output (the monitor's playback), application_loopback (a program's sound, 8.7), audio_file (reading files with Media Foundation),
                                       denoiser (noise removal, 8.6), clip_source, clip_convert, bgm_deck, bgm_crossfade, sound_effects (BGM and SE), exports (the engine and its mix thread)
native/audio/tests/                    audio_tests (the mix, drift, and timing with synthetic signals; this PC's devices, skipped on CI), player_tests (BGM and SE)
Audio/Runtime/                         IAudioService (IAudioSource, IAudioMonitor, IAudioStage), AudioService, AudioSettings, NativeAudioEngine (IAudioEngine),
                                       AudioApplication, AudioFile, IAudioPreview, BgmMixOptions
Audio/Runtime/Clips/                   IAudioClipLibrary, AudioClipLibrary, BuiltInAudioClips
Audio/Runtime/Playback/                IBgmPlayer, BgmPlayer, SoundEffectPlayer, IAudioPlayerEngine
Audio/Tests/EditMode/
UI/Runtime/Screens/                    AudioCard, AudioMixerRow, GameAudioRow (setup screen), AudioStrip (live screen), AudioClipCard, AudioPlayersPanel (BGM and SE)
```

A new module `VirtualVessel.Audio` (system design 2.4); UI references Audio, as it does Capture and Tracking. The DLL is built by `tools/native/build-audio.ps1` into `Audio/Plugins/x86_64` and kept out of Git; the release build and CI build it too.

## 17. Steps

1. The microphone and the game's audio, gain and mute, the stream bus, levels, settings (this version).
2. The monitor bus: game audio, BGM, and SE on the user's headphones, with their own sends (system design 9.4). Done.
3. Voice conversion as a managed stage on the microphone (8.3), and the stream video delayed to match (8.4). The stage is built (a developer prototype); delaying the other sources and the video to match is not yet.
4. Clip players for BGM and SE, with their files in the Data Root. See the [BGM and SE detailed design](bgm-se.md). Done.

Taking a game's sound on the same PC without a capture board (application audio loopback), which the user asked for (2026-10-31), was built on 2026-11-20 (8.7). It came as the game audio source's device rather than a new kind of source, so the mix and the settings stayed as they were; its monitor send is none, since the PC plays it already.

## 18. UI

A Card on the setup screen's Audio page. As a mixer, it has a row each for the sources and the monitor, in shared columns (user decision, 2026-10-31: a group of rows per source took 15 rows, and BGM and SE would add more):

| Column | Content |
|---|---|
| Source | The name and a Status Chip of its state (a shape and text; "Muted" with the warning shape when muted) |
| Device | Select ("None" first). A chosen device that is unplugged stays as "A device not connected now". The game audio's is disabled and only shows the device's name (below) |
| Volume | Slider, -60 to +12 dB in 1 dB steps |
| Hear | Toggle switching the send to the monitor bus. Setting the amount can come when it is needed |
| Noise removal | Toggle (8.6), on the microphone's row only; the other rows leave it blank |
| Mute | Toggle |
| Level | Level Meter (components 3.5), -60 dB (empty) to 0 dB (full) |

Under a row, what happened and what to do, as for capture. When Windows denies microphone access, an "Open microphone privacy settings" button (`ms-settings:privacy-microphone`). Hear and Noise removal are explained in Help Hints after their headings (components 3.28). Under the table, the stream and recording audio delay (Slider, 0 to 1000 ms in 10 ms steps; 8.5).

- Devices are listed again every 5 seconds while the Card is shown, so a device plugged in can be chosen.
- The game audio's device is chosen on the game capture Card (`GameAudioRow`). Only without that Card is it chosen on the audio Card. Video and sound come from the same capture board, so both can be settled where the video device is chosen (user request, 2026-10-31). Choosing a video device chooses the input device whose name contains it (ignoring spaces, symbols, and case), because Windows names a board's sound after the board, as in "Digital Audio Interface (MiraBox Capture)". Choosing a game's window always chooses that program's sound (`window:game.exe` gives `app:game.exe`, 8.7), shown as "Sound of game.exe" and listed among the choices, with no monitor send. It changes only when no audio device is chosen or the chosen one belonged to the previous video device; one the user chose apart stays, and a window's sound does not stay without its window. The UI holds this link, so that Capture and Audio stay unconnected.
- After the sources comes the "Monitor" row: the output Select ("None" first), the volume, mute, and the level. Its state shows as a source's does.
- On the live screen, under the record control, each source's mute IconButton (the crossed-out microphone when muted), its volume Slider with its name, and a compact meter under it, so the user sees that sound is going in while recording (`live.md`). The monitor has the last row, in the same form. The game audio's row shows only while its sound goes in.
