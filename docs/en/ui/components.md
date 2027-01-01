# Shared Components

## 1. Purpose

This document defines the appearance and behavior of the shared components that screens are built from (system design 14.5, 14.34).

All values (color, spacing, radius, type) use the tokens in `design-system.md`. The visual reference is `docs/assets/ui/styleboard.html`.

For each component, the following states are defined:

- Normal
- Hover
- Focused (keyboard focus)
- Pressed
- Disabled
- Error (input components only)

---

## 2. Common Behavior

| Item | Behavior |
|---|---|
| Focus | A part selected with the keyboard shows a 2px `Accent Line` outline, 2px outside |
| Disabled | Background `Surface 2`, text `Disabled`, no shadow. A tooltip tells why it cannot be pressed |
| Tooltip | Added to parts that need an explanation (3.12) |
| Text | Always taken from localization keys (`ui-guidelines.md`) |
| Size | Anything that can be pressed is at least 24px |

---

## 3. Components

### 3.1 Button

| Kind | Appearance | Use |
|---|---|---|
| Primary | Background Primary, text On Accent, Glow shadow | The most important action on a screen (about one per screen) |
| Secondary | Background Surface 3, text Text, 1px border | Other actions |
| Danger | Soft Live background, text Live, Live border | Actions that are hard to undo, such as ending the stream |

- Shape Radius Control (rounded rectangle), text Button style, padding 8px vertical and 18px horizontal.
- Moves down 1px while pressed.
- A Danger action runs only after a confirmation dialog (3.11).
- A name the user gave (such as a sound effect's) is shown as it is, not looked up in the string tables and not read as rich text (`PlainText`).

### 3.2 Icon Button

- A 38px circle. Background Surface 3, 1px border.
- For parts with a state, such as mute, the on state uses background Secondary and icon On Accent.
- An icon alone rarely conveys its meaning, so an icon button always has a tooltip.

### 3.3 Toggle

- 44×26px with Radius Round (13px, half the height) and a 20px round thumb.
- Off: background Surface 3, thumb Text 2. On: background Primary, thumb On Accent, Glow.
- On and off differ by thumb position as well as color.
- Always placed with its label text.

### 3.4 Slider

- A 6px track. The part up to the value is Primary; the rest is Surface 3.
- The thumb is an 18px circle (fill Knob, edge Primary). Knob is light on dark backgrounds and white-ish on light ones, so the thumb does not look heavy on light.
- The current value is shown nearby as a number (Numeric or tabular digits) with its unit (for example `−12 dB`, `+4`).
- A slider over a few choices in order, whose numbers would mean nothing, stops only on them and shows the chosen one's name instead of a number (for example Voice Lab's mood).

### 3.5 Level Meter

- 24 separated bars showing a level such as volume.
- The normal range is Success, the upper 25% is Warning, and the very top (the top 2 of 24) is Error red, so it is clear the signal is about to clip.
- The lit segments use vivid fill colors (Success Fill, Warning Fill, Error Fill), so they do not look heavy or dull on light backgrounds.
- The amount is readable from the number of lit bars as well as the color.

### 3.6 Dropdown

- Background Background, 1px border, Radius S, a down arrow at the right end.
- Long option text is wrapped or the width grows; it is not truncated. Wrapped text makes the field taller. UI Toolkit kept a narrowed field one line high and the wrapped text ran out of it (2026-12-29), so once the width is known the height the text needs is measured and kept as the field's minimum (`SelectField.FittedHeight`).
- The field is as wide as its longest option, whatever is selected, so it keeps its width when the choice changes and the list opens as wide as the field.
- The list opens below the field, above it when there is no room below, and right-aligned with the field when it would pass the right edge of the window; it never leaves the window.
- When it fits neither below nor above, it opens on the side with more room, as high as the window allows, and its options scroll (Scroll Bar, 3.22). It opens scrolled to the selected value, and scrolls to the row the keyboard moves to. With many options, the list ran out of the window and the lower options could not be chosen (user report, 2026-12-05).
- Option text can be data, such as device names or users' descriptions, so it is never parsed as rich text.

