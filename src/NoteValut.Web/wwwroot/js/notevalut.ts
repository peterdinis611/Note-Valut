import Fuse from "fuse.js";
import { Debouncer } from "@tanstack/pacer";
import { bindCaptureHotkeys, bindDashboardEscape, bindPagerHotkeys, unbindPagerHotkeys } from "./hotkeys";

const waits = new Map<string, { debouncer: Debouncer<() => void>; resolve: (ready: boolean) => void }>();

const loadedScripts = new Map<string, Promise<void>>();

function assetUrl(src: string) {
  const path = src.replace(/^\//, "").split("?")[0];
  const mapped = window.nvAssets?.[path];
  if (!mapped) return src;
  return mapped.startsWith("/") ? mapped : `/${mapped}`;
}

function loadScript(src: string) {
  const resolved = assetUrl(src);
  const existing = loadedScripts.get(resolved);
  if (existing) return existing;
  const pending = new Promise<void>((resolve, reject) => {
    const found = document.querySelector(`script[data-nv-src="${resolved}"]`);
    if (found) {
      resolve();
      return;
    }
    const script = document.createElement("script");
    script.src = resolved;
    script.async = false;
    script.dataset.nvSrc = resolved;
    script.onload = () => resolve();
    script.onerror = () => {
      loadedScripts.delete(resolved);
      script.remove();
      reject(new Error(resolved));
    };
    document.body.appendChild(script);
  });
  loadedScripts.set(resolved, pending);
  return pending;
}

function scrollOffset() {
  const stage = document.querySelector(".nv-stage");
  if (stage instanceof HTMLElement) return stage.scrollTop;
  return window.scrollY;
}

function syncScrollTop() {
  const button = document.querySelector(".nv-jump");
  if (!(button instanceof HTMLElement)) return;
  const overlay = document.querySelector(".nv-palette");
  button.classList.toggle("is-on", scrollOffset() > 96 && !overlay);
}

function escapeConfirm(value: string) {
  return String(value || "").replace(/[&<>"']/g, (char) => ({
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;"
  }[char] || char));
}

const schemaStageKey = "nv-schema-stage-h";
let schemaStageAbort: AbortController | null = null;

function schemaStageBounds(stage: HTMLElement) {
  const canvas = stage.querySelector(".nv-schema-canvas");
  const content = canvas instanceof HTMLElement ? canvas.offsetHeight : 420;
  const min = 280;
  const max = Math.max(content, Math.round(window.innerHeight - 96), 420);
  return { min, max, content };
}

function applySchemaStageHeight(stage: HTMLElement, height: number) {
  const { min, max } = schemaStageBounds(stage);
  const next = Math.min(max, Math.max(min, Math.round(height)));
  stage.style.height = `${next}px`;
  return next;
}

function unbindSchemaStage() {
  schemaStageAbort?.abort();
  schemaStageAbort = null;
}

function bindSchemaStage() {
  unbindSchemaStage();
  const stage = document.querySelector("[data-schema-stage]");
  const handle = document.querySelector("[data-schema-resize]");
  if (!(stage instanceof HTMLElement)) return;

  const board = stage.closest(".nv-schema");
  const expanded = board instanceof HTMLElement && board.classList.contains("is-expanded");
  if (!expanded) {
    let saved = Number.NaN;
    try {
      saved = Number(localStorage.getItem(schemaStageKey));
    } catch {
      saved = Number.NaN;
    }
    const { content, min } = schemaStageBounds(stage);
    const cap = Math.max(min, Math.round(window.innerHeight * 0.68));
    const fallback = Math.min(Math.max(content, 420), cap);
    applySchemaStageHeight(stage, Number.isFinite(saved) && saved >= min ? saved : fallback);
  } else {
    stage.style.height = "";
  }

  schemaStageAbort = new AbortController();
  const { signal } = schemaStageAbort;

  window.addEventListener("keydown", (event) => {
    if (event.key !== "Escape") return;
    const root = document.querySelector(".nv-schema.is-expanded");
    const button = root?.querySelector("[data-schema-expand]");
    if (button instanceof HTMLElement) button.click();
  }, { signal });

  if (!(handle instanceof HTMLElement) || expanded) return;

  handle.addEventListener("pointerdown", (event) => {
    if (event.button !== 0) return;
    event.preventDefault();
    handle.setPointerCapture(event.pointerId);
    const startY = event.clientY;
    const startH = stage.getBoundingClientRect().height;
    const move = (next: PointerEvent) => {
      applySchemaStageHeight(stage, startH + next.clientY - startY);
    };
    const stop = (next: PointerEvent) => {
      handle.releasePointerCapture(next.pointerId);
      handle.removeEventListener("pointermove", move);
      handle.removeEventListener("pointerup", stop);
      handle.removeEventListener("pointercancel", stop);
      try {
        localStorage.setItem(schemaStageKey, String(Math.round(stage.getBoundingClientRect().height)));
      } catch {
        /* ignore quota / private mode */
      }
    };
    handle.addEventListener("pointermove", move);
    handle.addEventListener("pointerup", stop);
    handle.addEventListener("pointercancel", stop);
  }, { signal });
}

