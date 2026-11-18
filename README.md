<p align="center"><img src="docs/app-icon.png" width="96" alt="Dynamic Screenshot icon"></p>

# Dynamic Screenshot

A lightweight Windows screenshot tool for capturing **more than fits on the screen**. Press **Alt + S** to select
an area, then extend it: the app scrolls the content for you, or follows your own mouse wheel, and stitches
everything into one long (or wide) image. Annotate it in a minimal editor and save it as **PNG, JPEG or PDF**.

<p align="center"><img src="docs/editor.png" width="560" alt="The editor with annotations"></p>

## Features

**Capture**
- Global shortcut **Alt + S** (configurable) from the tray. Launching the app again also starts a capture.
- The desktop is softly blurred and dimmed; the area you select stays sharp. Blur and dim strength are adjustable.
- Click a window or its content area to select it (scroll the mouse wheel to switch between the content area and the
  whole window), or drag any rectangle. Move or resize the selection, and nudge it with the arrow keys.
- **Capture** (Enter), **Copy** (Ctrl+C), **Scroll capture** (Space) or **Cancel** (Esc). Editing tools only
  appear after the capture is finished.

**Scrolling capture (vertical and horizontal)**
- Auto-scroll, drag an arrow handle (the further you drag, the faster it scrolls), click a handle for one step,
  or scroll the app yourself. The selection becomes a live window into the app.
- Live preview of the growing screenshot. Sticky headers and footers are kept once, and scrollbars are trimmed away.
- Frames are matched pixel-exactly. If the content is too repetitive to line up safely, the app stops and asks you
  instead of stitching a guess. Work already captured is never lost.

**Editor**
- Thin icon-only tool strip. Names show on hover, and options open in a small flyout beside the active tool.
- Select / move / resize, crop, pen, highlighter, arrow, rectangle / ellipse / line, text, numbered steps,
  blur or pixelate, redact, and eraser.
- Undo and redo, zoom (Ctrl + wheel, fit width, fit window, 100%), middle-button pan, and copy to the clipboard.
- Redaction and blur replace the original pixels in exported files.

**Export**
- PNG (lossless), JPEG (quality slider), or PDF as a **single long page** (up to the 200-inch PDF limit) or as
  **printable pages** (A4, Letter or Legal; auto, portrait or landscape).
- Output size of 100%, 75%, 50% or 25%. Use **Save as…** or **Quick save** to your screenshots folder.

**Settings**: shortcut recorder, blur/dim strength, screenshots folder, default format and PDF layout,
JPEG quality, start with Windows, notifications. Everything stays on your PC.

## Keyboard shortcuts

| Where | Keys |
|---|---|
| Anywhere | **Alt + S** start a capture |
| Selecting | **Enter** capture · **Ctrl + C** copy · **Space** scroll capture · arrows nudge · **Esc** cancel |
| Scroll capture | **Space** auto on/off · **P** pause · arrows one step · **Enter** done · **Esc** twice discard |
| Editor tools | **V** select · **C** crop · **P** pen · **H** highlighter · **A** arrow · **R** shape · **T** text · **N** step · **B** blur · **D** redact · **E** eraser |
| Editor | **Ctrl + Z / Y** undo / redo · **Ctrl + C** copy · **Ctrl + S** export · **Ctrl + 0 / 1** fit window / width · **Delete** remove selection |

## Build and run

Requirements: Windows 10 (version 2004 or later) or Windows 11, and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
.\src\DynamicScreenshot.App\bin\Release\net10.0-windows\DynamicScreenshot.exe
```

The app starts in the notification area. Right-click the tray icon for Settings, the screenshots folder, or Exit.

## Tests

```powershell
dotnet test                                   # 104 unit tests: stitching, PDF, editing model, settings
.\DynamicScreenshot.exe --selftest --browser --ui --report .\selftest
```

The self-test uses the real pieces: screen capture, scroll input, stitching and export. Test pages carry a colored
marker on every row, so each stitched result is checked row by row for missing, duplicated or misplaced content.
`--browser` adds a real Microsoft Edge page (temporary profile). `--ui` drives the actual windows with mouse and
keyboard input, so don't touch the mouse while it runs.

Latest run on Windows 10 at 1920×1080 (10 of 10 passed):

| Check | Result |
|---|---|
| Scrolling capture, vertical (sticky header + scrollbar) | 150/150 rows, pixel-exact |
| Scrolling capture, horizontal | 150/150 columns, pixel-exact |
| Scrolling capture, Microsoft Edge page | 150/150 rows, pixel-exact |
| Annotation flattening (redact, blur, arrow, text) | pass |
| Export PNG / JPEG / PDF single page / A4 pages / 50% | pass |
| UI: global hotkey Alt + S | pass |
| UI: overlay select and capture | pass |
| UI: overlay scroll capture of another app | pass |
| UI: every editor tool and option (30 checks) | pass |
| UI: settings window | pass |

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
- Not in this version: two-direction (grid) capture, text recognition (OCR), mobile apps.
