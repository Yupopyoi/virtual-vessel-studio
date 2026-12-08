# 別売りの衣装（着せ替え） 詳細設計

状態：承認済み（2026-12-03）。方式設計7.3、7.11に反映した。衣装をアバターごとに持つ（6.1）のも利用者の決定。実装済み（2026-12-04）。最初の案と実装が違うところは、作ったものとその理由を書いた（6.2、6.4、7）。

## 1. 目的

BOOTH等で別売りされている、unitypackageで配られた衣装を、登録済みのアバター（unitypackageから登録したもの）に着せる。利用者にUnity、VRChatのSDK、Modular Avatar（以下MA）を求めない。

- 対象：MAで着せる形の衣装（今の衣装の多く）と、MAを使わず骨の名前を合わせてある衣装。
- 対象外（最初の版）：MAのメニューとアニメーション（Merge Animator、パラメーター、条件つきの反応）、Mesh Cutter、World Fixed Object、Visible Head Accessory、VRMのアバターへの着せ替え。読めないものとして数え、登録のときに見せる（`avatar-vrchat-import.md` 11章の報告と同じ）。

### 全体像

```text
衣装のunitypackage
    ↓ [4] 展開、プレハブ、YAML（今のもの）
    ↓ [2] OutfitScanner     … 着せられるプレハブを探し、アバターとの合い方で並べる
    ↓ [2] ModularAvatarReader … MAの部品を読み、OutfitPlan（本システムの形）にする
    ↓ [5] FBX、[3] 見た目（今のもの）
OutfitPlan + 衣装のObject
    ↓ OutfitAssembler（Avatar Core。形式を知らない）
アバターの骨へ合わせた衣装 → 揺れもの、コンストレイント、見た目は今の流れで作る
```

## 2. 責務

- 衣装の登録、保存、削除、着る・脱ぐの切り替え、部品の表示。
- MAの部品の意味を読む（[2]だけが知る。MAのスクリプトは読まず、実行しない）。
- 衣装の骨をアバターの骨へ合わせ、体の形（BlendShape）を変え、表情の形を写す。

## 3. Module境界

- すべてAvatar Moduleの中。ほかのModuleは`IAvatarService`だけを使う。
- MAの部品の名前、GUID、値の意味は`ModularAvatarReader`（[2]、`VirtualVessel.Avatar.Vrchat`）だけが知る。`OutfitAssembler`はMAもVRChatも知らず、`OutfitPlan`だけを受け取る。MAを使わない衣装も、同じ`OutfitPlan`にする（6.4）。

## 4. 主要ClassとInterface

| 名前 | 層 | 種類 | 役目 |
|---|---|---|---|
| `OutfitScanner` | [2] | static | パッケージのプレハブから、着せられるもの（MAのMerge ArmatureかOutfit Rootがある、または骨の名前がアバターと合う）を探し、合う骨の割合で並べる |
| `ModularAvatarReader` | [2] | static、純粋 | プレハブのYAMLからMAの部品を読み、`OutfitPlan`を作る |
| `OutfitPlan` | Core | 不変のData | 骨の合わせ方、付ける先、体の形の変更、表情の形の写し、Meshの設定、最初の表示、読めないもの |
| `OutfitAssembler` | Core | static | `OutfitPlan`をアバターの`Transform`の木に当てる（合った骨をアバターの骨の下へ移す、付ける、BlendShape、三角形の削除）。当てる先のアバターは`OutfitAvatar` |
| `OutfitInference` | Core | static、純粋 | MAを使わない衣装の骨の根と前後の文字を求める（6.4） |
| `OutfitStore` | Core | Class | `Avatars/<AvatarId>/outfits/<OutfitId>/`の保存と削除 |
| `OutfitImporter` | Core | internal Class | 登録（8.1）：探す、選ぶ、確かめる、保存する |
| `StreamedOutfits` | Core | internal Class | 配信に出ているアバターの衣装の操作（5の追加、削除、着る、体の形）と、カードに出す行。`AvatarService`は、配信中のアバター、Profile、読み直しを、狭いInterface（`StreamedOutfits.IHost`）で渡す |
| `AvatarOutfits` | Core | static、純粋 | Profileの衣装の一覧：追加、削除、着る、体の形の選択、表示する行（`AvatarOutfitView`） |
| `VrchatOutfitSource`、`VrchatOutfits` | [2] | internal | 衣装のパッケージを読み、アバターの読み込みの中で着せる（8.2） |

