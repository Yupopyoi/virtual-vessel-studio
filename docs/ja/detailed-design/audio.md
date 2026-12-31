# Audio詳細設計

## 1. 目的

Audio Moduleは、配信の映像とともに出す音を集め、録画と後の配信のため、また利用者自身のモニターのために混ぜる（方式設計9.2〜9.4、10.8、10.9）。

音の元と処理は、これから増えていく：マイクのリアルタイムのボイスチェンジ（RVC）、BGM、効果音（SE）（利用者の指摘、2026-10-27）。そのため、Moduleは**音の元**と、そのそれぞれが通る**処理の段**と、送り先の**バス**で組み立てる。新しい種類の音は、新しい音の元か処理の段として足し、混ぜ合わせ、バス、エンコーダーは変えない（方式設計9.3）。

最初の版は、音の元を2つとする：マイクとゲームの音声（どちらも音声入力の機器。キャプチャーボードの音声は入力の機器として見える）。それぞれの音量とミュート、配信用のバスを作る（利用者の決定、2026-10-27）。残りは17章の段階で加える。

この設計に含めないもの：仮想マイク（方式設計9.4）。

## 2. 責務

| 責務 | 担当 |
|---|---|
| 音声の機器の一覧、入力の機器からの取り込み、モニターの機器への再生 | Audio、ネイティブの`VirtualVessel.Audio.Native`（WASAPI） |
| 音の元、処理の段、バス、混ぜ合わせ、メーターの値、音の元どうしの時刻合わせ | Audio（ネイティブのエンジン、マネージドの操作） |
| Unityの中で動く処理の段（Inference EngineでのRVC等） | Voice（`VoiceService`、開発者向けの試作）。マネージドの処理の段の受け渡し口`IAudioStage`を通す（8.3） |
| 音の元、機器、音量、送りの量の保存 | Audio（ProjectのAudio Profile） |
| 配信用のバスのエンコード | Video（録画詳細設計） |
| AudioのCardとメーター | UI |

## 3. Moduleの境界

- エンジンはネイティブのコードで動く：取り込み、ネイティブの処理の段（音量、ミュート、リミッター、後でEQ）、混ぜ合わせ、バス。マネージドのコードは、音の元を足し引きし、処理の段と送りの量を設定し、レベルを1秒に数回読む。
- Unityの中で動かす必要がある処理の段（Inference EngineでのRVC、方式設計9.5）は、ネイティブへは移さない。マネージドの処理の段の受け渡し口（8.3）を通して、音の元の音声をエンジンから読み、結果を書き戻す。遅れの量を申告し、混ぜ合わせはほかの音の元をそれに合わせる（8.4）。
- ほかのModuleに見えるのは、`IAudioService`、処理の段の受け渡し口`IAudioStage`、配信用の音声の読み出し口（5.3）、BGMとSEの再生（[BGM・SE詳細設計](bgm-se.md)）だけで、WASAPIの型は見せない。
- Captureのキャプチャーボードの取り込みは映像だけのままとし、その音声の機器はここで「ゲームの音声」の元として選ぶ（方式設計10.21：取り込んだ音声はAudioを通す）。このPCのゲームも同じで、Captureはそのウィンドウを取り込み、音はゲームの音声の元が、そのプログラムから取る（8.7）。
- Voice（RVC）がAudioに依存し、その逆はない。

## 4. 主なClassとInterface

| Class | 種類 | 役割 |
|---|---|---|
| `IAudioService` | Interface | 音の元、機器、バス、配信用の音声の読み出し口（5章） |
| `IAudioSource` | Interface | 1つの音の元：状態、音量、ミュート、送りの量、レベル、処理の段 |
| `AudioSourceRole` | Enum | 音の元の用途：`Microphone`、`GameAudio`、`Music`、`SoundEffect` |
| `IAudioMonitor` | Interface | 利用者が聞くモニターのバス：出力の機器、音量、ミュート、レベル |
| `IAudioStage` | Interface | Unityの中で動く処理の段の受け渡し口。マイクの音を読み、処理した音を書き戻す（8.3）。`AudioService.MicrophoneStage`で得る |
| `AudioStreamTap` | Struct | 配信用のバスの読み出し口（5.3）。Videoへ素朴な値で渡す |
| `IAudioPreview` | Interface | ユーザーだけに聞かせる再生（5.5） |
| `AudioFile` | Static Class | 音声ファイルの読み込み（5.4） |
| `AudioClipLibrary`、`BgmPlayer`、`SoundEffectPlayer` | Class | BGMとSEのファイルと再生（[BGM・SE詳細設計](bgm-se.md)） |
| `AudioService` | Class | Application Service：Profileから音の元を作り、機器を開き、問題を知らせる |
| `AudioSettings` | Class | Audio Profile（10章） |
| `NativeAudioEngine` | Class | `VirtualVessel.Audio.Native`を包む |
| `VirtualVessel.Audio.Native` | ネイティブのDLL | 取り込み、ネイティブの処理の段、混ぜ合わせ、バス、リングバッファー、配信用の音声の読み出し口、BGMとSEの再生 |

