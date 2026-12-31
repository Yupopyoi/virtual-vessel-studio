# Stream Parts Detailed Design

## 1. Purpose

Designs the parts laid over the stream video (clock and date, elapsed time, telop, picture) and their designs (system design 11.17). Editing where they go is in Stage detailed design 7.6 and UI `stream-screen.md`.

Status: built up to step 2 of chapter 11. The design editor (chapter 7) and the user's own designs are step 3.

## 2. Responsibilities and Boundaries

| Component | Module | Role |
|---|---|---|
| `StreamPartService` | Stage | The list of parts, saving, and when to draw. Offers an `IFrameSource` per part, which joins the placement editor |
| `StreamPartScreen` | Stage | One part's `IFrameSource`: its quad (`StreamQuad`, shared with the captured videos) and its drawing |
| `PartDesign`, `PartElement` | Stage | A design's data (boxes, texts, lines). `PartDesignReader` reads it from JSON and checks the limits and ranges |
| `PartContent` | Stage | Makes the strings from the inserted values (pure functions) |
| `PartColors`, `PartRecoloring` | Stage | The user's colors, and making a copy of a design with them (pure functions) |
| `IPartLook` | Stage | What a part looks like: `DesignLook` draws a design, `PictureLook` shows a picture |
| `PartRenderer` | Stage | Builds UI Toolkit elements from a design and draws them into the part's target |
| `StreamLiveState` | Stage | Whether the stream is live, and the elapsed time. Application makes it from Streaming's state and passes it |
| `StreamPartInputs` | Stage | The clock, the `StreamLiveState`, and the folder of the registered parts Application passes. Without them there are no parts, and the rest of Stage works as it does |
| `SavedPartLibrary` | Stage | Saves and lists the parts the user registered (3.6) |
| Adding parts, the design editor | UI | Uses only `IStreamParts`, the interface Stage owns |

- Stage does not reference Streaming (system design 11.17). `IStreamingService.Elapsed` already has the elapsed time.
- The UI's colors and styles (the `vv-` tokens) are not used. Only the design's data decides how a part looks.

## 3. Data

### 3.1 Part

