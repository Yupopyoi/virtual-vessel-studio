# Voice詳細設計

## 1. 目的

Voice Moduleは、マイクの声を登録済みの声へリアルタイムに変換する。配信中はPythonを使わず、Unityの中で完結する（方式設計9.1、9.5）。

試作の測定と経緯は[決定記録](../decisions/voice-conversion.md)にある。本書は製品としての形を定める。

この設計に含めないもの：声を作ること（[Voice Lab詳細設計](voice-lab.md)）、仮想マイク（方式設計9.4）、変換後のEQなどの後処理（方式設計9.9、後の段階）。

## 2. 責務

| 責務 | 担当 |
|---|---|
| マイクの取り込み、混ぜ合わせ、モニター、配信用のバス | Audio |
| 処理の段の出し入れ（`IAudioStage`） | Audio |
| ブロックの受け渡し、変換のオンとオフ、失敗時の扱い | Voice（`VoiceService`） |
| 変換の処理（DSP、モデルの実行） | Voice（`IVoiceConverter`。RVCは`RvcStream`） |
| 登録済みの声の記録（追加、一覧、名前の変更、削除） | Voice（`IVoiceModelRepository`） |
| 登録済みの声の検証、読み込み | Voice（`VoiceModelLibrary`） |
| 声の選択、音の高さ、失敗時の扱いの保存 | ProjectData（Voice Profile） |
| 声の作成、登録する声を渡すこと | VoiceLab |
| 声の選択と状態の表示 | UI |

## 3. Moduleの境界

- `VirtualVessel.Voice`は`VirtualVessel.Audio`の`IAudioStage`だけを使う。ネイティブの音声プラグインを直接呼ばない。
- UIは`IVoiceConversion`（Voiceが持つInterface。方式設計2.5）だけを見る。RVC、モデル、Inference Engineの型はUIへ出さない。
- Inference Engineの型は、RVCの実装（`RvcStream`と、それを作る`VoiceLoader`）の中に閉じる（方式設計9.12）。上位（`VoiceService`、`VoiceWarmup`、`VoiceTrialService`）は`IVoiceConverter`だけを見る（方式設計9.6）。
- Voice Labが壊れていても、登録済みの声は動く（方式設計13.23）。VoiceはVoiceLabもExternalServicesも参照しない。
- 登録済みの声はVoiceが持つ。VoiceLabは作った声を`IVoiceModelRepository.Add`で渡し、名前の変更と削除もこれを通す。参照はVoiceLabからVoiceへの一方向である（利用者の決定、2026-11-08）。

## 4. 主なClassとInterface

| Class | 種類 | 役割 |
|---|---|---|
| `IVoiceConversion` | Interface | 状態、選んだ声、音の高さ、オンとオフ |
| `VoiceService` | Class | Application Service：フレームごとにブロックを進め、どの声を使うかを決める |
| `VoiceLoader` | Class | 声のモデルをThread Poolで読み、変換エンジン（`RvcStream`）をメインスレッドで作って`IVoiceConverter`として渡す。HuBERTとRMVPEは使い回す（8.2） |
| `VoiceWarmup` | Class | 次の声の下ごしらえと準備運転。差し替えてよいかを決める（8.2） |
| `VoiceTrialService` | Class | 録音を指定の声で変換し、聞くためのファイルにする（`IVoiceTrial`。8.5） |
| `IVoiceConverter` | Interface | 変換エンジンの抽象（方式設計9.6）。ブロックの発行と回収を分ける（5章） |
| `RvcStream` | Class | RVC v2の実装（方式設計9.6の`RvcVoiceConverter`にあたる） |
| `VoiceConverters` | Static Class | どのエンジンにも共通の使い方（準備運転で1ブロックを待って変換する） |
| `RvcDsp` | Static Class | リサンプル、メル、F0、クロスフェード。副作用なし |
| `IVoiceModelRepository` | Interface | 登録済みの声の記録：追加（ファイルを写す）、取得、一覧、名前の変更、削除。CRUDは方式設計6.31に従う |
| `VoiceModelStore` | Class | その最初の実装。声ごとの`model.json` |
| `VoiceModelLibrary` | Class | `VoiceModels`の検証、読み込み |
| `VoiceModelRecord` | Class | `model.json`の内容 |
| `VoiceModelFiles` | Struct | 1つの声が読み込むファイルと、`voice.json`の高さの中央値 |

