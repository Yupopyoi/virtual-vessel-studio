# 配信画面編集

## 1. 目的

配信の映像に平面で置くもの（ゲーム画面、サブモニター、アバターの枠）を、大きなプレビューの上で並べる（方式設計11.16）。ナビゲーションの、ライブとセットアップの間に置く。組み立てるものが多く、設定の1ページには収まらないためである（利用者の決定、2026-12-30）。

## 2. 構成

```text
┌ 配信画面編集 ───────────────────────────────┐
│ ┌ 配信プレビュー（16:9） ─────┐ ┌ 重なり順 ─┐ │
│ │  └ 配置編集（Overlay）      │ │ Layer List │ │
│ └─────────────────────────────┘ └────────────┘ │
│ [元に戻す] [やり直す]                          │
│ 操作の説明                                     │
└────────────────────────────────────────────────┘
```

| 部分 | 部品 | 内容 |
|---|---|---|
| 配信プレビュー | Preview（`components.md` 3.17）とMedia Frame（3.19） | 左の列の幅いっぱいに16:9で置く。操作はライブ画面の配置編集と同じ（UI基盤詳細設計9章） |
| 元に戻す、やり直す | Button（3.1）2つ | プレビューの下。戻せる変更がないときは押せない。`Ctrl+Z`と`Ctrl+Y`でもできることをTooltipに示す |
| 操作の説明 | 文 | ライブ画面と同じ（`live.hint`） |
| 重なり順 | Layer List（3.20）をCardに入れる | 右の列。ライブ画面と同じで、目のButtonで表示と非表示を切り替える |

- 中身の幅は最大1520px。右の列は幅320px。全体が880pxより狭いときは、右の列をプレビューの下へ回し、どちらも幅いっぱいに広げる。
- 配信の映像か、置くものがないときは、一文`stream.editor.unavailable`だけを出す。

## 3. 動作

- ライブ画面と同じ配置を編集する。どちらで変えても、もう一方にすぐ現れる。
- 元に戻せるのは、この画面を開いている間の変更だけとする。ほかの画面へ移ると、記録を消す（UI基盤詳細設計9.3）。
- 配信中も操作できる（方式設計11.9）。

## 4. 文字列

| Key | 日本語 | 英語 |
|---|---|---|
| `nav.stream-screen` | 配信画面編集 | Stream screen |
| `tip.nav.stream-screen`（下書き、校正待ち） | 配信の映像に出すものの位置や大きさ、重なりを決めます | Arrange what is on the stream video: position, size, and stacking |
| `stream.editor.unavailable` | 配信画面の編集は使用できません。 | Editing the stream screen is not available. |
| `stream.editor.undo` | 元に戻す | Undo |
| `stream.editor.undo.tip` | 配置の変更を1つ前に戻します | Take back the last change to the layout |
| `stream.editor.redo` | やり直す | Redo |
| `stream.editor.redo.tip` | 元に戻した変更をやり直します | Make the change that was undone again |
| `frame.no-video` | 映像なし | No video |
| `frame.hide.tip` | 配信の映像から隠します。取り込みやトラッキングは続きます | Hide it from the stream video. Capture and tracking go on |
| `frame.show.tip` | 配信の映像に表示します | Show it on the stream video |
