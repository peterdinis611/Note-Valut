type GraphNode = { id: string; title: string; icon?: string | null; degree: number; x: number; y: number; vx: number; vy: number };
type GraphEdge = { sourceId: string; targetId: string };
type GraphDto = { nodes: { id: string; title: string; icon?: string | null; degree: number }[]; edges: GraphEdge[]; focusId?: string | null };

const hostSelector = "[data-note-graph]";

function token(name: string, fallback: string) {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback;
}

function asGraph(raw: Record<string, unknown>): GraphDto {
  const nodes = ((raw.nodes ?? raw.Nodes ?? []) as Record<string, unknown>[]).map((node) => ({
    id: String(node.id ?? node.Id ?? ""),
    title: String(node.title ?? node.Title ?? ""),
    icon: (node.icon ?? node.Icon) as string | null,
    degree: Number(node.degree ?? node.Degree ?? 0)
  }));
  const edges = ((raw.edges ?? raw.Edges ?? []) as Record<string, string>[]).map((edge) => ({
    sourceId: String(edge.sourceId ?? edge.SourceId ?? ""),
    targetId: String(edge.targetId ?? edge.TargetId ?? "")
  }));
  return { nodes, edges, focusId: (raw.focusId ?? raw.FocusId) as string | null };
}

async function loadGraph(around?: string | null) {
  const query = around ? `?around=${encodeURIComponent(around)}&depth=2` : "";
  const response = await fetch(`/api/graph${query}`, { credentials: "same-origin" });
  if (!response.ok) throw new Error("graph");
  return asGraph(await response.json() as Record<string, unknown>);
}