## 5. 公開API

方式設計9.6の`Process()`は同期の形だが、GPUの処理はメインスレッドからしか発行できず、完了を待つとフレームが止まる。そのため発行と回収を分ける。

```csharp
public interface IVoiceConverter : IDisposable
{
    int BlockSamples { get; }                    // VoiceAudio.SampleRate（48 kHz）、モノラル
    int AlgorithmDelaySamples { get; }           // ブロックと処理の時間を除く遅れ
    float Semitones { get; set; }                // 次のブロックから
    bool IsBusy { get; }
    bool CanStart { get; }
    double IssueMs { get; }                      // 直前のブロックでメインスレッドが使った時間（待ちを除く）
    IReadOnlyList<string> TimingParts { get; }   // CopyTimingsが返す段の名前。エンジンごとに決まる
    void Start(ReadOnlySpan<float> input);       // ブロックの仕事を始める。メインスレッド
    bool Advance(Span<float> output, bool wait); // 進める。出力ができたらtrue。waitは準備運転とベンチマークだけ
    IEnumerator Prime();                         // 変換中の声の横で、フレームごとに少しずつ下ごしらえする（8.2）
    void CopySettledPitch(Span<float> target);   // 入力の高さ（10 msごと）。高さの自動合わせ（8.4）が使う
    void CopyTimings(Span<double> milliseconds); // 段ごとの時間。呼び出し側のバッファーに書く
    void Abandon();                              // 途中のブロックを捨てる
}

public interface IVoiceConversion
{
    IReadOnlyObservable<VoiceConversionState> State { get; }
    CrudResult<IReadOnlyList<VoiceConversionVoice>> ListVoices();  // ID、名前、高さの中央値、使えるか
    VoiceTone Tone { get; }                  // 変換した声の仕上げ（8.6）
    CrudResult SetTone(VoiceTone tone);      // すぐに効き、Voice Profileに保存する
    string VoiceId { get; }                  // 選んだ声。試作の声は空文字
    void SelectVoice(string voiceId);        // 変換中なら裏で読み込んで差し替える（8.2）
    void BeginTrial(string folder);          // 登録前の声をマイクで試す。保存しない（8.5）
    void EndTrial();                         // 保存した声と高さに戻す
    string InUseVoiceId { get; }             // 配信で使う声（保存した値）。試しでは変わらない
    bool IsSwitching { get; }                // 選んだ声を準備している間
    bool MutesMicrophone { get; }            // 変換が止まったとき、地声を流さずマイクを消すか（12章）
    float Semitones { get; set; }            // 利用者の調整。自動がオンなら自動の量に足す
    bool AutoPitch { get; set; }             // 高さの自動合わせ（8.4）。既定はオン
    float AutoSemitones { get; }             // 自動の量
    float UserPitchHz { get; }               // 測った利用者の高さの中央値。測るまでは0
    float VoicePitchHz { get; }              // 声の高さの中央値。分からないときは0
    void RemeasurePitch();                   // 測り直す
    bool GpuAvailable { get; }               // 声の変換に使えるGPUがあるか
    float LoadProgress { get; }              // 声の読み込みの進み（0〜1）
    VoiceConversionStats Stats { get; }      // ブロックの長さ、処理の時間、数、落ちた数（診断画面）
    void SetEnabled(bool enabled);
    Task<bool> PlayFileAsync(string path);   // 診断画面：マイクの代わりに音声ファイルを流す
    IReadOnlyList<string> FileExtensions { get; }
    string FileName { get; }
    (float Position, float Length) FileTime { get; }
    void StopFile();
}
```

- 一覧はディスクを読むので、画面を開いたときに読む（方式設計6.31）。使えない声（6.1）も一覧に出し、選べないことを示す。
- 声を選んでいないときは、一覧の最初の使える声を使う。試作の声があれば、それが最初である。
- 音の高さと失敗時の扱いは、Voice Profile（6.2）に保存する。

## 6. Data Model

### 6.1 登録済みの声

`VoiceModels/<VoiceModelId>/`に置く。学習の成果物とは別物である（方式設計9.7、13.21）。

