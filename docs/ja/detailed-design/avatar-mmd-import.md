# MMDモデル（PMX）の取り込み 詳細設計

## 1. 目的

本書は、MMD（MikuMikuDance）用に配られているモデル（PMX）を、配られているzipのままアプリの中だけで読み込む仕組み（方式設計7.3「MMDモデル（PMX）の読み込み」）の詳細設計を定義する。

本書で作る範囲は以下とする。

- zipの展開と、中のモデル（PMX）と規約らしいファイルの見分け
- PMXの読み取りと組み立て（Unity MMD Tools）
- 人の骨の対応、T姿勢の基準、口の形、瞬き、表情、視線
- MMDの骨の仕組み（回転の付与、IK。Unity MMD Toolsの実行部品）と揺れもの（剛体をSpringBoneで動かす）
- MMDに近い見た目にするための、マテリアルの補正
- 登録のときの報告（読めるもの、読めないもの、規約らしいファイル）

次は本書の対象外とし、後続の設計で扱う。

- モーション（VMD）の再生
- モデル独自のモーフの初期値（頬の斜線を消す等）と、利用者がモーフを選ぶ画面
- 材質モーフ、スフィアの加算・乗算の区別、エッジ（輪郭線）の細かな再現
- PMD（PMXより古い形式）と、zipでなくフォルダーのままのモデル

関連する方式設計：7.2〜7.4、7.6、7.11、6.9〜6.11 Data Root

関連する詳細設計：Avatar詳細設計（`avatar.md`）。本書は、その形式ごとのLoader（`avatar.md` 4章）の1つを定める。VRChat向けアバターの取り込み（`avatar-vrchat-import.md`）と、登録の報告の形を共有する。

決定の経緯：決定記録`docs/ja/decisions/avatar-mmd-import.md`（部品の選択、3体での確認、目と見た目で分かったこと、物理のSpringBoneへの置き換え）

参照した試作：なし。確かめた3体（Gene、Uka、羊のアバター）はRepositoryの外にあり、Repositoryには入れない。

### 全体像

```mermaid
flowchart LR
    Zip[".zip（利用者のファイル）"] --> Import["AvatarImporter<br/>確かめてData Rootへコピー"]
    Import --> Store["DataRoot/Avatars/&lt;AvatarId&gt;/model.mmd"]
    Store --> Loader

    subgraph Mmd["VirtualVessel.Avatar.Mmd"]
        Loader["MmdAvatarLoader"] --> Pkg["MmdPackage<br/>展開と見分け"]
        Loader --> UMT["Unity MMD Tools<br/>PMXImporter"]
        Loader --> Map["写し<br/>MmdReferencePose / MmdExpressions<br/>MmdMaterials / MmdReport"]
        Loader --> Sway["MmdSpringBones<br/>剛体からSpringBoneへ"]
    end

    Loader --> Model["MmdAvatarModel（IAvatarModel）"]
    Model --> Ctrl["AvatarController（今のまま）"]
```

---

## 2. 責務

| 責務 | 担当 |
|---|---|
| zipを確かめ、Data Rootへコピーし、登録する | Avatar（`AvatarImporter`、`AvatarFileCheck`。zipの見分けを足す） |
| zipの展開、名前の文字コード、読むモデルと規約らしいファイルの見分け | `MmdPackage` |
| PMXの読み取り、Unityの物の組み立て、MMDの骨の仕組み（回転の付与、IK） | Unity MMD Tools（`PMXImporter`と、その実行部品） |
| 人の骨の対応と、腰の骨がないときの代わり | `MmdAvatarLoader` |
| A姿勢の腕と指をT姿勢に直した基準 | `MmdReferencePose` |
| 口の形、瞬き、表情、視線 | `MmdExpressions` |
| トゥーンに合わせて影を付ける（トゥーンのない材質は影を消す） | `MmdMaterials` |
| 登録の報告 | `MmdReport` |
| 剛体と関節を、SpringBoneの鎖と当たり判定に変える | `MmdSpringBones` |
| 鎖をUnity MMD Toolsの後に毎フレーム動かし、利用者の揺れの調整を当てる | `MmdSpringBoneDriver`、`SpringBoneChains`（unitypackageと共通） |
| 1体の物を持ち、姿勢を当て、消す | `MmdAvatarModel` |
| 登録の確認の画面 | UI（アバターのCard。unitypackageと同じ確認の画面） |

