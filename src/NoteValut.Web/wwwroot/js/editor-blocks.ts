import { Editor, Node as TiptapNode, mergeAttributes } from "@tiptap/core";

type DatabaseListItem = { id: string; title: string };
type DatabaseRow = { id: string; title: string; values: Record<string, string> };
type DatabaseDetail = { id: string; title: string; properties: { name: string; kind: string }[]; rows: DatabaseRow[] };
type NoteComment = { id: string; blockId: string; body: string; parentId?: string | null; authorName?: string; resolvedAt?: string | null };

const commentState: {
  noteId: string | null;
  comments: NoteComment[];
  rail: HTMLElement | null;
  locked: boolean;
  editor: Editor | null;
} = { noteId: null, comments: [], rail: null, locked: false, editor: null };

function escapeHtml(value: string) {
  return value.replace(/[&<>"']/g, (char) => ({
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;"
  }[char] || char));
}

function newId() {
  return crypto.randomUUID();
}

export const Column = TiptapNode.create({
  name: "column",
  content: "block+",
  isolating: true,
  parseHTML() {
    return [{ tag: 'div[data-type="column"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "column" }), 0];
  }
});

export const ColumnList = TiptapNode.create({
  name: "columnList",
  group: "block",
  content: "column+",
  defining: true,
  addAttributes() {
    return {
      cols: {
        default: 2,
        parseHTML: (element) => Number(element.getAttribute("data-cols") || 2) || 2,
        renderHTML: (attributes) => ({ "data-cols": String(attributes.cols === 3 ? 3 : 2) })
      }
    };
  },
  parseHTML() {
    return [{ tag: 'div[data-type="columns"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "columns" }), 0];
  }
});

export const Bookmark = TiptapNode.create({
  name: "bookmark",
  priority: 1000,
  group: "block",
  atom: true,
  selectable: true,
  addAttributes() {
    return {
      href: {
        default: "",
        parseHTML: (element) => element.getAttribute("href") || "",
        renderHTML: (attributes) => attributes.href ? { href: attributes.href } : {}
      },
      title: {
        default: "",
        parseHTML: (element) => element.getAttribute("data-bookmark-title") || element.querySelector("[data-bookmark-title]")?.textContent || "",
        renderHTML: (attributes) => ({ "data-bookmark-title": attributes.title || "" })
      },
      description: {
        default: "",
        parseHTML: (element) => element.getAttribute("data-bookmark-desc") || "",
        renderHTML: (attributes) => ({ "data-bookmark-desc": attributes.description || "" })
      }
    };
  },
  parseHTML() {
    return [{ tag: 'a[data-type="bookmark"]', priority: 1000 }];
  },
  renderHTML({ HTMLAttributes }) {
    const href = String(HTMLAttributes.href || "");
    const title = String(HTMLAttributes["data-bookmark-title"] || HTMLAttributes.title || href);
    const description = String(HTMLAttributes["data-bookmark-desc"] || HTMLAttributes.description || "");
    return [
      "a",
      mergeAttributes(HTMLAttributes, {
        "data-type": "bookmark",
        href,
        target: "_blank",
        rel: "noopener noreferrer"
      }),
      ["strong", { "data-bookmark-title": "" }, title],
      ["span", { "data-bookmark-desc": "" }, description],
      ["em", {}, href]
    ];
  }
});

export const DatabaseEmbed = TiptapNode.create({
  name: "databaseEmbed",
  group: "block",
  atom: true,
  selectable: true,
  addAttributes() {
    return {
      databaseId: {
        default: null,
        parseHTML: (element) => element.getAttribute("data-database-id"),
        renderHTML: (attributes) => attributes.databaseId ? { "data-database-id": attributes.databaseId } : {}
      },
      filter: {
        default: "",
        parseHTML: (element) => element.getAttribute("data-filter") || "",
        renderHTML: (attributes) => attributes.filter ? { "data-filter": attributes.filter } : {}
      },
      view: {
        default: "table",
        parseHTML: (element) => element.getAttribute("data-view") || "table",
        renderHTML: (attributes) => ({ "data-view": attributes.view || "table" })
      }
    };
  },
  parseHTML() {
    return [{ tag: 'div[data-type="database"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "database" })];
  },
  addNodeView() {
    return ({ node }) => {
      const dom = document.createElement("div");
      dom.dataset.type = "database";
      dom.dataset.databaseId = String(node.attrs.databaseId || "");
      dom.contentEditable = "false";
      void paintDatabase(dom, String(node.attrs.databaseId || ""), String(node.attrs.filter || ""), String(node.attrs.view || "table"));
      return {
        dom,
        ignoreMutation: () => true,
        update: (updated) => {
          if (updated.type.name !== "databaseEmbed") return false;
          void paintDatabase(dom, String(updated.attrs.databaseId || ""), String(updated.attrs.filter || ""), String(updated.attrs.view || "table"));
          return true;
        }
      };
    };
  }
});

export const SyncedBlock = TiptapNode.create({
  name: "syncedBlock",
  group: "block",
  content: "block+",
  defining: true,
  addAttributes() {
    return {
      syncId: {
        default: null,
        parseHTML: (element) => element.getAttribute("data-sync-id"),
        renderHTML: (attributes) => attributes.syncId ? { "data-sync-id": attributes.syncId } : {}
      }
    };
  },
  parseHTML() {
    return [{ tag: 'div[data-type="sync"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "sync" }), 0];
  }
});

export function insertColumns(editor: Editor, cols: 2 | 3) {
  editor.chain().focus().insertContent({
    type: "columnList",
    attrs: { cols },
    content: Array.from({ length: cols }, () => ({
      type: "column",
      content: [{ type: "paragraph" }]
    }))
  }).run();
}

export async function insertBookmark(editor: Editor, href: string) {
  let title = href;
  let description = "";
  try {
    const response = await fetch(`/api/link-preview?url=${encodeURIComponent(href)}`, { credentials: "same-origin" });
    if (response.ok) {
      const preview = await response.json() as { title?: string; description?: string; url?: string };
      title = preview.title || href;
      description = preview.description || "";
      href = preview.url || href;
    }
  } catch {
    title = href;
  }
  editor.chain().focus().insertContent({
    type: "bookmark",
    attrs: { href, title, description }
  }).run();
}

export function askBookmark(editor: Editor) {
  const href = window.prompt(window.nvT("js.bookmarkPrompt"), "https://");
  if (!href || !/^https:\/\//i.test(href.trim())) return;
  void insertBookmark(editor, href.trim());
}

export async function insertSynced(editor: Editor) {
  const response = await fetch("/api/sync-blocks", {
    method: "POST",
    credentials: "same-origin",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ content: "<p></p>" })
  });
  if (!response.ok) return;
  const block = await response.json() as { id: string };
  editor.chain().focus().insertContent({
    type: "syncedBlock",
    attrs: { syncId: block.id },
    content: [{ type: "paragraph", content: [{ type: "text", text: window.nvT("js.syncSeed") }] }]
  }).run();
}

export function pickDatabase(editor: Editor, root: Element) {
  void fetch("/api/databases", { credentials: "same-origin" })
    .then((response) => response.ok ? response.json() as Promise<DatabaseListItem[]> : [])
    .then((items) => {
      root.querySelector("[data-db-pick]")?.remove();
      const menu = document.createElement("div");
      menu.className = "nv-slash nv-db-pick";
      menu.dataset.dbPick = "true";
      if (items.length === 0) {
        const empty = document.createElement("p");
        empty.textContent = window.nvT("js.databaseNone");
        menu.appendChild(empty);
      }
      items.forEach((item) => {
        const button = document.createElement("button");
        button.type = "button";
        button.textContent = item.title;
        button.addEventListener("mousedown", (event) => {
          event.preventDefault();
          menu.replaceChildren();
          const filter = document.createElement("input");
          filter.placeholder = window.nvT("js.databaseFilter");
          const view = document.createElement("select");
          ["table", "list", "board", "gallery"].forEach((name) => {
            const option = document.createElement("option");
            option.value = name;
            option.textContent = name;
            view.appendChild(option);
          });
          const insert = document.createElement("button");
          insert.type = "button";
          insert.textContent = window.nvT("js.databaseInsert");
          insert.addEventListener("mousedown", (next) => {
            next.preventDefault();
            editor.chain().focus().insertContent({
              type: "databaseEmbed",
              attrs: { databaseId: item.id, filter: filter.value.trim(), view: view.value }
            }).run();
            menu.remove();
          });
          menu.append(filter, view, insert);
        });
        menu.appendChild(button);
      });
      root.appendChild(menu);
      menu.style.left = "24px";
      menu.style.top = "120px";
    });
}

async function paintDatabase(host: HTMLElement, id: string, filter = "", view = "table") {
  if (!id) {
    host.textContent = window.nvT("js.databaseMissing");
    return;
  }
  host.innerHTML = `<p class="nv-embed-wait">${escapeHtml(window.nvT("js.databaseLoading"))}</p>`;
  try {
    const response = await fetch(`/api/databases/${id}`, { credentials: "same-origin" });
    if (!response.ok) {
      host.textContent = window.nvT("js.databaseMissing");
      return;
    }
    const database = await response.json() as DatabaseDetail;
    renderDatabase(host, database, filter, view);
  } catch {
    host.textContent = window.nvT("js.databaseMissing");
  }
}

function renderDatabase(host: HTMLElement, database: DatabaseDetail, filter = "", view = "table") {
  const props = database.properties.slice(0, 3);
  const needle = filter.trim().toLowerCase();
  const matched = database.rows.filter((row) => {
    if (!needle) return true;
    if (row.title.toLowerCase().includes(needle)) return true;
    return Object.values(row.values).some((value) => value.toLowerCase().includes(needle));
  });
  const shown = matched.slice(0, 8);
  const rows = view === "list" || view === "board" || view === "gallery"
    ? shown.map((row) => `<tr><th>${escapeHtml(row.title)}</th><td>${escapeHtml(row.values[props[0]?.name || ""] || "")}</td></tr>`).join("")
    : shown.map((row) => {
    const cells = props.map((property) => `<td>${escapeHtml(row.values[property.name] || "")}</td>`).join("");
    return `<tr><th>${escapeHtml(row.title)}</th>${cells}</tr>`;
  }).join("");
  const heads = props.map((property) => `<th>${escapeHtml(property.name)}</th>`).join("");
  host.innerHTML = `
    <header>
      <strong>${escapeHtml(database.title)}</strong>
      <a href="/databases/${database.id}">${escapeHtml(window.nvT("js.databaseOpen"))}</a>
    </header>
    <table>
      <thead><tr><th>${escapeHtml(window.nvT("js.databaseName"))}</th>${heads}</tr></thead>
      <tbody>${rows || `<tr><td colspan="${props.length + 1}">${escapeHtml(window.nvT("js.databaseEmpty"))}</td></tr>`}</tbody>
    </table>
    <form data-embed-add>
      <input maxlength="200" placeholder="${escapeHtml(window.nvT("js.databaseRow"))}" />
      <button type="submit">${escapeHtml(window.nvT("js.databaseAdd"))}</button>
    </form>`;
  host.querySelector("form")?.addEventListener("submit", (event) => {
    event.preventDefault();
    const input = host.querySelector("input") as HTMLInputElement | null;
    const title = input?.value.trim() || "";
    if (!title) return;
    void fetch(`/api/databases/${database.id}/rows`, {
      method: "POST",
      credentials: "same-origin",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ title, values: {} })
    }).then((response) => response.ok ? response.json() as Promise<DatabaseDetail> : null)
      .then((next) => {
        if (next) renderDatabase(host, next, filter, view);
      });
  });
}

export const MediaBlock = TiptapNode.create({
  name: "mediaBlock",
  group: "block",
  atom: true,
  selectable: true,
  addAttributes() {
    return {
      kind: {
        default: "video",
        parseHTML: (element) => element.getAttribute("data-kind") || "video",
        renderHTML: (attributes) => ({ "data-kind": attributes.kind || "video" })
      },
      src: {
        default: "",
        parseHTML: (element) => element.getAttribute("src") || element.querySelector("video,audio,iframe")?.getAttribute("src") || "",
        renderHTML: (attributes) => attributes.src ? { src: attributes.src } : {}
      },
      fileId: {
        default: "",
        parseHTML: (element) => element.getAttribute("data-file-id") || "",
        renderHTML: (attributes) => attributes.fileId ? { "data-file-id": attributes.fileId } : {}
      }
    };
  },
  parseHTML() {
    return [
      { tag: 'div[data-type="media"]' },
      { tag: "video" },
      { tag: "audio" },
      { tag: 'iframe[data-kind="pdf"]' }
    ];
  },
  renderHTML({ HTMLAttributes }) {
    const kind = String(HTMLAttributes["data-kind"] || HTMLAttributes.kind || "video");
    const src = String(HTMLAttributes.src || "");
    if (kind === "audio") {
      return ["div", mergeAttributes(HTMLAttributes, { "data-type": "media" }), ["audio", { src, controls: "true", preload: "metadata" }]];
    }
    if (kind === "pdf") {
      return ["div", mergeAttributes(HTMLAttributes, { "data-type": "media" }), ["iframe", { src, title: "PDF", "data-kind": "pdf" }]];
    }
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "media" }), ["video", { src, controls: "true", playsinline: "true", preload: "metadata" }]];
  }
});

export function pickMedia(kind: "video" | "audio" | "pdf") {
  const noteId = commentState.noteId;
  const editor = commentState.editor;
  if (!noteId || !editor) return;
  const input = document.createElement("input");
  input.type = "file";
  input.accept = kind === "video" ? "video/mp4,video/webm,video/ogg,video/quicktime" : kind === "audio" ? "audio/mpeg,audio/wav,audio/mp4,audio/aac,audio/flac,audio/ogg" : "application/pdf";
  input.addEventListener("change", () => {
    const file = input.files?.[0];
    if (!file) return;
    const body = new FormData();
    body.append("file", file);
    void fetch(`/api/notes/${noteId}/files`, { method: "POST", credentials: "same-origin", body })
      .then((response) => response.ok ? response.json() as Promise<{ id: string }> : null)
      .then((saved) => {
        if (!saved) return;
        editor.chain().focus().insertContent({
          type: "mediaBlock",
          attrs: { kind, src: `/api/files/${saved.id}`, fileId: saved.id }
        }).run();
      });
  });
  input.click();
}

export function bindComments(root: Element, noteId: string, locked: boolean, editor: Editor | null = null) {
  commentState.noteId = noteId;
  commentState.locked = locked;
  commentState.editor = editor;
  commentState.rail = root.querySelector("[data-comment-rail]");
  void refreshComments(root);
}

export async function refreshComments(root: Element) {
  if (!commentState.noteId) return;
  try {
    const response = await fetch(`/api/notes/${commentState.noteId}/comments`, { credentials: "same-origin" });
    commentState.comments = response.ok ? await response.json() as NoteComment[] : [];
  } catch {
    commentState.comments = [];
  }
  paintComments(root);
}

export function paintComments(root: Element) {
  const rail = commentState.rail;
  if (!rail) return;
  const prose = root.querySelector(".ProseMirror");
  if (!prose) return;
  stampBlocks(prose, commentState.editor);
  rail.innerHTML = "";
  const sheet = root.querySelector(".nv-editor-sheet") || root;
  const sheetBox = sheet.getBoundingClientRect();
  const roots = commentState.comments.filter((comment) => !comment.parentId);
  roots.forEach((comment) => {
    const block = prose.querySelector(`[data-block-id="${CSS.escape(comment.blockId)}"]`);
    if (!block) return;
    const card = document.createElement("article");
    card.className = "nv-comment" + (comment.resolvedAt ? " is-resolved" : "");
    card.dataset.commentId = comment.id;
    const box = block.getBoundingClientRect();
    card.style.top = `${Math.max(0, box.top - sheetBox.top)}px`;
    const replies = commentState.comments.filter((item) => item.parentId === comment.id);
    card.innerHTML = `<p><strong>${escapeHtml(comment.authorName || "")}</strong> ${escapeHtml(comment.body)}</p>`
      + replies.map((reply) => `<p class="nv-comment-reply"><strong>${escapeHtml(reply.authorName || "")}</strong> ${escapeHtml(reply.body)}</p>`).join("");
    const reply = document.createElement("button");
    reply.type = "button";
    reply.textContent = window.nvT("js.commentReply");
    reply.addEventListener("click", () => openComposer(root, comment.blockId, comment.id));
    card.appendChild(reply);
    const resolve = document.createElement("button");
    resolve.type = "button";
    resolve.textContent = comment.resolvedAt ? window.nvT("js.commentReopen") : window.nvT("js.commentResolve");
    resolve.addEventListener("click", () => {
      void fetch(`/api/notes/${commentState.noteId}/comments`, {
        method: "PUT",
        credentials: "same-origin",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ blockId: comment.blockId, body: comment.body, id: comment.id, resolve: true })
      }).then(() => refreshComments(root));
    });
    card.appendChild(resolve);
    if (!commentState.locked) {
      const remove = document.createElement("button");
      remove.type = "button";
      remove.textContent = window.nvT("js.commentRemove");
      remove.addEventListener("click", () => {
        void fetch(`/api/notes/${commentState.noteId}/comments/${comment.id}`, {
          method: "DELETE",
          credentials: "same-origin"
        }).then(() => refreshComments(root));
      });
      card.appendChild(remove);
    }
    rail.appendChild(card);
  });
  prose.querySelectorAll("[data-block-id]").forEach((block) => {
    const id = block.getAttribute("data-block-id") || "";
    block.classList.toggle("has-comment", commentState.comments.some((comment) => comment.blockId === id));
  });
}

