import { Debouncer } from "@tanstack/pacer";
import { Editor, Extension, Mark, Node as TiptapNode, mergeAttributes } from "@tiptap/core";
import {
  BlockId,
  Bookmark,
  Column,
  ColumnList,
  DatabaseEmbed,
  SyncedBlock,
  askBookmark,
  bindComments,
  commentHovered,
  insertColumns,
  insertSynced,
  paintComments,
  pastedUrl,
  insertBookmark,
  pickDatabase,
  MediaBlock,
  pickMedia
} from "./editor-blocks";

const BlockIds = Extension.create({
  name: "blockIds",
  addGlobalAttributes() {
    return [{
      types: ["paragraph", "heading", "blockquote", "callout", "listItem", "taskItem"],
      attributes: {
        blockId: {
          default: null,
          parseHTML: (element) => element.getAttribute("data-block-id"),
          renderHTML: (attributes) => attributes.blockId ? { "data-block-id": attributes.blockId } : {}
        }
      }
    }];
  }
});
void BlockId;
import StarterKit from "@tiptap/starter-kit";
import Link from "@tiptap/extension-link";
import Placeholder from "@tiptap/extension-placeholder";
import TaskList from "@tiptap/extension-task-list";
import TaskItem from "@tiptap/extension-task-item";
import Highlight from "@tiptap/extension-highlight";
import { TableKit } from "@tiptap/extension-table";
import Image from "@tiptap/extension-image";
import TextAlign from "@tiptap/extension-text-align";
import { TextStyleKit } from "@tiptap/extension-text-style";
import Subscript from "@tiptap/extension-subscript";
import Superscript from "@tiptap/extension-superscript";
import Typography from "@tiptap/extension-typography";
import CharacterCount from "@tiptap/extension-character-count";
import { CodeBlockLowlight } from "@tiptap/extension-code-block-lowlight";
import { common, createLowlight } from "lowlight";

async function evaluateExpression(source: string) {
  if (!window.noteValutMath) await window.noteValut.ensureMath();
  const math = window.noteValutMath;
  if (!math) return { ok: false as const, error: "missing" };
  return math.evaluate(source);
}

const lowlight = createLowlight(common);
const codeLanguages = lowlight.listLanguages().slice().sort((a, b) => a.localeCompare(b));
const languageAliases: Record<string, string> = {
  js: "javascript",
  ts: "typescript",
  py: "python",
  cs: "csharp",
  "c#": "csharp",
  html: "xml",
  htm: "xml",
  sh: "bash",
  shell: "bash",
  yml: "yaml",
  md: "markdown",
  rs: "rust",
  rb: "ruby",
  kt: "kotlin",
  golang: "go"
};
const languageNames: Record<string, string> = {
  bash: "Bash",
  c: "C",
  cpp: "C++",
  csharp: "C#",
  css: "CSS",
  go: "Go",
  java: "Java",
  javascript: "JavaScript",
  json: "JSON",
  kotlin: "Kotlin",
  markdown: "Markdown",
  php: "PHP",
  plaintext: "Plain text",
  python: "Python",
  ruby: "Ruby",
  rust: "Rust",
  sql: "SQL",
  swift: "Swift",
  typescript: "TypeScript",
  xml: "HTML / XML",
  yaml: "YAML"
};

const textColors = [
  { key: "js.colorDefault", value: "" },
  { key: "js.gray", value: "#9b9a97" },
  { key: "js.brown", value: "#9f6b53" },
  { key: "js.orange", value: "#d9730d" },
  { key: "js.yellow", value: "#cb912f" },
  { key: "js.green", value: "#0f7b6c" },
  { key: "js.blue", value: "#2eaadc" },
  { key: "js.purple", value: "#9065b0" },
  { key: "js.pink", value: "#c14c8a" },
  { key: "js.red", value: "#d44c47" }
];

const highlights = [
  { key: "js.none", value: "" },
  { key: "js.yellow", value: "rgba(255, 212, 0, 0.35)" },
  { key: "js.blue", value: "rgba(46, 170, 220, 0.32)" },
  { key: "js.green", value: "rgba(15, 123, 108, 0.32)" },
  { key: "js.pink", value: "rgba(193, 76, 138, 0.32)" },
  { key: "js.orange", value: "rgba(217, 115, 13, 0.32)" }
];

type SlashItem = {
  id: string;
  icon: string;
  labelKey: string;
  hintKey: string;
  hint?: string;
  run: (editor: Editor) => void;
};

const slashItems: SlashItem[] = [
  { id: "h1", icon: "heading-1", labelKey: "js.heading1", hintKey: "js.largeTitle", run: (editor) => editor.chain().focus().toggleHeading({ level: 1 }).run() },
  { id: "h2", icon: "heading-2", labelKey: "js.heading2", hintKey: "js.sectionTitle", run: (editor) => editor.chain().focus().toggleHeading({ level: 2 }).run() },
  { id: "h3", icon: "heading-3", labelKey: "js.heading3", hintKey: "js.smallTitle", run: (editor) => editor.chain().focus().toggleHeading({ level: 3 }).run() },
  { id: "bullet", icon: "list", labelKey: "js.bullet", hintKey: "js.simpleList", run: (editor) => editor.chain().focus().toggleBulletList().run() },
  { id: "ordered", icon: "list-ordered", labelKey: "js.numbered", hintKey: "", hint: "1, 2, 3", run: (editor) => editor.chain().focus().toggleOrderedList().run() },
  { id: "todo", icon: "list-todo", labelKey: "js.todo", hintKey: "js.checkboxes", run: (editor) => editor.chain().focus().toggleTaskList().run() },
  { id: "quote", icon: "quote", labelKey: "js.quote", hintKey: "js.callout", run: (editor) => editor.chain().focus().toggleBlockquote().run() },
  { id: "callout", icon: "megaphone", labelKey: "js.calloutBlock", hintKey: "js.calloutHint", run: (editor) => insertCallout(editor) },
  { id: "toggle", icon: "chevrons-down-up", labelKey: "js.toggle", hintKey: "js.toggleHint", run: (editor) => insertToggle(editor) },
  { id: "code", icon: "code", labelKey: "js.codeBlock", hintKey: "js.monospace", run: (editor) => editor.chain().focus().toggleCodeBlock().run() },
  { id: "table", icon: "table", labelKey: "js.table", hintKey: "js.grid", run: (editor) => editor.chain().focus().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run() },
  { id: "image", icon: "image", labelKey: "js.image", hintKey: "js.uploadPicture", run: () => pickImage() },
  { id: "rule", icon: "minus", labelKey: "js.divider", hintKey: "js.hline", run: (editor) => editor.chain().focus().setHorizontalRule().run() },
  { id: "text", icon: "pilcrow", labelKey: "js.normal", hintKey: "js.plain", run: (editor) => editor.chain().focus().setParagraph().run() },
  { id: "date", icon: "calendar", labelKey: "js.dateToday", hintKey: "js.insertDate", run: (editor) => editor.chain().focus().insertContent(todayLabel()).run() },
  { id: "time", icon: "clock", labelKey: "js.timeNow", hintKey: "js.insertTime", run: (editor) => editor.chain().focus().insertContent(timeLabel()).run() },
  { id: "calc", icon: "calculator", labelKey: "js.calc", hintKey: "js.calcHint", run: (editor) => editor.chain().focus().insertContent("=").run() },
  { id: "columns2", icon: "columns-2", labelKey: "js.columns2", hintKey: "js.columns2Hint", run: (editor) => insertColumns(editor, 2) },
  { id: "columns3", icon: "columns-3", labelKey: "js.columns3", hintKey: "js.columns3Hint", run: (editor) => insertColumns(editor, 3) },
  { id: "database", icon: "database", labelKey: "js.databaseBlock", hintKey: "js.databaseHint", run: (editor) => { if (state.root) pickDatabase(editor, state.root); } },
  { id: "bookmark", icon: "bookmark", labelKey: "js.bookmark", hintKey: "js.bookmarkHint", run: (editor) => askBookmark(editor) },
  { id: "sync", icon: "refresh-cw", labelKey: "js.syncBlock", hintKey: "js.syncHint", run: (editor) => { void insertSynced(editor); } },
  { id: "video", icon: "video", labelKey: "js.videoBlock", hintKey: "js.videoHint", run: () => pickMedia("video") },
  { id: "audio", icon: "file-audio", labelKey: "js.audioBlock", hintKey: "js.audioHint", run: () => pickMedia("audio") },
  { id: "pdf", icon: "file-text", labelKey: "js.pdfBlock", hintKey: "js.pdfHint", run: () => pickMedia("pdf") }
];

