import { Debouncer } from "@tanstack/pacer";
import {
  columnFilteringFeature,
  constructTable,
  createFilteredRowModel,
  createSortedRowModel,
  filterFns,
  globalFilteringFeature,
  rowSortingFeature,
  sortFns,
  tableFeatures
} from "@tanstack/table-core";
import { storeReactivityBindings } from "@tanstack/table-core/store-reactivity-bindings";

const loadedChunks = new Map<string, Promise<void>>();

function assetUrl(path: string) {
  const mapped = window.nvAssets?.[path];
  const src = mapped || path;
  return src.startsWith("/") ? src : `/${src}`;
}

function loadChunk(path: string) {
  const existing = loadedChunks.get(path);
  if (existing) return existing;
  const pending = new Promise<void>((resolve, reject) => {
    const script = document.createElement("script");
    script.src = assetUrl(path);
    script.async = false;
    script.onload = () => resolve();
    script.onerror = () => {
      loadedChunks.delete(path);
      script.remove();
      reject(new Error(path));
    };
    document.body.appendChild(script);
  });
  loadedChunks.set(path, pending);
  return pending;
}

const sheetFeatures = tableFeatures({
  coreReactivityFeature: storeReactivityBindings(),
  rowSortingFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns,
  globalFilteringFeature,
  columnFilteringFeature,
  filteredRowModel: createFilteredRowModel(),
  filterFns
});

type EmbedPdfViewer = HTMLElement & {
  config?: Record<string, unknown>;
};

const state: {
  root: Element | null;
  page: number;
  pages: number;
  zoom: number;
  pdfUrl: string | null;
} = {
  root: null,
  page: 1,
  pages: 1,
  zoom: 1,
  pdfUrl: null
};

let embedPdfReady: Promise<void> | null = null;

let escapeHandler: ((event: KeyboardEvent) => void) | null = null;

function fileUrl(id: string, download = false) {
  return download ? `/api/files/${id}/download` : `/api/files/${id}`;
}

async function fetchBuffer(id: string) {
  const response = await fetch(fileUrl(id), { credentials: "same-origin" });
  if (!response.ok) throw new Error(window.nvT("js.fileOpen"));
  return response.arrayBuffer();
}

async function fetchText(id: string) {
  const response = await fetch(fileUrl(id), { credentials: "same-origin" });
  if (!response.ok) throw new Error(window.nvT("js.fileOpen"));
  return response.text();
}

function clear(host: HTMLElement) {
  host.querySelectorAll("video").forEach((node) => {
    if (!(node instanceof HTMLVideoElement)) return;
    node.pause();
    node.removeAttribute("src");
    node.load();
  });
  host.replaceChildren();
}

function message(host: HTMLElement, text: string) {
  const p = document.createElement("p");
  p.className = "nv-view-empty";
  p.textContent = text;
  host.append(p);
}

function iconButton(label: string, icon: string, onClick: () => void) {
  const button = document.createElement("button");
  button.type = "button";
  button.setAttribute("aria-label", label);
  button.innerHTML = window.noteValutIcons?.svg(icon) || label;
  button.addEventListener("click", onClick);
  return button;
}

function toolButton(label: string, onClick: () => void) {
  const button = document.createElement("button");
  button.type = "button";
  button.textContent = label;
  button.addEventListener("click", onClick);
  return button;
}

function parseCsv(text: string) {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < text.length; i += 1) {
    const ch = text[i];
    if (quoted) {
      if (ch === '"' && text[i + 1] === '"') {
        cell += '"';
        i += 1;
      } else if (ch === '"') {
        quoted = false;
      } else {
        cell += ch;
      }
      continue;
    }
    if (ch === '"') quoted = true;
    else if (ch === ",") {
      row.push(cell);
      cell = "";
    } else if (ch === "\n") {
      row.push(cell);
      rows.push(row);
      row = [];
      cell = "";
    } else if (ch !== "\r") {
      cell += ch;
    }
  }
  if (cell.length || row.length) {
    row.push(cell);
    rows.push(row);
  }
  return rows;
}