```text
VoiceModels/
├─ voice-<RunId>/
│  ├─ model.json    名前、元のRun、登録の日時、声の高さの中央値、版、仕上げ（tone。8.6）。VoiceModelStoreだけが読み書きする
│  ├─ voice.json    形式の版、窓と返すフレームの数、声の高さの中央値
│  ├─ voice.sentis  学習した重みを書き込んだ生成器
│  ├─ voice.spk     話者ベクトル（256個のfloat）
│  └─ design.json   作り方。Voice Labのファイルで、Voiceは読まずに写す
├─ Shared/1/
│  ├─ hubert_16000_anchored.sentis
│  └─ rmvpe_32.sentis
└─ Prototype/        開発者が置いた試作の声と共通のモデル
```

- 追加では、隣のフォルダー（`.part`）へ写してから名前を変える。配信の側が作りかけの声を読むことはない。`voice.sentis`、`voice.spk`、`voice.json`のどれかがなければ断る（`Invalid`）。
- `model.json`の、この版が知らない項目は消さずに書き戻す（CLAUDE.md 25章）。2026-11-08より前の声は、ここにVoice Labの`design`を持っていた。

`voice.json`は`schemaVersion`を持つ（CLAUDE.md 25章）。`frames`と`returned`に窓と返すフレームの数を持ち、Runtimeが対応しない形の声は「この版では使えません」と表示して、消さずに残す。

HuBERTとRMVPEは声によらず共通なので、1組だけ持つ。`Shared/1/`の`1`は書き出しの版で、生成器の形と直前の声（SpeechAnchor）に対になる。そこになければ`Prototype/`のものを使う。アクティベーション（Voice Lab詳細設計8.1）ができるまでは、`Prototype/`にしかない。

`Prototype/`の声（`fused_w100.sentis`と`.spk`）は記録を持たず、一覧では「試作の声」として出る。開発中に、登録した声と比べるためのものである。

### 6.2 Voice Profile

Projectの設定（方式設計6.3）。`Profiles/Voice/<VoiceProfileId>.json`に置き、`project.json`の`voiceProfileId`で指す。古いProjectは、開いたときに新しいVoice Profileを持つ（ほかのProfileと同じ）。

| 項目 | 意味 |
|---|---|
| `schemaVersion` | 形式の版 |
| `voiceModelId` | 配信で使う声。無いときは未選択で、一覧の最初の使える声を使う |
| `semitones` | 利用者の調整（半音）。-24から24。自動合わせがオンなら自動の量に足す（8.4） |
| `autoPitch` | 高さの自動合わせ。既定はオン |
| `enabled` | 変換がオンだったか。起動時に戻す。既定はオフ。試しのオンとオフは保存しない |
| `onFailure` | `Mute`または`PassThrough`。既定は`Mute`（12章）。ないときと知らない値も`Mute`とする。画面で選ぶ行はまだない（17章） |

- 声を選ぶ、調整を変える、自動合わせを切り替えると、0.5秒待ってから保存する（`VoiceStorage`）。保存を待つ間だけフレームの処理を登録する。終了時に書き切る。
- 試し（8.5）の間の声と高さの変更は保存しない。試しを終えると、保存した値に戻る。
- 声が見つからないときも設定は消さない（CLAUDE.md 25章）。

### 6.3 PCごとの設定

GPUの負担はPCによって違うので、次はProjectでなくPCごとに持つ（利用者の決定、2026-11-03）。設定のフォルダーの`Config/voice-settings.json`に置く。`app-settings.json`（使うProjectを記録する、ProjectDataのファイル）には入れない。`ui-settings.json`と同じく、Moduleごとのファイルにする。

| 項目 | 意味 |
|---|---|
| `schemaVersion` | 形式の版 |
| `monitorVoice` | 自分に聞こえる声。`Converted`、`Original`（セットアップ画面13.3） |
| `userPitchHz` | 測った利用者の声の高さの中央値（8.4）。0は未測定 |

今あるのは`userPitchHz`で、`monitorVoice`は自分に聞こえる声（セットアップ画面13.4）と一緒に足す。利用者の声の高さは、Projectではなく使う人とPCに付くのでここに置く（利用者の要望、2026-11-08）。

窓は1秒、つなぎ目の重ねは50 msに固定し、設定にしない（利用者の決定、2026-11-03）。

## 7. 状態とライフサイクル

