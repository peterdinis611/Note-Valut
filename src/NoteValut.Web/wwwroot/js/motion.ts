import { animate, createTimeline, remove, set, stagger } from "animejs";

const seen = new WeakSet<Element>();
let scanning = false;
let bootClosing = false;

type MotionTargets = Element | NodeList | Element[] | Array<Element | null | undefined> | null | undefined;
type PlayParams = Record<string, unknown> & {
  onComplete?: (self?: unknown) => void;
};

function reduced() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

function list(targets: MotionTargets): Element[] {
  if (!targets) return [];
  if (targets instanceof Element) return [targets];
  return [...targets].filter((item): item is Element => Boolean(item));
}

function release(targets: MotionTargets) {
  list(targets).forEach((el) => {
    ["opacity", "transform", "translate", "rotate", "scale"].forEach((prop) => {
      (el as HTMLElement).style.removeProperty(prop);
    });
  });
}

function once(el: Element | null) {
  if (!el || seen.has(el)) return false;
  seen.add(el);
  return true;
}

function play(targets: MotionTargets, params: PlayParams) {
  const nodes = list(targets);
  if (!nodes.length) return null;
  if (reduced()) {
    release(nodes);
    return null;
  }
  return animate(nodes, {
    ease: "outCubic",
    ...params,
    onComplete: (self: unknown) => {
      if (typeof params.onComplete === "function") params.onComplete(self);
      release(nodes);
    }
  } as Parameters<typeof animate>[1]);
}

function bootOut(done?: () => void) {
  const finish = typeof done === "function" ? done : () => {};
  const boot = document.getElementById("nv-boot");
  if (!boot || reduced() || bootClosing) {
    finish();
    return;
  }
  bootClosing = true;
  animate(boot, {
    opacity: [1, 0],
    duration: 280,
    ease: "outCubic",
    onComplete: () => {
      boot.style.removeProperty("opacity");
      finish();
    }
  });
}

function revealSection(el: Element) {
  if (!el || el.classList.contains("in")) return;
  if (el.classList.contains("nv-land-hero") || reduced()) {
    el.classList.add("in");
    return;
  }
  set(el, { opacity: 0, y: 28 });
  play(el, {
    opacity: [0, 1],
    y: [28, 0],
    duration: 640,
    onComplete: () => el.classList.add("in")
  });
  if (el.id === "capture") {
    const items = el.querySelectorAll(".nv-palette-demo li");
    if (items.length) {
      set(items, { opacity: 0, y: 12 });
      play(items, {
        opacity: [0, 1],
        y: [12, 0],
        duration: 420,
        delay: stagger(50, { start: 80 })
      });
    }
  }
}

function playHero(root: Element) {
  const copy = root.querySelectorAll(".nv-land-hero-copy > *");
  const note = root.querySelector(".nv-sheet-note");
  const today = root.querySelector(".nv-sheet-today");
  const stamp = root.querySelector(".nv-stamp");
  const doodle = root.querySelector(".nv-doodle");
  const mark = root.querySelector(".nv-land-hero h1 span") as HTMLElement | null;
  const checks = root.querySelectorAll(".nv-sheet-today .done i");

  if (reduced()) {
    (root as HTMLElement).dataset.nvHero = "1";
    if (mark) mark.style.setProperty("--nv-mark", "1");
    return;
  }

  set(copy, { opacity: 0, y: 16 });
  if (note) set(note, { opacity: 0, y: -28, rotate: -14 });
  if (today) set(today, { opacity: 0, y: 32, rotate: 10 });
  if (stamp) set(stamp, { opacity: 0, scale: 1.16, rotate: -16 });
  if (doodle) set(doodle, { opacity: 0, y: 8 });
  (root as HTMLElement).dataset.nvHero = "1";

  const tl = createTimeline({
    defaults: { ease: "outCubic" },
    onComplete: () => release([...copy, note, today, stamp, doodle, ...checks])
  });

  if (copy.length) {
    tl.add(copy, { opacity: [0, 1], y: [16, 0], duration: 560, delay: stagger(70) }, 40);
  }
  if (mark) {
    const state = { value: 0 };
    mark.style.setProperty("--nv-mark", "0");
    tl.add(state, {
      value: 1,
      duration: 720,
      ease: "outCubic",
      onUpdate: () => mark.style.setProperty("--nv-mark", String(state.value))
    }, 420);
  }
  if (note) tl.add(note, { opacity: [0, 1], y: [-28, 0], rotate: [-14, -7], duration: 760 }, 160);
  if (today) tl.add(today, { opacity: [0, 1], y: [32, 0], rotate: [10, 4], duration: 800 }, 280);
  if (doodle) tl.add(doodle, { opacity: [0, 1], y: [8, 0], duration: 700 }, 420);
  if (stamp) tl.add(stamp, { opacity: [0, 1], scale: [1.16, 1], rotate: [-16, -8], duration: 620 }, 640);
  if (checks.length) {
    tl.add(checks, { scale: [0.86, 1], duration: 360, ease: "outCubic" }, 980);
  }
}