function columnName(index: number) {
  let name = "";
  let value = index + 1;
  while (value > 0) {
    const rest = (value - 1) % 26;
    name = String.fromCharCode(65 + rest) + name;
    value = Math.floor((value - 1) / 26);
  }
  return name;
}

function renderTable(host: HTMLElement, rows: string[][], query = "", sort = "", desc = false, onSort?: (column: string) => void) {
  host.replaceChildren();
  const needle = query.trim();
  const header = rows[0] || [];
  const width = Math.max(header.length, ...rows.slice(1).map((row) => row.length), 1);
  const data = rows.slice(1).map((row, index) => {
    const record: Record<string, string> = { id: String(index) };
    for (let col = 0; col < width; col += 1) record["c" + col] = row[col] ?? "";
    return record;
  });
  const table = constructTable({
    features: sheetFeatures,
    columns: Array.from({ length: width }, (_, col) => ({
      id: "c" + col,
      accessorFn: (row: Record<string, string>) => row["c" + col] ?? "",
      header: header[col] || columnName(col)
    })),
    data,
    globalFilterFn: "includesString",
    getRowId: (row: Record<string, string>) => row.id
  });
  table.setGlobalFilter(needle);
  table.setSorting(sort ? [{ id: sort, desc }] : []);
  const visible = table.getRowModel().rows.map((row) => rows[Number(row.id) + 1] ?? []);
  const wrap = document.createElement("div");
  wrap.className = "nv-sheet-wrap";
  const grid = document.createElement("table");
  grid.className = "nv-sheet-grid";
  const head = document.createElement("tr");
  const corner = document.createElement("th");
  corner.className = "nv-sheet-index";
  corner.textContent = "";
  head.append(corner);
  for (let col = 0; col < width; col += 1) {
    const cell = document.createElement("th");
    const button = document.createElement("button");
    button.type = "button";
    button.className = "nv-sheet-sort";
    const id = "c" + col;
    button.textContent = (header[col] || columnName(col)) + (sort === id ? (desc ? " ↓" : " ↑") : "");
    button.addEventListener("click", () => onSort?.(id));
    cell.append(button);
    head.append(cell);
  }
  grid.append(head);
  visible.slice(0, 400).forEach((row, index) => {
    const tr = document.createElement("tr");
    const mark = document.createElement("th");
    mark.className = "nv-sheet-index";
    mark.textContent = String(index + 1);
    tr.append(mark);
    for (let col = 0; col < width; col += 1) {
      const cell = document.createElement("td");
      cell.textContent = row[col] ?? "";
      tr.append(cell);
    }
    grid.append(tr);
  });
  wrap.append(grid);
  host.append(wrap);
  const note = document.createElement("p");
  note.className = "nv-view-meta";
  const matched = table.getFilteredRowModel().rows.length;
  const shown = Math.min(visible.length, 400);
  note.textContent = needle
    ? (matched === 1 ? window.nvT("js.matchingOne") : window.nvT("js.matchingMany", matched))
    : `${rows.length === 1 ? window.nvT("js.rowOne") : window.nvT("js.rowMany", rows.length)} · ${width === 1 ? window.nvT("js.colOne") : window.nvT("js.colMany", width)}`;
  host.append(note);
  if (matched > 400) {
    message(host, window.nvT("js.firstRows", matched));
  }
  if (!rows.length) message(host, window.nvT("js.sheetEmpty"));
}

function renderSheet(host: HTMLElement, rows: string[][]) {
  const shell = document.createElement("div");
  shell.className = "nv-sheet-view";
  const bar = document.createElement("div");
  bar.className = "nv-view-tools";
  const search = document.createElement("input");
  search.type = "search";
  search.placeholder = window.nvT("js.filterRows");
  search.setAttribute("aria-label", window.nvT("js.filterRows"));
  const body = document.createElement("div");
  let sort = "";
  let desc = false;
  const draw = () => renderTable(body, rows, search.value, sort, desc, (column) => {
    if (sort === column) desc = !desc;
    else {
      sort = column;
      desc = false;
    }
    draw();
  });
  const filterSoon = new Debouncer(() => draw(), { wait: 180 });
  search.addEventListener("input", () => filterSoon.maybeExecute());
  bar.append(search);
  shell.append(bar, body);
  host.append(shell);
  draw();
}

