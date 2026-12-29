import Alpine from "@alpinejs/csp";

type ThemeToggle = {
  toggle(): void;
};

type NoteValutAlpine = {
  scan(root?: ParentNode): void;
};

function themeToggle(): ThemeToggle {
  return {
    toggle() {
      window.noteValut?.toggleTheme();
    }
  };
}

function scan(root: ParentNode = document) {
  const scope = root instanceof Document ? document.body : root;
  if (!(scope instanceof HTMLElement) && !(scope instanceof DocumentFragment)) return;
  const host = scope instanceof HTMLElement ? scope : document.body;
  if (host.hasAttribute("x-data") || host.querySelector("[x-data]")) {
    Alpine.initTree(host);
  }
}

const api: NoteValutAlpine = { scan };

window.Alpine = Alpine;
window.noteValutAlpine = api;

Alpine.data("nvTheme", themeToggle);

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", () => Alpine.start(), { once: true });
} else {
  Alpine.start();
}
