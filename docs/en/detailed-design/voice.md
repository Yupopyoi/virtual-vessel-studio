# Voice Detailed Design

## 1. Purpose

The Voice module converts the microphone's voice into a registered voice in real time. During a stream it uses no Python and stays inside Unity (system design 9.1, 9.5).

The prototype's measurements and history are in the [decision record](../decisions/voice-conversion.md). This document sets the product's form.

Out of scope: making voices ([Voice Lab detailed design](voice-lab.md)), a virtual microphone (system design 9.4), and post-processing such as EQ after conversion (system design 9.9, a later stage).

## 2. Responsibilities

| Responsibility | Owner |
|---|---|
| Microphone capture, the mix, the monitor, the stream bus | Audio |
| Moving audio through a processing stage (`IAudioStage`) | Audio |
| Passing blocks, conversion on and off, what to do on failure | Voice (`VoiceService`) |
| The conversion (DSP, running the models) | Voice (`IVoiceConverter`; RVC is `RvcStream`) |
| Records of registered voices (add, list, rename, delete) | Voice (`IVoiceModelRepository`) |
| Checking and loading registered voices | Voice (`VoiceModelLibrary`) |
| Saving the chosen voice, pitch, and failure behavior | ProjectData (Voice Profile) |
| Making voices, and handing a voice over to register | VoiceLab |
| Choosing a voice and showing its state | UI |

## 3. Module Boundaries

