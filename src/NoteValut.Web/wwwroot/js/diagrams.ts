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
  type NodeKind = "step" | "decision" | "end";

  type FlowNode = {
    id: string;
    type: NodeKind;
    position: { x: number; y: number };
    data: { label: string };
    width?: number;
    height?: number;
  };

  type FlowEdge = {
    id: string;
    source: string;
    target: string;
  };

  type FlowGraph = {
    nodes: FlowNode[];
    edges: FlowEdge[];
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

  const kinds: Record<NodeKind, { width: number; height: number }> = {
    step: { width: 188, height: 58 },
    decision: { width: 168, height: 72 },
    end: { width: 148, height: 48 }
  };

  function kindLabel(type: NodeKind) {
    if (type === "decision") return window.nvT("js.decision");
    if (type === "end") return window.nvT("js.endNode");
    return window.nvT("js.step");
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
    viewport: { x: 24, y: 24, zoom: 1 } as Viewport
  };

  function emptyGraph(): FlowGraph {
    return {
      nodes: [{ id: "start", type: "step", position: { x: 96, y: 148 }, data: { label: window.nvT?.("js.startNode") || "Start" } }],
      edges: [],
      viewport: { x: 24, y: 24, zoom: 1 }
    };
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
        const type: NodeKind = node.type === "decision" || node.type === "end" ? node.type : "step";
        return [{
          id: node.id,
          type,
          position: { x: Number(node.position.x) || 0, y: Number(node.position.y) || 0 },
          data: { label: String(node.data?.label || kindLabel(type)).slice(0, 80) }
        }];
      }) : [];
      const ids = new Set(nodes.map((node) => node.id));
      const edges = Array.isArray(parsed.edges) ? parsed.edges.flatMap((edge) => {
        if (!edge || typeof edge.source !== "string" || typeof edge.target !== "string") return [];
        if (!ids.has(edge.source) || !ids.has(edge.target) || edge.source === edge.target) return [];
        return [{ id: typeof edge.id === "string" ? edge.id : uid(), source: edge.source, target: edge.target }];
      }) : [];
      const viewport = parsed.viewport && typeof parsed.viewport.zoom === "number"
        ? { x: Number(parsed.viewport.x) || 0, y: Number(parsed.viewport.y) || 0, zoom: parsed.viewport.zoom }
        : { x: 24, y: 24, zoom: 1 };
      return { nodes, edges, viewport };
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
        data: { label: node.data.label }
      })),
      edges: state.graph.edges,
      viewport: state.graph.viewport
    });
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
      const saved = await api<DiagramDto>(`/api/diagrams/${state.id}`, {
        method: "PUT",
        body: JSON.stringify({ title: state.title, graph: serialize() })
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

  function edgePath(edge: FlowEdge) {
    const source = state.graph.nodes.find((node) => node.id === edge.source);
    const target = state.graph.nodes.find((node) => node.id === edge.target);
    if (!source || !target) return "";
    const from = handlePoint(source, "right");
    const to = handlePoint(target, "left");
    const [path] = getBezierPath({
      sourceX: from.x,
      sourceY: from.y,
      sourcePosition: Position.Right,
      targetX: to.x,
      targetY: to.y,
      targetPosition: Position.Left
    });
    return path;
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
      const path = edgePath(edge);
      const selected = state.selectedEdge === edge.id ? " selected" : "";
      return `<g class="nv-flow-edge${selected}" data-edge="${edge.id}"><path class="nv-flow-edge-hit" d="${path}"></path><path d="${path}"></path></g>`;
    }).join("");
    const preview = state.link ? `<path class="nv-flow-preview" d="${previewPath()}"></path>` : "";
    svg.innerHTML = `<defs><marker id="nv-flow-arrow" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M 0 0 L 10 5 L 0 10 z"></path></marker></defs>${links}${preview}`;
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
      const target = node.type === "end" ? "" : "";
      void target;
      return `<article class="nv-flow-node ${node.type}${selected} nv-flow-nopan" data-node="${node.id}" style="width:${size.width}px;height:${size.height}px;transform:translate(${node.position.x}px, ${node.position.y}px)">
        <button type="button" class="nv-flow-handle target nv-flow-nopan" data-handle="target" data-node="${node.id}" aria-label="${window.nvT("js.connectIn", escapeHtml(node.data.label))}"></button>
        ${label}
        <button type="button" class="nv-flow-handle source nv-flow-nopan" data-handle="source" data-node="${node.id}" aria-label="${window.nvT("js.connectOut", escapeHtml(node.data.label))}"></button>
      </article>`;
    }).join("");
    if (state.editing) {
      const input = layer.querySelector<HTMLInputElement>(`[data-rename="${state.editing}"]`);
      input?.focus();
      input?.select();
    }
  }

  function measureNodes() {
    state.host?.querySelectorAll<HTMLElement>("[data-node].nv-flow-node").forEach((el) => {
      const node = state.graph.nodes.find((item) => item.id === el.dataset.node);
      if (!node) return;
      node.width = el.offsetWidth;
      node.height = el.offsetHeight;
    });
  }

  function render() {
    if (!state.host) return;
    state.host.innerHTML = `
      <header class="nv-flow-bar">
        <div class="nv-flow-lead">
          <a class="nv-flow-back" href="/diagrams">${window.nvT("js.diagrams")}</a>
          <input class="nv-flow-title nv-flow-nowheel" data-flow-title maxlength="200" value="${escapeHtml(state.title)}" aria-label="${window.nvT("js.diagramTitle")}" />
          <span class="nv-flow-status" data-flow-status>${escapeHtml(state.status)}</span>
        </div>
        <div class="nv-flow-tools">
          <button type="button" data-add="step">${icon("plus")} ${window.nvT("js.step")}</button>
          <button type="button" data-add="decision">${window.nvT("js.decision")}</button>
          <button type="button" data-add="end">${window.nvT("js.endNode")}</button>
          <button type="button" data-fit>${window.nvT("js.fit")}</button>
          <button type="button" data-delete-selection ${state.selected || state.selectedEdge ? "" : "disabled"}>${window.nvT("js.delete")}</button>
          <button type="button" class="nv-flow-danger" data-delete-diagram>${window.nvT("js.deleteDiagram")}</button>
        </div>
      </header>
      <div class="nv-flow-pane">
        <div class="nv-flow-viewport">
          <svg class="nv-flow-edges" aria-hidden="true"></svg>
          <div class="nv-flow-nodes"></div>
        </div>
        ${state.graph.nodes.length === 0 ? `<p class="nv-flow-empty">${window.nvT("js.diagramEmpty")}</p>` : ""}
      </div>`;
    renderNodes();
    measureNodes();
    drawEdges();
    applyViewport();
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
      panOnDrag: true,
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
    const del = state.host?.querySelector<HTMLButtonElement>("[data-delete-selection]");
    if (del) del.disabled = !(state.selected || state.selectedEdge);
  }

  function addNode(type: NodeKind) {
    if (state.graph.nodes.length >= 80) {
      window.noteValutToast?.warning(window.nvT("js.nodesMax"));
      return;
    }
    const size = kinds[type];
    const last = state.graph.nodes[state.graph.nodes.length - 1];
    const surface = pane();
    const center = surface
      ? toFlow(surface.getBoundingClientRect().left + surface.clientWidth / 2, surface.getBoundingClientRect().top + surface.clientHeight / 2)
      : { x: 160, y: 160 };
    const position = last
      ? { x: last.position.x + nodeSize(last).width + 88, y: last.position.y + (size.height - nodeSize(last).height) / 2 }
      : { x: center.x - size.width / 2, y: center.y - size.height / 2 };
    const node: FlowNode = {
      id: uid(),
      type,
      position,
      data: { label: kindLabel(type) }
    };
    state.graph.nodes.push(node);
    state.selected = node.id;
    state.selectedEdge = null;
    state.editing = node.id;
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
    state.graph.edges.push({ id: uid(), source, target });
    state.selected = null;
    state.selectedEdge = state.graph.edges[state.graph.edges.length - 1].id;
    markDirty();
    refreshCanvas();
  }

  function removeSelection() {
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
    if (!surface || !state.panZoom || state.graph.nodes.length === 0) return;
    const measured = state.graph.nodes.map((node) => ({
      ...node,
      measured: nodeSize(node),
      width: nodeSize(node).width,
      height: nodeSize(node).height
    }));
    const bounds = getNodesBounds(measured);
    const viewport = getViewportForBounds(bounds, surface.clientWidth, surface.clientHeight, 0.35, 2.2, 0.18);
    await state.panZoom.setViewport(viewport, { duration: 180 });
    state.viewport = viewport;
    markDirty();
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

  function onPointerDown(event: PointerEvent) {
    const target = event.target as Element | null;
    if (!target || !state.host?.contains(target)) return;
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
    node.position = { x: point.x - state.drag.dx, y: point.y - state.drag.dy };
    state.drag.moved = true;
    const el = state.host?.querySelector<HTMLElement>(`.nv-flow-node[data-node="${node.id}"]`);
    if (el) el.style.transform = `translate(${node.position.x}px, ${node.position.y}px)`;
    drawEdges();
  }

  function onPointerUp(event: PointerEvent) {
    if (state.link) {
      const hit = document.elementFromPoint(event.clientX, event.clientY)?.closest<HTMLElement>("[data-handle='target'], .nv-flow-node");
      const targetId = hit?.dataset.node;
      if (targetId) connect(state.link.source, targetId);
      state.link = null;
      drawEdges();
      return;
    }
    if (state.drag?.moved) markDirty();
    state.drag = null;
  }

  function onClick(event: MouseEvent) {
    const target = event.target as Element | null;
    if (!target || !state.host?.contains(target)) return;
    const add = target.closest<HTMLElement>("[data-add]");
    if (add?.dataset.add === "step" || add?.dataset.add === "decision" || add?.dataset.add === "end") {
      addNode(add.dataset.add);
      return;
    }
    if (target.closest("[data-fit]")) {
      void fit();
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
    const edge = target.closest<HTMLElement>("[data-edge]");
    if (edge?.dataset.edge) {
      state.selectedEdge = edge.dataset.edge;
      state.selected = null;
      refreshCanvas();
      return;
    }
    if (target.closest(".nv-flow-pane") && !target.closest(".nv-flow-node") && !target.closest("[data-edge]")) {
      state.selected = null;
      state.selectedEdge = null;
      state.editing = null;
      refreshCanvas();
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
    const target = event.target as HTMLInputElement | null;
    if (!target) return;
    if (target.matches("[data-flow-title]")) {
      state.title = target.value;
      markDirty();
      return;
    }
    if (target.dataset.rename) {
      const node = state.graph.nodes.find((item) => item.id === target.dataset.rename);
      if (!node) return;
      node.data.label = target.value.slice(0, 80);
      markDirty();
    }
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
    const typing = (event.target as HTMLElement | null)?.closest("input, textarea");
    if (event.key === "Escape") {
      state.editing = null;
      state.selected = null;
      state.selectedEdge = null;
      state.link = null;
      refreshCanvas();
      return;
    }
    if (typing) return;
    if (event.key === "Backspace" || event.key === "Delete") {
      event.preventDefault();
      removeSelection();
    }
  }

  async function load() {
    if (!state.host) return;
    try {
      const diagram = await api<DiagramDto>(`/api/diagrams/${state.id}`);
      state.title = diagram.title;
      state.graph = parseGraph(diagram.graph);
      state.viewport = { ...state.graph.viewport };
      state.status = window.nvT("js.saved");
      state.dirty = false;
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
    host.addEventListener("click", onClick);
    host.addEventListener("dblclick", onDblClick);
    host.addEventListener("input", onInput);
    host.addEventListener("focusout", onFocusOut);
    window.addEventListener("keydown", onKey);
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
    state.host.removeEventListener("click", onClick);
    state.host.removeEventListener("dblclick", onDblClick);
    state.host.removeEventListener("input", onInput);
    state.host.removeEventListener("focusout", onFocusOut);
    window.removeEventListener("keydown", onKey);
    state.panZoom?.destroy();
    state.panZoom = null;
    state.host = null;
    state.id = "";
    state.drag = null;
    state.link = null;
    state.editing = null;
  }

  window.noteValut = window.noteValut || ({} as NoteValutApi);
  window.noteValut.mountDiagram = mountDiagram;
  window.noteValut.unmountDiagram = unmountDiagram;

  const observer = new MutationObserver(() => {
    if (document.querySelector("[data-diagram]")) mountDiagram();
  });
  observer.observe(document.documentElement, { childList: true, subtree: true });
})();
