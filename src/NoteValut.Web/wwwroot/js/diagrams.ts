import {
  PanOnScrollMode,
  Position,
  XYPanZoom,
  getBezierPath,
  getNodesBounds,
  getViewportForBounds,
  type Viewport
} from "@xyflow/system";

(function () {
  type NodeKind = "start" | "step" | "decision" | "data" | "note" | "end";
  type NodeTone = "plain" | "work" | "health" | "warn";

  type FlowNode = {
    id: string;
    type: NodeKind;
    position: { x: number; y: number };
    data: { label: string; tone: NodeTone };
    width?: number;
    height?: number;
  };

  type FlowEdge = {
    id: string;
    source: string;
    target: string;
    label?: string;
  };

  type InkColor = "ink" | "work" | "health" | "warn";
  type DrawTool = "select" | "pen" | "eraser";

  type FlowStroke = {
    id: string;
    color: InkColor;
    width: number;
    points: [number, number][];
  };

  type FlowGraph = {
    nodes: FlowNode[];
    edges: FlowEdge[];
    strokes: FlowStroke[];
    viewport: Viewport;
  };

  type DiagramDto = {
    id: string;
    title: string;
    graph: string;
    updatedAt: string;
  };

  type DragState = {
    id: string;
    dx: number;
    dy: number;
    moved: boolean;
  };

  type LinkState = {
    source: string;
    x: number;
    y: number;
  };

  const nodeKinds: NodeKind[] = ["start", "step", "decision", "data", "note", "end"];
  const tones: NodeTone[] = ["plain", "work", "health", "warn"];
  const inks: InkColor[] = ["ink", "work", "health", "warn"];
  const inkWidths = [2.5, 4.5, 8];
  const grid = 22;
  const strokeMax = 240;
  const pointMax = 800;

  const kinds: Record<NodeKind, { width: number; height: number }> = {
    start: { width: 148, height: 48 },
    step: { width: 188, height: 58 },
    decision: { width: 168, height: 72 },
    data: { width: 188, height: 58 },
    note: { width: 176, height: 68 },
    end: { width: 148, height: 48 }
  };

  function kindLabel(type: NodeKind) {
    if (type === "start") return window.nvT("js.startKind");
    if (type === "decision") return window.nvT("js.decision");
    if (type === "data") return window.nvT("js.dataNode");
    if (type === "note") return window.nvT("js.noteNode");
    if (type === "end") return window.nvT("js.endNode");
    return window.nvT("js.step");
  }

  function toneLabel(tone: NodeTone) {
    if (tone === "work") return window.nvT("js.toneWork");
    if (tone === "health") return window.nvT("js.toneHealth");
    if (tone === "warn") return window.nvT("js.toneWarn");
    return window.nvT("js.tonePlain");
  }

  function asKind(value: unknown): NodeKind {
    return nodeKinds.includes(value as NodeKind) ? value as NodeKind : "step";
  }

  function asTone(value: unknown): NodeTone {
    return tones.includes(value as NodeTone) ? value as NodeTone : "plain";
  }

  const state = {
    host: null as HTMLElement | null,
    id: "",
    title: window.nvT?.("js.untitled") || "Untitled",
    graph: emptyGraph(),
    selected: null as string | null,
    selectedEdge: null as string | null,
    editing: null as string | null,
    status: window.nvT?.("js.saved") || "Saved",
    dirty: false,
    saving: false,
    saveTimer: 0,
    panZoom: null as ReturnType<typeof XYPanZoom> | null,
    drag: null as DragState | null,
    link: null as LinkState | null,
    viewport: { x: 24, y: 24, zoom: 1 } as Viewport,
    snap: true,
    history: [] as string[],
    future: [] as string[],
    tool: "pen" as DrawTool,
    ink: "ink" as InkColor,
    inkWidth: 4.5,
    stroke: null as FlowStroke | null,
    erasing: false,
    erased: false,
    space: false
  };

  function emptyGraph(): FlowGraph {
    return {
      nodes: [],
      edges: [],
      strokes: [],
      viewport: { x: 24, y: 24, zoom: 1 }
    };
  }

  function asInk(value: unknown): InkColor {
    return inks.includes(value as InkColor) ? value as InkColor : "ink";
  }

  function roundCoord(value: number) {
    return Math.round(value * 10) / 10;
  }

  function readPoint(value: unknown): [number, number] | null {
    if (Array.isArray(value) && value.length >= 2) {
      const x = Number(value[0]);
      const y = Number(value[1]);
      return Number.isFinite(x) && Number.isFinite(y) ? [roundCoord(x), roundCoord(y)] : null;
    }
    if (value && typeof value === "object" && "x" in value && "y" in value) {
      const point = value as { x: unknown; y: unknown };
      const x = Number(point.x);
      const y = Number(point.y);
      return Number.isFinite(x) && Number.isFinite(y) ? [roundCoord(x), roundCoord(y)] : null;
    }
    return null;
  }

  function uid() {
    return crypto.randomUUID();
  }

  function icon(name: string) {
    return window.noteValutIcons?.svg(name) || "";
  }

  function escapeHtml(value: string) {
    return value
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;");
  }

  async function api<T>(path: string, options?: RequestInit): Promise<T> {
    const response = await fetch(path, {
      credentials: "same-origin",
      headers: { "Content-Type": "application/json", ...(options?.headers || {}) },
      ...options
    });
    if (response.status === 204) return null as T;
    const text = await response.text();
    const data = text ? JSON.parse(text) as { errors?: string[]; error?: string } : null;
    if (!response.ok) {
      throw new Error(window.nvErr(data?.errors?.[0] || data?.error || window.nvT("js.diagramSave")));
    }
    return data as T;
  }

  function parseGraph(raw: string): FlowGraph {
    try {
      const parsed = JSON.parse(raw) as Partial<FlowGraph>;
      const nodes = Array.isArray(parsed.nodes) ? parsed.nodes.flatMap((node) => {
        if (!node || typeof node.id !== "string" || !node.position) return [];
        const type = asKind(node.type);
        return [{
          id: node.id,
          type,
          position: { x: Number(node.position.x) || 0, y: Number(node.position.y) || 0 },
          data: {
            label: String(node.data?.label || kindLabel(type)).slice(0, 80),
            tone: asTone((node.data as { tone?: unknown } | undefined)?.tone)
          }
        }];
      }) : [];
      const ids = new Set(nodes.map((node) => node.id));
      const edges = Array.isArray(parsed.edges) ? parsed.edges.flatMap((edge) => {
        if (!edge || typeof edge.source !== "string" || typeof edge.target !== "string") return [];
        if (!ids.has(edge.source) || !ids.has(edge.target) || edge.source === edge.target) return [];
        const label = typeof edge.label === "string" ? edge.label.slice(0, 40) : "";
        return [{ id: typeof edge.id === "string" ? edge.id : uid(), source: edge.source, target: edge.target, label }];
      }) : [];
      const strokes = Array.isArray((parsed as { strokes?: unknown }).strokes)
        ? ((parsed as { strokes: unknown[] }).strokes).flatMap((stroke) => {
          if (!stroke || typeof stroke !== "object") return [];
          const item = stroke as { id?: unknown; color?: unknown; width?: unknown; points?: unknown };
          const points = Array.isArray(item.points) ? item.points.flatMap((point) => {
            const parsedPoint = readPoint(point);
            return parsedPoint ? [parsedPoint] : [];
          }).slice(0, pointMax) : [];
          if (points.length === 0) return [];
          const width = Number(item.width);
          return [{
            id: typeof item.id === "string" ? item.id : uid(),
            color: asInk(item.color),
            width: Number.isFinite(width) ? Math.min(16, Math.max(1, width)) : 4.5,
            points
          }];
        }).slice(0, strokeMax)
        : [];
      const viewport = parsed.viewport && typeof parsed.viewport.zoom === "number"
        ? { x: Number(parsed.viewport.x) || 0, y: Number(parsed.viewport.y) || 0, zoom: parsed.viewport.zoom }
        : { x: 24, y: 24, zoom: 1 };
      return { nodes, edges, strokes, viewport };
    } catch {
      return emptyGraph();
    }
  }

  function serialize() {
    state.graph.viewport = { ...state.viewport };
    return JSON.stringify({
      nodes: state.graph.nodes.map((node) => ({
        id: node.id,
        type: node.type,
        position: node.position,
        data: { label: node.data.label, tone: node.data.tone }
      })),
      edges: state.graph.edges.map((edge) => ({
        id: edge.id,
        source: edge.source,
        target: edge.target,
        label: edge.label || ""
      })),
      strokes: state.graph.strokes.map((stroke) => ({
        id: stroke.id,
        color: stroke.color,
        width: stroke.width,
        points: stroke.points
      })),
      viewport: state.graph.viewport
    });
  }

  function snapshot() {
    return JSON.stringify({
      title: state.title,
      nodes: state.graph.nodes.map((node) => ({
        id: node.id,
        type: node.type,
        position: { ...node.position },
        data: { ...node.data }
      })),
      edges: state.graph.edges.map((edge) => ({ ...edge })),
      strokes: state.graph.strokes.map((stroke) => ({
        id: stroke.id,
        color: stroke.color,
        width: stroke.width,
        points: stroke.points.map((point) => [point[0], point[1]] as [number, number])
      }))
    });
  }

  function restore(raw: string) {
    const parsed = JSON.parse(raw) as { title?: string; nodes?: FlowNode[]; edges?: FlowEdge[]; strokes?: FlowStroke[] };
    if (typeof parsed.title === "string") state.title = parsed.title;
    state.graph.nodes = Array.isArray(parsed.nodes) ? parsed.nodes : [];
    state.graph.edges = Array.isArray(parsed.edges) ? parsed.edges : [];
    state.graph.strokes = Array.isArray(parsed.strokes) ? parsed.strokes : [];
    state.selected = null;
    state.selectedEdge = null;
    state.editing = null;
    const title = state.host?.querySelector<HTMLInputElement>("[data-flow-title]");
    if (title) title.value = state.title;
  }

  function pushHistory() {
    state.history.push(snapshot());
    if (state.history.length > 40) state.history.shift();
    state.future = [];
    syncHistoryButtons();
  }

  function undo() {
    const previous = state.history.pop();
    if (!previous) return;
    state.future.push(snapshot());
    restore(previous);
    markDirty();
    render();
  }

  function redo() {
    const next = state.future.pop();
    if (!next) return;
    state.history.push(snapshot());
    restore(next);
    markDirty();
    render();
  }

  function nodeSize(node: FlowNode) {
    const kind = kinds[node.type];
    return { width: node.width || kind.width, height: node.height || kind.height };
  }

  function handlePoint(node: FlowNode, side: "left" | "right") {
    const size = nodeSize(node);
    return {
      x: side === "left" ? node.position.x : node.position.x + size.width,
      y: node.position.y + size.height / 2
    };
  }

  function pane() {
    return state.host?.querySelector(".nv-flow-pane") as HTMLElement | null;
  }

  function toFlow(clientX: number, clientY: number) {
    const box = pane()?.getBoundingClientRect();
    if (!box) return { x: 0, y: 0 };
    return {
      x: (clientX - box.left - state.viewport.x) / state.viewport.zoom,
      y: (clientY - box.top - state.viewport.y) / state.viewport.zoom
    };
  }

  function snapValue(value: number) {
    return state.snap ? Math.round(value / grid) * grid : value;
  }

  function markDirty() {
    state.dirty = true;
    state.status = window.nvT("js.unsaved");
    const status = state.host?.querySelector("[data-flow-status]");
    if (status) status.textContent = state.status;
    window.clearTimeout(state.saveTimer);
    state.saveTimer = window.setTimeout(() => { void save(); }, 450);
  }

  async function save() {
    if (!state.id || state.saving || !state.dirty) return;
    state.saving = true;
    state.status = window.nvT("js.saving");
    const status = state.host?.querySelector("[data-flow-status]");
    if (status) status.textContent = state.status;
    try {
      const graph = serialize();
      if (graph.length > 800000) {
        throw new Error(window.nvT("js.inkFull"));
      }
      const saved = await api<DiagramDto>(`/api/diagrams/${state.id}`, {
        method: "PUT",
        body: JSON.stringify({ title: state.title, graph })
      });
      state.title = saved.title;
      state.dirty = false;
      state.status = window.nvT("js.savedAt", new Date().toLocaleTimeString(window.__nvI18n?.lang === "sk" ? "sk-SK" : "en-GB", { hour: "2-digit", minute: "2-digit" }));
      document.title = `${state.title} · Note-Valut`;
    } catch (error) {
      state.status = window.nvT("js.couldNotSave");
      window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("js.diagramSave")));
    } finally {
      state.saving = false;
      const next = state.host?.querySelector("[data-flow-status]");
      if (next) next.textContent = state.status;
      if (state.dirty) markDirty();
    }
  }

  function edgeGeometry(edge: FlowEdge) {
    const source = state.graph.nodes.find((node) => node.id === edge.source);
    const target = state.graph.nodes.find((node) => node.id === edge.target);
    if (!source || !target) return null;
    const from = handlePoint(source, "right");
    const to = handlePoint(target, "left");
    const [path, labelX, labelY] = getBezierPath({
      sourceX: from.x,
      sourceY: from.y,
      sourcePosition: Position.Right,
      targetX: to.x,
      targetY: to.y,
      targetPosition: Position.Left
    });
    return { path, labelX, labelY };
  }

  function previewPath() {
    if (!state.link) return "";
    const source = state.graph.nodes.find((node) => node.id === state.link?.source);
    if (!source) return "";
    const from = handlePoint(source, "right");
    const [path] = getBezierPath({
      sourceX: from.x,
      sourceY: from.y,
      sourcePosition: Position.Right,
      targetX: state.link.x,
      targetY: state.link.y,
      targetPosition: Position.Left
    });
    return path;
  }

  function applyViewport() {
    const layer = state.host?.querySelector(".nv-flow-viewport") as HTMLElement | null;
    const surface = pane();
    if (!layer || !surface) return;
    layer.style.transform = `translate(${state.viewport.x}px, ${state.viewport.y}px) scale(${state.viewport.zoom})`;
    const gap = 22 * state.viewport.zoom;
    surface.style.backgroundSize = `${gap}px ${gap}px`;
    surface.style.backgroundPosition = `${state.viewport.x}px ${state.viewport.y}px`;
  }

  function drawEdges() {
    const svg = state.host?.querySelector(".nv-flow-edges");
    if (!svg) return;
    const links = state.graph.edges.map((edge) => {
      const geometry = edgeGeometry(edge);
      if (!geometry) return "";
      const selected = state.selectedEdge === edge.id ? " selected" : "";
      const label = edge.label
        ? `<g class="nv-flow-edge-label" transform="translate(${geometry.labelX} ${geometry.labelY})"><rect x="${-Math.max(18, edge.label.length * 4)}" y="-11" width="${Math.max(36, edge.label.length * 8)}" height="22" rx="6"></rect><text text-anchor="middle" dominant-baseline="middle">${escapeHtml(edge.label)}</text></g>`
        : "";
      return `<g class="nv-flow-edge${selected}" data-edge="${edge.id}"><path class="nv-flow-edge-hit" d="${geometry.path}"></path><path d="${geometry.path}"></path>${label}</g>`;
    }).join("");
    const preview = state.link ? `<path class="nv-flow-preview" d="${previewPath()}"></path>` : "";
    svg.innerHTML = `<defs><marker id="nv-flow-arrow" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M 0 0 L 10 5 L 0 10 z"></path></marker></defs>${links}${preview}`;
  }

  function strokePath(points: [number, number][]) {
    if (points.length === 0) return "";
    if (points.length === 1) return `M ${points[0][0]} ${points[0][1]} l 0.1 0`;
    return points.map((point, index) => `${index === 0 ? "M" : "L"} ${point[0]} ${point[1]}`).join(" ");
  }

  function strokeMarkup(stroke: FlowStroke) {
    return `<path class="ink-${stroke.color}" d="${strokePath(stroke.points)}" stroke-width="${stroke.width}"></path>`;
  }

  function drawInk() {
    const svg = state.host?.querySelector(".nv-flow-ink");
    if (!svg) return;
    const live = state.stroke ? strokeMarkup(state.stroke) : "";
    svg.innerHTML = state.graph.strokes.map(strokeMarkup).join("") + live;
  }

  function syncEmptyHint() {
    const paneEl = pane();
    if (!paneEl) return;
    const empty = state.graph.nodes.length === 0 && state.graph.strokes.length === 0 && !state.stroke;
    let hint = paneEl.querySelector(".nv-flow-empty");
    if (empty && !hint) {
      hint = document.createElement("p");
      hint.className = "nv-flow-empty";
      hint.textContent = window.nvT("js.diagramEmpty");
      paneEl.append(hint);
    } else if (!empty) {
      hint?.remove();
    }
  }

  function syncToolButtons() {
    state.host?.querySelectorAll<HTMLElement>("[data-tool]").forEach((button) => {
      button.classList.toggle("on", button.dataset.tool === state.tool);
    });
    state.host?.querySelectorAll<HTMLElement>("[data-ink]").forEach((button) => {
      button.classList.toggle("on", button.dataset.ink === state.ink);
    });
    state.host?.querySelectorAll<HTMLElement>("[data-ink-width]").forEach((button) => {
      button.classList.toggle("on", Number(button.dataset.inkWidth) === state.inkWidth);
    });
    const surface = pane();
    surface?.classList.toggle("draw", state.tool === "pen" && !state.space);
    surface?.classList.toggle("erase", state.tool === "eraser" && !state.space);
  }

  function setTool(tool: DrawTool) {
    state.tool = tool;
    state.stroke = null;
    state.erasing = false;
    syncToolButtons();
    bindPanZoom();
  }

  function renderNodes() {
    const layer = state.host?.querySelector(".nv-flow-nodes");
    if (!layer) return;
    layer.innerHTML = state.graph.nodes.map((node) => {
      const size = nodeSize(node);
      const selected = state.selected === node.id ? " selected" : "";
      const label = state.editing === node.id
        ? `<input class="nv-flow-label nv-flow-nowheel nv-flow-nopan" data-rename="${node.id}" maxlength="80" value="${escapeHtml(node.data.label)}" />`
        : `<span class="nv-flow-label">${escapeHtml(node.data.label)}</span>`;
      const target = node.type === "start"
        ? ""
        : `<button type="button" class="nv-flow-handle target nv-flow-nopan" data-handle="target" data-node="${node.id}" aria-label="${window.nvT("js.connectIn", escapeHtml(node.data.label))}"></button>`;
      const source = node.type === "end"
        ? ""
        : `<button type="button" class="nv-flow-handle source nv-flow-nopan" data-handle="source" data-node="${node.id}" aria-label="${window.nvT("js.connectOut", escapeHtml(node.data.label))}"></button>`;
      return `<article class="nv-flow-node ${node.type} tone-${node.data.tone}${selected} nv-flow-nopan" data-node="${node.id}" style="width:${size.width}px;height:${size.height}px;transform:translate(${node.position.x}px, ${node.position.y}px)">
        ${target}
        ${label}
        ${source}
      </article>`;
    }).join("");
    if (state.editing) {
      const input = layer.querySelector<HTMLInputElement>(`[data-rename="${state.editing}"]`);
      input?.focus();
      input?.select();
    }
  }

  function inspectorHtml() {
    const node = state.graph.nodes.find((item) => item.id === state.selected);
    const edge = state.graph.edges.find((item) => item.id === state.selectedEdge);
    if (!node && !edge) {
      return `<p class="nv-flow-side-kicker">${window.nvT("js.inspect")}</p><p class="nv-flow-side-empty">${window.nvT("js.inspectEmpty")}</p>`;
    }
    if (edge) {
      return `<p class="nv-flow-side-kicker">${window.nvT("js.inspect")}</p>
        <label>${window.nvT("js.edgeLabel")}<input class="nv-flow-nowheel nv-flow-nopan" data-inspect-edge maxlength="40" value="${escapeHtml(edge.label || "")}" /></label>
        <div class="nv-flow-side-row">
          <button type="button" data-edge-preset="yes">${window.nvT("js.edgeYes")}</button>
          <button type="button" data-edge-preset="no">${window.nvT("js.edgeNo")}</button>
        </div>`;
    }
    return `<p class="nv-flow-side-kicker">${window.nvT("js.inspect")}</p>
      <label>${window.nvT("js.nodeLabel")}<input class="nv-flow-nowheel nv-flow-nopan" data-inspect-label maxlength="80" value="${escapeHtml(node!.data.label)}" /></label>
      <label>${window.nvT("js.nodeType")}
        <select class="nv-flow-nowheel nv-flow-nopan" data-inspect-type>
          ${nodeKinds.map((kind) => `<option value="${kind}" ${kind === node!.type ? "selected" : ""}>${kindLabel(kind)}</option>`).join("")}
        </select>
      </label>
      <p class="nv-flow-side-label">${window.nvT("js.tone")}</p>
      <div class="nv-flow-tones">
        ${tones.map((tone) => `<button type="button" class="tone-${tone}${node!.data.tone === tone ? " on" : ""}" data-tone="${tone}" aria-label="${toneLabel(tone)}"></button>`).join("")}
      </div>`;
  }

  function refreshInspector(force = false) {
    const side = state.host?.querySelector(".nv-flow-side");
    if (!side) return;
    const active = document.activeElement as HTMLElement | null;
    if (!force && active && side.contains(active) && active.matches("input, select")) return;
    side.innerHTML = inspectorHtml();
  }

  function measureNodes() {
    state.host?.querySelectorAll<HTMLElement>("[data-node].nv-flow-node").forEach((el) => {
      const node = state.graph.nodes.find((item) => item.id === el.dataset.node);
      if (!node) return;
      node.width = el.offsetWidth;
      node.height = el.offsetHeight;
    });
  }

  function syncHistoryButtons() {
    const undoBtn = state.host?.querySelector<HTMLButtonElement>("[data-undo]");
    const redoBtn = state.host?.querySelector<HTMLButtonElement>("[data-redo]");
    if (undoBtn) undoBtn.disabled = state.history.length === 0;
    if (redoBtn) redoBtn.disabled = state.future.length === 0;
  }

  function render() {
    if (!state.host) return;
    const viewport = state.viewport;
    state.host.innerHTML = `
      <header class="nv-flow-bar">
        <div class="nv-flow-lead">
          <a class="nv-flow-back" href="/diagrams">${window.nvT("js.diagrams")}</a>
          <input class="nv-flow-title nv-flow-nowheel" data-flow-title maxlength="200" value="${escapeHtml(state.title)}" aria-label="${window.nvT("js.diagramTitle")}" />
          <span class="nv-flow-status" data-flow-status>${escapeHtml(state.status)}</span>
        </div>
        <div class="nv-flow-tools">
          <div class="nv-flow-tools-group">
            <button type="button" data-tool="select" class="${state.tool === "select" ? "on" : ""}">${icon("mouse-pointer-2")} ${window.nvT("js.selectTool")}</button>
            <button type="button" data-tool="pen" class="${state.tool === "pen" ? "on" : ""}">${icon("pencil")} ${window.nvT("js.drawTool")}</button>
            <button type="button" data-tool="eraser" class="${state.tool === "eraser" ? "on" : ""}">${icon("eraser")} ${window.nvT("js.eraseTool")}</button>
          </div>
          <div class="nv-flow-tools-group nv-flow-inks" role="group" aria-label="${window.nvT("js.ink")}">
            ${inks.map((color) => `<button type="button" class="ink-${color}${state.ink === color ? " on" : ""}" data-ink="${color}" aria-label="${window.nvT("js.ink")} ${color}"></button>`).join("")}
            ${inkWidths.map((width, index) => `<button type="button" class="${state.inkWidth === width ? "on" : ""}" data-ink-width="${width}" aria-label="${window.nvT(index === 0 ? "js.inkThin" : index === 1 ? "js.inkMid" : "js.inkBold")}"><span style="width:${width + 4}px;height:${width + 4}px"></span></button>`).join("")}
          </div>
          <div class="nv-flow-tools-group">
            <button type="button" data-add="start">${window.nvT("js.startKind")}</button>
            <button type="button" data-add="step">${icon("plus")} ${window.nvT("js.step")}</button>
            <button type="button" data-add="decision">${window.nvT("js.decision")}</button>
            <button type="button" data-add="data">${window.nvT("js.dataNode")}</button>
            <button type="button" data-add="note">${window.nvT("js.noteNode")}</button>
            <button type="button" data-add="end">${window.nvT("js.endNode")}</button>
          </div>
          <div class="nv-flow-tools-group">
            <button type="button" data-undo ${state.history.length ? "" : "disabled"}>${icon("undo-2")}</button>
            <button type="button" data-redo ${state.future.length ? "" : "disabled"}>${icon("redo-2")}</button>
            <button type="button" data-duplicate ${state.selected ? "" : "disabled"}>${window.nvT("js.duplicate")}</button>
          </div>
          <div class="nv-flow-tools-group">
            <button type="button" data-zoom="out" aria-label="${window.nvT("js.zoomOut")}">${icon("zoom-out")}</button>
            <button type="button" data-zoom="in" aria-label="${window.nvT("js.zoomIn")}">${icon("zoom-in")}</button>
            <button type="button" data-zoom="reset">${window.nvT("js.zoomReset")}</button>
            <button type="button" data-snap class="${state.snap ? "on" : ""}">${window.nvT("js.snap")}</button>
            <button type="button" data-fit>${window.nvT("js.fit")}</button>
          </div>
          <button type="button" data-export>${icon("download")} ${window.nvT("js.exportDiagram")}</button>
          <button type="button" data-delete-selection ${state.selected || state.selectedEdge ? "" : "disabled"}>${window.nvT("js.delete")}</button>
          <button type="button" class="nv-flow-danger" data-delete-diagram>${window.nvT("js.deleteDiagram")}</button>
        </div>
      </header>
      <div class="nv-flow-stage">
        <div class="nv-flow-pane">
          <div class="nv-flow-viewport">
            <svg class="nv-flow-edges" aria-hidden="true"></svg>
            <svg class="nv-flow-ink" aria-hidden="true"></svg>
            <div class="nv-flow-nodes"></div>
          </div>
          ${state.graph.nodes.length === 0 && state.graph.strokes.length === 0 ? `<p class="nv-flow-empty">${window.nvT("js.diagramEmpty")}</p>` : ""}
        </div>
        <aside class="nv-flow-side nv-flow-nowheel nv-flow-nopan"></aside>
      </div>`;
    state.viewport = viewport;
    renderNodes();
    measureNodes();
    drawEdges();
    drawInk();
    refreshInspector(true);
    applyViewport();
    syncToolButtons();
    bindPanZoom();
  }

  function bindPanZoom() {
    const surface = pane();
    if (!surface) return;
    state.panZoom?.destroy();
    state.panZoom = XYPanZoom({
      domNode: surface,
      minZoom: 0.35,
      maxZoom: 2.2,
      viewport: state.viewport,
      translateExtent: [[-5000, -5000], [5000, 5000]],
      onDraggingChange: (dragging) => surface.classList.toggle("dragging", dragging)
    });
    state.panZoom.update({
      noWheelClassName: "nv-flow-nowheel",
      noPanClassName: "nv-flow-nopan",
      preventScrolling: true,
      panOnScroll: false,
      panOnDrag: state.tool === "select" || state.space,
      panOnScrollMode: PanOnScrollMode.Free,
      panOnScrollSpeed: 0.5,
      userSelectionActive: false,
      zoomOnPinch: true,
      zoomOnScroll: true,
      zoomOnDoubleClick: false,
      zoomActivationKeyPressed: false,
      lib: "note-valut",
      onTransformChange: ([x, y, zoom]) => {
        state.viewport = { x, y, zoom };
        applyViewport();
      },
      connectionInProgress: Boolean(state.link),
      paneDragThreshold: 1
    });
    void state.panZoom.setViewport(state.viewport);
  }

  function refreshCanvas() {
    renderNodes();
    measureNodes();
    drawEdges();
    drawInk();
    syncEmptyHint();
    refreshInspector();
    const del = state.host?.querySelector<HTMLButtonElement>("[data-delete-selection]");
    const dup = state.host?.querySelector<HTMLButtonElement>("[data-duplicate]");
    if (del) del.disabled = !(state.selected || state.selectedEdge);
    if (dup) dup.disabled = !state.selected;
    syncHistoryButtons();
  }

  function addNode(type: NodeKind) {
    if (state.graph.nodes.length >= 80) {
      window.noteValutToast?.warning(window.nvT("js.nodesMax"));
      return;
    }
    pushHistory();
    const size = kinds[type];
    const last = state.graph.nodes[state.graph.nodes.length - 1];
    const surface = pane();
    const center = surface
      ? toFlow(surface.getBoundingClientRect().left + surface.clientWidth / 2, surface.getBoundingClientRect().top + surface.clientHeight / 2)
      : { x: 160, y: 160 };
    const position = last
      ? { x: snapValue(last.position.x + nodeSize(last).width + 88), y: snapValue(last.position.y + (size.height - nodeSize(last).height) / 2) }
      : { x: snapValue(center.x - size.width / 2), y: snapValue(center.y - size.height / 2) };
    const node: FlowNode = {
      id: uid(),
      type,
      position,
      data: { label: kindLabel(type), tone: type === "start" ? "work" : type === "end" ? "health" : type === "decision" ? "warn" : "plain" }
    };
    state.graph.nodes.push(node);
    state.tool = "select";
    state.selected = node.id;
    state.selectedEdge = null;
    state.editing = node.id;
    markDirty();
    refreshCanvas();
    syncToolButtons();
    bindPanZoom();
  }

  function duplicateSelection() {
    const node = state.graph.nodes.find((item) => item.id === state.selected);
    if (!node) return;
    if (state.graph.nodes.length >= 80) {
      window.noteValutToast?.warning(window.nvT("js.nodesMax"));
      return;
    }
    pushHistory();
    const copy: FlowNode = {
      id: uid(),
      type: node.type,
      position: { x: snapValue(node.position.x + 28), y: snapValue(node.position.y + 28) },
      data: { ...node.data }
    };
    state.graph.nodes.push(copy);
    state.selected = copy.id;
    state.selectedEdge = null;
    markDirty();
    refreshCanvas();
  }

  function connect(source: string, target: string) {
    if (source === target) return;
    if (state.graph.edges.some((edge) => edge.source === source && edge.target === target)) return;
    if (state.graph.edges.length >= 160) {
      window.noteValutToast?.warning(window.nvT("js.edgesMax"));
      return;
    }
    pushHistory();
    const from = state.graph.nodes.find((node) => node.id === source);
    const outgoing = state.graph.edges.filter((edge) => edge.source === source).length;
    const label = from?.type === "decision"
      ? (outgoing === 0 ? window.nvT("js.edgeYes") : outgoing === 1 ? window.nvT("js.edgeNo") : "")
      : "";
    state.graph.edges.push({ id: uid(), source, target, label });
    state.selected = null;
    state.selectedEdge = state.graph.edges[state.graph.edges.length - 1].id;
    markDirty();
    refreshCanvas();
  }

  function removeSelection() {
    if (!state.selected && !state.selectedEdge) return;
    pushHistory();
    if (state.selectedEdge) {
      state.graph.edges = state.graph.edges.filter((edge) => edge.id !== state.selectedEdge);
      state.selectedEdge = null;
      markDirty();
      refreshCanvas();
      return;
    }
    if (!state.selected) return;
    const id = state.selected;
    state.graph.nodes = state.graph.nodes.filter((node) => node.id !== id);
    state.graph.edges = state.graph.edges.filter((edge) => edge.source !== id && edge.target !== id);
    state.selected = null;
    state.editing = null;
    markDirty();
    refreshCanvas();
  }

  async function fit() {
    const surface = pane();
    if (!surface || !state.panZoom) return;
    const measured = state.graph.nodes.map((node) => ({
      ...node,
      measured: nodeSize(node),
      width: nodeSize(node).width,
      height: nodeSize(node).height
    }));
    const strokePoints = state.graph.strokes.flatMap((stroke) => stroke.points);
    if (measured.length === 0 && strokePoints.length === 0) return;
    const bounds = measured.length
      ? getNodesBounds(measured)
      : {
          x: Math.min(...strokePoints.map((point) => point[0])),
          y: Math.min(...strokePoints.map((point) => point[1])),
          width: Math.max(40, Math.max(...strokePoints.map((point) => point[0])) - Math.min(...strokePoints.map((point) => point[0]))),
          height: Math.max(40, Math.max(...strokePoints.map((point) => point[1])) - Math.min(...strokePoints.map((point) => point[1])))
        };
    const viewport = getViewportForBounds(bounds, surface.clientWidth, surface.clientHeight, 0.35, 2.2, 0.18);
    await state.panZoom.setViewport(viewport, { duration: 180 });
    state.viewport = viewport;
    markDirty();
  }

  async function zoomTo(next: number) {
    const surface = pane();
    if (!surface || !state.panZoom) return;
    const zoom = Math.min(2.2, Math.max(0.35, next));
    const cx = surface.clientWidth / 2;
    const cy = surface.clientHeight / 2;
    const flowX = (cx - state.viewport.x) / state.viewport.zoom;
    const flowY = (cy - state.viewport.y) / state.viewport.zoom;
    const viewport = { x: cx - flowX * zoom, y: cy - flowY * zoom, zoom };
    await state.panZoom.setViewport(viewport, { duration: 120 });
    state.viewport = viewport;
  }

  function exportGraph() {
    const blob = new Blob([serialize()], { type: "application/json" });
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = `${(state.title || "diagram").replaceAll(/[^\w.-]+/g, "-")}.json`;
    link.click();
    URL.revokeObjectURL(link.href);
  }

  async function deleteDiagram() {
    const ok = await window.noteValut.confirm({
      title: window.nvT("js.deleteDiagramTitle"),
      body: window.nvT("js.diagramLeaves", state.title),
      detail: window.nvT("js.diagramDetail"),
      confirmLabel: window.nvT("js.delete"),
      cancelLabel: window.nvT("js.keep")
    });
    if (!ok) return;
    try {
      await api(`/api/diagrams/${state.id}`, { method: "DELETE" });
      window.noteValutToast?.success(window.nvT("js.diagramDeleted"));
      window.location.href = "/diagrams";
    } catch (error) {
      window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("js.diagramDeleteFail")));
    }
  }

  function drawingSurface(target: Element | null) {
    return Boolean(target?.closest(".nv-flow-pane") && !target.closest(".nv-flow-bar, .nv-flow-side, input, textarea, select, button"));
  }

  function beginStroke(event: PointerEvent) {
    if (state.graph.strokes.length >= strokeMax) {
      window.noteValutToast?.warning(window.nvT("js.strokesMax"));
      return;
    }
    const point = toFlow(event.clientX, event.clientY);
    pushHistory();
    state.stroke = {
      id: uid(),
      color: state.ink,
      width: state.inkWidth,
      points: [[roundCoord(point.x), roundCoord(point.y)]]
    };
    pane()?.setPointerCapture(event.pointerId);
    drawInk();
    syncEmptyHint();
  }

  function extendStroke(event: PointerEvent) {
    if (!state.stroke) return;
    const point = toFlow(event.clientX, event.clientY);
    const next: [number, number] = [roundCoord(point.x), roundCoord(point.y)];
    const last = state.stroke.points[state.stroke.points.length - 1];
    const gap = Math.hypot(next[0] - last[0], next[1] - last[1]);
    if (gap < 1.2 / Math.max(state.viewport.zoom, 0.35)) return;
    if (state.stroke.points.length >= pointMax) {
      finishStroke();
      beginStroke(event);
      return;
    }
    state.stroke.points.push(next);
    drawInk();
  }

  function finishStroke() {
    if (!state.stroke) return;
    if (state.stroke.points.length === 1) {
      const [x, y] = state.stroke.points[0];
      state.stroke.points.push([roundCoord(x + 0.2), y]);
    }
    state.graph.strokes.push(state.stroke);
    state.stroke = null;
    markDirty();
    drawInk();
    syncEmptyHint();
    syncHistoryButtons();
  }

  function distanceToSegment(px: number, py: number, ax: number, ay: number, bx: number, by: number) {
    const dx = bx - ax;
    const dy = by - ay;
    const length = dx * dx + dy * dy;
    const t = length === 0 ? 0 : Math.max(0, Math.min(1, ((px - ax) * dx + (py - ay) * dy) / length));
    return Math.hypot(px - (ax + t * dx), py - (ay + t * dy));
  }

  function strokeHit(stroke: FlowStroke, x: number, y: number, radius: number) {
    if (stroke.points.length === 1) {
      return Math.hypot(x - stroke.points[0][0], y - stroke.points[0][1]) <= radius + stroke.width;
    }
    for (let index = 1; index < stroke.points.length; index += 1) {
      const [ax, ay] = stroke.points[index - 1];
      const [bx, by] = stroke.points[index];
      if (distanceToSegment(x, y, ax, ay, bx, by) <= radius + stroke.width) return true;
    }
    return false;
  }

  function eraseAt(event: PointerEvent) {
    const point = toFlow(event.clientX, event.clientY);
    const radius = 14 / Math.max(state.viewport.zoom, 0.35);
    const kept = state.graph.strokes.filter((stroke) => !strokeHit(stroke, point.x, point.y, radius));
    if (kept.length === state.graph.strokes.length) return;
    if (!state.erased) {
      pushHistory();
      state.erased = true;
    }
    state.graph.strokes = kept;
    drawInk();
    syncEmptyHint();
  }

  function onPointerDown(event: PointerEvent) {
    const target = event.target as Element | null;
    if (!target || !state.host?.contains(target)) return;
    if (!state.space && (state.tool === "pen" || state.tool === "eraser") && drawingSurface(target)) {
      event.preventDefault();
      if (state.tool === "pen") beginStroke(event);
      else {
        state.erasing = true;
        state.erased = false;
        pane()?.setPointerCapture(event.pointerId);
        eraseAt(event);
      }
      return;
    }
    if (state.tool !== "select") return;
    const handle = target.closest<HTMLElement>("[data-handle]");
    if (handle?.dataset.handle === "source" && handle.dataset.node) {
      event.preventDefault();
      const point = toFlow(event.clientX, event.clientY);
      state.link = { source: handle.dataset.node, x: point.x, y: point.y };
      handle.setPointerCapture(event.pointerId);
      drawEdges();
      return;
    }
    const node = target.closest<HTMLElement>(".nv-flow-node");
    if (node?.dataset.node && !target.closest("[data-handle]") && !target.closest("input")) {
      const current = state.graph.nodes.find((item) => item.id === node.dataset.node);
      if (!current) return;
      const point = toFlow(event.clientX, event.clientY);
      state.drag = { id: current.id, dx: point.x - current.position.x, dy: point.y - current.position.y, moved: false };
      state.selected = current.id;
      state.selectedEdge = null;
      node.setPointerCapture(event.pointerId);
      refreshCanvas();
    }
  }

  function onPointerMove(event: PointerEvent) {
    if (state.stroke) {
      extendStroke(event);
      return;
    }
    if (state.erasing) {
      eraseAt(event);
      return;
    }
    if (state.link) {
      const point = toFlow(event.clientX, event.clientY);
      state.link.x = point.x;
      state.link.y = point.y;
      drawEdges();
      return;
    }
    if (!state.drag) return;
    const node = state.graph.nodes.find((item) => item.id === state.drag?.id);
    if (!node) return;
    const point = toFlow(event.clientX, event.clientY);
    if (!state.drag.moved) pushHistory();
    node.position = { x: snapValue(point.x - state.drag.dx), y: snapValue(point.y - state.drag.dy) };
    state.drag.moved = true;
    const el = state.host?.querySelector<HTMLElement>(`.nv-flow-node[data-node="${node.id}"]`);
    if (el) el.style.transform = `translate(${node.position.x}px, ${node.position.y}px)`;
    drawEdges();
  }

  function onPointerUp(event: PointerEvent) {
    if (state.stroke) {
      finishStroke();
      return;
    }
    if (state.erasing) {
      state.erasing = false;
      if (state.erased) {
        markDirty();
        syncHistoryButtons();
      }
      state.erased = false;
      return;
    }
    if (state.link) {
      const hit = document.elementFromPoint(event.clientX, event.clientY)?.closest<HTMLElement>("[data-handle='target'], .nv-flow-node");
      const targetId = hit?.dataset.node;
      if (targetId) connect(state.link.source, targetId);
      state.link = null;
      drawEdges();
      return;
    }
    if (state.drag?.moved) {
      markDirty();
    }
    state.drag = null;
  }

  function onClick(event: MouseEvent) {
    const target = event.target as Element | null;
    if (!target || !state.host?.contains(target)) return;
    const tool = target.closest<HTMLElement>("[data-tool]");
    if (tool?.dataset.tool === "select" || tool?.dataset.tool === "pen" || tool?.dataset.tool === "eraser") {
      setTool(tool.dataset.tool);
      return;
    }
    const ink = target.closest<HTMLElement>("[data-ink]");
    if (ink?.dataset.ink) {
      state.ink = asInk(ink.dataset.ink);
      if (state.tool !== "pen") setTool("pen");
      else syncToolButtons();
      return;
    }
    const width = target.closest<HTMLElement>("[data-ink-width]");
    if (width?.dataset.inkWidth) {
      state.inkWidth = Number(width.dataset.inkWidth) || 4.5;
      if (state.tool !== "pen") setTool("pen");
      else syncToolButtons();
      return;
    }
    const add = target.closest<HTMLElement>("[data-add]");
    if (add?.dataset.add && nodeKinds.includes(add.dataset.add as NodeKind)) {
      addNode(add.dataset.add as NodeKind);
      return;
    }
    if (target.closest("[data-undo]")) {
      undo();
      return;
    }
    if (target.closest("[data-redo]")) {
      redo();
      return;
    }
    if (target.closest("[data-duplicate]")) {
      duplicateSelection();
      return;
    }
    const zoom = target.closest<HTMLElement>("[data-zoom]");
    if (zoom?.dataset.zoom === "in") {
      void zoomTo(state.viewport.zoom * 1.15);
      return;
    }
    if (zoom?.dataset.zoom === "out") {
      void zoomTo(state.viewport.zoom / 1.15);
      return;
    }
    if (zoom?.dataset.zoom === "reset") {
      void zoomTo(1);
      return;
    }
    if (target.closest("[data-snap]")) {
      state.snap = !state.snap;
      target.closest("[data-snap]")?.classList.toggle("on", state.snap);
      return;
    }
    if (target.closest("[data-fit]")) {
      void fit();
      return;
    }
    if (target.closest("[data-export]")) {
      exportGraph();
      return;
    }
    if (target.closest("[data-delete-selection]")) {
      removeSelection();
      return;
    }
    if (target.closest("[data-delete-diagram]")) {
      void deleteDiagram();
      return;
    }
    const tone = target.closest<HTMLElement>("[data-tone]");
    if (tone?.dataset.tone && state.selected) {
      const node = state.graph.nodes.find((item) => item.id === state.selected);
      if (!node) return;
      pushHistory();
      node.data.tone = asTone(tone.dataset.tone);
      markDirty();
      refreshCanvas();
      refreshInspector(true);
      return;
    }
    const preset = target.closest<HTMLElement>("[data-edge-preset]");
    if (preset?.dataset.edgePreset && state.selectedEdge) {
      const edge = state.graph.edges.find((item) => item.id === state.selectedEdge);
      if (!edge) return;
      pushHistory();
      edge.label = preset.dataset.edgePreset === "no" ? window.nvT("js.edgeNo") : window.nvT("js.edgeYes");
      markDirty();
      refreshCanvas();
      refreshInspector(true);
      return;
    }
    const edge = target.closest<HTMLElement>("[data-edge]");
    if (edge?.dataset.edge) {
      state.selectedEdge = edge.dataset.edge;
      state.selected = null;
      refreshCanvas();
      refreshInspector(true);
      return;
    }
    if (state.tool === "select" && target.closest(".nv-flow-pane") && !target.closest(".nv-flow-node") && !target.closest("[data-edge]")) {
      state.selected = null;
      state.selectedEdge = null;
      state.editing = null;
      refreshCanvas();
      refreshInspector(true);
    }
  }

  function onDblClick(event: MouseEvent) {
    const node = (event.target as Element | null)?.closest<HTMLElement>(".nv-flow-node");
    if (!node?.dataset.node) return;
    state.editing = node.dataset.node;
    state.selected = node.dataset.node;
    refreshCanvas();
  }

  function onInput(event: Event) {
    const target = event.target as HTMLInputElement | HTMLSelectElement | null;
    if (!target) return;
    if (target.matches("[data-flow-title]")) {
      state.title = target.value;
      markDirty();
      return;
    }
    if (target instanceof HTMLInputElement && target.dataset.rename) {
      const node = state.graph.nodes.find((item) => item.id === target.dataset.rename);
      if (!node) return;
      node.data.label = target.value.slice(0, 80);
      markDirty();
      return;
    }
    if (target instanceof HTMLInputElement && target.matches("[data-inspect-label]") && state.selected) {
      const node = state.graph.nodes.find((item) => item.id === state.selected);
      if (!node) return;
      node.data.label = target.value.slice(0, 80);
      markDirty();
      renderNodes();
      return;
    }
    if (target instanceof HTMLInputElement && target.matches("[data-inspect-edge]") && state.selectedEdge) {
      const edge = state.graph.edges.find((item) => item.id === state.selectedEdge);
      if (!edge) return;
      edge.label = target.value.slice(0, 40);
      markDirty();
      drawEdges();
    }
  }

  function onChange(event: Event) {
    const target = event.target as HTMLSelectElement | null;
    if (!target?.matches("[data-inspect-type]") || !state.selected) return;
    const node = state.graph.nodes.find((item) => item.id === state.selected);
    if (!node) return;
    pushHistory();
    node.type = asKind(target.value);
    node.width = undefined;
    node.height = undefined;
    markDirty();
    refreshCanvas();
    refreshInspector(true);
  }

  function onFocusOut(event: FocusEvent) {
    const target = event.target as HTMLInputElement | null;
    if (!target?.dataset.rename) return;
    const node = state.graph.nodes.find((item) => item.id === target.dataset.rename);
    if (node && !node.data.label.trim()) node.data.label = kindLabel(node.type);
    state.editing = null;
    refreshCanvas();
  }

  function onKey(event: KeyboardEvent) {
    if (!state.host) return;
    const typing = (event.target as HTMLElement | null)?.closest("input, textarea, select");
    if (event.key === "Escape") {
      state.editing = null;
      state.selected = null;
      state.selectedEdge = null;
      state.link = null;
      state.stroke = null;
      state.erasing = false;
      refreshCanvas();
      refreshInspector(true);
      return;
    }
    if (event.key === " " && !typing) {
      event.preventDefault();
      if (!state.space) {
        state.space = true;
        syncToolButtons();
        bindPanZoom();
      }
      return;
    }
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "z") {
      event.preventDefault();
      if (event.shiftKey) redo();
      else undo();
      return;
    }
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "y") {
      event.preventDefault();
      redo();
      return;
    }
    if (typing) return;
    if (event.key === "Backspace" || event.key === "Delete") {
      event.preventDefault();
      removeSelection();
      return;
    }
    if (event.key.toLowerCase() === "v") {
      event.preventDefault();
      setTool("select");
      return;
    }
    if (event.key.toLowerCase() === "p") {
      event.preventDefault();
      setTool("pen");
      return;
    }
    if (event.key.toLowerCase() === "e") {
      event.preventDefault();
      setTool("eraser");
      return;
    }
    if (event.key.toLowerCase() === "n") {
      event.preventDefault();
      addNode("step");
      return;
    }
    if (event.key.toLowerCase() === "d") {
      event.preventDefault();
      duplicateSelection();
      return;
    }
    if (event.key === "+" || event.key === "=") {
      event.preventDefault();
      void zoomTo(state.viewport.zoom * 1.15);
      return;
    }
    if (event.key === "-") {
      event.preventDefault();
      void zoomTo(state.viewport.zoom / 1.15);
      return;
    }
    if (event.key === "0") {
      event.preventDefault();
      void fit();
    }
  }

  async function load() {
    if (!state.host) return;
    try {
      const diagram = await api<DiagramDto>(`/api/diagrams/${state.id}`);
      state.title = diagram.title;
      state.graph = parseGraph(diagram.graph);
      state.viewport = { ...state.graph.viewport };
      state.tool = state.graph.nodes.length === 0 ? "pen" : "select";
      state.status = window.nvT("js.saved");
      state.dirty = false;
      state.history = [];
      state.future = [];
      document.title = `${state.title} · Note-Valut`;
      render();
    } catch (error) {
      state.host.innerHTML = `<div class="nv-main"><p class="nv-empty">${escapeHtml(window.nvErr(error instanceof Error ? error.message : window.nvT("js.diagramGone")))}</p><a class="nv-ghost" href="/diagrams">${window.nvT("js.backDiagrams")}</a></div>`;
    }
  }

  function mountDiagram() {
    const host = document.querySelector("[data-diagram]") as HTMLElement | null;
    if (!host) return false;
    const id = host.dataset.diagram || "";
    if (state.host === host && state.id === id && host.querySelector(".nv-flow-bar")) return true;
    if (state.host) unmountDiagram();
    state.host = host;
    state.id = id;
    host.innerHTML = `<header class="nv-flow-bar"><div class="nv-flow-lead"><a class="nv-flow-back" href="/diagrams">${window.nvT("js.diagrams")}</a><span class="nv-flow-status">${window.nvT("js.opening")}</span></div></header>`;
    host.addEventListener("pointerdown", onPointerDown);
    host.addEventListener("pointermove", onPointerMove);
    host.addEventListener("pointerup", onPointerUp);
    host.addEventListener("pointercancel", onPointerUp);
    host.addEventListener("click", onClick);
    host.addEventListener("dblclick", onDblClick);
    host.addEventListener("input", onInput);
    host.addEventListener("change", onChange);
    host.addEventListener("focusout", onFocusOut);
    window.addEventListener("keydown", onKey);
    window.addEventListener("keyup", onKeyUp);
    void load();
    return true;
  }

  function unmountDiagram() {
    if (!state.host) return;
    if (state.dirty) void save();
    window.clearTimeout(state.saveTimer);
    state.host.removeEventListener("pointerdown", onPointerDown);
    state.host.removeEventListener("pointermove", onPointerMove);
    state.host.removeEventListener("pointerup", onPointerUp);
    state.host.removeEventListener("pointercancel", onPointerUp);
    state.host.removeEventListener("click", onClick);
    state.host.removeEventListener("dblclick", onDblClick);
    state.host.removeEventListener("input", onInput);
    state.host.removeEventListener("change", onChange);
    state.host.removeEventListener("focusout", onFocusOut);
    window.removeEventListener("keydown", onKey);
    window.removeEventListener("keyup", onKeyUp);
    state.panZoom?.destroy();
    state.panZoom = null;
    state.host = null;
    state.id = "";
    state.drag = null;
    state.link = null;
    state.editing = null;
    state.stroke = null;
    state.erasing = false;
    state.space = false;
    state.history = [];
    state.future = [];
  }

  function onKeyUp(event: KeyboardEvent) {
    if (event.key !== " " || !state.space) return;
    state.space = false;
    syncToolButtons();
    bindPanZoom();
  }

  window.noteValut = window.noteValut || ({} as NoteValutApi);
  window.noteValut.mountDiagram = mountDiagram;
  window.noteValut.unmountDiagram = unmountDiagram;

  const observer = new MutationObserver(() => {
    if (document.querySelector("[data-diagram]")) mountDiagram();
  });
  observer.observe(document.documentElement, { childList: true, subtree: true });
})();
