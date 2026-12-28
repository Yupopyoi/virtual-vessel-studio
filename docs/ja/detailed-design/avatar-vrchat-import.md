# VRChat向けアバターの取り込み 詳細設計

## 1. 目的

本書は、VRChat向けのアバター（unitypackage）をアプリの中だけで読み込む仕組み（方式設計7.3「VRChat向けアバター（unitypackage）の読み込み」）と、アバターの見た目の設定（方式設計7.15）の詳細設計を定義する。

本書で作る範囲は以下とする。

- unitypackageの中身の読み取りと、入っているアバターの一覧
- FBXの読み込み（ufbx）。FBXのアバター（方式設計7.3）と共通の部品とする
- 人の骨の対応、口の形、瞬き、視線、表情の候補、揺れもの（PhysBone → SpringBone）
- 見た目の記述と見た目の設定（lilToon、MToon、VRChatの標準に近いもの。Poiyomiは近似）
- 最初から入っている衣装の出し入れ（メッシュの表示の選択）
- アバター設定がなく、人型のモデルを見せるプレハブだけのパッケージ（Unityちゃん等。6.2、6.8）

次は本書の対象外とし、後続の設計で扱う。

- 別売りの衣装の着せ替え（Modular Avatar等）
- VRChatのメニューのギミック、Contacts、Animatorの再現
- unitypackageのないFBX単体のアバターの、骨の対応の自動推定（FBXの読み込みの部品は本書で作る）
- PSDの画像

関連する方式設計：7.2〜7.4、7.11〜7.15、6.9〜6.11 Data Root

関連する詳細設計：Avatar詳細設計（`avatar.md`）。本書は、その形式ごとのLoader（`avatar.md` 4章）の1つと、見た目の設定を定める。

決定の経緯：決定記録`docs/ja/decisions/avatar-vrchat-import.md`（調査、5体での確認、骨を指す番号の計算、ライセンス）

参照した試作：なし。確かめた5体（アバターA、アバターB、アバターC、アバターD、アバターE）はRepositoryの外にあり、Repositoryには入れない（作品の規約で再配布が禁じられているため）。

### 全体像

```mermaid
flowchart LR
    Pkg[".unitypackage（利用者のファイル）"] --> Import["AvatarImporter<br/>確かめてData Rootへコピー"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/"]
    Store --> L1

    subgraph Vrchat["VirtualVessel.Avatar.Vrchat"]
        L1["[1] VrchatAvatarLoader"] --> L2["[2] VRChatの解釈<br/>VrchatAvatarReader"]
        L1 --> L3["[3] シェーダーの解釈<br/>ShaderFamilies、VrchatMaterialLooks"]
    end
    subgraph UnityAssets["VirtualVessel.Avatar.UnityAssets"]
        L4["[4] UnityPackageReader<br/>UnityYaml / UnityFileId"]
    end
    subgraph Fbx["VirtualVessel.Avatar.Fbx"]
        L5["[5] FbxSceneLoader（ufbx）"]
    end

    L2 --> L4
    L3 --> L4
    L1 --> L5
    L1 --> Model["IAvatarModel<br/>Rig / Expressions / Appearance"]
    Model --> Ctrl["AvatarController（今のまま）"]
```

---

## 2. 責務

| 責務 | 担当 |
|---|---|
| unitypackageを確かめ、Data Rootへコピーし、登録する | Avatar（`AvatarImporter`。形式ごとの確認を足す） |
| unitypackageの展開と、Unityの素材（GUID、Path、YAML）の索引 | [4] `UnityPackageReader` |
| Unityのテキスト形式（YAML）の読み取り | [4] `UnityYaml` |
| 設定が骨を指す番号（fileID）の計算 | [4] `UnityFileId` |
| VRChatのアバター設定、PhysBone、コンストレイントの解釈 | [2] `VrchatAvatarReader`、`VrchatMotionSetup` |
| マテリアルの値から見た目の記述を作る | [3] `ShaderFamilies`（系統の見分け）、`VrchatMaterialLooks`（値の写し方） |
| FBXの形と骨をUnityのMesh、Transformへ組み立てる | [5] `FbxSceneLoader`（Nativeは`VirtualVessel.Model.Native.dll`） |
| [2]〜[5]を組み合わせて1体を作る | [1] `VrchatAvatarLoader` |
| 見た目の記述からマテリアルを作り、利用者の設定を当てる | [1]（`VrchatLook`がマテリアルを作り、`VrchatAppearance`が利用者の変更を当てる） |
| 見た目の設定の画面 | UI（セットアップ画面のアバターのCard。`docs/ja/ui/screens/setup.md`） |

---

## 3. Module境界

- すべてAvatar Moduleの中に置く。ほかのModuleは`IAvatarService`だけを使う（`avatar.md` 3章）。VRChat、Unityの素材、ufbx、lilToonの型は、Avatarの外へ出さない。
- [4]（`VirtualVessel.Avatar.UnityAssets`）は、VRChatもシェーダーも知らない。Unityのファイルの形だけを知る。UnityEngineにも依存しない（`noEngineReferences`）。純粋なC#としてTestする。
- [2]と[3]は、VRChatの部品とシェーダーの「名前と値の意味」だけを知り、UnityのObjectを作らない。結果は本システムの形（`VrchatAvatarDescription`、`MaterialLook`）である。
- [5]は、FBXのファイルからUnityのMeshとTransformを作る。ufbxの型は`VirtualVessel.Avatar.Fbx`の中とNativeのDLLに閉じ込める。FBX単体のアバターのLoader（後続）も同じ[5]を使う。
- [1]だけが、[2]〜[5]と`IAvatarModel`をつなぐ。
- 揺れものは、UniVRMのSpringBoneの実行の部品を使う（6.6）。UniVRMの型は`VirtualVessel.Avatar.Vrchat`の中だけで使う。

---

## 4. 主要ClassとInterface

| 名前 | 層 | 種別 | 概要 |
|---|---|---|---|
| `UnityPackageReader` | [4] | Class | unitypackage（tar.gz）を読み、GUIDごとの`UnityAsset`（Path、本体、`.meta`）の索引を作る。展開の上限と検査（12章） |
| `UnityAsset` | [4] | Class | 1つの素材：GUID、元のPath（参考のみ）、本体のバイト列またはキャッシュのファイル、`.meta`の文字列 |
| `UnityYaml` | [4] | Static Class | Unityのテキスト形式（`--- !u!<classId> &<fileId>`の文書の並び）を読み、`UnityYamlDocument`の一覧にする（純粋関数） |
| `UnityYamlDocument` | [4] | Class | 1つのObject：classId、fileId、`stripped`、値の木（Map、List、Scalar） |
| `UnityObjectRef` | [4] | Struct | `{fileID, guid, type}`の参照 |
| `UnityFileId` | [4] | Static Class | ModelImporterの番号の計算（XXH64、6.4）。`Xxh64`は自前の実装 |
| `ModelImporterSettings` | [4] | Class | FBXの`.meta`：`humanDescription`（骨の対応）、`globalScale`、`useFileScale`、`bakeAxisConversion`、`externalObjects`（マテリアルの差し替え）等 |
| `PrefabResolver` | [4] | Class | プレハブを開き、入れ子のプレハブ（`PrefabInstance`、`m_Modifications`、`stripped`）を解いて、Objectの木を作る |
| `ModelPrefab`、`FaceShapeGuess` | [2] | Static Class | アバター設定がなく、人型のモデルを見せるプレハブ（6.2）：そのモデル、展開して保存したプレハブの値（着せ替えと共通の`UnpackedPrefab`で）、BlendShapeの名前から推測した顔（6.8）。パッケージのファイルを読むほかは純粋 |
| `ModelScenePaths` | [2] | Class | モデルの根より下の各Nodeのパスと、Unityが付けるFile ID。モデルから組み立てるアバターと着せ替えで共通。純粋 |
| `TgaImage` | [3] | Static Class | TGAの画像を読む（6.10）。純粋 |
| `VrchatAvatarReader` | [2] | Static Class | プレハブからVRChatのアバター設定を探し、下の3つの読み取りを組み合わせて`VrchatAvatarDescription`と報告（`AvatarImportReport`）を作る。報告の組み立て（`BuildReport`）は純粋関数 |
| `VrchatDescriptor` | [2] | Static Class | アバター設定とHumanoidの対応の読み取り：骨（あごを除く）、口、瞬き、目、表情の候補の数 |
| `VrchatComponents` | [2] | Static Class | 部品の読み取り：PhysBone、コライダー、コンストレイント、Contacts、ほかの道具の部品 |
| `VrchatMaterials` | [3] | Static Class | アバターが使うマテリアル（モデルの差し替えと、プレハブの中の参照）を集め、シェーダーの系統と読めない画像を出す |
| `VrchatPackageScanner` | [1] | Static Class | パッケージの中のアバターの一覧（`AvatarCandidate`）。完全版を先に、Quest等の軽い版（名前、またはモバイル用のシェーダーだけを使うもの）を後に並べる |
| `AvatarImportReport`、`AvatarCandidate` | Avatar | Class | 形式に依存しない報告と候補（11章）。画面が使う |
| `VrchatAvatarDescription` | [2] | Class | 本システムの形：使うFBX、口の形の対応、瞬き、視線の骨、表情の候補、揺れもの、コンストレイント、表示するRenderer |
| `VrchatScripts` | [2] | Static Class | VRChatの部品を見分けるScriptのGUIDとfileId（アバター設定、PhysBone、PhysBoneCollider、コンストレイント） |
| `VrchatMotionSetup` | [2] | Static Class | PhysBone、コライダー、回転のコンストレイントと、それが指すTransformを読む（6.6、6.14）。読むだけで、UnityのObjectを作らない |
| `VrchatSpringBones` | [1] | Class | PhysBoneをSpringBoneの関節の鎖にし、値を写す（`ToJoint`、純粋関数、6.6）。毎Frame揺れものを動かす |
| `ShaderFamilies`（`ShaderFamily`） | [3] | Static Class | マテリアルのシェーダーの系統を見分ける。まずシェーダーのGUID、分からなければプロパティの名前（純粋関数、6.7） |
| `VrchatMaterialLooks` | [3] | Static Class | 作者のマテリアルから、lilToonで描く`MaterialLook`を作る。lilToonは値をすべて、ほかは主な画像と色、影、描き方を写す（純粋関数、6.7、6.9） |
| `FbxReader` | [5] | Static Class | NativeのPlugin（ufbx）でFBXを読み、`FbxScene`へ写す。P/Invokeを持つ。どのThreadからでも呼べる |
| `FbxScene`（`FbxNode`、`FbxMesh`、`FbxBlendShape`） | [5] | Class | FBXのノードとメッシュを、Unityの空間の値だけで持つ（UnityのObjectを持たない） |
| `FbxSceneLoader`、`FbxSceneObjects` | [5] | Static Class、Class | `FbxScene`から、Transformの木、SkinnedMeshRenderer、MeshRenderer、Mesh（BlendShapeを含む）を作る。Unityの読み込みと同じ並び、名前、単位・軸にする（6.5）。Main Thread |
| `VrchatAvatarLoader` | [1] | Class（`IAvatarLoader`） | 1体を組み立てる（8.2）。`Format`は`vrchat`、拡張子は`.unitypackage` |
| `VrchatAvatarModel` | [1] | Class（`IAvatarModel`） | 読み込んだ1体。Rig、表情、顔の形、見た目、揺れものの実行 |
| `HumanoidRig` | Avatar | Class（`IAvatarRig`） | Humanoidの骨の対応から作る正規化した骨格（6.3）。FBX単体のアバターでも使う |
| `VrchatAvatarExpressions` | [1] | Class（`IAvatarExpressions`） | 口、瞬き、表情のクリップ、視線（6.8）。顔の形を名前で動かすのは、VRMと共通の`BlendShapeFaceShapes` |
| `MaterialLook` | [3] | Class | 見た目の記述（6.9）：シェーダー、値、色、画像、描く順番 |
| `IAvatarAppearance`、`MaterialLookOverride`、`AvatarMaterialState`、`AvatarMeshState` | Avatar | Interface、Class | 利用者が直す見た目（マテリアルごと）とメッシュの表示。Avatar Profileに保存する（7.1、7.2） |
| `VrchatLook` | [1] | Class | マテリアルの画像を`.meta`の設定で読み、`MaterialLook`からlilToonのMaterialを作り、Rendererへ当てる（6.10） |
| `VrchatAppearance` | [1] | Class（`IAvatarAppearance`） | 利用者の変更を当てる：マテリアルごとのシェーダー（lilToonかURPのもの）、影、輪郭線、リムライト、メッシュの表示（7.1） |
| `AvatarShaderCatalog` | [1] | ScriptableObject | アプリが持つシェーダー（lilToonの各種、URPのもの）への参照。Buildに含めるため（`Resources/AvatarShaderCatalog.asset`、6.10） |

