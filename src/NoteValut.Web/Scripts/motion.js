import { animate, createTimeline, remove, set, stagger } from "animejs";

const seen = new WeakSet();
let scanning = false;
let bootClosing = false;

function reduced() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

function list(targets) {
  if (!targets) return [];
  if (targets instanceof Element) return [targets];
  return [...targets].filter(Boolean);
}

function release(targets) {
  list(targets).forEach((el) => {
    ["opacity", "transform", "translate", "rotate", "scale"].forEach((prop) => {
      el.style.removeProperty(prop);
    });
  });
}

function once(el) {
  if (!el || seen.has(el)) return false;
  seen.add(el);
  return true;
}

function play(targets, params) {
  const nodes = list(targets);
  if (!nodes.length) return null;
  if (reduced()) {
    release(nodes);
    return null;
  }
  return animate(nodes, {
    ease: "outCubic",
    ...params,
    onComplete: (self) => {
      if (typeof params.onComplete === "function") params.onComplete(self);
      release(nodes);
    }
  });
}

function bootOut(done) {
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

function revealSection(el) {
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

function playHero(root) {
  const copy = root.querySelectorAll(".nv-land-hero-copy > *");
  const note = root.querySelector(".nv-sheet-note");
  const today = root.querySelector(".nv-sheet-today");
  const stamp = root.querySelector(".nv-stamp");
  const doodle = root.querySelector(".nv-doodle");
  const mark = root.querySelector(".nv-land-hero h1 span");
  const checks = root.querySelectorAll(".nv-sheet-today .done i");

  if (reduced()) {
    root.classList.add("nv-hero-played");
    if (mark) mark.style.setProperty("--nv-mark", "1");
    return;
  }

  set(copy, { opacity: 0, y: 16 });
  if (note) set(note, { opacity: 0, y: -28, rotate: -14 });
  if (today) set(today, { opacity: 0, y: 32, rotate: 10 });
  if (stamp) set(stamp, { opacity: 0, scale: 1.16, rotate: -16 });
  if (doodle) set(doodle, { opacity: 0, y: 8 });
  root.classList.add("nv-hero-played");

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

function land(root = document.querySelector(".nv-land")) {
  if (!root) return;
  if (reduced()) {
    root.querySelectorAll("[data-reveal]").forEach((el) => el.classList.add("in"));
    root.classList.add("nv-hero-played");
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

function dashboard(home = document.querySelector(".nv-home")) {
  if (!home || !once(home)) return;
  const date = home.querySelector(".nv-home-date");
  const title = home.querySelector(".nv-home-hero h1");
  const find = home.querySelector(".nv-home-find");
  const widgets = home.querySelectorAll(".nv-widget");
  const cards = home.querySelectorAll(".nv-home-card");
  const rows = home.querySelectorAll(".nv-home-task, .nv-home-line");
  const targets = [date, title, find, ...widgets, ...cards, ...rows];

  if (reduced()) {
    home.classList.add("nv-played");
    return;
  }

  set(list(targets), { opacity: 0 });
  home.classList.add("nv-played");

  const settle = () => {
    remove(list(targets));
    release(targets);
  };
  home.addEventListener("pointerdown", settle, { once: true, capture: true });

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

function notes(page = document.querySelector(".nv-notes")) {
  if (!page) return;
  const head = page.querySelector(".nv-notes-head");
  const rows = page.querySelectorAll(".nv-note-row");

  if (once(page)) {
    if (reduced()) {
      page.classList.add("nv-played");
    } else {
      if (head) set(head, { opacity: 0, y: 10 });
      page.classList.add("nv-played");
      if (head) play(head, { opacity: [0, 1], y: [10, 0], duration: 420 });
    }
  }

  if (!rows.length || page.dataset.nvRows === "1") return;
  if (reduced()) {
    page.dataset.nvRows = "1";
    return;
  }
  set(rows, { opacity: 0, y: 10 });
  page.dataset.nvRows = "1";
  play(rows, {
    opacity: [0, 1],
    y: [10, 0],
    duration: 400,
    delay: stagger(34, { start: 40 })
  });
}

function editor(page = document.querySelector(".nv-editor")) {
  if (!page || !once(page)) return;
  const sheet = page.querySelector(".nv-editor-sheet");
  const bar = page.querySelector(".nv-editor-bar");
  if (reduced() || !sheet) {
    page.classList.add("nv-played");
    return;
  }
  set([bar, sheet].filter(Boolean), { opacity: 0, y: 8 });
  page.classList.add("nv-played");
  play([bar, sheet].filter(Boolean), {
    opacity: [0, 1],
    y: [8, 0],
    duration: 380,
    delay: stagger(40)
  });
}

function calendar(page = document.querySelector(".nv-cal-page")) {
  if (!page || !page.querySelector(".nv-cal-bar") || !once(page)) return;
  if (reduced()) {
    page.classList.add("nv-played");
    return;
  }
  set(page, { opacity: 0, y: 8 });
  page.classList.add("nv-played");
  play(page, { opacity: [0, 1], y: [8, 0], duration: 420 });
}

function page(main) {
  if (!main || main.classList.contains("nv-home") || main.classList.contains("nv-notes")) return;
  if (!once(main)) return;
  if (reduced()) {
    main.classList.add("nv-played");
    return;
  }
  set(main, { opacity: 0, y: 8 });
  main.classList.add("nv-played");
  play(main, { opacity: [0, 1], y: [8, 0], duration: 360 });
}

function palette(node = document.querySelector(".nv-palette")) {
  if (!node || !once(node)) return;
  const card = node.querySelector(".nv-palette-card");
  if (reduced() || !card) {
    node.classList.add("nv-played");
    return;
  }
  set(card, { opacity: 0, y: 12, scale: 0.98 });
  node.classList.add("nv-played");
  play(card, { opacity: [0, 1], y: [12, 0], scale: [0.98, 1], duration: 280 });
}

function auth(card = document.querySelector(".nv-auth-card")) {
  if (!card || !once(card)) return;
  const art = card.querySelector(".nv-auth-art");
  if (reduced()) {
    card.classList.add("nv-played");
    return;
  }
  set(card, { opacity: 0, y: 12 });
  card.classList.add("nv-played");
  play(card, { opacity: [0, 1], y: [12, 0], duration: 460 });
  if (art) {
    animate(art, {
      y: [0, -6],
      duration: 2400,
      ease: "inOutSine",
      loop: true,
      alternate: true
    });
  }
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
  scan
};

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", start, { once: true });
} else {
  start();
}
