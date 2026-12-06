# Decision Records

Why the design is as it is. A detailed design (`docs/en/detailed-design/`) describes the current behavior and its values; how each decision was reached is kept here, so the designs stay readable and the history is not lost (development workflow 11.2).

## What Goes Here

- What was tried, what the user saw (their reports and videos), and what was measured.
- Methods compared, and those dropped, with why.
- The date of each decision, and whose decision it was.

## How

- One record per area, such as `avatar-motion.md`. The section of the detailed design it explains links to it.
- A new decision is added at the end of its record, under a heading with its date and the section it explains. Earlier entries are not rewritten.
- Japanese and English are kept together, as for the other documents (`docs/ja/decisions/`).

## Records

| Record | Explains |
|---|---|
| [avatar-motion.md](avatar-motion.md) | Avatar detailed design chapter 7: the upper body, expressions, fingers, keeping the arms out of the body, the hands, and how fast the arms turn |
| [tracking-processing.md](tracking-processing.md) | Tracking detailed design chapters 8 and 9: smoothing, outlier removal, depth corrections, the reference pose, the body in 2D, and background removal |
| [recording.md](recording.md) | Recording detailed design chapters 1, 5.1, and 10: AV1 by default and H.264 as the fallback, the H.264 profile, and the color tags |
| [youtube-integration.md](youtube-integration.md) | System design 10.11: why integration through the YouTube API (sign-in, showing comments) is on hold, and the groundwork for building it later |
| [setup-guidance.md](setup-guidance.md) | System design 14.32: why there is no first-run guide screen, and the settings screen's help explains instead |
| [voice-conversion.md](voice-conversion.md) | Voice and Voice Lab detailed design: prototype measurements, activation, licenses, swapping weights |
| [avatar-vrchat-import.md](avatar-vrchat-import.md) | System design 7.3 and 7.15, and the VRChat avatar import detailed design: the distribution survey, the five-avatar check, computing the IDs that point at bones, separating appearance, and licenses |
| [avatar-mmd-import.md](avatar-mmd-import.md) | System design 7.3 and the MMD model (PMX) import detailed design: comparing libraries, the models tried, what was found about the eyes and the look, the fork that replaces the TGA reader and removes the dictionaries |