---

## 5. Public API

### 5.1 IAvatarServiceへの追加

```csharp
public interface IAvatarService
{
    // 今まで（avatar.md 5.1）に加えて

    // 登録（6.2）。chooseは、パッケージに複数のアバターがあるとき、どれを使うかを利用者に選ばせる。
    // nullを返したら登録しない。アバターが1体だけならchooseは呼ばない。chooseがnullなら最初の1体
    Task<AvatarImportResult> ImportAsync(
        string path,
        Func<AvatarModelInfo, Task<bool>> confirm,
        CancellationToken cancellationToken,
        Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null);

    IReadOnlyObservable<AvatarAdjustments> Adjustments { get; }    // マテリアルとメッシュの一覧（Materials、Meshes）を含む
    void SetMaterialLook(string key, MaterialLookOverride change); // すぐに反映して保存する。nullで作者のものに戻す
    void SetMeshShown(string path, bool shown);
}

// 見た目を変えられるModelが実装する（Avatar）
public interface IAvatarAppearance
{
    IReadOnlyList<AvatarMaterialState> Materials { get; }
    void SetMaterial(string key, MaterialLookOverride change);
    IReadOnlyList<AvatarMeshState> Meshes { get; }
    void SetMeshShown(string path, bool shown);
}
```

- `AvatarCandidate`は、パッケージの中のアバター1体：名前、プレハブのGUID、読めるもの・読めないものの一覧（`AvatarImportReport`、11章）。
- `AvatarMaterialState`は、マテリアルごとに、キー（6.9）、名前、利用者の上書き（`MaterialLookOverride`）を持つ。`AvatarMeshState`は、メッシュのパスと見せるか。VRMのアバターは`IAvatarAppearance`を持たず、一覧は空になる。
- 今の`ImportAsync(path, confirm, ct)`は残し、chooseなしで呼ぶ（候補が複数なら最初の1体を選ばず、`Problem`で「アバターを選んでください」を返す）。

### 5.2 Loaderの中の層（内部）

```csharp
// [4]
public sealed class UnityPackageReader : IDisposable
{
    public static UnityPackageReader Extract(string packagePath, string cacheFolder, UnityPackageLimits limits);
    public IReadOnlyDictionary<string, UnityAsset> Assets { get; }      // GUID → 素材
}

public static class UnityYaml
{
    public static IReadOnlyList<UnityYamlDocument> Parse(string text, UnityYamlLimits limits);
}

public static class UnityFileId
{
    public static string GameObjectKey(IReadOnlyList<string> pathBelowRoot);       // 6.4。番号の元になる文字列
    public static string ComponentKey(IReadOnlyList<string> pathBelowRoot, string typeName);
    public static string MeshKey(string meshName);
    public static long FromKey(string key, int collision = 0);                     // XXH64で番号にする
}

// [3]
public static class ShaderFamilies
{
    public static ShaderFamily Classify(UnityYamlDocument material, string shaderName);  // シェーダーのGUID、次にプロパティの名前（6.7）
}

public static class VrchatMaterialLooks
{
    public static MaterialLook Read(UnityYamlDocument material, ShaderFamily family);    // lilToonで描く見た目の記述（6.9）
}
```

- 層の部品は`public`だが、`VirtualVessel.Avatar.UnityAssets`と`VirtualVessel.Avatar.Vrchat`のAssemblyはAvatar Moduleの中からだけ参照し、ほかのModuleからは見えない（3章）。`internal`の部品は`InternalsVisibleTo`でTestから使う。
- 層の間の受け渡しは`internal`にしなかった。[1]の`VrchatAvatarLoader`（別のAssembly）が[2]〜[4]を使うためである。

---

## 6. Data Model

### 6.1 アバターの保存（方式設計7.11）

```text
DataRoot/Avatars/<AvatarId>/
├─ source.unitypackage    コピーした元のパッケージ（変更しない）
├─ avatar-profile.json    利用の設定（6.11）
├─ thumbnail.png          サムネイル（6.12）
└─ .cache/                展開した素材。アプリの中だけで使い、消しても作り直せる（未実装。今は読み込みのたびに一時Folderへ展開する。8.2）
   ├─ cache.json          キャッシュの版、元のパッケージのSHA-256
   └─ <GUID>/asset        パッケージの素材の本体（1回の展開で全部を取り出す）
```

- VRMへ変換した結果は保存しない（方式設計7.11）。`.cache/`は元の素材をそのまま取り出したもので、変換の結果ではない。
- `.cache/`は、`cache.json`の版かSHA-256が合わなければ消して作り直す。読み方を直したとき（版を上げる）、全員の分が作り直される。
- アバターを消すときは、フォルダーごと消す（今と同じ）。

### 6.2 登録（AvatarImporterへの追加）

1. 利用者がファイルを選ぶ。拡張子`.unitypackage`を受け付ける。
2. 確かめる：大きさの上限（既定2GB）、先頭がgzipの印（`1F 8B`）であること。
3. 一時Folderへコピーし、SHA-256で重複を確かめる（今と同じ）。
4. 中身を読む（`UnityPackageReader`、別のThread）。VRChatのアバター設定を持つプレハブを探す。
   - 1つもなければ、アバター設定がなく、Unity Humanoidとして設定したモデルを見せるプレハブを代わりに探す（`ModelPrefab`。利用者の決定、2026-12-20。Unityちゃん等、unitypackageで配られる人型のモデルをアバターにできるようにするため）。モデルは、Prefab Instanceが見せるもの、または、古いUnityのように展開して保存したプレハブ（Unityちゃんのもの）では、そのSkinned Mesh Rendererが描くもの（`UnpackedPrefab.FindModel`。着せ替えと共通）。モデルのメッシュを変形させずに描くだけのプレハブ（Unityちゃんの`BoxUnityChan`）は、アバターではない。アバター設定がないパッケージのときだけ探すので、アバターのパッケージの服や小物（これも人型のモデルが多い）を選ばせることはない。Rendererの多いプレハブ、次にパッケージの上の階層に近いものを先に置く。
   - どちらもなければ「VRChat向けのアバターが入っていません」で止める。
   - 複数あれば、利用者に選ばせる（`choose`）。Questの代わり（`fallback`等）とPCの両方が入っている作品が多い。名前にQuest、fallback、mobileを含むものは、一覧の後ろに置く。