function renderXmlNode(node: Node, depth: number): HTMLElement | null {
  if (node.nodeType === Node.TEXT_NODE) {
    const text = node.textContent?.trim();
    if (!text) return null;
    const span = document.createElement("span");
    span.className = "nv-xml-text";
    span.textContent = text;
    return span;
  }
  if (node.nodeType !== Node.ELEMENT_NODE) return null;
  const element = node as Element;
  const item = document.createElement("div");
  item.className = "nv-xml-node";
  item.style.setProperty("--depth", String(depth));
  const name = document.createElement("button");
  name.type = "button";
  name.className = "nv-xml-tag";
  name.textContent = `<${element.tagName}>`;
  const kids = document.createElement("div");
  kids.className = "nv-xml-kids";
  [...element.attributes].forEach((attr) => {
    const line = document.createElement("div");
    line.className = "nv-xml-attr";
    line.textContent = `${attr.name}="${attr.value}"`;
    kids.append(line);
  });
  [...element.childNodes].forEach((child) => {
    const rendered = renderXmlNode(child, depth + 1);
    if (rendered) kids.append(rendered);
  });
  name.addEventListener("click", () => {
    const open = kids.hidden;
    kids.hidden = !open;
    name.classList.toggle("shut", kids.hidden);
  });
  item.append(name, kids);
  return item;
}

function renderText(host: HTMLElement, text: string) {
  const shell = document.createElement("div");
  shell.className = "nv-text-view";
  const bar = document.createElement("div");
  bar.className = "nv-view-tools";
  const lines = text.replace(/\n$/, "").split("\n");
  const meta = document.createElement("span");
  meta.textContent = lines.length === 1 ? window.nvT("js.lineOne") : window.nvT("js.lineMany", lines.length);
  const wrap = toolButton(window.nvT("js.wrap"), () => {
    shell.classList.toggle("is-wrap");
    wrap.classList.toggle("on", shell.classList.contains("is-wrap"));
  });
  wrap.classList.add("on");
  shell.classList.add("is-wrap");
  bar.append(meta, wrap);
  const body = document.createElement("div");
  body.className = "nv-text-body";
  const gutter = document.createElement("pre");
  gutter.className = "nv-text-gutter";
  gutter.textContent = lines.map((_, index) => String(index + 1)).join("\n");
  const pre = document.createElement("pre");
  pre.className = "nv-view-source";
  pre.textContent = text;
  body.append(gutter, pre);
  shell.append(bar, body);
  host.append(shell);
}

function renderImage(host: HTMLElement, file: NoteValutFile) {
  const shell = document.createElement("div");
  shell.className = "nv-image-view";
  const bar = document.createElement("div");
  bar.className = "nv-view-tools";
  const frame = document.createElement("div");
  frame.className = "nv-image-frame";
  const img = document.createElement("img");
  img.className = "nv-view-image";
  img.alt = file.fileName;
  img.src = file.url || fileUrl(file.id);
  let zoom = 1;
  let turn = 0;
  const apply = () => {
    img.style.transform = `scale(${zoom}) rotate(${turn}deg)`;
  };
  bar.append(
    iconButton(window.nvT("js.zoomOut"), "zoom-out", () => {
      zoom = Math.max(0.4, +(zoom - 0.2).toFixed(2));
      apply();
    }),
    iconButton(window.nvT("js.zoomIn"), "zoom-in", () => {
      zoom = Math.min(3, +(zoom + 0.2).toFixed(2));
      apply();
    }),
    iconButton(window.nvT("js.rotate"), "rotate-cw", () => {
      turn = (turn + 90) % 360;
      apply();
    }),
    toolButton(window.nvT("js.fit"), () => {
      zoom = 1;
      turn = 0;
      apply();
    })
  );
  frame.append(img);
  shell.append(bar, frame);
  host.append(shell);
}