export function commentHovered(editor: Editor, root: Element, hover: HTMLElement | null) {
  if (commentState.locked || !commentState.noteId) return;
  const hovered = hover?.closest("p, h1, h2, h3, blockquote, aside, li") as HTMLElement | null;
  const block = hovered && editor.view.dom.contains(hovered) ? hovered : null;
  const focused = editor.view.dom.querySelector(".ProseMirror-selectednode, p, h1, h2, h3") as HTMLElement | null;
  const target = block || focused;
  if (!target) return;
  const blockId = ensureBlockId(editor, target);
  openComposer(root, blockId, null);
}

function openComposer(root: Element, blockId: string, parentId: string | null) {
  const rail = commentState.rail;
  if (!rail) return;
  rail.querySelector("[data-comment-compose]")?.remove();
  const form = document.createElement("form");
  form.dataset.commentCompose = "1";
  form.className = "nv-comment nv-comment-compose";
  const field = document.createElement("textarea");
  field.maxLength = 500;
  field.placeholder = window.nvT(parentId ? "js.commentReplyPrompt" : "js.commentPrompt");
  const send = document.createElement("button");
  send.type = "submit";
  send.textContent = window.nvT("js.commentSend");
  form.append(field, send);
  form.addEventListener("submit", (event) => {
    event.preventDefault();
    const body = field.value.trim();
    if (!body) return;
    void fetch(`/api/notes/${commentState.noteId}/comments`, {
      method: "PUT",
      credentials: "same-origin",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ blockId, body, parentId })
    }).then(() => refreshComments(root));
  });
  rail.appendChild(form);
  field.focus();
}

function stampBlocks(prose: Element, editor: Editor | null) {
  void prose;
  void editor;
}

function ensureBlockId(editor: Editor, element: HTMLElement) {
  const id = element.getAttribute("data-block-id") || newId();
  const pos = editor.view.posAtDOM(element, 0);
  const resolved = editor.state.doc.resolve(Math.max(0, pos));
  const nodePos = resolved.depth > 0 ? resolved.before(resolved.depth) : 0;
  const node = editor.state.doc.nodeAt(nodePos);
  if (node && node.attrs.blockId !== id) {
    editor.view.dispatch(editor.state.tr.setNodeMarkup(nodePos, undefined, { ...node.attrs, blockId: id }));
  }
  element.setAttribute("data-block-id", id);
  return id;
}

export const BlockId = {
  // filled by editor via Extension - kept here as helper name
};

export function pastedUrl(text: string) {
  const value = text.trim();
  return /^https:\/\/\S+$/i.test(value) ? value : null;
}