## 5. Public API（IAvatarServiceへの追加）

```csharp
Task<OutfitImportResult> AddOutfitAsync(string avatarId, string path,
    Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
    Func<OutfitInfo, Task<bool>> confirm, CancellationToken cancellationToken);
Task<CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken);
Task<CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken);
Task<CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken);
IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits { get; }   // 使っているアバターの衣装：状態（着ている、脱いでいる、失敗、ファイルなし、読み込み中）と体の形
IReadOnlyObservable<bool> CanWearOutfits { get; }                       // unitypackageから登録したアバターでtrue
```

- 失敗は`CrudResult`で返す（方式設計6.31）。変えられるのは配信に出ているアバターだけで、ほかのアバターや読み込み中のときは`Busy`を返す。
- 着る・脱ぐは、アバターを読み直して反映する（7.11のとおり、組み立てた結果は保存しない）。

## 6. Data Model

### 6.1 保存（方式設計7.11）

```text
Avatars/<AvatarId>/
    model.vrchat
    avatar-profile.json
    outfits/<OutfitId>/source.unitypackage
```

- 衣装はアバターごとに持つ。同じ衣装を2体に着せるときは2つ保存する（参照の数を数えずに済む。衣装は数十MBまで）。アバターを消すと、その衣装も消える。
- 配られた形のまま保存し、読み込むたびに組み立てる。

### 6.2 Avatar Profile（追加の項目）

```json
"outfits": [
  {
    "outfitId": "…", "displayName": "…", "sourceFileName": "….unitypackage",
    "sha256": "…", "importedAt": "…", "prefabGuid": "…",
    "worn": true,
    "shapes": { "<体の形の名前>": 0.0 }
  }
]
```

- 足すだけの項目で、ない古いProfileは「衣装なし」。`schemaVersion`は変えない。知らない項目は消さずに残す（CLAUDE.md 25）。
- `shapes`は利用者が切った体の形だけを持つ（0が切った状態。Keyがなければ衣装の作者の設定のまま）。
- 衣装の部品の表示には専用の項目を持たない。部品は組み立てたアバターのMeshなので、今の`vrchat.meshes`にPathで持つ（最初の案には`parts`があった）。
- Profileの最上位の知らない項目は残す。衣装の項目の中の知らない項目は、まだ残さない（17）。

### 6.3 OutfitPlan

| 項目 | 中身 | MAの元 |
|---|---|---|
| 骨の合わせ方 | 衣装の骨の根のPath、アバターの骨のPath、名前の前後の文字（prefix、suffix） | Merge Armature（`mergeTarget`、`prefix`、`suffix`） |
| 付ける先 | ObjectのPath、人の骨（`HumanBodyBones`）とその下のPath、付け方（位置を保つ等） | Bone Proxy（`boneReference`、`subPath`、`attachmentMode`） |
| 体の形 | アバターのRendererのPath、形の名前、`Set`（重み）か`Delete`（消す）、閾値 | Shape Changer（`m_shapes`、`m_threshold`）。最初に有効なものだけ |
| 表情の写し | 衣装のRenderer、アバターのRendererと形の名前、写す先の名前、写し方の曲線 | Blendshape Sync（`Bindings`） |
| Meshの設定 | 光の基準（Probe Anchor）、境界の根の骨と大きさ | Mesh Settings |
| 最初の表示 | ObjectのPathと表示 | Object Toggle、Menu Itemの`isDefault` |
| 大きさの調整 | 骨と倍率 | Scale Adjuster（`m_Scale`） |
| 読めないもの | 種類ごとの数 | Merge Animator、Mesh Cutter、メニュー等 |

### 6.4 MAを使わない衣装