function formatTime(value: number) {
  if (!Number.isFinite(value)) return "0:00";
  const total = Math.max(0, Math.floor(value));
  const minutes = Math.floor(total / 60);
  const seconds = String(total % 60).padStart(2, "0");
  return `${minutes}:${seconds}`;
}

function renderVideo(host: HTMLElement, file: NoteValutFile) {
  const shell = document.createElement("div");
  shell.className = "nv-video";
  const video = document.createElement("video");
  video.playsInline = true;
  video.preload = "metadata";
  video.src = file.url || fileUrl(file.id);
  const bar = document.createElement("div");
  bar.className = "nv-video-bar";
  const play = iconButton(window.nvT("js.play"), "play", () => {
    if (video.paused) void video.play();
    else video.pause();
  });
  const seek = document.createElement("input");
  seek.type = "range";
  seek.min = "0";
  seek.max = "0";
  seek.step = "0.1";
  seek.value = "0";
  seek.setAttribute("aria-label", window.nvT("js.seek"));
  const time = document.createElement("span");
  time.className = "nv-video-time";
  time.textContent = "0:00 / 0:00";
  const mute = iconButton(window.nvT("js.mute"), "volume-2", () => {
    video.muted = !video.muted;
    mute.innerHTML = window.noteValutIcons?.svg(video.muted ? "volume-x" : "volume-2") || "";
    mute.setAttribute("aria-label", video.muted ? window.nvT("js.unmute") : window.nvT("js.mute"));
  });
  const full = iconButton(window.nvT("js.fullscreen"), "maximize", () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void shell.requestFullscreen();
  });
  const clip = iconButton(window.nvT("clip.open"), "scissors", () => {
    void clipAttached(file);
  });
  const sync = () => {
    play.innerHTML = window.noteValutIcons?.svg(video.paused ? "play" : "pause") || "";
    play.setAttribute("aria-label", video.paused ? window.nvT("js.play") : window.nvT("js.pause"));
    seek.max = String(video.duration || 0);
    seek.value = String(video.currentTime || 0);
    time.textContent = `${formatTime(video.currentTime)} / ${formatTime(video.duration)}`;
  };
  video.addEventListener("play", sync);
  video.addEventListener("pause", sync);
  video.addEventListener("timeupdate", sync);
  video.addEventListener("loadedmetadata", sync);
  video.addEventListener("error", () => {
    message(shell, window.nvT("js.videoFail"));
  });
  seek.addEventListener("input", () => {
    video.currentTime = Number(seek.value);
  });
  video.addEventListener("click", () => {
    if (video.paused) void video.play();
    else video.pause();
  });
  bar.append(play, seek, time, mute, clip, full);
  shell.append(video, bar);
  host.append(shell);
}

async function ensureEmbedPdf() {
  if (customElements.get("embedpdf-viewer")) return;
  embedPdfReady ??= new Promise<void>((resolve, reject) => {
    const script = document.createElement("script");
    script.type = "module";
    script.src = "/build/embedpdf/embedpdf.js";
    script.onload = () => resolve();
    script.onerror = () => reject(new Error(window.nvT("js.fileOpen")));
    document.head.append(script);
  });
  await embedPdfReady;
}

async function renderEmbeddedPdf(host: HTMLElement, file: NoteValutFile) {
  clear(host);
  await ensureEmbedPdf();
  const data = await fetchBuffer(file.id);
  const viewer = document.createElement("embedpdf-viewer") as EmbedPdfViewer;
  viewer.className = "nv-embed-pdf";
  const dark = document.documentElement.classList.contains("dark");
  viewer.config = {
    src: new Blob([data], { type: "application/pdf" }),
    readOnly: true,
    locale: document.documentElement.lang || "en",
    theme: { preference: dark ? "dark" : "light", accent: "#2c4a3e" },
    engine: {
      assetsUrl: "/build/embedpdf/",
      worker: "/build/embedpdf/embedpdf-worker.js",
      encoderWorker: "/build/embedpdf/encoder-worker.js"
    }
  };
  host.append(viewer);
}