5. 選んだアバターを実際に組み立てて確かめる（8.2）。必須の骨（`avatar.md` 8.2）がそろっていること。読めるもの・読めないものの一覧（`AvatarImportReport`）を作る。
6. 確認のダイアログで、名前、読めないもの、規約の注意（6.13）を見せる。
7. `avatar-profile.json`とサムネイルを書き、一時Folderを移す（今と同じ）。

### 6.3 人の骨の対応（HumanoidRig）

- FBXの`.meta`の`humanDescription.human`（`boneName` → `humanName`）から、`AvatarBone`への対応を作る。`humanName`はUnity Humanoidの名前で、`AvatarBone`と同じ並びである。
- `humanDescription.skeleton`（各骨の基準の位置と回転）を、基準の姿勢とする。Unityが`Avatar`を作るときと同じである。
- 正規化：基準の姿勢でどの骨の回転も単位になる空間で`SetRotation`を受け、骨ごとの軸の違いをLoaderの中で吸収する（`avatar.md` 5.2。VRMではUniVRMのControl Rigがしていること）。
- 古い`.meta`（Unityちゃんのもの）は、skeletonの`parentName`が空である。このときは親をFBXの木から取り（`VrchatReferencePose.Rotations`の`parentOf`）、回転はskeletonから取る。
- あご（`Jaw`）は使わない。作者が前髪等を割り当てる誤りがよくあるため（決定記録）。
- 必須の骨がない、`humanDescription`がない（Genericのモデル）ときは、登録しない（12章）。

### 6.4 設定が骨を指す番号（UnityFileId）

プレハブは、FBXの中のObjectを`{fileID: <番号>, guid: <FBXのGUID>}`で指す。番号は、Unity 2019.1以降、次の規則で決まる（決定記録で5つのFBXで確かめた）。

```text
番号 = (long) XXH64(UTF-8(キー), seed = 0)

GameObject :  "Type:GameObject->//RootNode/root" + ("/" + 名前)… + 衝突の番号
部品       :  "Type:<型名>->//RootNode/root" + ("/" + 名前)… + "/<型名>" + 衝突の番号
Mesh       :  "Type:Mesh-><メッシュの名前>" + 衝突の番号
```

- 名前は、プレハブの根（FBXの一番上）より下の、GameObjectの名前を根から順に並べたもの。根そのものは`//RootNode/root`。
- 型名は、`Transform`、`SkinnedMeshRenderer`、`MeshRenderer`、`MeshFilter`、`Animator`。
- 衝突の番号は`0`から始め、同じFBXの中で番号がぶつかったときだけ1つずつ増やす。順番は、Unityと同じく木を親から順に、兄弟は並んだ順にたどる。
- `.meta`に`fileIDToRecycleName`（Unity 2018以前の形式）があれば、そちらの表を使う。
- `.meta`の`humanDescription.skeleton`（基準の姿勢の骨の一覧）からも番号の表を作れるが、作者がFBXを作り直しても更新されないことがある（確かめた1体で、名前を変えたメッシュが古い名前のまま残っていた）。この表は1段目の報告のための近似とし、読み込み（2段目）ではFBXのノードから表を作る。
- 確かめた5体の7つのFBXで、Unityが付けた番号（`AssetDatabase`から取ったもの）と、本Loaderが作った木（6.5の名前）から計算した番号が、すべてのGameObject、Transform、Rendererで一致した（2026-11-28、`VrchatFbxComparisonTests`）。衝突の番号はすべて0だった。
- 一番上の骨が1つだけのFBXでは、外部の解析によると、その骨がプレハブの根にまとめられる。確かめる手段（Unityでの比較、14章）を作ってから対応する（17章）。

### 6.5 FBXの読み込み（FbxSceneLoader）

- NativeのDLL（`VirtualVessel.Model.Native.dll`）がufbxでFBXを読み、ノードの木、Mesh（頂点、法線、UV、色、Submesh、Skinの重み、BlendShape）、マテリアルの名前を、決まった形のバッファーで返す。C#の側はそれからUnityのObjectを作る。
- 軸と単位は、ufbxの変換（`target_axes`をUnityの左手系Y上、`target_unit_meters = 1`）と、`.meta`の`globalScale`、`useFileScale`、`bakeAxisConversion`に合わせる。目標は「Unityが同じFBXを読んだときと同じ、骨の位置と向き」である（14章で比べる）。
- 実装した変換（`native/model`、`vv_model.h`）：
  - 軸：Unityの読み込みと同じく、ファイルのXを反転し、ファイルの正面をUnityの+Zへ向ける（モデルの左側、ファイルの+XはUnityでは-Xになる）。ufbxに用意された`ufbx_axes_left_handed_y_up`はZを反転するため、目標を「右 = -X、上 = +Y、前 = +Z」と指定する。反転したメッシュの三角形はufbxが並びを逆にし、Unityの時計回りが表になる。
  - Z上のファイルの軸の回転は、一番上のノードに付ける（`UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY`）。Unityが`bakeAxisConversion`を切ったときと同じ置き方である。長さは、すべての位置と頂点でメートルにする。ノードの拡大率は書かれたままにする。
  - `globalScale`と、`useFileScale`を切ったとき（ファイルの1単位を1メートルとして読む）の倍率は、ufbxの変換の後にPluginが掛ける。位置、頂点、BlendShapeの移動、バインドポーズの平行移動に掛ける。
  - `bakeAxisConversion`を入れたものには、まだ対応しない。確かめた5体（7つのFBX）は、すべて切っていた。
  - ノードのメッシュだけに掛かる変換（Geometric Transform）は、Unityの読み込みと同じく使わない（`FbxSceneLoaderTests`でUnityの読み込みと比べた）。
  - 同じ名前の兄弟は、Unityと同じく名前を変える：2つ目の`Hair`は`Hair 1`、3つ目は`Hair 2`になる。親が違えば同じ名前のままにする。プレハブはこの名前を指す（6.4）。
  - `.meta`の`sortHierarchyByName`（既定は入）のとき、子を名前の順に並べる。比べ方はCの`strcasecmp`と同じ（ASCIIの英字を小文字にして文字の番号で比べる。`_`は英字より前）。数字を数として比べるかは、確かめた5体では分からない。
- メッシュ：法線、UV、色が違うところで頂点を分ける（Unityと同じ）。三角形のあるマテリアルの枠ごとに1つのSubmeshを、面が最初に使った順に作る（AutodeskのFBX SDKとUnityの順。確かめた1体は枠の番号の順と違っていた）。メッシュの名前は、それを使うノードの名前とする（Unityと同じ）。骨の重みは1頂点に4つまで、大きい順で、合計を1にする（Unityの既定）。BlendShapeは途中の形（In-between）も残し、重みは0〜100とする。複数のノードが使うメッシュは1回だけ作る。
- ノードの順は、親から子へ、兄弟はファイルの順とする。Unityが番号を付ける順である（6.4）。
- NativeのPluginは、すべてを自前の構造へ写し、ufbxのSceneを解放してから返す。`vv_model_load`は、アニメーション、埋め込みの素材、外部のファイルを読まない（13章）。
- アニメーション（APIの版2、2026-12-20。unitypackageからのモーションのため、アバター詳細設計7.12）：`vv_model_animation_load_memory`が、メモリーのFBXを、形状を飛ばし、同じ軸、単位、大きさで読み、ufbxのSceneを不透明な`vv_model_animation`に`vv_model_animation_free`まで持つ。節の木（`vv_model_load`と同じ）、フレームレート、テイク（名前、秒での始まりと終わり）を返し、`vv_model_animation_sample`が、テイクのある時刻のすべての節の親からの回転と位置を書く（`ufbx_evaluate_transform`）。Managedの側は`FbxAnimation`（`IDisposable`。一度に1つのThreadから）。DLLのAPIの版が2になったため、古いDLLは無いものとして断られ、`tools/native/build-model.ps1`で作り直す必要がある。
- 名前は、Unityと同じくFBXのノードの名前をそのまま使う（番号の計算に使うため）。
- 大きなFBXの読み込みは別のThreadで行い、UnityのObjectの作成はMain Threadで何Frameかに分ける（VRMと同じ）。

### 6.6 揺れもの（VrchatMotionSetup、VrchatSpringBones）

- プレハブとその元のPhysBoneを読み（`VrchatMotionSetup`）、`rootTransform`（なければ部品が付いたGameObject）から下の骨を揺らす。`ignoreTransforms`を除く。
- 鎖：SpringBoneの1本は、枝分かれのない骨の並びである。そのため木を鎖に分ける（`VrchatSpringBones.Chains`）。子が2つ以上ある骨は、上の鎖の先端（動かない尾）とし、子ごとに鎖を始める。根に子が2つ以上あるとき、`multiChildType`が無視（0）なら根は動かさず、それ以外なら根は最初の子と1本の鎖になる。末端は、`endpointPosition`があれば、その位置に作った点を尾として動かし、なければ尾として動かさない。骨1本だけの鎖は動かないので作らない。2つのPhysBoneが同じ骨を動かすときは、先のものが持つ。
- 値の写し方（純粋関数`VrchatSpringBones.ToJoint`、仮の式。決定記録2026-11-29）：
  - `stiffnessForce` = 4 × `pull`（advancedの積分のときは + 2 × `stiffness`）
  - `dragForce` = 1 − `spring`（0.05〜0.95に収める）に、`immobile`の分だけ0.95へ近づけた値（半分まで）
  - `gravityPower` = 2 × `gravity` × max(1, `stiffnessForce`)、向きは下
  - 半径 = `radius` × 根の世界の拡大率
  - 角度の上限：Angle → Cone、Hinge → Hinge、Polar → Spherical（度をラジアンへ）。`limitRotation`は上限の向き。
  - 曲線（`pullCurve`等）は使わず、値だけを使う。