プレハブにMerge Armatureがないとき、アバターの`Hips`と同じ名前（前後の文字を除いて）で、深さ6までのObjectを衣装の腰とし、その親を骨の根として、同じ合わせ方にする。前後の文字は、MAの`InferPrefixSuffix`と同じ考え方で、`Hips`の名前の違いから求める。

当てはまるObjectが複数あるときは、アバターの骨の並びと合う骨の多いものを選ぶ（前後の文字を除いた名前が、アバターの腰の下の同じ場所にあること）。同じなら浅いもの、次にPathの短いもの。飾りのために短い骨の並び（`Armature/Hips/Spine/Chest/Neck`等）を本物の骨の横に足した衣装では、深さだけで選ぶとそちらを選んでしまった。実物の衣装でそうなったため、この決め方を足した。

## 7. 骨の合わせ方（OutfitAssembler）

MAのMerge Armatureと同じ結果にする（MAの説明書と源のとおり。MIT）。

1. 衣装の骨の木を上から辿る。名前から前後の文字を除き、対応するアバターの骨の子に同じ名前があれば、その骨に合わせる。
2. 合った骨：その骨を、世界での位置と向きを保ったまま、アバターの骨の下へ移す。衣装のMeshの骨の参照とbindposeはそのまま。肌は移した骨を通してアバターの骨に付いて動く。アバター向けに作られた衣装では2つの骨は同じ場所にあるので、MAの付け替えと同じ結果になる。作者が残したずれ（数cmずれた髪の飾り等）は、MAと同じく残る。最初の案はMeshをアバターの骨へ付け替えるものだった。骨を移す方にしたのは、衣装の揺れもの、コンストレイント、Bone Proxyの先が同じObjectを指したままで済むため。
3. 合わない骨（衣装だけの揺れものの骨等）：一緒に移った親の下に、衣装の中での位置のまま残る。
4. 骨の下の、骨でないObject（飾り等）も、同じく対応する骨の下へ移す。
5. 揺れもの（PhysBone）とコンストレイントは、移したあとの`Transform`で、今の流れのまま作る。
6. 合わせる先はアバター自身のObjectだけで、ほかの衣装の骨には合わせない。同じ骨の名前の衣装を2つ着ても、どちらもアバターの骨に付く。

体の形：`Set`は重みを当てる。`Delete`は、その形で動く頂点（移動が閾値より大きい）を含む三角形を、アバターのMeshの複製から外す（服の下の肌が突き抜けないように）。利用者は形ごとに変えられる（`shapes`）。

## 8. 流れ

### 8.1 登録

1. アバターのカードの「衣装を追加」でファイルを選ぶ（`.unitypackage`）。
2. 別のThreadで展開し、`OutfitScanner`で候補を探す。候補がなければ「このアバターに着せられる衣装が見つかりません」。
3. 候補が2つ以上なら、合う骨の割合の高い順に並べて選ばせる（アバターの登録の選択と同じダイアログ）。
4. 確認：読めるもの、読めないもの、利用規約の注意（アバターと同じ。`TermsFiles`があれば名前を出す）。
5. `outfits/<OutfitId>/`へ保存し、Profileに足し、アバターを読み直す。

### 8.2 読み込み（VrchatAvatarLoaderの8.2に足す）

アバターの4段目（プレハブの上書き）のあとに、着ている衣装ごとに：展開 → プレハブとFBX → 上書き → `OutfitPlan` → `OutfitAssembler`。そのあと5段目（骨格、表情、揺れもの、コンストレイント）と6段目（見た目）を、衣装を含めて行う。

## 9. Thread / async

展開、YAML、FBXのNativeの読み込みは別のThread。Objectの作成と`OutfitAssembler`はMain Thread。取り消しで一時Folderを消す。

## 10. 設定

なし（パッケージの上限は`UnityPackageLimits`と同じ）。

## 11. ログ・診断

衣装ごとに、合った骨と合わない骨の数、読めないものの数、読み込みの時間を1行で記録する。

## 12. エラー処理・復旧

