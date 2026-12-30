# Stream Parts Detailed Design

## 1. Purpose

Designs the parts laid over the stream video (clock and date, elapsed time, telop) and their designs (system design 11.17). Editing where they go is in Stage detailed design 7.6 and UI `setup.md` chapter 21.

Status: design only. Built in the following order, each on its own branch (chapter 11).

## 2. Responsibilities and Boundaries

| Component | Module | Role |
|---|---|---|
| `StreamPartService` | Stage | The list of parts, saving, and when to draw. Offers an `IFrameSource` per part, which joins the placement editor |
| `PartDesign`, `PartElement` | Stage | A design's data (boxes, texts, lines) |
| `PartContent` | Stage | Makes the strings from the inserted values (pure functions) |
| `PartRenderer` | Stage | Builds UI Toolkit elements from a design and draws them into the part's target |
| `StreamLiveState` | Stage | Whether the stream is live, and the elapsed time. Application makes it from Streaming's state and passes it |
| Adding parts, the design editor | UI | Uses only `IStreamParts`, the interface Stage owns |

- Stage does not reference Streaming (system design 11.17). `IStreamingService.Elapsed` already has the elapsed time.
- The UI's colors and styles (the `vv-` tokens) are not used. Only the design's data decides how a part looks.

## 3. Data

### 3.1 Part

| Item | Value |
|---|---|
| `id` | `part-<GUID>`. Also the key in `screens` of `stage-settings.json`, so the placement is saved in the same form as the other videos' |
| `kind` | `clock`, `elapsed`, `telop` |
| `name` | The user's name for it. Empty means the kind's name |
| `designId` | The design's id |
| `text` | The telop's text (up to 500 characters) |
| `weekday` | How the weekday is written: `ja` (木), `en` (Thu) |

### 3.2 Design

A tree of nested elements. A design has at most 64 elements, 8 levels, and 256 KB of file; anything over is not loaded.

| Element | Values |
|---|---|
| Box (`box`) | Direction, alignment, gap, padding, background color and opacity, border color and width, corner radius, child elements |
| Text (`text`) | String (with insertions), font, size, weight, color, alignment |
| Line (`line`) | Direction, length, thickness, color |

- Every element has `showWhen` (`always`, `live`, `not-live`). The LIVE sign is a box with `live`.
- There are five insertions: `{time}`, `{date}`, `{weekday}`, `{elapsed}`, `{text}`. An unknown one is shown as it is written.
- A `{` in the user's text is not read as an insertion: values are inserted once only. Markup tags (rich text) are off as well.
- A font is chosen by id. A design cannot point to outside files or URLs.

## 4. Saving

- Parts: `stream-parts.json` in the project's folder (with `schemaVersion`, `ConfigFileStore`).
- The user's designs: `PartDesigns/<designId>.json` in the same folder. One damaged file leaves the other designs usable.
- Built-in designs: JSON of the same form shipped with the application. Their ids start with `builtin-` and cannot be overwritten.
- A part whose design is missing shows with its kind's built-in design and keeps its `designId`. When the file is back, so is its look.
- A file written by a newer version is not overwritten (CLAUDE.md 25).

## 5. Drawing

- Each part has a `PanelSettings` with a transparent background and a `RenderTexture`, put on a quad of the `StreamScreens` layer (like the quads of Stage detailed design 6.2).
- The target's size is the design's size times its scale on the stream screen, so that text stays sharp when enlarged. While being resized it is not remade; it is remade once the size is confirmed. The long side is at most 2048 px.
- A part is drawn again only when its strings differ from before: once a second for a clock design with seconds, once a minute for one without.
- A hidden part is not drawn.

## 6. Time and Elapsed Time

- Time and date follow the PC's clock and time zone.
- The elapsed time is `H:MM:SS`. While not streaming it is `0:00:00`; whether to hide it is the design's choice through `showWhen`. Reconnecting counts as live: LIVE and the elapsed time stay.

## 7. Design Editor

- Select a part on the Stream screen page and open it with "Edit design".
- It shows the part's look (on a checkerboard and on the stream's backdrop), the list of elements, and the selected element's settings. A change shows at once.
- Undo, redo, return to the built-in design, and save under another name. Editing a built-in design makes a copy.
- The screen's details are written in the UI documents when it is built.

## 8. Error Handling

| Event | Handling |
|---|---|
| `stream-parts.json` is damaged | Set aside, start empty, log a warning |
| A design cannot be read or is over the limits | Not used; the built-in design shows instead. The stream does not stop |
| The render target cannot be made | Only that part is not shown; its state holds the reason |

## 9. Security and Privacy

- A design is treated as data that may come from outside. It cannot hold a program, a URL, or a file path; its size, number of elements, and ranges of numbers are checked when it is loaded.
- The telop's text is not logged.

## 10. Testing

- EditMode: insertions (unknown names, `{` in the text), date and weekday, elapsed time, limits, saving and loading, the built-in design when one is missing.
- PlayMode: a part is drawn at its place in the stream's target, its background is transparent, and there is no LIVE while not streaming (read back from pixels).
- Performance: with three parts, the time of frames that draw and frames that do not.

## 11. Order of Implementation

1. The Stream screen page (no parts yet; Stage detailed design 7.6, `setup.md` chapter 21)
2. The parts themselves, with built-in designs for the clock, elapsed time, and telop
3. The design editor