- PhysBoneColliderは、球とカプセルをSpringBoneのコライダーへ写す（`ToCollider`）。カプセルの高さは両端の丸みを含み、軸は`rotation`で回したY。`insideBounds`は内側の形にする。平面は写さない。コライダーがプレハブで足したGameObject（骨の下に置いた当たり判定等）にあれば、そのGameObjectを、プレハブの位置、回転、拡大率で作る。
- 実行は、UniVRMのSpringBoneの実行の部品（`UniGLTF.SpringBoneJobs`。com.vrmc.gltfの中）を、Vrm10Instanceなしで使う（`FastSpringBoneBufferCombiner`、`FastSpringBoneScheduler`）。MMDのモデルと共通の`SpringBoneChains`（`VirtualVessel.Avatar.SpringBones`。`avatar-mmd-import.md` 7章）を通す。アバターごとに1つ持ち、`Apply`の最後（姿勢、表情の後）に、そのFrameの時間（1/20秒まで）だけ進める（`avatar.md` 8.3）。モデルの根元が1フレームで0.5 mより大きく動くか30度より大きく回ったときは、動いたのでなく置き直されたとみなし、揺れをそこから始め直す（`Jumped`）。読み込んだ後にカメラへ向けて回したモデルでは、ウサギのアバターのコートが腰の上まで跳ね上がった（`avatar-mmd-import.md` 7章）。

### 6.7 シェーダーの見分け（[3]）

| 系統 | 見分け方 | 見た目の記述への写し方 |
|---|---|---|
| lilToon | シェーダーのGUIDがlilToonのもの、または`_lilToonVersion`のプロパティがある | ほぼそのまま。主な値（色、画像、影の色と強さ、リム、輪郭線、Cull、透明の形）を写し、lilToonのMaterialを作る |
| VRChatの標準 | VRChatのSDKのシェーダー（Toon Lit、Standard Lite等）のGUID | Toon Lit → 影のないlilToon、Standard Lite → 影の弱いlilToon |
| Poiyomi | ロック済みのシェーダー（パッケージの中の`.shader`の名前が`Poiyomi`で始まる）、または`_Poi`で始まるプロパティ | 色、画像、影の色、リム、輪郭線、Cullを、lilToonへ近似する。完全には同じにならない |
| Unityの標準 | 組み込みのシェーダー（`0000000000000000f000000000000000`、fileId 46等） | 色と画像だけ、影の弱いlilToon |
| MToon | MToonのGUIDまたはプロパティ | MToonのまま（VRMと同じ） |
| Unityちゃんトゥーンシェーダー | `_utsVersion`のプロパティ、または`_BaseColor_Step`と`_ShadeColor_Step`の両方（2.0.7より前のUTS2） | lilToonへ近似する（`UnityChanToonLook`）。主な色と画像、1影と2影をlilToonの2つの影として同じ段と幅で（どちらもハーフランバートで段を付ける）、`_Use_BaseAs1st`のときは影を主な画像に重ね、輪郭線（幅はミリメートル → lilToonのセンチメートル）、Cull、切り抜き。リムライト、ハイカラー、天使の輪は写さない。シェーダー自体は別配布で、Unityちゃんのパッケージには入っていない。UTS互換のシェーダーを同梱するのは後の提案とする（利用者の決定、2026-12-20） |
| 不明 | 上のどれでもない | `_MainTex`と`_Color`があれば使い、影の弱いlilToon。なければ灰色。読めないものの一覧に出す |

- シェーダーのGUIDは、各シェーダーの配布物の`.meta`から決まる値で、`VrchatScripts`と同じく定数として持つ。
- 報告では、どれだけ近く描けるかで系統をまとめる（`ShaderFamilies.Reported`。アバターと着せ替えで共通）：そのまま（lilToon、MToon）、近い（VRChatの標準、Unityの標準）、近似（Poiyomi、Unityちゃんトゥーンシェーダー）、不明。

### 6.8 口、瞬き、視線、表情

- 口：アバター設定の`VisemeBlendShapes`（15個、`v_sil`〜`v_ou`）のうち、`v_aa`、`v_ih`、`v_ou`、`v_e`、`v_oh`を、`Aa`、`Ih`、`Ou`、`Ee`、`Oh`にする。`lipSync`が形の対応でないとき（あごの骨で動かす等）は、口は動かさず、読めないものに出す。
- 瞬き：`eyelidType`が形（2）のとき、`eyelidsSkinnedMesh`の`eyelidsBlendshapes`の最初（閉じる）を`Blink`にする。2番目と3番目は上と下を見るときのまぶたで、左右別の形ではない（確かめた5体の値から）。そのため`BlinkLeft`、`BlinkRight`は作らない。
- 視線：`customEyeLookSettings`の左右の目の骨と、5つの向き（正面、上、下、左、右）の回転。横は正面から左右の回転へ`|yaw|`だけ寄せ、縦は正面との差の回転を`|pitch|`だけ足す。目の骨がない、または5つの向きがすべて同じときは、Humanoidの`LeftEye`、`RightEye`を、Unityの目の筋肉の既定の範囲（左右20度、上15度、下10度）で回す。どちらもなければ動かさない。
- 表情：表情の`.anim`（SkinnedMeshRendererのBlendShapeの曲線）を候補として並べる。最初の鍵の値の組を、1つの表情とする。`Happy`等への割り当ては、名前から推す（smile、angry、upset、sad、cry、surprise、omg、relax、笑、怒、悲、泣、驚等。`_off`で終わる名前は外す）。同じ表情の候補が複数あれば、合った語の順、短い名前の順に試し、このモデルの形を1つでも動かす最初のものを使う（同じパッケージのほかのアバター用のクリップを避けるため）。利用者が直すのは、セットアップ画面と一緒に作る。
- 重ね方：各形の値は、プレハブが与える値から、各表情の目標へ、その表情の重みだけ動かし、0〜100に収める（`VrchatAvatarExpressions.Mix`）。クリップは、変えない形にもプレハブと同じ値を書くことが多いため、プレハブの値からの差で重ねる。口と瞬きの目標は100。
- 見つける：口と瞬きのメッシュ、目の骨は、アバター設定が指すモデルのFile IDで、組み立てたモデルから探す（6.4）。クリップの`path`は、アバターの根からの経路で、モデルが根の下にあるときは先頭のモデルの名前を外して探す。
- アバター設定がないとき（6.2）は、口と瞬きを、モデルのBlendShapeの名前から推測する（`FaceShapeGuess`。利用者の決定、2026-12-20）。名前は、最後の点より後ろ（FBXの書き出しは、その前に形のまとまりを付ける。`blendShape1.MTH_A`）を、大文字小文字を区別せず、作者が母音の前に付ける頭（`vrc.v_`、`MTH_`、`mouth_`、`口_`等）を除いて比べる。口は、母音の形がいちばん多いメッシュ（2つ以上。a/aa/あ、i/ih/い、u/ou/う、e/ee/え、o/oh/お）。瞬きは、いちばん順位の高い名前（`blink`、`まばたき`、`目閉じ`が先、次に`eye_close`やUnityちゃんの`EYE_DEF_C`のように閉じると名付けた目の形。片目、ウインク、半目の形は選ばない）で、同じ名前を持つすべてのメッシュを閉じる。別のメッシュのまつ毛も目と一緒に閉じるため。目はHumanoidの目の骨で動かす。表情のClipは上と同じく名前で探す（Unityちゃんの`smile1@unitychan`、`angry1@unitychan`）。推測は、利用者が顔の設定で直す。
- 顔の形の名前が、今の部位ごとの対応（`FacePartProfile`、`avatar.md` 7.4）に合えば、VRMと同じく部位ごとに動かす。

### 6.9 見た目の記述（MaterialLook）

```csharp
public sealed class MaterialLook
{
    public ShaderKind Shader;          // LilToon, MToon
    public Color BaseColor;
    public TextureRef MainTexture;     // 素材のGUIDとScale/Offset
    public Color ShadeColor;
    public float ShadowStrength;       // 0〜1
    public float RimStrength;
    public Color RimColor;
    public float OutlineWidth;         // 0で輪郭線なし
    public Color OutlineColor;
    public CullMode Cull;
    public AlphaMode Alpha;            // Opaque, Cutout, Transparent
    public float Cutoff;
    public Color Emission;
    public TextureRef EmissionTexture;
}
```

- マテリアルのキーは、元のマテリアルの素材のGUID（パッケージの中で変わらない）。FBXの中のマテリアルで、パッケージの側にないものは「FBXのGUID + マテリアルの名前」とする。
- 利用者の上書き（`MaterialLookOverride`）は、変えた項目だけを持つ。作者の新しい版を取り込み直しても、キーが同じなら残る。

### 6.10 マテリアルを作る（VrchatLook）