バスは、ネイティブの定数（`VV_AUDIO_BUS_STREAM`、`VV_AUDIO_BUS_MONITOR`）で表し、マネージドの型にはしていない。

## 5. 公開API

```csharp
public interface IAudioService
{
    IReadOnlyList<IAudioSource> Sources { get; }                          // マイク、ゲームの音声、BGM、SEの順
    IReadOnlyObservable<IReadOnlyList<AudioDevice>> InputDevices { get; } // ID、名前、Windowsの既定か
    IReadOnlyObservable<IReadOnlyList<AudioDevice>> OutputDevices { get; } // モニターの出力先
    IAudioMonitor Monitor { get; }                      // 利用者が聞く音（5.2）
    void RefreshDevices();
    TimeSpan StreamLatency { get; }                     // 配信用のバスがどれだけ遅れているか（8.4）
    IReadOnlyObservable<TimeSpan> StreamDelay { get; }  // 録画と配信へ音を遅らせて渡す量（8.5）
    void SetStreamDelay(TimeSpan delay);
    IReadOnlyObservable<BgmMixOptions> BgmMix { get; }  // BGMのダッキングとクロスフェード（BGM・SE詳細設計5章）
    void SetBgmMix(BgmMixOptions options);
    IReadOnlyObservable<bool> Ducking { get; }          // 今BGMを声の下に下げているか
    AudioStreamTap RecordingTap { get; }                // 録画のエンコーダー用（5.3）。Contextと関数のポインター
    AudioStreamTap StreamingTap { get; }                // 配信のエンコーダー用。録画とは別の位置を持つ
}

public interface IAudioSource
{
    string Id { get; }
    AudioSourceRole Role { get; }
    IReadOnlyObservable<AudioSourceState> State { get; } // Off、Starting、Running、Unavailable、Error
    IReadOnlyObservable<AudioProblem> Problem { get; }   // None、InUse、AccessDenied、Failed
    IReadOnlyObservable<AudioSourceOptions> Options { get; } // 機器、音量（-60〜+12dB）、ミュート、配信用のバスとモニターのバスへの送り（-infはなし）
    void SetOptions(AudioSourceOptions options);        // すぐに反映し、Profileに保存する
    float PeakDb { get; }                               // 直近0.1秒の最大。音量の後、ミュートの前。メーター用
}

public interface IAudioMonitor
{
    IReadOnlyObservable<AudioSourceState> State { get; }
    IReadOnlyObservable<AudioProblem> Problem { get; }
    IReadOnlyObservable<AudioMonitorOptions> Options { get; } // 出力の機器、音量、ミュート。配信とは別に持つ
    void SetOptions(AudioMonitorOptions options);
    float PeakDb { get; }
}
```

- 選んだ値は、Trackingや録画と同じく`Options`と`SetOptions`でまとめて扱う。設定画面とライブ画面のどちらで変えても、両方に反映される。
- 音の元は、マイク、ゲームの音声、BGM、SEの4つを最初から持つ。音の元を足し引きするAPIはなく、2本目のマイクのように要るようになったときに加える。
- マネージドの処理の段は、`AudioService.MicrophoneStage`（`IAudioStage`）で受け取る。Applicationが組み立てのときにVoiceへ渡す。
- `IAudioEngine`は、`AudioService`とネイティブのエンジン（`NativeAudioEngine`）の間に置く。Testでは偽物に替え、機器とPluginなしで`AudioService`を確かめる。

### 5.2 音の元、処理の段、バス

```text
マイク       ─ 取り込み ─▶ [RVC（マネージド、試作）] ─▶ 音量／ミュート ─┬─▶ 配信用のバス ─▶ リミッター ─▶ 読み出し口 ─▶ エンコーダー
ゲームの音声 ─ 取り込み ───────────────────────────▶ 音量／ミュート ─┼─▶ モニターのバス ─▶ リミッター ─▶ モニターの音量 ─▶ 出力の機器
BGM／SE     ─ クリップの再生 ─────────────────────▶ 音量／ミュート ─┘
```