### 3.7 Text Field / Numeric Field

- Background Background, 1px border, Radius S, label above (Caption-like, Text 2).
- Example text (placeholder) is shown in Text 3, so it reads as an example and not as an entered value. It goes away when the field is focused. Left in view, the first characters typed were shown as the example, with the caret where the example ended (the user's report, 2026-10-25). The space before and after the text belongs to the text element, not the box: Unity drew an empty field's caret at the box's inner edge, ignoring the box's padding, so the first click put it left of where the text then started (the user's video, 2026-10-25). A one-line field does not take Enter: Unity moved the caret to the start on Enter, so after Japanese input committed a word with Enter, what was typed next went in near the start (the user's report, 2026-10-25).
- A Text Field takes Japanese input (IME). Unity's `TextField` keeps the word being composed in its text; on commit it replaces that with the first character and adds the rest in the same frame, but leaves the caret at the composition's end. So the second character stayed behind the others: "こんにちは" became "こにちはん" (the user's log, 2026-10-31; #74). Moving the caret did not change where characters went. The committed characters themselves arrive in order, so `TextInput` rebuilds the text from them when the last one arrives, before the frame is drawn (`ImeCommit`).
- The text caret is drawn in Text and the selection in Primary Wash, which is see-through. Unity's default caret is dark and could not be seen against the background (the user's report, 2026-10-31). Unity draws the selection over the text, so in opaque Accent Line a name selected whole could not be read (the user's report, 2026-11-15).
- On focus: border Accent Line and a 3px Glow outside. Unity cannot draw an outer glow, so the Accent Line border alone shows focus (UI foundation detailed design 6.7).
- A numeric field uses right-aligned tabular digits with a unit box on the right (for example `Hz`).
- Long text (a prompt, for example) uses a multi-line Text Field (`TextInput.Multiline`): four lines high to start, wrapping. Enter adds no line break: it commits Japanese input, and the text sent keeps no line breaks.
- On error: a 2px Error border, and below it a △ icon and the error text. The error text says what is wrong and what to do.

### 3.8 Tab

- Underline style. The selected tab has text Text and a 2px Accent Line underline; others have text Text 2.
- Scrolls horizontally when there is not enough width.

### 3.9 Setting Row

- On the left, the setting name (Body, weight 500; Regular when the font has no medium weight) and its description (Caption, Text 3); on the right, the control (up to 260px).
- Rows are separated by a 1px divider.
- The control fits in 260px. Segmented items have short names ("Standard", "AV1"), and anything more goes in the description. A value too long for it, such as a folder's path, goes under the description (`SettingRow.TextArea`) instead of on the right, and wraps there, so every row's control lines up.
- Values are in Text, more readable than the description.
- A setting is explained in a Help Hint after its name (3.28, `SettingRow.HelpKey`), not in the description line. The description line is for a note that shows in a situation (not encrypted, AV1 not available, and so on) (user decision, 2026-11-22).
- More than one control on a row (a button and a toggle, for example) has the S space (8px) between them (`SettingRow.ControlsClass`). A device's Dropdown with its "Search again" Button (`DeviceRow`) gives the Dropdown up to 260px and puts the Button beside it: sharing 260px, the device's name wrapped a word a line. The rendering quality's row takes up to 300px too, to fit its choice (`screens/setup.md` chapter 18).
- On narrow screens the control moves below the description. The name and description keep at least 240px: UI Toolkit breaks the line by the minimum width, not by the basis alone, so without it the text was squeezed beside the control, one character a line.

### 3.10 Card

- Background Surface 2, 1px border, Radius M, padding M.
- A title at the top (13px, weight 700, Text). A status chip (3.13) can sit at its right end.
- Cards in the same row share padding and layout.
- Add the top line, the title bar, and the wash behind the title. Every other card in a row uses Secondary (`design-system.md` 3.6).
- A collapsible card opens and closes its body when its title band is pressed.
  - A chevron (Text 2, 16px) sits at the right end of the title band. It points down while closed and up while open, and turns Text on hover.
  - The title band takes keyboard focus; Enter or Space opens and closes it. The focus outline is drawn 2px inside the title band (the band reaches the card's edges, so an outline outside it would cross the card's border and be clipped by the scrolling screen).
  - While closed, only the title band shows, with its bottom corners rounded too. The status chip sits in the title band, so it stays visible while closed.

### 3.11 Dialog

- Background Surface, 1px border, Radius L, padding L, a large shadow. Maximum width 420px.
  - The Unity implementation uses a scrim that darkens the whole screen instead of a shadow (UI foundation detailed design 6.4).
- Title (17px, weight 700), body (Text 2), buttons at the bottom right.
- When confirming an action that is hard to undo, the action button is Danger and the other is a Secondary "Cancel".
- The body says what will happen if the action runs.
- Read-only content needed to decide (such as a model's terms of use) may go under the body. Focus moves only between the buttons.
- A dialog that only shows something to read (such as a registered avatar's terms of use) has one button, a Primary "Close", and no "Cancel". Focus stays on it, and Esc closes it too.

### 3.12 Tooltip

- Appears after the mouse rests on a part for about 0.5 seconds and disappears when it leaves. Also appears on keyboard focus. The time and position numbers are defaults and may change (UI foundation detailed design 7.6).
- Background Surface 3, a 1px border tinted toward Primary, Radius S, Caption-like text. Maximum width 260px.
- Text of two or more lines is narrowed to the narrowest width that keeps its number of lines, so the lines come out alike (`TextBalance`): Japanese wraps at any character, which left one or two characters alone on the last line (user's remark, 2026-12-30). The width is worked out after the first layout, from the laid-out widths (before it, the box's padding read as 0 and the text was measured 20 px too wide). One with a shortcut key stays as it is.
- Japanese help of two or more sentences and 40 characters or more breaks after each 。, so each sentence starts on a new line. English is not broken: it wraps between words, and a sentence on its own often left one word alone on its last line.
- Shown above the part, or below it when there is no room above. Never extends beyond the screen edge.
- The content is one sentence saying what the action does. A shortcut key, if any, is added to the right.
- On a disabled part, it says why it cannot be pressed and when it becomes available.
- Do not write content that only restates the control (such as "This is a button").

### 3.13 Status Indicator (Chip)

- A rounded rectangle with Radius S holding an icon, text, and optionally a number (tabular).
- Colors and shapes per status follow `design-system.md` 3.4.
- The text is bold in a vivid status color, so it reads clearly like a lit LED. The background is the status surface (opaque) and the border is the status line.
- Only the live indicator blinks its icon slowly. With reduced motion it does not blink.

### 3.14 Notification

- Background Surface 2, 1px border, Radius M. A status icon on the left, a bold heading and body on the right.
- Errors mix a little Error into the border and background.
- The body says what to do next (for example "Check the USB connection, then try again.").
- By default notices appear at the bottom right; Info and Success hide after about 5 seconds and Warning after 8 seconds. Errors stay until closed. Up to 3 are shown at once. The position and times are defaults and may change (UI foundation detailed design 7.8).
- Long work shows as a progress notice (Info): the body says the current stage, and a Progress Bar (3.15) sits under it while the fraction is known. It stays until the work ends, then the result (a success or an error) takes its place.
- A notice about something the user can act on may have one Button (Secondary) under the body (such as "See what's new" for a new version). A notice with a Button stays until it is pressed or closed. Pressing it closes the notice.
- Users choose which notices show (all, warnings and errors, or errors only); errors and notices of the application's updates always show (UI foundation detailed design 7.8.1).
- Notices that do not fit are kept waiting, not dropped, and appear in turn with errors first. The number waiting is shown at the corner end of the stack as "N more notices". It looks different from the notices so that it is not overlooked (a plus icon, bold Caption, Text on Tint, an Accent Line border, Radius S).

### 3.15 Progress Bar

- 8px high with Radius Round. Progress is filled with a gradient from Primary to Secondary.
- Above it, show what is progressing and the current value (for example "RVC training · epoch 120 / 300").

### 3.16 Navigation Item

- A vertical menu on the left with an icon and text.
- Selected: background Tint, text Text, a 3px Accent Line at the left edge.
- Each item has a tooltip describing the screen's role.
- Operated with Tab and Enter. The Up and Down keys also move between items.
- **Quit** sits at the bottom, above the version. It is not a screen, so it never shows as selected. Pressing it opens a confirmation dialog (3.11). The confirm button is normally Primary; while streaming or recording, the body says what ends and the dialog is Danger (Cancel gets focus).

### 3.17 Preview

- The stream video preview. Keeps 16:9 and uses Radius M.
- The numbers are not over the video but in a row right under the preview, because they covered what is placed in its corners (the user's request, 2026-12-30). The row starts with the frame rate of the video that is streamed and recorded, as a status indicator (3.13) with the name "Stream video": Success from 90% of the set frame rate, Warning below (a healthy stream is measured a little under it now and then; the user's request, 2027-01-01), with a tooltip explaining what it means.
- To its right, on the live screen only, is how many images a second arrive from the tracking camera, as a status indicator with the name "Camera": Success from 20 fps, Warning below. It shows only while images arrive. A slow camera could not be told from broken tracking (the user's request, 2027-01-01).
- To its right are the resolution and bitrate in Text 2, such as "Stream preview · 1920×1080 · 6,000 kbps". The bitrate is left out while nothing is being encoded.
- While there is no stream video yet, "No stream video yet" is shown in the middle and the numbers are hidden.
- A full-screen icon button sits at the bottom right. In full screen, only the video fills the screen; `Esc`, the same button, or the `F` key returns. The same button or `F` also enters it, so entering and leaving match. Right after entering, "Press Esc or F to return" shows for a moment.
- While a video is selected, `Esc` first clears the selection (placement editing, UI foundation detailed design 9.8); with nothing selected it leaves full screen.
- Full screen is a way of showing the preview and does not affect the stream output (Stream Render Target) (system design 14.23).
- While a video is selected, the mode switch (3.18) is shown at the top left.

### 3.18 Segmented

- Picks one of two to four options. Used for background, the placement editing mode, and similar. Language (which grows with each string table) and UI size (automatic and six steps) use a Dropdown.
- The outer box uses Radius Control and each item about Radius S (7px). The selected item has background Primary and text On Accent.
- With five or more options, or long text, use a Dropdown instead.
- An option that is coming but cannot be chosen yet, such as full body tracking, may be shown with its text saying so ("Full body (soon)"). It is drawn in the Disabled color, a click does nothing, and the arrow keys pass over it (`SetItemEnabled`).

### 3.19 Media Frame

The frame for editing the placement of a video (game screen, second monitor, and so on) on the stream screen. Operation details are in Chapter 9 of the UI foundation detailed design.

- A selected frame shows a 2px Primary outline and eight handles (12px circles) at the corners and edges. When the frame reaches past the stream screen, the handles sit on the corners and edges of the part that shows.
- Placement editing has two modes, "Layout" and "Crop". The current mode is always shown as "Mode [Layout | Crop]" at the top left of the preview, where it can also be switched.
- In crop mode, the outline and handles turn Secondary and the handles become bars along the edges. The whole video is shown faintly to indicate how far it can be uncropped.
- Pointing at a handle changes the cursor to ↔ ↕ ⤡ ⤢. Inside the frame it becomes the move shape, and over a locked frame the not-allowed shape.
- While operating, position and size (or zoom) are shown small above the frame.
- A locked frame shows "Locked" and no handles. A left click selects the frame behind it, if there is one. A right-click can unlock it.

### 3.20 Layer List

- Lists the videos on the stream screen from front to back. The top is in front. What is not in use, such as a stopped capture, is left out.
- A small "Top is in front" note sits above the list.
- Each row shows "≡" to indicate it can be grabbed, a small picture of the video (thumbnail, 40 × 23px, Radius 4px), the name, and its state (hidden, no video, locked). The thumbnail makes it easy to match a row with the video on the preview; without the video it is plain (Surface 3).
- At the right end of a row, an eye Icon Button (28px) shows or hides the video. Hidden is an eye struck through (told by shape). The same Button does both, and both can be undone. It works on a locked video too. A video that is not on the stream because there is none ("No video") is told apart by the text.
- Clicking a row selects it; dragging it up or down changes the stacking order. While dragging, an Accent Line shows where it will land.
- Right-clicking a row selects its video and opens the same menu as on the preview (3.23). Rows that are hidden or have no video open none.
- Reordering can be undone (`Ctrl+Z`).
- From the keyboard, up and down move the selection, and `Ctrl`+up or down moves the selected video one step forward or backward, the same as `]` and `[` in the preview.
- The selected row has a Tint background and a 3px Accent Line on the left (as a Navigation Item). Rows that are hidden or have no video show the name in Text 3 and a faint thumbnail and cannot be selected. A locked video cannot be reordered.

### 3.21 Key Hint

- A small box showing a shortcut or operation. Background Background, 1px border, radius 5px, Monospace 11px.
- The box fits the text height and is vertically centered with the text next to it. It does not stretch to the row height.

### 3.22 Scroll Bar

- No arrow buttons. An 8px-wide thumb with 4px radius sits in a 12px-wide bar.
- On whole screens and in the right column of the stream screen editor, the bar lies over the padding at the right instead of beside the content, so the content keeps its width when the bar appears. A changing width changed the height of the preview, which follows it, and the bar kept coming and going (the user's report, 2026-12-30).
- The thumb is Primary at 55% opacity, and 90% while hovered. The track is a rounded Surface 2.
- It stays quiet against the screen while the palette color keeps it cute.

### 3.23 Popup Menu (right-click menu)

- A menu that opens where the user points. Background Surface, 1px border, Radius M, 6px padding, at least 250px wide.
- Each row has a check showing whether it is on (Accent Line), the item name, and its shortcut (Key Hint). Rows are at least 32px high.
- The row under the mouse and the row chosen with the keyboard get a Tint background. Items that cannot be used have Disabled text and cannot be chosen.
- Separators are 1px Border lines.
- Each item has a tooltip saying what it does.
- When it opens it takes keyboard focus: up and down move, Enter runs, Esc closes. Running an item or pressing outside closes it. Focus then returns to where it was.
- Near the edges of the screen it opens to the left or upwards so that it stays on screen.

### 3.24 Table

- Each column sets its width, alignment (left or right), and kind of text. The header and every row use the same column definitions, so columns always line up.
- Text is left-aligned; numbers are monospace and right-aligned so their digits line up.
- Each cell has S (8px) padding on both sides, so neighbouring columns are always 16px apart.
- Headers use Caption and Text 3. Rows are at least 36px high, separated by a 1px Border line.
- A column can take the remaining width (such as a name). Text that does not fit ends with "…".
- When the room is narrower than the columns together, the table scrolls sideways inside itself and never spills out. A vertical wheel still scrolls the whole screen.
- Refreshing a table changes only the texts; rows are not rebuilt.
- Cell text can be data, such as names users typed, so it is never parsed as rich text.

### 3.25 Mixer

- A row per source, in shared columns: the source (name and state), the device, the volume, hear, noise removal, mute, and the level. The column headings are Caption, Text 3.
- 1 px Border lines between rows. The device column takes the remaining width; the others have fixed widths.
- A problem's explanation appears under its row, only when there is one.
- An option that cannot be used is disabled, not removed, so columns line up and the value shows. A column a row has no option for stays blank.
- Without enough width, the column headings hide, rows wrap, and each control carries its name.
- A column's explanation is a Help Hint (3.28) after its heading, not lines under the table. With the headings hidden, it follows the name each control carries.

### 3.26 Step Indicator

- Shows where the user is in work split into steps (for example, Voice Lab's flow for making a voice, system design 14.13).
- Each step shows its number, "STEP 1" (monospace, 13px like the name: 11px was too small; user's request, 2026-12-29), and its name inside a frame with Radius Control corners (the number with Radius S). Steps sit in a row and wrap when narrow.
- The current step: Accent Line frame, Tint background, Primary behind the number. Finished steps: the success color behind the number. Steps not reached: Text 2.
- Finished steps can be pressed to go back. The current step carries `aria-current="step"`. Color is not the only cue: the current step also differs in frame and background.
- Buttons that move on name the step they lead to (for example, "STEP 2: Shape the timbre").

### 3.27 Candidate Tile

- A frame for comparing several candidates and choosing one (for example, Voice Lab's STEP 1, system design 14.14). At least 200px wide, as many per row as fit.
- At the top: a play icon button (3.2) and the candidate's name; the chosen one has a status chip (3.13, ✓ and "Picked"). A candidate made near another says so under its name in a caption ("From candidate 3").
- In the middle: numbers (pitch, pitch range, and the seed when given; monospace) and the range drawn as a band on a shared scale. Every candidate uses the same scale so they compare.
- At the bottom: a Pick this voice button (Secondary).
- The chosen candidate has an Accent Line frame and a Tint background.
- A sort control (Segmented, 3.18) may sit above.

---

### 3.28 Help Hint

- A 16px Info icon after a name, a column heading, or a slider's name (`ValueSlider.HelpKey`), in Text 3, Text on hover, XS (4px) after the name.
- Its tooltip (3.12) explains the item. It is not about an action, so it may be more than one sentence, but at most five, within the 260px width (raised from three; user decision, 2026-11-22).
- It takes keyboard focus, and shows the tooltip on focus too.
- It keeps the screen short (the user's request, 2026-11-11). What the user must read to avoid a mistake (losing data, for example) is written on the screen, not hidden here.
- Why a control is disabled goes in that control's tooltip (3.12), not in a Help Hint.

### 3.29 Page Index

- A row of links to a page's Cards, under the page's Tabs (3.8), using the Cards' titles. Pages had grown long and reaching a Card took effort (user's request, 2026-11-22).
- Links look like small buttons (13px, Text 2, on Surface 2 with a 1px border and Radius Control). On hover the fill becomes Surface 3 and the text Text. They are quieter than the Tabs and look different from them, S (8px) apart.
- Pressing one scrolls until the Card's top edge is M (16px) below the top of the screen, opening the Card if it is closed, and moves focus to the Card's title if it can take focus.
- They take keyboard focus and are pressed with Enter or Space.
- Not shown on a page with fewer than two Cards.
- It scrolls with the screen (not fixed).

### 3.30 Color Picker

- A 32px square button filled with the current color opens it below, or above without room below. Pressing the button again, pressing outside, or `Esc` closes it.
- From the top: 24 colors to choose at once (neutrals, pale colors, strong colors), an area for how vivid (left to right) and how bright (bottom to top) the color is, and a bar for the hue. Pressing or dragging on any of them changes the color at once, and the picker stays open.
- The thumbs are black dots in a white ring, so they show on any color.
- With the keyboard, `Tab` moves between them, and the arrow keys move in the area and on the bar by 2%.
- Passing through a gray or black does not lose the hue chosen.

## 4. Adding a Component

1. Confirm that the existing components are not enough.
2. Add the specification to this document and `docs/ja/ui/components.md`.
3. Add a sample to `docs/assets/ui/styleboard.html`, and to the component gallery screen in the Unity Editor (UI foundation detailed design 7.7).
4. Check the display in dark, light, Japanese, English, and each color view.