---

## 3. Module境界

- Unity MMD Toolsの型（`PMXImporter`、`PMXBone`、`PMXMaterial`等）は、`VirtualVessel.Avatar.Mmd`の外へ出さない（方式設計3.5）。ほかのModuleとAvatarの残りは、`IAvatarLoader`と`IAvatarModel`だけを見る。
- `VirtualVessel.Avatar.Mmd`は、Applicationの組み立て（`ApplicationComposition`）で`AvatarLoaders`へ足す。VRMとunitypackageのLoaderと並ぶ。
- Unity MMD Toolsは、TGAの読み込み（6.10）、名前の扱い（6.11）、物理の書き戻し（7章。今は使わない）のほかは変更しない。合わない動き（物理、影）は、読み込んだ後に本Moduleの側で直す。
- SpringBoneは、unitypackageのアバターと共通の`SpringBoneChains`（`VirtualVessel.Avatar.SpringBones`）を通して、UniVRMのJobで動かす（`avatar-vrchat-import.md` 6.6）。UniVRMの型は、2つのLoaderとそのAssemblyの外へ出さない。

---

## 4. 主要ClassとInterface

| Class | 種類 | 役割 |
|---|---|---|
| `MmdAvatarLoader` | public、`IAvatarLoader` | 形式名`mmd`、拡張子`.zip`。展開、読み取り、写しをつなぐ |
| `MmdPackage`、`MmdPackageContents` | internal static / internal | zipの展開と、中身の見分け（純粋関数を持つ） |
| `MmdAvatarModel` | internal、`IAvatarModel`、`IAvatarSway` | 1体。Rig、Expressions、FaceShapes、揺れもの、表示、破棄 |
| `MmdReferencePose` | internal static | A姿勢の腕と指からT姿勢の基準を計算する（純粋関数） |
| `MmdExpressions` | internal、`IAvatarExpressions` | モーフと視線 |
| `MmdMaterials` | internal static | マテリアルの補正 |
| `MmdReport` | internal static | 登録の報告（純粋関数） |
| `MmdSpringBones` | internal static | 剛体と関節からSpringBoneの鎖を作る（値の換算と鎖の組み方は純粋関数） |
| `MmdSpringBoneDriver` | internal、MonoBehaviour | Unity MMD Toolsの後に（実行順10001）、鎖を毎フレーム動かす |
| `SpringBoneChains` | internal（`VirtualVessel.Avatar.SpringBones`） | SpringBoneの鎖と利用者の調整を動かす。unitypackageのアバターと共通 |

人の骨の姿勢は、FBXとunitypackageと同じ`HumanoidRig`、顔の形の調整は`BlendShapeFaceShapes`を使う。

---

## 5. Public API

外へ出すのは`MmdAvatarLoader`だけである（`IAvatarLoader`）。`AvatarService`への追加はない。登録、一覧、選択、削除は、ほかの形式と同じ操作で行う（`avatar.md` 5章）。

---

## 6. Data Model

### 6.1 アバターの保存（方式設計7.11）

- 配られたzipを、元のまま`DataRoot/Avatars/<AvatarId>/model.mmd`として保存する（`AvatarStore`は形式名を拡張子にする）。
- 展開したファイルと組み立てた結果は保存しない。読み込むたびに一時Folderへ展開し、読み終えたら消す。
- Avatar Profileの形式名は`mmd`、形式の版はPMXの版（`2.0`、`2.1`）。画面では形式を「PMX」と見せる。

### 6.2 登録

- `AvatarFileCheck`は、拡張子`.zip`のファイルを、先頭の`PK\3\4`（PKWARE APPNOTE 4.3.7）で確かめる。大きさの上限は、unitypackageと同じ2 GB（10章）。
- 登録では一度読み込み、人の骨がそろうこと、PMXが入っていることを確かめる。失敗したら登録しない（12章）。

### 6.3 zipの中身（MmdPackage）