function mountGraph() {
  const host = document.querySelector(hostSelector) as HTMLElement | null;
  if (!host) return false;
  const around = host.dataset.around || "";
  if (host.dataset.ready === "1" && host.dataset.mountedAround === around) return true;
  unmountGraph();
  host.dataset.ready = "1";
  host.dataset.mountedAround = around;
  const canvas = host.querySelector("canvas");
  const empty = host.querySelector("[data-graph-empty]") as HTMLElement | null;
  const search = host.querySelector("[data-graph-search]") as HTMLInputElement | null;
  if (!(canvas instanceof HTMLCanvasElement)) return false;

  let nodes: GraphNode[] = [];
  let edges: GraphEdge[] = [];
  let hover: GraphNode | null = null;
  let query = "";
  let frame = 0;
  let running = true;

  const resize = () => {
    const box = host.getBoundingClientRect();
    const ratio = window.devicePixelRatio || 1;
    canvas.width = Math.max(320, Math.floor(box.width * ratio));
    canvas.height = Math.max(360, Math.floor(box.height * ratio));
    canvas.style.width = `${box.width}px`;
    canvas.style.height = `${box.height}px`;
  };

  const layout = () => {
    const cx = canvas.width / 2;
    const cy = canvas.height / 2;
    nodes.forEach((node, index) => {
      const angle = (index / Math.max(nodes.length, 1)) * Math.PI * 2;
      const radius = Math.min(canvas.width, canvas.height) * 0.28;
      node.x = cx + Math.cos(angle) * radius;
      node.y = cy + Math.sin(angle) * radius;
      node.vx = 0;
      node.vy = 0;
    });
  };

  const step = () => {
    const byId = new Map(nodes.map((node) => [node.id, node]));
    for (const node of nodes) {
      node.vx *= 0.82;
      node.vy *= 0.82;
      for (const other of nodes) {
        if (other === node) continue;
        const dx = node.x - other.x;
        const dy = node.y - other.y;
        const dist = Math.max(24, Math.hypot(dx, dy));
        const force = 1800 / (dist * dist);
        node.vx += (dx / dist) * force;
        node.vy += (dy / dist) * force;
      }
      node.vx += (canvas.width / 2 - node.x) * 0.002;
      node.vy += (canvas.height / 2 - node.y) * 0.002;
    }
    for (const edge of edges) {
      const a = byId.get(edge.sourceId);
      const b = byId.get(edge.targetId);
      if (!a || !b) continue;
      const dx = b.x - a.x;
      const dy = b.y - a.y;
      const dist = Math.max(24, Math.hypot(dx, dy));
      const pull = (dist - 140) * 0.01;
      a.vx += (dx / dist) * pull;
      a.vy += (dy / dist) * pull;
      b.vx -= (dx / dist) * pull;
      b.vy -= (dy / dist) * pull;
    }
    for (const node of nodes) {
      node.x = Math.min(canvas.width - 16, Math.max(16, node.x + node.vx));
      node.y = Math.min(canvas.height - 16, Math.max(16, node.y + node.vy));
    }
  };

  const draw = () => {
    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    const ink = token("--text", "#37352f");
    const mute = token("--mute", "#787774");
    const accent = token("--accent", "#2eaadc");
    const line = token("--line", "rgba(55,53,47,.16)");
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    const byId = new Map(nodes.map((node) => [node.id, node]));
    ctx.strokeStyle = line;
    ctx.lineWidth = 1.2 * (window.devicePixelRatio || 1);
    for (const edge of edges) {
      const a = byId.get(edge.sourceId);
      const b = byId.get(edge.targetId);
      if (!a || !b) continue;
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();
    }
    for (const node of nodes) {
      const match = !query || node.title.toLowerCase().includes(query);
      const radius = (8 + Math.min(node.degree, 8)) * (window.devicePixelRatio || 1);
      ctx.beginPath();
      ctx.fillStyle = node.id === around || node === hover ? accent : match ? ink : mute;
      ctx.globalAlpha = match ? 1 : 0.28;
      ctx.arc(node.x, node.y, radius, 0, Math.PI * 2);
      ctx.fill();
      ctx.globalAlpha = 1;
      ctx.fillStyle = ink;
      ctx.font = `${12 * (window.devicePixelRatio || 1)}px ${token("--nv-font-ui", "sans-serif")}`;
      ctx.fillText(node.title, node.x + radius + 6, node.y + 4);
    }
  };

  const tick = () => {
    if (!running) return;
    step();
    draw();
    frame = window.requestAnimationFrame(tick);
  };

  const nodeAt = (event: MouseEvent) => {
    const box = canvas.getBoundingClientRect();
    const ratio = window.devicePixelRatio || 1;
    const x = (event.clientX - box.left) * ratio;
    const y = (event.clientY - box.top) * ratio;
    return nodes.find((node) => Math.hypot(node.x - x, node.y - y) < 18 * ratio) ?? null;
  };

  canvas.addEventListener("mousemove", (event) => {
    hover = nodeAt(event);
    canvas.style.cursor = hover ? "pointer" : "default";
  });
  canvas.addEventListener("click", (event) => {
    const node = nodeAt(event);
    if (node) window.location.href = `/notes/${node.id}`;
  });
  search?.addEventListener("input", () => {
    query = search.value.trim().toLowerCase();
  });
  window.addEventListener("resize", resize);

  resize();
  void loadGraph(around || null).then((data) => {
    nodes = data.nodes.map((node) => ({ ...node, x: 0, y: 0, vx: 0, vy: 0 }));
    edges = data.edges;
    if (empty) empty.hidden = nodes.length > 0;
    layout();
    tick();
  }).catch(() => {
    if (empty) empty.hidden = false;
  });

  (host as HTMLElement & { stopGraph?: () => void }).stopGraph = () => {
    running = false;
    window.cancelAnimationFrame(frame);
  };
  return true;
}

function unmountGraph() {
  const host = document.querySelector(hostSelector) as (HTMLElement & { stopGraph?: () => void }) | null;
  host?.stopGraph?.();
  if (host) {
    host.dataset.ready = "";
    host.dataset.mountedAround = "";
  }
}

window.noteValut = window.noteValut || ({} as NoteValutApi);
window.noteValut.mountGraph = mountGraph;
window.noteValut.unmountGraph = unmountGraph;
