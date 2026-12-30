# UI Guidelines

## 1. Purpose

This document defines the rules to follow when building screens and components (system design 14.37). It applies to both developers and Claude Code.

Visual values are defined in `design-system.md`, and component specifications in `components.md`.

---

## 2. Before You Start

1. Read `design-system.md` and `components.md`.
2. Open `docs/assets/ui/styleboard.html` in a browser and check the appearance.
3. Consider whether the screen can be built from the existing shared components.

---

## 3. Rules

1. Use only the tokens in `design-system.md`. Screens do not decide their own colors, text sizes, or spacing.
2. Prefer the shared components. If a new appearance is needed, add it to `components.md` first.
3. Do not write UI strings directly in C# or UXML; use localization keys (system design 14.6).
4. Do not set fonts individually; use typography styles.
5. Check the display in both Japanese and English. English tends to be longer, so check for clipped or wrapped text.
6. Runtime state is the source of truth, and the UI displays it. Do not treat UI state as runtime state (system design 14.29).
7. Do not operate runtime functions directly from the UI; go through a boundary such as commands.
8. Separate user-facing errors from developer diagnostics. Normal screens do not show internal information such as process IDs, ports, or Python (system design 4.27).
9. Never use color alone for status. Always add a shape icon and text (`design-system.md` 9.1).
10. When adding a new design pattern, reflect it in `design-system.md` or `components.md` and in the preview page.
11. After implementation, check the display with screenshots or similar (system design 14.35). Major screens and large changes get a final review by the user (system design 14.36).
12. Every text gets a color token. A class with no color left text in Unity's default dark color, unreadable on the dark background. Controls side by side, and a divider and a control under it, have at least the S space (8px) between them. A PlayMode test opening every screen on the dark and the light background (`UiReadabilityTests`) checks both (problems the user's reviews kept finding, 2026-11-11).
13. Keep the screen's text short. An explanation goes in a Help Hint (`components.md` 3.28), for those who want to read it (the user's request, 2026-11-11).
14. Wrapped text never leaves one or two characters alone on its last line. The project's text elements (`QuietText`) narrow a little, keeping their number of lines, when the last line holds less than a third of a line (`LineBalance`). A tooltip evens out its lines, and Japanese help of two or more sentences starts each sentence on a new line (`components.md` 3.12, the user's remark, 2026-12-30).

---

## 4. Writing

- Use words users recognize, not names of internal mechanisms (for example "Notifications", not "Webhook settings").
- Buttons state what happens when pressed, with a verb (for example "Start streaming", "Stop recording").
- Errors say what happened and what to do. Avoid apologies and vague wording.
- A tooltip is one sentence saying what the action does (`components.md` 3.12).
- Keep Japanese and English equivalent in meaning. Do not add information to only one of them.

### 4.1 Japanese wording

Firm and concise, close to the screens of professional software (user's decision, 2026-11-08). Avoid sentences that read as mechanical or machine-written. A softer voice (「〜しましょう」, 「〜かもしれません」) was tried and judged worse than a firmer one.

- Do not give a reason every time. Do not pile up 「〜ためです」 or 「〜から来るので」. Say first what the user can do next.
- Avoid translated-sounding phrasing. Not 「声を覚えさせます」 or 「方向を伝えるだけです」 but the settled words of screens (「声のモデルを作成します」, 「声の方向性を決定します」).
- Do not line up short sentences of the same shape; join or cut them.
- Do not use 「あなた」; leave the subject out.
- Actions use the same Sino-Japanese words: 「作成」, 「選択」, 「変更」, 「削除」, 「確認」, 「再生」. Cautions say 「〜場合があります」, requests 「〜してください」, errors 「〜できませんでした。もう一度お試しください」.
- No invitations (「〜しましょう」) and no colloquial words (「ぴんとくる」).
- To recommend something, write 「推奨します」, not 「おすすめです」; write 「選択する」 and 「確認する」, not 「選ぶ」 and 「確かめる」 (the user's proofreading, 2026-11-11).
- Buttons are short verb phrases (「作り始める」, 「作成を中止して配信を開始」).

Examples:

| Avoid | Use |
|---|---|
| 選んだ声で学習用の音声を作り、声を覚えさせます。 | 選択した声をもとに、声のモデルを作成します。 |
| 声を作ったり試したりすると、GPUを大きく使い、配信や録画に影響するためです。 | 配信・録画の終了後に使用できるようになります。 |
| 機械っぽく聞こえることがあります | 不自然に聞こえる場合があります |

---

## 5. Checking the Display

When the UI changes, check at least the following combinations.

| Item | What to check |
|---|---|
| Background | Dark, light |
| Language | Japanese, English |
| Palette | The default (Lavender) and one palette with a bright accent (such as Lemon) |
| Color view | Statuses remain distinguishable in red–green, blue–yellow, and gray |
| States | Normal, hover, focused, disabled, loading, error |
| Size | Text is not cut off when the UI is scaled up |
| Operation | Everything works from the keyboard |

The combinations of background, language, palette, UI size, and window width can be written to images at once with `tools/ui/capture-ui.ps1` (UI foundation detailed design 7.10). Part states are checked on the component gallery screen, in Developer Mode when running in the Unity Editor.