- 名前の文字コード：UTF-8の印があればそのまま、なければUTF-8として正しければUTF-8、そうでなければShift_JISとして読む。日本の道具で作ったzipは、印なしのShift_JISが多いためである。
- 読むモデル：拡張子`.pmx`のファイルのうち、軽量版らしい名前（`light`、`lite`、`軽量`、`low`）でないもの、浅いもの、名前順の最初。
- 規約らしいファイル：拡張子が`.txt`、`.md`、`.pdf`、`.html`、`.htm`、`.rtf`で、名前に`readme`、`license`、`terms`、`利用規約`、`規約`、`はじめに`、`お読みください`、`ライセンス`等を含むもの。登録の確認で名前を見せる（6.9）。

### 6.4 人の骨の対応

- Unity MMD Toolsの骨の対応（MMDの標準の骨の名前による）を使う。
- 腰（`腰`）の骨がないモデルが多い。その場合は、上半身と足の両方を持つ一番近い親（`グルーブ`か`センター`）を腰とする（`CommonParent`）。
- 体と腕と足の15本（腰、背骨、頭、両腕の3本ずつ、両足の3本ずつ）がそろわないモデルは、人の形として使えないものとする。

### 6.5 基準の姿勢（MmdReferencePose）

MMDのモデルはA姿勢（腕が斜め下）で作られている。腕、下腕、手、指を、肩から外へ水平に向くように回したものを基準の姿勢（`avatar.md` 7.6のT姿勢）とする。PMXの骨は自分の回転を持たないため、骨の位置から向きを求める。体の大きさの測定（`AvatarBodyMeasure`）も、この姿勢で行う。

### 6.6 口、瞬き、表情

Unity MMD Toolsは、MMDの標準のモーフの名前を英語の名前に写す（`まばたき`→`blink`、`あ`→`aa`）。その名前で探す。

| 表情 | 探す名前（前ほど優先） |
|---|---|
| 瞬き | `blink` |
| 左目の瞬き | `winkLeft`、`leftWink`、`blinkLeft`、`leftBlink`、`wink`（MMDの`ウィンク`は左目を閉じる） |
| 右目の瞬き | `winkRight`、`rightWink`、`blinkRight`、`rightBlink` |
| 口（あいうえお） | `aa`、`ih`、`ou`、`ee`、`oh` |
| 喜怒哀楽驚 | `happy`、`angry`、`sad`、`relaxed`、`surprised` |

大文字と小文字は区別しない。同じモーフが複数のメッシュにあるときは、すべてに当てる。

### 6.7 視線（MmdExpressions）

- MMDのモデルの目の骨は、顔の中心寄りにあることが多い。目の骨を直接大きく回すと、片目が顔にめり込む。
- そこで、両目の骨（`両目`）を回す。それぞれの目は、モデルが決めた割合（回転の付与）で`両目`の回転を受け取る。MMDのモーションと同じ動かし方である。
- `両目`は名前でなく、モデルの作りで見つける：左右の目の骨がどちらも回転の付与を持ち、同じ骨から、0より大きい割合で受け取っているとき、その骨とする（`BothEyesBone`）。
- 回す角度は、視線の範囲の端で、`両目`が左右50度、上下40度。ただし、目が受け取る割合（左右の目の平均）をかけて左右12度、上下10度を超える場合は、超えない角度まで小さくする（`BothEyesTurn`、`EyesShare`）。割合が1のモデルで、視線を100%にすると目が横を向きすぎたため（2026-12-30）。`両目`がないモデルでは、目の骨を直接、左右12度、上下10度回す。
- 目の回転は、頭の回転に視線の回転を重ねたものとする（`EyeRotation`）。`HumanoidRig`は根の空間で回すため、体の姿勢を当てた後（`rig.Apply()`の後）に、頭から計算して当てる。
- Unity MMD Toolsの実行部品は、骨の今の回転を読んで付与を計算する。前のFrameの結果が積み重ならないよう、毎Frame、目の骨を基準の回転に戻してから当てる。
- 視線の感度（`FaceTuning`の視線。10%〜300%）は、ほかの形式と同じに働く。

### 6.8 見た目（MmdMaterials）