| Item | Value |
|---|---|
| `id` | `part-<GUID>`. Also the key in `screens` of `stage-settings.json`, so the placement is saved in the same form as the other videos' |
| `kind` | `clock`, `elapsed`, `telop`, `picture` |
| `name` | The user's name for it. Empty means the kind's name |
| `designId` | The design's id |
| `text` | The telop's text (up to 500 characters) |
| `timeZone` | Whose time a clock shows: `pc` (the PC's time zone, the default), `jst` (Japan), `utc` (universal time) |
| `weekday` | How the weekday is written: `ja` (木), `en` (Thu) |
| `textMode` | How a telop's text shows: `lines` (several lines, the default) or `flow` (flowing on one line) (3.5) |
| `flowSpeed` | How fast it flows: 20 to 400 of the design's pixels a second (120 by default) |
| `backgroundColor`, `textColor`, `accentColor` | The user's colors (`#RRGGBB`). Without one, the design's (3.4) |
| `backgroundOpacity` | The background's opacity (0 to 100%). Without it, the design's |
| `picture` | A picture part's copy, by its file name (3.3) |
| `saved` | The id of its registration (3.6) |

- There can be up to 32 parts, as each has a render target of its own. The kind cannot change later.
- A new part goes in front of everything else, the avatar too, at its own size (pixels on a stream 1920 wide): a clock top left, the elapsed time top right, a telop bottom center, a picture in the middle of the screen. What is larger than the screen is made to fit it in its shape. It goes a little aside when one of its kind is there already. When a change of design changes the shape, the top left corner and the size of the texts stay (and a telop's width).

### 3.2 Design

A tree of nested elements. A design has at most 64 elements, 8 levels, and 256 KB of file. A design over these, or with a value out of range or unknown, is not used; it is not repaired. The JSON has `schemaVersion`, `kind`, `width` and `height` (pixels on a 1920×1080 stream), and `root` (the outermost element).

| Element | Values |
|---|---|
| Box (`box`) | Direction, alignment, gap, padding, whether it takes the room left (`grow`), background color and opacity, border color and width, corner radius, child elements |
| Text (`text`) | String (with insertions), font, size, weight, color, alignment, `grow`, whether it wraps and gets smaller to fit its box (`fit`, down to 35%) |
| Line (`line`) | Direction, length, thickness, color |

- `colorRole` (`none`, `background`, `text`, `accent`, `on-accent`) says which of the user's colors an element takes (3.4): a box's background, a text's or line's color.
- Every element has `showWhen` (`always`, `live`, `not-live`). The LIVE sign is a box with `live`.
- There are six insertions: `{time}` (`9:05`), `{seconds}` (`07`), `{date}` (`12/31`), `{weekday}`, `{elapsed}`, `{text}`. An unknown one is shown as it is written.
- A `{` in the user's text is not read as an insertion: values are inserted once only. Markup tags (rich text) are off as well.
- A font is chosen by id (`sans`, `mono`). A design cannot point to outside files or URLs.
- The clock has a dark and a light design for each arrangement of the time and the date: side by side, time above, date above. The arrangement is chosen in the Design dropdown (the user's request, 2026-12-30). In the ones above each other, LIVE is beside the date.

### 3.3 Pictures

- PNG and JPEG files up to 64 MB can be chosen (as for the backdrop's pictures, Stage detailed design 7.5).
- The chosen file is copied into `PartPictures/` in the project's folder as `picture-<GUID>.<extension>`. Moving or deleting the original changes nothing.
- The part's name is the file's name at first, so that it can be told apart in the stacking order list.
- Taking the part off the stream screen deletes the project's copy; the registration's stays (3.6). Copies no part uses are deleted at startup; only files with a name of the form the application gives are. None are deleted at a startup where `stream-parts.json` was damaged and could not be read.
- A picture has no design, colors, or text. With its background at 0%, a clock over a picture is a clock in a frame of the user's own.

### 3.4 Colors

- The background, text, and accent colors and the background's opacity can be changed for each part (the user's request, 2026-12-30). A color not set is the design's, so one alone can be changed.
- The design does not change: a copy with the colors is made and drawn. The opacity of texts, lines, and the accent stays the design's.
- The accent is the color of the LIVE sign and of a telop's line. When it is changed, the text on it (`on-accent`) becomes black or white, whichever reads better (WCAG 2 contrast ratio).
- The user's colors stay when another design is chosen. "Use the design's colors" takes them all away.

### 3.5 How a Telop's Text Shows

- "Several lines" shows the whole text at once: it wraps, and gets smaller when it does not fit (`fit` in 3.2).
- "Flowing on one line" keeps the design's text size on one line and moves it from right to left without end (the user's request, 2026-12-30). A line break becomes a full-width space. Spaces the user put in stay.
- Only a design's `fit` texts flow: they are where the user's text of any length goes.
- It starts with the beginning of the text in view. After the end, a gap of twice the letters' height, and the beginning follows. For a short text the gap is as wide as its room, so that it never shows twice side by side.

### 3.6 Registered Parts

A part is registered and then shown on the stream screen (the user's decision, 2026-12-30). The registrations are shared by all projects.

- A new part is registered and on the stream screen at once. When another registration has its name, a number is added, such as "Clock 2".
- A part on the stream screen names its registration in `saved`. Changing how the part looks (its name, design, text, colors, and so on) changes the registration too. A registration can be shown only once in a project (the user's request, 2026-12-30); where an earlier version showed it more than once, changing one changes all. In other projects it shows when they are opened next.
- Each part has its own place and size. The registration remembers where it was last put, for the next time it is shown. When a part is there already, it goes a little aside, to the side with room. Being locked or hidden is not carried over.
- Taking a part off the stream screen leaves it registered. Deleting a registration also takes its parts off the stream screen of the open project.
- Where: `StreamParts/saved-<GUID>/` in the Data Root, with `saved-part.json` (with `schemaVersion`; `addedAtUtc`, `part` in the form of 3.1, and `layout` in the form of `screens` in `stage-settings.json`) and, for a picture part, a copy of the picture. That is apart from the project's copy, so it stays when the part is taken off. Changes are written together after a moment, as the parts' are.
- A part on the stream screen is always registered. A part made by an earlier version, or whose registration is gone (reset in the Danger Zone, deleted in another project, and so on), is registered again from what the project's file keeps of it, when the project is opened next. For that, `stream-parts.json` keeps the part's content too. A registration whose folder is there but cannot be read is not written over: the part is registered under a new id.
- Only folders with a name of the form the application gives are read or deleted. A registration that cannot be read is not listed, and not deleted either.

## 4. Saving

- Parts: `stream-parts.json` in the project's folder (with `schemaVersion`, `ConfigFileStore`). The parts are a list, not keyed by id: `ConfigFileStore` takes a field that is gone for an unknown one and writes it back, so a deleted part would return. Parts of an unknown kind and unknown fields are not shown but kept.
- `parts` are the current scene's parts, `scene` its id, and `scenes` the parts of the scenes not shown (`{ "id", "parts" }`) (Stage detailed design 7.7). A picture's copy is deleted once no scene has a part with it. Deleting a registration takes it off every scene.
- A deleted part's placement stays in `stage-settings.json` for the same reason. Ids are never used again, so it does no harm.
- The user's designs: `PartDesigns/<designId>.json` in the same folder. One damaged file leaves the other designs usable.
- Built-in designs: JSON of the same form shipped with the application (`Resources/StreamParts/Designs`), a dark and a light one for each kind. Their ids start with `builtin-` and cannot be overwritten.
- A part whose design is missing shows with its kind's built-in design and keeps its `designId`. When the file is back, so is its look.
- A file written by a newer version is not overwritten (CLAUDE.md 25).

## 5. Drawing

- Each part has a `PanelSettings` with a transparent background and a `RenderTexture`, put on a quad of the `StreamScreens` layer (like the quads of Stage detailed design 6.2).
- A picture is copied once, when it is read, with its colors multiplied by their opacity (`StreamPicture`). That is done before it is made smaller, so that colors hidden in clear pixels do not show at the edges. The copy's long side is at most 2048 px, with mipmaps. Startup does not wait for the reading; the picture shows when it is read.
- The drawing has its colors multiplied by their opacity, so a shader that lays it over as it is (`StreamPart`) is used. It tests the depth of the opaque videos and writes none.
- The target's size is the design's size times its scale on the stream screen, so that text stays sharp when enlarged. While being resized it is not remade; it is remade once the size is confirmed. The long side is at most 2048 px.
- A telop takes any shape: its height decides the scale, and its width is room for the text. Widening it changes neither the text's size nor the height, and the text wraps less (the user's request, 2026-12-30). While being resized it is drawn in the new shape as soon as the drawing before is finished: stretching the earlier one would make the text look wider.
- A part is drawn again only when its strings differ from before: once a second for a clock design with seconds, once a minute for one without.
- The panel stays while the part shows, and when only texts change, only they are replaced. Making the panel for each drawing took up to about 15 ms in that frame, leaving it about 5 ms (three parts, 1080p, about 3 ms for a frame that does not draw, 2026-12-30).
- The panel is made at the first drawing, at the start of a frame (`Tick`). Made while the panels update, as in a button's handler, it leaves the whole window black for one frame. This was found in scene switches and checked with the pixels of a real window (2026-12-31).
- A flowing text is two copies of the same text, whose positions alone move each frame (`FlowingText`): the text is not laid out again and no target is made again.
- When the size changes, the part is drawn into a new target and its earlier picture shows until that is ready.
- A hidden part is not drawn, and its panel is taken away.

## 6. Time and Elapsed Time

- Time and date follow the PC's clock. Each clock has a time zone: the PC's, Japan's, or universal time (UTC) (the user's request, 2026-12-31). The date and the weekday are those of that time zone. Japan has no daylight saving time, so its time is UTC plus nine hours.
- The elapsed time is `H:MM:SS`. While not streaming it is `0:00:00`; whether to hide it is the design's choice through `showWhen`. Reconnecting counts as live: LIVE and the elapsed time stay.

## 7. Design Editor

- Select a part on the Stream screen and open it with "Edit design".
- It shows the part's look (on a checkerboard and on the stream's backdrop), the list of elements, and the selected element's settings. A change shows at once.
- Undo, redo, return to the built-in design, and save under another name. Editing a built-in design makes a copy.
- The screen's details are written in the UI documents when it is built.

## 8. Error Handling

| Event | Handling |
|---|---|
| `stream-parts.json` is damaged | Set aside, start empty, log a warning |
| A design cannot be read or is over the limits | Not used; the built-in design shows instead. The stream does not stop |
| A picture cannot be read (its copy is missing or damaged) | The part stays and shows nothing, and a warning is logged |
| The chosen file is too large or no picture | No part is added, the screen says why, and no copy is left |
| Registering a picture, or showing a registered part, fails | Nothing is left, and the screen says so |
| A registered part cannot be read | Not listed; its folder stays, and a warning is logged |
| The render target cannot be made | That part keeps its earlier picture, and a warning is logged |

## 9. Security and Privacy

- A design is treated as data that may come from outside. It cannot hold a program, a URL, or a file path; its size, number of elements, and ranges of numbers are checked when it is loaded.
- The telop's text and the original name of a picture's file are not logged.
- Only names of the form the application gives are accepted for `picture` in the saved file: editing it cannot make the application read a file outside the folder.

## 10. Testing

- EditMode: insertions (unknown names, `{` in the text), date and weekday, elapsed time, limits, saving and loading, the built-in design when one is missing, a copy with the user's colors, copying, reading back, and deleting pictures, the files refused, registering a part, showing it in another project, a change reaching the registration and its other parts, and registering a part again whose registration is gone.
- PlayMode: a part is drawn at its place in the stream's target, its background is transparent, and there is no LIVE while not streaming, the user's colors and a clear background, and no color at the edges of a picture's clear parts (read back from pixels).
- Performance, measured with three parts at 1080p (2026-12-30, in the Editor, medians): a frame that does not draw takes 3.3 ms against about 3.0 ms with the panels taken away, one that draws 3.9 to 4.0 ms (at most 4.9 ms). With more parts (clocks and telops, 960×540, in the Editor, 2026-12-30), the median frame takes 3.0 ms with none, 3.2 ms with 3, 3.7 ms with 16, and 4.4 ms with 32; the longest around a redraw of all 32 at once was 16.3 ms.

## 11. Order of Implementation

1. The Stream screen (no parts yet; Stage detailed design 7.6, UI `stream-screen.md`)
2. The parts themselves, with built-in designs for the clock, elapsed time, and telop; then the user's colors and pictures, and registering parts
3. The design editor