function bindEscape() {
  if (escapeHandler) document.removeEventListener("keydown", escapeHandler);
  escapeHandler = (event) => {
    if (event.key !== "Escape") return;
    if (!document.querySelector("[data-file-viewer]")) return;
    event.preventDefault();
    void window.__nvFilePage?.invokeMethodAsync("CloseViewer");
  };
  document.addEventListener("keydown", escapeHandler);
}

async function render(host: HTMLElement, file: NoteValutFile) {
  state.root = host.closest("[data-file-viewer]") || host;
  state.page = 1;
  state.zoom = 1;
  if (state.pdfUrl) {
    URL.revokeObjectURL(state.pdfUrl);
    state.pdfUrl = null;
  }
  clear(host);
  bindEscape();
  message(host, window.nvT("js.openingFile"));
  try {
    if (file.kind === "image") {
      clear(host);
      renderImage(host, file);
      return;
    }
    if (file.kind === "video") {
      clear(host);
      renderVideo(host, file);
      return;
    }
    if (file.kind === "pdf") {
      await renderEmbeddedPdf(host, file);
      return;
    }
    if (file.kind === "csv") {
      const rows = parseCsv(await fetchText(file.id));
      clear(host);
      renderSheet(host, rows);
      return;
    }
    if (file.kind === "sheet") {
      await loadChunk("build/sheet.js");
      const sheets = window.noteValutSheet?.read(await fetchBuffer(file.id)) ?? [];
      clear(host);
      const tabs = document.createElement("div");
      tabs.className = "nv-sheet-tabs";
      const body = document.createElement("div");
      const show = (name: string) => {
        body.replaceChildren();
        const rows = sheets.find((sheet) => sheet.name === name)?.rows ?? [];
        renderSheet(body, rows.length ? rows : [[]]);
        tabs.querySelectorAll("button").forEach((button) => button.classList.toggle("on", button.textContent === name));
      };
      sheets.forEach((sheet, index) => {
        const button = document.createElement("button");
        button.type = "button";
        button.textContent = sheet.name;
        button.addEventListener("click", () => show(sheet.name));
        tabs.append(button);
        if (index === 0) show(sheet.name);
      });
      host.append(tabs, body);
      return;
    }
    if (file.kind === "xml") {
      const text = await fetchText(file.id);
      clear(host);
      const shell = document.createElement("div");
      shell.className = "nv-xml-view";
      const bar = document.createElement("div");
      bar.className = "nv-view-tools";
      const treeButton = toolButton(window.nvT("js.tree"), () => show("tree"));
      const sourceButton = toolButton(window.nvT("js.source"), () => show("source"));
      const body = document.createElement("div");
      const xml = new DOMParser().parseFromString(text, "application/xml");
      const broken = Boolean(xml.querySelector("parsererror"));
      const show = (mode: "tree" | "source") => {
        body.replaceChildren();
        treeButton.classList.toggle("on", mode === "tree");
        sourceButton.classList.toggle("on", mode === "source");
        if (mode === "source" || broken) {
          const pre = document.createElement("pre");
          pre.className = "nv-view-source";
          pre.textContent = text;
          body.append(pre);
          if (broken) message(body, window.nvT("js.xmlFail"));
          return;
        }
        const tree = document.createElement("div");
        tree.className = "nv-xml-tree";
        const root = renderXmlNode(xml.documentElement, 0);
        if (root) tree.append(root);
        body.append(tree);
      };
      bar.append(treeButton, sourceButton);
      shell.append(bar, body);
      host.append(shell);
      show(broken ? "source" : "tree");
      return;
    }
    if (file.kind === "text") {
      const text = await fetchText(file.id);
      clear(host);
      renderText(host, text);
      return;
    }
    clear(host);
    message(host, window.nvT("js.noPreview"));
  } catch (error) {
    clear(host);
    message(host, window.nvErr(error instanceof Error ? error.message : window.nvT("js.fileOpen")));
  }
}

function close() {
  const host = document.querySelector("[data-view-host]");
  if (host instanceof HTMLElement) clear(host);
  if (escapeHandler) {
    document.removeEventListener("keydown", escapeHandler);
    escapeHandler = null;
  }
  if (state.pdfUrl) {
    URL.revokeObjectURL(state.pdfUrl);
    state.pdfUrl = null;
  }
  state.root = null;
}