- Unity MMD Toolsは、すべての材質をlilToonで作り、環境色の影を付ける。トゥーンは読まない。アプリの光（上からの平行光）では、材質の多くが灰色になる。
- MMDの影の色は、トゥーンの画像で決まる。トゥーンは縦の階調で、光の当たる側が上、影の側が下である。
- MMDは、トゥーンのない材質を白いトゥーンで描く（影の側がない）。これに合わせ、トゥーンのない材質は、lilToonの影を消す（`_UseShadow`を0にし、キーワード`_REQUIRE_UV2`を外す。lilToonは値だけでは描き方を変えない）。
- トゥーンがあるとは、共有のトゥーン（`toon01`〜`toon10`）を指すか、モデルの画像のうち存在するものを指すことである（`HasToon`）。
- モデルのトゥーンがある材質は、lilToonの影の色（`_ShadowColor`）と影の境目の色（`_ShadowBorderColor`）を、トゥーンの一番下の行の色の平均にする（`ToonShadowColor`）。境目の色も変えるのは、Unity MMD Toolsの境目の色が環境色との中間で、影の始まりに灰色の線が出るためである。同じトゥーンの色は1回だけ読む。
- 共有のトゥーンはMMDに付属し、モデルに入っていない。共有のトゥーンを指す材質は、Unity MMD Toolsの影のままにする（17章）。
- 3章のとおり、Unity MMD Toolsの作るシェーダーと値は、これ以外は変えない。

### 6.9 登録の報告（MmdReport）

PMXのファイルには利用条件が書かれていない。登録の確認で、unitypackageと同じ報告の画面を見せ、作者の規約を確かめるよう伝える。

| 区分 | 項目 | 条件 |
|---|---|---|
| 読めるもの | 人の骨の数 | 常に |
| | 口の形の数 | 1つ以上 |
| | 瞬き | 両目、または左右の両方 |
| | 目の骨 | 左右の目の骨がある |
| | 表情の数 | 1つ以上 |
| | 揺れもの（物理で動く剛体の数） | 1つ以上 |
| | マテリアル（近い見た目で作った数） | 1つ以上 |
| 読めないもの | 口の形 | 1つもない |
| | 画像（読めない、またはzipの中に見つからない数） | 1つ以上 |

規約らしいファイルの名前（6.3）も一緒に見せる。

### 6.10 TGAの画像

- Unity MMD Toolsが同梱していたTGAの読み込み（TGALoader）には、ライセンスがなかった。配布できないため、TGA 2.0の仕様から書いた読み込みに替えた。Unity MMD Toolsの複製（`Yupopyoi/UnityMMDTools`、Tag `0.5.1-vvs.3`）の`ThirdParty/ImageLoaders/TGALoader.cs`で、ライセンスはUnity MMD Toolsと同じMITとする（決定記録）。
- 名前と呼び方（`UMT.ThirdParty.TGALoader.LoadTGA`）は元のままにし、Unity MMD Toolsのほかのファイルは変えない。
- 読めるもの：フルカラー（15、16、24、32ビット）、グレー（8ビット、アルファつきの16ビット）、カラーマップ（8、16ビットの番号）。それぞれ圧縮（RLE）のありとなし、4つの角のどこから並べたものも読む。
- 元の読み込みとの違い：24ビットの画素のアルファを255にする（元は1で、ほぼ透明になった）。読めないファイルは、例外でなくnullを返す。Unity MMD Toolsは、nullの画像を、画像なし（警告）または白として扱う。
- 32ビットで、すべての画素のアルファが0の画像は、不透明として読む。アルファを空のまま書く道具があるためである。
- 大きさの上限は、Unityのテクスチャの上限（一辺16384）とする。

### 6.11 名前

- Unity MMD Toolsは、骨、モーフ、材質等の名前を、決まった一覧（`PMXRenameLists.json`）で英語に置き換える（`まばたき`→`blink`、`あ`→`aa`）。本Moduleの表情（6.6）と骨の対応（6.4）は、この英語の名前で探す。
- 元のUnity MMD Toolsは、一覧にない名前を、辞書（Kawazu、NMeCab、IPADIC、PinyinNet）でローマ字やピンインに変えていた。辞書は`Resources`にあり、使わなくてもビルドに入る（約51 MB）。本システムはローマ字の名前を使わないため、複製（Tag `0.5.1-vvs.2`から）で辞書ごと外した（決定記録）。
- 一覧にない名前は、作者の文字（日本語を含む）のまま残る。文字と数字と`_`のほかは、これまでどおり`_`になる。一覧の語だけが英語になるため、`eye尻upげ`（元は`目尻上げ`）のような混ざった名前もある。
- 名前は今は画面に出ない。モデル独自の表情を選ぶ画面等で見せるときは、Unity MMD Toolsが残す元の名前（`originalName`）を使う。

