<p align="center"><img src="docs/app-icon.png" width="96" alt="QShot icon"></p>

# QShot

A lightweight Windows screenshot tool for capturing **more than fits on the screen**. Press **Alt + S** to select
an area, unlock scrolling and scroll with your mouse wheel: the app follows and stitches everything into one long
(or wide) image. Draw on it as you go, then save, copy or share it as **PNG, JPEG or PDF**, all without leaving the
capture.

<p align="center"><img src="docs/editor.png" width="560" alt="The editor with annotations"></p>

## Download

<p align="center">
  <a href="https://github.com/Xrenes/qshot/releases/latest"><img src="https://img.shields.io/badge/Download-Click%20and%20run%20(.exe)-2ea44f?style=for-the-badge&logo=windows" alt="Download the portable exe"></a>
  &nbsp;
  <a href="https://github.com/Xrenes/qshot/releases/latest"><img src="https://img.shields.io/badge/Download-Windows%20installer%20(.msi)-0078D4?style=for-the-badge&logo=windows" alt="Download the installer"></a>
</p>

Two ways to get it, both on the [Releases](https://github.com/Xrenes/qshot/releases/latest) page
(Windows 10 2004 or later, 64-bit). The files aren't code-signed, so SmartScreen may warn: **More info › Run anyway**.

- **Click and run**: `QShot-<version>-portable.exe`. One file, nothing to install. Double-click it and
  it sits in the tray; press Print Screen (if you make it your default) or Alt + S.
- **Windows installer**: `QShot-<version>-setup.msi`. Installs for your user only (no admin needed),
  adds a Start menu shortcut, and uninstalls from Settings › Apps.

To build both yourself: `.\tools\package.ps1 -Version 1.0.0` (needs the .NET SDK and
`dotnet tool install --global wix --version 5.0.2`). They land in `dist\`.

## Features

**Lives in the notification area**
- No taskbar buttons: the app sits next to the clock (or under the **^** arrow). The editor minimizes there too.
- Click the icon to open **Settings**, or to bring back an open editor. Right-click for every option (capture,
  settings, screenshots folder, open editors, exit). Launching the app again also opens Settings.
- Starts with Windows (on by default; switch it off in Settings). The installer opens the app right away.

**Updates**
- About once a day the app checks the GitHub releases. A new version shows up in a small window with its
  features (new, improved, fixed) and **Update now**, **Remind me later** or **Skip this version**.
- Update now downloads it with a progress bar, installs it, and reopens the app, which then shows what's new.
  Right-click the tray icon › **Check for updates** to look at any time. Offline PCs simply skip the check.

**Capture, the Lightshot way**
- **Your default screenshot app, if you like**: right after installing it asks whether **Print Screen** should open
  QShot instead of the Windows Snipping Tool. Say *Not now* and nothing changes; the same switch is in
  Settings › Capture. Turning it off, or uninstalling, gives the key back to Windows.
- Global shortcut **Alt + S**, which works either way. Change it in Settings to **any key or combination**: PrtSc, an
  F-key, a letter, Tab, a media key, or any of them with Ctrl, Alt, Shift or Win.
- It opens on the **whole screen**, clear and framed: **Enter** saves all of it. Once you select an area, the rest of
  the screen darkens a little, evenly on every display (change the dimming, or add blur, in Settings). The area gets a crisp frame with a dark outline.
- Click a window or its content area to select it (scroll the mouse wheel to switch between the content area and the
  whole window), or drag any rectangle. Resize it on the spot from its edges and corners, or drag it to move it.
  While you adjust a corner or edge, a small **magnifier** shows it zoomed in, so it lands on the exact pixel. It
  floats just outside the area, so it never covers what you're selecting.
  **Esc** makes it all disappear.
- **Several displays**: drag an area across them (each display shows its part, and the picture is joined), press
  **Ctrl + Enter** to save **all displays as one picture**, or press **1**, **2**, **3**… (left to right) to move to a
  display and **Enter** to save it. Each display can have its own resolution and scaling. A scrolling capture stays on
  one display.
- Every panel has its own side: the **tools** (with the scroll lock above them) on the right, the **action bar** at
  the bottom, the **live preview** on the left and the capture bar on top. The live preview stays outside the area
  (past the tools on the right when the left has no room); only when there's no room outside, near a screen edge, does
  a panel move inside the area on its own side.
- Draw right on the area: **pen, line, arrow, rectangle, marker, text, color** and **undo**, then **select, ellipse,
  numbered steps, stickers, blur, redact** and **eraser**, and a **Settings** button. Click a tool again (or press
  Esc) to put it down. **Double-click a tool, press and hold it, or right-click it** to open its color, size and style.
- **The mouse wheel sizes things, live**: with a tool picked it makes the line thicker or the text, steps or stickers
  bigger (up is bigger), with a sample of the new size at the mouse that fades a moment later. While typing it sizes
  the text; with Select it sizes the picked mark (a run of turns is one undo step). Lines start thicker than before.
- The action bar: **grab text** (drag a box over just the text you want), **copy all the text**, **print**,
  **copy** (the image, in one click), **save** (PNG, JPEG or PDF, size, Quick save or Save as…), **share** and
  **close**. **Enter** quick-saves straight to your screenshots folder. What you drew comes along.
- **Share**: app icons for WhatsApp, Messenger, Facebook and Email (Telegram, Discord, Teams and X can be switched on
  in Settings). If the app is installed the screenshot goes into its own sharing, attached (Telegram's send dialog, a
  new email, or the Windows Share panel); otherwise its website opens with the screenshot copied, to paste.

**Dynamic scrolling: the scroll lock**
- Above the tools sits the **🔒 Locked** button. Click it to unlock scrolling, then scroll the page with your mouse
  wheel over the area (or turn the wheel elsewhere on the screen to scroll one step). Nothing scrolls by itself.
  Up and down by default; Shift + wheel (or scrolling sideways first) captures left and right.
- Scroll up a little and then far down (or the other way): everything you pass is captured once, in order.
- **Start and Stop stamps**, in the capture bar while scrolling is unlocked, mark the exact part to keep. Click **Start**,
  then the line on the page where the screenshot should begin; scroll on, click **Stop**, then the line where it should
  end (that also locks scrolling). The stamps show in the live preview, never over the page, and only what is between
  them is captured; without a Stop it goes on to the end, and without either, everything you scrolled over is kept. They
  work the same sideways. Place a stamp again to move it, or right-click its button to remove it.
- **Done** (or the lock) locks it again: the area holds still and the tools come back, so you can draw on it.
  Nothing can be edited while it is unlocked. Unlock to go on; Enter, Save, Copy or Share finish with the whole long
  screenshot, and the live preview is gone the moment you press one of them.
- **What you drew stays on the content it was drawn on**: on screen while the page moves, in the live preview (which
  shows the long screenshot around where you are), and in the result.
**Scrolling capture (vertical and horizontal)**
- Scroll the app yourself with the mouse wheel; the selection becomes a live window into the app.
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
- **Copy text** (Ctrl + Shift + C) copies the text in the screenshot to the clipboard; **Grab text** copies just the
  text in a box you drag over it (in the editor's top bar and in the capture's action bar).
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
| Anywhere | **Print Screen** (as the default app) or **Alt + S** start a capture |
| Area selected | **Enter** quick save (with nothing selected: the whole screen) · **Ctrl + C** copy · **Ctrl + S** save · **Ctrl + P** print · **Ctrl + Shift + C** copy text · **Ctrl + Z / Y** undo / redo · **↓ ↑ ← →** unlock scrolling · **wheel** tool, text or mark size · **Ctrl + arrows** move · **Esc** put the tool down, then close |
| Overlay tools | **P** pen · **L** line · **A** arrow · **R** rectangle · **H** marker · **T** text · **V** select · **O** ellipse · **N** step · **S** stickers · **B** blur · **D** redact · **E** eraser |
| Scroll capture | **Done** or the lock: lock and edit · wheel beside the area: one step · **Enter** lock and save · **Esc** back to the area (twice to discard once something was captured) |
| Editor tools | **V** select · **C** crop · **P** pen · **H** highlighter · **A** arrow · **R** shape · **T** text · **N** step · **S** stickers · **B** blur · **D** redact · **E** eraser |
| Editor | **Ctrl + Z / Y** undo / redo · **Ctrl + C** copy · **Ctrl + Shift + C** copy text · **Ctrl + S** export · **Ctrl + 0 / 1** fit window / width · **Delete** remove selection |

## Build and run

Requirements: Windows 10 (version 2004 or later) or Windows 11, and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
.\src\DynamicScreenshot.App\bin\Release\net10.0-windows10.0.19041.0\DynamicScreenshot.exe
```

The app targets the Windows 10 (2004) SDK for text recognition; that adds the Windows API bindings
(`Microsoft.Windows.SDK.NET.dll`, about 24 MB) next to the app.

### Publishing an update

1. Raise `<Version>` in `src/DynamicScreenshot.App/DynamicScreenshot.App.csproj`.
2. `.	ools\package.ps1 -Version 1.2.0` builds `dist\QShot-1.2.0-setup.msi` and the portable exe.
3. `gh release create v1.2.0 dist/QShot-1.2.0-setup.msi dist/QShot-1.2.0-portable.exe --notes-file notes.md`

Running copies offer it within a day. Use `## New`, `## Improved`, `## Fixed` and `## Known issues` headings in the
notes: the app shows each as its own colored section (download tables and install steps stay on the web page).

The app starts in the notification area. Click the tray icon for Settings; right-click it for every option.
Start it with `--settings` to open Settings straight away, `--capture` to start a capture, or `--tray` to start quietly.

## Tests

```powershell
dotnet test                                   # 241 unit tests: stitching, overlay input rules and bar placement, PDF + text layer, OCR tiling, editing, settings
.\DynamicScreenshot.exe --selftest --browser --ui --report .\selftest
```

The self-test uses the real pieces: screen capture, scroll input, stitching and export. Test pages carry a colored
marker on every row, so each stitched result is checked row by row for missing, duplicated or misplaced content.
`--browser` adds a real Microsoft Edge page (temporary profile). `--ui` drives the actual windows with mouse and
keyboard input, so don't touch the mouse while it runs.

Capture overlay with the direction keys (passing on Windows 11 at 3840×2160):

| Check | Result |
|---|---|
| UI: select, resize on the spot, direction keys above the tool bar, action bar under the area, pen, arrow, undo, color panel, press-and-hold and double-click open a tool's options, Esc in layers, move, Enter and Ctrl + C (27 checks) | pass |
| UI: the magnifier shows only while adjusting a corner or edge, centered on it and outside the area; the wheel sizes each tool (with a sample at the mouse that fades), the line being drawn, the text being typed and a picked mark (one undo step); lines start thicker (35 checks) | pass |
| UI: ↓ and its button start a capture with the pen picked; the pen pauses but stays lit, the drawing stays on screen, the live preview shows outside the area, the lit direction (or Esc) stops it and everything comes back; the wheel alone starts nothing (37 checks) | pass |
| UI: direction buttons and keys: nothing scrolls by itself, the wheel over the page is captured, the lit key stops, holding a key doesn't repeat, → beside the page steps right, → then ↓ on a page that can't scroll sideways, editor in front (35 checks) | rows/columns verified |
| UI: draw in the middle of a capture: stop, draw, go on, finish; the drawing shows over the live page and lands on the same pixels of content in the long screenshot (13 checks) | pass |
| UI: scroll capture of another app, and of an Edge web page, to the end with wheel turns beside the page | 150/150 rows |
| UI: the same directions on an Edge web page (15 checks) | rows verified |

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
| UI: Print Screen as the default app: the key reaches the app, the Windows tool stays closed, the setting is put back | pass |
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
android/QShot.Android        QShot for Android (.NET for Android): capture screen, long screenshots joined by Core,
                             notification, Quick Settings tile and both volume keys; releases: website/README.md
tests/                       xUnit tests for Core
tools/make-icon.ps1          Generates the app icon
```

## Known limitations

- Current Chrome and Edge versions don't expose the page as a separate window, so a click selects the whole
  browser window. Drag to select just the page area.
- Apps that ignore wheel input sent by another app don't move when you turn the wheel beside the area. Scroll them
  with the wheel over the area instead; the capture follows.
- Your drawings are hidden for a moment while the page moves, and come back in place as soon as it is still.
- Endless feeds have no end: press **Done** when you have enough.
- Protected (DRM) content captures as black. PDFs are image-based, so their text isn't selectable.
- Not in this version: two-direction (grid) capture, mobile apps, and Lightshot's online upload and share (screenshots
  stay on your PC).