const noteValut: NoteValutApi = {
  fuse: null,
  fuseReady: null,
  dashGap: 16,
  async ensureEditor() {
    if (window.noteValutEditor && window.noteValutFiles) return;
    await Promise.all([
      loadScript("/build/editor.js?v=33"),
      loadScript("/build/files.js?v=14"),
    ]);
  },
  async ensureMath() {
    await loadScript("/build/math.js?v=2");
  },
  async ensureFeature(name: string) {
    const scripts: Record<string, string> = {
      calendar: "/build/calendar.js?v=16",
      graph: "/build/graph.js?v=8",
      diagrams: "/build/diagrams.js?v=7",
      widgets: "/build/widgets.js?v=4",
      tasks: "/build/tasks.js?v=4",
      folders: "/build/folders.js?v=3",
      nav: "/build/nav.js?v=3",
      stencil: "/build/template-builder.js?v=2",
      code: "/build/code-editor.js?v=2",
    };
    const src = scripts[name];
    if (!src) throw new Error(name);
    await loadScript(src);
  },
  async mountPageIcons(host: HTMLElement, options: { selected?: string | null; search: string; none: string; empty: string; count: string }, dotnet: DotNetRef) {
    if (!host) return;
    await loadScript("/build/page-icons.js?v=2");
    window.noteValutPageIcons?.mount(host, options, dotnet);
  },
  downloadText(fileName: string, text: string, type = "text/plain") {
    const blob = new Blob([text], { type });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName || "note.md";
    link.click();
    URL.revokeObjectURL(url);
  },
  async downloadUrl(url: string, fileName: string) {
    const response = await fetch(url, { credentials: "same-origin" });
    if (!response.ok) throw new Error(url);
    const blob = await response.blob();
    const href = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = href;
    link.download = fileName;
    link.click();
    URL.revokeObjectURL(href);
  },
  wait(key: string, ms: number) {
    return new Promise<boolean>((resolve) => {
      const previous = waits.get(key);
      previous?.debouncer.cancel();
      previous?.resolve(false);
      const debouncer = new Debouncer(() => {
        waits.delete(key);
        resolve(true);
      }, { wait: ms });
      waits.set(key, { debouncer, resolve });
      debouncer.maybeExecute();
    });
  },
  async orderDatabase(request: unknown) {
    await loadScript("/build/table.js?v=1");
    return window.noteValutTable?.order(request) ?? { ids: [], page: 0, pageCount: 1, total: 0 };
  },
  async ensureFuse() {
    if (this.fuse) return this.fuse;
    this.fuse = Fuse;
    this.fuseReady = Promise.resolve(Fuse);
    return Fuse;
  },
  async setSearchIndex(items) {
    const FuseLib = await this.ensureFuse();
    this.searchIndex = new FuseLib(items || [], {
      keys: [
        { name: "title", weight: 0.72 },
        { name: "body", weight: 0.2 },
        { name: "detail", weight: 0.08 }
      ],
      threshold: 0.35,
      ignoreLocation: true,
      ignoreFieldNorm: true,
      includeScore: true,
      minMatchCharLength: 1
    });
  },
  async fuzzySearch(term, limit = 12) {
    const query = (term || "").trim();
    if (!query || !this.searchIndex) return [];
    return this.searchIndex
      .search(query, { limit: Math.max(limit * 2, 12) })
      .filter((result) => (result.score ?? 0) <= 0.4)
      .slice(0, limit)
      .map((result) => result.item);
  },
  bindSchemaStage() {
    bindSchemaStage();
  },
  unbindSchemaStage() {
    unbindSchemaStage();
  },
  bindCapture(dotNet) {
    window.__nvCaptureRef = dotNet;
    bindCaptureHotkeys(dotNet);
  },
  bindPager(dotNet) {
    bindPagerHotkeys(dotNet);
  },
  unbindPager() {
    unbindPagerHotkeys();
  },
  bindScrollTop() {
    if (window.__nvScrollTop && document.querySelector(".nv-jump")) {
      syncScrollTop();
      return;
    }
    const first = !window.__nvScrollTop;
    window.__nvScrollTop = true;
    document.querySelector(".nv-jump")?.remove();
    const label = window.nvT("common.scrollTop");
    const button = document.createElement("button");
    button.type = "button";
    button.className = "nv-jump";
    button.setAttribute("aria-label", label);
    button.innerHTML = window.noteValutIcons?.svg("chevron-up") || "";
    const caption = document.createElement("span");
    caption.textContent = label;
    button.append(caption);
    button.addEventListener("click", () => this.scrollStageTop());
    document.body.append(button);

    let scroller: HTMLElement | Window = window;
    let frame = 0;
    const attach = () => {
      const stage = document.querySelector(".nv-stage");
      const next: HTMLElement | Window = stage instanceof HTMLElement ? stage : window;
      if (scroller !== next) {
        scroller.removeEventListener("scroll", syncScrollTop);
        scroller = next;
        scroller.addEventListener("scroll", syncScrollTop, { passive: true });
      }
      syncScrollTop();
    };
    const schedule = () => {
      if (frame) return;
      frame = requestAnimationFrame(() => {
        frame = 0;
        attach();
      });
    };
    if (first) {
      window.addEventListener("scroll", syncScrollTop, { passive: true });
      window.addEventListener("resize", schedule);
      new MutationObserver(schedule).observe(document.documentElement, { childList: true, subtree: true });
    }
    attach();
  },
  scrollStageTop() {
    const stage = document.querySelector(".nv-stage");
    const reduce = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const behavior: ScrollBehavior = reduce ? "auto" : "smooth";
    if (stage instanceof HTMLElement) {
      stage.scrollTo({ top: 0, behavior });
      return;
    }
    window.scrollTo({ top: 0, behavior });
  },
  openCapture() {
    if (window.__nvCaptureRef) {
      void window.__nvCaptureRef.invokeMethodAsync("OpenCapture");
    }
  },
  hideBoot() {
    const finish = () => document.documentElement.classList.remove("nv-booting");
    if (window.noteValutMotion && typeof window.noteValutMotion.bootOut === "function") {
      window.noteValutMotion.bootOut(finish);
      return;
    }
    finish();
  },
  isDark() {
    return document.documentElement.classList.contains("dark");
  },
  isSideCollapsed() {
    return localStorage.getItem("nv-side") === "collapsed";
  },
  defaultNavOrder() {
    return ["dashboard", "inbox", "tickets", "calendar", "notes", "graph", "databases", "templates", "tasks", "events", "trips", "diagrams", "widgets", "settings", "logs", "trash"];
  },
  normalizeNavOrder(ids: unknown) {
    const known = this.defaultNavOrder();
    const next: string[] = [];
    if (Array.isArray(ids)) {
      for (const id of ids) {
        if (typeof id === "string" && known.includes(id) && !next.includes(id)) next.push(id);
      }
    }
    for (const id of known) {
      if (!next.includes(id)) next.push(id);
    }
    return next;
  },
  applyNavOrder(ids: string[]) {
    const next = this.normalizeNavOrder(ids);
    next.forEach((id, index) => {
      document.documentElement.style.setProperty(`--nv-nav-${id}`, String(index));
    });
    return next;
  },
  navOrder() {
    try {
      return this.applyNavOrder(JSON.parse(localStorage.getItem("nv-nav-order") || "null"));
    } catch {
      return this.applyNavOrder(this.defaultNavOrder());
    }
  },
  setNavOrder(ids: string[]) {
    const next = this.applyNavOrder(ids);
    localStorage.setItem("nv-nav-order", JSON.stringify(next));
    this.notifyPrefs();
    return next;
  },
  resetNavOrder() {
    localStorage.removeItem("nv-nav-order");
    const next = this.applyNavOrder(this.defaultNavOrder());
    this.notifyPrefs();
    return next;
  },
  calendarView() {
    return localStorage.getItem("nv-cal-view") === "week" ? "week" : "month";
  },
  setCalendarView(view) {
    localStorage.setItem("nv-cal-view", view === "week" ? "week" : "month");
  },
  notifyPrefs() {
    window.dispatchEvent(new Event("nv-prefs"));
  },
  setSideCollapsed(collapsed) {
    localStorage.setItem("nv-side", collapsed ? "collapsed" : "open");
    document.documentElement.classList.toggle("nv-side-pre", collapsed);
    this.notifyPrefs();
  },
  applyTheme(dark) {
    this.clearCustomTheme();
    document.documentElement.classList.toggle("dark", dark);
    document.documentElement.style.colorScheme = dark ? "dark" : "light";
  },
  setTheme(dark) {
    this.applyTheme(!!dark);
    localStorage.setItem("nv-theme", dark ? "dark" : "light");
    this.notifyPrefs();
  },
  themeMode() {
    const stored = localStorage.getItem("nv-theme");
    if (stored === "custom" || stored === "dark" || stored === "light") return stored;
    return this.isDark() ? "dark" : "light";
  },
  readCustomTheme() {
    const stored = this.parseCustomTheme(localStorage.getItem("nv-theme-custom"));
    if (stored) return stored;
    const styles = getComputedStyle(document.documentElement);
    return {
      accent: this.cssHex(styles.getPropertyValue("--accent"), this.isDark() ? "#0a84ff" : "#007aff"),
      bg: this.cssHex(styles.getPropertyValue("--bg"), this.isDark() ? "#000000" : "#ffffff"),
      text: this.cssHex(styles.getPropertyValue("--text"), this.isDark() ? "#f5f5f7" : "#1d1d1f"),
      side: this.cssHex(styles.getPropertyValue("--bg-side"), this.isDark() ? "#1c1c1e" : "#f5f5f7")
    };
  },
  setCustomTheme(theme) {
    const next = this.parseCustomTheme(JSON.stringify(theme)) ?? this.readCustomTheme();
    localStorage.setItem("nv-theme", "custom");
    localStorage.setItem("nv-theme-custom", JSON.stringify(next));
    this.applyCustomTheme(next);
    this.notifyPrefs();
  },
  applyCustomTheme(theme) {
    const root = document.documentElement;
    const dark = this.luma(theme.bg) < 140;
    const text = this.hexRgb(theme.text);
    const accent = this.hexRgb(theme.accent);
    root.classList.toggle("dark", dark);
    root.style.colorScheme = dark ? "dark" : "light";
    root.style.setProperty("--bg", theme.bg);
    root.style.setProperty("--bg-side", theme.side);
    root.style.setProperty("--bg-elev", theme.bg);
    root.style.setProperty("--bg-soft", this.mixHex(theme.bg, theme.text, 0.08));
    root.style.setProperty("--bg-hover", this.mixHex(theme.bg, theme.text, 0.08));
    root.style.setProperty("--bg-active", this.mixHex(theme.bg, theme.text, 0.12));
    root.style.setProperty("--text", theme.text);
    root.style.setProperty("--mute", this.mixHex(theme.text, theme.bg, 0.38));
    root.style.setProperty("--faint", this.mixHex(theme.text, theme.bg, 0.55));
    root.style.setProperty("--line", `rgba(${text[0]}, ${text[1]}, ${text[2]}, 0.16)`);
    root.style.setProperty("--accent", theme.accent);
    root.style.setProperty("--nv-brand", theme.accent);
    root.style.setProperty("--accent-soft", `rgba(${accent[0]}, ${accent[1]}, ${accent[2]}, 0.16)`);
    root.style.setProperty("--ink", theme.text);
    root.style.setProperty("--work", theme.accent);
  },
  clearCustomTheme() {
    const root = document.documentElement;
    ["--bg", "--bg-side", "--bg-elev", "--bg-soft", "--bg-hover", "--bg-active", "--text", "--mute", "--faint", "--line", "--accent", "--nv-brand", "--accent-soft", "--ink", "--work"]
      .forEach((name) => root.style.removeProperty(name));
  },
  parseCustomTheme(raw) {
    if (!raw) return null;
    try {
      const value = JSON.parse(raw) as { accent?: string; bg?: string; text?: string; side?: string };
      const hex = /^#[0-9a-fA-F]{6}$/;
      if (!value || !hex.test(value.accent || "") || !hex.test(value.bg || "") || !hex.test(value.text || "") || !hex.test(value.side || "")) {
        return null;
      }
      return { accent: value.accent!, bg: value.bg!, text: value.text!, side: value.side! };
    } catch {
      return null;
    }
  },
  cssHex(value, fallback) {
    const raw = value.trim();
    if (/^#[0-9a-fA-F]{6}$/.test(raw)) return raw.toLowerCase();
    const rgb = raw.match(/^rgba?\((\d+),\s*(\d+),\s*(\d+)/i);
    if (!rgb) return fallback;
    return `#${[rgb[1], rgb[2], rgb[3]].map((part) => Number(part).toString(16).padStart(2, "0")).join("")}`;
  },
  hexRgb(value) {
    return [parseInt(value.slice(1, 3), 16), parseInt(value.slice(3, 5), 16), parseInt(value.slice(5, 7), 16)];
  },
  mixHex(a, b, amount) {
    const left = this.hexRgb(a);
    const right = this.hexRgb(b);
    return `#${left.map((channel, index) => Math.round(channel + (right[index] - channel) * amount).toString(16).padStart(2, "0")).join("")}`;
  },
  luma(value) {
    const [r, g, b] = this.hexRgb(value);
    return (r * 299 + g * 587 + b * 114) / 1000;
  },
  vaultFontCatalog: [
    "Atkinson Hyperlegible", "Bitter", "Cabin", "Cardo", "Cormorant Garamond", "Crimson Pro",
    "DM Sans", "DM Serif Display", "EB Garamond", "Figtree", "Fraunces", "IBM Plex Sans",
    "IBM Plex Serif", "Instrument Sans", "Instrument Serif", "Josefin Sans", "Karla", "Lato",
    "Libre Baskerville", "Libre Franklin", "Literata", "Lora", "Manrope", "Merriweather",
    "Montserrat", "Newsreader", "Noto Sans", "Noto Serif", "Nunito Sans", "Outfit",
    "Playfair Display", "Public Sans", "Source Sans 3", "Source Serif 4", "Spectral",
    "Work Sans", "Archivo", "Besley", "Bodoni Moda", "Bricolage Grotesque", "Commissioner",
    "Domine", "Epilogue", "Familjen Grotesk", "Geist", "Hanken Grotesk", "Inclusive Sans",
    "Lexend", "Mulish", "News Cycle", "Petrona", "Piazzolla", "Radio Canada", "Recursive",
    "Schibsted Grotesk", "Sofia Sans", "Sora", "Syne", "Urbanist", "Vollkorn", "Young Serif",
    "Alegreya", "Alegreya Sans", "Andada Pro", "Asap", "Barlow", "Be Vietnam Pro",
    "Brygada 1918", "Carlito", "Chivo", "Courier Prime", "Faustina", "Gelasio", "Heebo",
    "Inconsolata", "Jost", "Kalam", "Kreon", "Libre Caslon Text", "Maven Pro", "Mukta",
    "Neuton", "Old Standard TT", "Overpass", "PT Sans", "PT Serif", "Questrial", "Raleway",
    "Red Hat Display", "Red Hat Text", "Rubik", "Signika", "Slabo 27px", "Space Mono",
    "Tinos", "Ubuntu", "Vollkorn SC", "Zilla Slab"
  ],
  cleanFont(value) {
    const name = String(value || "").trim().replace(/\s+/g, " ");
    if (!/^[A-Za-z0-9](?:[A-Za-z0-9 .'-]{0,78}[A-Za-z0-9])?$/.test(name)) return "";
    return name;
  },
  readVaultFonts() {
    return {
      ui: this.cleanFont(localStorage.getItem("nv-font-ui")),
      display: this.cleanFont(localStorage.getItem("nv-font-display"))
    };
  },
  searchVaultFonts(query) {
    const needle = String(query || "").trim().toLowerCase();
    const catalog = this.vaultFontCatalog as string[];
    return catalog.filter((name) => !needle || name.toLowerCase().includes(needle)).slice(0, 10);
  },
  googleFontHref(family) {
    return "https://fonts.googleapis.com/css2?family=" + encodeURIComponent(family).replace(/%20/g, "+") + "&display=swap";
  },
  loadGoogleFont(family) {
    const clean = this.cleanFont(family);
    if (!clean) return Promise.resolve(false);
    const id = "nv-font-" + clean.toLowerCase().replace(/[^a-z0-9]+/g, "-");
    const existing = document.getElementById(id) as HTMLLinkElement | null;
    const ready = existing
      ? Promise.resolve(true)
      : new Promise<boolean>((resolve) => {
          const link = document.createElement("link");
          link.id = id;
          link.rel = "stylesheet";
          link.href = this.googleFontHref(clean);
          link.onload = () => resolve(true);
          link.onerror = () => {
            link.remove();
            resolve(false);
          };
          document.head.appendChild(link);
        });
    return ready.then(async (ok) => {
      if (!ok || !document.fonts) return ok;
      try {
        const faces = await document.fonts.load(`16px "${clean}"`);
        return faces.length > 0;
      } catch {
        return false;
      }
    });
  },
  applyVaultFonts() {
    const fonts = this.readVaultFonts();
    const root = document.documentElement;
    if (fonts.ui) {
      void this.loadGoogleFont(fonts.ui);
      root.style.setProperty("--nv-font-ui", `"${fonts.ui}", -apple-system, BlinkMacSystemFont, "SF Pro Text", sans-serif`);
    } else {
      root.style.removeProperty("--nv-font-ui");
    }
    if (fonts.display) {
      void this.loadGoogleFont(fonts.display);
      root.style.setProperty("--nv-font-display", `"${fonts.display}", -apple-system, BlinkMacSystemFont, "SF Pro Display", sans-serif`);
    } else {
      root.style.removeProperty("--nv-font-display");
    }
    return fonts;
  },
  async setVaultFont(slot, family) {
    const clean = this.cleanFont(family);
    if (!clean) return { ok: false, ...this.readVaultFonts() };
    const loaded = await this.loadGoogleFont(clean);
    if (!loaded) return { ok: false, ...this.readVaultFonts() };
    localStorage.setItem(slot === "display" ? "nv-font-display" : "nv-font-ui", clean);
    this.applyVaultFonts();
    this.notifyPrefs();
    return { ok: true, ...this.readVaultFonts() };
  },
  resetVaultFonts() {
    localStorage.removeItem("nv-font-ui");
    localStorage.removeItem("nv-font-display");
    this.applyVaultFonts();
    this.notifyPrefs();
    return this.readVaultFonts();
  },
  async previewVaultFonts(names) {
    const list = Array.isArray(names) ? names : [];
    const unique = [...new Set(list.map((name) => this.cleanFont(name)).filter(Boolean))].slice(0, 10);
    await Promise.all(unique.map((name) => this.loadGoogleFont(name)));
    return unique;
  },
  toggleTheme() {
    this.setTheme(!document.documentElement.classList.contains("dark"));
  },
  bindPrefs(dotNet) {
    if (window.__nvPrefs) {
      window.removeEventListener("nv-prefs", window.__nvPrefs);
    }
    window.__nvPrefs = () => {
      void dotNet.invokeMethodAsync("RefreshPrefs");
    };
    window.addEventListener("nv-prefs", window.__nvPrefs);
  },
  bindSideTips() {
    if (window.__nvSideTips) return;
    window.__nvSideTips = true;
    const tip = document.createElement("div");
    tip.className = "nv-tip";
    tip.setAttribute("role", "tooltip");
    document.body.appendChild(tip);
    let current: Element | null = null;
    const hide = () => {
      tip.classList.remove("show");
      current = null;
    };
    const tipTarget = (node: EventTarget | null) => (node as Element | null)?.closest?.("[data-tip]") ?? null;
    const show = (el: Element | null) => {
      const app = document.querySelector(".nv-app");
      const text = el?.getAttribute("data-tip");
      if (!el || !text || !app?.classList.contains("side-collapsed") || window.innerWidth < 901) {
        hide();
        return;
      }
      current = el;
      tip.textContent = text;
      const rect = el.getBoundingClientRect();
      tip.style.left = `${Math.round(rect.right + 8)}px`;
      tip.style.top = `${Math.round(rect.top + rect.height / 2)}px`;
      tip.classList.add("show");
    };
    document.addEventListener("pointerover", (e) => {
      const el = tipTarget(e.target);
      if (el) show(el);
    });
    document.addEventListener("pointerout", (e) => {
      if (!current) return;
      const next = tipTarget(e.relatedTarget);
      if (next === current) return;
      hide();
    });
    document.addEventListener("focusin", (e) => {
      const el = tipTarget(e.target);
      if (el) show(el);
    });
    document.addEventListener("focusout", hide);
    document.addEventListener("pointerdown", hide);
    window.addEventListener("scroll", hide, true);
    window.addEventListener("resize", hide);
  },
  readLinkedApps() {
    try {
      const stored = JSON.parse(localStorage.getItem("nv-apps") || "null") as unknown;
      if (stored && typeof stored === "object" && !Array.isArray(stored)) {
        return stored as Record<string, unknown>;
      }
    } catch {
    }
    return { hn: true } as Record<string, unknown>;
  },
  isAppLinked(id) {
    const apps = this.readLinkedApps();
    if (id === "hn") return apps.hn !== false;
    return apps[id] === true;
  },
  setAppLinked(id, on) {
    const apps = { ...this.readLinkedApps(), [id]: on };
    localStorage.setItem("nv-apps", JSON.stringify(apps));
    this.setDashWidget(id, on);
  },
  readWeatherPlace() {
    try {
      const stored = JSON.parse(localStorage.getItem("nv-weather") || "null") as unknown;
      if (!stored || typeof stored !== "object") return null;
      const place = stored as Record<string, unknown>;
      const latitude = Number(place.latitude);
      const longitude = Number(place.longitude);
      if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) return null;
      if (latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180) return null;
      return {
        name: typeof place.name === "string" ? place.name.slice(0, 80) : "",
        label: typeof place.label === "string" ? place.label.slice(0, 120) : "",
        latitude,
        longitude
      };
    } catch {
      return null;
    }
  },
  saveWeatherPlace(place) {
    if (!place || typeof place !== "object") return;
    const next = place as { name?: string; label?: string; latitude?: number; longitude?: number };
    const latitude = Number(next.latitude);
    const longitude = Number(next.longitude);
    if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) return;
    if (latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180) return;
    localStorage.setItem("nv-weather", JSON.stringify({
      name: String(next.name || "").slice(0, 80),
      label: String(next.label || "").slice(0, 120),
      latitude,
      longitude
    }));
  },
  readDashApps(ids: string[]) {
    const hidden = this.readDashHidden();
    const linked: Record<string, boolean> = {};
    for (const id of ids) linked[id] = this.isAppLinked(id);
    return { hidden, linked };
  },
  readDashHidden() {
    try {
      const stored = JSON.parse(localStorage.getItem("nv-dash-hidden") || "[]") as unknown;
      return Array.isArray(stored) ? stored.filter((item): item is string => typeof item === "string") : [];
    } catch {
      return [] as string[];
    }
  },
  syncDashWidgets() {
    const hidden = new Set(this.readDashHidden());
    const visible = ["hn", "lobsters", "dev", "osv", "lorem", "picsum", "bbc", "weather"].filter((id) => this.isAppLinked(id) && !hidden.has(id));
    localStorage.setItem("nv-dash-widgets", JSON.stringify(visible));
    return visible;
  },
  hasDashWidget(id) {
    if (!this.isAppLinked(id)) return false;
    return !this.readDashHidden().includes(id);
  },
  setDashWidget(id, on) {
    const hidden = new Set(this.readDashHidden());
    if (on) {
      hidden.delete(id);
      this.markDashFocus(id);
    } else {
      hidden.add(id);
      if (sessionStorage.getItem("nv-dash-focus") === id) sessionStorage.removeItem("nv-dash-focus");
    }
    localStorage.setItem("nv-dash-hidden", JSON.stringify([...hidden]));
    this.syncDashWidgets();
  },
  markDashFocus(id) {
    if (!id) return;
    sessionStorage.setItem("nv-dash-focus", id);
  },
  revealDashWidget(id) {
    const focus = typeof id === "string" && id ? id : sessionStorage.getItem("nv-dash-focus") || "";
    if (!focus) return false;
    const safe = typeof CSS !== "undefined" && CSS.escape ? CSS.escape(focus) : focus.replace(/"/g, "");
    const widget = document.querySelector(`.nv-board .nv-widget[data-widget="${safe}"]`) as HTMLElement | null;
    if (!widget) return false;
    sessionStorage.removeItem("nv-dash-focus");
    const stage = widget.closest(".nv-stage") as HTMLElement | null;
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    const bring = () => {
      if (!widget.isConnected) return;
      if (stage) {
        const stageBox = stage.getBoundingClientRect();
        const box = widget.getBoundingClientRect();
        const top = stage.scrollTop + (box.top - stageBox.top) - Math.max(16, (stage.clientHeight - Math.min(box.height, stage.clientHeight - 32)) / 2);
        stage.scrollTo({ top: Math.max(0, top), behavior: reduced ? "auto" : "smooth" });
      } else {
        widget.scrollIntoView({ block: "center", behavior: reduced ? "auto" : "smooth" });
      }
      widget.classList.add("is-revealed");
    };
    bring();
    window.setTimeout(bring, 320);
    window.setTimeout(() => {
      if (!widget.isConnected || !stage) return;
      const stageBox = stage.getBoundingClientRect();
      const box = widget.getBoundingClientRect();
      if (box.bottom < stageBox.top + 24 || box.top > stageBox.bottom - 24) bring();
    }, 900);
    window.setTimeout(() => widget.classList.remove("is-revealed"), 1800);
    return true;
  },
  applyDashboard() {
    const board = document.querySelector(".nv-board") as HTMLElement | null;
    if (!board) return;
    this.layoutDashboard(board);
    this.bindDashboard(board);
    if (window.noteValutMotion && typeof window.noteValutMotion.dashboard === "function") {
      window.noteValutMotion.dashboard();
    }
    this.revealDashWidget();
    this.watchDashboardSize(board);
    if (!window.__nvDashResize) {
      window.__nvDashResize = true;
      window.addEventListener("resize", () => {
        const current = document.querySelector(".nv-board") as HTMLElement | null;
        if (current) this.layoutDashboard(current);
      });
    }
  },
  watchDashboardSize(board) {
    if (window.__nvDashBoard === board && window.__nvDashObserver) return;
    window.__nvDashObserver?.disconnect();
    window.__nvDashBoard = board;
    window.__nvDashWidth = board.clientWidth;
    let frame = 0;
    window.__nvDashObserver = new ResizeObserver(() => {
      if (!board.isConnected) {
        window.__nvDashObserver?.disconnect();
        window.__nvDashObserver = undefined;
        window.__nvDashBoard = undefined;
        return;
      }
      const width = board.clientWidth;
      if (Math.abs(width - (window.__nvDashWidth || 0)) < 1) return;
      window.__nvDashWidth = width;
      if (frame) return;
      frame = window.requestAnimationFrame(() => {
        frame = 0;
        if (board.isConnected) this.layoutDashboard(board);
      });
    });
    window.__nvDashObserver.observe(board);
  },
  resetDashboard() {
    localStorage.removeItem("nv-dash");
    localStorage.removeItem("nv-dash-hidden");
    this.syncDashWidgets();
    const board = document.querySelector(".nv-board") as HTMLElement | null;
    if (board) this.layoutDashboard(board);
  },
  readDashboard() {
    try {
      return JSON.parse(localStorage.getItem("nv-dash") || "null") as DashLayout | null;
    } catch {
      return null;
    }
  },
  saveDashboard(board) {
    const maximized = board.querySelector(".nv-widget.is-max") as HTMLElement | null;
    if (board.classList.contains("is-stacked")) {
      const stored = this.readDashboard() || {};
      if (maximized?.dataset.widget) stored.__max = maximized.dataset.widget;
      else delete stored.__max;
      localStorage.setItem("nv-dash", JSON.stringify(stored));
      return;
    }
    const layout: DashLayout = {};
    layout.__board = Math.round(board.clientWidth);
    if (maximized?.dataset.widget) layout.__max = maximized.dataset.widget;
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      const el = widget as HTMLElement;
      const id = el.dataset.widget;
      if (!id) return;
      const restored = el.classList.contains("is-max") ? this.readRestore(el) : null;
      const box = restored || {
        x: Math.round(parseFloat(el.style.left) || 0),
        y: Math.round(parseFloat(el.style.top) || 0),
        w: Math.round(el.offsetWidth),
        h: el.style.height ? Math.round(el.offsetHeight) : undefined
      };
      layout[id] = box.h ? box : { x: box.x, y: box.y, w: box.w };
    });
    localStorage.setItem("nv-dash", JSON.stringify(layout));
  },
  readRestore(widget) {
    try {
      const saved = JSON.parse(widget.dataset.restore || "null") as DashPos | null;
      if (!saved || typeof saved.w !== "number") return null;
      return saved;
    } catch {
      return null;
    }
  },
  syncMaximize(board) {
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      const el = widget as HTMLElement;
      const button = el.querySelector(".nv-widget-max");
      const title = el.querySelector("h2")?.textContent?.trim() || "widget";
      const max = el.classList.contains("is-max");
      if (!button) return;
      button.setAttribute("aria-pressed", max ? "true" : "false");
      button.setAttribute("aria-label", max ? window.nvT("js.restore", title) : window.nvT("js.maximize", title));
    });
  },
  clearMaximize(board) {
    board.classList.remove("is-maximized");
    board.querySelectorAll(".nv-widget.is-max").forEach((widget) => {
      const el = widget as HTMLElement;
      el.classList.remove("is-max");
      delete el.dataset.restore;
    });
    this.syncMaximize(board);
  },
  applyMaximize(board, id) {
    const widget = board.querySelector(`.nv-widget[data-widget="${id}"]`) as HTMLElement | null;
    if (!widget) return;
    this.clearMaximize(board);
    const stacked = board.classList.contains("is-stacked");
    widget.dataset.restore = JSON.stringify({
      x: Math.round(parseFloat(widget.style.left) || 0),
      y: Math.round(parseFloat(widget.style.top) || 0),
      w: Math.round(widget.offsetWidth),
      h: widget.style.height ? Math.round(widget.offsetHeight) : undefined
    });
    widget.classList.add("is-max");
    board.classList.add("is-maximized");
    if (!stacked) {
      const stage = board.closest(".nv-stage");
      const stageBox = stage?.getBoundingClientRect();
      const boardBox = board.getBoundingClientRect();
      const top = stageBox ? Math.max(boardBox.top, stageBox.top) : boardBox.top;
      const visible = stageBox ? Math.max(320, stageBox.bottom - top - 16) : 520;
      widget.style.left = "0px";
      widget.style.top = "0px";
      widget.style.width = `${board.clientWidth}px`;
      widget.style.height = `${visible}px`;
      this.sizeDashboard(board, visible);
    }
    this.syncMaximize(board);
  },
  toggleMaximize(board, widget) {
    const id = widget.dataset.widget;
    if (!id) return;
    if (widget.classList.contains("is-max")) {
      this.clearMaximize(board);
      const stored = this.readDashboard();
      if (stored) {
        delete stored.__max;
        localStorage.setItem("nv-dash", JSON.stringify(stored));
      }
      this.layoutDashboard(board);
      return;
    }
    this.applyMaximize(board, id);
    this.saveDashboard(board);
  },
  layoutDashboard(board) {
    if (board.querySelector(".nv-widget.dragging, .nv-widget.resizing")) return;
    const widgets = [...board.querySelectorAll(".nv-widget")] as HTMLElement[];
    const stacked = window.innerWidth < 901;
    board.classList.toggle("is-stacked", stacked);
    if (stacked) {
      this.clearMaximize(board);
      board.style.height = "";
      widgets.forEach((widget) => {
        widget.style.left = "";
        widget.style.top = "";
        widget.style.width = "";
        widget.style.height = "";
      });
      const maxId = this.readDashboard()?.__max;
      if (typeof maxId === "string") this.applyMaximize(board, maxId);
      else this.syncMaximize(board);
      return;
    }

    this.clearMaximize(board);
    const width = board.clientWidth;
    const gap = this.dashGap;
    const half = Math.max(240, (width - gap) / 2);
    const minW = Math.min(280, width);
    const stored = this.readDashboard();
    const estimatedBoard = stored?.__board || Math.max(0, ...Object.values(stored || {}).filter((item): item is DashPos => Boolean(item) && typeof item === "object").map((item) => (item.x || 0) + (item.w || 0)));
    const saved = this.scaleDashboard(stored && !stored.__board && estimatedBoard ? { ...stored, __board: estimatedBoard } : stored, width);
    const defaults: Record<string, { x: number; y: number; h: number }> = {};
    const defaultWidth = (id: string | undefined) => (id === "today" || id === "upcoming" ? half : width);
    widgets.forEach((widget) => {
      widget.style.height = "";
      const id = widget.dataset.widget;
      const savedW = id ? (stored?.[id] as DashPos | undefined)?.w : undefined;
      const prevBoard = stored?.__board;
      let w = defaultWidth(id);
      if (savedW && prevBoard) {
        if (Math.abs(savedW - prevBoard) < 8) w = width;
        else if (Math.abs(savedW * 2 + gap - prevBoard) < 20) w = half;
        else w = (id && (saved?.[id] as DashPos | undefined)?.w) || savedW;
      } else if (savedW && (id === "today" || id === "upcoming")) {
        w = half;
      } else if (savedW) {
        w = width;
      }
      widget.style.width = `${Math.max(minW, Math.min(width, w))}px`;
    });

    let y = 0;
    const place = (id: string, x: number) => {
      const widget = widgets.find((item) => item.dataset.widget === id);
      if (!widget) return 0;
      defaults[id] = { x, y, h: widget.offsetHeight };
      return widget.offsetHeight;
    };

    y += place("recent", 0) + gap;
    y += place("tasks", 0) + gap;
    const todayHeight = place("today", 0);
    const upcomingHeight = widgets.find((item) => item.dataset.widget === "upcoming")?.offsetHeight || 0;
    defaults.upcoming = {
      x: half + gap,
      y,
      h: upcomingHeight
    };
    y += Math.max(todayHeight, upcomingHeight) + gap;
    widgets.forEach((widget) => {
      const id = widget.dataset.widget || "";
      if (!id || defaults[id]) return;
      defaults[id] = { x: 0, y, h: widget.offsetHeight };
      y += widget.offsetHeight + gap;
    });

    let bottom = 0;
    widgets.forEach((widget) => {
      const id = widget.dataset.widget || "";
      const fallback = defaults[id] || { x: 0, y: 0 };
      const savedPos = saved?.[id] as DashPos | undefined;
      const w = widget.offsetWidth;
      const x = Math.max(0, Math.min(width - w, savedPos?.x ?? fallback.x));
      const top = Math.max(0, savedPos?.y ?? fallback.y);
      const savedH = savedPos?.h;
      widget.classList.toggle("is-sized", Boolean(savedH));
      if (savedH) widget.style.height = `${Math.max(140, Math.round(savedH))}px`;
      widget.style.left = `${x}px`;
      widget.style.top = `${top}px`;
      bottom = Math.max(bottom, top + widget.offsetHeight);
    });
    this.restoreTodayPair(board);
    if (this.separateDashboard(board)) this.saveDashboard(board);
    if (this.compactDashboard(board)) this.saveDashboard(board);
    widgets.forEach((widget) => {
      bottom = Math.max(bottom, (parseFloat(widget.style.top) || 0) + widget.offsetHeight);
    });
    this.sizeDashboard(board, bottom);
    const maxId = typeof stored?.__max === "string" ? stored.__max : "";
    if (maxId) this.applyMaximize(board, maxId);
    else this.syncMaximize(board);
    this.saveDashboard(board);
  },
  scaleDashboard(saved, width) {
    if (!saved || !saved.__board || Math.abs(saved.__board - width) < 2) return saved;
    const scale = width / saved.__board;
    const next: DashLayout = { __board: width };
    if (typeof saved.__max === "string") next.__max = saved.__max;
    Object.keys(saved).forEach((id) => {
      const item = saved[id];
      if (id === "__board" || id === "__max" || !item || typeof item !== "object") return;
      next[id] = {
        x: Math.round((item.x || 0) * scale),
        y: item.y || 0,
        w: Math.round((item.w || width) * scale),
        h: item.h
      };
    });
    return next;
  },
  pushDashboard(board, pinned) {
    const gap = this.dashGap;
    const width = board.clientWidth;
    const others = [...board.querySelectorAll(".nv-widget")].filter((widget) => widget !== pinned && !widget.classList.contains("dragging")) as HTMLElement[];
    for (let pass = 0; pass < 10; pass++) {
      let moved = false;
      const pin = this.widgetBox(pinned);
      others.forEach((other) => {
        const box = this.widgetBox(other);
        if (this.boxesClear(pin, box, gap)) return;
        const below = pin.y + pin.h + gap;
        const right = pin.x + pin.w + gap;
        const left = pin.x - gap - box.w;
        if (right + box.w <= width && this.fitsDashboard(board, other, right, box.y, box.w)) {
          other.style.left = `${right}px`;
        } else if (left >= 0 && this.fitsDashboard(board, other, left, box.y, box.w)) {
          other.style.left = `${left}px`;
        } else {
          other.style.top = `${below}px`;
        }
        moved = true;
      });
      others
        .slice()
        .sort((a, b) => (parseFloat(a.style.top) || 0) - (parseFloat(b.style.top) || 0) || (parseFloat(a.style.left) || 0) - (parseFloat(b.style.left) || 0))
        .forEach((widget, index, ordered) => {
          for (let i = 0; i < index; i++) {
            const prev = ordered[i];
            if (this.boxesClear(this.widgetBox(widget), this.widgetBox(prev), gap)) continue;
            const nextY = (parseFloat(prev.style.top) || 0) + prev.offsetHeight + gap;
            if (nextY > (parseFloat(widget.style.top) || 0)) {
              widget.style.top = `${nextY}px`;
              moved = true;
            }
          }
        });
      if (!moved) break;
    }
  },
  widgetBox(widget) {
    return {
      x: parseFloat(widget.style.left) || 0,
      y: parseFloat(widget.style.top) || 0,
      w: widget.offsetWidth,
      h: widget.offsetHeight
    };
  },
  boxesClear(a, b, gap) {
    return a.x + a.w + gap <= b.x || b.x + b.w + gap <= a.x || a.y + a.h + gap <= b.y || b.y + b.h + gap <= a.y;
  },
  fitsDashboard(board, widget, x, y, w) {
    const gap = this.dashGap;
    if (x < 0 || y < 0 || x + w > board.clientWidth + 0.5) return false;
    const box = { x, y, w, h: widget.offsetHeight };
    return [...board.querySelectorAll(".nv-widget")].every((other) => {
      if (other === widget || other.classList.contains("dragging")) return true;
      return this.boxesClear(box, this.widgetBox(other as HTMLElement), gap);
    });
  },
  constrainDashboard(board, widget, x, y, lastX, lastY) {
    const w = widget.offsetWidth;
    const maxX = Math.max(0, board.clientWidth - w);
    const nextX = Math.max(0, Math.min(maxX, x));
    const nextY = Math.max(0, y);
    if (this.fitsDashboard(board, widget, nextX, nextY, w)) return { x: nextX, y: nextY };
    if (this.fitsDashboard(board, widget, nextX, lastY, w)) return { x: nextX, y: lastY };
    if (this.fitsDashboard(board, widget, lastX, nextY, w)) return { x: lastX, y: nextY };
    return { x: lastX, y: lastY };
  },
  restoreTodayPair(board) {
    const today = board.querySelector('.nv-widget[data-widget="today"]') as HTMLElement | null;
    const upcoming = board.querySelector('.nv-widget[data-widget="upcoming"]') as HTMLElement | null;
    if (!today || !upcoming || board.classList.contains("is-stacked")) return;
    const gap = this.dashGap;
    const width = board.clientWidth;
    const half = Math.max(240, (width - gap) / 2);
    const todayTop = parseFloat(today.style.top) || 0;
    const upcomingTop = parseFloat(upcoming.style.top) || 0;
    const upcomingLeft = parseFloat(upcoming.style.left) || 0;
    if (Math.abs(todayTop - upcomingTop) < 8) return;
    if (upcomingLeft < width * 0.35) return;
    const slot = { x: half + gap, y: todayTop, w: half, h: upcoming.offsetHeight };
    const blocked = [...board.querySelectorAll(".nv-widget")].some((other) => {
      if (other === today || other === upcoming) return false;
      return !this.boxesClear(slot, this.widgetBox(other as HTMLElement), gap);
    });
    if (blocked) return;
    today.style.width = `${half}px`;
    today.style.left = "0px";
    upcoming.style.width = `${half}px`;
    upcoming.style.left = `${half + gap}px`;
    upcoming.style.top = `${todayTop}px`;
  },
  compactDashboard(board) {
    if (board.classList.contains("is-stacked")) return false;
    const gap = this.dashGap;
    const widgets = [...board.querySelectorAll(".nv-widget")] as HTMLElement[];
    let moved = false;
    for (let pass = 0; pass < 16; pass++) {
      let changed = false;
      widgets
        .slice()
        .sort((a, b) => (parseFloat(a.style.top) || 0) - (parseFloat(b.style.top) || 0) || (parseFloat(a.style.left) || 0) - (parseFloat(b.style.left) || 0))
        .forEach((widget) => {
          const box = this.widgetBox(widget);
          let floor = 0;
          widgets.forEach((other) => {
            if (other === widget) return;
            const next = this.widgetBox(other);
            const sharesColumn = !(box.x + box.w + gap <= next.x || next.x + next.w + gap <= box.x);
            if (!sharesColumn) return;
            if (next.y + next.h <= box.y + 0.5) floor = Math.max(floor, next.y + next.h + gap);
          });
          if (floor + 1 < box.y) {
            widget.style.top = `${Math.round(floor)}px`;
            changed = true;
            moved = true;
          }
        });
      if (!changed) break;
    }
    return moved;
  },
  separateDashboard(board) {
    const gap = this.dashGap;
    const widgets = [...board.querySelectorAll(".nv-widget")] as HTMLElement[];
    let moved = false;
    for (let pass = 0; pass < 12; pass++) {
      let hit = false;
      widgets.sort((a, b) => (parseFloat(a.style.top) || 0) - (parseFloat(b.style.top) || 0) || (parseFloat(a.style.left) || 0) - (parseFloat(b.style.left) || 0));
      widgets.forEach((widget, index) => {
        for (let i = 0; i < index; i++) {
          const other = widgets[i];
          if (this.boxesClear(this.widgetBox(widget), this.widgetBox(other), gap)) continue;
          const nextY = (parseFloat(other.style.top) || 0) + other.offsetHeight + gap;
          if (nextY > (parseFloat(widget.style.top) || 0)) {
            widget.style.top = `${nextY}px`;
            moved = true;
            hit = true;
          }
        }
      });
      if (!hit) break;
    }
    return moved;
  },
  sizeDashboard(board, bottom) {
    const stage = board.closest(".nv-stage");
    const stageBox = stage?.getBoundingClientRect();
    const boardBox = board.getBoundingClientRect();
    const visible = stageBox ? Math.max(480, stageBox.bottom - boardBox.top - 12) : 640;
    const runway = 280;
    board.style.height = `${Math.max(visible, (bottom || 0) + runway)}px`;
  },
  snapshotDashboard(board) {
    const layout: Record<string, DashPos> = {};
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      const el = widget as HTMLElement;
      const id = el.dataset.widget;
      if (!id) return;
      layout[id] = {
        x: parseFloat(el.style.left) || 0,
        y: parseFloat(el.style.top) || 0,
        w: el.offsetWidth,
        h: el.offsetHeight
      };
    });
    return layout;
  },
  restoreDashboard(board, layout, except) {
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      if (widget === except) return;
      const el = widget as HTMLElement;
      const pos = layout[el.dataset.widget || ""];
      if (!pos) return;
      el.style.left = `${pos.x}px`;
      el.style.top = `${pos.y}px`;
    });
  },
  dropTarget(board, dragged, layout) {
    const box = this.widgetBox(dragged);
    const cx = box.x + box.w / 2;
    const cy = box.y + box.h / 2;
    let best: HTMLElement | null = null;
    let bestArea = 0;
    board.querySelectorAll(".nv-widget").forEach((other) => {
      if (other === dragged) return;
      const el = other as HTMLElement;
      const slot = layout[el.dataset.widget || ""];
      if (!slot) return;
      const ox = Math.max(0, Math.min(box.x + box.w, slot.x + slot.w) - Math.max(box.x, slot.x));
      const oy = Math.max(0, Math.min(box.y + box.h, slot.y + (slot.h || 0)) - Math.max(box.y, slot.y));
      const area = ox * oy;
      const inside = cx >= slot.x && cx <= slot.x + slot.w && cy >= slot.y && cy <= slot.y + (slot.h || 0);
      if ((inside || area > Math.min(box.w * box.h, slot.w * (slot.h || 0)) * 0.42) && area > bestArea) {
        best = el;
        bestArea = area;
      }
    });
    return best;
  },
  bindDashboard(board) {
    if (board.dataset.dragReady === "1") return;
    board.dataset.dragReady = "1";
    const api = this;
    let drag: {
      widget: HTMLElement;
      dx: number;
      dy: number;
      x: number;
      y: number;
      start: Record<string, DashPos>;
      target: HTMLElement | null;
    } | null = null;
    let pending: { widget: HTMLElement; dx: number; dy: number; x: number; y: number } | null = null;
    let resize: {
      widget: HTMLElement;
      mode: "e" | "s" | "se";
      left: number;
      top: number;
      startX: number;
      startY: number;
      startW: number;
      startH: number;
      w: number;
      h: number;
    } | null = null;
    let listening = false;
    let pointer: PointerEvent | MouseEvent | null = null;
    let scrollTick = 0;
    const stage = board.closest(".nv-stage") as HTMLElement | null;
    const slot = board.querySelector(".nv-widget-slot") as HTMLElement | null;
    if (!slot) return;

    const growBoard = () => {
      let bottom = 0;
      board.querySelectorAll(".nv-widget").forEach((widget) => {
        const el = widget as HTMLElement;
        bottom = Math.max(bottom, (parseFloat(el.style.top) || 0) + el.offsetHeight);
      });
      api.sizeDashboard(board, bottom);
    };

    const showSlot = (x: number, y: number, w: number, h: number) => {
      slot.hidden = false;
      slot.style.left = `${x}px`;
      slot.style.top = `${y}px`;
      slot.style.width = `${w}px`;
      slot.style.height = `${h}px`;
    };

    const previewDrop = () => {
      if (!drag) return;
      api.restoreDashboard(board, drag.start, drag.widget);
      const target = api.dropTarget(board, drag.widget, drag.start);
      drag.target = target;
      if (target) {
        const from = drag.start[drag.widget.dataset.widget || ""];
        const to = drag.start[target.dataset.widget || ""];
        const maxX = Math.max(0, board.clientWidth - target.offsetWidth);
        target.style.left = `${Math.max(0, Math.min(maxX, from.x))}px`;
        target.style.top = `${from.y}px`;
        api.pushDashboard(board, target);
        showSlot(to.x, to.y, drag.widget.offsetWidth, drag.widget.offsetHeight);
      } else {
        const maxX = Math.max(0, board.clientWidth - drag.widget.offsetWidth);
        const x = Math.round(Math.max(0, Math.min(maxX, drag.x)) / 8) * 8;
        const y = Math.round(Math.max(0, drag.y) / 8) * 8;
        showSlot(x, y, drag.widget.offsetWidth, drag.widget.offsetHeight);
      }
      growBoard();
    };

    const placeDrag = (e: PointerEvent | MouseEvent) => {
      if (!drag) return;
      const boardRect = board.getBoundingClientRect();
      const maxX = Math.max(0, board.clientWidth - drag.widget.offsetWidth);
      drag.x = Math.max(0, Math.min(maxX, e.clientX - boardRect.left - drag.dx));
      drag.y = Math.max(0, e.clientY - boardRect.top - drag.dy);
      drag.widget.style.left = `${drag.x}px`;
      drag.widget.style.top = `${drag.y}px`;
      previewDrop();
    };

    const autoScroll = () => {
      scrollTick = 0;
      if ((!drag && !resize) || !pointer || !stage) return;
      const box = stage.getBoundingClientRect();
      const edge = 56;
      let dy = 0;
      if (pointer.clientY > box.bottom - edge) dy = 18;
      else if (pointer.clientY < box.top + edge) dy = -18;
      if (!dy) return;
      stage.scrollTop += dy;
      if (drag) placeDrag(pointer);
      scrollTick = requestAnimationFrame(autoScroll);
    };

    const listen = () => {
      if (listening) return;
      listening = true;
      window.addEventListener("pointermove", onMove);
      window.addEventListener("mousemove", onMove);
      window.addEventListener("pointerup", onUp);
      window.addEventListener("mouseup", onUp);
    };

    const unlisten = () => {
      if (!listening) return;
      listening = false;
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("mousemove", onMove);
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("mouseup", onUp);
    };

    const onMove = (e: PointerEvent | MouseEvent) => {
      pointer = e;
      if (pending && !drag) {
        if (Math.hypot(e.clientX - pending.x, e.clientY - pending.y) < 6) return;
        beginDrag(e);
      }
      if (resize) {
        const left = resize.left;
        const top = resize.top;
        const maxW = Math.max(240, board.clientWidth - left);
        const minW = Math.min(280, maxW);
        const minH = 140;
        if (resize.mode !== "s") {
          let nextW = Math.round(Math.max(minW, Math.min(maxW, resize.startW + (e.clientX - resize.startX))) / 8) * 8;
          resize.widget.style.width = `${nextW}px`;
          while (nextW > minW && !api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
            nextW -= 8;
            resize.widget.style.width = `${nextW}px`;
          }
          if (!api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
            resize.widget.style.width = `${resize.w}px`;
          } else {
            resize.w = resize.widget.offsetWidth;
          }
        }
        if (resize.mode !== "e") {
          let nextH = Math.round(Math.max(minH, resize.startH + (e.clientY - resize.startY)) / 8) * 8;
          resize.widget.style.height = `${nextH}px`;
          while (nextH > minH && !api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
            nextH -= 8;
            resize.widget.style.height = `${nextH}px`;
          }
          if (!api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
            resize.widget.style.height = `${resize.h}px`;
          } else {
            resize.h = resize.widget.offsetHeight;
          }
        }
        growBoard();
      } else {
        placeDrag(e);
      }
      if (!scrollTick) scrollTick = requestAnimationFrame(autoScroll);
    };

    const finishDrag = (cancel: boolean) => {
      if (!drag) return;
      const widget = drag.widget;
      widget.classList.remove("dragging");
      board.classList.remove("is-reordering");
      document.body.classList.remove("nv-dash-drag");
      slot.hidden = true;
      if (cancel) {
        api.restoreDashboard(board, drag.start);
        widget.style.left = `${drag.start[widget.dataset.widget || ""].x}px`;
        widget.style.top = `${drag.start[widget.dataset.widget || ""].y}px`;
      } else if (drag.target) {
        const dest = drag.start[drag.target.dataset.widget || ""];
        const maxX = Math.max(0, board.clientWidth - widget.offsetWidth);
        widget.style.left = `${Math.max(0, Math.min(maxX, dest.x))}px`;
        widget.style.top = `${dest.y}px`;
        api.pushDashboard(board, widget);
      } else {
        const maxX = Math.max(0, board.clientWidth - widget.offsetWidth);
        widget.style.left = `${Math.round(Math.max(0, Math.min(maxX, drag.x)) / 8) * 8}px`;
        widget.style.top = `${Math.round(Math.max(0, drag.y) / 8) * 8}px`;
        api.pushDashboard(board, widget);
      }
      if (api.separateDashboard(board)) api.saveDashboard(board);
      growBoard();
      drag = null;
    };

    const onUp = () => {
      if (pending && !drag && !resize) {
        pending = null;
        unlisten();
        return;
      }
      if (!drag && !resize) return;
      finishDrag(false);
      resize?.widget.classList.remove("resizing", "resizing-e", "resizing-s");
      resize = null;
      pending = null;
      pointer = null;
      if (scrollTick) cancelAnimationFrame(scrollTick);
      scrollTick = 0;
      api.saveDashboard(board);
      api.layoutDashboard(board);
      unlisten();
    };

    const onKey = () => {
      if (drag) {
        finishDrag(true);
        pending = null;
        pointer = null;
        api.saveDashboard(board);
        unlisten();
        return;
      }
      const maximized = board.querySelector(".nv-widget.is-max") as HTMLElement | null;
      if (!maximized) return;
      api.toggleMaximize(board, maximized);
    };

    const beginDrag = (e: PointerEvent | MouseEvent) => {
      if (!pending || drag) return;
      const widget = pending.widget;
      drag = {
        widget,
        dx: pending.dx,
        dy: pending.dy,
        x: parseFloat(widget.style.left) || 0,
        y: parseFloat(widget.style.top) || 0,
        start: api.snapshotDashboard(board),
        target: null
      };
      pending = null;
      widget.classList.add("dragging");
      board.classList.add("is-reordering");
      document.body.classList.add("nv-dash-drag");
      if ("pointerId" in e) widget.setPointerCapture?.(e.pointerId);
      placeDrag(e);
    };

    const start = (e: PointerEvent | MouseEvent) => {
      if (drag || resize || pending || board.classList.contains("is-stacked") || e.button !== 0) return;
      const target = e.target as Element | null;
      const widget = target?.closest(".nv-widget") as HTMLElement | null;
      if (!widget || widget.classList.contains("is-max")) return;
      const handle = target?.closest(".nv-widget-resize");
      if (handle) {
        e.preventDefault();
        const mode = handle.classList.contains("nv-widget-resize-e") ? "e" : handle.classList.contains("nv-widget-resize-s") ? "s" : "se";
        resize = {
          widget,
          mode,
          left: parseFloat(widget.style.left) || 0,
          top: parseFloat(widget.style.top) || 0,
          startX: e.clientX,
          startY: e.clientY,
          startW: widget.offsetWidth,
          startH: widget.offsetHeight,
          w: widget.offsetWidth,
          h: widget.offsetHeight
        };
        widget.classList.add("resizing", mode === "e" ? "resizing-e" : mode === "s" ? "resizing-s" : "resizing");
        if (mode !== "e") widget.classList.add("is-sized");
        listen();
        return;
      }
      const grip = target?.closest(".nv-widget-grip");
      const bar = target?.closest(".nv-widget-bar");
      if (!grip && (!bar || target?.closest("a, button"))) return;
      e.preventDefault();
      const rect = widget.getBoundingClientRect();
      pending = {
        widget,
        dx: e.clientX - rect.left,
        dy: e.clientY - rect.top,
        x: e.clientX,
        y: e.clientY
      };
      listen();
    };

    board.addEventListener("pointerdown", start);
    board.addEventListener("mousedown", start);
    board.addEventListener("click", (e) => {
      const button = (e.target as Element | null)?.closest(".nv-widget-max");
      const widget = button?.closest(".nv-widget") as HTMLElement | null;
      if (!widget) return;
      e.preventDefault();
      api.toggleMaximize(board, widget);
    });
    board.addEventListener("dragstart", (e) => e.preventDefault());
    bindDashboardEscape(onKey);
  },
  browserTimeZone() {
    try {
      return Intl.DateTimeFormat().resolvedOptions().timeZone || "";
    } catch {
      return "";
    }
  },
  async completeOnboarding(payload) {
    const response = await fetch("/api/auth/onboarding", {
      method: "POST",
      credentials: "same-origin",
      headers: { "Content-Type": "application/json", Accept: "application/json" },
      body: JSON.stringify(payload)
    });
    if (!response.ok) {
      let error = "";
      try {
        const body = await response.json() as { error?: string };
        error = body.error || "";
      } catch {
        error = "";
      }
      return { ok: false, error };
    }
    const lang = payload.language === "en" ? "en" : "sk";
    const theme = payload.theme === "dark" ? "dark" : "light";
    localStorage.setItem("nv-lang", lang);
    this.setTheme(theme === "dark");
    location.replace("/dashboard");
    return { ok: true };
  },
  watchTheme() {
    this.applyVaultFonts();
    if (window.__nvThemeWatch) return;
    window.__nvThemeWatch = true;
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    const api = this;
    const sync = () => {
      if (localStorage.getItem("nv-theme")) return;
      api.applyTheme(media.matches);
    };
    media.addEventListener("change", sync);
    window.addEventListener("storage", (e) => {
      if (e.key === "nv-font-ui" || e.key === "nv-font-display") {
        api.applyVaultFonts();
        return;
      }
      if (e.key !== "nv-theme" && e.key !== "nv-theme-custom") return;
      const stored = localStorage.getItem("nv-theme");
      if (stored === "custom") {
        api.applyCustomTheme(api.readCustomTheme());
        return;
      }
      const dark = stored ? stored === "dark" : media.matches;
      api.applyTheme(dark);
    });
  },
  autosize(el) {
    if (!el) return;
    el.style.height = "auto";
    el.style.height = el.scrollHeight + "px";
  },
  async copyText(text: string) {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(text);
        return;
      }
    } catch {
    }
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.left = "-9999px";
    document.body.appendChild(area);
    area.select();
    const copied = document.execCommand("copy");
    area.remove();
    if (!copied) throw new Error("copy failed");
  },
  confirm(options: { title: string; body: string; detail?: string; confirmLabel?: string; cancelLabel?: string }) {
    return new Promise<boolean>((resolve) => {
      document.querySelector(".nv-confirm-layer[data-js-confirm]")?.remove();
      const layer = document.createElement("div");
      layer.className = "nv-palette nv-confirm-layer";
      layer.dataset.jsConfirm = "1";
      const title = escapeConfirm(options.title);
      const body = escapeConfirm(options.body);
      const detail = options.detail ? `<p class="nv-confirm-detail">${escapeConfirm(options.detail)}</p>` : "";
      layer.innerHTML = `<div class="nv-palette-card nv-confirm" role="alertdialog" aria-modal="true" aria-labelledby="nv-js-confirm-title" aria-describedby="nv-js-confirm-body">
        <div class="nv-palette-head"><strong id="nv-js-confirm-title">${title}</strong><button type="button" class="nv-dialog-close" data-confirm-close aria-label="${escapeConfirm(window.nvT("js.close"))}">${window.noteValutIcons?.svg("x") || ""}</button></div>
        <div class="nv-confirm-body">
          <p id="nv-js-confirm-body">${body}</p>
          ${detail}
          <div class="nv-confirm-actions">
            <button type="button" class="nv-ghost" data-confirm-cancel>${escapeConfirm(options.cancelLabel || window.nvT("js.keep"))}</button>
            <button type="button" class="nv-btn-danger" data-confirm-ok>${escapeConfirm(options.confirmLabel || window.nvT("js.delete"))}</button>
          </div>
        </div>
      </div>`;
      const finish = (value: boolean) => {
        document.removeEventListener("keydown", onKey);
        layer.remove();
        resolve(value);
      };
      const onKey = (event: KeyboardEvent) => {
        if (event.key === "Escape") finish(false);
      };
      layer.addEventListener("click", (event) => {
        if (event.target === layer) finish(false);
      });
      layer.querySelector("[data-confirm-cancel]")?.addEventListener("click", () => finish(false));
      layer.querySelector("[data-confirm-close]")?.addEventListener("click", () => finish(false));
      layer.querySelector("[data-confirm-ok]")?.addEventListener("click", () => finish(true));
      document.addEventListener("keydown", onKey);
      document.body.append(layer);
      (layer.querySelector("[data-confirm-cancel]") as HTMLButtonElement | null)?.focus();
    });
  },
  watchInbox(enabled: boolean) {
    if (!enabled || !("Notification" in window)) return;
    if (Notification.permission === "default") {
      void Notification.requestPermission();
    }
    let known = -1;
    const tick = async () => {
      try {
        const response = await fetch("/api/inbox", { credentials: "same-origin" });
        if (!response.ok) return;
        const items = await response.json() as { title: string; body: string; href: string; readAt?: string | null }[];
        const unread = items.filter((item) => !item.readAt);
        if (known >= 0 && unread.length > known && Notification.permission === "granted") {
          const latest = unread[0];
          const notice = new Notification(latest?.title || "Note-Valut", { body: latest?.body || "" });
          notice.onclick = () => {
            window.focus();
            if (latest?.href) window.location.href = latest.href;
          };
        }
        known = unread.length;
      } catch {
        known = known;
      }
    };
    void tick();
    window.setInterval(() => { void tick(); }, 20000);
  },
  watchOffline() {
    const paint = (reachable: boolean) => {
      const banner = document.querySelector("[data-offline-banner]") as HTMLElement | null;
      if (!banner) return;
      banner.hidden = reachable;
    };
    const probe = async () => {
      try {
        const response = await fetch("/health", { cache: "no-store", credentials: "same-origin" });
        paint(response.ok);
      } catch {
        paint(false);
      }
    };
    const root = window as Window & { nvOfflineWatch?: boolean };
    if (!root.nvOfflineWatch) {
      root.nvOfflineWatch = true;
      window.addEventListener("online", () => { void probe(); });
      window.addEventListener("offline", () => { void probe(); });
      window.setInterval(() => { void probe(); }, 15000);
    }
    void probe();
    if ("serviceWorker" in navigator) {
      void navigator.serviceWorker.register("/sw.js");
    }
    if (document.querySelector("[data-offline-notes]")) {
      void fillOffline();
    }
  },
  landInit() {
    this.bindScrollTop();
    const nav = document.querySelector(".nv-land-nav") as HTMLElement | null;
    const root = document.querySelector(".nv-land");
    if (!nav) return;
    if (nav.dataset.ready === "1") {
      nav.classList.toggle("is-scrolled", window.scrollY > 4);
      return;
    }
    nav.dataset.ready = "1";
    const onScroll = () => {
      const current = document.querySelector(".nv-land-nav");
      if (current) current.classList.toggle("is-scrolled", window.scrollY > 4);
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    onScroll();

    if (!root) return;
    const reduce = matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (reduce) {
      root.querySelectorAll("[data-reveal]").forEach((el) => el.classList.add("in"));
      return;
    }
    if (window.noteValutMotion && typeof window.noteValutMotion.land === "function") {
      window.noteValutMotion.land(root);
    } else {
      root.classList.add("is-motion");
      const io = new IntersectionObserver((entries) => {
        for (const entry of entries) {
          if (!entry.isIntersecting) continue;
          entry.target.classList.add("in");
          io.unobserve(entry.target);
        }
      }, { rootMargin: "0px 0px -8% 0px", threshold: 0.12 });
      root.querySelectorAll("[data-reveal]").forEach((el) => io.observe(el));
    }

    const desk = root.querySelector(".nv-desk") as HTMLElement | null;
    if (desk) {
      root.addEventListener("pointermove", (e) => {
        const pointer = e as PointerEvent;
        const x = (pointer.clientX / window.innerWidth - 0.5) * 16;
        const y = (pointer.clientY / window.innerHeight - 0.5) * 12;
        desk.style.transform = `translate(${x}px, ${y}px)`;
      });
    }
  }
};