async function pdfStep(_delta: number) {
}

async function pdfZoom(_delta: number) {
}

async function exportPdf(title: string, html: string) {
  await loadChunk("build/pdf-export.js");
  await window.noteValutPdf?.exportPdf(title, html);
}

async function exportPdfBytes(title: string, html: string) {
  await loadChunk("build/pdf-export.js");
  return await window.noteValutPdf?.exportPdfBytes(title, html) ?? "";
}

const maxUpload = 12 * 1024 * 1024;

function upload(noteId: string, file: File, onProgress?: (ratio: number) => void) {
  return new Promise<{ id: string; fileName: string; kind: string }>((resolve, reject) => {
    const body = new FormData();
    body.append("file", file, file.name);
    const request = new XMLHttpRequest();
    request.open("POST", `/api/notes/${noteId}/files`);
    request.withCredentials = true;
    request.upload.onprogress = (event) => {
      if (event.lengthComputable) onProgress?.(event.loaded / event.total);
    };
    request.onload = () => {
      let payload: { error?: string; id: string; fileName: string; kind: string } = { id: "", fileName: file.name, kind: "file" };
      try {
        payload = JSON.parse(request.responseText || "{}") as typeof payload;
      } catch {
        payload = { id: "", fileName: file.name, kind: "file" };
      }
      if (request.status < 200 || request.status >= 300) {
        reject(new Error(window.nvErr(payload.error || window.nvT("js.attachFail"))));
        return;
      }
      onProgress?.(1);
      resolve(payload);
    };
    request.onerror = () => reject(new Error(window.nvT("js.attachFail")));
    request.send(body);
  });
}

function queueHost() {
  return document.querySelector("[data-upload-queue]");
}

function queueRow(file: File) {
  const host = queueHost();
  if (!(host instanceof HTMLElement)) return null;
  host.hidden = false;
  const row = document.createElement("div");
  row.className = "nv-upload-row";
  row.innerHTML = `<strong></strong><span>0%</span><i></i>`;
  const name = row.querySelector("strong");
  if (name) name.textContent = file.name;
  host.append(row);
  return row;
}

function setQueue(row: HTMLElement | null, ratio: number, label?: string) {
  if (!row) return;
  const pct = Math.round(Math.min(1, Math.max(0, ratio)) * 100);
  const text = row.querySelector("span");
  const bar = row.querySelector("i");
  if (text) text.textContent = label || `${pct}%`;
  if (bar instanceof HTMLElement) bar.style.width = `${pct}%`;
  if (label) row.classList.add("is-error");
}

function clearQueueSoon() {
  const host = queueHost();
  if (!(host instanceof HTMLElement)) return;
  window.setTimeout(() => {
    if (host.querySelector(".nv-upload-row:not(.is-error)")) {
      host.querySelectorAll(".nv-upload-row:not(.is-error)").forEach((row) => row.remove());
    }
    host.hidden = host.childElementCount === 0;
  }, 700);
}

function isVideoFile(file: File) {
  return file.type.startsWith("video/") || /\.(mp4|webm|ogg|ogv|mov|m4v)$/i.test(file.name);
}

async function prepareUpload(file: File) {
  if (!isVideoFile(file)) return file;
  await loadChunk("build/video-clip.js");
  if (!window.noteValutClip) return file;
  return window.noteValutClip.offer(file);
}

async function clipAttached(file: NoteValutFile) {
  const page = window.__nvFilePage;
  if (!page || !file.id) return;
  try {
    await loadChunk("build/video-clip.js");
    const clipped = await window.noteValutClip?.fromUrl(file.url || fileUrl(file.id), file.fileName);
    if (!clipped) return;
    const noteId = await page.invokeMethodAsync("CurrentNoteId") as string;
    await upload(noteId, clipped);
    await page.invokeMethodAsync("OnFilesChanged");
    window.noteValutToast?.success(window.nvT("clip.saved"));
  } catch (error) {
    window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("clip.fail")));
  }
}