---

## 7. 物理と骨の仕組み

- 回転と移動の付与、IKは、Unity MMD Toolsの実行部品が、本Moduleが姿勢を当てた後に計算する（実行順10000、LateUpdate）。
- IKは止めない。袖などを腕のIKの骨で動かすモデルがある（Ukaで確かめた）。ただし、リグが姿勢を当てる骨を回すIKは、モデルを組み立てるときに止める（`MmdAvatarModel.TurningRig`、モデルの`ikEnabled`）。それらの骨は脚も含めリグがすでに置いており（アバター詳細設計7.9）、そこから脚のIKを解き直すと、Frameごとに2つの解を行き来した。実行部品は、足がIKの骨から約0.35mm以内なら解かず、そうでなければ見つけた姿勢から膝を曲げるため、アバターGのモデルの止まった足が毎Frame 1.5mm上下した（利用者の報告、2026-12-18。揺れの指標〈アバター詳細設計11章〉で0.63mm、止めた後は0）。
- ほかの骨の回転や移動を付与される設定でも何も受け取らない骨（付与元の骨がない、または割合が0）は、モデルを組み立てるときに付与されない設定にする（`MmdAvatarModel.IdleConstraints`、骨の`rotationConstraint`と`translationConstraint`。そのあと、それらを写し取る実行部品の`RebuildNativeCaches`を呼ぶ）。実行部品はそうした骨も解いた骨として扱い、解いた骨が前回解いたときから動いていなければ、何も動かしていない骨とみなして休みの姿勢に戻す。そのため、リグが止めて置いた骨が1Frameおきに姿勢と休みの姿勢を行き来した。羊のアバターのつま先は足首の回転を0の割合で付与されており、WAIT02で立っている間に1Frameで29度回った（2026-12-23）。何も受け取らない設定なので、ほかは変わらない。
- Animatorは止める。姿勢はトラッキングから来る。
- Unity MMD ToolsのBulletの物理は使わない（`livePhysics`を切る）。フレームレートと関係なく120 Hzの刻みで進み、刻みの合わせ方をどう変えても三つ編みがカクついた（決定記録、2026-12-06）。物理を動かさないと、実行部品は`Application.targetFrameRate`を60にもしない。
- 揺れものは、代わりにVRMのSpringBoneで動かす（`MmdSpringBones`。unitypackageのPhysBoneと同じ）。Unity MMD Toolsの後に毎フレーム1回動かし（`MmdSpringBoneDriver`、実行順10001）、見せる骨から鎖がぶら下がるようにする。
  - 鎖：剛体のモードが物理、または物理と骨の位置合わせの骨（`Sways`）。親がそうでないその骨から始め、そうである最初の子をたどり、ほかのそうである子はそれぞれ別の鎖を始める（`Chains`）。最後の骨の先は、最初の子の骨、PMXが示す先（骨か距離）、どちらもなければ親からの長さだけ先に延ばした点とする。
  - 値（仮。`ToJoint`）：MMDは、部品をおもに関節が曲がれる角度で支える（ウサギのアバターの耳は5度、三つ編みは120度）。硬さ＝0.3＋0.8×（1−関節が曲がれる最も広い角度／120度）＋0.3×回転のばね（500までの対数）。抵抗＝0.2＋0.4×剛体の回転の減衰。重さ＝0.25×硬さ（下向き）。関節の半径は剛体の半径（`Radius`）。関節の角度の制限は、SpringBoneの角度の制限にしない。関節ごとの軸で決まり、休みの姿勢を中心にしないことが多いためである。
  - 当たり判定：骨についていく剛体（ボーン追従）を、Unity MMD Toolsが骨の下に作った物の上に置く（`ColliderBodies`）。球は球、カプセルはYに沿うカプセル、箱は最も長い辺に沿うカプセル（半径は中間の半分の長さ）にする（`ToCollider`）。鎖は、鎖のどれかの剛体の当たるグループにその剛体のグループが入り、その剛体の当たるグループに鎖の剛体のグループが入るものと当たる（コートの裾は、最初の剛体が何とも当たらず、残りが脚と当たる。最初の剛体だけで決めていたため、ウサギのアバターのコートを脚が突き抜けていた）。Bulletと同じである（`Collide`）。前腕と手は、頭から下がる揺れものだけを押す（`Build`、`Below`）。ジョブは当たり判定から関節を一番近い向きへ押し出すので、待機中に羊のアバターのコートの横が、そこに下がる手の後ろから前へ、手が少し動くたびに行き来し、裾が最大で秒速1.3 mで動いた（2026-12-23）。外すと、コートは手の後ろに留まり、モーションが手をスカートの所へ動かすと、手がスカートに入る。VRoidのモデルも同じ作りで、髪は腕と手に当たり、スカートは太ももにだけ当たる。揺れものどうしは当たらない。揺れる当たり判定は1フレーム前にばねが骨を置いた所にあるため、羊のアバターのマントとスカートが押し合い、立っているだけで震えた（マントの先が最大で秒速5 m。ユーザーの指摘、2026-12-23）。
  - 幅の広い板：関節の球の2倍以上の幅の揺れる箱を板とする（`Panel`）。ウサギのアバターのコートの裾のいちばん下の板（2.1倍の幅）で、1枚は両方の太ももにまたがる。ジョブは各関節の先の球だけを当てるが、その1枚の球は脚の間の切れ目にあって何にも当たらず、太ももが裾の両脇を突き抜けた（利用者の画面の録画での報告、VRMA_07の44秒付近、2026-12-23）。箱の上に12の点（高さの中ほどと両端に、幅にわたって4つずつ）を置き、それぞれを箱の厚みの半分の球として、休みの姿勢で外れていたところまで鎖の当たり判定の外に出す。ジョブの後に各板の関節をそちらへ回し（3回まで）、下の関節も一緒に動かす（`SpringBoneChains`、`SpringPanels`）。関節の根元に近い点は、先の動きの半分以上動くものだけを数え（`SpringPanels.MinLever`）、当たり判定ごとの求めを足し合わせるので、2つの間に挟まれた板はその間に留まる。ウサギのアバターで登録済みの29のモーションを流すと、服が当たり判定の中に入ったフレームは4833から3584に、VRMA_07では330から171に減り、最も深い所は48 mmから27 mm（太ももでなく前腕）になった。羊のアバターのスカートの板（1.6倍の幅）は外す：太ももと横に下ろした手の間に挟まれて、立っているだけで震えた。脚の周りの8本の鎖で、脚はもう外に出ている。
  - 利用者の揺れの調整（柔らかさ、重さ。`avatar-vrchat-import.md` 6.11）は、ほかの形式と同じく効く（`IAvatarSway`）。部位ごとにも調整できる（`avatar-vrchat-import.md` 6.11）。

