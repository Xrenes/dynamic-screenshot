// The hero: capture frames (white with red handles, like QShot's) drifting through depth above a floor of pixels,
// and the layered picture, which tilts with the mouse and puts its three layers together when pointed at.
(() => {
  "use strict";

  const hero = document.querySelector(".hero");
  const canvas = document.querySelector(".hero-field");
  const layers = document.querySelector("[data-layers]");
  if (!hero) return;
  const still = matchMedia("(prefers-reduced-motion: reduce)");

  // ---- Pointer, eased: both the field and the picture lean toward it ----
  const pointer = { x: 0, y: 0, ex: 0, ey: 0 };
  hero.addEventListener("pointermove", (e) => {
    const r = hero.getBoundingClientRect();
    pointer.x = ((e.clientX - r.left) / r.width) * 2 - 1;
    pointer.y = ((e.clientY - r.top) / r.height) * 2 - 1;
  });
  hero.addEventListener("pointerleave", () => {
    pointer.x = 0;
    pointer.y = 0;
  });

  // ---- The field ----
  const ctx = canvas?.getContext("2d");
  const FOCAL = 760;
  const NEAR = 260;
  const FAR = 3400;
  const frames = [];
  let width = 0;
  let height = 0;
  let ratio = 1;

  const random = (a, b) => a + Math.random() * (b - a);
  // Frames gather on the right, behind the picture, and stay sparse behind the headline.
  const spawn = (z) => {
    const tall = Math.random() < 0.34;
    const w = random(170, 440);
    return {
      x: Math.random() < 0.72 ? random(-150, 1700) : random(-1500, -200),
      y: random(-760, 620),
      z: z ?? FAR,
      w,
      h: tall ? w * random(1.7, 2.8) : w * random(0.52, 0.78),
      turn: random(-0.7, 0.7),
      spin: random(-0.045, 0.045),
      seams: tall ? Math.floor(random(1, 4)) : 0,
    };
  };
  for (let i = 0; i < 18; i++) frames.push(spawn(random(NEAR + 200, FAR)));

  const resize = () => {
    if (!canvas) return;
    ratio = Math.min(devicePixelRatio || 1, 2);
    width = canvas.clientWidth;
    height = canvas.clientHeight;
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
  };

  const project = (x, y, z, cam) => {
    const k = FOCAL / z;
    return [width * 0.6 + (x - cam.x) * k, height * 0.46 + (y - cam.y) * k, k];
  };

  const depthFade = (z) => Math.min(1, (z - NEAR) / 500) * Math.min(1, (FAR - z) / 900);

  const drawFloor = (cam, time) => {
    const step = 150;
    const shift = (time * 46) % step;
    for (let z = FAR; z > NEAR; z -= step) {
      const zz = z - shift;
      if (zz <= NEAR) continue;
      const fade = depthFade(zz) * 0.55;
      for (let x = -3300; x <= 3300; x += step) {
        const [sx, sy, k] = project(x, 640, zz, cam);
        if (sx < -4 || sx > width + 4 || sy > height + 4) continue;
        const size = Math.max(0.7, 2.6 * k);
        ctx.fillStyle = `rgba(255,255,255,${(fade * (0.35 + 0.3 * k)).toFixed(3)})`;
        ctx.fillRect(sx - size / 2, sy - size / 2, size, size);
      }
    }
  };

  const drawFrame = (f, cam) => {
    const cos = Math.cos(f.turn);
    const sin = Math.sin(f.turn);
    const corner = (u, v) => project(f.x + u * cos, f.y + v, f.z + u * sin, cam);
    const hw = f.w / 2;
    const hh = f.h / 2;
    const pts = [corner(-hw, -hh), corner(hw, -hh), corner(hw, hh), corner(-hw, hh)];
    const cx = (pts[0][0] + pts[2][0]) / 2;
    let alpha = depthFade(f.z);
    if (cx < width * 0.46) alpha *= 0.32; // quiet behind the headline
    if (alpha <= 0.01) return;

    ctx.beginPath();
    pts.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y)));
    ctx.closePath();
    ctx.fillStyle = `rgba(255,255,255,${(alpha * 0.025).toFixed(3)})`;
    ctx.fill();
    ctx.lineWidth = Math.max(0.6, 1.6 * pts[0][2]);
    ctx.strokeStyle = `rgba(255,255,255,${(alpha * 0.5).toFixed(3)})`;
    ctx.stroke();

    // A tall frame is a long screenshot: faint seams where its parts were stitched.
    for (let s = 1; s <= f.seams; s++) {
      const v = -hh + (f.h * s) / (f.seams + 1);
      const a = corner(-hw, v);
      const b = corner(hw, v);
      ctx.beginPath();
      ctx.moveTo(a[0], a[1]);
      ctx.lineTo(b[0], b[1]);
      ctx.setLineDash([4, 6]);
      ctx.strokeStyle = `rgba(255,255,255,${(alpha * 0.16).toFixed(3)})`;
      ctx.stroke();
      ctx.setLineDash([]);
    }

    // Red handles at the corners and the middle of each side.
    const handles = [
      pts[0], pts[1], pts[2], pts[3],
      corner(0, -hh), corner(hw, 0), corner(0, hh), corner(-hw, 0),
    ];
    for (const [x, y, k] of handles) {
      const r = Math.max(1.1, 5.2 * k);
      ctx.beginPath();
      ctx.arc(x, y, r + Math.max(0.6, 1.4 * k), 0, Math.PI * 2);
      ctx.fillStyle = `rgba(255,255,255,${(alpha * 0.75).toFixed(3)})`;
      ctx.fill();
      ctx.beginPath();
      ctx.arc(x, y, r, 0, Math.PI * 2);
      ctx.fillStyle = `rgba(179,36,43,${Math.min(1, alpha * 1.1).toFixed(3)})`;
      ctx.fill();
    }
  };

  let last = 0;
  let time = 0;
  const render = (dt) => {
    if (!ctx || !width) return;
    time += dt;
    pointer.ex += (pointer.x - pointer.ex) * Math.min(1, dt * 2.6);
    pointer.ey += (pointer.y - pointer.ey) * Math.min(1, dt * 2.6);
    const cam = { x: pointer.ex * 110, y: pointer.ey * 70 };
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    ctx.clearRect(0, 0, width, height);
    drawFloor(cam, time);
    for (const f of frames) {
      f.z -= dt * 85;
      f.turn += dt * f.spin;
      if (f.z < NEAR) Object.assign(f, spawn());
    }
    frames.sort((a, b) => b.z - a.z);
    for (const f of frames) drawFrame(f, cam);
  };

  // ---- The layered picture ----
  const tilt = layers?.querySelector(".layers-tilt");
  const lean = () => {
    if (!tilt) return;
    tilt.style.transform = `rotateY(${(pointer.ex * 7).toFixed(2)}deg) rotateX(${(-pointer.ey * 5).toFixed(2)}deg)`;
  };
  if (layers) {
    layers.addEventListener("pointerenter", (e) => e.pointerType === "mouse" && layers.classList.add("together"));
    layers.addEventListener("pointerleave", (e) => e.pointerType === "mouse" && layers.classList.remove("together"));
    layers.addEventListener("pointerup", (e) => e.pointerType !== "mouse" && layers.classList.toggle("together"));
    layers.addEventListener("keydown", (e) => {
      if (e.key === "Enter" || e.key === " ") {
        e.preventDefault();
        layers.classList.toggle("together");
      }
    });
    // The page-load moment: the finished picture first, then it comes apart into what it's made of.
    const apart = () => setTimeout(() => layers.matches(":hover") || layers.classList.remove("together"), still.matches ? 0 : 700);
    const img = layers.querySelector(".sheet-page img");
    if (img?.complete) apart();
    else img?.addEventListener("load", apart, { once: true });
    img?.addEventListener("error", apart, { once: true });
  }

  // ---- Run only while the hero is on screen ----
  let visible = true;
  let frame = 0;
  const loop = (now) => {
    const dt = last ? Math.min(0.05, (now - last) / 1000) : 0.016;
    last = now;
    render(dt);
    lean();
    frame = visible && !document.hidden && !still.matches ? requestAnimationFrame(loop) : 0;
  };
  const start = () => {
    if (!frame && visible && !document.hidden && !still.matches) {
      last = 0;
      frame = requestAnimationFrame(loop);
    }
  };
  if (canvas) {
    resize();
    new ResizeObserver(() => {
      resize();
      render(0);
    }).observe(canvas);
  }
  new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting;
    start();
  }).observe(hero);
  document.addEventListener("visibilitychange", start);
  still.addEventListener?.("change", () => (still.matches ? render(0) : start()));
  render(0.016);
  start();
})();