function land(root: Element | null = document.querySelector(".nv-land")) {
  if (!root) return;
  if (reduced()) {
    root.querySelectorAll("[data-reveal]").forEach((el) => el.classList.add("in"));
    (root as HTMLElement).dataset.nvHero = "1";
    return;
  }
  if (!once(root)) return;
  root.classList.add("is-motion");
  playHero(root);

  const io = new IntersectionObserver((entries) => {
    for (const entry of entries) {
      if (!entry.isIntersecting) continue;
      revealSection(entry.target);
      io.unobserve(entry.target);
    }
  }, { rootMargin: "0px 0px -8% 0px", threshold: 0.12 });

  root.querySelectorAll("[data-reveal]").forEach((el) => io.observe(el));
}

function revealDashboard(home: Element) {
  const nodes = [home.querySelector(".nv-home-date"), home.querySelector(".nv-home-hero h1"), home.querySelector(".nv-home-find"), ...home.querySelectorAll(".nv-widget, .nv-home-card, .nv-home-task, .nv-home-line")];
  release(nodes);
}

function dashboard(home: Element | null = document.querySelector(".nv-home")) {
  if (!home) return;
  if (!once(home)) {
    revealDashboard(home);
    return;
  }
  const date = home.querySelector(".nv-home-date");
  const title = home.querySelector(".nv-home-hero h1");
  const find = home.querySelector(".nv-home-find");
  const widgets = home.querySelectorAll(".nv-widget");
  const cards = home.querySelectorAll(".nv-home-card");
  const rows = home.querySelectorAll(".nv-home-task, .nv-home-line");
  const targets = [date, title, find, ...widgets, ...cards, ...rows];

  if (reduced()) {
    (home as HTMLElement).dataset.nvPlayed = "1";
    revealDashboard(home);
    return;
  }

  set(list(targets), { opacity: 0 });
  (home as HTMLElement).dataset.nvPlayed = "1";

  const settle = () => {
    remove(list(targets));
    release(targets);
    revealDashboard(home);
  };
  home.addEventListener("pointerdown", settle, { once: true, capture: true });
  window.setTimeout(settle, 1400);

  const tl = createTimeline({
    defaults: { ease: "outCubic" },
    onComplete: settle
  });

  if (date) tl.add(date, { opacity: [0, 1], duration: 320 }, 0);
  if (title) tl.add(title, { opacity: [0, 1], y: [12, 0], duration: 520 }, 60);
  if (find) tl.add(find, { opacity: [0, 1], duration: 360 }, 140);
  if (widgets.length) {
    tl.add(widgets, { opacity: [0, 1], y: [14, 0], duration: 520, delay: stagger(70) }, 120);
  }
  if (cards.length) {
    tl.add(cards, {
      opacity: [0, 1],
      y: [16, 0],
      rotate: [-1.4, 0],
      scale: [0.98, 1],
      duration: 520,
      delay: stagger(45)
    }, 200);
  }
  if (rows.length) {
    tl.add(rows, { opacity: [0, 1], x: [-8, 0], duration: 380, delay: stagger(36) }, 280);
  }
}

function notes(page: Element | null = document.querySelector(".nv-notes")) {
  if (!page) return;
  const head = page.querySelector(".nv-notes-head");
  const rows = page.querySelectorAll(".nv-note-item");

  if (once(page)) {
    if (reduced()) {
      (page as HTMLElement).dataset.nvPlayed = "1";
    } else {
      if (head) set(head, { opacity: 0, y: 10 });
      (page as HTMLElement).dataset.nvPlayed = "1";
      if (head) play(head, { opacity: [0, 1], y: [10, 0], duration: 420 });
    }
  }

  if (!rows.length || (page as HTMLElement).dataset.nvRows === "1") return;
  if (reduced()) {
    (page as HTMLElement).dataset.nvRows = "1";
    return;
  }
  set(rows, { opacity: 0, y: 10 });
  (page as HTMLElement).dataset.nvRows = "1";
  play(rows, {
    opacity: [0, 1],
    y: [10, 0],
    duration: 400,
    delay: stagger(34, { start: 40 })
  });
}

