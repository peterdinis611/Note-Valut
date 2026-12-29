type DeskRoute = {
  href: string;
  label: string;
  keys: string;
};

type DeskApi = {
  ask: (message: string) => boolean;
  copy: (value: string) => Promise<boolean>;
  prefs: {
    read: (key: string) => string | null;
    write: (key: string, value: string) => void;
  };
  boot: () => void;
};

const paletteId = "na-palette";
let paletteOpen = false;
let clockTimer = 0;
let markTimer = 0;
let keysBound = false;
let copyBound = false;

function routes(): DeskRoute[] {
  return [...document.querySelectorAll<HTMLAnchorElement>(".na-rail nav a[href]")].map((link) => ({
    href: link.getAttribute("href") ?? "/",
    label: (link.textContent ?? "").replace(/\s+/g, " ").trim(),
    keys: (link.dataset.naKeys ?? "").toLowerCase()
  }));
}

function paletteRoot() {
  return document.getElementById(paletteId);
}

function paletteStore() {
  const store = window.Alpine?.store("naPalette");
  if (!store || typeof store !== "object" || !("open" in store)) return null;
  return store as { open: boolean };
}

function setPaletteOpen(open: boolean) {
  paletteOpen = open;
  const store = paletteStore();
  if (store) store.open = open;
  const root = paletteRoot();
  if (root) root.hidden = !open;
}

function closePalette() {
  if (!paletteRoot()) return;
  setPaletteOpen(false);
}

function renderPalette(filter: string) {
  const root = paletteRoot();
  const list = root?.querySelector("[data-na-palette-list]");
  if (!(list instanceof HTMLElement)) return;
  const needle = filter.trim().toLowerCase();
  const items = routes().filter((route) =>
    !needle || route.label.toLowerCase().includes(needle) || route.href.includes(needle) || route.keys.includes(needle)
  );
  list.replaceChildren(...items.map((route, index) => {
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.naHref = route.href;
    button.className = index === 0 ? "on" : "";
    button.textContent = route.label;
    return button;
  }));
}

function openPalette() {
  const root = paletteRoot();
  const input = root?.querySelector("input");
  if (!root || !(input instanceof HTMLInputElement)) return;
  setPaletteOpen(true);
  input.value = "";
  renderPalette("");
  input.focus();
}

function go(href: string) {
  closePalette();
  if (href) location.assign(href);
}

function bindPalette() {
  const root = paletteRoot();
  if (!root || root.dataset.naBound === "1") return;
  root.dataset.naBound = "1";
  const input = root.querySelector("input");
  const list = root.querySelector("[data-na-palette-list]");
  input?.addEventListener("input", () => {
    if (input instanceof HTMLInputElement) renderPalette(input.value);
  });
  input?.addEventListener("keydown", (event) => {
    if (!(event instanceof KeyboardEvent) || !(list instanceof HTMLElement)) return;
    const buttons = [...list.querySelectorAll("button")];
    const current = buttons.findIndex((button) => button.classList.contains("on"));
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      const next = event.key === "ArrowDown"
        ? Math.min(buttons.length - 1, current + 1)
        : Math.max(0, current - 1);
      buttons.forEach((button, index) => button.classList.toggle("on", index === next));
      buttons[next]?.scrollIntoView({ block: "nearest" });
    }
    if (event.key === "Enter") {
      event.preventDefault();
      go(buttons[Math.max(0, current)]?.dataset.naHref ?? "");
    }
  });
  list?.addEventListener("click", (event) => {
    const button = (event.target as Element | null)?.closest("button");
    if (button instanceof HTMLButtonElement) go(button.dataset.naHref ?? "");
  });
  root.addEventListener("click", (event) => {
    if (event.target === root) closePalette();
  });
}

function paintClocks() {
  const stamp = new Date();
  document.querySelectorAll<HTMLElement>("[data-na-clock]").forEach((node) => {
    node.textContent = stamp.toLocaleString(document.documentElement.lang || undefined, {
      weekday: "short",
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit"
    });
  });
}

function markLogs() {
  const field = document.querySelector<HTMLInputElement>("[data-na-log-search] input, input[data-na-log-search]");
  const needle = (field?.value ?? "").trim();
  document.querySelectorAll<HTMLElement>(".na-logs p").forEach((node) => {
    const text = node.dataset.naText ?? node.textContent ?? "";
    node.dataset.naText = text;
    if (!needle) {
      node.textContent = text;
      return;
    }
    const index = text.toLowerCase().indexOf(needle.toLowerCase());
    if (index < 0) {
      node.textContent = text;
      return;
    }
    node.replaceChildren(
      document.createTextNode(text.slice(0, index)),
      Object.assign(document.createElement("mark"), { textContent: text.slice(index, index + needle.length) }),
      document.createTextNode(text.slice(index + needle.length))
    );
  });
}

function typingTarget(target: EventTarget | null) {
  return target instanceof HTMLElement && (target.closest("input, textarea, select, [contenteditable='true']") !== null);
}

function bindKeys() {
  if (keysBound) return;
  keysBound = true;
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && paletteOpen) {
      event.preventDefault();
      closePalette();
      return;
    }
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
      event.preventDefault();
      if (paletteOpen) closePalette();
      else openPalette();
      return;
    }
    if (event.key === "/" && !typingTarget(event.target) && !event.metaKey && !event.ctrlKey) {
      const search = document.querySelector<HTMLInputElement>(".na-search input, input[data-na-search]");
      if (search) {
        event.preventDefault();
        search.focus();
        search.select();
      }
    }
  });
}

function bindCopy() {
  if (copyBound) return;
  copyBound = true;
  document.addEventListener("click", async (event) => {
    const opener = (event.target as Element | null)?.closest("[data-na-open-palette]");
    if (opener) {
      openPalette();
      return;
    }
    const button = (event.target as Element | null)?.closest("button[data-na-copy]");
    if (!(button instanceof HTMLButtonElement)) return;
    const value = button.getAttribute("data-na-copy") ?? "";
    const ok = await copy(value);
    button.classList.toggle("is-copied", ok);
    window.setTimeout(() => button.classList.remove("is-copied"), 1200);
  });
}

async function copy(value: string) {
  if (!value) return false;
  try {
    await navigator.clipboard.writeText(value);
    return true;
  } catch {
    const field = document.createElement("textarea");
    field.value = value;
    field.setAttribute("readonly", "");
    field.style.position = "fixed";
    field.style.left = "-9999px";
    document.body.append(field);
    field.select();
    const ok = document.execCommand("copy");
    field.remove();
    return ok;
  }
}

function boot() {
  bindPalette();
  bindKeys();
  bindCopy();
  paintClocks();
  markLogs();
  if (!clockTimer) clockTimer = window.setInterval(paintClocks, 1000);
  if (!markTimer) markTimer = window.setInterval(markLogs, 400);
}

const api: DeskApi = {
  ask(message) {
    return window.confirm(message);
  },
  copy,
  prefs: {
    read(key) {
      try {
        return sessionStorage.getItem("nva-" + key);
      } catch {
        return null;
      }
    },
    write(key, value) {
      try {
        sessionStorage.setItem("nva-" + key, value);
      } catch {
        // Session storage can be blocked; the desk still works without remembered filters.
      }
    }
  },
  boot
};

window.noteValutAdmin = api;
if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", boot);
} else {
  boot();
}