- 音の元ごとの送りの量で、それぞれのバスに何が届くかを決める。マイクは配信用だけ、BGMは両方、ゲームの音声はモニターにも、のようにできる。
- 既定：マイクは配信用だけ。ゲームの音声は両方。BGMとSEは両方。自分の声は、返ってくると話しにくく、スピーカーならマイクへ回り込むので、既定では聞かない。
- 音の元のミュートは、配信とモニターの両方を止める。
- モニターは配信用のバスとは別の音量、ミュート、リミッターを持つ（方式設計9.4）。

### 5.3 配信用の音声の読み出し口

```c
typedef struct vv_audio_stream_tap
{
    void* context;
    // 配信用のバスのステレオfloatのFrameを、until_qpcより後にならない範囲で最大framesだけ写し、
    // その数を返す。最初のFrameのQPCをfirst_qpcに書く。
    int32_t (*read)(void* context, float* out, int32_t frames, int64_t until_qpc, int64_t* first_qpc);
} vv_audio_stream_tap;
```

- マネージドのコードは`vv_audio_get_stream_tap`でこれを受け取り、素朴な値としてエンコーダーへ渡す。Videoは音声のDLLにリンクしない。録画と配信は、バス上の位置を別々に持つ読み出し口をそれぞれ使う（`VV_AUDIO_READER_*`、API version 3）。
- 読むのは一度に1つ（録画。配信は、エンコードした同じ音声を共有する）。

### 5.4 音声ファイルの読み込み

```c
// 音声ファイル全体をMedia Foundationでデコードし、ファイルのままのレートのモノラルfloatにする。
int32_t vv_audio_decode_file(const wchar_t* path, vv_audio_clip** clip, int32_t* rate, int64_t* count, int32_t* error);
int32_t vv_audio_clip_read(const vv_audio_clip* clip, float* samples, int64_t capacity);
void vv_audio_clip_free(vv_audio_clip* clip);
```

- M4A（AAC）、MP3、WAVなど、Windowsがデコードできる形式を読む（API version 8）。デコーダーはWindowsのものを使い、プラグインはコーデックを持たない（方式設計：Windows標準の機能を基本とする）。
- エンジンは要らず、どのスレッドからでも呼べる。マネージドでは静的な`AudioFile.ReadMono`を、メインスレッドの外から呼ぶ。読めないときは`InvalidDataException`、プラグインがないか古いときは`AudioEngineException`。
- 長さは`VV_AUDIO_MAX_FILE_SECONDS`（600秒）まで。誤って長いファイルを選んでも、メモリーを使い切らないためである。
- Media Foundationは遅延読み込みにする。Media FoundationのないWindows（NエディションでMedia Feature Packがないとき）でもエンジンは動き、ファイルの読み込みだけが`VV_AUDIO_UNREADABLE`になる。
- 診断画面の声の変換（試作）の「音声ファイルを流す」（スマートフォンで録ったM4Aなど）に使っていたが、そのCardは削除した（利用者の要望、2026-12-30）。Voiceの`PlayFileAsync`は、画面なしで残っている。WAVはそこではVoiceの`WavFile`が読み、プラグインを通さない。BGMとSEのファイルの長さを調べるのにも使う（`AudioFile.Probe`）。

### 5.5 ユーザーだけに聞かせる再生

```c
// モノラルのサンプルをモニター用のバスだけに流す。配信には流さない。流すと前のものと入れ替わり、終わりで止まる。
int32_t vv_audio_preview_play(vv_audio_engine* engine, const float* samples, int64_t count, int32_t rate);
int32_t vv_audio_preview_stop(vv_audio_engine* engine);
int32_t vv_audio_preview_position(vv_audio_engine* engine, int64_t* played, int64_t* length);
```

```csharp
public interface IAudioPreview
{
    Task<bool> PlayAsync(string path);   // ファイルはメインスレッドの外で読む。読めないか流せないときはfalse
    void Stop();
    float? Progress { get; }             // 0から1。流していないときはnull
}
```

- Voice Labの候補や声色の試聴のように、ユーザーだけが聞く音に使う（方式設計14.14、14.15）。配信中でも、配信と録画には入らない。
- モニター用のバスのリミッターの前で混ぜる。モニターの音量とミュートが効く（API version 9）。
- 一度に1つ。別のものを流すと入れ替わる。サンプルはエンジンのレートに変換し、エンジンのロックの外でコピーする。ロックを取るのは入れ替えだけなので、オーディオスレッドはコピーを待たない。
- `IAudioPreview`は`AudioService`が実装し、ファイルを`AudioFile.ReadMono`（5.4）で読む。プラグインがないときはfalseを返す。