function editor(page: Element | null = document.querySelector(".nv-editor")) {
  if (!page || !once(page)) return;
  const sheet = page.querySelector(".nv-editor-sheet");
  const bar = page.querySelector(".nv-editor-bar");
  if (reduced() || !sheet) {
    (page as HTMLElement).dataset.nvPlayed = "1";
    return;
  }
  set([bar, sheet].filter(Boolean), { opacity: 0, y: 8 });
  (page as HTMLElement).dataset.nvPlayed = "1";
  play([bar, sheet].filter(Boolean), {
    opacity: [0, 1],
    y: [8, 0],
    duration: 380,
    delay: stagger(40)
  });
}

function calendar(page: Element | null = document.querySelector(".nv-cal-page")) {
  if (!page || !page.querySelector(".nv-cal-bar") || !once(page)) return;
  if (reduced()) {
    (page as HTMLElement).dataset.nvPlayed = "1";
    return;
  }
  set(page, { opacity: 0, y: 8 });
  (page as HTMLElement).dataset.nvPlayed = "1";
  play(page, { opacity: [0, 1], y: [8, 0], duration: 420 });
}

function page(main: Element) {
  if (!main || main.classList.contains("nv-home") || main.classList.contains("nv-notes")) return;
  if (!once(main)) return;
  if (reduced()) {
    (main as HTMLElement).dataset.nvPlayed = "1";
    return;
  }
  set(main, { opacity: 0, y: 8 });
  (main as HTMLElement).dataset.nvPlayed = "1";
  play(main, { opacity: [0, 1], y: [8, 0], duration: 360 });
}

function palette(node: Element | null = document.querySelector(".nv-palette")) {
  if (!node || !once(node)) return;
  const card = node.querySelector(".nv-palette-card");
  if (reduced() || !card) {
    (node as HTMLElement).dataset.nvPlayed = "1";
    return;
  }
  set(card, { opacity: 0, y: 12, scale: 0.98 });
  (node as HTMLElement).dataset.nvPlayed = "1";
  play(card, { opacity: [0, 1], y: [12, 0], scale: [0.98, 1], duration: 280 });
}

function auth(card: Element | null = document.querySelector(".nv-auth-card")) {
  if (!card || !once(card)) return;
  if (reduced()) {
    (card as HTMLElement).dataset.nvPlayed = "1";
    return;
  }
  set(card, { opacity: 0, y: 12 });
  (card as HTMLElement).dataset.nvPlayed = "1";
  play(card, { opacity: [0, 1], y: [12, 0], duration: 460 });
}

function scan() {
  scanning = false;
  land();
  dashboard();
  notes();
  editor();
  calendar();
  document.querySelectorAll(".nv-main").forEach(page);
  palette();
  auth();
}

function schedule() {
  if (scanning) return;
  scanning = true;
  requestAnimationFrame(scan);
}

function start() {
  document.documentElement.classList.toggle("nv-anime", !reduced());
  scan();
  const observer = new MutationObserver(schedule);
  observer.observe(document.documentElement, { childList: true, subtree: true });
}

let connectedStop: (() => void) | null = null;

function stopConnectedApps() {
  if (typeof connectedStop === "function") connectedStop();
  connectedStop = null;
}