function locale() {
  return window.__nvI18n?.lang === "sk" ? "sk-SK" : "en-GB";
}

function todayLabel() {
  return new Date().toLocaleDateString(locale(), { day: "numeric", month: "long", year: "numeric" });
}

function timeLabel() {
  return new Date().toLocaleTimeString(locale(), { hour: "2-digit", minute: "2-digit" });
}

type WikiPage = { id: string; title: string; icon?: string | null };

const Callout = TiptapNode.create({
  name: "callout",
  group: "block",
  content: "block+",
  defining: true,
  addAttributes() {
    return {
      tone: {
        default: "note",
        parseHTML: (element) => element.getAttribute("data-tone") || "note",
        renderHTML: (attributes) => ({ "data-tone": attributes.tone || "note" })
      }
    };
  },
  parseHTML() {
    return [{ tag: 'aside[data-type="callout"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["aside", mergeAttributes(HTMLAttributes, { "data-type": "callout" }), 0];
  }
});

const ToggleTitle = TiptapNode.create({
  name: "toggleTitle",
  content: "inline*",
  defining: true,
  parseHTML() {
    return [
      { tag: 'p[data-type="toggle-title"]', priority: 100 },
      { tag: "summary", priority: 100 }
    ];
  },
  renderHTML({ HTMLAttributes }) {
    return ["p", mergeAttributes(HTMLAttributes, { "data-type": "toggle-title" }), 0];
  }
});

const ToggleBody = TiptapNode.create({
  name: "toggleBody",
  content: "block+",
  defining: true,
  parseHTML() {
    return [{ tag: 'div[data-type="toggle-body"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "toggle-body" }), 0];
  }
});

const Toggle = TiptapNode.create({
  name: "toggle",
  group: "block",
  content: "toggleTitle toggleBody",
  defining: true,
  addAttributes() {
    return {
      open: {
        default: true,
        parseHTML: (element) => {
          if (element.hasAttribute("data-open")) return element.getAttribute("data-open") !== "false";
          if (element.tagName === "DETAILS") return element.hasAttribute("open");
          return true;
        },
        renderHTML: (attributes) => ({ "data-open": attributes.open === false ? "false" : "true" })
      }
    };
  },
  parseHTML() {
    return [{ tag: 'div[data-type="toggle"]' }, { tag: 'details[data-type="toggle"]' }];
  },
  renderHTML({ HTMLAttributes }) {
    return ["div", mergeAttributes(HTMLAttributes, { "data-type": "toggle" }), 0];
  }
});

const WikiLink = Mark.create({
  name: "wikiLink",
  inclusive: false,
  excludes: "link",
  addAttributes() {
    return {
      noteId: {
        default: null,
        parseHTML: (element) => element.getAttribute("data-note-id"),
        renderHTML: (attributes) => attributes.noteId ? { "data-note-id": attributes.noteId } : {}
      },
      wiki: {
        default: null,
        parseHTML: (element) => element.getAttribute("data-wiki"),
        renderHTML: (attributes) => attributes.wiki ? { "data-wiki": attributes.wiki } : {}
      },
      href: {
        default: null,
        parseHTML: (element) => element.getAttribute("href"),
        renderHTML: (attributes) => attributes.href ? { href: attributes.href } : {}
      }
    };
  },
  parseHTML() {
    return [
      { tag: 'a[data-type="wiki"]' },
      { tag: 'span[data-type="wiki"]' }
    ];
  },
  renderHTML({ HTMLAttributes }) {
    if (HTMLAttributes["data-note-id"] || HTMLAttributes.noteId) {
      const id = HTMLAttributes["data-note-id"] || HTMLAttributes.noteId;
      return ["a", mergeAttributes(HTMLAttributes, { "data-type": "wiki", href: `/notes/${id}` }), 0];
    }
    return ["span", mergeAttributes(HTMLAttributes, { "data-type": "wiki" }), 0];
  }
});

function insertCallout(editor: Editor) {
  editor.chain().focus().insertContent({
    type: "callout",
    attrs: { tone: "note" },
    content: [{ type: "paragraph", content: [{ type: "text", text: window.nvT("js.calloutSeed") }] }]
  }).run();
}

function insertToggle(editor: Editor) {
  editor.chain().focus().insertContent({
    type: "toggle",
    attrs: { open: true },
    content: [
      { type: "toggleTitle", content: [{ type: "text", text: window.nvT("js.toggleSeed") }] },
      { type: "toggleBody", content: [{ type: "paragraph" }] }
    ]
  }).run();
}

function slashLabel(item: SlashItem) {
  return window.nvT(item.labelKey);
}

function slashHint(item: SlashItem) {
  return item.hint || window.nvT(item.hintKey);
}

function listItemName(editor: Editor) {
  return editor.isActive("taskList") ? "taskItem" : "listItem";
}

const state: {
  editor: Editor | null;
  host: Element | null;
  root: Element | null;
  noteId: string | null;
  dotNet: DotNetRef | null;
  timer: number;
  saveSeq: number;
  slash: HTMLElement | null;
  wiki: HTMLElement | null;
  bubble: HTMLElement | null;
  toolbar: Element | null;
  tableBar: HTMLElement | null;
  codeBar: HTMLElement | null;
  codeMenu: HTMLElement | null;
  palette: HTMLElement | null;
  chromeAbort: AbortController | null;
  handle: HTMLElement | null;
  hoverBlock: HTMLElement | null;
  toolbarFrame: number;
  preview: HTMLElement | null;
  previewTimer: number;
} = {
  editor: null,
  host: null,
  root: null,
  noteId: null,
  dotNet: null,
  timer: 0,
  saveSeq: 0,
  slash: null,
  wiki: null,
  bubble: null,
  toolbar: null,
  tableBar: null,
  codeBar: null,
  codeMenu: null,
  palette: null,
  chromeAbort: null,
  handle: null,
  hoverBlock: null,
  toolbarFrame: 0,
  preview: null,
  previewTimer: 0
};

function wordCount(editor: Editor) {
  const text = editor.getText().trim();
  if (!text) return 0;
  return text.split(/\s+/).length;
}

function charCount(editor: Editor) {
  const characters = (editor.storage as { characterCount?: { characters?: () => number } }).characterCount?.characters;
  return characters?.() ?? editor.getText().length;
}

function paintCounts() {
  if (!state.editor || !state.root) return;
  const words = wordCount(state.editor);
  const chars = charCount(state.editor);
  const wordsEl = state.root.querySelector("[data-editor-words]");
  const charsEl = state.root.querySelector("[data-editor-chars]");
  if (wordsEl) wordsEl.textContent = String(words);
  if (charsEl) charsEl.textContent = String(chars);
}

function paintStatus(label: string, saving: boolean) {
  const stamp = state.root?.querySelector("[data-editor-stamp]");
  const saved = state.root?.querySelector("[data-editor-saved]");
  stamp?.classList.toggle("is-saving", saving);
  if (saved) saved.textContent = label;
}

function paintSaving() {
  paintStatus(window.nvT("js.saving"), true);
}

const saveSoon = new Debouncer(() => {
  const seq = state.saveSeq;
  const dotNet = state.dotNet;
  const editor = state.editor;
  if (!dotNet || !editor) return;
  void dotNet.invokeMethodAsync<string>(
    "OnEditorChanged",
    editor.getHTML(),
    wordCount(editor),
    charCount(editor)
  ).then((label) => {
    if (seq !== state.saveSeq || !state.editor) return;
    paintStatus(label || window.nvT("js.saved"), false);
  }).catch(() => {
    if (seq !== state.saveSeq || !state.editor) return;
    paintStatus(window.nvT("js.failed"), true);
  });
}, { wait: 560 });

function notify() {
  if (!state.editor || !state.dotNet) return;
  paintCounts();
  paintSaving();
  state.saveSeq += 1;
  saveSoon.maybeExecute();
}

function queueToolbar() {
  if (state.toolbarFrame) return;
  state.toolbarFrame = window.requestAnimationFrame(() => {
    state.toolbarFrame = 0;
    renderToolbar();
  });
}

function renderToolbar() {
  if (!state.toolbar || !state.editor) return;
  const editor = state.editor;
  const size = editor.getAttributes("textStyle").fontSize || "";
  const align = editor.isActive({ textAlign: "center" })
    ? "center"
    : editor.isActive({ textAlign: "right" })
      ? "right"
      : editor.isActive({ textAlign: "justify" })
        ? "justify"
        : "left";

  state.root?.querySelectorAll("[data-cmd]").forEach((button) => {
    const cmd = button.getAttribute("data-cmd");
    const level = button.getAttribute("data-level");
    const value = button.getAttribute("data-value");
    const on =
      cmd === "paragraph" ? editor.isActive("paragraph") && !editor.isActive("heading") :
      cmd === "heading" ? editor.isActive("heading", { level: Number(level) }) :
      cmd === "bold" ? editor.isActive("bold") :
      cmd === "italic" ? editor.isActive("italic") :
      cmd === "underline" ? editor.isActive("underline") :
      cmd === "strike" ? editor.isActive("strike") :
      cmd === "highlight" ? editor.isActive("highlight") :
      cmd === "color" ? Boolean(editor.getAttributes("textStyle").color) :
      cmd === "size" ? (value ? size === value : !size) :
      cmd === "align" ? align === value :
      cmd === "sub" ? editor.isActive("subscript") :
      cmd === "sup" ? editor.isActive("superscript") :
      cmd === "bullet" ? editor.isActive("bulletList") :
      cmd === "ordered" ? editor.isActive("orderedList") :
      cmd === "todo" ? editor.isActive("taskList") :
      cmd === "quote" ? editor.isActive("blockquote") :
      cmd === "callout" ? editor.isActive("callout") :
      cmd === "toggle" ? editor.isActive("toggle") :
      cmd === "code" ? editor.isActive("code") :
      cmd === "codeblock" ? editor.isActive("codeBlock") :
      cmd === "link" ? editor.isActive("link") :
      cmd === "table" ? editor.isActive("table") :
      false;
    button.classList.toggle("on", on);
    button.setAttribute("aria-pressed", on ? "true" : "false");
  });

  if (state.tableBar) state.tableBar.hidden = !editor.isActive("table");
  renderCodeBar();

  const style = state.root?.querySelector("[data-style-label]");
  if (style) {
    style.textContent = editor.isActive("heading", { level: 1 })
      ? window.nvT("js.heading1")
      : editor.isActive("heading", { level: 2 })
        ? window.nvT("js.heading2")
        : editor.isActive("heading", { level: 3 })
          ? window.nvT("js.heading3")
          : window.nvT("js.text");
  }

  const alignIcon = state.root?.querySelector("[data-align-icon]");
  if (alignIcon) {
    const name = align === "center" ? "align-center" : align === "right" ? "align-right" : align === "justify" ? "align-justify" : "align-left";
    alignIcon.innerHTML = window.noteValutIcons?.svg(name) || "";
  }
}

function mathErrorMessage(code: string) {
  if (code === "empty") return window.nvT("js.calcEmpty");
  if (code === "long") return window.nvT("js.calcLong");
  if (code === "missing") return window.nvT("js.calcMissing");
  if (code === "unsafe" || code === "function") return window.nvT("js.calcUnsafe");
  return window.nvT("js.calcFailed", code);
}

function calcLineMatch() {
  const editor = state.editor;
  if (!editor || editor.isActive("codeBlock") || editor.isActive("code")) return null;
  const { $from, empty } = editor.state.selection;
  if (!empty || !$from.parent.isTextblock) return null;
  const text = $from.parent.textContent;
  const match = text.match(/^=\s*(.+)$/);
  if (!match) return null;
  if ($from.parentOffset !== $from.parent.content.size) return null;
  return {
    expr: match[1],
    from: $from.start(),
    to: $from.end()
  };
}

function applyMathResult(from: number, to: number, value: string, splitAfter: boolean) {
  const editor = state.editor;
  if (!editor) return;
  const chain = editor.chain().focus().insertContentAt({ from, to }, value);
  if (splitAfter) chain.splitBlock();
  chain.run();
  renderToolbar();
  notify();
}

async function tryEvaluateCalcLine(splitAfter: boolean) {
  const found = calcLineMatch();
  if (!found) return false;
  const result = await evaluateExpression(found.expr);
  if (!result.ok) {
    window.noteValutToast?.warning(mathErrorMessage(result.error));
    return true;
  }
  applyMathResult(found.from, found.to, result.value, splitAfter);
  return true;
}

async function evaluateSelectionOrLine() {
  const editor = state.editor;
  if (!editor) return;
  const { from, to, empty } = editor.state.selection;
  if (!empty) {
    const selected = editor.state.doc.textBetween(from, to, " ", " ");
    const result = await evaluateExpression(selected);
    if (!result.ok) {
      window.noteValutToast?.warning(mathErrorMessage(result.error));
      return;
    }
    editor.chain().focus().insertContentAt({ from, to }, result.value).run();
    renderToolbar();
    notify();
    return;
  }
  if (!await tryEvaluateCalcLine(false)) {
    editor.chain().focus().insertContent("=").run();
  }
}

async function runEditorCommand(cmd: string | null, level: string | null, value: string | null) {
  if (cmd === "table-del" || cmd === "row-del" || cmd === "col-del") {
    const copy = cmd === "table-del"
      ? { title: window.nvT("js.deleteTable"), body: window.nvT("js.tableBody"), detail: window.nvT("js.undoEditor") }
      : cmd === "row-del"
        ? { title: window.nvT("js.removeRow"), body: window.nvT("js.rowBody"), detail: window.nvT("js.undoEditor") }
        : { title: window.nvT("js.removeCol"), body: window.nvT("js.colBody"), detail: window.nvT("js.undoEditor") };
    const ok = await window.noteValut.confirm({ ...copy, confirmLabel: cmd === "table-del" ? window.nvT("js.delete") : window.nvT("js.remove") });
    if (!ok) return;
  }
  runCommand(cmd, level, value);
}

function runCommand(cmd: string | null, level: string | null, value: string | null) {
  const editor = state.editor;
  if (!editor) return;
  const chain = editor.chain().focus();
  if (cmd === "bold") chain.toggleBold().run();
  else if (cmd === "italic") chain.toggleItalic().run();
  else if (cmd === "underline") chain.toggleUnderline().run();
  else if (cmd === "strike") chain.toggleStrike().run();
  else if (cmd === "highlight") togglePalette("highlight");
  else if (cmd === "color") togglePalette("color");
  else if (cmd === "heading") chain.toggleHeading({ level: Number(level) as 1 | 2 | 3 }).run();
  else if (cmd === "paragraph") chain.setParagraph().run();
  else if (cmd === "size") {
    if (!value || editor.getAttributes("textStyle").fontSize === value) chain.unsetFontSize().run();
    else chain.setFontSize(value).run();
  }
  else if (cmd === "indent") chain.sinkListItem(listItemName(editor)).run();
  else if (cmd === "outdent") chain.liftListItem(listItemName(editor)).run();
  else if (cmd === "date") chain.insertContent(todayLabel()).run();
  else if (cmd === "time") chain.insertContent(timeLabel()).run();
  else if (cmd === "calc") void evaluateSelectionOrLine();
  else if (cmd === "align") chain.setTextAlign(value || "left").run();
  else if (cmd === "sub") chain.toggleSubscript().run();
  else if (cmd === "sup") chain.toggleSuperscript().run();
  else if (cmd === "clear") chain.unsetAllMarks().clearNodes().unsetFontSize().unsetColor().run();
  else if (cmd === "bullet") chain.toggleBulletList().run();
  else if (cmd === "ordered") chain.toggleOrderedList().run();
  else if (cmd === "todo") chain.toggleTaskList().run();
  else if (cmd === "quote") chain.toggleBlockquote().run();
  else if (cmd === "callout") insertCallout(editor);
  else if (cmd === "toggle") insertToggle(editor);
  else if (cmd === "code") chain.toggleCode().run();
  else if (cmd === "codeblock") chain.toggleCodeBlock().run();
  else if (cmd === "rule") chain.setHorizontalRule().run();
  else if (cmd === "table") chain.insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run();
  else if (cmd === "image") pickImage();
  else if (cmd === "image-url") setImage();
  else if (cmd === "row-after") chain.addRowAfter().run();
  else if (cmd === "col-after") chain.addColumnAfter().run();
  else if (cmd === "row-del") chain.deleteRow().run();
  else if (cmd === "col-del") chain.deleteColumn().run();
  else if (cmd === "header-row") chain.toggleHeaderRow().run();
  else if (cmd === "table-del") chain.deleteTable().run();
  else if (cmd === "undo") chain.undo().run();
  else if (cmd === "redo") chain.redo().run();
  else if (cmd === "link") setLink();
  if (cmd !== "color" && cmd !== "highlight") hidePalette();
  hideMenus();
  renderToolbar();
}

function setLink() {
  const editor = state.editor;
  if (!editor) return;
  const previous = editor.getAttributes("link").href || "";
  const next = window.prompt(window.nvT("js.linkUrl"), previous);
  if (next === null) return;
  const href = next.trim();
  if (!href) {
    editor.chain().focus().unsetLink().run();
    return;
  }
  if (!/^(https?:|mailto:)/i.test(href)) {
    window.noteValutToast?.warning(window.nvT("js.linkWarn"));
    return;
  }
  editor.chain().focus().extendMarkRange("link").setLink({ href, target: "_blank", rel: "noopener noreferrer" }).run();
}

function pickImage() {
  const input = state.root?.querySelector("[data-image-input]") as HTMLInputElement | null;
  if (input) {
    input.click();
    return;
  }
  setImage();
}

function setImage() {
  const editor = state.editor;
  if (!editor) return;
  const next = window.prompt(window.nvT("js.imageUrl"), "https://");
  if (next === null) return;
  const src = next.trim();
  if (!/^https?:\/\//i.test(src)) {
    window.noteValutToast?.warning(window.nvT("js.imageWarn"));
    return;
  }
  editor.chain().focus().setImage({ src, alt: window.nvT("js.image") }).run();
}

function insertImage(src: string, alt?: string) {
  const editor = state.editor;
  if (!editor || !src) return;
  editor.chain().focus().setImage({ src, alt: alt || window.nvT("js.image") }).run();
}

function hideSlash() {
  state.slash?.remove();
  state.slash = null;
  hideWiki();
}

function hideWiki() {
  state.wiki?.remove();
  state.wiki = null;
}

function hideWikiPreview() {
  if (state.previewTimer) window.clearTimeout(state.previewTimer);
  state.previewTimer = 0;
  state.preview?.remove();
  state.preview = null;
}

function showWikiPreview(link: HTMLAnchorElement) {
  const id = link.getAttribute("data-note-id") || link.getAttribute("href")?.split("/notes/")[1]?.split(/[?#]/)[0];
  if (!id) return;
  hideWikiPreview();
  state.previewTimer = window.setTimeout(() => {
    void fetch(`/api/notes/${id}/preview`, { credentials: "same-origin" })
      .then((response) => response.ok ? response.json() as Promise<Record<string, string | null>> : null)
      .then((page) => {
        if (!page || !link.isConnected) return;
        const card = document.createElement("aside");
        card.className = "nv-wiki-preview";
        card.setAttribute("role", "tooltip");
        const mark = document.createElement("span");
        mark.className = "nv-wiki-preview-mark";
        mark.innerHTML = pageMarkHtml(page.icon || page.Icon);
        const copy = document.createElement("div");
        const title = document.createElement("strong");
        title.textContent = page.title || page.Title || window.nvT("js.untitled");
        const body = document.createElement("p");
        body.textContent = page.preview || page.Preview || window.nvT("js.wikiPreviewEmpty");
        copy.append(title, body);
        card.append(mark, copy);
        document.body.appendChild(card);
        const box = link.getBoundingClientRect();
        const left = Math.min(window.innerWidth - 292, Math.max(12, box.left));
        const top = box.bottom + 8 + card.offsetHeight > window.innerHeight
          ? Math.max(12, box.top - card.offsetHeight - 8)
          : box.bottom + 8;
        card.style.left = `${left}px`;
        card.style.top = `${top}px`;
        state.preview = card;
      })
      .catch(() => undefined);
  }, 280);
}

function slashQuery() {
  const editor = state.editor;
  if (!editor) return null;
  const { $from } = editor.state.selection;
  if (!$from.parent.isTextblock) return null;
  const text = $from.parent.textBetween(0, $from.parentOffset, "\n", "\n");
  const match = text.match(/(?:^|\s)\/([a-z0-9]*)$/i);
  if (!match) return null;
  return { query: match[1].toLowerCase(), from: $from.pos - match[1].length - 1, to: $from.pos };
}

function wikiQuery() {
  const editor = state.editor;
  if (!editor) return null;
  const { $from } = editor.state.selection;
  if (!$from.parent.isTextblock) return null;
  const text = $from.parent.textBetween(0, $from.parentOffset, "\n", "\n");
  const match = text.match(/\[\[([^\[\]]*)$/);
  if (!match) return null;
  return { query: match[1], from: $from.pos - match[1].length - 2, to: $from.pos };
}

async function showWiki() {
  hideWiki();
  const found = wikiQuery();
  if (!found || !state.root || !state.editor) return;
  let pages: WikiPage[] = [];
  try {
    const response = await fetch(`/api/notes/lookup?q=${encodeURIComponent(found.query)}`, { credentials: "same-origin" });
    if (response.ok) pages = await response.json() as WikiPage[];
  } catch {
    pages = [];
  }
  if (!wikiQuery() || !state.root || !state.editor) return;
  const menu = document.createElement("div");
  menu.className = "nv-slash nv-wiki-menu";
  menu.setAttribute("role", "listbox");
  if (pages.length === 0) {
    const empty = document.createElement("p");
    empty.className = "nv-wiki-empty";
    empty.textContent = window.nvT("js.wikiNone");
    menu.appendChild(empty);
  }
  pages.forEach((page, index) => {
    const button = document.createElement("button");
    button.type = "button";
    button.className = index === 0 ? "on" : "";
    button.innerHTML = `<span class="nv-wiki-mark">${pageMarkHtml(page.icon)}</span><span class="nv-slash-copy"><strong>${escapeHtml(page.title)}</strong><span>${window.nvT("js.wikiHint")}</span></span>`;
    button.addEventListener("mousedown", (event) => {
      event.preventDefault();
      applyWiki(page, found);
    });
    menu.appendChild(button);
  });
  state.root.appendChild(menu);
  const coords = state.editor.view.coordsAtPos(found.to);
  const box = state.root.getBoundingClientRect();
  menu.style.left = `${Math.max(8, coords.left - box.left)}px`;
  menu.style.top = `${coords.bottom - box.top + 8}px`;
  state.wiki = menu;
}

function applyWiki(page: WikiPage, found: { from: number; to: number }) {
  const editor = state.editor;
  if (!editor) return;
  editor.chain().focus().insertContentAt(
    { from: found.from, to: found.to },
    {
      type: "text",
      text: page.title,
      marks: [{ type: "wikiLink", attrs: { noteId: page.id, href: `/notes/${page.id}` } }]
    }
  ).run();
  hideWiki();
  notify();
}

function closeWikiTyped() {
  const editor = state.editor;
  if (!editor) return false;
  const { $from } = editor.state.selection;
  if (!$from.parent.isTextblock) return false;
  const text = $from.parent.textBetween(0, $from.parentOffset, "\n", "\n");
  const match = text.match(/\[\[([^\[\]]{1,80})\]\]$/);
  if (!match) return false;
  const from = $from.pos - match[0].length;
  const to = $from.pos;
  const title = match[1].trim();
  void fetch(`/api/notes/lookup?q=${encodeURIComponent(title)}`, { credentials: "same-origin" })
    .then((response) => response.ok ? response.json() as Promise<WikiPage[]> : [])
    .then((pages) => {
      const page = pages.find((item) => item.title.toLowerCase() === title.toLowerCase());
      if (!state.editor) return;
      if (page) applyWiki(page, { from, to });
      else {
        state.editor.chain().focus().insertContentAt({ from, to }, {
          type: "text",
          text: `[[${title}]]`,
          marks: [{ type: "wikiLink", attrs: { wiki: title } }]
        }).run();
        notify();
      }
    });
  return true;
}

function paintToc() {
  const host = state.root?.querySelector("[data-note-toc]") as HTMLElement | null;
  const list = host?.querySelector("[data-note-toc-list]");
  if (!host || !list || !state.editor) return;
  const headings = [...state.editor.view.dom.querySelectorAll("h1, h2, h3")];
  if (headings.length < 2) {
    host.hidden = true;
    list.innerHTML = "";
    return;
  }
  host.hidden = false;
  list.innerHTML = headings.map((heading, index) => {
    const id = heading.id || `nv-h-${index}`;
    heading.id = id;
    const level = heading.tagName.slice(1);
    return `<button type="button" data-toc="${id}" data-level="${level}">${escapeHtml(heading.textContent || "")}</button>`;
  }).join("");
  list.querySelectorAll("button").forEach((button) => {
    button.addEventListener("click", () => {
      const target = state.editor?.view.dom.querySelector(`#${CSS.escape(button.getAttribute("data-toc") || "")}`);
      target?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
  });
}

function showSlash() {
  hideSlash();
  void showWiki();
  const found = slashQuery();
  if (!found || !state.root || !state.editor) return;
  const items = slashItems.filter((item) =>
    slashLabel(item).toLowerCase().includes(found.query) ||
    item.id.includes(found.query) ||
    slashHint(item).toLowerCase().includes(found.query)
  );
  if (items.length === 0) return;

  const menu = document.createElement("div");
  menu.className = "nv-slash";
  menu.setAttribute("role", "listbox");
  items.forEach((item, index) => {
    const button = document.createElement("button");
    button.type = "button";
    button.className = index === 0 ? "on" : "";
    const icon = window.noteValutIcons?.svg(item.icon) || "";
    button.innerHTML = `${icon}<span class="nv-slash-copy"><strong>${slashLabel(item)}</strong><span>${slashHint(item)}</span></span>`;
    button.addEventListener("mousedown", (event) => {
      event.preventDefault();
      applySlash(item, found);
    });
    menu.appendChild(button);
  });
  state.root.appendChild(menu);
  const coords = state.editor.view.coordsAtPos(found.to);
  const box = state.root.getBoundingClientRect();
  const left = Math.max(8, coords.left - box.left);
  let top = coords.bottom - box.top + 8;
  if (top + menu.offsetHeight > box.height - 8) {
    top = Math.max(8, coords.top - box.top - menu.offsetHeight - 8);
  }
  menu.style.left = `${left}px`;
  menu.style.top = `${top}px`;
  state.slash = menu;
}

function applySlash(item: SlashItem, found: { from: number; to: number }) {
  const editor = state.editor;
  if (!editor) return;
  editor.chain().focus().deleteRange({ from: found.from, to: found.to }).run();
  item.run(editor);
  hideSlash();
  renderToolbar();
}

function hideBubble() {
  if (state.bubble) state.bubble.hidden = true;
}

function showBubble() {
  const editor = state.editor;
  const bubble = state.bubble;
  if (!editor || !bubble || !state.root) return;
  const { from, to, empty } = editor.state.selection;
  if (empty || editor.isActive("codeBlock") || editor.isActive("table") || state.palette) {
    hideBubble();
    return;
  }
  bubble.hidden = false;
  const start = editor.view.coordsAtPos(from);
  const end = editor.view.coordsAtPos(to);
  const box = state.root.getBoundingClientRect();
  const left = ((start.left + end.left) / 2) - box.left - bubble.offsetWidth / 2;
  bubble.style.left = `${Math.max(8, Math.min(left, box.width - bubble.offsetWidth - 8))}px`;
  bubble.style.top = `${Math.max(8, start.top - box.top - bubble.offsetHeight - 8)}px`;
  bubble.querySelectorAll("[data-cmd]").forEach((button) => {
    const cmd = button.getAttribute("data-cmd") || "";
    const on =
      cmd === "highlight" ? editor.isActive("highlight") :
      cmd === "color" ? Boolean(editor.getAttributes("textStyle").color) :
      editor.isActive(cmd);
    button.classList.toggle("on", on);
  });
}

function hidePalette() {
  if (state.palette) state.palette.hidden = true;
  state.palette = null;
}

function hideMenus() {
  state.root?.querySelectorAll("[data-editor-menu]").forEach((menu) => {
    const panel = menu.querySelector("[data-editor-menu-panel]") as HTMLElement | null;
    const toggle = menu.querySelector("[data-editor-menu-toggle]");
    if (panel) panel.hidden = true;
    toggle?.setAttribute("aria-expanded", "false");
  });
}

function toggleMenu(toggle: Element) {
  const menu = toggle.closest("[data-editor-menu]");
  const panel = menu?.querySelector("[data-editor-menu-panel]") as HTMLElement | null;
  if (!panel) return;
  const open = panel.hidden;
  hidePalette();
  hideMenus();
  if (!open) return;
  panel.hidden = false;
  toggle.setAttribute("aria-expanded", "true");
  placeMenu(toggle, panel);
}

function placeMenu(toggle: Element, panel: HTMLElement) {
  const box = toggle.getBoundingClientRect();
  const end = Boolean(toggle.closest(".nv-editor-menu-end"));
  const pad = 8;
  panel.style.position = "fixed";
  panel.style.maxHeight = `${Math.min(520, window.innerHeight - pad * 2)}px`;
  const height = panel.offsetHeight;
  const width = panel.offsetWidth;
  let top = box.bottom + 6;
  if (top + height > window.innerHeight - pad) {
    const above = box.top - height - 6;
    top = above >= pad ? above : Math.max(pad, window.innerHeight - height - pad);
  }
  panel.style.top = `${Math.max(pad, top)}px`;
  if (end) {
    const right = Math.max(pad, window.innerWidth - box.right);
    const left = window.innerWidth - right - width;
    if (left < pad) {
      panel.style.right = "auto";
      panel.style.left = `${pad}px`;
    } else {
      panel.style.left = "auto";
      panel.style.right = `${right}px`;
    }
  } else {
    panel.style.right = "auto";
    panel.style.left = `${Math.max(pad, Math.min(box.left, window.innerWidth - width - pad))}px`;
  }
}

function togglePalette(kind: "color" | "highlight") {
  const menu = state.root?.querySelector(kind === "color" ? "[data-color-menu]" : "[data-highlight-menu]") as HTMLElement | null;
  if (!menu) return;
  const open = state.palette === menu && !menu.hidden;
  hidePalette();
  if (open) return;
  menu.hidden = false;
  state.palette = menu;
  const trigger = state.root?.querySelector(`[data-cmd='${kind}']`);
  const box = state.root?.getBoundingClientRect();
  const anchor = trigger?.getBoundingClientRect();
  if (box && anchor) {
    menu.style.top = `${anchor.bottom - box.top + 6}px`;
    menu.style.right = "auto";
    menu.style.left = `${Math.max(8, Math.min(anchor.left - box.left, box.width - menu.offsetWidth - 8))}px`;
  }
  hideBubble();
  const current = kind === "color"
    ? state.editor?.getAttributes("textStyle").color || ""
    : state.editor?.getAttributes("highlight").color || "";
  menu.querySelectorAll("[data-swatch]").forEach((button) => {
    button.classList.toggle("on", button.getAttribute("data-swatch") === current);
  });
}

function applySwatch(kind: "color" | "highlight", value: string) {
  const editor = state.editor;
  if (!editor) return;
  if (kind === "color") {
    if (!value) editor.chain().focus().unsetColor().run();
    else editor.chain().focus().setColor(value).run();
  } else if (!value) {
    editor.chain().focus().unsetHighlight().run();
  } else {
    editor.chain().focus().setHighlight({ color: value }).run();
  }
  hidePalette();
  renderToolbar();
}

function fillPalette(menu: Element | null, items: { key: string; value: string }[], kind: "color" | "highlight") {
  if (!menu || menu.childElementCount) return;
  items.forEach((item) => {
    const button = document.createElement("button");
    button.type = "button";
    button.setAttribute("data-swatch", item.value);
    const label = window.nvT(item.key);
    button.title = label;
    button.setAttribute("aria-label", label);
    if (item.value) button.style.setProperty("--swatch", item.value);
    else button.classList.add("plain");
    button.addEventListener("mousedown", (event) => event.preventDefault());
    button.addEventListener("click", () => applySwatch(kind, item.value));
    menu.appendChild(button);
  });
}

function languageLabel(id: string) {
  if (id === "plaintext") return window.nvT("js.codePlain");
  return languageNames[id] || id;
}

function escapeHtml(value: string) {
  return value.replace(/[&<>]/g, (ch) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;" })[ch] ?? ch);
}

function pageMarkHtml(icon?: string | null) {
  const value = (icon || "").trim();
  if (value && !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value)) return escapeHtml(value);
  return window.noteValutIcons?.svg(value || "file-text") || "";
}

type HastNode = {
  type: string;
  value?: string;
  tagName?: string;
  properties?: { className?: string[] };
  children?: HastNode[];
};

function hastHtml(node: HastNode): string {
  if (node.type === "text") return escapeHtml(node.value || "");
  const inner = (node.children || []).map(hastHtml).join("");
  if (node.type === "root" || !node.tagName) return inner;
  const cls = node.properties?.className?.join(" ") || "";
  return cls ? `<span class="${escapeHtml(cls)}">${inner}</span>` : inner;
}

function languageOf(code: Element) {
  const named = [...code.classList].find((name) => name.startsWith("language-"));
  return named ? named.slice("language-".length) : "";
}

function paintCode(root: ParentNode) {
  root.querySelectorAll("pre code").forEach((node) => {
    if (!(node instanceof HTMLElement)) return;
    const text = node.textContent || "";
    const language = languageOf(node);
    try {
      const tree = language && lowlight.registered(language)
        ? lowlight.highlight(language, text)
        : lowlight.highlightAuto(text);
      node.innerHTML = hastHtml(tree as HastNode);
      node.classList.add("hljs");
    } catch {
      node.textContent = text;
    }
  });
}

function activeCodeLanguage() {
  const editor = state.editor;
  if (!editor?.isActive("codeBlock")) return "";
  return String(editor.getAttributes("codeBlock").language || "");
}

let detectCache = { text: "", language: "" };

function detectedCodeLanguage() {
  const editor = state.editor;
  if (!editor?.isActive("codeBlock")) return "";
  const text = editor.state.selection.$from.parent.textContent;
  if (!text.trim()) return "";
  if (detectCache.text === text) return detectCache.language;
  try {
    const language = String(lowlight.highlightAuto(text).data?.language || "");
    detectCache = { text, language };
    return language;
  } catch {
    return "";
  }
}

function codeBarLabel() {
  const language = activeCodeLanguage();
  if (language) return languageLabel(language);
  const detected = detectedCodeLanguage();
  return detected ? window.nvT("js.codeDetected", languageLabel(detected)) : window.nvT("js.codeAuto");
}

function hideCodeMenu() {
  if (state.codeMenu) state.codeMenu.hidden = true;
  state.codeBar?.querySelector("[data-code-lang-toggle]")?.setAttribute("aria-expanded", "false");
}

function renderCodeBar() {
  const editor = state.editor;
  const bar = state.codeBar;
  if (!bar) return;
  const open = Boolean(editor?.isActive("codeBlock"));
  bar.hidden = !open;
  if (!open) {
    hideCodeMenu();
    return;
  }
  const label = bar.querySelector("[data-code-lang-label]");
  if (label) label.textContent = codeBarLabel();
  const current = activeCodeLanguage();
  bar.querySelectorAll("[data-code-language]").forEach((button) => {
    button.classList.toggle("on", button.getAttribute("data-code-language") === current);
  });
}

function filterCodeLanguages() {
  const bar = state.codeBar;
  if (!bar) return;
  const query = (bar.querySelector<HTMLInputElement>("[data-code-lang-search]")?.value || "").trim().toLowerCase();
  const alias = languageAliases[query];
  let shown = 0;
  bar.querySelectorAll<HTMLElement>("[data-code-language]").forEach((button) => {
    const id = button.getAttribute("data-code-language") || "";
    const label = (button.textContent || "").toLowerCase();
    const match = !query || id.includes(query) || label.includes(query) || id === alias;
    button.hidden = !match;
    if (match) shown += 1;
  });
  const empty = bar.querySelector<HTMLElement>("[data-code-lang-empty]");
  if (empty) empty.hidden = shown > 0;
}

function setCodeLanguage(language: string) {
  const editor = state.editor;
  if (!editor) return;
  editor.chain().focus().updateAttributes("codeBlock", { language: language || null }).run();
  hideCodeMenu();
  renderToolbar();
  notify();
}

function fillCodeLanguages(bar: Element) {
  const list = bar.querySelector("[data-code-lang-list]");
  if (!list || list.childElementCount) return;
  const choices = [
    { id: "", label: window.nvT("js.codeAuto") },
    { id: "plaintext", label: window.nvT("js.codePlain") },
    ...codeLanguages.filter((id) => id !== "plaintext").map((id) => ({ id, label: languageLabel(id) }))
  ];
  choices.forEach((choice) => {
    const button = document.createElement("button");
    button.type = "button";
    button.setAttribute("role", "option");
    button.setAttribute("data-code-language", choice.id);
    button.textContent = choice.label;
    button.addEventListener("mousedown", (event) => event.preventDefault());
    button.addEventListener("click", () => setCodeLanguage(choice.id));
    list.appendChild(button);
  });
}

function toggleCodeMenu() {
  const menu = state.codeMenu;
  const toggle = state.codeBar?.querySelector("[data-code-lang-toggle]");
  if (!menu || !toggle) return;
  const open = menu.hidden;
  hideMenus();
  hidePalette();
  if (!open) {
    hideCodeMenu();
    return;
  }
  menu.hidden = false;
  toggle.setAttribute("aria-expanded", "true");
  const search = menu.querySelector<HTMLInputElement>("[data-code-lang-search]");
  if (search) {
    search.value = "";
    filterCodeLanguages();
    search.focus();
  }
}

function bindChrome(root: Element) {
  state.toolbar = root.querySelector("[data-editor-toolbar]");
  state.bubble = root.querySelector("[data-editor-bubble]") as HTMLElement | null;
  state.tableBar = root.querySelector("[data-table-bar]") as HTMLElement | null;
  state.codeBar = root.querySelector("[data-code-lang]") as HTMLElement | null;
  state.codeMenu = root.querySelector("[data-code-lang-menu]") as HTMLElement | null;
  fillPalette(root.querySelector("[data-color-menu]"), textColors, "color");
  fillPalette(root.querySelector("[data-highlight-menu]"), highlights, "highlight");
  if (state.codeBar) fillCodeLanguages(state.codeBar);
  const signal = state.chromeAbort?.signal;
  root.querySelectorAll("[data-editor-menu-toggle]").forEach((toggle) => {
    toggle.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
    toggle.addEventListener("click", (event) => {
      event.stopPropagation();
      toggleMenu(toggle);
    }, { signal });
  });
  root.querySelectorAll("[data-cmd]").forEach((button) => {
    button.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
    button.addEventListener("click", () => {
      void runEditorCommand(button.getAttribute("data-cmd"), button.getAttribute("data-level"), button.getAttribute("data-value"));
    }, { signal });
  });
  const codeToggle = root.querySelector("[data-code-lang-toggle]");
  codeToggle?.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
  codeToggle?.addEventListener("click", (event) => {
    event.stopPropagation();
    toggleCodeMenu();
  }, { signal });
  root.querySelector("[data-code-lang-search]")?.addEventListener("input", () => filterCodeLanguages(), { signal });
  root.querySelector("[data-code-lang-search]")?.addEventListener("keydown", (event) => {
    const key = event as KeyboardEvent;
    if (key.key === "Escape") {
      hideCodeMenu();
      state.editor?.commands.focus();
    }
    if (key.key === "Enter") {
      key.preventDefault();
      const first = state.codeBar?.querySelector<HTMLElement>("[data-code-language]:not([hidden])");
      if (first) setCodeLanguage(first.getAttribute("data-code-language") || "");
    }
  }, { signal });
  root.querySelector("[data-format-toggle]")?.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
  root.querySelector("[data-format-toggle]")?.addEventListener("click", (event) => {
    event.preventDefault();
    toggleFormat();
  }, { signal });
  root.querySelector("[data-editor-title]")?.addEventListener("input", (event) => {
    const value = (event.target as HTMLInputElement).value.trim();
    const crumb = root.querySelector("[data-editor-crumb]");
    if (crumb) crumb.textContent = value || window.nvT("js.untitled");
    paintSaving();
  }, { signal });
  state.handle = root.querySelector("[data-block-handle]") as HTMLElement | null;
  state.handle?.querySelector("[data-block-add]")?.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
  state.handle?.querySelector("[data-block-add]")?.addEventListener("click", () => insertSlashBlock(), { signal });
  state.handle?.querySelector("[data-block-comment]")?.addEventListener("mousedown", (event) => event.preventDefault(), { signal });
  state.handle?.querySelector("[data-block-comment]")?.addEventListener("click", () => {
    if (state.editor && state.root) commentHovered(state.editor, state.root, state.hoverBlock);
  }, { signal });
}

let formatOpen = false;

function applyFormat() {
  const tools = state.toolbar as HTMLElement | null;
  const button = state.root?.querySelector("[data-format-toggle]");
  state.root?.classList.toggle("is-format", formatOpen);
  if (tools) tools.hidden = !formatOpen;
  button?.setAttribute("aria-pressed", formatOpen ? "true" : "false");
}

function toggleFormat() {
  formatOpen = !formatOpen;
  applyFormat();
}

function hideHandle() {
  if (state.handle) state.handle.hidden = true;
  state.hoverBlock = null;
}

function placeHandle(block: HTMLElement) {
  const handle = state.handle;
  const sheet = state.root?.querySelector(".nv-editor-sheet");
  if (!handle || !(sheet instanceof HTMLElement)) return;
  const sheetBox = sheet.getBoundingClientRect();
  const blockBox = block.getBoundingClientRect();
  handle.hidden = false;
  handle.style.top = `${Math.max(0, blockBox.top - sheetBox.top)}px`;
  handle.style.left = "8px";
  state.hoverBlock = block;
}

function onHostMove(event: Event) {
  const mouse = event as MouseEvent;
  if (window.matchMedia("(max-width: 900px)").matches) {
    hideHandle();
    return;
  }
  const target = mouse.target as Element | null;
  if (target?.closest("[data-block-handle], .nv-bubble, .nv-slash, .nv-code-lang")) return;
  const prose = state.host?.querySelector(".nv-prose");
  const block = target?.closest(".nv-prose > *");
  if (!(prose instanceof HTMLElement) || !(block instanceof HTMLElement) || !prose.contains(block)) {
    hideHandle();
    return;
  }
  placeHandle(block);
}

function insertSlashBlock() {
  const editor = state.editor;
  const block = state.hoverBlock;
  if (!editor || !block) return;
  const pos = editor.view.posAtDOM(block, 0);
  const resolved = editor.state.doc.resolve(Math.min(Math.max(pos, 0), editor.state.doc.content.size));
  const after = resolved.depth >= 1 ? resolved.after(1) : editor.state.doc.content.size;
  editor.chain().focus().insertContentAt(after, "<p>/</p>").run();
  hideHandle();
  showSlash();
  queueToolbar();
  notify();
}

function onDocPointer(event: MouseEvent) {
  const target = event.target as Node | null;
  const openMenu = state.root?.querySelector("[data-editor-menu-panel]:not([hidden])");
  if (openMenu && target && !openMenu.parentElement?.contains(target)) hideMenus();
  if (state.codeMenu && !state.codeMenu.hidden && target && !state.codeBar?.contains(target)) hideCodeMenu();
  if (!state.palette) return;
  if (state.palette.contains(target)) return;
  if ((event.target as Element | null)?.closest?.("[data-cmd='color'], [data-cmd='highlight']")) return;
  hidePalette();
}

function bindSurface(root: Element, host: Element) {
  state.chromeAbort?.abort();
  state.chromeAbort = new AbortController();
  bindChrome(root);
  document.addEventListener("mousedown", onDocPointer, { signal: state.chromeAbort.signal });
  root.querySelector(".nv-editor-sheet")?.addEventListener("mousedown", onSheetPointer, { signal: state.chromeAbort.signal });
  root.querySelector(".nv-editor-sheet")?.addEventListener("mousemove", onHostMove, { signal: state.chromeAbort.signal });
  root.querySelector(".nv-editor-sheet")?.addEventListener("mouseleave", hideHandle, { signal: state.chromeAbort.signal });
  host.addEventListener("mouseover", (event) => {
    const wiki = (event.target as Element | null)?.closest?.('a[data-type="wiki"]');
    if (wiki instanceof HTMLAnchorElement) showWikiPreview(wiki);
  }, { signal: state.chromeAbort.signal });
  host.addEventListener("mouseout", (event) => {
    const pointer = event as MouseEvent;
    const wiki = (pointer.target as Element | null)?.closest?.('a[data-type="wiki"]');
    const next = (pointer.relatedTarget as Element | null)?.closest?.('a[data-type="wiki"]');
    if (wiki && wiki !== next) hideWikiPreview();
  }, { signal: state.chromeAbort.signal });
  host.addEventListener("click", (event) => {
    const wiki = (event.target as Element | null)?.closest?.('a[data-type="wiki"]');
    if (wiki instanceof HTMLAnchorElement && wiki.getAttribute("href")) {
      event.preventDefault();
      hideWikiPreview();
      window.location.assign(wiki.href);
      return;
    }
    const title = (event.target as Element | null)?.closest?.('[data-type="toggle-title"], summary');
    const toggle = title?.closest('[data-type="toggle"]');
    if (title instanceof HTMLElement && toggle instanceof HTMLElement && state.editor) {
      const box = title.getBoundingClientRect();
      if ((event as MouseEvent).clientX - box.left > 28) return;
      event.preventDefault();
      state.editor.state.doc.descendants((node, pos) => {
        if (node.type.name !== "toggle") return true;
        if (state.editor?.view.nodeDOM(pos) !== toggle) return true;
        state.editor.view.dispatch(state.editor.state.tr.setNodeMarkup(pos, undefined, {
          ...node.attrs,
          open: node.attrs.open === false
        }));
        return false;
      });
      return;
    }
    const image = (event.target as Element | null)?.closest?.("img");
    if (!(image instanceof HTMLImageElement) || !image.src) return;
    event.preventDefault();
    window.noteValutFiles?.previewImage(image.src, image.alt || window.nvT("js.image"));
  }, { signal: state.chromeAbort.signal });
  host.addEventListener("keydown", onKey, { signal: state.chromeAbort.signal });
}

function syncEditor() {
  const root = document.querySelector("[data-note-editor]");
  const host = root?.querySelector("[data-editor-host]");
  if (!root || !host || !state.editor) return false;
  if (!host.querySelector(".ProseMirror")) return false;
  state.root = root;
  state.host = host;
  bindSurface(root, host);
  applyFormat();
  queueToolbar();
  paintToc();
  return true;
}

function mountEditor(selector: string | Element, html: string, dotNet: DotNetRef) {
  unmountEditor();
  const root = typeof selector === "string" ? document.querySelector(selector) : selector;
  if (!root) return;
  const host = root.querySelector("[data-editor-host]");
  if (!host) return;

  state.root = root;
  state.host = host;
  state.dotNet = dotNet;
  bindSurface(root, host);

  state.editor = new Editor({
    element: host,
    extensions: [
      StarterKit.configure({
        heading: { levels: [1, 2, 3] },
        link: false,
        codeBlock: false
      }),
      Link.extend({
        parseHTML() {
          return [{ tag: 'a[href]:not([data-type="wiki"]):not([data-type="bookmark"])' }];
        }
      }).configure({ openOnClick: false, autolink: true, defaultProtocol: "https" }),
      WikiLink,
      Callout,
      ToggleTitle,
      ToggleBody,
      Toggle,
      Column,
      ColumnList,
      Bookmark,
      DatabaseEmbed,
      MediaBlock,
      SyncedBlock,
      BlockIds,
      CodeBlockLowlight.configure({
        lowlight,
        enableTabIndentation: true,
        tabSize: 2
      }),
      Placeholder.configure({ placeholder: window.nvT("js.placeholder") }),
      TaskList,
      TaskItem.configure({ nested: true }),
      Highlight.configure({ multicolor: true }),
      TextStyleKit.configure({
        backgroundColor: false,
        fontFamily: false,
        lineHeight: false
      }),
      TextAlign.configure({ types: ["heading", "paragraph"] }),
      Subscript,
      Superscript,
      Typography,
      CharacterCount,
      Image.configure({
        allowBase64: false,
        resize: { enabled: true, minWidth: 80, alwaysPreserveAspectRatio: true }
      }),
      TableKit.configure({
        table: { resizable: true }
      })
    ],
    content: html || "<p></p>",
    editorProps: {
      attributes: { class: "nv-prose", spellcheck: "true" },
      handlePaste: (_view, event) => {
        const text = event.clipboardData?.getData("text/plain") || "";
        const href = pastedUrl(text);
        if (!href || !state.editor) return false;
        event.preventDefault();
        void insertBookmark(state.editor, href);
        return true;
      }
    },
    onUpdate: ({ transaction }) => {
      showSlash();
      closeWikiTyped();
      paintToc();
      queueToolbar();
      if (state.root) paintComments(state.root);
      if (transaction.docChanged) notify();
    },
    onSelectionUpdate: () => {
      showSlash();
      showBubble();
      queueToolbar();
    },
    onBlur: () => {
      window.setTimeout(() => {
        if (!state.slash?.contains(document.activeElement)) hideSlash();
      }, 120);
      hideBubble();
    }
  });

  applyFormat();
  renderToolbar();
  paintToc();
  if (state.root) paintComments(state.root);
}

function onSheetPointer(event: Event) {
  const mouse = event as MouseEvent;
  if ((mouse.target as Element | null)?.closest("input, button, a, .nv-bubble, .ProseMirror")) return;
  event.preventDefault();
  state.editor?.chain().focus("end").run();
}

function onKey(event: Event) {
  const keyEvent = event as KeyboardEvent;
  if (keyEvent.key === "Escape") {
    hidePalette();
    hideMenus();
    hideCodeMenu();
    hideSlash();
    return;
  }

  if (state.wiki) {
    const buttons = [...state.wiki.querySelectorAll("button")];
    const current = buttons.findIndex((button) => button.classList.contains("on"));
    if (keyEvent.key === "ArrowDown" && buttons.length) {
      keyEvent.preventDefault();
      buttons[current]?.classList.remove("on");
      buttons[(current + 1) % buttons.length]?.classList.add("on");
      return;
    }
    if (keyEvent.key === "ArrowUp" && buttons.length) {
      keyEvent.preventDefault();
      buttons[current]?.classList.remove("on");
      buttons[(current - 1 + buttons.length) % buttons.length]?.classList.add("on");
      return;
    }
    if (keyEvent.key === "Enter" && buttons.length) {
      keyEvent.preventDefault();
      buttons[Math.max(current, 0)]?.dispatchEvent(new Event("mousedown"));
      return;
    }
  }

  if (!state.slash && (keyEvent.key === " " || keyEvent.key === "Tab" || keyEvent.key === "Enter") && !keyEvent.shiftKey && !keyEvent.altKey && !keyEvent.metaKey && !keyEvent.ctrlKey) {
    if (calcLineMatch()) {
      keyEvent.preventDefault();
      keyEvent.stopPropagation();
      void tryEvaluateCalcLine(keyEvent.key === "Enter");
      return;
    }
  }

  if (!state.slash) return;
  const buttons = [...state.slash.querySelectorAll("button")];
  const current = buttons.findIndex((button) => button.classList.contains("on"));
  if (keyEvent.key === "ArrowDown") {
    keyEvent.preventDefault();
    buttons[current]?.classList.remove("on");
    const next = buttons[(current + 1) % buttons.length];
    next?.classList.add("on");
    next?.scrollIntoView({ block: "nearest" });
  } else if (keyEvent.key === "ArrowUp") {
    keyEvent.preventDefault();
    buttons[current]?.classList.remove("on");
    const next = buttons[(current - 1 + buttons.length) % buttons.length];
    next?.classList.add("on");
    next?.scrollIntoView({ block: "nearest" });
  } else if (keyEvent.key === "Enter") {
    keyEvent.preventDefault();
    buttons[Math.max(current, 0)]?.dispatchEvent(new Event("mousedown"));
  }
}

function setEditorContent(html: string) {
  if (!state.editor) return;
  const next = html || "<p></p>";
  if (state.editor.getHTML() === next) return;
  state.editor.commands.setContent(next, { emitUpdate: false });
  renderToolbar();
  paintToc();
}

function unmountEditor() {
  formatOpen = false;
  saveSoon.cancel();
  if (state.toolbarFrame) window.cancelAnimationFrame(state.toolbarFrame);
  hideSlash();
  hideWikiPreview();
  hidePalette();
  hideMenus();
  hideCodeMenu();
  hideHandle();
  state.chromeAbort?.abort();
  state.chromeAbort = null;
  state.editor?.destroy();
  state.editor = null;
  state.host = null;
  state.root = null;
  state.dotNet = null;
  state.toolbar = null;
  state.bubble = null;
  state.tableBar = null;
  state.codeBar = null;
  state.codeMenu = null;
  state.handle = null;
  state.hoverBlock = null;
  state.toolbarFrame = 0;
}

window.noteValutEditor = {
  mount: mountEditor,
  setContent: setEditorContent,
  unmount: unmountEditor,
  html: () => state.editor?.getHTML() ?? "",
  words: () => (state.editor ? wordCount(state.editor) : 0),
  alive: () => Boolean(state.editor && state.host?.querySelector(".ProseMirror")),
  sync: syncEditor,
  paintSaved: (label: string, pending = false) => paintStatus(label || window.nvT("js.saved"), pending),
  insertImage,
  paintCode,
  setLocked: (locked: boolean) => {
    state.editor?.setEditable(!locked);
    if (state.root) state.root.classList.toggle("is-locked", locked);
  },
  bindPage: (noteId: string, locked: boolean) => {
    if (!state.root) return;
    state.noteId = noteId;
    bindComments(state.root, noteId, locked, state.editor);
    state.editor?.setEditable(!locked);
    state.root.classList.toggle("is-locked", locked);
  }
};
