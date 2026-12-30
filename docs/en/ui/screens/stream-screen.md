# Stream Screen

## 1. Purpose

Arranges everything placed flat on the stream video (the game screen, the sub monitor, the avatar's frame) on a large preview (system design 11.16). It is between Live and Setup in the navigation: there is too much to build here for one page of the settings (user's decision, 2026-12-30).

## 2. Layout

```text
┌ Stream screen ─────────────────────────────────┐
│ ┌ Stream preview (16:9) ──────┐ ┌ Stacking ──┐ │
│ │  └ placement editing        │ │ Layer List │ │
│ └─────────────────────────────┘ └────────────┘ │
│ [Undo] [Redo]                                  │
│ How to operate it                              │
└────────────────────────────────────────────────┘
```

| Part | Component | Content |
|---|---|---|
| Stream preview | Preview (`components.md` 3.17) and Media Frame (3.19) | 16:9, as wide as the left column. Operated like the live screen's placement editing (UI foundation detailed design 9) |
| Undo, Redo | Two Buttons (3.1) | Under the preview. Disabled when there is nothing to take back. The Tooltip shows that `Ctrl+Z` and `Ctrl+Y` do the same |
| How to operate it | Text | The same as on the live screen (`live.hint`) |
| Stacking order | Layer List (3.20) in a Card | In the right column. The same as on the live screen; the eye Button shows or hides |

- The content is at most 1520px wide. The right column is 320px wide. When the whole is narrower than 880px, the right column goes under the preview and both take the whole width.
- Without the stream video or anything to place, only the line `stream.editor.unavailable` shows.

## 3. Behavior

- It edits the same placements as the live screen. A change on either shows on the other at once.
- Only changes made while this screen is open can be undone. Going to another screen clears the history (UI foundation detailed design 9.3).
- It works while streaming too (system design 11.9).

## 4. Strings

| Key | Japanese | English |
|---|---|---|
| `nav.stream-screen` | 配信画面編集 | Stream screen |
| `tip.nav.stream-screen` (draft, waiting for proofreading) | 配信の映像に出すものの位置や大きさ、重なりを決めます | Arrange what is on the stream video: position, size, and stacking |
| `stream.editor.unavailable` | 配信画面の編集は使用できません。 | Editing the stream screen is not available. |
| `stream.editor.undo` | 元に戻す | Undo |
| `stream.editor.undo.tip` | 配置の変更を1つ前に戻します | Take back the last change to the layout |
| `stream.editor.redo` | やり直す | Redo |
| `stream.editor.redo.tip` | 元に戻した変更をやり直します | Make the change that was undone again |
| `frame.no-video` | 映像なし | No video |
| `frame.hide.tip` | 配信の映像から隠します。取り込みやトラッキングは続きます | Hide it from the stream video. Capture and tracking go on |
| `frame.show.tip` | 配信の映像に表示します | Show it on the stream video |