## 6. Data Model

- 内部の形式：48kHz、32bit float、ステレオ。モノラルの音の元は両方のチャンネルに写す。
- 時刻：ブロックごとに最初のサンプルのQPCを持つ。映像のFrameと同じ時計である（録画詳細設計8.1）。機器ではWASAPIがパケットごとにQPCを渡し、クリップの再生では再生した時刻を付ける。

## 7. 状態とライフサイクル

- `AudioService`は、Loggingの後、Videoの録画の前に始まる。Profileの音の元を作り、その機器を開く。機器がなければ`Unavailable`とし、音の元のスレッドが1秒ごとに開き直す。Windowsの機器の通知は使わない。1秒の遅れで足り、通知のCOMのコールバックとスレッドの扱いがなくて済むためである。
- 機器のない音の元は`Off`とする。バスには、ほかの音の元か、無音が流れる。
- 音の元は動いている間に足し引きでき、混ぜ合わせは次のブロックからそれを使う。
- 終了時に、エンジンのスレッドを止め、機器を手放す。

## 8. 主な流れ

### 8.1 1つのブロック

1. 機器の音の元ごとの取り込みのスレッド（WASAPIの共有モード、イベント駆動、10ms）が、QPCの付いたパケットを受け取り、48kHz floatステレオに変換し（`AUTOCONVERTPCM`）、音の元の入力のリングバッファーに書く。
2. 混ぜ合わせのスレッドが10msごとに、音の元ごとに同じ時刻のブロック（処理の段の後）を取り、音量、ミュート、送りの量をかけて、バスへ足す。
3. それぞれのバスのピークを−1dBFSに抑え、リングバッファーに書く：配信用のバスは読み出し口へ、モニターのバスは出力の機器へ。モニターの出力のスレッド（WASAPIの共有モード、イベント駆動）がそれを再生する。
4. エンコーダーが、読み出し口（5.3）を通して配信用のバスを読む。

### 8.2 時計

機器はそれぞれ別の時計で動く。そのずれ（1秒に数サンプル）は、音の元の入力とモニターの出力でときどき1サンプルを捨てるか繰り返して吸収し、どのリングバッファーもあふれたり空になったりしないようにする（`FillTracker`）。

### 8.3 Unityの中で動く処理の段（RVC）

- マネージドの処理の段（`IAudioStage`）は、`SetEnabled`で音の元の取り込みを自分へ回し、前に読んでから溜まったステレオのFrameを`Read`で読み、処理した音を`Write`で書き戻す。エンジンは、音の元の入力のリングバッファーをそれに渡し、出力を別のリングバッファーから受け取る。どちらも48kHz floatである。遅れの量やブロックの大きさは申告せず、遅れはエンジンが測る（下記の`vv_audio_get_stage_delay`）。
- 処理の段の仕事（RVCではGPUでのInference Engine）は、Unityの中で自分の予定で動く。エンジンはブロックを出し入れするだけなので、遅い処理の段が混ぜ合わせを止めることはない。出力が遅れたときは、その音の元を無音にして数える。
- 処理の段を外すと、音の元はそのまま通しに戻る。機器は開き直さない（方式設計9.3、9.8）。
- `vv_audio_get_stage_delay`（API 7）は、処理の段の音がマイクからモニターまでの間で待つ時間を返す。リングバッファー（処理の段の入力と出力、モニター）と出力の機器のバッファーは、平均の量を約0.5秒の移動平均で持つ。リトルの法則により、平均の量がそこでの平均の待ち時間になる。機器自身の遅れはWindowsの報告値（`GetStreamLatency`）である。USBやBluetooth、変換器の遅れは含まない。

試作の結果は[決定記録](../decisions/voice-conversion.md)にある。`vv_audio_set_stage`が音の元の取り込みを処理の段へ回し、`vv_audio_stage_read`と`vv_audio_stage_write`で出し入れする。

### 8.4 音の元どうしの時刻合わせ