---

## 8. State / Lifecycle

### 8.1 登録

`AvatarImporter`がファイルを確かめ（6.2）、Data Rootへコピーし、`MmdAvatarLoader`で一度読み込む。報告（6.9）を見せて利用者が確かめたら、登録を終える。

### 8.2 読み込み（MmdAvatarLoader）

1. 一時Folder（`%TEMP%/VirtualVesselStudio/mmd/<GUID>`）へzipを展開し、中身を見分ける（別のThread）。
2. PMXを読み、Unityの物を組み立てる（Main Thread）。
3. マテリアルの補正、物理の停止、Animatorの停止、骨の対応、基準の姿勢、表情と視線、報告を作る。
4. SpringBoneの鎖を作り（7章）、`MmdAvatarModel`を作り、`MmdSpringBoneDriver`を付け、見えない状態で返す。
5. 成功しても失敗しても、一時Folderを消す。消せなければ、システムの一時ファイルの掃除に任せる（ほかは読まない）。

途中で失敗したら、それまでに作った物（GameObject、Mesh、Material、Texture、Avatar）をすべて消す。

### 8.3 毎Frame

`MmdAvatarModel.Apply`は、体の姿勢（`HumanoidRig.Apply`）、視線（6.7）、表情、顔の形の順に当てる。その後、Unity MMD Toolsの実行部品が付与とIKを計算し、`MmdSpringBoneDriver`がSpringBoneの鎖を動かす（7章）。

### 8.4 破棄

