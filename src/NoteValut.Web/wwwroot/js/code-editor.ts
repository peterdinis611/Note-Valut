import hljs from "highlight.js/lib/core";
import javascript from "highlight.js/lib/languages/javascript";

hljs.registerLanguage("javascript", javascript);

type CodeHost = HTMLElement & { __nvCode?: CodeSession };

type CodeSession = {
  input: HTMLTextAreaElement;
  paint: HTMLElement;
  gutter: HTMLElement;
  caret: HTMLElement;
  meta: HTMLElement;
  linebar: HTMLElement;
  dotNet: DotNetRef;
  max: number;
  frame: number;
};

const sessions = new WeakMap<HTMLElement, CodeSession>();

function escapeHtml(value: string) {
  return value.replace(/[&<>]/g, (ch) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;" })[ch] ?? ch);
}

function highlight(code: string) {
  try {
    return hljs.highlight(code, { language: "javascript", ignoreIllegals: true }).value;
  } catch {
    return escapeHtml(code);
  }
}

function lineCount(value: string) {
  return value.length === 0 ? 1 : value.split("\n").length;
}

function caretOf(input: HTMLTextAreaElement) {
  const before = input.value.slice(0, input.selectionStart);
  const line = before.split("\n").length;
  const col = before.length - before.lastIndexOf("\n");
  return { line, col };
}

function paint(session: CodeSession) {
  const value = session.input.value;
  const html = highlight(value);
  session.paint.innerHTML = value.endsWith("\n") ? `${html}\n` : html || " ";
  const lines = lineCount(value);
  const active = caretOf(session.input).line;
  session.gutter.replaceChildren(
    ...Array.from({ length: lines }, (_, index) => {
      const mark = document.createElement("span");
      mark.textContent = String(index + 1);
      if (index + 1 === active) mark.className = "on";
      return mark;
    })
  );
  const { line, col } = caretOf(session.input);
  session.caret.textContent = window.nvT("widgets.caret", line, col);
  session.meta.textContent = window.nvT("widgets.chars", value.length, session.max);
  placeLine(session, line);
  syncScroll(session);
}

function placeLine(session: CodeSession, line: number) {
  const style = getComputedStyle(session.input);
  const lineHeight = Number.parseFloat(style.lineHeight) || 22;
  const pad = Number.parseFloat(style.paddingTop) || 0;
  session.linebar.style.transform = `translateY(${pad + (line - 1) * lineHeight - session.input.scrollTop}px)`;
  session.linebar.style.height = `${lineHeight}px`;
}

function syncScroll(session: CodeSession) {
  const top = session.input.scrollTop;
  const left = session.input.scrollLeft;
  session.paint.parentElement!.scrollTop = top;
  session.paint.parentElement!.scrollLeft = left;
  session.gutter.scrollTop = top;
  placeLine(session, caretOf(session.input).line);
}

function notify(session: CodeSession) {
  window.clearTimeout(session.frame);
  session.frame = window.setTimeout(() => {
    void session.dotNet.invokeMethodAsync("OnCodeInput", session.input.value);
  }, 40);
}

function insert(session: CodeSession, text: string) {
  const input = session.input;
  const start = input.selectionStart;
  const end = input.selectionEnd;
  const next = input.value.slice(0, start) + text + input.value.slice(end);
  if (next.length > session.max) return;
  input.setRangeText(text, start, end, "end");
  paint(session);
  notify(session);
}

function bind(session: CodeSession) {
  const input = session.input;
  input.addEventListener("input", () => {
    if (input.value.length > session.max) input.value = input.value.slice(0, session.max);
    paint(session);
    notify(session);
  });
  input.addEventListener("scroll", () => syncScroll(session));
  input.addEventListener("click", () => paint(session));
  input.addEventListener("keyup", () => paint(session));
  input.addEventListener("keydown", (event) => {
    if (event.key === "Tab") {
      event.preventDefault();
      if (event.shiftKey) {
        const start = input.selectionStart;
        const lineStart = input.value.lastIndexOf("\n", start - 1) + 1;
        const lead = input.value.slice(lineStart, start);
        const trim = lead.startsWith("  ") ? 2 : lead.startsWith(" ") || lead.startsWith("\t") ? 1 : 0;
        if (trim > 0) {
          input.setSelectionRange(lineStart, lineStart + trim);
          insert(session, "");
          input.setSelectionRange(start - trim, start - trim);
          paint(session);
        }
        return;
      }
      insert(session, "  ");
      return;
    }
    if (event.key === "Enter") {
      const start = input.selectionStart;
      const lineStart = input.value.lastIndexOf("\n", start - 1) + 1;
      const indent = input.value.slice(lineStart, start).match(/^\s*/)?.[0] ?? "";
      if (!indent) return;
      event.preventDefault();
      insert(session, `\n${indent}`);
    }
  });
}

function mount(root: HTMLElement, value: string, dotNet: DotNetRef, max: number) {
  const host = root as CodeHost;
  const existing = sessions.get(root);
  const inputNow = root.querySelector<HTMLTextAreaElement>("[data-code-input]");
  if (existing && inputNow && existing.input === inputNow && existing.input.isConnected) {
    existing.dotNet = dotNet;
    existing.max = max;
    return;
  }
  unmount(root);
  const input = root.querySelector<HTMLTextAreaElement>("[data-code-input]");
  const paintEl = root.querySelector<HTMLElement>("[data-code-paint]");
  const gutter = root.querySelector<HTMLElement>("[data-code-gutter]");
  const caret = root.querySelector<HTMLElement>("[data-code-caret]");
  const meta = root.querySelector<HTMLElement>("[data-code-meta]");
  const linebar = root.querySelector<HTMLElement>("[data-code-line]");
  if (!input || !paintEl || !gutter || !caret || !meta || !linebar) return;
  const session: CodeSession = {
    input,
    paint: paintEl,
    gutter,
    caret,
    meta,
    linebar,
    dotNet,
    max,
    frame: 0
  };
  input.value = value.slice(0, max);
  sessions.set(root, session);
  host.__nvCode = session;
  bind(session);
  paint(session);
}

function setValue(root: HTMLElement, value: string) {
  const session = sessions.get(root);
  if (!session || session.input.value === value) return;
  const start = session.input.selectionStart;
  session.input.value = value.slice(0, session.max);
  const caret = Math.min(start, session.input.value.length);
  session.input.setSelectionRange(caret, caret);
  paint(session);
}

function value(root: HTMLElement) {
  return sessions.get(root)?.input.value ?? root.querySelector<HTMLTextAreaElement>("[data-code-input]")?.value ?? "";
}

function unmount(root: HTMLElement) {
  const session = sessions.get(root);
  if (!session) return;
  window.clearTimeout(session.frame);
  sessions.delete(root);
  delete (root as CodeHost).__nvCode;
}

window.noteValutCode = { mount, setValue, value, unmount };