- `AvatarShaderCatalog`（ScriptableObject）が、アプリが持つシェーダーを参照する。参照しておくと、Buildに含まれる（`Shader.Find`だけでは消えることがあるため）。
- lilToonは、URPで使う種類だけを入れる（不透明、Cutout、半透明、輪郭線つき）。ラメ等の使わない機能は、lilToonの設定で切ってBuildを小さくする。
- lilToonのBuildの前の最適化（Buildのシーンのマテリアルが使わない機能を切る）は、`LILTOON_DISABLE_OPTIMIZATION`（StandaloneのScripting Define Symbols）で止める。アバターは実行中に読み込むため、最適化が効くと輪郭線やMatCap等がPlayerから消える。機能を減らすときは、`lilToonSetting.json`で決める。
- 画像は、`.meta`の設定（sRGB、繰り返し、Filter、最大の大きさ）に合わせて読み込む。PNGとJPEGはUnityが読み、TGA（Unityちゃん等の古いパッケージ）は`TgaImage`が読み込みのThreadで読む：フルカラーとグレー、そのままと連長圧縮、8、24、32ビット、1辺4096ピクセルまで、どの読み取りもファイルの長さと照らして確かめる。PSDは読めないものの一覧に出す。`VrchatLook.IsReadableImage`が、Loaderと報告で共通の1つの一覧である。
- 実装（2026-11-29、`VrchatMaterialLooks`、`VrchatLook`、`AvatarShaderCatalog`）：
  - lilToonのマテリアルは、シェーダーのGUID（lilToon 2.4.1の`.shader.meta`の値を定数で持つ）から種類（通常、Cutout、半透明、それぞれの輪郭線つき。Lite、1パスと2パスの半透明は近い種類へ）を決め、保存された値（数、色、画像と繰り返し）と描く順（`m_CustomRenderQueue`）をすべてそのまま写す。シェーダーにない値は飛ばす。知らないGUIDのlilToonは、保存された`_TransparentMode`で決め、輪郭線はなしとする（どのマテリアルも輪郭線の値を持つため、値からは分からない）。
  - ほかのシェーダーは、主な画像と色、`_Cutoff`、`_Cull`、発光（画像と色があるとき）だけを写す。描き方（不透明、Cutout、半透明）は、マテリアルの`RenderType`の印、なければ描く順（2450からCutout、3000から半透明）、なければPoiyomiとUnity標準の`_Mode`で決める。描く順だけでは誤る（アバターCのまつ毛は半透明だが、作者が2001に置いている）。作者の描く順は残す。VRChatのToon Litは影なし、Poiyomiは影の強さ0.6、Unityの標準と不明は0.3。
  - 法線の画像は、そのまま（Linear）読む。lilToonはPCで`a × r`と`g`から法線を求めるため、アルファが1のPNGでも正しく読める。
  - シェーダーは、`Resources/AvatarShaderCatalog.asset`が参照し、Buildに含める。見つからないときはURPのUnlitで画像と色だけを描く（アバターは見える）。リリースのBuildで含まれるかは、まだ確かめていない。
  - 確かめた5体で、すべてのマテリアルがlilToonで描かれた（アバターAは輪郭線つきの2つ、アバターCのまつ毛は半透明、シャツはCutout）。

### 6.11 Avatar Profile（追加の項目）

```json
{
  "schemaVersion": 1,
  "format": "vrchat",
  "formatVersion": "1",
  "sourceFileName": "avatar-a_ver1.0.unitypackage",
  "vrchat": {
    "prefabGuid": "…",
    "prefabName": "AvatarA",
    "expressions": { "happy": "smile", "angry": "angry" },
    "hiddenRenderers": [ "Clothing/Scarf" ]
  },
  "appearance": {
    "<materialKey>": { "shadowStrength": 0.2 }
  }
}
```

- `schemaVersion`は1のまま。知らない項目を残す今の決まり（`avatar.md` 6.3）で、古い版のアプリでも壊れない。古い版のアプリは`format: vrchat`を読めないので、「読み込めないアバター」として出す（勝手に消さない）。
- `appearance`は、VRMのアバターでも使う。
- 実装（2026-11-29）：`vrchat.expressions`は、表情の名前の小文字（`happy`等）からクリップの名前へ。空の名前は「使わない」、書いていない表情は名前から推したもの。揺れものの調整`sway`（`softness`、`weight`、どちらも-1〜1、0が作者の設定のまま）を足した。VRMのアバターでも使う。`AvatarService`が、表示中のアバターのProfileを持ち、変えるたびに1秒待ってから書く（`ConfigSaveScheduler`）。アバターを切り替えるときと終了するときに、待っている分を書く。登録を解除するときは書かない。`prefabGuid`、`prefabName`、`hiddenRenderers`、`appearance`はまだ使わない。
- 揺れの調整の式（純粋関数`SwayTuning.Apply`）：柔らかさは係数2^(1.5×softness)で、硬さを割り、減衰の「残す動き」（1 − drag）に掛ける。重さは、重力に weight × max(硬さ, 0.5) を足す（0より下げない）。減衰は、調整がなくても0.05より下げない（`SwayTuning.MinDrag`）。減衰のない関節は、一度揺れるといつまでも揺れ続け、減衰0で書き出されたotoha-chanのコートが、立っているだけで最大で秒速0.19 mで揺れ続けた（利用者の依頼、2026-12-23）。0.05はVRoidの値で、ほかの登録済みのアバターの最小、PhysBoneを読むときの最小（`VrchatSpringBones.ToJoint`）と同じである。VRChat向けアバターは揺れものの結合バッファーへ、VRMはUniVRMの`SetJointLevel`へ書く。
- 部位ごとの調整（利用者の決定、2026-12-06。例：耳はそのまま、髪だけ柔らかく）：`sway.parts`は、部位の名前ごとに、その部位の`softness`と`weight`を持つ。全体に足し、-1〜1に収める（`SwayTuning.For`）。揺れものの鎖の部位は、最初のボーンの名前から番号と左右を除いたもの（`SwayParts.KeyOf`：`髪1_L`と`髪2_R`は`髪`、`Hair_01_L`は`Hair`、`左耳`は`耳`）で、どの形式でも同じ。名前は作者が付けたもので、翻訳しない。ただし胸の鎖（名前に`Bust`、`breast`、`胸`、`おっぱい`等を含み、リボン、フリル、`胸元`等の身に着けるものの名前を含まないもの）は作者の名前で並べず、アプリの部位`SwayParts.Other`（`_other`。画面では「その他」）にまとめる。胸の揺れはセンシティブな話題のため、画面では名前を出さず、探す人だけが調整できる隠し機能とする（利用者の決定、2026-12-23）。`_other`は区切りで始まるため、ボーンの名前から出ることはない。それより前に胸の部位を名前で書いた設定は、読むときに`_other`へ移す（`SwayTuning.Normalized`。その名前はもうどのモデルからも出ないため。複数あれば名前の順で最初のもの、`_other`がすでにあればそれを使う）。`IAvatarSway.SwayParts`は、モデルの部位をモデルの順に並べ、`_other`は最後に置く。書かれていない部位と0に戻した部位は全体と同じに揺れ、書き込まない。使っているモデルにない部位も残す（衣装で戻ることがあるため）。`schemaVersion`は1のまま：`parts`のない設定ファイルは前と同じに読め、古い版は知らない項目として残す。
- 「その他」の柔らかさ（利用者の確認、2026-12-24：100%でも違いが分からない。その後、急に止まるのが気になる。その後、モーション中の揺れとその後の揺れ返しのつながりが物理的に不自然）：`_other`の部位ごとの柔らかさは、0より上では値を柔らかくせず、見せる揺れを、体の動きに振られる独自のばねとして描き、広げる（`SwayTuning.SwingOf`：1で4倍、`SwayTuning.MaxSwing`。`SwayTuning.RingOf`：見せる揺れが揺れの計算の振れからそのばねへ移った割合。0.25からすべて）。SpringBoneは関節を回すだけで、試したMMDモデルの胸のメッシュはその関節に頂点ごと最大0.6の重みでしか付いていないため、柔らかくしても立っているときに0.5 mm動くだけで、モーション中はかえって小さくなった。
  - 揺れを計算した後に、その部位の各鎖の最初の関節（親がその部位の関節でないもの）を、見せる振れの向きに回す（`DrawnSway`）。その下の関節は、揺れの計算が置いた回転のまま付いていく（試したVRoidのモデルで、2番目の関節にも独自のばねを持たせると、最初の関節と同じ速さで揺れて、揺れるたびに大きくなった）。振れは、関節が休む向きからの回転で、ワールドでの回転ベクトル。休む向きは、剛さで親の下の元の向きへ、重さで下へ引かれて釣り合う向き（`SwayRest`）。
  - 体に振られる（`SwayWidening.Moved`、`SwayWidening.Thrown`）：休む向きに伸びた、鎖の長さ（各尾までの長さの和）のてこの先は、体とともに動く。直近のフレームでのその加速度（フレームの実時間で求める）が、振れを加速と逆向きに、ばねが支える分だけ振る（加速度÷（ばねの剛さ×てこの長さ））。そのため胸は、体が動き出すと遅れ、一定の速さで動く間は休み、止まると揺れ続ける。以前は、見せる振れが揺れの計算の振れを追っていた。試したMMDモデルは1フレームごとの抵抗が0.6で、水の中のように体が動く間ずっと尾を引き留めるため、揺れの計算の振れは体の速さに従い、その後に描く揺れ返しは、動く間も止まるときも、体の動きから揺れの1/4周期（140〜260 ms）遅れていた（利用者は、両者がつながらないと感じた）。体に振られるようにすると、ばねに付いた重りの物理どおりに、モーション中は遅れ0 msで動く（相関0.97〜1.00。以前は0.66〜0.79）。
  - 揺れ返し（`SwayWidening.Rung`）：ばねは1秒に1.5回（`SwayTuning.RingHertz`）揺れて1秒（`SwayTuning.RingSeconds`）で1/10になる。2〜3回揺れ返して約1秒で止まる（利用者の決定、2026-12-24）。1フレームの間は目標が動かないとした厳密な解なので、フレームレートによらず同じに揺れる。1フレームは、揺れの計算と同じく1/20秒までとして数える。振れは90度（`SwayWidening.MaxSwingDegrees`）まで。始まってから最初の2フレームと、てこの先が秒速10 mより速く動いたフレーム（モデルを別の場所に置いた、一度に向きを変えた）は振らず、揺れ返しはそのまま続く。揺れの計算の値（剛さ、抵抗）を変えて揺れ返させると、モデルによって揺れが2〜15倍になったため、値は作者のままとし、見せる姿だけを揺れ返させる。
  - 広げ方（`SwayWidening.Reach`、`SwayWidening.Envelope`、`SwayWidening.Widening`、`SwayWidening.ShownAngle`）：その瞬間の角度ではなく、揺れが届く大きさで広げる。届く大きさは、ばねが今の動きをすべて使って振れる角度（エネルギーから求める）で、1回の揺れの間は変わらない。大きくなるときはすぐ（0.05秒）、小さくなるときはゆっくり（0.5秒）追う。届く大きさが小さい揺れは倍率どおりに広げ、大きい揺れに足すのは20度（`SwayWidening.MaxExtraDegrees`）まで。見せる角度は50度（`SwayWidening.MaxDegrees`）へなめらかに近づき、超えない。その瞬間の角度で広げた（小さいうちは倍率どおり、40度の上限へ近づける）ときは、ダンスで揺れが8〜15%の時間上限に張り付き、1/10秒で反対側へ移った。1秒に1.5回揺れるばねにはできない速さである。届く大きさで広げると、1回ごとの揺れが丸い形と速さを保つ（上限に張り付くのは0.6%の時間）。
  - 柔らかさが0と0.25の間では、関節を、揺れの計算が置いた向きと独自のばねが振る向きの間に描く。
  - 柔らかさ1で最初の関節を測った結果（2026-12-24。以前に描いた振れ→今。試したMMDモデル、試したVRoidのモデルの順）：ダンスでの最大は48→43度、29→41度。歩きは7.5→19度、4.9→16.5度。立って待つモーションは7.5→6.9度、1.5→5.3度。トラッキングの録画は95パーセンタイルで3.1〜3.3→3.0〜4.7度、1.2〜1.7→4.5〜8.2度。放っておいた揺れ返しは1.0〜1.1秒で1/10になる。
  - 変えるのは見せる姿だけで、次に揺れを計算する前に、各関節を揺れの計算が置いた向きに戻す（`DrawnSway.Restore`）。UniVRMは関節の状態を自分の尾の位置に持つが、読んだ骨（鎖の末端、コライダー）の向きをすべて読んだまま書き戻すため、広げたままにすると、その下の末端が毎フレームさらに回った（試したVRoidのモデルで、立って待つモーションでも鎖の末端が160度回った）。`DrawnSway.Reset`は揺れ返しを初めからやり直す（揺れの計算をやり直すとき、たとえばモデルを別の場所に置いたとき）。
  - VRMは再生中、UniVRMが全モデルの揺れをLateUpdateの実行順11010で動かすため、その後（実行順11011、`VrmSwayWidener`）で描く。それ以外（unitypackage、MMD、再生していないときのVRM）は揺れを動かした直後に描く。
  - 0より下（硬く）は他の部位と同じに働き、全体の柔らかさでは広げも揺れ返しもしない。
