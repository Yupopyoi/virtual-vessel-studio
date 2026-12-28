# VRChat向けアバターの取り込み：決定と経緯

VRChat向けのアバター（unitypackage）を、アプリの中だけで読み込むこと（方式設計7.3）と、見た目の設定を読み込みから分けること（方式設計7.15）の経緯。詳細設計は`docs/ja/detailed-design/avatar-vrchat-import.md`。

## 2026-11-24：配られている形の調査

**きっかけ：** 3Dステージの形式（glTFか、FBXか、Unityのパッケージか）を決める前に、BOOTHで何がどの形で配られているかを調べた。

**分かったこと（BOOTHのタグと分類のページの件数、2026-11-24）：**

| ページ | 件数 |
|---|---|
| タグ「VRChat」 | 212,278 |
| タグ「3Dモデル」 | 77,623 |
| 分類「3Dキャラクター」 | 22,067 |
| タグ「VRM」 | 14,190 |
| 分類「3D環境・ワールド」 | 12,556 |
| 検索「配信背景」 | 65,399（ほとんどが画像と動く背景） |

- 売れているアバターは、ほぼVRChat向けで、unitypackageとFBXで配られる。見た目（lilToon等のシェーダーの設定）と揺れもの（PhysBone）はunitypackageの側にあり、FBXだけでは欠ける。
- VRMを同梱する作品もあるが、条件付き（購入者のみ等）のこともある。
- VRChatのアバターをVRMへ変える無料の道具（SoulFlame VRM Exporter、MPL-2.0）は、Unity 2022.3.22f1とVRChatのSDKを前提とする。VSeeFaceとWarudoも、FBXを直接は読まず、Unityで独自の形式へ書き出してもらう。
- VRChatの作る人の環境は、2026-11の時点でUnity 2022.3.22f1。この版は、2025-10に公表された脆弱性（CVE-2025-59489）が直る前の版である。

## 2026-11-24：アプリの中で完結させる

**決定（利用者、2026-11-24）：** VRMへ変える道具の使い方を案内するのではなく、アプリの中だけで使えるようにする。

**理由：** 古いUnityを入れ、VRChat向けの道具をそろえる手順は、Unityを触ったことのない人には高い壁になる。利用者は、アプリの中で完結させたいと考えた。

## 2026-11-24〜25：5体で読めることを確かめた

無料で配られている5体を、Repositoryの外（一時フォルダー）で開いて確かめた。アバターのファイルはRepositoryに入れていない（作品の規約で再配布が禁じられているため）。

| | アバターA | アバターB | アバターC | アバターD・アバターE |
|---|---|---|---|---|
| 作ったUnity（FBXの設定の版） | 2022.2以降 | 2019.3 | 2022.2以降 | 2022.2以降 |
| シェーダー | lilToon | VRChatの標準（Toon Lit、Standard Lite） | Poiyomi Pro | lilToon（ほかにStandard、MToon、Toon Litの代わり） |
| 揺れもの（PhysBone） | 7 | なし | 15 | 3 |
| ほかの部品 | — | — | VRChatのコンストレイント | FaceEmo（表情の道具）の入れ子のプレハブ |
| 口の形・瞬き | 15・あり | 15・あり | 15・あり | 15・あり |

- unitypackageはtar.gzで、中は「GUIDのフォルダー／`asset`、`asset.meta`、`pathname`」。FBXと画像以外は、Unityのテキスト形式（YAML）で読める。
- 人の骨の対応はFBXの`.meta`の`humanDescription`、口の形と瞬きはVRChatのアバター設定、表情は`.anim`、揺れものはプレハブのPhysBoneの値から読める。
- アバターAでは、Humanoidの「あご」に前髪の骨が割り当てられていた。作者の設定の誤りとしてよくあるため、あごの骨は使わない。

### 設定が骨を指す番号（fileID）

プレハブの部品（PhysBone等）は、FBXの中の骨を、Unityが作る番号（fileID）で指す。この番号の計算方法は公開されていない。

- Unity 6000.6.4f1にFBXを読ませ、`AssetDatabase.TryGetGUIDAndLocalFileIdentifier`ですべての番号を取り出した。Unity 2022で作られたプレハブが指す番号と一致した（Unityの版をまたいで同じ）。
- 外部の解析（Awaken、"Computing Unity's fileIDs"）を手がかりに、次の規則を確かめた。`XXH64(UTF-8(キー), seed 0)`を符号付き64ビットとして読む。
  - GameObject：`Type:GameObject->//RootNode/root/<プレハブの根より下の名前を/でつないだもの>0`（根は`//RootNode/root`）
  - 部品：GameObjectのキーの識別子に`/<型名>`を足す（例：`Type:Transform->//RootNode/root/アーマチュア/Hips/Transform0`）
  - Mesh：`Type:Mesh-><メッシュの名前>0`
  - 末尾の数字は、番号がぶつかったときだけ増える（外部の解析による。5体では起きなかった）
- 結果：5つのFBXで、GameObject、Transform、SkinnedMeshRenderer、Mesh、Animatorのすべて（骨は合わせて約400本）が一致した。プレハブの部品が指す骨は、すべて解決した。解決しないのは、プレハブそのものを指す決まった番号（`100100000`）と、作者がFBXを作り直して消えた物への古い上書き（アバターCの22個。Unityも無視する）だけだった。
- 未確認：一番上の骨が1つだけのFBX（5つとも複数だった。外部の解析では根の扱いが変わる）、同じ名前の骨が並ぶモデル。

## 2026-11-25：見た目を読み込みから分ける

