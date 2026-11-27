<p align="center"><img src="docs/app-icon.png" width="96" alt="Dynamic Screenshot icon"></p>

# Dynamic Screenshot

A lightweight Windows screenshot tool for capturing **more than fits on the screen**. Press **Alt + S** to select
an area, then extend it: the app scrolls the content for you, or follows your own mouse wheel, and stitches
everything into one long (or wide) image. Annotate it in a minimal editor and save it as **PNG, JPEG or PDF**.

<p align="center"><img src="docs/editor.png" width="560" alt="The editor with annotations"></p>

## Features

**Lives in the notification area**
- No taskbar buttons: the app sits next to the clock (or under the **^** arrow). The editor minimizes there too.
- Click the icon to open **Settings**, or to bring back an open editor. Right-click for every option (capture,
  settings, screenshots folder, open editors, exit). Launching the app again also opens Settings.

**Capture, the Lightshot way**
- Global shortcut **Alt + S** (configurable).
- The desktop is softly blurred and dimmed; the area you select stays sharp. Blur and dim strength are adjustable.
- Click a window or its content area to select it (scroll the mouse wheel to switch between the content area and the
  whole window), or drag any rectangle. Resize it on the spot from its edges and corners, or drag it to move it.
  **Esc** makes it all disappear.
- A **tool bar** stands beside the area and an **action bar** lies under it, as in Lightshot (they move to the other
  side, or inside, near the screen edges). Draw right on the area: **pen, line, arrow, rectangle, marker, text,
  color** and **undo**, then Dynamic Screenshot's own **select, ellipse, numbered steps, stickers, spotlight, blur,
  redact** and **eraser**. Click a tool again (or press Esc, or right-click) to put it down and adjust the area again.
  The color button (or a right-click on a tool) opens the tool's color, size and style; **Ctrl + wheel** changes the size.
- The action bar: **copy the text** in the area, **open in the editor** (Enter), **print**, **copy** (Ctrl+C),
  **save** (Ctrl+S, PNG, JPEG or PDF) and **close** (Esc). What you drew comes along.

**Dynamic scrolling: the mouse wheel or the arrow keys**
- With an area selected, press **↓ ↑ ← →** or turn the **mouse wheel** (Shift + wheel or a tilt wheel for sideways)
  and the scrolling capture starts that way, even with a drawing tool picked. Once something has been captured, the
  direction stays on that axis: up/down or left/right.
- While it scrolls, the drawing tools **pause**; nothing you drew is lost. Press **Esc** before anything was captured
  and you are back on the area with the same tool. After **Done**, the long screenshot opens in the editor with your
  drawings moved onto the content they were drawn on, and the same tool picked.
- If the area can't scroll that way (most web pages don't scroll sideways), one press is enough for the capture bar
  to say so, and pressing another arrow simply starts over in that direction.
- Hold an arrow key to keep scrolling. **Ctrl + arrows** move the selection.
- The **live preview** appears only once scrolling starts, and grows as it scrolls.
- Open editor and Settings windows step aside while you capture, so you select (and scroll) the apps behind them;
  they come back afterwards.

**Scrolling capture (vertical and horizontal)**
- Scroll with the arrow keys or the mouse wheel, or scroll the app yourself. The selection becomes a live window into
  the app.
- Live preview of the growing screenshot. Sticky headers and footers are kept once, and scrollbars are trimmed away.
- Frames are matched pixel-exactly. If the content is too repetitive to line up safely, the app stops and asks you
  instead of stitching a guess. Work already captured is never lost.

**Editor**
- Thin icon-only tool strip. Names show on hover, and options open in a small flyout beside the active tool.
  A Settings button sits in the top bar.
- Select / move / resize, crop, pen, highlighter, arrow (one or two heads, solid or dashed), rectangle / ellipse /
  line (solid or dashed), text, numbered steps, **stickers**, **spotlight**, blur or pixelate, redact, and eraser.
- Text in any of 20+ installed fonts, bold or italic, in four styles: plain, label, outline and shadow.
- Stickers: check, cross, important, question, star, heart, thumbs up and down, idea, flag, pin and smile, each on
  a colored badge (any color, any size).