- 表情のクリップ：顔の形を動かすクリップをすべて読み、このアバターの形を1つでも動かすものを選択肢にする（`IAvatarExpressionChoices`）。選び直すと形の表を作り直し、使わなくなった形はプレハブの値へ戻す。選べる表情は、トラッキングが動かす喜び・怒り・悲しみ・驚きの4つ。

### 6.12 サムネイル

- パッケージに、アバター設定の名前に近い画像（`thumbnail`、`icon`等の名前のPNG）があれば使う。なければ、読み込んだアバターを正面から写して作る（アプリの中だけ）。

### 6.13 規約の注意

- VRChat向けのアバターには、VRMのような決まった形の利用条件がない。確認のダイアログで「このアバターの利用規約（BOOTHのページ等）で、VRChat以外のアプリでの使用や配信が認められているか確かめてください」と出す。
- パッケージの中に利用規約らしいファイル（名前に`利用規約`、`terms`、`license`を含む`.txt`、`.md`、`.pdf`）があれば、その名前を示す。中身は開かない（`.pdf`等を解析しない）。
- 判断は利用者にまかせ、登録は止めない（`avatar.md` 6.4と同じ）。

### 6.14 コンストレイント

- VRChatのコンストレイント（Position、Rotation、Parent、Aim）は、値を読み、揺れものの前に毎Frame当てる。最初の版は、RotationとParentだけを作り、ほかは読めないものに出す。
- 実装（2026-11-29）での違い：確かめた5体に、VRChatのコンストレイントは1つもなかった。そのため、元の骨（Sources）の書き方を確かめられず、VRChatのコンストレイントは、どの種類もまだ当てずに読めないものに出す（`VrchatScripts.IsSupported`）。見本が手に入ったら作る。
- 代わりに、アバターCが使うUnity自身の`RotationConstraint`（Class ID 1818360609）を当てる（`VrchatMotionSetup`が読み、`VrchatConstraints`が当てる）。式はUnityと同じ考え方：元の骨の世界の回転を重みで混ぜ、親の空間に直して`m_RotationOffset`を掛け、`m_AffectRotationX/Y/Z`が切の軸は`m_RotationAtRest`の角度にし、全体を`m_Weight`だけ静止の回転から動かす。角度はUnityのオイラー角。無効なもの（`m_Enabled`、`m_Active`が0）は当てない。読み取りの報告では、Unityの回転コンストレイントを「骨の連動」に数える。

---

## 7. 見た目の設定

### 7.1 画面

- セットアップ画面のアバターのCardに「見た目」を足す（UIの設計は`docs/ja/ui/screens/setup.md`に書く）。
- マテリアルの一覧と、選んだマテリアルの主な値（シェーダー、色、影の強さ、影の色、リム、輪郭線）。値を変えると、すぐにアバターに反映される（プレビューはアバターそのもの）。
- 「自動に戻す」で、そのマテリアルの上書きを消す。
- メッシュの表示：Rendererごとに表示するかを選ぶ（最初から入っている衣装の出し入れ）。

### 7.2 保存

- 変えるたびに`avatar-profile.json`の`appearance`と`vrchat.hiddenRenderers`を保存する（今の表情の調整と同じく、少し待ってからまとめて書く）。
- 実装（2026-12-01、`VrchatAppearance`、`IAvatarAppearance`、`AvatarLookView`）：
  - `appearance`は、マテリアルのキー（パッケージの中のマテリアルのGUID）から、変えた項目だけの`MaterialLookOverride`（`shader`は"toon"、"lit"、"simplelit"、"unlit"の名前、`shadowStrength`、`outlineWidth`、`rimStrength`）へ。メッシュの表示は、`vrchat.hiddenRenderers`ではなく`vrchat.meshes`（アバターの下の経路から、表示するかの真偽）とした。プレハブが隠しているものも出せるようにするため。
  - シェーダー：トゥーンは作者のlilToonのマテリアルそのもの（戻すと元どおり）。Lit、Simple Lit、UnlitはURPのマテリアルを1度だけ作り、主な画像、色、描き方（Cutout、半透明）、Cullを写す。色の変更は、色を選ぶ部品ができてから。
  - lilToonの値：影の強さは`_UseShadow`と`_ShadowStrength`、輪郭線の太さは`_OutlineWidth`で、0より大きいと輪郭線つきの種類へ替える。リムライトは`_UseRim`と`_RimColor`のアルファ。作者の値は、影が切なら0、輪郭線つきでなければ0、リムが切なら0として出す。
  - メッシュ：プレハブが動かないようにしたGameObjectは、出すときに動かし、隠すときに元へ戻す。

---

## 8. State / Lifecycle

### 8.1 登録

6.2のとおり。中身の読み取りと確かめの組み立ては別のThreadとMain Threadで分ける。取り消しで一時Folderを消す。

### 8.2 読み込み（VrchatAvatarLoader）

1. `.cache/`を確かめ、なければ`source.unitypackage`から作る（別のThread）。
2. プレハブを開き、入れ子を解く（[4]）。VRChatのアバター設定を読む（[2]）。
   - 入れ子のプレハブのObjectへの参照は、Unityが書くとおり`(元でのID ^ インスタンスのID) & long.MaxValue`のIDを使う。最上位のbitが消え、モデルのIDは最上位のbitが立ちうるHashなので、両方の候補を試す（`UnityFileId.InSource`）。人型でないモデルの`.meta`にはObjectの一覧がないため、FBXから求めたID（6.4）を解く側に渡す（`PrefabResolver.KnowModelObjects`）。Modular Avatarの衣装のプレハブVariantで見つかった（2026-12-04）。
