import html2pdf from "html2pdf.js";
import * as pdfjs from "pdfjs-dist";
import type { PDFDocumentProxy } from "pdfjs-dist";
import * as XLSX from "xlsx";

pdfjs.GlobalWorkerOptions.workerSrc = "/build/pdf.worker.min.mjs";

const state: {
  root: Element | null;
  page: number;
  pages: number;
  zoom: number;
  pdf: PDFDocumentProxy | null;
} = {
  root: null,
  page: 1,
  pages: 1,
  zoom: 1,
  pdf: null
};

function fileUrl(id: string, download = false) {
  return download ? `/api/files/${id}/download` : `/api/files/${id}`;
}

async function fetchBuffer(id: string) {
  const response = await fetch(fileUrl(id), { credentials: "same-origin" });
  if (!response.ok) throw new Error("That file could not be opened.");
  return response.arrayBuffer();
}

async function fetchText(id: string) {
  const response = await fetch(fileUrl(id), { credentials: "same-origin" });
  if (!response.ok) throw new Error("That file could not be opened.");
  return response.text();
}

function clear(host: HTMLElement) {
  host.replaceChildren();
}

function message(host: HTMLElement, text: string) {
  const p = document.createElement("p");
  p.className = "nv-view-empty";
  p.textContent = text;
  host.append(p);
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

function renderTable(host: HTMLElement, rows: string[][]) {
  const wrap = document.createElement("div");
  wrap.className = "nv-sheet-wrap";
  const table = document.createElement("table");
  table.className = "nv-sheet-grid";
  const width = rows.reduce((max, row) => Math.max(max, row.length), 0);
  rows.slice(0, 400).forEach((row, index) => {
    const tr = document.createElement("tr");
    const head = document.createElement(index === 0 ? "th" : "td");
    head.className = "nv-sheet-index";
    head.textContent = String(index + 1);
    tr.append(head);
    for (let col = 0; col < width; col += 1) {
      const cell = document.createElement(index === 0 ? "th" : "td");
      cell.textContent = row[col] ?? "";
      tr.append(cell);
    }
    table.append(tr);
  });
  wrap.append(table);
  host.append(wrap);
  if (rows.length > 400) {
    message(host, `Showing the first 400 of ${rows.length} rows.`);
  }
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

async function renderPdf(host: HTMLElement) {
  if (!state.pdf) return;
  clear(host);
  const page = await state.pdf.getPage(state.page);
  const viewport = page.getViewport({ scale: state.zoom });
  const canvas = document.createElement("canvas");
  canvas.width = viewport.width;
  canvas.height = viewport.height;
  canvas.className = "nv-pdf-page";
  host.append(canvas);
  const canvasContext = canvas.getContext("2d");
  if (!canvasContext) throw new Error("That file could not be opened.");
  await page.render({ canvas, canvasContext, viewport }).promise;
  const label = state.root?.querySelector("[data-view-page]");
  if (label) label.textContent = `${state.page} / ${state.pages}`;
}

async function render(host: HTMLElement, file: NoteValutFile) {
  state.root = host.closest("[data-file-viewer]") || host;
  state.page = 1;
  state.zoom = 1;
  state.pdf = null;
  clear(host);
  try {
    if (file.kind === "image") {
      const img = document.createElement("img");
      img.className = "nv-view-image";
      img.alt = file.fileName;
      img.src = file.url || fileUrl(file.id);
      host.append(img);
      return;
    }
    if (file.kind === "pdf") {
      const data = await fetchBuffer(file.id);
      state.pdf = await pdfjs.getDocument({ data }).promise;
      state.pages = state.pdf.numPages;
      await renderPdf(host);
      return;
    }
    if (file.kind === "csv") {
      renderTable(host, parseCsv(await fetchText(file.id)));
      return;
    }
    if (file.kind === "sheet") {
      const workbook = XLSX.read(await fetchBuffer(file.id), { type: "array" });
      const tabs = document.createElement("div");
      tabs.className = "nv-sheet-tabs";
      const body = document.createElement("div");
      const show = (name: string) => {
        body.replaceChildren();
        const rows = XLSX.utils.sheet_to_json<string[]>(workbook.Sheets[name], { header: 1, raw: false });
        renderTable(body, rows.length ? rows : [[]]);
        tabs.querySelectorAll("button").forEach((button) => button.classList.toggle("on", button.textContent === name));
      };
      workbook.SheetNames.forEach((name, index) => {
        const button = document.createElement("button");
        button.type = "button";
        button.textContent = name;
        button.addEventListener("click", () => show(name));
        tabs.append(button);
        if (index === 0) show(name);
      });
      host.append(tabs, body);
      return;
    }
    if (file.kind === "xml") {
      const text = await fetchText(file.id);
      const xml = new DOMParser().parseFromString(text, "application/xml");
      if (xml.querySelector("parsererror")) {
        const pre = document.createElement("pre");
        pre.className = "nv-view-source";
        pre.textContent = text;
        host.append(pre);
        return;
      }
      const tree = document.createElement("div");
      tree.className = "nv-xml-tree";
      const root = renderXmlNode(xml.documentElement, 0);
      if (root) tree.append(root);
      host.append(tree);
      return;
    }
    if (file.kind === "text") {
      const pre = document.createElement("pre");
      pre.className = "nv-view-source";
      pre.textContent = await fetchText(file.id);
      host.append(pre);
      return;
    }
    message(host, "This file has no inline preview. Download it to open it in another app.");
  } catch (error) {
    message(host, error instanceof Error ? error.message : "That file could not be opened.");
  }
}

async function pdfStep(delta: number) {
  if (!state.pdf) return;
  const next = Math.min(state.pages, Math.max(1, state.page + delta));
  if (next === state.page) return;
  state.page = next;
  const host = state.root?.querySelector("[data-view-host]");
  if (host instanceof HTMLElement) await renderPdf(host);
}

async function pdfZoom(delta: number) {
  if (!state.pdf) return;
  state.zoom = Math.min(2.4, Math.max(0.6, +(state.zoom + delta).toFixed(2)));
  const host = state.root?.querySelector("[data-view-host]");
  if (host instanceof HTMLElement) await renderPdf(host);
}

async function exportPdf(title: string, html: string) {
  const sheet = document.createElement("article");
  sheet.className = "nv-pdf-export";
  const heading = document.createElement("h1");
  heading.textContent = title || "Untitled";
  const body = document.createElement("div");
  body.innerHTML = html || "<p></p>";
  sheet.append(heading, body);
  document.body.append(sheet);
  const safe = (title || "page").replace(/[\\/:*?"<>|]+/g, " ").trim() || "page";
  try {
    const worker = html2pdf() as unknown as {
      set(options: Record<string, unknown>): { from(src: HTMLElement): { save(): Promise<void> } };
    };
    await worker.set({
      margin: [14, 14, 16, 14],
      filename: `${safe}.pdf`,
      image: { type: "jpeg", quality: 0.96 },
      html2canvas: { scale: 2, useCORS: true, backgroundColor: "#ffffff" },
      jsPDF: { unit: "mm", format: "a4", orientation: "portrait" },
      pagebreak: { mode: ["css", "legacy"] }
    }).from(sheet).save();
  } finally {
    sheet.remove();
  }
}

async function upload(noteId: string, file: File) {
  const body = new FormData();
  body.append("file", file, file.name);
  const response = await fetch(`/api/notes/${noteId}/files`, {
    method: "POST",
    body,
    credentials: "same-origin"
  });
  const payload = await response.json().catch(() => ({})) as { error?: string; id: string; fileName: string; kind: string };
  if (!response.ok) {
    throw new Error(payload.error || "The file could not be attached.");
  }
  return payload;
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
    const files = [...(event.dataTransfer?.files || [])];
    if (!files.length) return;
    try {
      for (const file of files) {
        const saved = await upload(noteId, file);
        if (saved.kind === "image") {
          window.noteValutEditor?.insertImage(`/api/files/${saved.id}`, saved.fileName);
        }
      }
      await dotNet.invokeMethodAsync("OnFilesChanged");
      window.noteValutToast?.success(files.length === 1 ? "File attached" : "Files attached");
    } catch (error) {
      window.noteValutToast?.error(error instanceof Error ? error.message : "The file could not be attached.");
    }
  });
}

function bindPage(dotNet: DotNetRef) {
  window.__nvFilePage = dotNet;
}

function previewImage(src: string, alt?: string) {
  void window.__nvFilePage?.invokeMethodAsync("OpenImage", src, alt || "Image");
}

window.noteValutFiles = {
  render,
  pdfStep,
  pdfZoom,
  exportPdf,
  upload,
  bindDrop,
  bindPage,
  previewImage
};