`Dispose`で、まずSpringBoneの鎖を止め（Jobが骨を読むため）、次に根のGameObjectと、読み込みで作ったすべての物を消す。

---

## 9. Thread / async

- zipの展開は別のThreadで行う。取り消し（`CancellationToken`）は、エントリーごとに確かめる。
- PMXの読み取りと組み立ては、Unity MMD ToolsがUnityの物を一度に作るため、Main Threadで行う。試したモデルで約3〜4秒、Main Threadが止まる（17章）。

---

## 10. 設定

| 値 | 既定 | 理由 |
|---|---|---|
| zipの大きさの上限 | 2 GB | unitypackageと同じ。モデルと画像（数百MB）が十分に収まる |
| 展開した合計の上限 | 4 GB | 実際のモデルよりはるかに大きく、圧縮爆弾を止める |
| `両目`の角度 | 左右50度、上下40度（目が12度・10度を超えない範囲まで） | 試したモデルの付与の割合（0.15、0.07）で、目が自然に動く範囲。付属のモーションは最大約60度。割合1のモデルでは12度・10度 |
| 目の骨を直接回す角度 | 左右12度、上下10度 | `両目`のないモデル向け |

---

## 11. ログ・診断

- 登録の報告（6.9）を、利用者に見せる。
- 失敗の理由（足りない骨の名前、Unity MMD Toolsの警告）は、`AvatarLoadException`の開発者向けの文に入れる。
- 毎Frameの処理と展開の各ファイルでは、ログを書かない。モデルのファイルの中身はログに書かない。

---

## 12. エラー処理・復旧

| 起きること | 利用者に見せること | 動き |
|---|---|---|
| zipでない、壊れている | ファイルを読めないこと（`AvatarProblem.NotVrm`、`NotPackage`） | 登録しない |
| PMXが入っていない | アバターが入っていないこと（`NoAvatar`） | 登録しない |
| 人の骨がそろわない | 人の形の骨がないこと（`NotHumanoid`） | 登録しない |
| 上限を超える | ファイルが大きすぎること（`TooLarge`） | 登録しない |
| PMXを読めない | 読み込めないこと（`LoadFailed`） | 登録しない |
| 一部の画像が読めない | 登録の確認で、読めないものとして見せる | その部分を除いて使う |

- 失敗しても、それまでのアバターのまま配信を続ける（`avatar.md` 5.1）。

---

## 13. セキュリティとプライバシー

- zipは信頼できない入力として扱う（方式設計7.3）。
- 展開：絶対Path、`..`でフォルダーの外へ出る名前、Pathに使えない文字を含む名前は飛ばす（`TargetPath`）。展開した合計が上限（10章）を超えたら止める。展開先は、読み込みごとに新しく作る一時Folderだけである。
- 中の実行ファイル、スクリプトは、読まず、実行しない。読むのはPMXと、PMXが指す画像だけである。
- PMXの読み取りは、Unity MMD Toolsに任せる。壊れたファイルでの例外は、読み込みの失敗として扱う。
- ファイルは利用者のPCの中だけに置き、どこへも送らない。
- 規約：PMXは利用条件を持たない。登録のたびに、作者の規約を確かめるよう伝える（6.9）。使ってよいかは利用者が判断する。

---

## 14. テスト方針

| Test | 種類 | 内容 |
|---|---|---|
| `MmdTgaTests` | EditMode | TGAの読み込み（6.10）：画素の並び、4つの角、圧縮、グレー、16ビット、カラーマップ、すべて透明の32ビット、壊れたファイル（nullで例外なし）、Streamの読み方 |
| `MmdSpringBonesTests` | EditMode | 揺れる剛体の見分け、鎖と枝分かれ、当たるグループ（鎖のどの剛体のものも。揺れものは当たり判定にしない）、鎖の当たり判定から除く剛体、ほかの骨から下がる骨（2026-12-23）、当たり判定が剛体の形を保つこと、球よりずっと幅の広い箱を板とし、点を箱の中に置くこと、狭い角度は強いばねより硬く支え、減衰が抵抗になること |
| `SpringPanelsTests` | EditMode | 真ん中が触れない当たり判定から板の脇を出す、休みの姿勢での重なりは残し、先は点の動くべき所より遠くへ動かさない、根元に近い点は数えない、両側から2つの当たり判定に押された板はその間に留まる、長さがなければ動かさない |
| `SpringBoneChainsTests` | EditMode | 動いたのでなく置き直されたモデルは揺れを始め直す（`Jumped`）、球が当たらない当たり判定からも幅の広い板の脇を出す |
| `MmdAvatarTests` | EditMode | 本体を軽量版より選ぶこと、規約らしいファイル、Shift_JISの名前、フォルダーの外へ出る名前、A姿勢からT姿勢、モーフの名前、目の回転（頭と視線）、`両目`の見つけ方、トゥーンの有無と影の色、報告の中身、腰の代わり、zipの見分け、止めるIK、何も受け取らない付与（2026-12-23） |
| 手での確認 | アプリ | 3体（決定記録）を登録し、トラッキング、表情、視線、物理、見た目を確かめる（利用者、2026-12-05）。ウサギのアバターで、SpringBoneにした揺れものを確かめる（利用者、2026-12-06） |