```mermaid
stateDiagram-v2
    [*] --> Unavailable
    Unavailable --> Off : 声が登録された
    Off --> Loading : オンにする
    Loading --> Running
    Loading --> Failed
    Running --> NoMicrophone : マイクが止まった
    NoMicrophone --> Running : 戻った
    Running --> Failed : 例外
    Running --> PlayingFile : 音声ファイルを流す（診断画面）
    PlayingFile --> Running : 止める、終わった
    Running --> Off : オフにする
    Failed --> Loading : もう一度
```

- オフの間は毎フレームの処理を登録しない。使わない人に負荷をかけない。
- 登録された声があれば、Voice Labの環境が無くても使える。`Unavailable`は、使える声がないか、マイクの音の元がない状態である。

## 8. 主な流れ

### 8.1 1ブロック

```text
マイク → Audio → IAudioStage.Read → 貯める（100 ms）
  → Start：（マイクはAudioの取り込みでノイズを除いてある。Audio詳細設計8.6。音声ファイルを流すときだけ、マイクの設定に合わせてここで除く）、16 kHzへ、メル、HuBERT（窓の前に利用者の直近の話し声1秒）とRMVPEをGPUへ
  → Advance：完了したものから読む。読み出しは完了したフレームでしか読めない
  → 生成器をGPUへ
  → Advance：読む、48 kHzへ、クロスフェード
  → IAudioStage.Write → 混ぜ合わせ
```

### 8.2 声の切り替え

方式設計9.8のとおり、音声の機器は止めない。新しい声を裏で読み込み、準備運転が終わってから次のブロックで差し替える。切り替えの間は前の声が動き続ける。

```text
選ぶ → 生成器と話者ベクトルをThread Poolで読む（HuBERTとRMVPEは読み込み済みのものを使う）
  → RvcStreamを作る（メインスレッド、約40 ms）
  → 下ごしらえ：各モデルを1層ずつ無音で実行する。1フレームに4 msまで
  → 準備運転：無音のブロックを3つ、ふつうのブロックと同じく待たずに進める
  → 前の声が手元のブロックを終えたら差し替え、前の声を捨てる
```

- 新しいWorkerの最初の実行は、すべての層を準備するので、1回で約300 msかかる（RTX 4070）。そのままではそのフレームが止まり、前の声のブロックが9つ捨てられた。`Worker.ScheduleIterable`で層ごとに分け、1フレームの時間に上限を置いた。
- 準備の間に別の声を選び直すと、準備したものは使わずに捨て、選び直した声を読む。
- 読み込めなかったときは、前の声のまま変換を続け、ログに残す。
- オフの間に選んだ声は、次にオンにしたときに読む。

### 8.3 映像との同期

変換の遅れの分、配信の映像を遅らせる（Audio詳細設計8.3、8.4）。`IAudioStage`に遅れの量を申告する口を足す。試作にはまだない。

### 8.4 高さの自動合わせ

声は、その声の高さで鳴らないと、声色が合っていても別の声に聞こえる（決定記録、2026-11-08）。そこで、利用者の声の高さの中央値を声の高さの中央値へ移す（Voice Lab詳細設計8.3.4）。

```text
半音 = 12・log2(声の中央値 / 利用者の中央値)  を整数に丸め、±24に収める
かける量 = （自動がオンなら）半音 + 利用者の調整
```

- 声の中央値は、登録の記録（`model.json`の`medianPitchHz`）から読む。分からない声（試作の声）では合わせない。
- 利用者の高さは、変換の中のRMVPEの高さを使う。別の推定はしない。生成器の`f0new`（半音を移す前の高さ）のうち、反射の補いに頼らない、確定した1ブロック分の10フレームを毎ブロック集める（`PitchMeter`）。マイクでも録音でも同じである。
- 生成器は、声のないフレームを直前の声の高さで埋めて返す。これを数えると、文の終わりの下がった高さに中央値が引かれた（149 Hz。上流のRMVPEでは200 Hz）。埋めたフレームは直前とまったく同じ値になり、声のフレームは区間の重み付き平均なので同じ値が続かない。そこで、直前と同じ値のフレームは数えない。直すと、上流のRMVPEと同じ200 Hzになった。
- 声のある時間が2秒たまったら合わせ始め、10秒たまったら値を保つ。後で高い音で歌っても、移す量は動かない。「測り直す」で最初から測る。
- 測った値（10秒で固まった中央値）は、PCごとの設定（6.3）に残す。次からは、起動したときから合う。最初の1回だけ、合わせ始めるまでの約2秒は利用者の高さのまま鳴る。「測り直す」で消して測り直す。
- 集める処理はブロックごとに動くので、バッファーを使い回し、ゴミを作らない。中央値の並べ替えは、測っている間（最初の10秒）だけである。