function layoutConnectedApps(root: Element) {
  const stage = root.querySelector(".nv-connected-stage");
  const svg = root.querySelector(".nv-connected-svg");
  const vault = root.querySelector(".nv-connected-mark");
  const slots = [...root.querySelectorAll(".nv-connected-slot")];
  const sockets = [...root.querySelectorAll(".nv-connected-socket")];
  const lines = [...root.querySelectorAll(".nv-connected-line")];
  const pulse = root.querySelector(".nv-connected-pulse");
  const hub = root.querySelector(".nv-connected-hub");
  if (!stage || !svg || !vault || slots.length < 1 || sockets.length !== slots.length || lines.length < slots.length + 1 || !pulse) return null;

  const box = stage.getBoundingClientRect();
  const width = Math.max(1, box.width);
  const height = Math.max(1, box.height);
  svg.setAttribute("viewBox", `0 0 ${width} ${height}`);

  const vaultBox = vault.getBoundingClientRect();
  const startX = vaultBox.right - box.left;
  const startY = vaultBox.top - box.top + vaultBox.height / 2;
  const ends = slots.map((slot, index) => {
    const slotBox = slot.getBoundingClientRect();
    const socketBox = sockets[index].getBoundingClientRect();
    return {
      x: slotBox.left - box.left,
      y: socketBox.top - box.top + socketBox.height / 2
    };
  });
  const mid = ends[Math.min(1, ends.length - 1)];
  const branchX = startX + Math.max(36, (mid.x - startX) * 0.28);
  const bend = Math.max(28, (mid.x - branchX) * 0.22);

  lines[0].setAttribute("d", `M${startX} ${startY} H${branchX}`);
  ends.forEach((end, index) => {
    lines[index + 1].setAttribute(
      "d",
      `M${branchX} ${startY} C${branchX + bend} ${startY} ${end.x - bend} ${end.y} ${end.x} ${end.y}`
    );
  });
  pulse.setAttribute("cx", String(startX));
  pulse.setAttribute("cy", String(startY));
  hub?.setAttribute("cx", String(branchX));
  hub?.setAttribute("cy", String(startY));
  return { startX, endX: mid.x, startY };
}

function connectedApps() {
  stopConnectedApps();
  const root = document.querySelector(".nv-connected");
  if (!root) return;
  const lines = [...root.querySelectorAll(".nv-connected-line")] as SVGGeometryElement[];
  const vault = root.querySelector(".nv-connected-vault");
  const slots = [...root.querySelectorAll(".nv-connected-slot")];
  const pulse = root.querySelector(".nv-connected-pulse");
  const hub = root.querySelector(".nv-connected-hub");
  const copy = [...root.querySelectorAll(".nv-connected-copy")];
  const nodes = [vault, pulse, hub, ...slots, ...copy].filter(Boolean);
  const layout = layoutConnectedApps(root);
  const onResize = () => layoutConnectedApps(root);
  window.addEventListener("resize", onResize);

  if (reduced() || !layout || !vault || !pulse) {
    root.classList.add("is-still");
    connectedStop = () => window.removeEventListener("resize", onResize);
    return;
  }

  root.classList.add("is-playing");
  lines.forEach((line) => {
    const length = line.getTotalLength();
    set(line, { strokeDasharray: length, strokeDashoffset: length });
  });
  set(nodes, { opacity: 0 });
  set(vault, { scale: 0.92 });
  set(slots, { y: 8 });

  const timeline = createTimeline({
    defaults: { ease: "outCubic" },
    onComplete: () => {
      lines.forEach((line) => {
        line.style.removeProperty("stroke-dasharray");
        line.style.removeProperty("stroke-dashoffset");
        line.removeAttribute("stroke-dasharray");
        line.removeAttribute("stroke-dashoffset");
      });
      release([vault, ...slots, ...copy]);
      root.classList.add("is-live");
    }
  });
  timeline
    .add(vault, { opacity: [0, 1], scale: [0.92, 1], duration: 420 })
    .add(lines, { strokeDashoffset: 0, duration: 640, delay: stagger(70) }, 120)
    .add(slots, { opacity: [0, 1], y: [8, 0], duration: 380, delay: stagger(90) }, 280)
    .add(copy, { opacity: [0, 1], y: [6, 0], duration: 360, delay: stagger(70) }, 520)
    .add(pulse, { opacity: [0, 1], duration: 220 }, 760);
  if (hub) timeline.add(hub, { opacity: [0, 1], duration: 220 }, 420);

  const travel = animate(pulse as Element, {
    cx: [layout.startX, layout.endX],
    cy: layout.startY,
    duration: 2800,
    ease: "inOutSine",
    loop: true,
    alternate: true,
    autoplay: false
  });
  const startTravel = window.setTimeout(() => {
    if (root.isConnected) travel.play();
  }, 980);

  connectedStop = () => {
    window.clearTimeout(startTravel);
    window.removeEventListener("resize", onResize);
    timeline.pause();
    travel.pause();
    remove(root.querySelectorAll(".nv-connected-line, .nv-connected-vault, .nv-connected-slot, .nv-connected-pulse, .nv-connected-hub, .nv-connected-copy"));
  };
}

window.noteValutMotion = {
  ready: true,
  bootOut,
  land,
  dashboard,
  notes,
  editor,
  calendar,
  palette,
  auth,
  connectedApps,
  stopConnectedApps,
  scan
};

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", start, { once: true });
} else {
  start();
}
