# Dynamic Screenshot — completion checklist (Windows, version 1.2.0)

What is still needed to turn the app into a finished product, in order. Part A is yours (logo, posters, intro
pictures). Parts B–E are the software work and checks; tick them off as they are done.

---

## A. Design assets — made by you

Put every finished file in **`assets/branding/`** with the file name given below. Use PNG with a transparent
background unless it says otherwise. Each file is wired into the app, installer, website or Store from there.

### A1. Brand basics (decide first)

- [ ] **Company name** — used in the logo lock-up, About window, installer and Store.
- [ ] **Colours** — the app today uses:
  - Accent blue `#5B8CFF` (hover `#7AA2FF`, pressed `#4A78E6`)
  - Dark surface `#1B1D24`, text `#ECEEF3`
  - The current icon is a blue → violet gradient. Keep these, or give new ones and the app theme will follow.
- [ ] **Font** for posters and the website (the app itself uses Segoe UI).
- [ ] **One-line slogan**, e.g. *"Screenshots that scroll."*

### A2. Logo and app icon

The icon must say **"long scrolling screenshot"**, not just "screenshot": for example a tall selection frame with a
scroll arrow. It has to stay readable at **16 × 16** (the tray icon).

| File | Size | Notes |
|---|---|---|
| `icon-master.png` | 1024 × 1024 | The main icon, transparent background, rounded square |
| `icon-master.svg` | vector | Same icon as SVG, if your tool can export it (makes all other sizes sharp) |
| `icon-small.png` | 256 × 256 | A simpler version for tiny sizes (fewer details, thicker lines) |
| `tray-light.png` | 64 × 64 | Single colour, **white**, for the dark Windows taskbar |
| `tray-dark.png` | 64 × 64 | Single colour, **black**, for the light Windows taskbar |
| `logo-horizontal.png` | 1600 × 400 | Icon + app name side by side (website header, About window) |
| `logo-horizontal-dark.png` | 1600 × 400 | Same, for light backgrounds |

> I turn `icon-master` / `icon-small` into the Windows `.ico` file (16, 20, 24, 32, 40, 48, 64, 96, 128 and 256 px)
> and every Store tile size listed in A5.

### A3. Welcome tour (first start of the app)

Four cards shown the first time the app runs (Skip / Next / Don't show again; also under tray menu › **How to
use**). Each picture: **1280 × 800** PNG, dark background (`#1B1D24`), no small text (titles are added by the app).

| File | What it shows |
|---|---|
| `tour-1-capture.png` | Pressing **PrtSc**: the whole screen framed, an area being dragged |
| `tour-2-scroll.png` | The **lock** button unlocked, a page scrolling, the long screenshot growing in the preview |
| `tour-3-stamps.png` | **Start** and **Stop** marks on the preview, only the part between them kept |
| `tour-4-finish.png` | Drawing tools on the area, then Save (PNG / JPEG / PDF), Copy and Share |

### A4. Website

| File | Size | Use |
|---|---|---|
| `web-hero.png` | 1920 × 1080 | Top of the home page: app in action + slogan |
| `web-social.png` | 1200 × 630 | Preview picture when the link is shared (WhatsApp, Facebook, X…) |
| `favicon-512.png` | 512 × 512 | Browser tab icon (I make the 16/32/180 px versions) |
| `feature-*.png` | 1280 × 800 | One per feature section (long screenshot, stamps, multi-display, PDF with text, share) |
| `demo.mp4` (optional) | 1280 × 720, ≤ 30 s, ≤ 10 MB | Short screen recording of a long screenshot from start to save |

### A5. Microsoft Store (only if you use the Store later)

| File | Size | Notes |
|---|---|---|
| `store-poster.png` | 1440 × 2160 (portrait 2:3) | Main Store picture, logo + slogan |
| `store-box.png` | 2160 × 2160 (square) | Square Store picture |
| `store-hero.png` | 3840 × 2160 (16:9) | Wide banner at the top of the listing |
| `store-screenshot-1…5.png` | 1920 × 1080 or larger | Real screenshots of the app (I can take these for you) |

Store tiles (44, 50, 71, 150, 310 px and the 620 × 300 splash) are made from `icon-master` — nothing extra needed.

### A6. Installer (optional)

| File | Size | Use |
|---|---|---|
| `installer-banner.png` | 493 × 58 | Strip at the top of installer pages |
| `installer-side.png` | 493 × 312 | Picture on the first and last installer page |

Without these the installer stays as it is now (it installs directly, then the app asks its first question).

---

## B. Software work — done by me

- [ ] **B1. Welcome tour** — 4 cards from A3, shown once on first start, Skip / Don't show again, reopen from the tray
      menu (**How to use**).
- [ ] **B2. About window** — logo, version, company name, licence (all rights reserved), privacy link, **Check for
      updates**.
- [ ] **B3. Shortcuts cheat sheet** — every key in one window, opened from the tray menu and the About window.
- [ ] **B4. New icon wired in** — `.ico` file, tray icon that follows the light/dark taskbar, installer and README.
- [ ] **B5. Updates**
  - [ ] Setting **"Install updates automatically"** (installs quietly when the app is idle; off = ask first, as now).
  - [ ] Point the update check at **your website** instead of GitHub once the site exists (needs the address).
- [ ] **B6. Crash help** — when something fails, offer **Open log** / **Copy error details** instead of only writing
      the log file.
- [ ] **B7. Licence and notices** — `LICENSE` (all rights reserved, free to download and use), copyright line in the
      app, third-party notices (Microsoft .NET, MIT).
- [ ] **B8. Privacy policy** — plain-language page: everything stays on the PC; the only network use is the update
      check.
- [ ] **B9. Version 1.2.0** — app, installer and release notes (what's new since 1.1.0).

## C. Checks — done by me (you keep away from mouse and keyboard while they run)

- [ ] **C1. Full self-test suite** — every unit and on-screen test, once (several minutes).
- [ ] **C2. Installer test on this PC** — install → first-run question → PrtSc works → update from 1.1.0 → uninstall
      gives PrtSc back to Windows.
- [ ] **C3. Portable exe** — runs from a USB stick / Downloads folder with nothing installed.
- [ ] **C4. Clean PC check** — a Windows PC (or virtual machine) that never had the app.

## D. Checks — need you

- [ ] **D1. Two monitors** — drag an area across both, Ctrl + Enter (all displays), keys 1 / 2. Best with different
      scaling (e.g. laptop at 150 % + monitor at 100 %).
- [ ] **D2. Real use for a few days** — long web pages, chats, documents, sideways tables; note anything odd.
- [ ] **D3. Look at the tour, About and icon** in the running app and approve them.

## E. Release — after A–D

- [ ] **E1.** Save everything to GitHub on a new branch, review, merge to `main`.
- [ ] **E2.** Build `DynamicScreenshot-1.2.0-portable.exe` and `DynamicScreenshot-1.2.0-setup.msi`.
- [ ] **E3.** Publish: GitHub release and/or your website (download page with the A4 pictures).

## Later (not needed for 1.2.0)

- **Trusted install with no warnings** — free via the Microsoft Store (website links to it with a "Get it from
  Microsoft" button), or paid code signing (about $10/month) for direct downloads from your website.
- **Android version** — after the Windows version is finished.
