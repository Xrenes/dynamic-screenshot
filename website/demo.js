// "Try it": QShot's capture overlay, rebuilt for the web. The picture is QRARG's Projects page as QShot froze it:
// 1906 × 982 screen pixels at 125% scaling. Everything is measured in those pixels and scaled to fit the stage,
// so the frame, the bars and the marks look as they do in the app.
(() => {
  "use strict";

  const root = document.querySelector("[data-demo]");
  if (!root) return;
  const canvas = root.querySelector("canvas");
  const ctx = canvas.getContext("2d");
  const statusLine = document.querySelector("[data-demo-status]");
  const nowBox = document.querySelector("[data-demo-now]");
  const toolList = document.querySelector("[data-demo-tools]");
  const resetButton = document.querySelector("[data-demo-reset]");

  // ---- The frozen screen and what's on it ----
  const W = 1906;
  const H = 982;
  const UI = 1.25; // the overlay's own scale on that screen: one app pixel is 1.25 screen pixels
  const LONG = { x: 128, y: 120, w: 1650, h: 4157 }; // where the long screenshot of the page lines up with it
  const PAGE_BG = "#f9fbfc";
  const page = new Image();
  page.src = "assets/shots/qrarg-page.webp";
  let long = null;
  const loadLong = () => {
    if (!long) {
      long = new Image();
      long.src = "assets/shots/qrarg-long.webp";
    }
    return long.decode ? long.decode().catch(() => {}) : Promise.resolve();
  };

  // Windows and panels QShot would outline under the mouse (smallest first wins).
  const PANELS = [
    { name: "Navigation", x: 0, y: 0, w: 1890, h: 97 },
    { name: "Filters", x: 144, y: 486, w: 1601, h: 160 },
    { name: "Search Algorithm Visualization", x: 144, y: 675, w: 1601, h: 307 },
    { name: "QRARG Projects page", x: 0, y: 0, w: 1890, h: 982 },
  ];
  // The words on the page, for "Grab text" and "Copy the text" (QShot reads them with Windows' text recognition).
  const WORDS = [
    { x: 320, y: 30, w: 190, h: 34, text: "Quantum Robotics & Automation Research Group" },
    { x: 880, y: 10, w: 740, h: 36, text: "About  Research Area  Projects  Publications  Awards  Experts  Join Now" },
    { x: 1360, y: 52, w: 270, h: 40, text: "Products  Courses" },
    { x: 731, y: 169, w: 426, h: 58, text: "QRARG Projects" },
    { x: 472, y: 285, w: 942, h: 51, text: "Discover our comprehensive portfolio of cutting-edge research initiatives, spanning multiple disciplines and pushing the boundaries of innovation." },
    { x: 647, y: 407, w: 598, h: 22, text: "8 Total Projects  0 Ongoing Projects  8 Completed Projects" },
    { x: 291, y: 502, w: 1271, h: 46, text: "All Projects 8  Robotics 4  AI & ML 1  Assistive Technology 1  Healthcare 1  Web Application 1" },
    { x: 795, y: 595, w: 311, h: 18, text: "Search projects, technologies, or keywords" },
    { x: 414, y: 725, w: 560, h: 32, text: "Search Algorithm Visualization  Completed" },
    { x: 414, y: 769, w: 200, h: 18, text: "Web Application" },
    { x: 414, y: 812, w: 1040, h: 70, text: "This is a web-based application that visualizes the search algorithms. The application is developed using ReactJS" },
    { x: 1496, y: 812, w: 208, h: 70, text: "View Details" },
    { x: 430, y: 910, w: 547, h: 17, text: "Autonomous Navigation  Machine Learning  Computer Vision" },
  ];

  // ---- The app's tools, colors and stickers (OverlayToolCatalog, Palette and StampCatalog in the app) ----
  const COLORS = ["#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#0A84FF", "#BF5AF2", "#FFFFFF", "#141416"];
  const HIGHLIGHTS = ["#FFD60A", "#30D158", "#0A84FF", "#FF9F0A", "#FF69B4"];
  const STICKERS = [
    { id: "check", name: "Check", color: "#30D158" },
    { id: "cross", name: "Cross", color: "#FF453A" },
    { id: "important", name: "Important", color: "#FF9F0A" },
    { id: "question", name: "Question", color: "#0A84FF" },
    { id: "star", name: "Star", color: "#FFD60A" },
    { id: "heart", name: "Heart", color: "#FF69B4" },
  ];
  const TOOLS = {
    pen: { name: "Pen", key: "P", icon: "pen", range: [1, 24, 1], size: 4, about: "Draw freely. Scroll the wheel over the area for a thicker or thinner line." },
    line: { name: "Line", key: "L", icon: "line", range: [1, 24, 1], size: 4, about: "Straight lines. Hold Shift for steps of 45°." },
    arrow: { name: "Arrow", key: "A", icon: "arrow", range: [1, 24, 1], size: 5, about: "Point at things. Hold Shift for steps of 45°." },
    rect: { name: "Rectangle", key: "R", icon: "rect", range: [1, 24, 1], size: 4, about: "Frame a part of the picture. Hold Shift for a square." },
    marker: { name: "Marker", key: "H", icon: "marker", range: [6, 48, 2], size: 20, about: "A see-through highlight for the words that matter. Hold Shift for a straight line." },
    text: { name: "Text", key: "T", icon: "text", range: [10, 96, 2], size: 26, about: "Click where the words go, type, then press Enter." },
    select: { name: "Select", key: "V", icon: "select", about: "Pick a mark to move it, or press Delete to remove it. Click a color to recolor it." },
    ellipse: { name: "Ellipse", key: "O", icon: "ellipse", range: [1, 24, 1], size: 4, about: "Circle a part of the picture. Hold Shift for a perfect circle." },
    steps: { name: "Steps", key: "N", icon: "step", range: [18, 72, 2], size: 30, about: "Click to add numbered badges. They count up by themselves." },
    stickers: { name: "Stickers", key: "S", icon: "stamp", range: [20, 120, 4], size: 48, about: "Click to stick a check, cross, star or heart. The color button picks which." },
    blur: { name: "Blur", key: "B", icon: "blur", range: [4, 40, 2], size: 12, about: "Drag over details to hide them." },
    redact: { name: "Redact", key: "D", icon: "redact", about: "Drag a solid box. What's under it is gone from the saved picture." },
    eraser: { name: "Eraser", key: "E", icon: "eraser", about: "Click a mark to remove it." },
  };
  const BAR = ["pen", "select", "line", "ellipse", "arrow", "steps", "rect", "stickers", "marker", "blur", "text", "redact", "@color", "eraser", "@undo", "@settings"];
  const KEYS = Object.fromEntries(Object.entries(TOOLS).map(([id, t]) => [t.key, id]));
  const SIZED = Object.keys(TOOLS).filter((id) => TOOLS[id].range);

  // ---- State ----
  const state = {
    mode: "idle", // idle | selected | live
    area: null, // { x, y, w, h } in screen pixels
    hover: null,
    drag: null,
    tool: null,
    color: COLORS[0],
    highlight: HIGHLIGHTS[0],
    sticker: "star",
    sizes: Object.fromEntries(SIZED.map((id) => [id, TOOLS[id].size])),
    marks: [],
    draft: null,
    history: [],
    nextStep: 1,
    picked: null,
    grabbing: false,
    grabBox: null,
    live: null,
    card: null, // "options" | "save" | null
    format: "png",
    shrink: 1,
    custom: [],
  };
  try {
    state.custom = JSON.parse(localStorage.getItem("qshot-demo-colors") || "[]").filter((c) => /^#[0-9a-f]{6}$/i.test(c)).slice(0, 6);
  } catch {
    state.custom = [];
  }

  // ---- Helpers ----
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
  const icon = (name) => `<svg class="ic" aria-hidden="true"><use href="#i-${name}"/></svg>`;
  const make = (tag, className, html) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (html != null) node.innerHTML = html;
    return node;
  };
  const say = (text, ok = false) => {
    statusLine.textContent = text;
    statusLine.classList.toggle("ok", ok);
  };
  const norm = (x0, y0, x1, y1) => ({ x: Math.min(x0, x1), y: Math.min(y0, y1), w: Math.abs(x1 - x0), h: Math.abs(y1 - y0) });
  const inside = (p, r, pad = 0) => p.x >= r.x - pad && p.x <= r.x + r.w + pad && p.y >= r.y - pad && p.y <= r.y + r.h + pad;
  const overlap = (a, b) => Math.max(0, Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x)) * Math.max(0, Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y));
  const stamp = () => {
    const d = new Date();
    const two = (n) => String(n).padStart(2, "0");
    return `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())} ${two(d.getHours())}.${two(d.getMinutes())}.${two(d.getSeconds())}`;
  };
  const fontFor = (size) => `600 ${size}px "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif`;

  // ---- Scale: CSS pixels per screen pixel ----
  let scale = 1;
  let ratio = 1;
  const css = (r) => ({ x: r.x * scale, y: r.y * scale, w: r.w * scale, h: r.h * scale, r: (r.x + r.w) * scale, b: (r.y + r.h) * scale });
  const pointAt = (e) => {
    const r = root.getBoundingClientRect();
    return { x: clamp((e.clientX - r.left) / scale, 0, W), y: clamp((e.clientY - r.top) / scale, 0, H) };
  };

  // ---- The overlay's parts ----
  const ui = {
    hover: make("div", "q q-pill"),
    size: make("div", "q q-pill"),
    tools: make("div", "q q-bar q-tools"),
    actions: make("div", "q q-bar"),
    options: make("div", "q q-card"),
    save: make("div", "q q-card"),
    loupe: make("div", "q q-loupe", "<canvas></canvas>"),
    hud: make("div", "q q-bar q-hud"),
    preview: make("div", "q q-card q-preview", "<span>LIVE PREVIEW</span><canvas></canvas>"),
    note: make("div", "q q-note"),
    // The makers' logos, as in QShot: QRARG, then DAZDREAM, each naming itself when pointed at.
    logos: make("div", "q q-logos", '<span class="q-logo" title="QRARG: Quantum Robotics &amp; Automation Research Group"><img src="assets/brand/qrarg-tile.png" alt="QRARG"></span><span class="q-logo" title="DAZDREAM Technologies"><img src="assets/brand/dazdream-tile.png" alt="DAZDREAM Technologies"></span>'),
  };
  Object.values(ui).forEach((part) => {
    part.hidden = true;
    root.append(part);
  });
  ui.tools.setAttribute("role", "toolbar");
  ui.tools.setAttribute("aria-label", "Tools");
  ui.actions.setAttribute("role", "toolbar");
  ui.actions.setAttribute("aria-label", "Actions");
  const button = (label, html, onClick, extra = "") => {
    const b = make("button", `q-btn ${extra}`.trim(), html);
    b.type = "button";
    b.title = label;
    b.setAttribute("aria-label", label);
    b.addEventListener("click", (e) => {
      e.stopPropagation();
      onClick(b);
      root.focus({ preventScroll: true });
    });
    return b;
  };

  const toolButtons = {};
  let colorDot = null;
  for (const id of BAR) {
    if (id === "@color") {
      const b = button("Colors and size", '<span class="q-dot"></span>', () => toggleCard("options"));
      colorDot = b.firstChild;
      toolButtons.color = b;
      ui.tools.append(b);
    } else if (id === "@undo") {
      ui.tools.append(button("Undo (Ctrl+Z)", icon("undo"), () => undo()));
    } else if (id === "@settings") {
      ui.tools.append(button("Settings", icon("settings"), () => say("In QShot this opens Settings: your shortcut, save folder, formats, which tools show, and the default color and font.")));
    } else {
      const t = TOOLS[id];
      const b = button(`${t.name} (${t.key})`, icon(t.icon), () => setTool(state.tool === id ? null : id));
      b.setAttribute("aria-pressed", "false");
      toolButtons[id] = b;
      ui.tools.append(b);
    }
  }
  const sep = () => make("span", "q-sep");
  ui.actions.append(
    button("Grab text: drag a box over the words you want", icon("textgrab"), () => startGrab()),
    button("Copy the text in the area (Ctrl+Shift+C)", icon("textscan"), () => copyText(state.area)),
    sep(),
    button("Print (Ctrl+P)", icon("print"), () => printArea()),
    button("Copy (Ctrl+C)", icon("copy"), () => copyArea()),
    button("Save (Ctrl+S)", icon("save"), () => toggleCard("save")),
    button("Share", icon("share"), () => shareArea()),
    sep(),
    button("Close (Esc)", icon("close"), () => clearArea("Closed. Drag over the page to pick a new area.")),
  );
  const hudButton = (label, html, onClick, extra) => {
    const b = make("button", extra || "", html);
    b.type = "button";
    b.title = label;
    b.addEventListener("click", (e) => {
      e.stopPropagation();
      onClick();
      root.focus({ preventScroll: true });
    });
    return b;
  };
  ui.hud.append(
    make("span", "q-live-dot"),
    hudButton("Start: keep the picture from here", `${icon("markstamp")}Start`, () => markLive("start")),
    hudButton("Stop: keep the picture up to here", `${icon("markstamp")}Stop`, () => markLive("stop")),
    hudButton("Done: stop scrolling (Enter)", `${icon("check")}Done`, () => finishLive(), "done"),
    hudButton("Back to the area (Esc)", icon("close"), () => stopLive("Stopped. The area is back as it was.")),
  );

  // The side panel: what the current tool does, and every tool to pick from.
  const listButtons = {};
  for (const id of Object.keys(TOOLS)) {
    const t = TOOLS[id];
    const b = make("button", "", `${icon(t.icon)}<span>${t.name}</span><kbd>${t.key}</kbd>`);
    b.type = "button";
    b.setAttribute("aria-pressed", "false");
    b.addEventListener("click", () => {
      ensureArea();
      setTool(state.tool === id ? null : id);
      root.focus({ preventScroll: true });
    });
    listButtons[id] = b;
    toolList.append(b);
  }
  const showNow = () => {
    let head;
    let text;
    let iconName;
    if (state.mode === "live") {
      [iconName, head] = ["autodown", "Scrolling capture"];
      text = "The page scrolls under the area and the preview fills in. Start and Stop keep just one part. Press <kbd>Enter</kbd> or Done when you have enough.";
    } else if (state.tool) {
      const t = TOOLS[state.tool];
      [iconName, head] = [t.icon, `${t.name}<kbd>${t.key}</kbd>`];
      text = t.about;
    } else if (state.area) {
      [iconName, head] = ["area", "Your area"];
      text = "Pick a tool from the bar beside it or from this list. The bar under the area copies, saves, prints and shares. Drag the red handles to resize it.";
    } else {
      [iconName, head] = ["area", "Pick an area"];
      text = "Drag over the page. Click a panel to take all of it, or press <kbd>Enter</kbd> for the whole screen.";
    }
    nowBox.innerHTML = `<div class="demo-now-head"><span class="demo-now-icon">${icon(iconName)}</span><h3>${head}</h3></div><p>${text}</p>`;
    for (const [id, b] of Object.entries(listButtons)) b.setAttribute("aria-pressed", String(state.tool === id));
    for (const [id, b] of Object.entries(toolButtons)) if (TOOLS[id]) b.setAttribute("aria-pressed", String(state.tool === id));
    if (colorDot) colorDot.style.background = state.tool === "marker" ? state.highlight : state.tool === "stickers" ? STICKERS.find((s) => s.id === state.sticker).color : state.color;
  };

  // ---- Drawing the marks (in screen pixels) ----
  const scratch = document.createElement("canvas");
  const polyline = (c, points) => {
    c.beginPath();
    points.forEach(([x, y], i) => (i ? c.lineTo(x, y) : c.moveTo(x, y)));
    if (points.length === 1) c.lineTo(points[0][0] + 0.01, points[0][1]);
    c.stroke();
  };
  const drawSticker = (c, m) => {
    const s = STICKERS.find((k) => k.id === m.kind) || STICKERS[0];
    const r = m.size / 2;
    c.fillStyle = s.color;
    c.beginPath();
    c.arc(m.x, m.y, r, 0, Math.PI * 2);
    c.fill();
    c.save();
    c.translate(m.x, m.y);
    c.scale(r / 10, r / 10);
    c.strokeStyle = "#fff";
    c.fillStyle = "#fff";
    c.lineWidth = 2.6;
    c.lineCap = "round";
    c.lineJoin = "round";
    c.beginPath();
    if (s.id === "check") {
      c.moveTo(-5, 0.6);
      c.lineTo(-1.6, 4);
      c.lineTo(5.4, -4);
      c.stroke();
    } else if (s.id === "cross") {
      c.moveTo(-4.2, -4.2);
      c.lineTo(4.2, 4.2);
      c.moveTo(4.2, -4.2);
      c.lineTo(-4.2, 4.2);
      c.stroke();
    } else if (s.id === "important" || s.id === "question") {
      c.font = '800 14px "Segoe UI Variable Display", "Segoe UI", sans-serif';
      c.textAlign = "center";
      c.textBaseline = "middle";
      c.fillText(s.id === "important" ? "!" : "?", 0, 1);
    } else if (s.id === "star") {
      for (let i = 0; i < 10; i++) {
        const a = -Math.PI / 2 + (i * Math.PI) / 5;
        const rr = i % 2 ? 2.9 : 6.6;
        c.lineTo(Math.cos(a) * rr, Math.sin(a) * rr + 0.4);
      }
      c.closePath();
      c.fill();
    } else {
      c.moveTo(0, 5.5);
      c.bezierCurveTo(-7, 1, -6.5, -5.5, -3, -5.3);
      c.bezierCurveTo(-1.3, -5.2, -0.3, -4, 0, -3);
      c.bezierCurveTo(0.3, -4, 1.3, -5.2, 3, -5.3);
      c.bezierCurveTo(6.5, -5.5, 7, 1, 0, 5.5);
      c.fill();
    }
    c.restore();
  };
  const drawArrow = (c, m) => {
    const [x1, y1] = m.a;
    const [x2, y2] = m.b;
    const len = Math.hypot(x2 - x1, y2 - y1);
    if (len < 1) return;
    const head = Math.min(len * 0.6, 10 + m.size * 3.2);
    const half = head * 0.45;
    const ux = (x2 - x1) / len;
    const uy = (y2 - y1) / len;
    const bx = x2 - ux * head;
    const by = y2 - uy * head;
    c.strokeStyle = m.color;
    c.lineWidth = m.size;
    c.beginPath();
    c.moveTo(x1, y1);
    c.lineTo(bx + ux, by + uy);
    c.stroke();
    c.fillStyle = m.color;
    c.beginPath();
    c.moveTo(x2, y2);
    c.lineTo(bx - uy * half, by + ux * half);
    c.lineTo(bx + uy * half, by - ux * half);
    c.closePath();
    c.fill();
  };
  // bg is the picture under the marks, in the same coordinates as c once shifted by (ox, oy).
  const paintMark = (c, m, bg, ox = 0, oy = 0) => {
    c.save();
    c.lineCap = "round";
    c.lineJoin = "round";
    switch (m.type) {
      case "pen":
        c.strokeStyle = m.color;
        c.lineWidth = m.size;
        polyline(c, m.points);
        break;
      case "marker":
        c.globalAlpha = 0.42;
        c.strokeStyle = m.color;
        c.lineWidth = m.size;
        polyline(c, m.points);
        break;
      case "line":
        c.strokeStyle = m.color;
        c.lineWidth = m.size;
        polyline(c, [m.a, m.b]);
        break;
      case "arrow":
        drawArrow(c, m);
        break;
      case "rect":
        c.strokeStyle = m.color;
        c.lineWidth = m.size;
        c.lineJoin = "miter";
        c.strokeRect(m.x, m.y, m.w, m.h);
        break;
      case "ellipse":
        c.strokeStyle = m.color;
        c.lineWidth = m.size;
        c.beginPath();
        c.ellipse(m.x + m.w / 2, m.y + m.h / 2, Math.max(0.5, m.w / 2), Math.max(0.5, m.h / 2), 0, 0, Math.PI * 2);
        c.stroke();
        break;
      case "text":
        c.fillStyle = m.color;
        c.font = fontFor(m.size);
        c.textBaseline = "top";
        m.text.split("\n").forEach((line, i) => c.fillText(line, m.x, m.y + i * m.size * 1.15));
        break;
      case "step": {
        c.fillStyle = m.color;
        c.beginPath();
        c.arc(m.x, m.y, m.size / 2, 0, Math.PI * 2);
        c.fill();
        c.fillStyle = m.color.toUpperCase() === "#FFFFFF" || m.color.toUpperCase() === "#FFD60A" ? "#141416" : "#fff";
        c.font = `700 ${Math.round(m.size * 0.56)}px "Segoe UI Variable Display", "Segoe UI", sans-serif`;
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.fillText(String(m.n), m.x, m.y + m.size * 0.03);
        break;
      }
      case "sticker":
        drawSticker(c, m);
        break;
      case "blur": {
        if (m.w < 2 || m.h < 2) break;
        const bw = Math.max(1, Math.round(m.w / m.size));
        const bh = Math.max(1, Math.round(m.h / m.size));
        scratch.width = bw;
        scratch.height = bh;
        const sc = scratch.getContext("2d");
        sc.imageSmoothingEnabled = true;
        sc.drawImage(bg, m.x - ox, m.y - oy, m.w, m.h, 0, 0, bw, bh);
        c.imageSmoothingEnabled = false;
        c.drawImage(scratch, 0, 0, bw, bh, m.x, m.y, m.w, m.h);
        break;
      }
      case "redact":
        c.fillStyle = "#141416";
        c.fillRect(m.x, m.y, m.w, m.h);
        break;
    }
    c.restore();
  };

  // Where a mark is, for picking, moving and erasing.
  const near = (p, a, b, d) => {
    const [x1, y1] = a;
    const [x2, y2] = b;
    const l2 = (x2 - x1) ** 2 + (y2 - y1) ** 2;
    const t = l2 ? clamp(((p.x - x1) * (x2 - x1) + (p.y - y1) * (y2 - y1)) / l2, 0, 1) : 0;
    return Math.hypot(p.x - (x1 + t * (x2 - x1)), p.y - (y1 + t * (y2 - y1))) <= d;
  };
  const bounds = (m) => {
    switch (m.type) {
      case "pen":
      case "marker": {
        const xs = m.points.map((q) => q[0]);
        const ys = m.points.map((q) => q[1]);
        const pad = m.size / 2;
        return { x: Math.min(...xs) - pad, y: Math.min(...ys) - pad, w: Math.max(...xs) - Math.min(...xs) + pad * 2, h: Math.max(...ys) - Math.min(...ys) + pad * 2 };
      }
      case "line":
      case "arrow": {
        const pad = m.size / 2 + (m.type === "arrow" ? 10 + m.size * 1.5 : 0);
        return { ...norm(m.a[0], m.a[1], m.b[0], m.b[1]), pad };
      }
      case "text": {
        ctx.font = fontFor(m.size);
        const lines = m.text.split("\n");
        return { x: m.x, y: m.y, w: Math.max(...lines.map((l) => ctx.measureText(l).width)), h: lines.length * m.size * 1.15 };
      }
      case "step":
      case "sticker":
        return { x: m.x - m.size / 2, y: m.y - m.size / 2, w: m.size, h: m.size };
      default:
        return { x: m.x, y: m.y, w: m.w, h: m.h };
    }
  };
  const hits = (m, p) => {
    const slack = 6 / Math.max(scale, 0.3);
    switch (m.type) {
      case "pen":
      case "marker":
        return m.points.some((q, i) => near(p, i ? m.points[i - 1] : q, q, m.size / 2 + slack));
      case "line":
      case "arrow":
        return near(p, m.a, m.b, m.size / 2 + slack);
      case "step":
      case "sticker":
        return Math.hypot(p.x - m.x, p.y - m.y) <= m.size / 2 + slack;
      default:
        return inside(p, bounds(m), slack);
    }
  };
  const markAt = (p) => {
    for (let i = state.marks.length - 1; i >= 0; i--) if (hits(state.marks[i], p)) return state.marks[i];
    return null;
  };
  const moveMark = (m, dx, dy) => {
    if (m.points) m.points = m.points.map(([x, y]) => [x + dx, y + dy]);
    if (m.a) {
      m.a = [m.a[0] + dx, m.a[1] + dy];
      m.b = [m.b[0] + dx, m.b[1] + dy];
    }
    if (m.x != null) {
      m.x += dx;
      m.y += dy;
    }
  };

  // ---- Undo ----
  const remember = () => {
    state.history.push({ marks: structuredClone(state.marks), nextStep: state.nextStep });
    if (state.history.length > 100) state.history.shift();
  };
  const undo = () => {
    const last = state.history.pop();
    if (!last) {
      say("Nothing to undo.");
      return;
    }
    state.marks = last.marks;
    state.nextStep = last.nextStep;
    state.picked = null;
    say("Undone.");
    draw();
  };

  // ---- The picture ----
  const drawFrame = (a, handles) => {
    const t = UI;
    ctx.lineWidth = 3 * t;
    ctx.strokeStyle = "rgba(0,0,0,.55)";
    ctx.strokeRect(a.x - 0.75 * t, a.y - 0.75 * t, a.w + 1.5 * t, a.h + 1.5 * t);
    ctx.lineWidth = 1.5 * t;
    ctx.strokeStyle = "#fff";
    ctx.strokeRect(a.x - 0.75 * t, a.y - 0.75 * t, a.w + 1.5 * t, a.h + 1.5 * t);
    if (!handles) return;
    const ring = Math.max(5, 4.6 / scale);
    for (const [x, y] of handlePoints(a)) {
      ctx.beginPath();
      ctx.arc(x, y, ring, 0, Math.PI * 2);
      ctx.fillStyle = "#fff";
      ctx.fill();
      ctx.beginPath();
      ctx.arc(x, y, ring * 0.72, 0, Math.PI * 2);
      ctx.fillStyle = "#B3242B";
      ctx.fill();
    }
  };
  const handlePoints = (a) => {
    const [l, t, r, b, cx, cy] = [a.x, a.y, a.x + a.w, a.y + a.h, a.x + a.w / 2, a.y + a.h / 2];
    return [[l, t, "nw"], [cx, t, "n"], [r, t, "ne"], [r, cy, "e"], [r, b, "se"], [cx, b, "s"], [l, b, "sw"], [l, cy, "w"]];
  };

  function draw() {
    if (!page.complete || !page.naturalWidth) return;
    ctx.setTransform(ratio * scale, 0, 0, ratio * scale, 0, 0);
    ctx.imageSmoothingEnabled = true;
    ctx.drawImage(page, 0, 0, W, H);
    const a = state.area;
    if (a) {
      ctx.save();
      ctx.beginPath();
      ctx.rect(a.x, a.y, a.w, a.h);
      ctx.clip();
      if (state.mode === "live") drawLive(a);
      else {
        for (const m of state.marks) paintMark(ctx, m, page);
        if (state.draft) paintMark(ctx, state.draft, page);
      }
      ctx.restore();
    }
    // The light dim: all over until there's an area, then only around it.
    ctx.fillStyle = "rgba(0,0,0,.25)";
    ctx.beginPath();
    ctx.rect(0, 0, W, H);
    if (a) ctx.rect(a.x, a.y, a.w, a.h);
    ctx.fill("evenodd");
    if (!a && state.hover) {
      const p = state.hover;
      ctx.lineWidth = 2 * UI;
      ctx.strokeStyle = "#fff";
      ctx.strokeRect(p.x + 1.5, p.y + 1.5, p.w - 3, p.h - 3);
    }
    if (a) drawFrame(a, state.mode !== "live");
    if (state.grabBox) {
      const g = state.grabBox;
      ctx.fillStyle = "rgba(179,36,43,.18)";
      ctx.fillRect(g.x, g.y, g.w, g.h);
      ctx.setLineDash([4 * UI, 3 * UI]);
      ctx.lineWidth = 1.5 * UI;
      ctx.strokeStyle = "#B3242B";
      ctx.strokeRect(g.x, g.y, g.w, g.h);
      ctx.setLineDash([]);
    }
    if (state.picked && state.mode !== "live") {
      const bb = bounds(state.picked);
      const pad = (bb.pad || 0) + 4;
      ctx.setLineDash([5 * UI, 4 * UI]);
      ctx.lineWidth = 1.2 * UI;
      ctx.strokeStyle = "#fff";
      ctx.strokeRect(bb.x - pad, bb.y - pad, bb.w + pad * 2, bb.h + pad * 2);
      ctx.strokeStyle = "rgba(0,0,0,.6)";
      ctx.lineDashOffset = 4.5 * UI;
      ctx.strokeRect(bb.x - pad, bb.y - pad, bb.w + pad * 2, bb.h + pad * 2);
      ctx.setLineDash([]);
      ctx.lineDashOffset = 0;
    }
    placeChrome();
  }

  // ---- Where the bars go: beside and under the area, never in the way of what's in it if there's room ----
  const place = (node, x, y) => {
    node.style.transform = `translate(${Math.round(x)}px, ${Math.round(y)}px)`;
  };
  const show = (node, on) => {
    node.hidden = !on;
    return on;
  };
  function placeChrome() {
    const sw = root.clientWidth;
    const sh = root.clientHeight;
    const gap = 8 * UI * scale;
    const a = state.area && css(state.area);
    const live = state.mode === "live";
    const dragging = state.drag && ["new", "resize", "move"].includes(state.drag.kind);

    if (show(ui.hover, !a && !!state.hover && !state.drag)) {
      const p = css(state.hover);
      ui.hover.innerHTML = `${state.hover.name}<span style="color:#9ca2b0;font-weight:400">${Math.round(state.hover.w)} × ${Math.round(state.hover.h)}</span>`;
      const hh = ui.hover.offsetHeight;
      const y = p.y - gap / 2 - hh >= 4 ? p.y - gap / 2 - hh : p.y + gap;
      place(ui.hover, clamp(p.x + (p.y - gap / 2 - hh >= 4 ? 0 : gap), 4, sw - ui.hover.offsetWidth - 4), y);
    }
    if (show(ui.size, !!a && dragging)) {
      ui.size.textContent = `${Math.round(state.area.w)} × ${Math.round(state.area.h)}`;
      const h = ui.size.offsetHeight;
      const above = a.y - gap / 2 - h;
      place(ui.size, clamp(a.x, 4, sw - ui.size.offsetWidth - 4), above >= 4 ? above : Math.min(a.b + gap / 2, sh - h - 4));
    }

    let bars = null;
    if (show(ui.tools, !!a && !live && !dragging)) {
      const tw = ui.tools.offsetWidth;
      const th = ui.tools.offsetHeight;
      let tx = a.r + gap;
      if (tx + tw > sw - 4) tx = a.x - gap - tw >= 4 ? a.x - gap - tw : a.r - tw - gap;
      const ty = clamp(a.b - th, 4, sh - th - 4);
      place(ui.tools, tx, ty);
      bars = { tx, ty, tw, th };
    }
    if (show(ui.actions, !!a && !live && !dragging)) {
      const aw = ui.actions.offsetWidth;
      const ah = ui.actions.offsetHeight;
      let ax = clamp(a.r - aw, 4, sw - aw - 4);
      let ay = a.b + gap;
      if (ay + ah > sh - 4) ay = a.y - gap - ah >= 4 ? a.y - gap - ah : a.b - ah - gap;
      if (bars && ax < bars.tx + bars.tw + 2 && ax + aw > bars.tx - 2 && ay < bars.ty + bars.th && ay + ah > bars.ty) ax = Math.max(4, bars.tx - gap - aw);
      place(ui.actions, ax, ay);
      bars = { ...bars, ax, ay, aw, ah };
    }
    if (show(ui.options, state.card === "options" && !!bars)) {
      fillOptions();
      const ow = ui.options.offsetWidth;
      const oh = ui.options.offsetHeight;
      const dot = toolButtons.color;
      const top = bars.ty + dot.offsetTop;
      const left = bars.tx > a.r ? bars.tx - gap - ow : bars.tx + bars.tw + gap;
      place(ui.options, clamp(left, 4, sw - ow - 4), clamp(top - oh / 2, 4, sh - oh - 4));
    }
    if (show(ui.save, state.card === "save" && !!bars)) {
      fillSave();
      const vw = ui.save.offsetWidth;
      const vh = ui.save.offsetHeight;
      const y = bars.ay > a.b ? bars.ay - gap - vh : bars.ay + bars.ah + gap;
      place(ui.save, clamp(bars.ax + bars.aw - vw, 4, sw - vw - 4), clamp(y, 4, sh - vh - 4));
    }
    let hudRect = null;
    let previewRect = null;
    if (show(ui.hud, live)) {
      const hw = ui.hud.offsetWidth;
      const hh = ui.hud.offsetHeight;
      const y = a.y - gap - hh >= 4 ? a.y - gap - hh : a.y + gap;
      const x = clamp(a.x + a.w / 2 - hw / 2, 4, sw - hw - 4);
      place(ui.hud, x, y);
      hudRect = { x, y, w: hw, h: hh };
    }
    if (show(ui.preview, live)) {
      const u = UI * scale;
      const pw = Math.max(92, 150 * u);
      const ph = Math.min(a.h, 430 * u);
      ui.preview.style.width = `${pw}px`;
      ui.preview.style.height = `${ph}px`;
      let px = a.x - gap - pw;
      if (px < 4) px = a.r + gap + pw <= sw - 4 ? a.r + gap : a.x + gap;
      const py = clamp(a.y, 4, sh - ph - 4);
      place(ui.preview, px, py);
      previewRect = { x: px, y: py, w: pw, h: ph };
    }

    // The makers' logos go where QShot puts them: in the corner the bars leave empty, centred under the tool bar and
    // level with the action bar; while scrolling, beside the capture bar. Where that is taken (an area at an edge, or
    // filling the screen), the next spot against the bars wins: one past the edge moves back in, none touches a bar,
    // and only when no spot outside is left do they go over the area, as the bars do.
    let spot = null;
    if (a && !dragging && (bars || hudRect)) {
      ui.logos.hidden = false; // measured while hidden, it would come out 0 × 0
      const lw = ui.logos.offsetWidth;
      const lh = ui.logos.offsetHeight;
      const taken = [];
      const tries = [];
      if (bars && !live) {
        const t = { x: bars.tx, y: bars.ty, w: bars.tw, h: bars.th };
        const k = { x: bars.ax, y: bars.ay, w: bars.aw, h: bars.ah };
        taken.push(t, k);
        const cx = t.x + (t.w - lw) / 2;
        const level = k.y + (k.h - lh) / 2;
        const corner = Math.max(t.y + t.h + gap, level);
        tries.push(
          [cx, corner], [Math.max(cx, k.x + k.w + gap), corner], [cx, t.y + t.h + gap], // the corner, under the tools
          [k.x + k.w + gap, level], [k.x - gap - lw, level], // beside the action bar
          [t.x + t.w + gap, t.y + t.h - lh], [t.x - gap - lw, t.y + t.h - lh], // beside the tool bar's foot
          [cx, t.y - gap - lh]); // above the tools
      } else if (hudRect) {
        taken.push(hudRect);
        if (previewRect) taken.push(previewRect);
        const level = hudRect.y + (hudRect.h - lh) / 2;
        tries.push([hudRect.x + hudRect.w + gap, level], [hudRect.x - gap - lw, level], [hudRect.x + (hudRect.w - lw) / 2, hudRect.y + hudRect.h + gap]);
      }
      const room = gap / 2; // clear of the bars and of the area's frame
      const hits = (r, x, y) => x < r.x + r.w + room && x + lw > r.x - room && y < r.y + r.h + room && y + lh > r.y - room;
      const spots = tries.map(([x, y]) => [Math.round(clamp(x, 4, sw - lw - 4)), Math.round(clamp(y, 4, sh - lh - 4))]);
      const free = (overArea) => spots.find(([x, y]) => !taken.some((r) => hits(r, x, y)) && (overArea || !hits(a, x, y)));
      spot = free(false) || free(true) || null;
    }
    if (show(ui.logos, !!spot)) place(ui.logos, spot[0], spot[1]);
  }

  // ---- The options card: colors (plus any color), stickers, size ----
  const colorInput = make("input", "q-color-input");
  colorInput.type = "color";
  colorInput.value = "#ff453a";
  colorInput.tabIndex = -1;
  root.append(colorInput);
  colorInput.addEventListener("input", () => applyColor(colorInput.value.toUpperCase(), false));
  colorInput.addEventListener("change", () => {
    const c = colorInput.value.toUpperCase();
    if (!COLORS.includes(c) && !state.custom.includes(c)) {
      state.custom = [c, ...state.custom].slice(0, 6);
      try {
        localStorage.setItem("qshot-demo-colors", JSON.stringify(state.custom));
      } catch {}
    }
    applyColor(c, true);
    root.focus({ preventScroll: true });
  });
  const applyColor = (c, final) => {
    if (state.tool === "marker" || state.picked?.type === "marker") state.highlight = c;
    else state.color = c;
    if (state.picked && "color" in state.picked) {
      if (final) remember();
      state.picked.color = c;
      if (final) say(`Recolored the ${TOOLS[typeTool(state.picked.type)]?.name.toLowerCase() || "mark"}.`, true);
    }
    showNow();
    draw();
  };
  const typeTool = (type) => ({ step: "steps", sticker: "stickers" })[type] || type;
  function fillOptions() {
    const t = state.tool;
    const key = `${t}|${state.color}|${state.highlight}|${state.sticker}|${state.custom.join()}|${t ? state.sizes[t] : ""}|${state.picked ? state.marks.indexOf(state.picked) : ""}`;
    if (ui.options.dataset.key === key) return;
    ui.options.dataset.key = key;
    let html = "";
    if (t === "stickers") {
      html += `<h4>Stickers</h4><div class="q-stickers">${STICKERS.map((s) => `<button type="button" class="q-sticker" data-sticker="${s.id}" aria-pressed="${s.id === state.sticker}" title="${s.name}" aria-label="${s.name}"><canvas width="44" height="44"></canvas></button>`).join("")}</div>`;
    } else if (t !== "blur" && t !== "redact" && t !== "eraser") {
      const list = t === "marker" || state.picked?.type === "marker" ? HIGHLIGHTS : COLORS;
      const current = t === "marker" || state.picked?.type === "marker" ? state.highlight : state.color;
      const swatch = (c) => `<button type="button" class="q-swatch" data-color="${c}" style="background:${c}" aria-pressed="${c === current}" title="${c}" aria-label="Color ${c}"></button>`;
      html += `<h4>Color</h4><div class="q-swatches">${list.map(swatch).join("")}${state.custom.map(swatch).join("")}<button type="button" class="q-swatch add" data-add title="Pick any color" aria-label="Pick any color">${icon("plus")}</button></div>`;
      if (state.picked) html += `<p class="q-label">Click a color to recolor the picked mark.</p>`;
    }
    if (t && TOOLS[t].range) {
      const [min, max, step] = TOOLS[t].range;
      html += `<p class="q-label">Size: <span data-size-value>${state.sizes[t]}</span></p><input type="range" min="${min}" max="${max}" step="${step}" value="${state.sizes[t]}" data-size aria-label="Size" style="width:100%">`;
    }
    if (!html) html = `<h4>${TOOLS[t].name}</h4><p class="q-label">This tool has no colors.</p>`;
    ui.options.innerHTML = html;
    ui.options.querySelectorAll(".q-sticker canvas").forEach((cv) => {
      const id = cv.parentElement.dataset.sticker;
      const c = cv.getContext("2d");
      drawSticker(c, { kind: id, x: 22, y: 22, size: 40 });
    });
  }
  ui.options.addEventListener("click", (e) => {
    e.stopPropagation();
    const b = e.target.closest("button");
    if (!b) return;
    if (b.dataset.sticker) {
      state.sticker = b.dataset.sticker;
      say(`Stickers: ${STICKERS.find((s) => s.id === state.sticker).name.toLowerCase()}. Click the area to stick it.`);
    } else if (b.dataset.add != null) {
      colorInput.value = (state.tool === "marker" ? state.highlight : state.color).toLowerCase();
      colorInput.click();
      return;
    } else if (b.dataset.color) applyColor(b.dataset.color, true);
    showNow();
    draw();
  });
  ui.options.addEventListener("input", (e) => {
    if (e.target.dataset.size == null || !state.tool) return;
    state.sizes[state.tool] = Number(e.target.value);
    const out = ui.options.querySelector("[data-size-value]");
    if (out) out.textContent = e.target.value;
  });
  ui.options.addEventListener("pointerdown", (e) => e.stopPropagation());

  // ---- The save card: format, size, Save as… and Quick save ----
  function fillSave() {
    const key = `${state.format}|${state.shrink}`;
    if (ui.save.dataset.key === key) return;
    ui.save.dataset.key = key;
    const seg = (name, items, current) =>
      `<div class="q-seg">${items.map(([v, label]) => `<button type="button" data-${name}="${v}" aria-pressed="${String(v) === String(current)}">${label}</button>`).join("")}</div>`;
    ui.save.innerHTML =
      `<h4>Save</h4><p class="q-label">Format</p>${seg("format", [["png", "PNG"], ["jpeg", "JPEG"], ["pdf", "PDF"]], state.format)}` +
      `<p class="q-label">Size</p>${seg("shrink", [[1, "100%"], [0.75, "75%"], [0.5, "50%"], [0.25, "25%"]], state.shrink)}` +
      `<div class="q-row"><button type="button" data-save-as>Save as…</button><button type="button" class="primary" data-quick>Quick save</button></div>`;
  }
  ui.save.addEventListener("click", (e) => {
    e.stopPropagation();
    const b = e.target.closest("button");
    if (!b) return;
    if (b.dataset.format) state.format = b.dataset.format;
    else if (b.dataset.shrink) state.shrink = Number(b.dataset.shrink);
    else if (b.dataset.saveAs != null) saveArea(true);
    else if (b.dataset.quick != null) saveArea(false);
    draw();
    root.focus({ preventScroll: true });
  });
  ui.save.addEventListener("pointerdown", (e) => e.stopPropagation());
  const toggleCard = (name) => {
    state.card = state.card === name ? null : name;
    draw();
  };

  // ---- Tools ----
  function setTool(id) {
    commitText();
    state.tool = id;
    state.grabbing = false;
    if (id !== "select") state.picked = null;
    if (state.card === "options" && !id) state.card = null;
    ui.options.dataset.key = "";
    showNow();
    if (id) say(`${TOOLS[id].name}: ${TOOLS[id].about}`);
    draw();
  }
  const DEFAULT_AREA = { x: 243, y: 140, w: 1417, h: 524 };
  function ensureArea() {
    if (state.area) return;
    if (state.mode === "live") return;
    state.area = { ...DEFAULT_AREA };
    state.mode = "selected";
    state.hover = null;
    say("Picked an area for you: QRARG's heading. Drag over the page to pick another.");
    showNow();
    draw();
  }
  function clearArea(message) {
    commitText();
    state.area = null;
    state.mode = "idle";
    state.tool = null;
    state.marks = [];
    state.history = [];
    state.nextStep = 1;
    state.picked = null;
    state.card = null;
    state.grabbing = false;
    if (message) say(message);
    showNow();
    draw();
  }
  function stepBack() {
    if (state.card) state.card = null;
    else if (state.grabbing) {
      state.grabbing = false;
      say("Stopped grabbing text.");
    } else if (state.picked) state.picked = null;
    else if (state.tool) setTool(null);
    else if (state.area) clearArea("Area cleared. Drag over the page to pick a new one.");
    else say("In QShot, Esc now closes the capture screen. Here, drag over the page to pick an area.");
    showNow();
    draw();
  }
  function startGrab() {
    commitText();
    state.grabbing = true;
    state.card = null;
    say("Grab text: drag a box over the words you want. They're copied when you let go.");
    draw();
  }

  // ---- Text ----
  let typing = null;
  function startText(p) {
    commitText();
    const size = state.sizes.text;
    const box = make("div", "q q-text");
    box.contentEditable = "true";
    box.spellcheck = false;
    box.setAttribute("aria-label", "Text to add");
    box.style.color = state.color;
    box.style.font = `600 ${size * scale}px "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif`;
    const x = p.x;
    const y = p.y - size * 0.6;
    place(box, x * scale, y * scale);
    root.append(box);
    typing = { box, x, y, size, color: state.color };
    box.addEventListener("keydown", (e) => {
      e.stopPropagation();
      if (e.key === "Enter" && !e.shiftKey) {
        e.preventDefault();
        commitText();
        root.focus({ preventScroll: true });
      } else if (e.key === "Escape") {
        e.preventDefault();
        cancelText();
        root.focus({ preventScroll: true });
      }
    });
    box.addEventListener("pointerdown", (e) => e.stopPropagation());
    box.addEventListener("blur", () => setTimeout(commitText, 0));
    requestAnimationFrame(() => box.focus());
    say("Type your text, then press Enter.");
  }
  function commitText() {
    if (!typing) return;
    const { box, x, y, size, color } = typing;
    typing = null;
    const text = box.innerText.replace(/\n+$/, "");
    box.remove();
    if (text.trim()) {
      remember();
      state.marks.push({ type: "text", x, y, size, color, text });
      say("Text added.", true);
    }
    draw();
  }
  function cancelText() {
    if (!typing) return;
    typing.box.remove();
    typing = null;
    draw();
  }

  // ---- Pointer ----
  const handleAt = (p) => {
    if (!state.area || state.mode === "live") return null;
    const reach = Math.max(10, 12 / scale);
    for (const [x, y, name] of handlePoints(state.area)) if (Math.hypot(p.x - x, p.y - y) <= reach) return name;
    return null;
  };
  const panelAt = (p) => PANELS.filter((r) => inside(p, r)).sort((a, b) => a.w * a.h - b.w * b.h)[0] || null;
  const CURSORS = { nw: "nwse", se: "nwse", ne: "nesw", sw: "nesw", n: "ns", s: "ns", e: "ew", w: "ew" };
  const setCursor = (p) => {
    let c = "";
    if (state.mode === "live") c = "arrow";
    else if (state.drag?.kind === "move") c = "move";
    else if (state.area) {
      const h = handleAt(p);
      if (h) c = CURSORS[h];
      else if (state.grabbing) c = "";
      else if (inside(p, state.area)) {
        if (!state.tool) c = "move";
        else if (state.tool === "text") c = "text";
        else if (state.tool === "select" || state.tool === "eraser") c = markAt(p) ? "pick" : "arrow";
      }
    }
    if (root.dataset.cursor !== c) root.dataset.cursor = c;
  };

  const loupeCanvas = ui.loupe.firstChild;
  const showLoupe = (p) => {
    const u = UI * scale;
    const size = 120 * u;
    const zoom = 4 * scale; // CSS pixels per screen pixel inside the magnifier
    loupeCanvas.width = Math.round(size * ratio);
    loupeCanvas.height = Math.round(size * ratio);
    const c = loupeCanvas.getContext("2d");
    c.setTransform(ratio * zoom, 0, 0, ratio * zoom, 0, 0);
    c.imageSmoothingEnabled = false;
    const half = size / zoom / 2;
    c.translate(half - p.x, half - p.y);
    c.drawImage(page, 0, 0, W, H);
    if (state.area) {
      c.strokeStyle = "#B3242B";
      c.lineWidth = 2 / zoom;
      c.strokeRect(state.area.x, state.area.y, state.area.w, state.area.h);
    }
    ui.loupe.hidden = false;
    const q = { x: p.x * scale, y: p.y * scale };
    const sw = root.clientWidth;
    const sh = root.clientHeight;
    const off = 22 * u;
    place(ui.loupe, q.x + off + size > sw ? q.x - off - size : q.x + off, q.y + off + size > sh ? q.y - off - size : q.y + off);
  };

  root.addEventListener("pointerdown", (e) => {
    if (e.button !== 0 || e.target.closest(".q")) return;
    root.focus({ preventScroll: true });
    if (state.mode === "live") return;
    commitText();
    const p = pointAt(e);
    root.setPointerCapture(e.pointerId);
    state.card = null;
    const a = state.area;
    const handle = handleAt(p);

    if (state.grabbing && a) {
      state.drag = { kind: "grab", x0: p.x, y0: p.y };
      state.grabBox = { x: p.x, y: p.y, w: 0, h: 0 };
    } else if (handle) {
      state.drag = { kind: "resize", handle, start: { ...a } };
      showLoupe(p);
    } else if (a && inside(p, a) && state.tool) {
      useTool(p, e);
    } else if (a && inside(p, a)) {
      state.drag = { kind: "move", x0: p.x, y0: p.y, start: { ...a } };
    } else {
      // A new area: dragging outside the current one starts over.
      if (a) clearArea();
      state.drag = { kind: "new", x0: p.x, y0: p.y, moved: false };
    }
    setCursor(p);
    draw();
  });

  function useTool(p, e) {
    const t = state.tool;
    const color = state.color;
    const size = state.sizes[t];
    if (t === "text") {
      startText(p);
      return;
    }
    if (t === "steps") {
      remember();
      state.marks.push({ type: "step", x: p.x, y: p.y, size, color, n: state.nextStep++ });
      say(`Step ${state.nextStep - 1} added. Click again for ${state.nextStep}.`, true);
      return;
    }
    if (t === "stickers") {
      remember();
      state.marks.push({ type: "sticker", kind: state.sticker, x: p.x, y: p.y, size });
      say("Sticker added. The color button picks another one.", true);
      return;
    }
    if (t === "eraser") {
      const m = markAt(p);
      if (m) {
        remember();
        state.marks.splice(state.marks.indexOf(m), 1);
        say("Removed. Ctrl+Z brings it back.", true);
      } else say("Click right on a mark to remove it.");
      return;
    }
    if (t === "select") {
      const m = markAt(p);
      state.picked = m;
      if (m) {
        remember();
        state.drag = { kind: "moveMark", last: p, moved: false };
        say("Picked. Drag it to move it, click a color to recolor it, or press Delete.");
      } else say("Click a mark to pick it.");
      return;
    }
    const base = { color: t === "marker" ? state.highlight : color, size };
    if (t === "pen" || t === "marker") state.draft = { type: t, ...base, points: [[p.x, p.y]] };
    else if (t === "line" || t === "arrow") state.draft = { type: t, ...base, a: [p.x, p.y], b: [p.x, p.y] };
    else state.draft = { type: t, ...base, x: p.x, y: p.y, w: 0, h: 0, ox: p.x, oy: p.y };
    state.drag = { kind: "draw", shift: e.shiftKey };
  }

  const snap45 = (a, p) => {
    const dx = p.x - a[0];
    const dy = p.y - a[1];
    const angle = Math.round(Math.atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
    const len = Math.hypot(dx, dy);
    return [a[0] + Math.cos(angle) * len, a[1] + Math.sin(angle) * len];
  };
  const keepIn = (p, a) => ({ x: clamp(p.x, a.x, a.x + a.w), y: clamp(p.y, a.y, a.y + a.h) });

  root.addEventListener("pointermove", (e) => {
    const p = pointAt(e);
    const d = state.drag;
    if (!d) {
      if (state.mode === "idle") {
        const hover = panelAt(p);
        if (hover !== state.hover) {
          state.hover = hover;
          draw();
        }
      }
      setCursor(p);
      return;
    }
    const a = state.area;
    if (d.kind === "new") {
      if (Math.hypot(p.x - d.x0, p.y - d.y0) > 4 / scale) d.moved = true;
      if (d.moved) {
        state.hover = null;
        state.area = norm(d.x0, d.y0, p.x, p.y);
        showLoupe(p);
      }
    } else if (d.kind === "resize") {
      const s = d.start;
      let [l, t, r, b] = [s.x, s.y, s.x + s.w, s.y + s.h];
      if (d.handle.includes("w")) l = p.x;
      if (d.handle.includes("e")) r = p.x;
      if (d.handle.includes("n")) t = p.y;
      if (d.handle.includes("s")) b = p.y;
      state.area = norm(l, t, r, b);
      showLoupe(p);
    } else if (d.kind === "move") {
      const s = d.start;
      state.area = { ...s, x: clamp(s.x + p.x - d.x0, 0, W - s.w), y: clamp(s.y + p.y - d.y0, 0, H - s.h) };
    } else if (d.kind === "grab") {
      state.grabBox = norm(d.x0, d.y0, p.x, p.y);
    } else if (d.kind === "moveMark" && state.picked) {
      moveMark(state.picked, p.x - d.last.x, p.y - d.last.y);
      d.last = p;
      d.moved = true;
    } else if (d.kind === "draw" && state.draft) {
      const m = state.draft;
      const q = keepIn(p, a);
      const shift = e.shiftKey;
      if (m.type === "pen") m.points.push([q.x, q.y]);
      else if (m.type === "marker") {
        if (shift) m.points = [m.points[0], [q.x, m.points[0][1]]];
        else m.points.push([q.x, q.y]);
      } else if (m.type === "line" || m.type === "arrow") m.b = shift ? snap45(m.a, q) : [q.x, q.y];
      else {
        let w = q.x - m.ox;
        let h = q.y - m.oy;
        if (shift && (m.type === "rect" || m.type === "ellipse")) {
          const side = Math.max(Math.abs(w), Math.abs(h));
          w = Math.sign(w || 1) * side;
          h = Math.sign(h || 1) * side;
        }
        Object.assign(m, norm(m.ox, m.oy, m.ox + w, m.oy + h));
      }
    }
    draw();
  });

  const endDrag = (e) => {
    const d = state.drag;
    if (!d) return;
    state.drag = null;
    ui.loupe.hidden = true;
    const p = pointAt(e);
    if (d.kind === "new") {
      if (!d.moved || !state.area || state.area.w < 6 || state.area.h < 6) {
        const panel = panelAt(p);
        if (panel) {
          state.area = { x: panel.x, y: panel.y, w: panel.w, h: panel.h };
          say(`Picked the ${panel.name === "QRARG Projects page" ? "whole page" : `“${panel.name}” panel`} with one click. Now pick a tool.`, true);
        } else state.area = null;
      } else say(`Area picked: ${Math.round(state.area.w)} × ${Math.round(state.area.h)} pixels. Pick a tool, or copy and save from the bar under it.`, true);
      state.mode = state.area ? "selected" : "idle";
      state.hover = null;
    } else if (d.kind === "resize" || d.kind === "move") {
      say(`Area: ${Math.round(state.area.w)} × ${Math.round(state.area.h)} pixels.`);
    } else if (d.kind === "grab") {
      const box = state.grabBox;
      state.grabBox = null;
      state.grabbing = false;
      if (box && box.w > 4 && box.h > 4) copyText(box);
      else say("Drag a box over some words to copy them.");
    } else if (d.kind === "moveMark") {
      if (!d.moved) state.history.pop();
    } else if (d.kind === "draw" && state.draft) {
      const m = state.draft;
      state.draft = null;
      const b = bounds(m);
      const tiny = m.type === "pen" || m.type === "marker" ? m.points.length < 2 : b.w < 3 && b.h < 3;
      if (!tiny) {
        delete m.ox;
        delete m.oy;
        remember();
        state.marks.push(m);
        if (m.type === "blur") say("Blurred. What's under it can't be read in the saved picture.", true);
        else if (m.type === "redact") say("Redacted. The pixels under the box are gone from the saved picture.", true);
      }
    }
    showNow();
    setCursor(p);
    draw();
  };
  root.addEventListener("pointerup", endDrag);
  root.addEventListener("pointercancel", endDrag);
  root.addEventListener("pointerleave", () => {
    if (!state.drag && state.hover) {
      state.hover = null;
      draw();
    }
  });
  root.addEventListener("dblclick", (e) => e.preventDefault());

  // The mouse wheel over the area changes the size of the tool in hand, as in the app.
  let noteTimer = 0;
  const note = (text) => {
    ui.note.textContent = text;
    ui.note.hidden = false;
    const a = state.area && css(state.area);
    if (a) place(ui.note, clamp(a.x, 4, root.clientWidth - ui.note.offsetWidth - 4), a.y - 8 * UI * scale - ui.note.offsetHeight >= 4 ? a.y - 8 * UI * scale - ui.note.offsetHeight : a.b + 8 * UI * scale);
    clearTimeout(noteTimer);
    noteTimer = setTimeout(() => (ui.note.hidden = true), 900);
  };
  root.addEventListener(
    "wheel",
    (e) => {
      const t = state.tool;
      if (!t || !TOOLS[t].range || !state.area || state.mode !== "selected") return;
      const p = pointAt(e);
      if (!inside(p, state.area)) return;
      e.preventDefault();
      const [min, max, step] = TOOLS[t].range;
      state.sizes[t] = clamp(state.sizes[t] + (e.deltaY < 0 ? step : -step), min, max);
      ui.options.dataset.key = "";
      note(`${TOOLS[t].name} size ${state.sizes[t]}`);
      draw();
    },
    { passive: false },
  );

  // ---- Keys (while the demo has the keyboard) ----
  root.addEventListener("keydown", (e) => {
    if (e.target.closest?.(".q-text") || e.target.closest?.(".q-card")) return;
    const key = e.key;
    const ctrl = e.ctrlKey || e.metaKey;
    const lower = key.toLowerCase();
    let handled = true;
    if (state.mode === "live") {
      if (key === "Enter") finishLive();
      else if (key === "Escape") stopLive("Stopped. The area is back as it was.");
      else handled = false;
    } else if (ctrl && lower === "z") undo();
    else if (ctrl && lower === "c") (e.shiftKey ? copyText(state.area) : copyArea());
    else if (ctrl && lower === "s") (state.area ? toggleCard("save") : say("Pick an area first."));
    else if (ctrl && lower === "p") printArea();
    else if (key === "Enter") {
      if (!state.area) {
        state.area = { x: 0, y: 0, w: W, h: H };
        state.mode = "selected";
        state.hover = null;
        say("The whole screen is picked. Press Enter again to save it.", true);
        showNow();
        draw();
      } else saveArea(false);
    } else if (key === "Escape") stepBack();
    else if (key === "ArrowDown") startLive();
    else if (key === "ArrowUp" || key === "ArrowLeft" || key === "ArrowRight") say("This page only scrolls down. Press ↓ for a scrolling capture.");
    else if ((key === "Delete" || key === "Backspace") && state.picked) {
      remember();
      state.marks.splice(state.marks.indexOf(state.picked), 1);
      state.picked = null;
      say("Removed. Ctrl+Z brings it back.", true);
      draw();
    } else if (!ctrl && !e.altKey && key.length === 1 && KEYS[key.toUpperCase()]) {
      if (!state.area) ensureArea();
      const id = KEYS[key.toUpperCase()];
      setTool(state.tool === id ? null : id);
    } else handled = false;
    if (handled) e.preventDefault();
  });

  // ---- Copy, save, print, share ----
  const compose = (shrink = 1) => {
    const a = state.area;
    const out = document.createElement("canvas");
    out.width = Math.max(1, Math.round(a.w * shrink));
    out.height = Math.max(1, Math.round(a.h * shrink));
    const c = out.getContext("2d");
    c.scale(shrink, shrink);
    c.translate(-a.x, -a.y);
    c.drawImage(page, 0, 0, W, H);
    for (const m of state.marks) paintMark(c, m, page);
    return out;
  };
  const toBlob = (cv, type = "image/png", quality) => new Promise((resolve) => cv.toBlob(resolve, type, quality));
  const copyBlob = async (blobPromise) => {
    if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined") throw new Error("no clipboard");
    await navigator.clipboard.write([new ClipboardItem({ "image/png": blobPromise })]);
  };
  async function copyArea() {
    if (!state.area) return say("Pick an area first.");
    commitText();
    const cv = compose();
    try {
      await copyBlob(toBlob(cv));
      say(`Copied, ${cv.width} × ${cv.height} pixels. Paste it anywhere with Ctrl+V.`, true);
    } catch {
      window.QShotLightbox?.open({ src: cv.toDataURL(), caption: "Your browser didn't let the page copy a picture. Right-click it to copy it, or save it.", download: `QShot ${stamp()}.png` });
    }
  }
  const pdfFrom = async (cv) => {
    const jpeg = await toBlob(cv, "image/jpeg", 0.92);
    const bytes = new Uint8Array(await jpeg.arrayBuffer());
    const enc = new TextEncoder();
    const parts = [];
    const offsets = [];
    let length = 0;
    const push = (data) => {
      const b = typeof data === "string" ? enc.encode(data) : data;
      parts.push(b);
      length += b.length;
    };
    const pw = (cv.width * 0.75).toFixed(2);
    const ph = (cv.height * 0.75).toFixed(2);
    const object = (n, body) => {
      offsets[n] = length;
      push(`${n} 0 obj\n`);
      body();
      push("\nendobj\n");
    };
    const content = `q ${pw} 0 0 ${ph} 0 0 cm /Im0 Do Q`;
    push("%PDF-1.4\n");
    object(1, () => push("<< /Type /Catalog /Pages 2 0 R >>"));
    object(2, () => push("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));
    object(3, () => push(`<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${pw} ${ph}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>`));
    object(4, () => {
      push(`<< /Type /XObject /Subtype /Image /Width ${cv.width} /Height ${cv.height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${bytes.length} >>\nstream\n`);
      push(bytes);
      push("\nendstream");
    });
    object(5, () => push(`<< /Length ${content.length} >>\nstream\n${content}\nendstream`));
    const xref = length;
    push(`xref\n0 6\n0000000000 65535 f \n${[1, 2, 3, 4, 5].map((n) => `${String(offsets[n]).padStart(10, "0")} 00000 n \n`).join("")}`);
    push(`trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`);
    return new Blob(parts, { type: "application/pdf" });
  };
  const FORMATS = { png: ["image/png", ".png", "PNG picture"], jpeg: ["image/jpeg", ".jpg", "JPEG picture"], pdf: ["application/pdf", ".pdf", "PDF document"] };
  const download = (blob, name) => {
    const url = URL.createObjectURL(blob);
    const link = make("a");
    link.href = url;
    link.download = name;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 4000);
  };
  async function saveArea(ask) {
    if (!state.area) return say("Pick an area first.");
    commitText();
    const cv = compose(state.shrink);
    const [type, ext, label] = FORMATS[state.format];
    const blob = state.format === "pdf" ? await pdfFrom(cv) : state.format === "jpeg" ? await toBlob(cv, type, 0.92) : await toBlob(cv);
    const name = `QShot ${stamp()}${ext}`;
    if (ask && window.showSaveFilePicker) {
      try {
        const handle = await window.showSaveFilePicker({ suggestedName: name, types: [{ description: label, accept: { [type]: [ext] } }] });
        const file = await handle.createWritable();
        await file.write(blob);
        await file.close();
        say(`Saved ${handle.name}, ${cv.width} × ${cv.height} pixels.`, true);
      } catch (err) {
        if (err?.name !== "AbortError") say("That folder couldn't be used. Try Quick save.");
      }
    } else {
      download(blob, name);
      say(`Saved “${name}” to your downloads, ${cv.width} × ${cv.height} pixels.`, true);
    }
    state.card = null;
    draw();
  }
  const printCanvas = (cv) => {
    const frame = make("iframe");
    frame.setAttribute("aria-hidden", "true");
    frame.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0";
    frame.srcdoc = `<!doctype html><title>QShot</title><style>@page{margin:12mm}html,body{margin:0}img{display:block;max-width:100%;margin:auto}</style><img src="${cv.toDataURL()}" alt="">`;
    frame.addEventListener("load", () => {
      const go = () => {
        frame.contentWindow.focus();
        frame.contentWindow.print();
        setTimeout(() => frame.remove(), 1500);
      };
      const img = frame.contentDocument.querySelector("img");
      if (img.complete) go();
      else img.addEventListener("load", go, { once: true });
    });
    document.body.append(frame);
  };
  function printArea() {
    if (!state.area) return say("Pick an area first.");
    commitText();
    printCanvas(compose());
    say("Printing: your browser's print box shows the picture.", true);
  }
  async function shareArea() {
    if (!state.area) return say("Pick an area first.");
    commitText();
    const cv = compose();
    const blob = await toBlob(cv);
    const file = new File([blob], `QShot ${stamp()}.png`, { type: "image/png" });
    if (navigator.canShare?.({ files: [file] })) {
      try {
        await navigator.share({ files: [file], title: "Screenshot from QShot" });
        say("Shared.", true);
        return;
      } catch (err) {
        if (err?.name === "AbortError") return;
      }
    }
    try {
      await copyBlob(Promise.resolve(blob));
      say("Copied. Paste it into WhatsApp, Messenger, or any app or website you share with.", true);
    } catch {
      say("Sharing isn't available in this browser. Save the picture and send it.");
    }
  }
  async function copyText(box) {
    if (!box) return say("Pick an area first.");
    const found = WORDS.filter((w) => overlap(w, box) > 0.3 * Math.min(w.w * w.h, box.w * box.h) || overlap(w, box) > 0.5 * w.w * w.h).sort((a, b) => a.y - b.y || a.x - b.x);
    if (!found.length) return say("No words there. Drag over some text on the page.");
    const text = found.map((w) => w.text).join("\n");
    try {
      await navigator.clipboard.writeText(text);
      say(`Copied the text: “${text.length > 90 ? `${text.slice(0, 88)}…` : text}”`, true);
    } catch {
      say(`The words are: “${text}”. Your browser didn't let the page copy them.`);
    }
    draw();
  }

  // ---- Scrolling capture ----
  function startLive() {
    if (!state.area) return say("Pick an area first, then press ↓.");
    commitText();
    const a = state.area;
    const x0 = Math.max(a.x, LONG.x);
    const x1 = Math.min(a.x + a.w, LONG.x + LONG.w);
    const max = LONG.h - (a.y + a.h - LONG.y);
    if (a.h < 120) return say("Make the area taller to scroll-capture it.");
    if (x1 - x0 < 40 || max <= 0) return say("That part of the page doesn't scroll. Pick an area over the projects.");
    state.card = null;
    state.picked = null;
    state.pausedTool = state.tool;
    state.tool = null;
    state.live = { scroll: 0, max, speed: 0, start: null, stop: null, ready: false, last: 0, ended: false };
    state.mode = "live";
    showNow();
    say("Starting…");
    draw();
    loadLong().then(() => {
      if (state.mode !== "live") return;
      state.live.ready = true;
      say("Scrolling… the preview fills in beside the area. Press Enter or Done when you have enough.");
      requestAnimationFrame(tick);
    });
  }
  function tick(now) {
    const L = state.live;
    if (state.mode !== "live" || !L) return;
    const dt = L.last ? Math.min(0.05, (now - L.last) / 1000) : 0;
    L.last = now;
    L.speed = Math.min(950, L.speed + dt * 1400);
    L.scroll = Math.min(L.max, L.scroll + L.speed * dt);
    if (L.scroll >= L.max && !L.ended) {
      L.ended = true;
      say("The end of the page. Press Enter or Done to finish.", true);
    }
    draw();
    drawPreview();
    if (!L.ended) requestAnimationFrame(tick);
  }
  function drawLive(a) {
    const L = state.live;
    if (!L?.ready) return;
    const top = Math.max(a.y, LONG.y);
    const x0 = Math.max(a.x, LONG.x);
    const x1 = Math.min(a.x + a.w, LONG.x + LONG.w);
    const rows = a.y + a.h - top;
    if (x1 <= x0 || rows <= 0) return;
    ctx.drawImage(long, x0 - LONG.x, top - LONG.y + L.scroll, x1 - x0, rows, x0, top, x1 - x0, rows);
  }
  // The stitched picture so far, from the area's first view down to what's under it now.
  const stitchSpan = () => {
    const a = state.area;
    const L = state.live;
    const first = Math.max(a.y, LONG.y) - LONG.y;
    const end = Math.min(LONG.h, a.y + a.h - LONG.y + L.scroll);
    return { a, L, first, end, header: Math.max(0, LONG.y - a.y), x0: Math.max(a.x, LONG.x), x1: Math.min(a.x + a.w, LONG.x + LONG.w) };
  };
  const previewCanvas = ui.preview.querySelector("canvas");
  function drawPreview() {
    const { a, L, first, end, header, x0, x1 } = stitchSpan();
    const cw = Math.round(previewCanvas.clientWidth * ratio);
    const ch = Math.round(previewCanvas.clientHeight * ratio);
    if (!cw || !ch) return;
    if (previewCanvas.width !== cw || previewCanvas.height !== ch) {
      previewCanvas.width = cw;
      previewCanvas.height = ch;
    }
    const c = previewCanvas.getContext("2d");
    const k = cw / a.w;
    const total = header + (end - first);
    const lift = Math.max(0, total * k - ch);
    c.setTransform(1, 0, 0, 1, 0, 0);
    c.clearRect(0, 0, cw, ch);
    c.setTransform(k, 0, 0, k, 0, -lift);
    c.fillStyle = PAGE_BG;
    c.fillRect(0, 0, a.w, total);
    if (header) c.drawImage(page, a.x, a.y, a.w, header, 0, 0, a.w, header);
    c.drawImage(long, x0 - LONG.x, first, x1 - x0, end - first, x0 - a.x, header, x1 - x0, end - first);
    const line = (row, color) => {
      c.fillStyle = color;
      c.fillRect(0, header + row - first - 2 / k, a.w, 4 / k);
    };
    if (L.start != null) line(L.start, "#3ccf7a");
    if (L.stop != null) line(L.stop, "#f2737a");
  }
  function markLive(which) {
    const L = state.live;
    if (!L?.ready) return;
    const a = state.area;
    if (which === "start") {
      L.start = Math.max(0, a.y - LONG.y) + L.scroll;
      if (L.stop != null && L.stop <= L.start) L.stop = null;
      say("Start mark placed: the picture begins at the top of the area now.", true);
    } else {
      L.stop = Math.min(LONG.h, a.y + a.h - LONG.y + L.scroll);
      if (L.start != null && L.stop <= L.start) L.start = null;
      say("Stop mark placed: the picture ends at the bottom of the area now. Press Done.", true);
    }
    drawPreview();
  }
  function stopLive(message) {
    if (state.mode !== "live") return;
    state.mode = "selected";
    state.live = null;
    state.tool = state.pausedTool || null;
    say(message);
    showNow();
    draw();
  }
  function finishLive() {
    const L = state.live;
    if (!L?.ready) return;
    const { a, first, end, header, x0, x1 } = stitchSpan();
    const from = L.start ?? first;
    const to = Math.max(from + 1, L.stop ?? end);
    const head = L.start == null ? header : 0;
    const out = document.createElement("canvas");
    out.width = Math.round(a.w);
    out.height = Math.round(head + (to - from));
    const c = out.getContext("2d");
    c.fillStyle = PAGE_BG;
    c.fillRect(0, 0, out.width, out.height);
    if (head) c.drawImage(page, a.x, a.y, a.w, head, 0, 0, a.w, head);
    c.drawImage(long, x0 - LONG.x, from, x1 - x0, to - from, x0 - a.x, head, x1 - x0, to - from);
    // What was drawn stays where it was on the first screen.
    if (L.start == null && state.marks.length) {
      const under = document.createElement("canvas");
      under.width = out.width;
      under.height = out.height;
      under.getContext("2d").drawImage(out, 0, 0);
      c.save();
      c.translate(-a.x, -a.y);
      for (const m of state.marks) paintMark(c, m, under, a.x, a.y);
      c.restore();
    }
    stopLive(`Done: a long screenshot of ${out.width} × ${out.height} pixels.`);
    statusLine.classList.add("ok");
    const name = `QShot ${stamp()} long.png`;
    toBlob(out).then((blob) => {
      const url = URL.createObjectURL(blob);
      window.QShotLightbox?.open({
        src: url,
        caption: `Your long screenshot: ${out.width} × ${out.height} pixels, stitched from QRARG's Projects page.`,
        download: name,
        copy: () => copyBlob(Promise.resolve(blob)),
        tall: out.height > out.width * 1.4,
        onClose: () => URL.revokeObjectURL(url),
      });
    });
  }

  // ---- Start ----
  function layout() {
    const r = root.getBoundingClientRect();
    if (!r.width) return;
    scale = r.width / W;
    ratio = Math.min(devicePixelRatio || 1, 2);
    canvas.width = Math.round(r.width * ratio);
    canvas.height = Math.round(r.height * ratio);
    root.style.setProperty("--u", Math.max(0.5, UI * scale).toFixed(3));
    ui.options.dataset.key = "";
    draw();
  }
  new ResizeObserver(layout).observe(root);
  page.addEventListener("load", layout);
  if (page.complete) layout();
  new IntersectionObserver(([entry], observer) => {
    if (entry.isIntersecting) {
      loadLong();
      observer.disconnect();
    }
  }, { rootMargin: "600px" }).observe(root);
  resetButton?.addEventListener("click", () => {
    if (state.mode === "live") stopLive();
    clearArea("Started over. Drag over the page to pick an area.");
    root.focus({ preventScroll: true });
  });
  showNow();
})();