- 音の元の遅れは、その処理の段の遅れの合計とする（音量とミュートは0）。混ぜ合わせは、ほかの音の元を最も大きい遅れに合わせて遅らせる。変換した声とゲームの音声がずれないようにするためである。
- `StreamLatency`がその量を示す。Videoは、エンコードの前に配信の映像を同じだけ遅らせ、口の動きと声を合わせる（方式設計10.9）。RVCがなければ30ms（音の元が鳴り始める前に溜める20msと、機器の周期約10ms）で、映像は遅らせない。
- **未実装**（2026-12-11時点）：`StreamLatency`は30msの固定値で、混ぜ合わせはほかの音の元を処理の段に合わせて遅らせない。声の変換（開発者向けの試作）をオンにすると、変換した声は、ゲームの音声と映像より処理の段の遅れ（約270ms）だけ遅れて配信用のバスに入る。声の変換を利用者に出す前に作る（17章の段階3）。
- 配信用のバスの時刻は、最初のブロックからのサンプル数で決まる。混ぜ合わせのスレッドは、起きた時刻ではなく、QPCの時計で何ブロック目が済んでいるべきかで混ぜるため、起きるのが遅れても時刻はずれない。

### 8.5 アバターに合わせて配信の音を遅らせる

- アバターの動きは声より遅れる。カメラ、推定、揺れを抑える平滑化に時間がかかるためである（Tracking詳細設計8章）。利用者が手を叩いた録画では、アバターの手は音より少なくとも0.2秒遅れて現れた（2026-10-29）。
- そこで、録画と配信は、利用者が決めた遅延（0〜1000ms、既定は利用者の決定で300ms）だけ遅れて配信用のバスを受け取る。読み出し口は、各Frameをその分遅れて聞こえたものとして渡す（`vv_audio_set_stream_delay`）。利用者自身が聞く音（モニターのバス）は遅らせない。
- この遅延は`StreamLatency`に含めない。`StreamLatency`は処理の遅れで、Videoはその分映像を保つ（8.4）。こちらは逆向きである。
- 録画中に変えると、バスの時刻が跳ぶ。エンコーダーは、隙間を無音で埋めるか、重なりを書かない（録画詳細設計8.1）。
- アバターの遅れを測って自動で設定することは、未解決の課題とする（#100）。

### 8.6 ノイズ除去

- マイクの声から、話していない間のキーボードやマウスなどの音を抑える（RNNoise。決定記録2026-11-01）。声の変換を使わずに地声で配信する人にも要るので、声の変換の前の処理（方式設計9.3）として、取り込みの中で動かす（利用者の決定、2026-11-11）。それまではVoiceが変換の前に呼んでいたため、変換がオフのときは効かなかった。
- 取り込みのスレッドが、機器から受け取ったFrameを10 msごとにまとめてモノラルにし、ノイズを除いてから、混ぜ合わせか処理の段の入力へ渡す（`vv_audio_set_denoise`、API version 10）。機器の1回の量が10 msでなくても、余りは次に回す。モノラルにするのは、声のための処理で、RNNoiseがモノラルを扱うためである。
- 遅れは約20〜30 ms（RNNoiseの20 msと、10 msにまとめる間の待ち）。処理の段の遅れ（`vv_audio_get_stage_delay`）には含めない。配信の音声の遅延（8.5）の300 msに比べて小さいためである。
- 既定はマイクでオン、ほかの音の元にはない（利用者の決定、2026-11-11）。ゲームの音声は声ではなく、RNNoiseは音楽や効果音を雑音として削るためである。
- RNNoiseの状態は、初めてオンにしたときに、エンジンのLockの中で作る。取り込みのスレッドはAllocationをしない（9章）。オフにすると、10 msにまとめるのを待っていたFrameをそのまま渡す。
- 声の変換が音声ファイルをマイクの代わりに流すとき（診断画面）は、マイクの設定がオンなら、Voiceがファイルに同じノイズ除去をかける（`IAudioStage.Denoises`、`Denoise`）。マイクと同じ聞こえ方にするためである。

### 8.7 プログラムの音（このPCのゲーム）

- このPCのゲームの音は、Windowsのプロセスのループバック（Windows 11。`ActivateAudioInterfaceAsync`と`VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK`）で、そのプログラムだけから取る。ブラウザや通知など、PCが鳴らすほかの音は入らない。映像としてゲームのウィンドウと一緒に使う（Capture詳細設計8.6。利用者の要望、2026-10-31。2026-11-20に実装）。
- 新しい種類の音の元にはしない。ゲームの音声の機器IDを、`app:`とプログラムのファイル名、例えば`app:game.exe`とする（`AudioApplication`、API version 12）。機器を開くところ（`OpenSharedClient`）で、機器の代わりにプログラムの音を、共有モードの48kHz float ステレオ、イベントで起こす形で開く。取り込みのスレッド、混ぜ合わせ、送りは機器と同じになる。
- 取るプロセスは、Captureが選ぶのと同じく、プログラムのいちばん大きいウィンドウを出しているプロセスとし、それを起動した同じファイル名のプロセスへさかのぼる。ウィンドウがなければ、そのファイル名のうち、同じ名前のプロセスから起動されていない最初のものとする。それが起動したプロセスも含める（`PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE`）ので、ゲームの補助のプロセスや、ブラウザがページの音を鳴らす補助のプロセスの音も入る。
- プログラムが動いていなければ`Unavailable`とし、抜いた機器と同じく、スレッドが1秒ごとに開き直す。ループバックは、プログラムが終わっても失敗せず無音になるだけなので、スレッドはプロセスの終了も待ち、終わったら取り込みを終える。
- ゲームの音はPCからすでに利用者に聞こえているので、モニターにも送ると二重に聞こえる。セットアップ画面でウィンドウを選ぶと、ゲームの音声のモニターへの送りをなしにし、キャプチャーボードに戻すと送りを戻す（セットアップ画面3章）。