### 8.5 録音で試す

Voice LabのSTEP 4で、作った声を録音で試す（Voice Lab詳細設計8.3.4、利用者の決定、2026-11-08）。`IVoiceTrial`（Voiceが持つInterface）を`VoiceTrialService`が実装する。

```text
声のフォルダー（作ったばかりのRunの出力、または登録した声）と録音
  → VoiceModelLibrary.LocateFolder：voice.jsonの形と高さの中央値を確かめる
  → VoiceLoader：Thread Poolで読む（共通のモデルは使い回す）
  → VoiceWarmup：下ごしらえと準備運転
  → 1ブロックずつ変換（フレームごとに1つ。配信と同じ窓、つなぎ目、直前の声）
  → WAV（一時フォルダー）→ 画面がIAudioPreviewでモニターだけに流す
```

- 配信の変換とは別の`RvcStream`で動かす。マイク、モニターへの返し、配信で使う声には触れない。マイクの「聞く」がオフでも聞ける。
- 高さの自動合わせは8.4と同じ計算である。利用者の高さが分からないときは、先に一度変換して高さだけを測る（10秒の声で打ち切る）。それから合わせて変換する。
- ノイズ除去はかからない。Audioの取り込みの処理で（Audio詳細設計8.6）、マイクの流れにしかないためである。
- 一度に1つ。取り消すと、読み込み中の声は読み終わってから捨てる。
- マイクで試すときは、配信と同じ変換（`VoiceService`）で、登録前の声をフォルダーで動かす（`BeginTrial`。IDは`folder:`とフォルダー）。読み込みと切り替えは登録した声と同じで、別のフォルダーなら読み直す。試しの間の声と高さの変更は保存しない。`EndTrial`で、保存した声と高さ、試す前のオンかオフかに戻す。試しの途中でアプリが終わっても、保存した声は変わらない。変換した声を聞くには、マイクの「聞く」がオンである必要がある。
- 測定（RTX 4070）：7.4秒の録音を、高さの測定を含めて8.8秒で変換した。最も長いフレームは21 ms。テスト用のコピーで初めて動かしたときは、シェーダーのコンパイルで1フレームが5.5秒止まった。キャッシュに残った後は起きない。

### 8.6 声の仕上げとリミッター

変換した声の響きを、声ごとに整える（方式設計9.9の後処理。利用者の決定、2026-11-15）。声質そのものは変えない。

- 4つの帯（`VoiceTone`、それぞれ-6〜+6 dB、0は何もしない）：厚み（200 Hzの低域シェルフ）、こもり（500 Hzのベル。すっきりへ上げると下げる）、明るさ（4 kHzの高域シェルフ）、空気感（10 kHzの高域シェルフ）。係数はRBJのEQ Cookbookの双二次フィルター（`ToneFilter`）。
- 声の`model.json`の`tone`に持つ。無い声は仕上げなし（それまでのすべての声）。Voice Labで作るときはRunの`design.tone`に持ち、登録で声へ渡す（Voice Lab詳細設計6.3）。設定の声のCardで、選んだ声の仕上げを直せる（`IVoiceConversion.SetTone`）。試しの間の仕上げは、ここでは保存せず、Voice LabがRunか声に保存する。
- 配信：生成器の出力のブロックに、そのまま（コピーせず）かけてから、ステレオにしてStageへ書く。状態はブロックをまたいで続く。先読みしないので遅延は増えない。処理中にメモリーを確保しない（CLAUDE.md 23）。変換している声か、仕上げが変わると係数だけを替える。
- 録音で試す：変換した音声は残し、仕上げだけをかけた別のファイルを作る（`IVoiceTrial.FinishAsync`）。仕上げを変えても変換し直さない。
- リミッター（`PeakLimiter`）：仕上げで持ち上げると大きな声が上限を超え、配信やWAVで音割れするため、仕上げのあとに通す。約-1 dBFSを上限とし、超えるサンプルでは利得をすぐ下げ、80 msで戻す。戻る途中でもそのサンプルが上限を超えない利得にとどめる。先読みしないので遅延は増えない。配信では常に通し、試しでは仕上げをかけたファイルに通す。

