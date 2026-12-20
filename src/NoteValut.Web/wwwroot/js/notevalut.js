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
    if (window.noteValutMotion && typeof window.noteValutMotion.dashboard === "function") {
      window.noteValutMotion.dashboard();
    }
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
    layout.__board = Math.round(board.clientWidth);
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      layout[widget.dataset.widget] = {
        x: Math.round(parseFloat(widget.style.left) || 0),
        y: Math.round(parseFloat(widget.style.top) || 0),
        w: Math.round(widget.offsetWidth)
      };
    });
    localStorage.setItem("nv-dash", JSON.stringify(layout));
  },
  layoutDashboard(board) {
    if (board.querySelector(".nv-widget.dragging, .nv-widget.resizing")) return;
    const widgets = [...board.querySelectorAll(".nv-widget")];
    const stacked = window.innerWidth < 901;
    board.classList.toggle("is-stacked", stacked);
    if (stacked) {
      board.style.height = "";
      widgets.forEach((widget) => {
        widget.style.left = "";
        widget.style.top = "";
        widget.style.width = "";
        widget.style.height = "";
      });
      return;
    }

    const width = board.clientWidth;
    const gap = this.dashGap;
    const half = Math.max(240, (width - gap) / 2);
    const minW = Math.min(280, width);
    const stored = this.readDashboard();
    const estimatedBoard = stored?.__board || Math.max(0, ...Object.values(stored || {}).filter((item) => item && typeof item === "object").map((item) => (item.x || 0) + (item.w || 0)));
    const saved = this.scaleDashboard(stored && !stored.__board && estimatedBoard ? { ...stored, __board: estimatedBoard } : stored, width);
    const defaults = {};
    const defaultWidth = (id) => (id === "today" || id === "upcoming" ? half : width);
    widgets.forEach((widget) => {
      const id = widget.dataset.widget;
      const savedW = stored?.[id]?.w;
      const prevBoard = stored?.__board;
      let w = defaultWidth(id);
      if (savedW && prevBoard) {
        if (Math.abs(savedW - prevBoard) < 8) w = width;
        else if (Math.abs(savedW * 2 + gap - prevBoard) < 20) w = half;
        else w = saved?.[id]?.w || savedW;
      } else if (savedW && (id === "today" || id === "upcoming")) {
        w = half;
      } else if (savedW) {
        w = width;
      }
      widget.style.width = `${Math.max(minW, Math.min(width, w))}px`;
    });

    let y = 0;
    const place = (id, x) => {
      const widget = widgets.find((item) => item.dataset.widget === id);
      if (!widget) return 0;
      defaults[id] = { x, y, h: widget.offsetHeight };
      return widget.offsetHeight;
    };

    y += place("recent", 0) + gap;
    y += place("tasks", 0) + gap;
    place("today", 0);
    defaults.upcoming = {
      x: half + gap,
      y,
      h: widgets.find((item) => item.dataset.widget === "upcoming")?.offsetHeight || 0
    };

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
    if (this.separateDashboard(board)) this.saveDashboard(board);
    widgets.forEach((widget) => {
      bottom = Math.max(bottom, (parseFloat(widget.style.top) || 0) + widget.offsetHeight);
    });
    this.sizeDashboard(board, bottom);
    this.saveDashboard(board);
  },
  dashGap: 16,
  scaleDashboard(saved, width) {
    if (!saved || !saved.__board || Math.abs(saved.__board - width) < 2) return saved;
    const scale = width / saved.__board;
    const next = { __board: width };
    Object.keys(saved).forEach((id) => {
      if (id === "__board" || !saved[id] || typeof saved[id] !== "object") return;
      next[id] = {
        x: Math.round((saved[id].x || 0) * scale),
        y: saved[id].y || 0,
        w: Math.round((saved[id].w || width) * scale)
      };
    });
    return next;
  },
  pushDashboard(board, pinned) {
    const gap = this.dashGap;
    const width = board.clientWidth;
    const others = [...board.querySelectorAll(".nv-widget")].filter((widget) => widget !== pinned && !widget.classList.contains("dragging"));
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
      return this.boxesClear(box, this.widgetBox(other), gap);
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
  separateDashboard(board) {
    const gap = this.dashGap;
    const widgets = [...board.querySelectorAll(".nv-widget")];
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
    const layout = {};
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      layout[widget.dataset.widget] = {
        x: parseFloat(widget.style.left) || 0,
        y: parseFloat(widget.style.top) || 0,
        w: widget.offsetWidth,
        h: widget.offsetHeight
      };
    });
    return layout;
  },
  restoreDashboard(board, layout, except) {
    board.querySelectorAll(".nv-widget").forEach((widget) => {
      if (widget === except) return;
      const pos = layout[widget.dataset.widget];
      if (!pos) return;
      widget.style.left = `${pos.x}px`;
      widget.style.top = `${pos.y}px`;
    });
  },
  dropTarget(board, dragged, layout) {
    const box = this.widgetBox(dragged);
    const cx = box.x + box.w / 2;
    const cy = box.y + box.h / 2;
    let best = null;
    let bestArea = 0;
    board.querySelectorAll(".nv-widget").forEach((other) => {
      if (other === dragged) return;
      const slot = layout[other.dataset.widget];
      if (!slot) return;
      const ox = Math.max(0, Math.min(box.x + box.w, slot.x + slot.w) - Math.max(box.x, slot.x));
      const oy = Math.max(0, Math.min(box.y + box.h, slot.y + slot.h) - Math.max(box.y, slot.y));
      const area = ox * oy;
      const inside = cx >= slot.x && cx <= slot.x + slot.w && cy >= slot.y && cy <= slot.y + slot.h;
      if ((inside || area > Math.min(box.w * box.h, slot.w * slot.h) * 0.42) && area > bestArea) {
        best = other;
        bestArea = area;
      }
    });
    return best;
  },
  bindDashboard(board) {
    if (board.dataset.dragReady === "1") return;
    board.dataset.dragReady = "1";
    const api = this;
    let drag = null;
    let pending = null;
    let resize = null;
    let listening = false;
    let pointer = null;
    let scrollTick = 0;
    const stage = board.closest(".nv-stage");
    const slot = board.querySelector(".nv-widget-slot");
    if (!slot) return;

    const growBoard = () => {
      let bottom = 0;
      board.querySelectorAll(".nv-widget").forEach((widget) => {
        bottom = Math.max(bottom, (parseFloat(widget.style.top) || 0) + widget.offsetHeight);
      });
      api.sizeDashboard(board, bottom);
    };

    const showSlot = (x, y, w, h) => {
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
        const from = drag.start[drag.widget.dataset.widget];
        const to = drag.start[target.dataset.widget];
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

    const placeDrag = (e) => {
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

    const onMove = (e) => {
      pointer = e;
      if (pending && !drag) {
        if (Math.hypot(e.clientX - pending.x, e.clientY - pending.y) < 6) return;
        beginDrag(e);
      }
      if (resize) {
        const maxW = Math.max(240, board.clientWidth - resize.left);
        let next = Math.round(Math.max(Math.min(280, maxW), Math.min(maxW, resize.startW + (e.clientX - resize.startX))) / 8) * 8;
        const left = parseFloat(resize.widget.style.left) || 0;
        const top = parseFloat(resize.widget.style.top) || 0;
        const minW = Math.min(280, maxW);
        resize.widget.style.width = `${next}px`;
        while (next > minW && !api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
          next -= 8;
          resize.widget.style.width = `${next}px`;
        }
        if (!api.fitsDashboard(board, resize.widget, left, top, resize.widget.offsetWidth)) {
          resize.widget.style.width = `${resize.w}px`;
        } else {
          resize.w = resize.widget.offsetWidth;
        }
        growBoard();
      } else {
        placeDrag(e);
      }
      if (!scrollTick) scrollTick = requestAnimationFrame(autoScroll);
    };

    const finishDrag = (cancel) => {
      if (!drag) return;
      const widget = drag.widget;
      widget.classList.remove("dragging");
      board.classList.remove("is-reordering");
      document.body.classList.remove("nv-dash-drag");
      slot.hidden = true;
      if (cancel) {
        api.restoreDashboard(board, drag.start);
        widget.style.left = `${drag.start[widget.dataset.widget].x}px`;
        widget.style.top = `${drag.start[widget.dataset.widget].y}px`;
      } else if (drag.target) {
        const dest = drag.start[drag.target.dataset.widget];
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
      resize?.widget.classList.remove("resizing");
      resize = null;
      pending = null;
      pointer = null;
      if (scrollTick) cancelAnimationFrame(scrollTick);
      scrollTick = 0;
      api.saveDashboard(board);
      api.layoutDashboard(board);
      unlisten();
    };

    const onKey = (e) => {
      if (e.key !== "Escape" || !drag) return;
      finishDrag(true);
      pending = null;
      pointer = null;
      api.saveDashboard(board);
      unlisten();
    };

    const beginDrag = (e) => {
      if (!pending || drag) return;
      const widget = pending.widget;
      const rect = widget.getBoundingClientRect();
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
      widget.setPointerCapture?.(e.pointerId);
      placeDrag(e);
    };

    const start = (e) => {
      if (drag || resize || pending || board.classList.contains("is-stacked") || e.button !== 0) return;
      const widget = e.target.closest(".nv-widget");
      if (!widget) return;
      const handle = e.target.closest(".nv-widget-resize");
      if (handle) {
        e.preventDefault();
        resize = {
          widget,
          left: parseFloat(widget.style.left) || 0,
          startX: e.clientX,
          startW: widget.offsetWidth,
          w: widget.offsetWidth
        };
        widget.classList.add("resizing");
        listen();
        return;
      }
      const grip = e.target.closest(".nv-widget-grip");
      const bar = e.target.closest(".nv-widget-bar");
      if (!grip && (!bar || e.target.closest("a, button"))) return;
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
    board.addEventListener("dragstart", (e) => e.preventDefault());
    window.addEventListener("keydown", onKey);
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