## 9. Thread

- 機器の音の元ごとに1つの取り込みのスレッド、1つのモニターの出力のスレッドと、1つの混ぜ合わせのスレッド。ネイティブで、標準より高い優先度（MMCSSの「Audio」）。Allocation、待つ間のLock、ログの記録はせず、数を数えるだけとする。
- マネージドの処理の段はUnityの中で動き、これらのスレッドでは動かさない（8.3）。ノイズ除去（8.6）はネイティブで、取り込みのスレッドで動く。1つの10 msのFrameに約0.3 ms（決定記録2026-11-01の、100 msのブロックで中央値3.2 ms）。
- マネージドは、メインスレッドから100msごとにレベルと状態を読む。

## 10. 設定

`Profiles/Audio/<id>.json`。ProjectのAudio Profile（Project Data詳細設計6章、方式設計6.3）：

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

- 音の元は一覧なので、BGM、SE、2本目のマイクも形式を変えずに足せる。知らない用途の音の元は残し、鳴らさない。ファイルの最上位の知らない項目は残す（CLAUDE.md 25章）。音の元の中の知らない項目は、今は残らない。
- JSONは-infを書けないため、送りの-120dB以下を「なし」とする。
- `streamDelayMs`（8.5）は、Schema version 1のまま手順なしで加えた。ない古いファイルは300として読む。
- 音の元の`denoise`（8.6）も、Schema version 1のまま手順なしで加えた。ない古いファイルは、マイクをオン、ほかをオフとして読む。
- `monitor`と送りの`monitor`も、Schema version 1のまま手順なしで加えた。`monitor`がないファイルはWindowsの既定の出力の機器で始め、送りがない音の元はゲームの音声だけを聞く。`deviceId`がnullなら、利用者が「なし」を選んだので既定に戻さない。
- BGMの混ぜ方（ダッキング、クロスフェード）は、最上位の`bgm`に持つ（[BGM・SE詳細設計](bgm-se.md) 6.2）。
- BGMとSEの音の元（`music`、`soundEffect`）は機器を持たない。ないファイルには既定の値で加える（[BGM・SE詳細設計](bgm-se.md)6.2）。
- マイクは、初めて使うときにWindowsの既定の入力の機器とする。ゲームの音声には既定がない（キャプチャーボードを選ぶ必要がある）。
- `deviceId`が`app:`とプログラムのファイル名なら、そのプログラムの音である（8.7）。Schema version 1のまま手順なしで加えた。古い版のアプリは、その機器が見つからず、音の元を`Unavailable`のままにする。
- `deviceName`は、機器を最後に見たときの名前である。Windowsは、ドライバーの更新などで機器に新しいIDを付けることがある。保存した`deviceId`の機器がなく、同じ名前の機器が1つだけあるときは、起動時と機器の一覧を読み直したときに、その機器へ移って保存し直す（`AudioSettings.FollowDevices`）。同じ名前の機器が2つ以上あるときは、どちらか分からないので移らず、利用者が選ぶ。Schema version 1のまま手順なしで加えた。ない古いファイルは、名前で探さない（次に機器が見えたときに名前を記録する）。
- `ProfileKind`に`Audio`を加える。

## 11. 保存

設定だけ（10章）。このModuleは音声を保存しない。録画はVideoが書く。BGMとSEのクリップのファイルは、Data Rootの`Audio/BGM`と`Audio/SE`に取り込む（方式設計6.10）。

## 12. エラーと回復