- Spotlight keeps the areas you drag bright (rectangle or ellipse) and dims everything else.
- Undo and redo, zoom (Ctrl + wheel, fit width, fit window, 100%), middle-button pan, and copy to the clipboard.
- Redaction and blur replace the original pixels in exported files.

**Export**
- PNG (lossless), JPEG (quality slider), or PDF as a **single long page** (up to the 200-inch PDF limit) or as
  **printable pages** (A4, Letter or Legal; auto, portrait or landscape).
- **Selectable text in PDFs**: the text in the screenshot is read with the text recognition built into Windows
  (offline, on this PC) and laid invisibly over the picture, so it can be highlighted, searched and copied while the
  page looks exactly the same. Redacted areas stay unreadable. On by default; switch it off in Export or Settings.
- **Copy text** (Ctrl + Shift + C) copies the text in the screenshot to the clipboard.
- Long jobs (opening a big capture, saving, reading text) show a loading card with progress instead of freezing.
- Output size of 100%, 75%, 50% or 25%. Use **Save as…** or **Quick save** to your screenshots folder.

**Settings** (four pages; Restore defaults puts everything back)
- **General**: what clicking the tray icon does (open Settings or start a capture), editor on the taskbar or not,
  start with Windows, notifications.
- **Capture**: shortcut recorder, background blur and dimming, copy every capture.
- **Saving**: the screenshots folder (browse, open, or back to the default), default format, JPEG quality, PDF layout
  and paper size.
- **Editor & tools**: switch each tool on or off in the toolbar, and choose the default color, text font, size and
  style, with a live preview.

Everything stays on your PC.

## Keyboard shortcuts

| Where | Keys |
|---|---|
| Anywhere | **Alt + S** start a capture |
| Area selected | **Enter** open in the editor · **Ctrl + C** copy · **Ctrl + S** save · **Ctrl + P** print · **Ctrl + Shift + C** copy text · **Ctrl + Z / Y** undo / redo · **↓ ↑ ← →** or wheel: scroll capture that way · **Ctrl + wheel** tool size · **Ctrl + arrows** move · **Esc** put the tool down, then close |
| Overlay tools | **P** pen · **L** line · **A** arrow · **R** rectangle · **H** marker · **T** text · **V** select · **O** ellipse · **N** step · **S** stickers · **F** spotlight · **B** blur · **D** redact · **E** eraser |
| Scroll capture | **P** pause · arrows one step (hold to keep going) · **Enter** done · **Esc** back to the area (twice to discard once something was captured) |
| Editor tools | **V** select · **C** crop · **P** pen · **H** highlighter · **A** arrow · **R** shape · **T** text · **N** step · **S** stickers · **F** spotlight · **B** blur · **D** redact · **E** eraser |
| Editor | **Ctrl + Z / Y** undo / redo · **Ctrl + C** copy · **Ctrl + Shift + C** copy text · **Ctrl + S** export · **Ctrl + 0 / 1** fit window / width · **Delete** remove selection |

## Build and run

