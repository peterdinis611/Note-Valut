type GraphNode = { id: string; title: string; icon?: string | null; degree: number; x: number; y: number; vx: number; vy: number; pinned?: boolean };
type GraphEdge = { sourceId: string; targetId: string };
type GraphDto = { nodes: { id: string; title: string; icon?: string | null; degree: number }[]; edges: GraphEdge[]; focusId?: string | null };
type LookupPage = { id?: string; Id?: string; title?: string; Title?: string };

const hostSelector = "[data-note-graph]";

function token(name: string, fallback: string) {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback;
}

function label(host: HTMLElement, key: string, fallback: string) {
  return host.dataset[key] || fallback;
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

async function loadGraph(around?: string | null, depth = 2) {
  const params = new URLSearchParams();
  if (around) {
    params.set("around", around);
    params.set("depth", String(depth));
  }
  const query = params.size ? `?${params}` : "";
  const response = await fetch(`/api/graph${query}`, { credentials: "same-origin" });
  if (!response.ok) throw new Error("graph");
  return asGraph(await response.json() as Record<string, unknown>);
}

async function readError(response: Response, fallback: string) {
  const body = await response.json().catch(() => null) as { error?: string } | null;
  const message = body?.error || fallback;
  return window.nvErr ? window.nvErr(message) : message;
}

function mountGraph() {
  const host = document.querySelector(hostSelector) as HTMLElement | null;
  const panel = document.querySelector("[data-graph-panel]") as HTMLElement | null;
  if (!host || !panel) return false;
  const around = host.dataset.around || "";
  if (host.dataset.ready === "1" && host.dataset.mountedAround === around) return true;
  unmountGraph();
  host.dataset.ready = "1";
  host.dataset.mountedAround = around;
  const canvas = host.querySelector("canvas");
  const empty = host.querySelector("[data-graph-empty]") as HTMLElement | null;
  const search = host.querySelector("[data-graph-search]") as HTMLInputElement | null;
  const hits = host.querySelector("[data-graph-hits]") as HTMLElement | null;
  const depthSelect = host.querySelector("[data-graph-depth]") as HTMLSelectElement | null;
  const orphanButton = host.querySelector("[data-graph-orphans]") as HTMLButtonElement | null;
  if (!(canvas instanceof HTMLCanvasElement)) return false;

  const abort = new AbortController();
  const signal = abort.signal;
  const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  let nodes: GraphNode[] = [];
  let edges: GraphEdge[] = [];
  let hover: GraphNode | null = null;
  let selected: GraphNode | null = null;
  let selectedEdge: GraphEdge | null = null;
  let query = "";
  let depth = Number(depthSelect?.value || 2);
  let hideOrphans = false;
  let frame = 0;
  let running = true;
  let cam = { x: 0, y: 0, z: 1 };
  let drag: { kind: "pan" | "node"; node?: GraphNode; x: number; y: number; moved: boolean } | null = null;

  const visibleNodes = () => hideOrphans ? nodes.filter((node) => node.degree > 0 || node.id === around || node === selected) : nodes;
  const visibleEdges = () => {
    const ids = new Set(visibleNodes().map((node) => node.id));
    return edges.filter((edge) => ids.has(edge.sourceId) && ids.has(edge.targetId));
  };

  const resize = () => {
    const box = canvas.getBoundingClientRect();
    const ratio = window.devicePixelRatio || 1;
    canvas.width = Math.max(1, Math.floor(box.width * ratio));
    canvas.height = Math.max(1, Math.floor(box.height * ratio));
  };

  const layout = () => {
    const width = canvas.clientWidth || 640;
    const height = canvas.clientHeight || 480;
    nodes.forEach((node, index) => {
      const angle = (index / Math.max(nodes.length, 1)) * Math.PI * 2;
      const radius = Math.min(width, height) * 0.28;
      node.x = width / 2 + Math.cos(angle) * radius;
      node.y = height / 2 + Math.sin(angle) * radius;
      node.vx = 0;
      node.vy = 0;
      node.pinned = false;
    });
  };

  const step = () => {
    const live = visibleNodes();
    const byId = new Map(live.map((node) => [node.id, node]));
    const width = canvas.clientWidth || 640;
    const height = canvas.clientHeight || 480;
    for (const node of live) {
      if (node.pinned) continue;
      node.vx *= 0.82;
      node.vy *= 0.82;
      for (const other of live) {
        if (other === node) continue;
        const dx = node.x - other.x;
        const dy = node.y - other.y;
        const dist = Math.max(24, Math.hypot(dx, dy));
        const force = 1800 / (dist * dist);
        node.vx += (dx / dist) * force;
        node.vy += (dy / dist) * force;
      }
      node.vx += (width / 2 - node.x) * 0.002;
      node.vy += (height / 2 - node.y) * 0.002;
    }
    for (const edge of visibleEdges()) {
      const a = byId.get(edge.sourceId);
      const b = byId.get(edge.targetId);
      if (!a || !b) continue;
      const dx = b.x - a.x;
      const dy = b.y - a.y;
      const dist = Math.max(24, Math.hypot(dx, dy));
      const pull = (dist - 140) * 0.01;
      if (!a.pinned) {
        a.vx += (dx / dist) * pull;
        a.vy += (dy / dist) * pull;
      }
      if (!b.pinned) {
        b.vx -= (dx / dist) * pull;
        b.vy -= (dy / dist) * pull;
      }
    }
    for (const node of live) {
      if (node.pinned) continue;
      node.x += node.vx;
      node.y += node.vy;
    }
  };

  const toWorld = (event: MouseEvent) => {
    const box = canvas.getBoundingClientRect();
    return {
      x: (event.clientX - box.left - cam.x) / cam.z,
      y: (event.clientY - box.top - cam.y) / cam.z
    };
  };

  const nodeAt = (event: MouseEvent) => {
    const point = toWorld(event);
    return visibleNodes().find((node) => Math.hypot(node.x - point.x, node.y - point.y) < 16 / cam.z + 6) ?? null;
  };

  const edgeAt = (event: MouseEvent) => {
    const point = toWorld(event);
    const byId = new Map(nodes.map((node) => [node.id, node]));
    let best: GraphEdge | null = null;
    let bestDist = 8 / cam.z;
    for (const edge of visibleEdges()) {
      const a = byId.get(edge.sourceId);
      const b = byId.get(edge.targetId);
      if (!a || !b) continue;
      const dx = b.x - a.x;
      const dy = b.y - a.y;
      const length = Math.hypot(dx, dy) || 1;
      const t = Math.max(0, Math.min(1, ((point.x - a.x) * dx + (point.y - a.y) * dy) / (length * length)));
      const dist = Math.hypot(point.x - (a.x + dx * t), point.y - (a.y + dy * t));
      if (dist < bestDist) {
        best = edge;
        bestDist = dist;
      }
    }
    return best;
  };

  const neighbors = (id: string) => {
    const ids = new Set<string>([id]);
    for (const edge of edges) {
      if (edge.sourceId === id) ids.add(edge.targetId);
      if (edge.targetId === id) ids.add(edge.sourceId);
    }
    return ids;
  };

  const draw = () => {
    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    const ratio = window.devicePixelRatio || 1;
    const ink = token("--text", "#37352f");
    const mute = token("--mute", "#787774");
    const accent = token("--accent", "#2eaadc");
    const line = token("--line", "rgba(55,53,47,.16)");
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    ctx.clearRect(0, 0, canvas.clientWidth, canvas.clientHeight);
    ctx.translate(cam.x, cam.y);
    ctx.scale(cam.z, cam.z);
    const live = visibleNodes();
    const byId = new Map(live.map((node) => [node.id, node]));
    const focus = selected?.id || hover?.id || "";
    const near = focus ? neighbors(focus) : null;
    for (const edge of visibleEdges()) {
      const a = byId.get(edge.sourceId);
      const b = byId.get(edge.targetId);
      if (!a || !b) continue;
      const active = selectedEdge === edge || (!!focus && (edge.sourceId === focus || edge.targetId === focus));
      ctx.strokeStyle = active ? accent : line;
      ctx.lineWidth = (active ? 2 : 1.2) / cam.z;
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();
      const angle = Math.atan2(b.y - a.y, b.x - a.x);
      const tip = 8 + Math.min(b.degree, 8);
      const ax = b.x - Math.cos(angle) * tip;
      const ay = b.y - Math.sin(angle) * tip;
      ctx.beginPath();
      ctx.moveTo(ax, ay);
      ctx.lineTo(ax - Math.cos(angle - 0.4) * 7, ay - Math.sin(angle - 0.4) * 7);
      ctx.lineTo(ax - Math.cos(angle + 0.4) * 7, ay - Math.sin(angle + 0.4) * 7);
      ctx.closePath();
      ctx.fillStyle = active ? accent : mute;
      ctx.fill();
    }
    for (const node of live) {
      const match = !query || node.title.toLowerCase().includes(query);
      const dim = (!match) || (near !== null && !near.has(node.id));
      const radius = 7 + Math.min(node.degree, 8);
      ctx.beginPath();
      ctx.fillStyle = node.id === around || node === selected || node === hover ? accent : match ? ink : mute;
      ctx.globalAlpha = dim ? 0.28 : 1;
      ctx.arc(node.x, node.y, radius, 0, Math.PI * 2);
      ctx.fill();
      if (node === selected) {
        ctx.lineWidth = 2 / cam.z;
        ctx.strokeStyle = accent;
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
      const showLabel = cam.z >= 0.55 || node === selected || node === hover || (!!query && match);
      if (showLabel) {
        ctx.fillStyle = ink;
        ctx.font = `${12 / Math.max(cam.z, 0.7)}px ${token("--nv-font-ui", "sans-serif")}`;
        ctx.fillText(node.title, node.x + radius + 6, node.y + 4);
      }
    }
  };

  const tick = () => {
    if (!running) return;
    draw();
    frame = window.requestAnimationFrame(tick);
  };

  const settle = () => {
    for (let i = 0; i < 80; i++) step();
    draw();
  };

  const fit = () => {
    const live = visibleNodes();
    if (live.length === 0) {
      cam = { x: 0, y: 0, z: 1 };
      draw();
      return;
    }
    const width = canvas.clientWidth || 640;
    const height = canvas.clientHeight || 480;
    const minX = Math.min(...live.map((node) => node.x - 16));
    const maxX = Math.max(...live.map((node) => node.x + 18 + Math.min(node.title.length, 28) * 6.4));
    const minY = Math.min(...live.map((node) => node.y - 14));
    const maxY = Math.max(...live.map((node) => node.y + 14));
    const spanX = Math.max(80, maxX - minX + 24);
    const spanY = Math.max(80, maxY - minY + 24);
    const z = Math.min(1.6, Math.max(0.22, Math.min((width - 48) / spanX, (height - 48) / spanY)));
    cam = {
      z,
      x: width / 2 - ((minX + maxX) / 2) * z,
      y: height / 2 - ((minY + maxY) / 2) * z
    };
    draw();
  };

  const zoomBy = (factor: number, cx?: number, cy?: number) => {
    const width = canvas.clientWidth || 640;
    const height = canvas.clientHeight || 480;
    const px = cx ?? width / 2;
    const py = cy ?? height / 2;
    const next = Math.min(2.4, Math.max(0.4, cam.z * factor));
    cam.x = px - ((px - cam.x) / cam.z) * next;
    cam.y = py - ((py - cam.y) / cam.z) * next;
    cam.z = next;
    draw();
  };

  const escapeHtml = (value: string) => value.replace(/[&<>"]/g, (ch) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;" })[ch] ?? ch);

  const matches = () => {
    if (!query) return [];
    return visibleNodes()
      .filter((node) => node.title.toLowerCase().includes(query))
      .sort((a, b) => a.title.localeCompare(b.title, undefined, { sensitivity: "base" }))
      .slice(0, 8);
  };

  const centerOn = (node: GraphNode) => {
    const width = canvas.clientWidth || 640;
    const height = canvas.clientHeight || 480;
    cam.x = width / 2 - node.x * cam.z;
    cam.y = height / 2 - node.y * cam.z;
  };

  const choose = (node: GraphNode, recenter: boolean) => {
    selected = node;
    selectedEdge = null;
    if (recenter) centerOn(node);
    paintPanel();
    draw();
  };

  const paintHits = () => {
    if (!hits) return;
    if (!query || document.activeElement !== search) {
      hits.hidden = true;
      if (!query) hits.innerHTML = "";
      return;
    }
    const found = matches();
    hits.hidden = false;
    hits.innerHTML = found.length
      ? found.map((node) => `<li><button type="button" data-graph-hit="${escapeHtml(node.id)}">${escapeHtml(node.title)}</button></li>`).join("")
      : `<li><p class="nv-graph-pick">${escapeHtml(label(host, "labelNomatch", ""))}</p></li>`;
    hits.querySelectorAll<HTMLButtonElement>("[data-graph-hit]").forEach((button) => {
      button.addEventListener("click", () => {
        const node = nodes.find((item) => item.id === button.dataset.graphHit);
        if (!node) return;
        choose(node, true);
        if (search) search.value = node.title;
        query = node.title.toLowerCase();
        hits.hidden = true;
        draw();
      });
    });
  };

  const paintPanel = () => {
    if (!selected && !selectedEdge) {
      panel.innerHTML = `<p class="nv-graph-pick">${escapeHtml(label(host, "labelPick", ""))}</p>`;
      return;
    }
    if (selectedEdge && !selected) {
      const source = nodes.find((node) => node.id === selectedEdge?.sourceId);
      const target = nodes.find((node) => node.id === selectedEdge?.targetId);
      panel.innerHTML = `
        <p class="nv-kicker">${escapeHtml(label(host, "labelLinks", ""))}</p>
        <h2>${escapeHtml(source?.title || "")} → ${escapeHtml(target?.title || "")}</h2>
        <button type="button" class="nv-ghost" data-graph-remove-edge>${escapeHtml(label(host, "labelRemove", ""))}</button>`;
      panel.querySelector("[data-graph-remove-edge]")?.addEventListener("click", () => {
        if (selectedEdge) void changeLink(selectedEdge.sourceId, selectedEdge.targetId, false);
      });
      return;
    }
    if (!selected) return;
    const outgoing = edges.filter((edge) => edge.sourceId === selected?.id);
    const incoming = edges.filter((edge) => edge.targetId === selected?.id);
    const row = (edge: GraphEdge, otherId: string, outgoingLink: boolean) => {
      const other = nodes.find((node) => node.id === otherId);
      return `<li><button type="button" data-graph-focus="${escapeHtml(otherId)}">${escapeHtml(other?.title || otherId)}</button><button type="button" class="nv-ghost" data-graph-drop="${outgoingLink ? "out" : "in"}" data-source="${escapeHtml(edge.sourceId)}" data-target="${escapeHtml(edge.targetId)}">${escapeHtml(label(host, "labelRemove", ""))}</button></li>`;
    };
    panel.innerHTML = `
      <p class="nv-kicker">${escapeHtml(label(host, "labelPanel", ""))}</p>
      <h2>${escapeHtml(selected.title)}</h2>
      <div class="nv-graph-panel-actions">
        <a class="nv-btn" href="/notes/${selected.id}">${escapeHtml(label(host, "labelOpen", ""))}</a>
        <a class="nv-ghost" href="/graph/${selected.id}">${escapeHtml(label(host, "labelLocal", ""))}</a>
      </div>
      <label class="nv-graph-connect">
        <span>${escapeHtml(label(host, "labelConnect", ""))}</span>
        <input data-graph-connect type="search" maxlength="80" placeholder="${escapeHtml(label(host, "labelConnectTo", ""))}" />
      </label>
      <ul class="nv-graph-suggest" data-graph-suggest hidden></ul>
      <p class="nv-graph-status" data-graph-status hidden></p>
      <h3>${escapeHtml(label(host, "labelOutgoing", ""))}</h3>
      ${outgoing.length ? `<ul>${outgoing.map((edge) => row(edge, edge.targetId, true)).join("")}</ul>` : `<p class="nv-graph-pick">${escapeHtml(label(host, "labelNone", ""))}</p>`}
      <h3>${escapeHtml(label(host, "labelIncoming", ""))}</h3>
      ${incoming.length ? `<ul>${incoming.map((edge) => row(edge, edge.sourceId, false)).join("")}</ul>` : `<p class="nv-graph-pick">${escapeHtml(label(host, "labelNone", ""))}</p>`}`;
    panel.querySelectorAll<HTMLButtonElement>("[data-graph-focus]").forEach((button) => {
      button.addEventListener("click", () => {
        selected = nodes.find((node) => node.id === button.dataset.graphFocus) ?? selected;
        selectedEdge = null;
        paintPanel();
        draw();
      });
    });
    panel.querySelectorAll<HTMLButtonElement>("[data-graph-drop]").forEach((button) => {
      button.addEventListener("click", () => {
        void changeLink(button.dataset.source || "", button.dataset.target || "", false);
      });
    });
    const input = panel.querySelector("[data-graph-connect]") as HTMLInputElement | null;
    const suggest = panel.querySelector("[data-graph-suggest]") as HTMLElement | null;
    input?.addEventListener("input", () => {
      const term = input.value.trim();
      if (!suggest) return;
      if (term.length < 1) {
        suggest.hidden = true;
        suggest.innerHTML = "";
        return;
      }
      void fetch(`/api/notes/lookup?q=${encodeURIComponent(term)}`, { credentials: "same-origin" })
        .then((response) => response.ok ? response.json() as Promise<LookupPage[]> : [])
        .then((pages) => {
          const current = selected;
          if (!current || !suggest) return;
          suggest.hidden = false;
          suggest.innerHTML = pages
            .map((page) => ({ id: String(page.id ?? page.Id ?? ""), title: String(page.title ?? page.Title ?? "") }))
            .filter((page) => page.id && page.id !== current.id)
            .slice(0, 8)
            .map((page) => `<li><button type="button" data-graph-add="${escapeHtml(page.id)}">${escapeHtml(page.title)}</button></li>`)
            .join("");
          suggest.querySelectorAll<HTMLButtonElement>("[data-graph-add]").forEach((button) => {
            button.addEventListener("click", () => {
              void changeLink(current.id, button.dataset.graphAdd || "", true);
            });
          });
        });
    });
  };

  const status = (message: string) => {
    const node = panel.querySelector("[data-graph-status]") as HTMLElement | null;
    if (!node) return;
    node.hidden = !message;
    node.textContent = message;
  };

  const applyGraph = (data: GraphDto) => {
    const previous = new Map(nodes.map((node) => [node.id, node]));
    nodes = data.nodes.map((node) => {
      const old = previous.get(node.id);
      return { ...node, x: old?.x ?? 0, y: old?.y ?? 0, vx: 0, vy: 0, pinned: old?.pinned };
    });
    edges = data.edges;
    if (selected) selected = nodes.find((node) => node.id === selected?.id) ?? null;
    if (selectedEdge) {
      selectedEdge = edges.find((edge) => edge.sourceId === selectedEdge?.sourceId && edge.targetId === selectedEdge?.targetId) ?? null;
    }
    if (empty) empty.hidden = nodes.length > 0;
    if (nodes.some((node) => node.x === 0 && node.y === 0)) layout();
    paintPanel();
    if (reduce) settle();
    draw();
  };

  const changeLink = async (sourceId: string, targetId: string, add: boolean) => {
    if (!sourceId || !targetId) return;
    const params = new URLSearchParams();
    if (around) {
      params.set("around", around);
      params.set("depth", String(depth));
    }
    const queryString = params.size ? `?${params}` : "";
    const response = add
      ? await fetch(`/api/graph/links${queryString}`, {
        method: "POST",
        credentials: "same-origin",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ sourceId, targetId })
      })
      : await fetch(`/api/graph/links?sourceId=${encodeURIComponent(sourceId)}&targetId=${encodeURIComponent(targetId)}${around ? `&around=${encodeURIComponent(around)}&depth=${depth}` : ""}`, {
        method: "DELETE",
        credentials: "same-origin"
      });
    if (!response.ok) {
      status(await readError(response, label(host, "labelFailed", "")));
      window.noteValutToast?.error(label(host, "labelFailed", ""));
      return;
    }
    applyGraph(asGraph(await response.json() as Record<string, unknown>));
    const message = label(host, add ? "labelSaved" : "labelRemoved", "");
    status(message);
    window.noteValutToast?.success(message);
  };

  const reload = () => {
    void loadGraph(around || null, depth).then((data) => {
      applyGraph(data);
      settle();
      fit();
    }).catch(() => {
      if (empty) empty.hidden = false;
    });
  };

  canvas.addEventListener("pointerdown", (event) => {
    const node = nodeAt(event);
    canvas.setPointerCapture(event.pointerId);
    drag = { kind: node ? "node" : "pan", node: node ?? undefined, x: event.clientX, y: event.clientY, moved: false };
    if (node) node.pinned = true;
  }, { signal });
  canvas.addEventListener("pointermove", (event) => {
    if (!drag) {
      hover = nodeAt(event);
      canvas.style.cursor = hover ? "pointer" : "grab";
      return;
    }
    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (Math.hypot(dx, dy) > 3) drag.moved = true;
    if (drag.kind === "pan") {
      cam.x += dx;
      cam.y += dy;
    } else if (drag.node) {
      drag.node.x += dx / cam.z;
      drag.node.y += dy / cam.z;
    }
    drag.x = event.clientX;
    drag.y = event.clientY;
    draw();
  }, { signal });
  canvas.addEventListener("pointerup", (event) => {
    const current = drag;
    drag = null;
    if (!current) return;
    if (current.kind === "node" && current.node) current.node.pinned = false;
    if (current.moved) return;
    const node = nodeAt(event);
    if (node) {
      selected = node;
      selectedEdge = null;
      paintPanel();
      draw();
      return;
    }
    const edge = edgeAt(event);
    selectedEdge = edge;
    selected = null;
    paintPanel();
    draw();
  }, { signal });
  canvas.addEventListener("dblclick", (event) => {
    const node = nodeAt(event);
    if (node) window.location.href = `/notes/${node.id}`;
  }, { signal });
  canvas.addEventListener("wheel", (event) => {
    event.preventDefault();
    const box = canvas.getBoundingClientRect();
    zoomBy(event.deltaY < 0 ? 1.08 : 0.92, event.clientX - box.left, event.clientY - box.top);
  }, { signal, passive: false });
  search?.addEventListener("input", () => {
    query = search.value.trim().toLowerCase();
    paintHits();
    draw();
  }, { signal });
  search?.addEventListener("keydown", (event) => {
    if (event.key !== "Enter") return;
    event.preventDefault();
    const node = matches()[0];
    if (!node) return;
    choose(node, true);
    if (hits) hits.hidden = true;
  }, { signal });
  search?.addEventListener("blur", () => {
    window.setTimeout(() => {
      if (hits && document.activeElement !== search) hits.hidden = true;
    }, 120);
  }, { signal });
  host.querySelector("[data-graph-zoom-in]")?.addEventListener("click", () => zoomBy(1.15), { signal });
  host.querySelector("[data-graph-zoom-out]")?.addEventListener("click", () => zoomBy(0.87), { signal });
  host.querySelector("[data-graph-fit]")?.addEventListener("click", () => fit(), { signal });
  host.querySelector("[data-graph-relayout]")?.addEventListener("click", () => {
    layout();
    settle();
    fit();
  }, { signal });
  orphanButton?.addEventListener("click", () => {
    hideOrphans = !hideOrphans;
    orphanButton.setAttribute("aria-pressed", hideOrphans ? "true" : "false");
    orphanButton.textContent = hideOrphans ? label(host, "labelShow", "") : label(host, "labelHide", "");
    paintHits();
    fit();
  }, { signal });
  depthSelect?.addEventListener("change", () => {
    depth = Number(depthSelect.value || 2);
    reload();
  }, { signal });
  window.addEventListener("keydown", (event) => {
    if (event.key === "Escape") {
      selected = null;
      selectedEdge = null;
      if (hits) hits.hidden = true;
      paintPanel();
      draw();
    }
    if ((event.key === "Delete" || event.key === "Backspace") && selectedEdge && !(event.target instanceof HTMLInputElement)) {
      event.preventDefault();
      void changeLink(selectedEdge.sourceId, selectedEdge.targetId, false);
    }
    if (event.key === "Enter" && selected && !(event.target instanceof HTMLInputElement)) {
      window.location.href = `/notes/${selected.id}`;
    }
  }, { signal });
  window.addEventListener("resize", () => {
    resize();
    fit();
  }, { signal });

  resize();
  void loadGraph(around || null, depth).then((data) => {
    applyGraph(data);
    layout();
    settle();
    fit();
    if (!reduce) tick();
    else draw();
  }).catch(() => {
    if (empty) empty.hidden = false;
  });

  (host as HTMLElement & { stopGraph?: () => void }).stopGraph = () => {
    running = false;
    window.cancelAnimationFrame(frame);
    abort.abort();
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