**きっかけ：** シェーダーが作者ごとに違い（5体で3種類）、Poiyomiは本システムのURPでは同じには描けない（Built-inのRender Pipeline用で、有料版はロック済みのシェーダーとして同梱される）。

**決定（利用者、2026-11-25）：** unitypackageから取り込み、シェーダーだけ後から設定し直せるようにする（方式設計7.15）。

**比べたもの：** 取り込みのときに見た目を決め切る方法は外した。合わないときに利用者が直せず、取り込みが複雑になるため。

## 2026-11-25：方針、依存、順番

**決定（利用者、2026-11-25）：**

- 方式設計の概要（unitypackageからの取り込み、見た目の設定、層の分け方）で進める。
- 依存の追加：FBXの読み込みにufbx、シェーダーにlilToonを同梱する（CLAUDE.md 31、35）。
- 3Dステージより先に作る。

**VRMへ変換して保存しない理由：** 作者によってはVRMへの変換を禁じている。元のunitypackageを保存し、読み込むたびに組み立てる。

**真冬（ぷらすわん、有料）のような人気の有料アバター：** lilToonとPhysBoneで、確かめた5体と同じ作りである（BOOTHのページの記載。中身は確かめていない）。体は読める見込みが高い。別売りの衣装はModular Avatarで着せるものが多く、最初の版では読まない（後で着せ替えとして扱う）。

## 2026-11-25：ライセンスの確認

配布元の原文で確かめた。

| 部品 | 版 | ライセンス | 備考 |
|---|---|---|---|
| ufbx | v0.23.1 | MITとUnlicenseのどちらかを選べる。MITを選び、表示を残す | 圧縮の展開（DEFLATE）も自前の実装で、ほかの人のコードは入っていない |
| lilToon | 2.4.1 | MIT | Unity 2022.3以上、URP対応、Unity 6への対応の修正あり |
| 　lilToonに同梱：Unlit_WF_ShaderSuite | — | MIT（同梱の表示）。今の配布元はZlib | どちらも配布してよい |
| 　lilToonに同梱：GTAvaCrypt | — | MIT | |
| 　lilToonに同梱：PoiyomiToonShaderの一部（UDIM Discard） | — | MIT | |
| 　lilToonに同梱：VRC Light Volumes | — | MIT | `license.txt`同梱 |
| 　lilToonに同梱：OpenLit | 1.0.2 | CC0 | |
| 　lilToonに同梱：Shadertoy「Simplest Fastest 2D Hash」（MdcfDj） | — | Unlicense | ラメ（Glitter）の乱数。ページはこちらから読めず（403）、利用者がブラウザで先頭の`// LICENSE: http://unlicense.org/`を確かめた |

- lilToonが名前で参照するだけのもの（LTCGI、AudioLink）は、コードが入っていない。LTCGIは外のパッケージがあるときだけ読む。
- 自分で書くもの：XXH64は公開されたアルゴリズムを仕様から書く（xxHashのコードは写さない）。unitypackageとUnityのテキスト形式の読み取りも自前。
- Poiyomiは同梱しない。利用者のマテリアルの値を読むだけである。
- ufbxとlilToonは、入れる変更の中でSBOM（`sbom/virtual-vessel-studio.cdx.json`）に記録する。

## 2026-11-29：揺れものの写し方（仮）

PhysBoneをSpringBoneの値へ写す式を、仮に決めた（詳細設計6.6）。VRChatでの動きの動画と見比べる前の、最初の式である。

- 考え方：PhysBoneの`pull`は元の向きへ戻る強さで、SpringBoneの`stiffnessForce`にあたる。`spring`は勢いの残りやすさで、SpringBoneでは`dragForce`（減衰）の逆にあたる。`immobile`は体の動きに付いていかない度合いで、SpringBoneには同じものがないため、減衰を強めて近づけた。
- 係数：5体の値（`pull`は0.04〜0.53、`spring`は0〜0.96）が、VRMでよく使われる範囲（`stiffnessForce`はおよそ0.5〜2、`dragForce`は0.4〜0.8）に入るように選んだ。`gravity`は1で真下へ垂れる値なので、戻る強さより強くなるよう、`stiffnessForce`に比例させた。
- 使わないもの：値の曲線（骨ごとの変化）、`gravityFalloff`、`immobileType`、平面のコライダー、つかむ、伸び縮み。
- 次：アプリで揺れ方を見て、必要なら係数を直し、この記録に追記する。

## 2026-11-29：lilToonはUPMで入れる

lilToon 2.4.1を、`Assets/ThirdParty/lilToon`へ写すのではなく、UniVRMと同じく、UPMでGitのTagから入れた（`Packages/manifest.json`、`packages-lock.json`がCommit `e698a2f`を固定）。

- 理由：lilToonは、Editorの起動時に描画の仕組み（URP等）を見て、自分のフォルダーの`.shader`と`CurrentRP.txt`を書き換える。`Assets`に置くと、上流と違うファイルがリポジトリに入り、「変更しない」が守れない。UPMなら、書き換えは`Library/PackageCache`の中だけで起き、リポジトリには入らない。UPMでの導入は、lilToonのREADMEが案内している方法である。
- 機能の設定は`ProjectSettings/lilToonSetting.json`に入り、これはCommitする。最初は既定（全部入り）。使わない機能を切ってBuildを小さくするのは、見た目の写し方が決まってからにする。
- 確かめたこと：Unity 6.6とURPで、エラーなく読み込まれ、URP用に切り替わった（`[lilToon] Switch BRP to URP`）。
- SBOMとリリースに入れるライセンスのファイル（lilToonのLICENSE、Third Party Notices、VRC Light Volumesのlicense.txt）を足した。