## 9. Threadと非同期

- `Start`と`Advance`はメインスレッドで、`IFrameLoop`から呼ぶ。Inference EngineのGPU処理の制約である。
- モデルのファイルの読み込みはThread Poolで行い、`Worker`の作成と準備運転はメインスレッドで行う。
- 音声のスレッドとの受け渡しはAudioのリングバッファーで行い、混ぜ合わせを止めない。
- 測定：発行するフレームは13から17 ms、それ以外は0.1 ms。発行の負担を減らすことが課題である（15章）。

## 10. 設定

Voice Profileと、Developer Modeの次の値。固定の値は`voice.json`の`shape`による。

| 値 | 既定 | 意味 |
|---|---|---|
| ブロック | 100 ms | 短いほど遅延は減るが、処理が間に合わない |
| 窓 | 1秒（固定） | HuBERTと生成器が見る長さ。窓の前に利用者の話し声を置いてからは、2.5秒と5.4秒を聞いても違いが分からなかった。長いほどGPUを多く使う（決定記録、2026-11-03） |
| クロスフェード | 50 ms | 20 msでは、ブロックごとのつなぎ目で音が変わり、持続音の揺れとして聞こえた（決定記録、2026-11-03） |
| 末尾の余白 | 30 ms | 減らすと遅延は減り、つなぎ目の揺れは増える（決定記録） |

ブロックと窓を変えるには、ひな形（Voice Lab詳細設計8.4）から作り直す必要がある。

## 11. 保存

6章のとおり。`VoiceModels`はData Rootにある。Avatarと同じく、利用者のAssetとして扱う。

アクティベーションの状態はVoice Labが書き、Voiceは読むだけである。

## 12. エラーと回復

| 起きたこと | 動作 | 利用者への表示 |
|---|---|---|
| 推論の例外 | 失敗時の扱いに従う | 音声変換を続けられませんでした |
| 声の読み込みの失敗 | オフのまま | この声を読み込めませんでした |
| マイクが止まった | 待つ | マイクの音が届いていません |
| 処理が遅れた | 古いブロックを捨てる | 表示しない。診断に数える |
| 声のハッシュが違う | 読み込まない | 声のファイルが壊れています |

**失敗時の既定は`Mute`とする（利用者の承認、2026-11-01）。** 方式設計9.13は利用者の設定としている。声を変えて配信している人にとって、地声が流れることは取り返しがつかないので、既定では流さない。実装は、処理の段を入れたまま何も書かなければ無音になる。

`Mute`では、変換がオンで、変換した声を書いていない間はずっと、マイクの処理の段を入れたままにする（`VoiceService.MutesMicrophone`。2026-11-15）：

- オンにしてから（起動時に前回のオンへ戻すときも）声の準備ができるまで。
- 推論の例外で止まったとき。段は切らない。切ってから入れ直すと、その間にマイクの音が少し流れるためである。
- 声を読み込めないとき、声がないとき。

その間、段に溜まったマイクの音は毎フレーム読んで捨てる。溢れとして数えないためである。変換が始まるときに段を入れ直すと、段に残った音は消えるので、遅れて流れない。オフにすると段を切り、元の声が流れる。オフは利用者が選んだことだからである。設定画面のトグルは、この間オンのまま表示し、声やGPUがなくても押せる（セットアップ画面13章）。

## 13. ログと診断

- 状態の変化、読み込んだ声のID、形式の版、Backendを記録する。
- 毎ブロックのログは出さない（CLAUDE.md 20章）。段階ごとの時間は`IPerformanceMetrics`へ集計して渡す。
- 音声の内容は記録しない。
- 診断画面に、9.15の項目を表示する。

## 14. Testの方針

| 種類 | 内容 |
|---|---|
| EditMode | `RvcDsp`、`voice.json`の読み書きと古い形式、ライブラリの検証（共通のモデルの場所、形の合わない声）、差し替えの条件、状態の変化 |
| PlayMode | 本物のモデルでの実時間のベンチマークと、変換中の声の切り替え（`VV_VOICE_MODELS`に登録した声のフォルダー）。読み出しの非同期はPlayModeでしか確かめられない |
| ネイティブ | 処理の段のバースト、オンとオフ |
| 手動 | 実際のマイクで聞く |

