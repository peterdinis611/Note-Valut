import Alpine from "@alpinejs/csp";

type PaletteStore = {
  open: boolean;
  show(): void;
  close(): void;
};

const palette: PaletteStore = {
  open: false,
  show() {
    this.open = true;
  },
  close() {
    this.open = false;
  }
};

window.Alpine = Alpine;
Alpine.store("naPalette", palette);

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", () => Alpine.start(), { once: true });
} else {
  Alpine.start();
}