- 機器を抜いた：`Unavailable`。その部分は無音になり、挿し直すと開き直す。モニターの出力の機器も同じである。配信と録画の音は止まらない。
- 機器をほかのアプリが占有している：`Error`と「ほかのアプリがこの機器を使っています」。
- Windowsのプライバシーの設定でマイクが許可されていない：`Error`と「Windowsの設定 > プライバシーでマイクへのアクセスを許可してください」、そのページを開くButton。
- マネージドの処理の段が失敗した、遅れた：その音の元は無音になり（数える）、通しに戻せる（方式設計9.13）。
- Audioの失敗は、映像も録画も止めない。録画は`AudioUnavailable`を示す。

## 13. ログと診断

- 開いた機器（名前、形式）、なくなった機器、また見つかった機器、足した・外した音の元、処理の段の遅れ、問題を記録する。ブロックごとの記録はしない。
- 計測：音の元ごとの`Audio/<用途>.Overruns`、`Underruns`、`DriftCorrections`（用途は`Microphone`、`GameAudio`）、モニターの`Audio/Monitor.Underruns`、`DriftCorrections`。処理の段の遅れと間に合わなかったブロックは、Voiceが`Voice/Delay.*`と`Voice/DroppedBlocks`で数える（Voice詳細設計）。`StreamLatency`は起動時にログに書く。
- 機器は名前でログに書き、IDは書かない。
- 音声そのものは、ログにも診断にも書かない（CLAUDE.md 20章）。

## 14. Testの方針

| 種類 | 対象 |
|---|---|
| ネイティブ（ctest） | 合成の信号での混ぜ合わせ：音量、ミュート、送りの量、ピークの抑制、ずれの補正、リングバッファー、読み出し口の時刻、処理の段の出し入れ、ノイズ除去、モニターのバス（別の送りと音量、遅らせないこと）、ユーザーだけに聞かせる再生。音声ファイル：書き出したWAVのレートとモノラルへの混ぜ合わせ、ないファイル。BGMとSEの再生（`player_tests`） |
| EditMode | 偽のエンジンでの`AudioService`：Profileからの音の元、足し引き、機器の消失と復帰、設定と移行。`AudioFile`（プラグインがなければ飛ばす） |
| Native（このPC） | プログラムの音：テストを別の名前に写したものがトーンを鳴らし、`app:`とその名前の音の元が動いてそれを聞くこと（約-6dB）、プログラムが終わると`Unavailable`になること。プログラムのIDとプロセスの選び方（純粋） |
| 実機（手動） | 実際のマイクとキャプチャーボード：レベル、抜き差し、録画の同期（録画詳細設計14章） |

## 15. 性能

- 機器から配信用のバスまでの遅れ：約20〜30ms（10msの周期2つと混ぜ合わせ）に、処理の段それぞれの遅れが加わる。
- 機器からモニターの出力までの遅れの目標：約60ms（取り込みと混ぜ合わせの30msに、モニターの溜め20msと出力の機器の周期約10ms）。キャプチャーボード自身の遅れは別に加わる。
- CPU：機器の音の元2つで、1コアの1%を十分に下回る。

## 16. Folder / Namespace

```text
native/audio/include/vv_audio.h        公開のC API（version 13：BGMのクロスフェードとダッキング。BGM・SE詳細設計）
native/audio/src/                      mixer（混ぜ合わせ、バス、読み出し口。スレッドも機器も持たない）、frame_ring、fill_tracker（2つの時計の間の溜まり）、
                                       dsp（音量、リミッター）、device_loop（機器のスレッド、WASAPIの共有モード）、device_source（取り込み）、
                                       device_output（モニターの再生）、application_loopback（プログラムの音、8.7）、audio_file（Media Foundationでのファイルの読み込み）、
                                       denoiser（ノイズ除去、8.6）、clip_source、clip_convert、bgm_deck、bgm_crossfade、sound_effects（BGMとSE）、exports（エンジンと混ぜ合わせのスレッド）
native/audio/tests/                    audio_tests（合成の信号での混ぜ合わせ、ずれ、時刻。このPCの機器はCIでは飛ばす）、player_tests（BGMとSE）
Audio/Runtime/                         IAudioService（IAudioSource、IAudioMonitor、IAudioStage）、AudioService、AudioSettings、NativeAudioEngine（IAudioEngine）、
                                       AudioApplication、AudioFile、IAudioPreview、BgmMixOptions
Audio/Runtime/Clips/                   IAudioClipLibrary、AudioClipLibrary、BuiltInAudioClips
Audio/Runtime/Playback/                IBgmPlayer、BgmPlayer、SoundEffectPlayer、IAudioPlayerEngine
Audio/Tests/EditMode/
UI/Runtime/Screens/                    AudioCard、AudioMixerRow、GameAudioRow（設定画面）、AudioStrip（ライブ画面）、AudioClipCard、AudioPlayersPanel（BGMとSE）
```