Requirements: Windows 10 (version 2004 or later) or Windows 11, and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
.\src\DynamicScreenshot.App\bin\Release\net10.0-windows10.0.19041.0\DynamicScreenshot.exe
```

The app targets the Windows 10 (2004) SDK for text recognition; that adds the Windows API bindings
(`Microsoft.Windows.SDK.NET.dll`, about 24 MB) next to the app.

The app starts in the notification area. Click the tray icon for Settings; right-click it for every option.
Start it with `--settings` to open Settings straight away, `--capture` to start a capture, or `--tray` to start quietly.

## Tests

```powershell
dotnet test                                   # 232 unit tests: stitching, overlay input rules and bar placement, PDF + text layer, OCR tiling, editing, settings
.\DynamicScreenshot.exe --selftest --browser --ui --report .\selftest
```

The self-test uses the real pieces: screen capture, scroll input, stitching and export. Test pages carry a colored
marker on every row, so each stitched result is checked row by row for missing, duplicated or misplaced content.
`--browser` adds a real Microsoft Edge page (temporary profile). `--ui` drives the actual windows with mouse and
keyboard input, so don't touch the mouse while it runs.

Lightshot-style overlay (passing on Windows 10 at 1920×1080):

| Check | Result |
|---|---|
| UI: select, resize on the spot, tool bar beside and action bar under the area, pen, arrow, undo, color panel, Esc in layers, move, Enter and Ctrl + C (21 checks) | pass |
| UI: ↓ and the mouse wheel start a scrolling capture with the pen picked; the pen pauses, the preview shows only then, and both come back when the capture stops (15 checks) | pass |

Earlier version (all passing on Windows 10 at 1920×1080; middle-click and Space auto-scroll have since been removed):

| Check | Result |
|---|---|
| Text recognition (Windows OCR) of 12–28 px text | 100% of words |
| Long 8,430 px page read in tiles | 60/60 lines, none repeated |
| PDF with selectable text, rendered by Windows' PDF engine | identical to the picture |
| PDF text extracted by pypdf / pdfminer | all words |
| UI: ↓ held, wheel, middle-click drag, → held, Shift + wheel pick the direction | rows/columns verified |
| UI: live preview shows the area at once and grows; not covered by any window | pass |
| UI: → on a page that only scrolls up and down: said after one press, then ↓ starts over downward | rows verified |
| UI: an open editor over the page steps aside, the page is captured, the editor comes back | rows verified |
| UI: the same on an Edge web page (↓, wheel, → then ↓), with the live preview (14 checks) | rows verified |
| UI: loading card while opening and saving a 1,300 × 13,540 px screenshot | pass |

Edge's built-in PDF viewer didn't respond to simulated keyboard and mouse selection in the automated test, so
selecting text there was checked with the extractors above rather than in Edge itself.

Full run (17 of 17 passed, `--ui --browser`):

| Check | Result |
|---|---|
| Scrolling capture, vertical (sticky header + scrollbar) | 150/150 rows, pixel-exact |
| Scrolling capture, horizontal | 150/150 columns, pixel-exact |
| Scrolling capture of a Microsoft Edge web page (engine, and through the overlay) | 150/150 rows, pixel-exact |
| Annotation flattening (redact, blur, arrow, text) | pass |
| Decorations (spotlight, 12 stickers, 4 text styles in 4 fonts, dashed lines) | pass |
| Text recognition and selectable PDF text | pass |
| Export PNG / JPEG / PDF single page / A4 pages / 50% | pass |
| UI: global hotkey Alt + S | pass |
| UI: overlay select and capture (on its own test backdrop, never your screen) | pass |
| UI: overlay scroll capture of another app | pass |
| UI: picking the direction (30 checks) and on an Edge web page (14 checks) | pass |
| UI: every editor tool and option, stickers, spotlight, fonts, live toolbar changes (42 checks) | pass |
| UI: settings window, all four pages and Restore defaults (14 checks) | pass |
| UI: tray click, no taskbar buttons, minimize to tray (8 checks) | pass |
| UI: loading card for a big screenshot (6 checks) | pass |

## Project layout

```
src/DynamicScreenshot.Core   Platform-independent logic: frame alignment and stitching, PDF writer,
                             editing model with undo, settings (fully unit-tested)
src/DynamicScreenshot.App    WPF app: tray, hotkey, capture overlay, scrolling engine, editor, export
  Capture/                   Overlay windows and the scrolling capture engine
  Editor/                    Editor window, tools, annotation rendering, export sheet
  Interop/                   Win32: screen capture, hotkey, window discovery, scroll input
  Diagnostics/               Built-in end-to-end and UI self-test
tests/                       xUnit tests for Core
tools/make-icon.ps1          Generates the app icon
```

## Known limitations

- Current Chrome and Edge versions don't expose the page as a separate window, so a click selects the whole
  browser window. Drag to select just the page area.
- Apps that ignore mouse-wheel input can't be auto-scrolled. Scroll them yourself while the capture is live.
- Endless feeds have no end: press **Done** when you have enough.
- Protected (DRM) content captures as black. PDFs are image-based, so their text isn't selectable.
- Not in this version: two-direction (grid) capture, mobile apps, and Lightshot's online upload and share (screenshots
  stay on your PC).