async function attachPicked(noteId: string, dotNet: DotNetRef) {
  const input = document.querySelector("[data-uploader] input[type=file]");
  const files = input instanceof HTMLInputElement ? [...(input.files || [])] : [];
  await attachFiles(noteId, files, dotNet, false);
  if (input instanceof HTMLInputElement) input.value = "";
}

async function attachFiles(noteId: string, files: File[], dotNet: DotNetRef, insertImages: boolean) {
  const batch = files.slice(0, 8);
  if (!batch.length) return;
  let attached = 0;
  for (const file of batch) {
    const row = queueRow(file);
    if (file.size <= 0 || file.size > maxUpload) {
      setQueue(row, 1, window.nvT("js.tooLarge"));
      window.noteValutToast?.warning({
        message: window.nvT("js.overSize", file.name),
        detail: window.nvT("js.smaller")
      });
      continue;
    }
    try {
      const ready = await prepareUpload(file);
      if (!ready) {
        row?.remove();
        continue;
      }
      if (ready.size > maxUpload) {
        setQueue(row, 1, window.nvT("js.tooLarge"));
        window.noteValutToast?.warning({
          message: window.nvT("js.overSize", ready.name),
          detail: window.nvT("js.smaller")
        });
        continue;
      }
      const saved = await upload(noteId, ready, (ratio) => setQueue(row, ratio));
      if (insertImages && saved.kind === "image") {
        window.noteValutEditor?.insertImage(`/api/files/${saved.id}`, saved.fileName);
      }
      attached += 1;
    } catch (error) {
      setQueue(row, 1, window.nvT("js.failed"));
      window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("js.attachFail")));
    }
  }
  if (attached) {
    await dotNet.invokeMethodAsync("OnFilesChanged");
    window.noteValutToast?.success(attached === 1 ? window.nvT("js.fileAttached") : window.nvT("js.filesAttached"));
  }
  clearQueueSoon();
}

function bindDrop(root: HTMLElement, noteId: string, dotNet: DotNetRef) {
  if (!root || root.dataset.dropReady === "1") return;
  root.dataset.dropReady = "1";
  const stop = (event: Event) => {
    event.preventDefault();
    event.stopPropagation();
  };
  root.addEventListener("dragover", (event) => {
    stop(event);
    root.classList.add("is-drop");
  });
  root.addEventListener("dragleave", (event) => {
    if (!root.contains(event.relatedTarget as Node | null)) root.classList.remove("is-drop");
  });
  root.addEventListener("drop", async (event) => {
    stop(event);
    root.classList.remove("is-drop");
    if ((event.target as Element | null)?.closest("[data-uploader]")) return;
    const files = [...(event.dataTransfer?.files || [])];
    await attachFiles(noteId, files, dotNet, true);
  });
}

function bindUploader(noteId: string, dotNet: DotNetRef) {
  const zone = document.querySelector("[data-uploader]");
  if (!(zone instanceof HTMLElement) || zone.dataset.ready === "1") return;
  zone.dataset.ready = "1";
  const stop = (event: Event) => {
    event.preventDefault();
    event.stopPropagation();
  };
  zone.addEventListener("dragover", (event) => {
    stop(event);
    zone.classList.add("is-over");
  });
  zone.addEventListener("dragleave", (event) => {
    if (!zone.contains(event.relatedTarget as Node | null)) zone.classList.remove("is-over");
  });
  zone.addEventListener("drop", async (event) => {
    stop(event);
    zone.classList.remove("is-over");
    document.querySelector(".nv-editor")?.classList.remove("is-drop");
    const files = [...(event.dataTransfer?.files || [])];
    await attachFiles(noteId, files, dotNet, false);
  });
}

function bindPage(dotNet: DotNetRef) {
  window.__nvFilePage = dotNet;
}

function previewImage(src: string, alt?: string) {
  void window.__nvFilePage?.invokeMethodAsync("OpenImage", src, alt || window.nvT("js.image"));
}

window.noteValutFiles = {
  render,
  close,
  pdfStep,
  pdfZoom,
  exportPdf,
  exportPdfBytes,
  upload,
  bindDrop,
  bindUploader,
  bindPage,
  previewImage,
  attachPicked
};
