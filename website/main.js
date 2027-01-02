// QShot landing page: the install commands and their Copy buttons, the install tabs, the newest release from GitHub,
// the feature previews, the picture viewer, and the install window that plays what the command shows.
(() => {
  "use strict";

  const REPO = "Xrenes/qshot";
  const still = matchMedia("(prefers-reduced-motion: reduce)");
  const icon = (name) => `<svg class="ic" aria-hidden="true"><use href="#i-${name}"/></svg>`;

  // ---- The commands point at the scripts next to this page, wherever it's hosted ----
  // Opened from disk (file://) there's no web address yet, so a placeholder stays visible.
  const hosted = location.protocol.startsWith("http");
  const scriptUrl = (name) => (hosted ? new URL(name, location.href).href : `https://YOUR-SITE/${name}`);
  const commands = {
    "install-run": `powershell -c "irm ${scriptUrl("install.ps1")}|iex"`,
    install: `irm ${scriptUrl("install.ps1")} | iex`,
    "uninstall-run": `powershell -c "irm ${scriptUrl("uninstall.ps1")}|iex"`,
    uninstall: `irm ${scriptUrl("uninstall.ps1")} | iex`,
  };
  document.querySelectorAll("[data-command]").forEach((el) => {
    el.textContent = commands[el.dataset.command] ?? el.textContent;
  });

  // ---- Copy buttons ----
  document.querySelectorAll("[data-copy]").forEach((button) => {
    button.addEventListener("click", async () => {
      const text = commands[button.dataset.copy];
      try {
        await navigator.clipboard.writeText(text);
      } catch {
        // Older browsers, or a page opened from disk: select the command so Ctrl + C works.
        const code = button.parentElement.querySelector("code");
        const range = document.createRange();
        range.selectNodeContents(code);
        getSelection().removeAllRanges();
        getSelection().addRange(range);
        document.execCommand("copy");
      }
      button.textContent = "Copied ✓";
      button.classList.add("done");
      setTimeout(() => {
        button.textContent = "Copy";
        button.classList.remove("done");
      }, 2200);
    });
  });

  // ---- Install tabs ----
  // A link to #install-msi, #install-store or #install-android opens that tab (handy for sharing a link to one way of installing).
  const tabs = document.querySelectorAll(".tab");
  const showTab = (name) => {
    tabs.forEach((t) => {
      const on = t.dataset.tab === name;
      t.classList.toggle("active", on);
      t.setAttribute("aria-selected", String(on));
    });
    document.querySelectorAll(".tab-panel").forEach((panel) => {
      const on = panel.dataset.panel === name;
      panel.classList.toggle("active", on);
      panel.hidden = !on;
    });
  };
  tabs.forEach((tab) => tab.addEventListener("click", () => showTab(tab.dataset.tab)));
  const fromHash = () => {
    const match = /^#install-(cmd|msi|store|android)$/.exec(location.hash);
    if (match) {
      showTab(match[1]);
      document.getElementById("install")?.scrollIntoView();
    }
  };
  addEventListener("hashchange", fromHash);
  fromHash();

  // ---- Newest release: version number, download links, and the installer's size for the install window ----
  // Without a connection (or if GitHub is busy) the buttons keep pointing at the releases page.
  const release = { version: "1.2.0", bytes: 69419008 };
  fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { headers: { Accept: "application/vnd.github+json" } })
    .then((response) => (response.ok ? response.json() : Promise.reject(response.status)))
    .then((data) => {
      const find = (test) => data.assets?.find((asset) => test(asset.name.toLowerCase()));
      const files = { msi: find((name) => name.endsWith(".msi")), portable: find((name) => name.endsWith(".exe")) };
      document.querySelectorAll("[data-download]").forEach((link) => {
        const asset = files[link.dataset.download];
        if (asset) {
          link.href = asset.browser_download_url;
          link.title = `${asset.name}, ${(asset.size / 1048576).toFixed(0)} MB`;
        }
      });
      // Shown as text and inside the install window's markup: keep only what a version number is made of.
      const version = (data.tag_name || "").replace(/^v/i, "").replace(/[^0-9A-Za-z.+-]/g, "").slice(0, 24);
      if (version) {
        release.version = version;
        document.querySelectorAll("[data-latest-version]").forEach((el) => (el.textContent = `version ${version}`));
      }
      if (files.msi?.size) release.bytes = files.msi.size;
    })
    .catch(() => {});

  // ---- Newest Android release: QShot for Android comes in releases of its own (tagged android-v…), never marked
  // latest, so the Windows app's updater and the install script keep finding Windows. Without a connection the
  // Android buttons keep pointing at the APK of 1.0.0.
  fetch(`https://api.github.com/repos/${REPO}/releases?per_page=30`, { headers: { Accept: "application/vnd.github+json" } })
    .then((response) => (response.ok ? response.json() : Promise.reject(response.status)))
    .then((list) => {
      const isApk = (asset) => asset.name.toLowerCase().endsWith(".apk");
      const found = Array.isArray(list) ? list.find((r) => !r.draft && !r.prerelease && r.assets?.some(isApk)) : null;
      if (!found) return;
      const apk = found.assets.find(isApk);
      document.querySelectorAll('[data-download="android"]').forEach((link) => {
        link.href = apk.browser_download_url;
        link.title = `${apk.name}, ${(apk.size / 1048576).toFixed(0)} MB`;
      });
      const version = (found.tag_name || "").replace(/^android-v?/i, "").replace(/[^0-9A-Za-z.+-]/g, "").slice(0, 24);
      if (version) document.querySelectorAll("[data-android-version]").forEach((el) => (el.textContent = `version ${version}`));
    })
    .catch(() => {});

  // ---- The makers' logos in QShot's pictures: pointing at one names it, as in the app ----
  const LOGO_NAMES = ["QRARG: Quantum Robotics & Automation Research Group", "DAZDREAM Technologies"];
  // Where QShot put its QRARG tile in each 1906 × 982 picture; the DAZDREAM tile is 58 pixels to its right.
  const LOGO_SPOTS = {
    "qrarg-drawn": [1668, 678], "qrarg-colors": [1668, 678], "qrarg-save": [1668, 678],
    "qrarg-selected": [1722, 703], "qrarg-scrolling": [1787, 615],
  };
  const logoLayer = (src) => {
    const at = LOGO_SPOTS[(String(src).match(/(qrarg-[a-z]+)\.webp/) || [])[1]];
    if (!at) return null;
    const layer = document.createElement("div");
    layer.className = "logo-spots";
    LOGO_NAMES.forEach((name, i) => {
      const spot = document.createElement("span");
      spot.className = "logo-spot";
      spot.title = name;
      spot.style.left = `${((at[0] + i * 58) / 1906) * 100}%`;
      spot.style.top = `${(at[1] / 982) * 100}%`;
      layer.append(spot);
    });
    return layer;
  };
  document.querySelectorAll(".pv-shot .frame, .step-shot").forEach((holder) => {
    const img = holder.querySelector(":scope > img");
    const layer = img && logoLayer(img.getAttribute("src"));
    if (layer) holder.append(layer);
  });

  // ---- Picture viewer ----
  const box = document.querySelector("[data-lightbox]");
  const boxImg = box?.querySelector("[data-lb-img]");
  const boxBody = box?.querySelector("[data-lb-body]");
  const boxCaption = box?.querySelector("[data-lb-caption]");
  const boxSave = box?.querySelector("[data-lb-download]");
  const boxCopy = box?.querySelector("[data-lb-copy]");
  let onClose = null;
  let copyAction = null;
  let boxSpots = null;
  const placeBoxSpots = () => {
    if (!boxSpots) return;
    Object.assign(boxSpots.style, { left: `${boxImg.offsetLeft}px`, top: `${boxImg.offsetTop}px`, width: `${boxImg.offsetWidth}px`, height: `${boxImg.offsetHeight}px` });
  };
  addEventListener("resize", placeBoxSpots);
  const openBox = ({ src, caption = "", download, copy, tall, alt = "", onClose: closing }) => {
    if (!box) return;
    boxImg.src = src;
    boxImg.alt = alt || caption;
    boxCaption.textContent = caption;
    boxBody.classList.toggle("tall", !!tall);
    boxBody.scrollTop = 0;
    boxSave.hidden = !download;
    if (download) {
      boxSave.href = src;
      boxSave.download = download;
    }
    copyAction = copy || null;
    boxCopy.hidden = !copy;
    boxCopy.innerHTML = `${icon("copy")}Copy`;
    onClose = closing || null;
    boxSpots?.remove();
    boxSpots = tall ? null : logoLayer(src);
    if (boxSpots) {
      boxBody.append(boxSpots);
      boxImg.addEventListener("load", placeBoxSpots, { once: true });
    }
    if (!box.open) box.showModal();
    placeBoxSpots();
  };
  boxCopy?.addEventListener("click", async () => {
    try {
      await copyAction?.();
      boxCopy.innerHTML = `${icon("check")}Copied`;
    } catch {
      boxCopy.textContent = "Couldn't copy: right-click the picture";
    }
  });
  box?.querySelector("[data-lb-close]")?.addEventListener("click", () => box.close());
  box?.addEventListener("click", (e) => e.target === box && box.close());
  box?.addEventListener("close", () => {
    onClose?.();
    onClose = null;
    boxSpots?.remove();
    boxSpots = null;
    boxImg.removeAttribute("src");
  });
  window.QShotLightbox = { open: openBox };

  document.addEventListener("click", (e) => {
    const img = e.target.closest("img.zoomable") || e.target.closest(".logo-spots")?.parentElement.querySelector(":scope > img.zoomable");
    const opener = e.target.closest("[data-open]");
    if (img) openBox({ src: img.currentSrc || img.src, caption: img.dataset.caption || img.alt, alt: img.alt });
    else if (opener) openBox({ src: opener.dataset.open, caption: opener.dataset.caption || "", tall: true });
  });

  // ---- Features: pick one to see it; they also take turns while nobody has picked one ----
  const explorer = document.querySelector("[data-explorer]");
  if (explorer) {
    const items = [...explorer.querySelectorAll("[data-feature]")];
    const panels = items.map((b) => document.getElementById(b.getAttribute("aria-controls")));
    const caption = explorer.querySelector("[data-pv-caption]");
    const openButton = explorer.querySelector("[data-pv-open]");
    const CAPTIONS = {
      select: "Dragging over QRARG's Projects page: the size shows above the area, the magnifier at the corner being dragged.",
      scroll: "QRARG's whole Projects page passing under the area while the preview fills in. This is the real long screenshot.",
      marks: "A Start and a Stop mark placed while scrolling: only the part between them is kept.",
      draw: "A box round the numbers, an arrow with a label, numbered steps and a yellow marker, drawn in seconds.",
      color: "The box picked with Select, and the colors open with the picker under them.",
      text: "A box dragged over the words: they're copied, ready to paste.",
      save: "Save: PNG, JPEG or PDF, at full size or smaller, with Save as or Quick save.",
      displays: "Press 1 or 2 for one display, Ctrl + Enter for both in one picture.",
      key: "PrtSc opens QShot from the moment it's installed.",
      private: "Everything stays on your PC.",
      ready: "The icon by the clock: white on a dark taskbar, red on a light one.",
      share: "Print it, or share it: the picture is copied, ready to paste.",
    };
    const DWELL = 7000;
    let current = 0;
    let timer = 0;
    let auto = !still.matches;
    let inView = false;

    const pick = (index, focus = false) => {
      current = (index + items.length) % items.length;
      items.forEach((b, i) => {
        const on = i === current;
        b.setAttribute("aria-selected", String(on));
        b.tabIndex = on ? 0 : -1;
        panels[i].classList.toggle("on", on);
      });
      // Restart the active preview's animations from the beginning.
      const panel = panels[current];
      panel.classList.remove("on");
      void panel.offsetWidth;
      panel.classList.add("on");
      const scroller = panel.querySelector(".window");
      if (scroller) scroller.style.setProperty("--window-h", `${scroller.clientHeight}px`);
      caption.textContent = CAPTIONS[items[current].dataset.feature] || "";
      openButton.hidden = !panel.dataset.full;
      if (focus) items[current].focus();
      schedule();
    };
    const schedule = () => {
      clearTimeout(timer);
      explorer.classList.toggle("playing", auto && inView);
      explorer.style.setProperty("--dwell", `${DWELL}ms`);
      if (auto && inView) timer = setTimeout(() => pick(current + 1), DWELL);
    };
    const stopAuto = () => {
      auto = false;
      schedule();
    };
    items.forEach((b, i) =>
      b.addEventListener("click", () => {
        stopAuto();
        pick(i);
      }),
    );
    explorer.querySelector(".explorer-list").addEventListener("keydown", (e) => {
      const keys = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 };
      if (e.key in keys) {
        e.preventDefault();
        stopAuto();
        pick(current + keys[e.key], true);
      } else if (e.key === "Home" || e.key === "End") {
        e.preventDefault();
        stopAuto();
        pick(e.key === "Home" ? 0 : items.length - 1, true);
      }
    });
    explorer.querySelector(".stage-box").addEventListener("pointerenter", stopAuto);
    openButton.addEventListener("click", () => {
      const panel = panels[current];
      const feature = items[current].dataset.feature;
      openBox({ src: panel.dataset.full, caption: CAPTIONS[feature], tall: feature === "scroll" || feature === "marks" });
    });
    new IntersectionObserver(([entry]) => {
      inView = entry.isIntersecting;
      schedule();
    }, { threshold: 0.35 }).observe(explorer);
    addEventListener("resize", () => {
      const scroller = panels[current].querySelector(".window");
      if (scroller) scroller.style.setProperty("--window-h", `${scroller.clientHeight}px`);
    });
    pick(0);
  }

  // ---- The install window: plays what the command really shows, with the live download bar ----
  const pad = (text, width) => text + " ".repeat(Math.max(1, width - text.length));
  const span = (cls, text) => `<span class="${cls}">${text}</span>`;
  const mb = (bytes) => (bytes / 1048576).toFixed(1);
  const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
  // How many characters fit on one line of this window, so the bar is sized the way install.ps1 sizes it.
  const columns = (out) => {
    const probe = document.createElement("span");
    probe.textContent = "0".repeat(20);
    out.append(probe);
    const char = probe.getBoundingClientRect().width / 20;
    probe.remove();
    const style = getComputedStyle(out);
    const inner = out.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
    return char > 0 ? Math.max(40, Math.floor(inner / char)) : 120;
  };
  // install.ps1's Show-Bar: 30 cells after a 37-column label; a narrow window drops the padding, then shortens the bar.
  const bar = (width, fraction, text, cls) => {
    let lead = 37;
    let cells = Math.min(30, width - 2 - lead - 1 - text.length);
    if (cells < 10) {
      lead = "Downloading...".length + 1;
      cells = Math.max(10, Math.min(30, width - 2 - lead - 1 - text.length));
    }
    const filled = Math.floor(Math.min(1, Math.max(0, fraction)) * cells);
    return span("t-dim", pad("Downloading...", lead)) + span("t-red", "█".repeat(filled)) + span("t-dim", "░".repeat(cells - filled)) + span(cls, " " + text);
  };
  const installed = (width) => [
    span("t-dim", pad("Finding the latest QShot...", 37)) + span("t-ok", release.version),
    bar(width, 1, `100%  in 6 s`, "t-ok"),
    span("t-dim", pad("Checking the file is genuine...", 37)) + span("t-ok", "ok, it matches GitHub"),
    span("t-dim", pad("Installing for you (no admin)...", 37)) + span("t-ok", "done"),
    "", span("t-ok", "✓ QShot is installed and running."), span("t-white", "  Press PrtSc to take a screenshot."), span("t-dim", "  QShot waits by the clock (under ^) and starts with Windows."), "", span("t-dim", "Press any key to close this window."),
  ].join("\n");
  const SCRIPTS = {
    install: async (out, cancelled) => {
      const lines = [];
      const render = (extra = "") => (out.innerHTML = lines.join("\n") + extra);
      const step = async (label, result, wait, cls = "t-ok") => {
        lines.push(span("t-dim", pad(label, 37)));
        render('<span class="t-caret"></span>');
        await sleep(wait);
        if (cancelled()) return false;
        lines[lines.length - 1] += span(cls, result);
        render();
        return true;
      };
      if (!(await step("Finding the latest QShot...", release.version, 700))) return;
      // The download, drawn the way install.ps1 draws it: 30 cells, then the share, the megabytes, the speed and what's left.
      const total = release.bytes;
      const seconds = 5.6;
      const rate = total / seconds;
      lines.push("");
      for (let t = 0; t <= seconds; t += 0.15) {
        if (cancelled()) return;
        const done = Math.min(total, rate * t * (0.92 + 0.08 * Math.sin(t * 3)));
        const share = done / total;
        const left = Math.max(1, Math.round((total - done) / rate));
        lines[lines.length - 1] = bar(columns(out), share, `${String(Math.floor(share * 100) + "%").padStart(4)}  ${left} s left`, "t-white");
        render();
        await sleep(150);
      }
      lines[lines.length - 1] = bar(columns(out), 1, `100%  in ${Math.round(seconds)} s`, "t-ok");
      render();
      if (!(await step("Checking the file is genuine...", "ok, it matches GitHub", 600))) return;
      lines.push(span("t-dim", pad("Installing for you (no admin)...", 37)));
      for (let turn = 0; turn < 14; turn++) {
        if (cancelled()) return;
        render(span("t-red", "|/-\\"[turn % 4]));
        await sleep(110);
      }
      lines[lines.length - 1] += span("t-ok", "done");
      lines.push("", span("t-ok", "✓ QShot is installed and running."), span("t-white", "  Press PrtSc to take a screenshot."), span("t-dim", "  QShot waits by the clock (under ^) and starts with Windows."), "", span("t-dim", "Press any key to close this window."));
      render();
    },
    uninstall: async (out, cancelled) => {
      const lines = [];
      const render = (extra = "") => (out.innerHTML = lines.join("\n") + extra);
      for (const [label, wait] of [["Closing QShot...", 700], ["Removing it...", 1500]]) {
        lines.push(span("t-dim", pad(label, 37)));
        render('<span class="t-caret"></span>');
        await sleep(wait);
        if (cancelled()) return;
        lines[lines.length - 1] += span("t-ok", "done");
        render();
      }
      lines.push("", span("t-ok", "✓ QShot is removed."), span("t-white", "  PrtSc opens the Windows Snipping Tool again."), "", span("t-dim", "Press any key to close this window."));
      render();
    },
  };
  document.querySelectorAll("[data-terminal]").forEach((term) => {
    const out = term.querySelector("pre");
    const script = SCRIPTS[term.dataset.terminal];
    let run = 0;
    const play = () => {
      const mine = ++run;
      script(out, () => mine !== run);
    };
    term.querySelector(".term-replay")?.addEventListener("click", play);
    // The finished window, sized to fit; it stays like this when motion is reduced.
    if (term.dataset.terminal === "install") out.innerHTML = installed(columns(out));
    if (still.matches) return;
    new IntersectionObserver(([entry], observer) => {
      if (entry.isIntersecting) {
        observer.disconnect();
        play();
      }
    }, { threshold: 0.6 }).observe(term);
  });
})();