async function fillOffline() {
  const notesHost = document.querySelector("[data-offline-notes]");
  const tasksHost = document.querySelector("[data-offline-tasks]");
  try {
    const notes = await fetch("/api/notes", { credentials: "same-origin" }).then((response) => response.ok ? response.json() as Promise<{ id: string; title: string }[]> : []);
    const tasks = await fetch("/api/tasks?page=1&pageSize=20", { credentials: "same-origin" }).then((response) => response.ok ? response.json() as Promise<{ items?: { id: string; title: string }[] }> : { items: [] });
    if (notesHost) {
      notesHost.innerHTML = (notes.slice(0, 12).map((note) => `<li><a href="/notes/${note.id}">${note.title}</a></li>`).join("")) || "<li>—</li>";
    }
    if (tasksHost) {
      tasksHost.innerHTML = ((tasks.items || []).slice(0, 12).map((task) => `<li>${task.title}</li>`).join("")) || "<li>—</li>";
    }
  } catch {
    if (notesHost) notesHost.innerHTML = "<li>—</li>";
    if (tasksHost) tasksHost.innerHTML = "<li>—</li>";
  }
}

window.noteValut = noteValut;

window.noteValutPresence = {
  async beat(kind: string, id: string, editing: boolean) {
    const response = await fetch("/api/presence", {
      method: "POST",
      credentials: "same-origin",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ kind, id, editing })
    });
    return response.ok ? await response.json() : [];
  }
};