- `VirtualVessel.Voice` uses only `IAudioStage` from `VirtualVessel.Audio`. It does not call the native audio plugin.
- The UI sees only `IVoiceConversion`, an interface Voice owns (system design 2.5). Types from RVC, the models, and Inference Engine do not reach the UI.
- Inference Engine's types stay inside the RVC implementation (`RvcStream` and `VoiceLoader`, which makes it) (system design 9.12). Everything above (`VoiceService`, `VoiceWarmup`, `VoiceTrialService`) sees only `IVoiceConverter` (system design 9.6).
- Registered voices work even if Voice Lab is broken (system design 13.23). Voice references neither VoiceLab nor ExternalServices.
- Voice owns registered voices. VoiceLab hands a voice it made over through `IVoiceModelRepository.Add`, and renames and deletes through it too. References go one way, from VoiceLab to Voice (user's decision, 2026-11-08).

## 4. Main Classes and Interfaces

| Class | Kind | Role |
|---|---|---|
| `IVoiceConversion` | Interface | State, chosen voice, pitch, on and off |
| `VoiceService` | Class | Application Service: moves blocks along each frame and decides which voice runs |
| `VoiceLoader` | Class | Loads a voice's models on the thread pool and makes its conversion engine (`RvcStream`) on the main thread, handed over as an `IVoiceConverter`; reuses HuBERT and RMVPE (8.2) |
| `VoiceWarmup` | Class | Primes and warms the next voice, and says when it can take over (8.2) |
| `VoiceTrialService` | Class | Converts a recording with a given voice into a file to hear (`IVoiceTrial`; 8.5) |
| `IVoiceConverter` | Interface | Abstraction of the conversion engine (system design 9.6); issuing and collecting a block are separate (5) |
| `RvcStream` | Class | The RVC v2 implementation (system design 9.6's `RvcVoiceConverter`) |
| `VoiceConverters` | Static class | Uses every engine shares (converting one block and waiting, for warm-up) |
| `RvcDsp` | Static class | Resampling, mel, F0, crossfade; no side effects |
| `IVoiceModelRepository` | Interface | Records of registered voices: add (copies the files), get, list, rename, delete. CRUD follows system design 6.31 |
| `VoiceModelStore` | Class | Its first implementation: a `model.json` per voice |
| `VoiceModelLibrary` | Class | Checks and loads `VoiceModels` |
| `VoiceModelRecord` | Class | The content of `model.json` |
| `VoiceModelFiles` | Struct | The files one voice loads, and the median pitch from its `voice.json` |

## 5. Public API

`Process()` in system design 9.6 is synchronous, but GPU work can only be issued from the main thread, and waiting for it stalls the frame. So issuing and collecting are separate.

```csharp
public interface IVoiceConverter : IDisposable
{
    int BlockSamples { get; }                    // VoiceAudio.SampleRate (48 kHz), mono
    int AlgorithmDelaySamples { get; }           // Delay apart from the block and the work
    float Semitones { get; set; }                // From the next block
    bool IsBusy { get; }
    bool CanStart { get; }
    double IssueMs { get; }                      // Main-thread time of the last block, without waits
    IReadOnlyList<string> TimingParts { get; }   // Names of the parts CopyTimings reports; per engine
    void Start(ReadOnlySpan<float> input);       // Starts a block's work. Main thread
    bool Advance(Span<float> output, bool wait); // Moves along; true once output is ready. wait only for warm-up and benchmarks
    IEnumerator Prime();                         // Prepares a little each frame beside the voice converting (8.2)
    void CopySettledPitch(Span<float> target);   // The input's pitch per 10 ms, for the automatic pitch match (8.4)
    void CopyTimings(Span<double> milliseconds); // Time per part, into the caller's buffer
    void Abandon();                              // Forgets a block on its way
}

public interface IVoiceConversion
{
    IReadOnlyObservable<VoiceConversionState> State { get; }
    CrudResult<IReadOnlyList<VoiceConversionVoice>> ListVoices();  // ID, name, median pitch, usable
    VoiceTone Tone { get; }                  // The finish on the converted voice (8.6)
    CrudResult SetTone(VoiceTone tone);      // Applied at once and saved in the Voice Profile
    string VoiceId { get; }                  // The chosen voice; the prototype's is the empty string
    void SelectVoice(string voiceId);        // While converting, loads behind and takes over (8.2)
    void BeginTrial(string folder);          // Tries a voice not yet registered on the microphone; saves nothing (8.5)
    void EndTrial();                         // Puts the saved voice and pitch back
    string InUseVoiceId { get; }             // The voice for the stream as saved; a trial does not change it
    bool IsSwitching { get; }                // While the chosen voice gets ready
    bool MutesMicrophone { get; }            // Whether a stopped conversion silences the microphone instead of passing the real voice (12)
    float Semitones { get; set; }            // The user's adjustment, added to the automatic shift when on
    bool AutoPitch { get; set; }             // Automatic pitch matching (8.4); on by default
    float AutoSemitones { get; }             // The automatic shift
    float UserPitchHz { get; }               // The user's measured median pitch; 0 until measured
    float VoicePitchHz { get; }              // The voice's median pitch; 0 when unknown
    void RemeasurePitch();                   // Measure again
    bool GpuAvailable { get; }               // Whether a GPU usable for conversion is present
    float LoadProgress { get; }              // How far the voice has loaded (0 to 1)
    VoiceConversionStats Stats { get; }      // Block length, work time, count, dropped (Diagnostics screen)
    void SetEnabled(bool enabled);
    Task<bool> PlayFileAsync(string path);   // Diagnostics screen: an audio file in place of the microphone
    IReadOnlyList<string> FileExtensions { get; }
    string FileName { get; }
    (float Position, float Length) FileTime { get; }
    void StopFile();
}
```

- The list reads the disk, so it is read when a screen opens (system design 6.31). Voices that cannot be used (6.1) are listed too, marked as not selectable.
- With no voice chosen, the first usable voice in the list is used. The prototype's voice, when present, comes first.
- Pitch and what to do on failure are saved in the Voice Profile (6.2).

## 6. Data Model

### 6.1 Registered voices

Kept in `VoiceModels/<VoiceModelId>/`. They are not the training output (system design 9.7, 13.21).

```text
VoiceModels/
├─ voice-<RunId>/
│  ├─ model.json    Name, source run, registration time, median pitch, versions, finish (tone; 8.6). Only VoiceModelStore reads and writes it
│  ├─ voice.json    Format version, the window and returned frame counts, median pitch
│  ├─ voice.sentis  The generator with the trained weights written in
│  ├─ voice.spk     The speaker vector (256 floats)
│  └─ design.json   How it was made. Voice Lab's file; Voice copies it without reading it
├─ Shared/1/
│  ├─ hubert_16000_anchored.sentis
│  └─ rmvpe_32.sentis
└─ Prototype/        The prototype's voice and shared models, placed by developers
```

- Adding copies into a folder beside the target (`.part`) and then renames it, so streaming never reads half a voice. A voice without `voice.sentis`, `voice.spk`, or `voice.json` is refused (`Invalid`).
- Fields of `model.json` this version does not know are written back, not dropped (CLAUDE.md chapter 25). Voices from before 2026-11-08 kept Voice Lab's `design` there.

`voice.json` has a `schemaVersion` (CLAUDE.md chapter 25). Its `frames` and `returned` hold the window and returned frame counts. A voice whose shape the runtime does not support says "This voice cannot be used in this version" and is kept, not deleted.

HuBERT and RMVPE are the same for every voice, so there is one pair. The `1` in `Shared/1/` is the export's version; it pairs with the generators' shape and the speech anchor (SpeechAnchor). When they are not there, the ones in `Prototype/` are used. Until activation (Voice Lab detailed design 8.1), they are only in `Prototype/`.

The voice in `Prototype/` (`fused_w100.sentis` and `.spk`) has no record and is listed as "Prototype voice". It is there for developers to compare with registered voices.

### 6.2 Voice Profile

A project setting (system design 6.3), kept in `Profiles/Voice/<VoiceProfileId>.json` and named by `voiceProfileId` in `project.json`. An older project gets a new Voice Profile when opened, as with the other profiles.

| Item | Meaning |
|---|---|
| `schemaVersion` | Format version |
| `voiceModelId` | The voice for the stream; none when not chosen, and then the first usable one in the list |
| `semitones` | The user's adjustment in semitones, -24 to 24; added to the automatic shift when that is on (8.4) |
| `autoPitch` | Automatic pitch matching; on by default |
| `enabled` | Whether the conversion was on, restored at start; off by default. A trial's on and off are not saved |
| `onFailure` | `Mute` or `PassThrough`; `Mute` by default (chapter 12), also when missing or unknown. No row on the screen chooses it yet (chapter 17) |

- Choosing a voice, changing the adjustment, or switching automatic matching saves after 0.5 s (`VoiceStorage`), with a frame callback only while a save waits; shutdown writes what waits.
- Voice and pitch changes during a trial (8.5) are not saved; ending the trial puts the saved values back.
- The setting is kept even when its voice cannot be found (CLAUDE.md chapter 25).

### 6.3 Settings per PC

The GPU load differs from PC to PC, so these belong to the PC, not the Project (user decision, 2026-11-03). They are kept in the settings folder as `Config/voice-settings.json`. They do not go into `app-settings.json`, ProjectData's file that records the project in use; like `ui-settings.json`, it is a file per module.

| Item | Meaning |
|---|---|
| `schemaVersion` | Format version |
| `monitorVoice` | What the user hears: `Converted` or `Original` (setup screen 13.4) |
| `userPitchHz` | The user's measured median pitch (8.4); 0 when not measured |

`userPitchHz` exists now; `monitorVoice` comes with What you hear (setup screen 13.4). The user's pitch belongs to the person and the PC, not the project, so it is kept here (user's request, 2026-11-08).

The window is fixed at 1 s and the overlap at joins at 50 ms; neither is a setting (user decision, 2026-11-03).

## 7. State and Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Unavailable
    Unavailable --> Off : a voice is registered
    Off --> Loading : turned on
    Loading --> Running
    Loading --> Failed
    Running --> NoMicrophone : the microphone stopped
    NoMicrophone --> Running : it came back
    Running --> Failed : exception
    Running --> PlayingFile : an audio file plays (Diagnostics screen)
    PlayingFile --> Running : stopped, or it ended
    Running --> Off : turned off
    Failed --> Loading : retry
```

- While off, no per-frame work is registered, so people who do not use it pay nothing.
- A registered voice works without the Voice Lab environment. `Unavailable` means no usable voice, or no microphone source.

## 8. Important Sequences

### 8.1 One block

```text
Microphone → Audio → IAudioStage.Read → gather (100 ms)
  → Start: (the microphone was cleaned of noise in Audio's capture, audio detailed design 8.6; only a file played in its place is cleaned here, as the microphone's setting says), to 16 kHz, mel, HuBERT (1 s of the user's recent speech before the window) and RMVPE to the GPU
  → Advance: read each as it completes; the data lasts only the frame it completed
  → the generator to the GPU
  → Advance: read, to 48 kHz, crossfade
  → IAudioStage.Write → the mix
```

### 8.2 Switching voices

As in system design 9.8, audio devices do not stop. The new voice loads in the background, warms up, and takes over at the next block. The old voice keeps running until then.

```text
Choose → read the generator and speaker vector on the thread pool (HuBERT and RMVPE are reused)
  → create the RvcStream (main thread, about 40 ms)
  → prime: run each model once on silence, a layer at a time, up to 4 ms per frame
  → warm up: three blocks of silence, moved along without waiting like normal blocks
  → when the old voice finishes the block it holds, swap and let the old voice go
```

- A new worker's first run prepares every layer and takes about 300 ms in one call (RTX 4070). Left as it was, that frame stalled and 9 of the old voice's blocks were dropped. `Worker.ScheduleIterable` splits it by layer, with a time limit per frame.
- Choosing another voice while one gets ready discards the prepared one and loads the newly chosen one.
- If the voice cannot load, the old voice keeps converting and the failure is logged.
- A voice chosen while off is loaded the next time conversion turns on.

### 8.3 Sync with the video

The stream video is delayed by the conversion's delay (audio detailed design 8.3, 8.4). `IAudioStage` gets a way to declare that delay. The prototype does not have it yet.

### 8.4 Automatic pitch matching

A voice that does not sound at its own pitch sounds like another voice, even with the right timbre (decision record, 2026-11-08). So the user's median pitch is moved to the voice's (Voice Lab detailed design 8.3.4).

```text
semitones = 12·log2(voice median / user median), rounded to a whole one, within ±24
shift     = (when automatic is on) semitones + the user's adjustment
```

- The voice's median comes from its registration record (`medianPitchHz` in `model.json`). A voice without one (the prototype's) is not matched.
- The user's pitch is RMVPE's inside the conversion; nothing else estimates it. Each block, the generator's `f0new` (the pitch before the shift) gives one block's 10 frames that no longer lean on reflected padding (`PitchMeter`), from the microphone or a recording alike.
- The generator fills unvoiced frames with the last voiced pitch. Counted, they pulled the median to the falling ends of phrases (149 Hz, against 200 Hz by upstream's RMVPE). A filled frame repeats the one before it exactly, and a voiced frame, a weighted mean of bins, does not repeat, so a frame equal to the one before is not counted. With that it measured 200 Hz, as upstream's RMVPE does.
- Matching starts after 2 s of voice, and the value is kept after 10 s, so singing high later does not move the shift. Measure again starts over.
- The measured value (the median kept after 10 s) goes into the per-PC settings (6.3), so later starts match from the first block. Only the first time do about 2 s sound at the user's own pitch before matching. Measure again clears it and measures again.
- The collecting runs every block, so it reuses its buffers and makes no garbage. The median's sort runs only while measuring (the first 10 s).

### 8.5 Trying with a recording

Voice Lab's STEP 4 tries a voice just made with a recording (Voice Lab detailed design 8.3.4; user's decision, 2026-11-08). `IVoiceTrial`, an interface Voice owns, is implemented by `VoiceTrialService`.

```text
A voice's folder (a run's output just made, or a registered voice) and a recording
  → VoiceModelLibrary.LocateFolder: checks voice.json's shape and reads the median pitch
  → VoiceLoader: loads on the thread pool (the shared models are reused)
  → VoiceWarmup: priming and warm-up
  → converts a block at a time (one per frame; the same window, joins, and speech anchor as the stream)
  → a WAV (in the temporary folder) → the screen plays it to the monitor only with IAudioPreview
```

- It runs its own `RvcStream`, apart from the stream's conversion. The microphone, its monitoring, and the voice used for the stream are untouched, and it can be heard with the microphone's Hear off.
- Pitch matching is 8.4's. When the user's pitch is not known, one conversion runs first only to measure it (stopping after 10 s of voice), then the matched one.
- Noise removal does not apply: it is part of Audio's capture (audio detailed design 8.6) and exists only on the microphone's path.
- One at a time. Cancelling while the voice loads lets it go once loaded.
- Trying on the microphone runs the stream's conversion (`VoiceService`) with the unregistered voice by its folder (`BeginTrial`; the ID is `folder:` and the folder). It loads and switches as a registered voice does, and another folder loads again. Voice and pitch changes during the trial are not saved; `EndTrial` puts back the saved voice and pitch and the on/off state from before. If the app ends mid-trial, the saved voice is unchanged. The converted voice is heard only with the microphone's Hear on.
- Measured (RTX 4070): a 7.4 s recording converted in 8.8 s, measuring included; the longest frame was 21 ms. The first run in the test copy stalled one frame for 5.5 s compiling shaders; once cached, it does not recur.

### 8.6 The Finish and the Limiter

Each voice's converted sound can be shaped (the post-processing of system design 9.9; the user's decision, 2026-11-15). The voice itself does not change.

- Four bands (`VoiceTone`, each -6 to +6 dB, 0 doing nothing): body (a low shelf at 200 Hz), clarity (a bell at 500 Hz, cut as it rises toward clear), brightness (a high shelf at 4 kHz), and air (a high shelf at 10 kHz), as the RBJ audio EQ cookbook's biquads (`ToneFilter`).
- Kept as `tone` in the voice's `model.json`; a voice without one has no finish (every voice before). Voice Lab keeps it in the run's `design.tone` and hands it to the voice on registration (Voice Lab detailed design 6.3). Setup's voice card fixes the chosen voice's finish (`IVoiceConversion.SetTone`). A trial's finish is not kept here; Voice Lab keeps it with the run or the voice.
- Stream: applied in place to the generator's block (no copy), before it is made stereo and written to the stage, with its state running on across blocks. No look-ahead, so no latency, and no allocation while processing (CLAUDE.md 23). A change of voice or finish only retunes the coefficients.
- Trying a recording: the conversion is kept and a separate file with the finish is made (`IVoiceTrial.FinishAsync`), so a change of finish needs no new conversion.
- Limiter (`PeakLimiter`): a lifted band can push a loud voice over full scale and clip it in the stream or a WAV, so it follows the finish. The ceiling is about -1 dBFS; the gain drops at once on a sample above it and comes back over 80 ms, never above what the current sample allows. No look-ahead, so no latency. Always on in the stream; on a trial's finished file.

## 9. Threading and Async

- `Start` and `Advance` run on the main thread, from `IFrameLoop`. This is Inference Engine's constraint on GPU work.
- Model files load on the thread pool. Creating the `Worker` and warming up happen on the main thread.
- Audio threads exchange audio through Audio's ring buffers, so the mix never stops.
- Measured: a frame that issues work costs 13 to 17 ms, and other frames 0.1 ms. Reducing the cost of issuing is an open task (chapter 15).

## 10. Configuration

The Voice Profile, and these values in Developer Mode. Fixed values come from `shape` in `voice.json`.

| Value | Default | Meaning |
|---|---|---|
| Block | 100 ms | Shorter lowers latency, but the work may not keep up |
| Window | 1 s (fixed) | What HuBERT and the generator see. With the user's speech before the window, the user heard no difference with 2.5 s or 5.4 s. Longer uses more GPU (decision record, 2026-11-03) |
| Crossfade | 50 ms | With 20 ms, the sound changed at every join, heard on held notes as a wobble (decision record, 2026-11-03) |
| Tail guard | 30 ms | Less lowers latency and raises the ripple at joins (decision record) |

Changing the block or window requires rebuilding from the template (Voice Lab detailed design 8.4).

## 11. Storage

As in chapter 6. `VoiceModels` is in the Data Root and is treated as the user's asset, like avatars.

Voice Lab writes the activation state, and Voice only reads it.

## 12. Error Handling and Recovery

| What happened | Behavior | Shown to the user |
|---|---|---|
| Exception during inference | Follows the failure setting | Voice conversion could not continue |
| A voice fails to load | Stays off | This voice could not be loaded |
| The microphone stopped | Waits | No sound from the microphone |
| The work fell behind | Drops old blocks | Nothing; counted in diagnostics |
| A voice's hash differs | Not loaded | The voice's files are damaged |

**The default on failure is `Mute` (the user's approval, 2026-11-01).** System design 9.13 makes it the user's setting. For someone streaming with a changed voice, their real voice going out cannot be undone, so by default it does not. It is implemented by leaving the stage on and writing nothing, which gives silence.

With `Mute`, the microphone's stage stays on for as long as the conversion is on and writes no converted voice (`VoiceService.MutesMicrophone`; 2026-11-15):

- From turning it on (also on again at start) until the voice is ready.
- When it stops on an inference exception. The stage is not turned off: off and on again would let a moment of the microphone through in between.
- When the voice cannot load, or there is no voice.

Meanwhile the microphone's audio waiting in the stage is read and dropped each frame, so it is not counted as overrun. Turning the stage on again when converting starts empties what waited there, so nothing plays late. Turning the conversion off turns the stage off and lets one's own voice through, as off is the user's choice. The settings toggle shows on all this while and can be pressed even without a voice or a GPU (setup screen 13).

## 13. Logging and Diagnostics

- State changes, the loaded voice's ID, the format version, and the backend are recorded.
- Nothing is logged per block (CLAUDE.md chapter 20). Stage times are aggregated into `IPerformanceMetrics`.
- Audio content is not recorded.
- The Diagnostics screen shows the items of system design 9.15.

## 14. Testing Strategy

| Kind | Content |
|---|---|
| EditMode | `RvcDsp`, reading and writing `voice.json` including old formats, library checks (where the shared models are, voices of another shape), when to swap, state changes |
| PlayMode | Real-time benchmark with real models, and switching voices while converting (`VV_VOICE_MODELS` names a folder of registered voices); asynchronous readback can only be checked in PlayMode |
| Native | Stage bursts, on and off |
| Manual | Listening with a real microphone |

Without models, as in CI, the benchmarks are ignored.

## 15. Performance Constraints

| Measure | Standard | Measured (RTX 4070, Editor) |
|---|---|---|
| Input to output | 200 ms (system design 15.4) | **About 270 ms, not met** |
| One block's work | Shorter than a block | 87 ms |
| Cost of a frame issuing work | To be lowered | 13 to 17 ms |
| Dropped blocks | 0 | 0 in 199 |
| Switching voices | No dropped blocks | 0 in 159. Takes over about 1.5 s after choosing. Frames meanwhile: median 4.7 ms, longest 47 ms (the frame creating the RvcStream) |

The order for lowering latency:

1. Reduce the tail guard and burst margin, checking by listening. A 10 ms tail guard did little and made held notes waver, so it was set aside
2. Make a block's work not grow with the window (for example, reuse HuBERT's earlier output). A 50 ms block can follow. Only overlapping blocks left the GPU behind (decision record)
3. Reduce issuing RMVPE's unrolled GRU, whose many layers take half of the issuing time

## 16. Directory / Namespace Structure

```text
Assets/VirtualVessel/Voice/
├─ Runtime/
│  ├─ VoiceService.cs, .Loading.cs (loading and switching voices), .Stream.cs (the real-time path)
│  ├─ VoiceLoader.cs, VoiceWarmup.cs
│  ├─ IVoiceConversion.cs, IVoiceTrial.cs, VoiceTone.cs   The screen's interfaces and their types
│  ├─ IVoiceConverter.cs   IVoiceConverter, VoiceAudio, VoiceConverters
│  ├─ Rvc/          RvcStream, RvcDsp, SpeechAnchor
│  └─ Models/       IVoiceModelRepository, VoiceModelStore, VoiceModelLibrary, VoiceModelRecord
├─ Editor/          VoiceModelImport (developers make the template)
└─ Tests/
   ├─ EditMode/
   └─ Performance/  Runs in PlayMode
```

The `VirtualVessel.Voice` asmdef references `VirtualVessel.Audio`, `VirtualVessel.Core`, `VirtualVessel.Diagnostics`, `VirtualVessel.ProjectData`, and `Unity.InferenceEngine`. Not the UI.

## 17. Stages and Open Issues

Stages:

1. The prototype in product form: `IVoiceConverter`, the voice folders, Voice Profile, the settings screen
2. Sync with the video (8.3)
3. Lowering latency (chapter 15)
4. Post-processing (system design 9.9)

Open issues:

- What to do on failure (`onFailure`; 6.2, chapter 12) is built (2026-11-15). No row on the screen chooses `PassThrough` yet; only the Voice Profile file does. `Mute` after an inference exception is not checked on hardware (the tests go as far as turning the stage on and off).
- Correcting clock drift between the microphone and the mix. The prototype does not. One idea is adding or removing a few samples per block.
- How the settings are shown (the user's request, 2026-11-03). Simple to use, with the detailed settings such as the window kept. There is no choice by what comes first (Lighter GPU, Smoothness): the 1 s window was the best in sound and on the GPU (user decision, 2026-11-03). No names by use such as "singing": they invite expectations about songs and questions of rights. What the user hears of themselves (the converted voice, the original voice, or nothing) is a separate setting. The converted voice comes 0.38 s late, which makes keeping rhythm hard when singing. The screen is designed in setup screen chapter 13 (the mock-up waits for the user's review).
- Slow GPUs. Voice conversion cannot be turned on only when there is no usable GPU (user decision, 2026-11-03; setup screen 13.3). There is no minimum GPU. There is no required performance yet, and only the RTX 4070 has been measured.
- GPU contention with the stream video has not been measured.