3. FBXを読む（[5]、Nativeは別のThread、Objectの作成はMain Thread）。
4. プレハブの上書き（位置、回転、名前、表示、マテリアル）をFBXの木に当てる。参照はfileIDで解く（6.4）。解けない上書きは、Unityと同じく無視する。
   - 実装：`PrefabModifications`（[4]）が、プレハブとその元のプレハブ（Variant、入れ子）の`m_Modifications`のうち、モデルのObjectを指すものを、内側のプレハブから順に集める（外側の値が勝つ）。`VrchatModelOverrides`（[2]）が、名前、表示（`m_IsActive`）、位置・回転・拡大率、Rendererの有効、BlendShapeの重み、マテリアルの枠を当てる。
   - 根の`Animator`への上書きなど、使わない項目は数えて捨てる。今のFBXにない対象への上書きは、FBXを作り直す前に残った古いものとして、Unityと同じく無視し、数を記録する（アバターCで38件）。
5. Humanoidの骨格（6.3）、表情（6.8）、揺れもの（6.6）、コンストレイント（6.14）を作る。
6. 見た目（[3]、6.10）を作り、利用者の設定を当てる。
7. 非表示のまま`IAvatarModel`として返す（今のVRMと同じ。置くのは`AvatarService`）。

2段目の実装（2026-11-28、`VrchatAvatarLoader`）での違い：

- パッケージは、読み込みのたびに一時Folderへ展開し、読み終えたら消す。`.cache/`（6.1）はまだ作らない。確かめた5体は、展開を含めて0.2〜1.1秒で読み込めた（15章の目標の5秒より短い）。
- アバターは、パッケージの最初の完全版（`VrchatPackageScanner`の順）とする。利用者の選んだもの（6.2）をProfileに残すのは、登録の画面と一緒に行う。
- 見た目は仮のもの：各マテリアルの`_MainTex`（または`_BaseMap`）の画像と`_Color`を、URPのUnlitで見せる。枠のマテリアルは、Unityと同じく、プレハブの枠の上書き、なければモデルの`externalObjects`の差し替えで決める。
- 骨格は`HumanoidRig`で作り、`.meta`のT姿勢にしてから返す。口、瞬き、表情、視線は3段目で足した（6.8）。揺れものとコンストレイントは4段目で足した。体の測定（`BodyShape`）は、VRMと共通の`AvatarBodyMeasure`で、T姿勢のまま、プレハブが見せているメッシュだけで行う（2026-11-30。なかったときは身長が標準の値になり、配信の枠が小さなアバターに合わなかった）。

### 8.3 毎Frame

今のVRMと同じ順（`avatar.md` 8.3）。姿勢 → 表情 → コンストレイント → 揺れもの。

---

## 9. Thread / async

- unitypackageの展開、YAMLの読み取り、番号の計算、ufbxの読み取りは別のThreadで行う。UnityのObject（Mesh、Texture、Material、Transform）の作成はMain Threadで、1Frameあたりの時間の上限を決めて分ける（VRMのLoaderと同じ）。
- Nativeのufbxは、1つのSceneを1つのThreadだけが触る。読み終えたら、C#へバッファーを写してSceneを解放する。
- 取り消し（`CancellationToken`）は、各段階の間で確かめる。取り消したら、作りかけのObjectを消す。

---

## 10. 設定

| 値 | 既定 | 理由 |
|---|---|---|
| パッケージの大きさの上限 | 2 GB | BOOTHの大きなアバター（衣装込み）でも収まる |
| 展開の合計の上限 | 4 GB | 圧縮爆弾を止める |
| 1つの素材の上限 | 512 MB | |
| 素材の数の上限 | 100,000 | |
| 圧縮率の上限 | 1:200 | 圧縮爆弾を止める |
| YAMLの1文書の上限、入れ子の深さ | 64 MB、64段 | |
| FBXのメモリーの上限（ufbx） | 2 GB | |
| 画像の大きさの上限 | 8192 px | |

上限は、確かめた5体と人気の有料アバターの大きさを測って見直す（15章）。

---

## 11. ログ・診断

- 登録と読み込みで、`AvatarImportReport`を作る：読めたもの（骨の数、口の形、瞬き、表情の候補の数、揺れものの数、マテリアルの系統ごとの数）と、読めないもの（Modular Avatarの部品、知らないシェーダー、読めない画像、解けない参照、コンストレイントの種類）。
- 利用者には、読めないものを、分かる言葉で短く見せる（例：「別売りの衣装（Modular Avatar）は、まだ使えません」）。
- 開発者のログには、報告の全体、パッケージのSHA-256、各段階の時間を書く。アバターのファイルの中身（画像等）はログに書かない。

---

## 12. エラー処理・復旧

| 起きること | 利用者に見せること | 動き |
|---|---|---|
| unitypackageでない、壊れている | 「ファイルを読めませんでした。unitypackageか確かめてください」 | 登録しない |
| VRChatのアバターが入っていない | 「VRChat向けのアバターが入っていません」 | 登録しない |
| 人の骨の対応がない（Generic） | 「人の形の骨の設定がないため使えません」 | 登録しない |
| 上限を超える | 「ファイルが大きすぎます」 | 登録しない |
| 一部のマテリアル、画像、揺れものが読めない | 登録の確認で、読めないものとして見せる | その部分を除いて使う |
| キャッシュが壊れている | 見せない | 消して作り直す |

- 失敗しても、それまでのアバターのまま配信を続ける（`avatar.md` 5.1）。

---

## 13. セキュリティとプライバシー

- unitypackageは信頼できない入力として扱う（方式設計7.3）。
- 展開：tarのエントリーは、通常のファイルだけを受け付け、名前の最初の部分が32桁の16進数（GUID）であることを確かめる。`pathname`は表示と見分けのためだけに使い、ファイルのPathには使わない。展開先は`.cache/<GUID>/asset`だけで、フォルダーの外を指す名前（`..`、絶対Path、リンク）は断る。
- 上限（10章）を超えたら、その場で止めて一時Folderを消す。
- 中の`.cs`、`.dll`、`.shader`は、読まず、コンパイルせず、実行しない（シェーダーは名前とGUIDで見分けるだけ）。
- YAMLは、Unityの形式の範囲だけを読み、別名（anchor、alias）による展開の爆発を起こさない読み方にする（`&`はfileIdとしてだけ扱う）。
- ufbxは、壊れたファイルへの耐性を重視して作られた部品である。メモリーの上限を渡し、読み取りの失敗は例外ではなく結果として返す。Nativeの中で落ちないことを、壊したファイルでTestする（14章）。
- ファイルは利用者のPCの中だけに置き、どこへも送らない。

---

## 14. テスト方針

| Test | 種類 | 内容 |
|---|---|---|
| `UnityFileIdTests` | EditMode | 公開されたXXH64の値と一致する（`Xxh64_*`）。 自作の小さなFBX（Repositoryに入れる、Apache-2.0）をEditorで読み、`AssetDatabase`の番号と、計算した番号がすべて一致する。一番上の骨が1つのもの、同じ名前の骨があるものも作る |
| `UnityPackageReaderTests` | EditMode | 自作のパッケージで、索引ができる。フォルダーの外を指す名前、リンク、上限超え、圧縮爆弾を断る |
| `UnityYamlTests` | EditMode | 文書の区切り、`stripped`、参照、入れ子、上限 |
| `PrefabResolverTests` | EditMode | 入れ子のプレハブと上書きの解き方 |
| `VrchatSpringBonesTests`、`VrchatMaterialLookTests`、`VrchatConstraintsTests`、`VrchatFaceTests` | EditMode | 値の写し方（純粋関数） |
| `VrchatAvatarReaderTests`、`VrchatAvatarLoaderTests`、`VrchatReferencePoseTests`、`PrefabModificationsTests` | EditMode | 自作の素材での読み取りと組み立て |
| `HumanoidPackageAvatarTests` | EditMode | アバター設定のないパッケージ：テスト用の骨組みを展開した人型のプレハブが候補に出て、それ自身のMaterialと、名前で見つけた瞬きで読み込める。変形しない箱だけのプレハブはアバターではない。アバター設定のあるパッケージは、そのアバターだけを出す。Unityちゃんの名前とよくある名前での推測 |
| `TgaImageTests` | EditMode | フルカラー、上からの連長圧縮、グレー。途中で切れた、カラーマップの、大きすぎる画像は断る |
| `FbxSceneLoaderTests`、`FbxReaderTests` | EditMode | 自作のFBX（`tests/samples/fbx`）を本Loaderと、Unityの読み込み（一時Folderへ写して`AssetDatabase`で読む）の両方で読み、木と並び、Transform、Rendererの種類、メッシュの名前、Submesh、マテリアル、骨、バインドポーズ、BlendShapeが一致する（許容差つき）。名前の付け直しと並べ替えの純粋関数 |
| `vv_model_tests` | Native | 同じ場面の2つの座標系のFBXが、Unityの空間で同じになり、そのテイクの取り出しも同じになる（腕の回転、腰の上がり、フレームレート、テイクの長さ）。壊したFBX（途中で切ったもの、書き換えたもの）で落ちず、失敗を返す |
| `FbxAnimationTests` | EditMode | Managedの側からのアニメーションのAPI：`FbxReader`と同じ節の名前、テイク、取り出し、断ること、破棄の後の使用 |
| （未実装）`VrchatAvatarFixtureTests` | PlayMode（Explicit） | 開発者のPCにあるアバター（Repositoryの外。決定記録の5体）で、登録から表示まで通る。読めたもの・読めないものの報告を記録する。今は下のFBXの比べと、アプリでの手動の確認で代えている |
| `VrchatFbxComparisonTests` | EditMode（Explicit） | 開発者のアバターのパッケージ（`VV_VRC_PACKAGES`に`;`区切りで指定）の中のすべてのFBXを、`.meta`ごとUnityに読ませ、本Loaderと上と同じ項目で比べる。2026-11-28に5体（7つのFBX）で一致した（マテリアルは、パッケージのマテリアルへの差し替えがあるため比べない） |

