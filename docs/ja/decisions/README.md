# 決定記録

設計がなぜ今の形なのか。詳細設計（`docs/ja/detailed-design/`）には今の動作とその値を書き、それぞれの決定に至った経緯はここに残す。詳細設計を読みやすく保ち、経緯も失わないためである（開発の進め方11.2）。

## ここに書くこと

- 試したこと、利用者が見たこと（報告や動画）、計測したこと。
- 比べた方法と、外した方法、その理由。
- それぞれの決定の日付と、誰の決定か。

## 書き方

- 分野ごとに1つの記録とする（例：`avatar-motion.md`）。説明する詳細設計の節から、ここへリンクする。
- 新しい決定は、その記録の最後に、日付と説明する節を見出しにして足す。前の記録は書き換えない。
- ほかの文書と同じく、日本語と英語を合わせて保つ（`docs/en/decisions/`）。

## 記録

| 記録 | 説明するもの |
|---|---|
| [avatar-motion.md](avatar-motion.md) | Avatar詳細設計7章：上半身、表情、指、腕を体から避けること、手、腕の回る速さ |
| [tracking-processing.md](tracking-processing.md) | Tracking詳細設計8章と9章：平滑化、外れ値の除去、奥行きの補正、基準の姿勢、体の2D、背景の除去 |
| [recording.md](recording.md) | 録画詳細設計1章、5.1、10章：既定のAV1となければのH.264、H.264のプロファイル、色の情報 |
| [youtube-integration.md](youtube-integration.md) | 方式設計10.11：YouTube APIでの連携（ログイン、コメントの表示）を見送った理由と、後で作るための下準備 |
| [setup-guidance.md](setup-guidance.md) | 方式設計14.32：初回の案内の画面を作らず、設定の画面のヘルプで説明する理由 |
| [voice-conversion.md](voice-conversion.md) | Voice詳細設計、Voice Lab詳細設計：試作の測定、アクティベーション、ライセンス、重みの差し替え |
| [avatar-vrchat-import.md](avatar-vrchat-import.md) | 方式設計7.3、7.15、VRChat向けアバターの取り込みの詳細設計：配られている形の調査、5体での確認、骨を指す番号の計算、見た目を分けること、ライセンス |
| [avatar-mmd-import.md](avatar-mmd-import.md) | 方式設計7.3、MMDモデル（PMX）の取り込みの詳細設計：部品の比較、試したモデル、目と見た目で分かったこと、TGAの読み込みを差し替え、辞書を外した複製 |
