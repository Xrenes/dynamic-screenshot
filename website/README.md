# QShot website

The one-page landing site for QShot: a 3D hero, a working copy of the capture overlay to try, download, clickable
feature previews, how it works, install and uninstall side by side, test results, QRARG, and questions. Plain HTML, CSS and a little JavaScript: no build step, no outside fonts,
scripts or trackers.

| File | What it is |
|---|---|
| `index.html` | The page. Each `<section>` is one block (try, download, features, how, install, tested, qrarg, faq): copy one to add another. |
| `styles.css` | Dark theme only: black background, white text, QShot red `#B3242B` (light red `#F2737A` for text). |
| `scene.js` | The hero: the drifting capture frames behind it and the three-layer picture that comes apart. |
| `demo.js` | "Try it right here": QShot's overlay rebuilt on a frozen QRARG page (select, every tool, copy, save, scrolling capture). |
| `main.js` | Install tabs, Copy buttons, the PowerShell window with its live download bar, feature previews, the picture viewer, and the newest version and links from GitHub. |
| `install.ps1` / `uninstall.ps1` | What the one-line commands run. Read them before changing anything: users run them as-is. |
| `assets/brand/` | QShot logo, favicons, QRARG logo. |
| `assets/shots/` | `qrarg-*.webp` and `hero-*.webp`: QShot on QRARG's Projects page. `test-*.png`, `settings.png`: the app's own UI test runs. |

## Try it locally

```powershell
python -m http.server 8765 --directory website
```

Then open http://127.0.0.1:8765/. (Opened straight from disk, the commands show `YOUR-SITE` instead of a real address.)

## Hosting

Any static host works (GitHub Pages, Cloudflare Pages, Netlify). The commands on the page are built from the page's
own address, so after hosting at `https://example.com/qshot/` they read
`powershell -c "irm https://example.com/qshot/install.ps1|iex"` (for the Run box) and
`irm https://example.com/qshot/install.ps1 | iex` (inside PowerShell). Keep `install.ps1` and `uninstall.ps1` next to `index.html`,
and serve the site over **HTTPS** only.

## Keeping it current

- **New release:** nothing to change. The page and the install script always pick the newest GitHub release.
  The install script needs the release's `.msi` to have a SHA-256 digest, which GitHub adds to every uploaded file.
- **New Android version:** in `android/QShot.Android`, raise `ApplicationDisplayVersion` and `ApplicationVersion`,
  build with `dotnet publish -c Release -p:QShotPublic=true` (signed with QRARG's key, see the project file), and
  publish the APK as a release of its own:
  `gh release create android-vX.Y.Z QShot-X.Y.Z-android.apk --latest=false`. The page finds the newest Android
  release by itself. `--latest=false` matters: the Windows app's updater, `install.ps1` and this page read GitHub's
  *latest* release for Windows.
- **Linux ready:** in the Download section, change that card's class from `soon` to `live`, its status text, and
  swap the "Not available yet" button for a real link.
- **Microsoft Store listing:** fill the "Microsoft Store" tab in the Install section and add the Store badge to the
  Windows card.
- **New QRARG pictures:** `DynamicScreenshot.exe --selftest --pictures --report <folder>` opens QRARG's Projects page
  in its own Edge window and saves `web-*.png` (about 40 s, needs internet). Convert them to WebP as `qrarg-*.webp`.
  The demo's panel and text positions in `demo.js` (`PANELS`, `WORDS`, `LONG`) match those pictures.
- **New test screenshots:** run the app's UI tests (`DynamicScreenshot.exe --selftest --ui --report <folder>`) and
  copy the pictures into `assets/shots/`.