- アバターのファイルはRepositoryに入れない。自作の素材だけを入れる。

---

## 15. 性能

- 目標：登録は、10万ポリゴン程度のアバター（キャッシュなし）で10秒以内。2回目からの読み込み（キャッシュあり）は5秒以内。毎Frameの適用は、VRMと同じ目標（0.3 ms、`avatar.md` 15章）に、コンストレイントと揺れものを加えて測る。
- 読み込み中に配信の映像が止まらないこと（1Frameあたりの作成の時間の上限）。
- 確かめた5体で測り、決定記録に残す。

---

## 16. Directory / Namespace と依存

```text
Assets/VirtualVessel/Avatar/
├─ Runtime/Core/AvatarAppearance.cs  IAvatarAppearance、MaterialLookOverride、AvatarMaterialState、AvatarMeshState
├─ Runtime/Loading/Humanoid/    HumanoidRig（FBX単体でも使う）
├─ Runtime/Core/                BlendShapeFaceShapes、RigBones（VRMと共通）
├─ UnityAssets/                 VirtualVessel.Avatar.UnityAssets（[4]、noEngineReferences）
├─ Fbx/                         VirtualVessel.Avatar.Fbx（[5]）
│  └─ Plugins/x86_64/VirtualVessel.Model.Native.dll
├─ SpringBones/                 VirtualVessel.Avatar.SpringBones（SpringBoneChains。Mmd/と共通）
└─ Vrchat/                      VirtualVessel.Avatar.Vrchat（[1][2][3]。unitypackageからのモーションのUnityPackageMotionsも。アバター詳細設計7.12）

Packages/manifest.json          lilToon 2.4.1（MIT。UPMでGitのTag 2.4.1から入れる。変更しない）
ProjectSettings/lilToonSetting.json  lilToonの機能の設定

native/model/                   VirtualVessel.Model.Native（C、ufbxを包む）
├─ ufbx.json                    ufbxの版（v0.23.1）、コミット、SHA-256（rnnoiseと同じく取得して確かめる）
├─ include/vv_model.h           CのAPI
├─ src/
└─ tests/                       vv_model_tests（tests/samples/fbxを読む）

tests/samples/fbx/              make_test_fbx.pyが作るTest用のFBX（Apache-2.0）
```

- 依存の向き：`Vrchat` → `Avatar`、`SpringBones`、`UnityAssets`、`Fbx`、UniVRMの`SpringBoneJobs`と`Unity.Mathematics`（揺れもの。`VRM10`は使わない）。`Fbx`と`UnityAssets`は何にも依存しない（`Fbx`は、Avatarの型を使わずに済んだ）。
- ufbxとlilToonは、入れる変更の中でSBOMに記録する（CLAUDE.md 35）。`tools/native/build-model.ps1`でNativeのDLLを作る。

---

## 17. 未決事項

- 一番上のノードが1つだけのFBX（`.meta`の`preserveHierarchy`が切のとき、Unityはそのノードを根にまとめる）と、同じ名前の骨が並ぶFBXでの番号（6.4）。名前の付け直しは確かめた（6.5）。番号は、読み込みの組み立て（8.2）で確かめる。
- `bakeAxisConversion`を入れたFBX（6.5）。
- PhysBoneからSpringBoneへの写し方の式（6.6）。仮の式で実装した。VRChatでの動きと見比べて直す。
- UniVRMのSpringBoneの実行は、Vrm10Instanceなしで使えた（2026-11-29）。
- VRChatのコンストレイントの元の骨の書き方（6.14）。見本のアバターが手に入ったら確かめて作る。
- 揺れものの1Frameの時間：Burstなし（この開発PCのEditorの設定）で、アバターCの22本、45関節、コライダー9個が中央値0.36 ms。Burstありの値は測っていない（15章の目標0.3 ms）。
- Poiyomiの近似の細かさ（6.7）。
- 表情の候補の名前からの推し方（6.8）。語の一覧で、確かめた5体の喜怒哀驚が当たった（アバターCの驚きにあたるScaredは当てない）。利用者が直す画面は未定。
- VRChatで常に流れる顔のアニメーション（FXの既定の表情）は再現しない。プレハブの値を通常の顔とする。
- 別売りの衣装（Modular Avatar）の着せ替え。
- ChilloutVR等、ほかのunitypackageの配布への広げ方（[1]と[2]を足す）。

---

## 18. 実装の順序

各段階で、そのTestを入れてCommitする（CLAUDE.md 29.2）。

1. **中身の読み取り：** [4]（`UnityPackageReader`、`UnityYaml`、`UnityFileId`、`PrefabResolver`）と、[2]の読み取りだけ。登録の画面で「入っているアバター」と「読めるもの・読めないもの」を出す（まだ描かない）。自作のFBXとパッケージのTest。
   - 実装の状況（2026-11-28）：[4]と[2]の読み取り、報告（`AvatarImportReport`）、候補の一覧は実装した。番号の計算のTestは、自作のFBXではなく、Unityから取り出した本物の番号で確かめた（自作のFBXのTestは2段目で足す）。登録の画面は2026-12-02に作った：`IAvatarVariantLoader`（`FindVariantsAsync`と、選んだアバターの`LoadAsync`）で候補を出し、使えるものが2体以上なら選ばせ、選んだものを`vrchat.prefabGuid`に残す。報告と利用規約らしいファイルの名前は`AvatarModelInfo`の`Report`、`TermsFiles`で登録の確認に渡す。問題は`NotPackage`、`NoAvatar`、`NotHumanoid`を足した。
2. **FBXの読み込み：** `native/model`（ufbx）、[5]、`HumanoidRig`。仮の見た目（`_MainTex`だけ）で表示し、トラッキングで動く。SBOMにufbxを足す。
   - 実装の状況（2026-11-28）：`native/model`（CのAPI、ハッシュを確かめるufbxの取得、NativeのTest、CI、SBOM、同梱のライセンス）は実装した。[5]（`FbxReader`、`FbxSceneLoader`）も実装し、自作のFBXと確かめた5体で、Unityの読み込みと一致した。`HumanoidRig`、プレハブの上書き（`PrefabModifications`、`VrchatModelOverrides`）、組み立て（`VrchatAvatarLoader`、仮の見た目）も実装し、確かめた5体が読み込めてT姿勢になった。`AvatarService`は`AvatarLoaders`で形式ごとのLoaderを選ぶ。登録は、unitypackageの先頭がgzipの印であること（2 GBまで）を確かめ、最初の完全版で確かめる。読めるもの・読めないものの報告を見せる登録の画面は、文章の校正の後に作る。残りは、アプリでの表示とトラッキングの確認。
3. **口、瞬き、視線、表情。**
   - 実装の状況（2026-11-29）：`VrchatFaceSetup`（アバター設定の顔の設定をFile IDで読む）、`VrchatExpressionClips`（クリップの読み取りと名前からの推し）、`VrchatAvatarExpressions`（重ね方と視線）を実装した。顔の形を名前で動かす部品は、VRMと共通の`BlendShapeFaceShapes`に移した。確かめた5体で、口の5つの形、瞬き、表情（各3〜4個）が見つかった。目は、アバターAとアバターCがアバター設定の回転、アバターDとアバターEがHumanoidの目、Seedは目の骨がなく動かない。アプリでの見た目の確認はまだ。
4. **揺れものとコンストレイント。**
   - 実装の状況（2026-11-29）：PhysBoneを読み（`VrchatMotionSetup`）、鎖に分けてSpringBoneの値へ写し、UniVRMのSpringBoneの実行で動かす（`VrchatSpringBones`）。プレハブで足したコライダーのGameObjectも作る。Unityの回転コンストレイントを当てる（`VrchatConstraints`）。確かめた5体で、揺れものは0〜22本作られ、外れたものはなく、揺らしても値が壊れなかった。アバターCの回転コンストレイント2つも当てた。アプリでの揺れ方の確認はまだ。
5. **見た目：** lilToonを入れ（SBOM）、[3]のlilToon、マテリアルの組み立て（`VrchatLook`）、見た目の設定の画面、メッシュの表示の選択。
   - 実装の状況（2026-11-29）：lilToonはUPMで入れた（決定記録）。マテリアルの写し方と組み立て（6.10の実装）は済み。`AppearanceBuilder`の名前は使わず、`VrchatLook`が組み立てる。見た目の設定の画面とメッシュの表示の選択は、2026-12-01に作った（`VrchatAppearance`、`AvatarLookView`。7.1）。
6. **ほかのシェーダー：** VRChatの標準、Unityの標準、Poiyomiの近似、MToon。
7. **ヘルプ：** VRMが同梱されていればVRMでもよいこと、規約の確かめ方。