モデルが無いCIでは、ベンチマークはIgnoreになる。

## 15. 性能

| 指標 | 基準 | 測定（RTX 4070、Editor） |
|---|---|---|
| 入力から出力まで | 200 ms（方式設計15.4） | **約270 ms、満たしていない** |
| 1ブロックの処理 | ブロックより短い | 87 ms |
| 発行するフレームの負担 | 下げる | 13から17 ms |
| 取りこぼし | 0 | 199ブロックで0 |
| 声の切り替え | 取りこぼしなし | 159ブロックで0。選んでから約1.5秒で替わる。その間のフレームは中央値4.7 ms、最長47 ms（RvcStreamを作るフレーム） |

遅延を下げる順番：

1. 末尾の余白とバーストの余裕を、聞いて確かめながら減らす。余白10 msは効果が小さく、持続音が揺れたので見送った
2. 1ブロックの仕事を窓の長さに比例させない（HuBERTの過去の出力を使い回すなど）。そのあとでブロックを50 msにできる。ブロックを重ねて走らせるだけでは、GPUが間に合わなかった（決定記録）
3. RMVPEの展開したGRUの発行を減らす。層が多く、発行の時間の半分を占める

## 16. Folder / Namespace

```text
Assets/VirtualVessel/Voice/
├─ Runtime/
│  ├─ VoiceService.cs、.Loading.cs（声の読み込みと切り替え）、.Stream.cs（リアルタイムの経路）
│  ├─ VoiceLoader.cs、VoiceWarmup.cs
│  ├─ IVoiceConversion.cs、IVoiceTrial.cs、VoiceTone.cs   画面との窓口と、その型
│  ├─ IVoiceConverter.cs   IVoiceConverter、VoiceAudio、VoiceConverters
│  ├─ Rvc/          RvcStream、RvcDsp、SpeechAnchor
│  └─ Models/       IVoiceModelRepository、VoiceModelStore、VoiceModelLibrary、VoiceModelRecord
├─ Editor/          VoiceModelImport（開発者がひな形を作る）
└─ Tests/
   ├─ EditMode/
   └─ Performance/  PlayModeで動く
```

`VirtualVessel.Voice`のasmdefは`VirtualVessel.Audio`、`VirtualVessel.Core`、`VirtualVessel.Diagnostics`、`VirtualVessel.ProjectData`、`Unity.InferenceEngine`を参照する。UIは参照しない。

## 17. 段階と未解決

段階：

1. 試作を製品の形へ：`IVoiceConverter`、声のフォルダー、Voice Profile、設定画面
2. 映像との同期（8.3）
3. 遅延の改善（15章）
4. 後処理（方式設計9.9）

未解決：

- 変換できないときの扱い（`onFailure`。6.2、12章）は作った（2026-11-15）。`PassThrough`を画面で選ぶ行はまだなく、Voice Profileのファイルでだけ選べる。推論の例外で止まった後の`Mute`は、実機では確かめていない（テストは処理の段の入り切りまで）。
- マイクとミキサーのクロックのずれの補正。試作では補正していない。ブロック単位で数サンプルを足し引きする案がある。
- 設定の見せ方（利用者の要望、2026-11-03）。普段は簡単に使え、窓などの詳細な設定も残す。何を優先するかで選ぶ設定（GPUを軽く、なめらかさ）は、窓1秒が音でもGPUでも一番よかったので置かない（利用者の決定、2026-11-03）。「歌唱」のような用途の名前は付けない。歌への期待や権利の話を呼び込みやすいためである。自分の耳に返す音（変換後の声、元の声、返さない）は別の設定にする。変換後の声は0.38秒遅れるので、歌うときはリズムを取りにくい。画面の設計はセットアップ画面13章（画面案は利用者の確認待ち）。
- GPUが遅いPCの扱い。使えるGPUがないときだけ、声の変換をオンにできないようにする（利用者の決定、2026-11-03。セットアップ画面13.4）。どのGPUから使えるかの基準は置かない。必要な性能の基準がまだない。測定できたのはRTX 4070だけである。
- 配信の映像と同時に動かしたときのGPUの競合は、測定していない。