- 1つの衣装が読めないときは、その衣装なしでアバターを出し、カードに「この衣装を読み込めませんでした」と出す（配信を止めない。CLAUDE.md 21）。
- 衣装のファイルが消えていたら、その衣装の行に出し、削除を勧める。

## 13. セキュリティとプライバシー

- アバターと同じく、unitypackageを信頼できない入力として扱う（展開の上限、Pathの確かめ）。スクリプトとDLLは読まず、実行しない。
- 衣装の利用条件も作品ごとに違う。登録のときに規約を確かめるよう伝える。衣装のファイルはリポジトリに入れない。

## 14. テスト方針

- `ModularAvatarReader`、`OutfitScanner`の並べ方、6.4の前後の文字、三角形の削除は、純粋な関数として、テスト用に作ったYAMLとMeshで確かめる（`TestPackages`）。
- `OutfitAssembler`は、小さな骨の木で、付け替え、親の付け替え、bindposeを保つことを確かめる。
- 実物の衣装：`VrchatOutfitPackageTests`（明示のテスト。パッケージはリポジトリの外に置き、`VV_OUTFIT_AVATAR`、`VV_OUTFIT_AVATAR_NAME`、`VV_OUTFIT_PACKAGES`で指す）で、パッケージのすべての衣装をアバターに着せ、合わせた骨がアバターの骨の上にあることを確かめる。Unityとの比較の代わりに、合わせた骨とアバターの骨の距離を物差しにする（アバター向けの衣装なら0）。
- 結果（2026-12-04。無料のアバター1体と無料のパッケージ7つ、MAありとなしの衣装19着）：すべて読み込めた。合わせた骨は0.00cm。例外は髪と尻尾の飾りの3.6cmと4.6cmで、作者が残したずれ。MAを使わないドレスは63本の骨を合わせた。読み込みは、アバターだけで約2.2秒、衣装1つで2.3〜4.8秒。
- `AvatarService`とアバターのCard（UIのPlayMode）は、偽物を使って、追加、着る、体の形の切り替え、削除、読み直しを確かめる。

## 15. 性能

衣装1つで読み込みが0.2〜1秒増える見込み（アバターの実績から）。衣装を3つ着ても、アバターの読み込みの目標の5秒以内とする。毎Frameの仕事は、表情の写し（Blendshape Sync）だけが増える。

## 16. Directory / Namespace

```text
Avatar/Runtime/Outfits/   OutfitPlan、OutfitAssembler、OutfitInference、OutfitStore、OutfitImporter、StreamedOutfits（VirtualVessel.Avatar.Outfits）、
                          OutfitContracts、AvatarOutfitViews（VirtualVessel.Avatar）
Avatar/Vrchat/Outfits/    OutfitScanner、ModularAvatarReader、VrchatOutfitSource、VrchatOutfits（VirtualVessel.Avatar.Vrchat）
UI/Runtime/Screens/       AvatarOutfitsView（アバターのCardの衣装の欄）
```

## 17. 未決事項

- 衣装を保存してからProfileを保存するまでにアプリが終わると、衣装のFolderが残ることがある。
- 登録のときに候補を並べる基準のアバターに、すでに着ている衣装が含まれる。
- Profileの衣装の項目の中の知らない項目は、まだ残さない。
- MAのメニューで切り替える衣装の部品（最初は「最初の表示」と、利用者の表示の切り替えで代える）。
- Mesh Cutter、条件つきの反応（Reactive Component）、Merge Animator。
- VRMのアバターへの着せ替え。

## 18. 実装の順序

1. 読む：`OutfitScanner`、`ModularAvatarReader`、`OutfitPlan`と報告（テストは作ったYAML）。
2. 着せる：`OutfitAssembler`の骨の合わせ方、保存、読み込み（揺れもの、見た目を含む）。
3. 体：Shape Changer（Set、Delete）、Blendshape Sync、Mesh Settings、Scale Adjuster。
4. 画面：アバターのカードの衣装の欄、登録、着る・脱ぐ、部品の表示（文章は校正に出す）。
5. MAを使わない衣装（6.4）。