新しいModule `VirtualVessel.Audio`（方式設計2.4）。UIがAudioを参照する（CaptureやTrackingと同じ向き）。DLLは`tools/native/build-audio.ps1`で`Audio/Plugins/x86_64`に作り、Gitには入れない。リリースのビルドとCIでも作る。

## 17. 段階

1. マイクとゲームの音声、音量とミュート、配信用のバス、レベル、設定（この版）。
2. モニターのバス：ゲームの音声とBGMとSEを、利用者のヘッドホンへ。送りの量は別に持つ（方式設計9.4）。完了。
3. ボイスチェンジを、マイクのマネージドの処理の段として加え（8.3）、配信の映像をそれに合わせて遅らせる（8.4）。処理の段は作った（開発者向けの試作）。ほかの音の元と映像を合わせて遅らせることは、まだである。
4. BGMとSEのクリップの再生。ファイルはData Rootに置く。詳細は[BGM・SE詳細設計](bgm-se.md)。完了。

キャプチャーボードなしで同じPCのゲームの音を取ること（アプリの音声のループバック。利用者の要望、2026-10-31）は、2026-11-20に作った（8.7）。新しい種類の音の元ではなく、ゲームの音声の元の機器として足したので、混ぜ合わせと設定はそのままになった。PCがすでに鳴らしているので、モニターへの送りはなしとする。

## 18. UI

設定画面の「音声」のページのCard。ミキサーの形で、音の元とモニターを1行ずつ、同じ列に並べる（利用者の決定、2026-10-31。音の元ごとに行をまとめると15行になり、BGMとSEでさらに増えるため）：

| 列 | 内容 |
|---|---|
| 音の元 | 名前と、その状態のStatus Chip（形と文字。ミュート中は警告の形の「ミュート中」） |
| デバイス | Select（先頭に「なし」）。選んだ機器が抜かれているときは「接続されていないデバイス」として残す。ゲームの音声は無効にして機器の名前だけを見せる（下記） |
| 音量 | Slider、-60〜+12dB、1dB刻み |
| 聞く | Toggle。モニターのバスへの送りを切り替える。量の調整は、必要になったときに加える |
| ノイズ除去 | Toggle（8.6）。マイクの行だけ。ほかの行は空ける |
| ミュート | Toggle |
| レベル | Level Meter（components 3.5）。-60dB（空）〜0dB（満） |

行の下に、取り込みと同じく、何が起きたかと対処を出す。Windowsがマイクへのアクセスを許可していないときは、「マイクのプライバシー設定を開く」Button（`ms-settings:privacy-microphone`）。「聞く」と「ノイズ除去」の説明は、列の見出しの後のHelp Hint（components 3.28）に置く。表の下に、配信・録画の音声の遅延（Slider、0〜1000ms、10ms刻み。8.5）を置く。

- Cardを表示している間、機器を5秒ごとに数え直し、つないだ機器が選べるようになる。
- ゲームの音声のデバイスは、ゲーム画面の映像の取り込みのCardで選ぶ（`GameAudioRow`）。そのCardがないときだけ、音声のCardで選ぶ。映像と音声は同じキャプチャーボードから来るので、映像の機器を選ぶ場所で一緒に決められるようにする（利用者の要望、2026-10-31）。映像の機器を選ぶと、その名前を含む入力の機器を選ぶ（空白や記号、大文字小文字は見ない）。Windowsは、キャプチャーボードの音声に「デジタル オーディオ インターフェイス (MiraBox Capture)」のように機器の名前を付けるためである。ゲームのウィンドウを選ぶと、それまでの機器に関わらず、そのプログラムの音を選び（`window:game.exe`なら`app:game.exe`、8.7）、「game.exe の音」と表示して一覧にも出し、モニターへは送らない。音声の機器が未選択か、前の映像の機器に対応していたときだけ変え、利用者が別に選んだ機器は残す。ウィンドウの音は、ウィンドウを外すと残さない。CaptureとAudioを直接つながないよう、この対応づけはUIが持つ。
- 音の元の後に「モニター」の行を置く：出力先のSelect（先頭に「なし」）、音量、ミュート、レベル。状態は音の元と同じく示す。
- ライブ画面では、録画の操作の下に、音の元ごとのミュートのIconButton（ミュート中は斜線のマイク）、名前の付いた音量のSlider、その下に小さなメーターを置き、録画中に音が入っていることが分かるようにする（`live.md`）。最後にモニターの行を同じ形で置く。ゲームの音声の行は、音を取り込んでいる間だけ出す。
