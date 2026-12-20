window.noteValut = {
  fuse: null,
  fuseReady: null,
  async ensureFuse() {
    if (this.fuse) return this.fuse;
    if (!this.fuseReady) {
      this.fuseReady = import("./fuse.min.mjs").then((mod) => {
        this.fuse = mod.default;
        return this.fuse;
      });
    }
    return this.fuseReady;
  },
  async setSearchIndex(items) {
    const Fuse = await this.ensureFuse();
    this.searchIndex = new Fuse(items || [], {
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
      .filter((result) => result.score <= 0.4)
      .slice(0, limit)
      .map((result) => result.item);
  },
  bindCapture(dotNet) {
    window.__nvCaptureRef = dotNet;
    if (window.__nvCapture) {
      window.removeEventListener("keydown", window.__nvCapture);
    }
    window.__nvCapture = (e) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        dotNet.invokeMethodAsync("OpenCapture");
      }
      if (e.key === "Escape") {
        dotNet.invokeMethodAsync("CloseCapture");
      }
    };
    window.addEventListener("keydown", window.__nvCapture);
  },
  openCapture() {
    if (window.__nvCaptureRef) {
      window.__nvCaptureRef.invokeMethodAsync("OpenCapture");
    }
  },
  isDark() {
    return document.documentElement.classList.contains("dark");
  },
  isSideCollapsed() {
    return localStorage.getItem("nv-side") === "collapsed";
  },
  setSideCollapsed(collapsed) {
    localStorage.setItem("nv-side", collapsed ? "collapsed" : "open");
    document.documentElement.classList.toggle("nv-side-pre", collapsed);
  },
  applyTheme(dark) {
    document.documentElement.classList.toggle("dark", dark);
    document.documentElement.style.colorScheme = dark ? "dark" : "light";
  },
  toggleTheme() {
    const dark = !document.documentElement.classList.contains("dark");
    this.applyTheme(dark);
    localStorage.setItem("nv-theme", dark ? "dark" : "light");
  },
  bindSideTips() {
    if (window.__nvSideTips) return;
    window.__nvSideTips = true;
    const tip = document.createElement("div");
    tip.className = "nv-tip";
    tip.setAttribute("role", "tooltip");
    document.body.appendChild(tip);
    let current = null;
    const hide = () => {
      tip.classList.remove("show");
      current = null;
    };
    const tipTarget = (node) => node?.closest?.("[data-tip]");
    const show = (el) => {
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
  applyDashboard() {
    const board = document.querySelector(".nv-board");
    if (!board) return;
    this.layoutDashboard(board);
    this.bindDashboard(board);
    if (!window.__nvDashResize) {
      window.__nvDashResize = true;
      window.addEventListener("resize", () => {
        const current = document.querySelector(".nv-board");
        if (current) this.layoutDashboard(current);
      });
    }
  },
  resetDashboard() {
    localStorage.removeItem("nv-dash");
    const board = document.querySelector(".nv-board");
    if (board) this.layoutDashboard(board);
  },
  readDashboard() {
    try {
      return JSON.parse(localStorage.getItem("nv-dash") || "null");
    } catch {
      return null;
    }
  },
  saveDashboard(board) {
    const layout = {};
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      layout[widget.dataset.widget] = {
        x: Math.round(parseFloat(widget.style.left) || 0),
        y: Math.round(parseFloat(widget.style.top) || 0)
      };
    });
    localStorage.setItem("nv-dash", JSON.stringify(layout));
  },
  layoutDashboard(board) {
    if (board.querySelector(".nv-widget.dragging")) return;
    const widgets = [...board.querySelectorAll(".nv-widget")];
    const stacked = window.innerWidth < 901;
    board.classList.toggle("is-stacked", stacked);
    if (stacked) {
      board.style.height = "";
      widgets.forEach((widget) => {
        widget.style.left = "";
        widget.style.top = "";
        widget.style.width = "";
      });
      return;
    }

    const width = board.clientWidth;
    const gap = 18;
    const half = Math.max(240, (width - gap) / 2);
    const saved = this.readDashboard();
    const defaults = {};
    let y = 0;
    const place = (id, x, w) => {
      const widget = widgets.find((item) => item.dataset.widget === id);
      if (!widget) return 0;
      widget.style.width = `${w}px`;
      defaults[id] = { x, y, h: widget.offsetHeight };
      return widget.offsetHeight;
    };

    y += place("recent", 0, width) + gap;
    y += place("tasks", 0, width) + gap;
    const todayH = place("today", 0, half);
    const upcoming = widgets.find((item) => item.dataset.widget === "upcoming");
    if (upcoming) upcoming.style.width = `${half}px`;
    defaults.upcoming = { x: half + gap, y, h: upcoming?.offsetHeight || 0 };

    let bottom = 0;
    widgets.forEach((widget) => {
      const id = widget.dataset.widget;
      const fallback = defaults[id] || { x: 0, y: 0 };
      const savedPos = saved?.[id];
      const w = widget.offsetWidth;
      const x = Math.max(0, Math.min(width - w, savedPos?.x ?? fallback.x));
      const top = Math.max(0, savedPos?.y ?? fallback.y);
      widget.style.left = `${x}px`;
      widget.style.top = `${top}px`;
      bottom = Math.max(bottom, top + widget.offsetHeight);
    });
    board.style.height = `${bottom + 28}px`;
  },
  bindDashboard(board) {
    if (board.dataset.dragReady === "1") return;
    board.dataset.dragReady = "1";
    const api = this;
    let drag = null;

    const onMove = (e) => {
      if (!drag) return;
      const boardRect = board.getBoundingClientRect();
      const maxX = Math.max(0, board.clientWidth - drag.widget.offsetWidth);
      const x = Math.max(0, Math.min(maxX, e.clientX - boardRect.left - drag.dx));
      const y = Math.max(0, e.clientY - boardRect.top - drag.dy);
      drag.widget.style.left = `${Math.round(x / 8) * 8}px`;
      drag.widget.style.top = `${Math.round(y / 8) * 8}px`;
      const bottom = parseFloat(drag.widget.style.top) + drag.widget.offsetHeight;
      if (bottom + 28 > board.clientHeight) board.style.height = `${bottom + 28}px`;
    };

    const onUp = () => {
      if (!drag) return;
      drag.widget.classList.remove("dragging");
      drag = null;
      api.saveDashboard(board);
      api.layoutDashboard(board);
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
    };

    board.addEventListener("pointerdown", (e) => {
      if (board.classList.contains("is-stacked") || e.button !== 0) return;
      const grip = e.target.closest(".nv-widget-grip");
      const bar = e.target.closest(".nv-widget-bar");
      if (!grip && (!bar || e.target.closest("a, button"))) return;
      const widget = e.target.closest(".nv-widget");
      if (!widget) return;
      e.preventDefault();
      const rect = widget.getBoundingClientRect();
      drag = { widget, dx: e.clientX - rect.left, dy: e.clientY - rect.top };
      widget.classList.add("dragging");
      widget.setPointerCapture?.(e.pointerId);
      window.addEventListener("pointermove", onMove);
      window.addEventListener("pointerup", onUp);
    });
  },
  watchTheme() {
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
      if (e.key !== "nv-theme") return;
      const stored = localStorage.getItem("nv-theme");
      const dark = stored ? stored === "dark" : media.matches;
      api.applyTheme(dark);
    });
  },
  autosize(el) {
    if (!el) return;
    el.style.height = "auto";
    el.style.height = el.scrollHeight + "px";
  },
  landInit() {
    const nav = document.querySelector(".nv-land-nav");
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
    root.classList.add("is-motion");
    const io = new IntersectionObserver((entries) => {
      for (const entry of entries) {
        if (!entry.isIntersecting) continue;
        entry.target.classList.add("in");
        io.unobserve(entry.target);
      }
    }, { rootMargin: "0px 0px -8% 0px", threshold: 0.12 });
    root.querySelectorAll("[data-reveal]").forEach((el) => io.observe(el));

    const desk = root.querySelector(".nv-desk");
    if (desk) {
      root.addEventListener("pointermove", (e) => {
        const x = (e.clientX / window.innerWidth - 0.5) * 16;
        const y = (e.clientY / window.innerHeight - 0.5) * 12;
        desk.style.transform = `translate(${x}px, ${y}px)`;
      });
    }
  }
};