モデルのファイルはRepositoryに入れない。モデルを読むTestは、開発者のPCでの手での確認とする。

---

## 15. 性能

- 毎Frame：姿勢、視線、表情を当てるだけで、メモリーを確保しない。付与とIKはUnity MMD Toolsの実行部品（Native）が計算する。SpringBoneの鎖はUniVRMのJobで動く（ウサギのアバターで関節60個。測っていない）。
- 読み込み：Main Threadが約3〜4秒止まる（9章）。登録と、アバターを替えるときだけ起きる。
- 配布の大きさ：Unity MMD Toolsは、複製で辞書を外して約5.5 MBになった（元は約57 MB。6.11）。辞書を外して、読み込みも1〜2秒速くなった。

---

## 16. Directory / Namespace と依存

```text
Assets/VirtualVessel/Avatar/
└─ Mmd/                         VirtualVessel.Avatar.Mmd
   MmdAvatarLoader、MmdAvatarModel、MmdPackage、MmdReferencePose、
   MmdExpressions、MmdMaterials、MmdReport、MmdSpringBones、MmdSpringBoneDriver
└─ SpringBones/                 VirtualVessel.Avatar.SpringBones
   SpringBoneChains（Vrchat/と共通）

Packages/manifest.json          Unity MMD Tools 0.5.1-vvs.3（MIT。複製Yupopyoi/UnityMMDToolsのTag 0.5.1-vvs.3から、UPMで入れる。元の0.5.1に、TGAの読み込みの差し替え、辞書の除去、物理の刻みがないフレームでの書き戻しを足したもの。6.10、6.11、7章）
```

- 依存：`VirtualVessel.Avatar`、`VirtualVessel.Avatar.SpringBones`、Unity MMD Tools、UniVRMのSpringBoneのJob（既に入っている）。Unity MMD Toolsは、lilToon（既に入っている）を使う。
- SBOM：`sbom/virtual-vessel-studio.cdx.json`に記録する。同梱する部品（Bullet、BMPLoader）のライセンスは、Unity MMD Toolsの`Third Party Notices.md`を配布物に入れる。

---

## 17. 未決事項

- 読み込みでMain Threadが約3〜4秒止まる（9章）。読み込み中の表示か、組み立てを分ける方法を考える。
- モデル独自のモーフの初期値（例：Geneの頬の斜線を消すモーフ）。モデルごとに利用者が選ぶ画面は未定。
- 共有のトゥーン（`toon01`〜`toon10`）を指す材質の影の色。画像はMMDに付属し、配れない。
- スフィアは描かれない。Unity MMD ToolsはlilToonのMatCapに入れるが、lilToonMultiで描くためのキーワード（`_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A`）を付けない。付けるときは、加算・乗算（lilToonの`_MatCapBlendMode`の1と3）と、サブテクスチャの扱いも合わせる。
- 材質モーフ、エッジの再現。
- 表情の候補：MMDの標準の名前（6.6）でない表情のモーフは使わない。利用者が選ぶ画面は未定。
- PMD、フォルダーのままのモデル。
- SpringBoneの値は仮である（7章）。MMDの関節の角度の制限と、揺れものどうしの当たりは再現しない。
- Unity MMD Toolsは、有効になるときNativeの物理の世界を作る（進めはしない）。複製の物理の書き戻し（Tag `0.5.1-vvs.3`）は要らなくなった。
