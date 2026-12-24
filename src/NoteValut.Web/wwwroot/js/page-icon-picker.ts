import { Debouncer } from "@tanstack/pacer";
import { pageIconMarkup, pageIconNames } from "./page-icon-data";

type PickerOptions = {
  selected?: string | null;
  search: string;
  none: string;
  empty: string;
  count: string;
};

function svg(name: string) {
  const inner = pageIconMarkup[name] || "";
  return `<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">${inner}</svg>`;
}

function label(template: string, value: number) {
  return template.replace("{0}", String(value));
}

function paint(host: HTMLElement, query: string) {
  const grid = host.querySelector<HTMLElement>("[data-page-icon-grid]");
  const count = host.querySelector<HTMLElement>("[data-page-icon-count]");
  const empty = host.querySelector<HTMLElement>("[data-page-icon-empty]");
  if (!grid || !count || !empty) return;

  const selected = host.dataset.selected || "";
  const needle = query.trim().toLowerCase();
  const names = needle ? pageIconNames.filter((name) => name.includes(needle)) : pageIconNames;
  count.textContent = label(host.dataset.count || "{0}", names.length);
  empty.hidden = names.length > 0;
  grid.replaceChildren();

  for (const name of names) {
    const button = document.createElement("button");
    button.type = "button";
    button.title = name;
    button.setAttribute("aria-label", name);
    button.dataset.pageIcon = name;
    if (selected === `icon:${name}`) button.classList.add("on");
    button.innerHTML = svg(name);
    grid.append(button);
  }
}

function mount(host: HTMLElement, options: PickerOptions, dotnet: DotNetRef) {
  host.dataset.selected = options.selected || "";
  host.dataset.count = options.count;

  if (!host.querySelector("[data-page-icon-grid]")) {
    host.innerHTML = `
      <label class="nv-page-icon-search">
        <span class="nv-sr"></span>
        <input class="nv-input" maxlength="48" />
      </label>
      <div class="nv-page-icon-meta">
        <p data-page-icon-count></p>
        <button type="button" class="nv-ghost" data-page-icon-none></button>
      </div>
      <div class="nv-page-icons" data-page-icon-grid></div>
      <p class="nv-page-icon-empty" data-page-icon-empty hidden></p>`;

    const input = host.querySelector("input");
    const none = host.querySelector<HTMLButtonElement>("[data-page-icon-none]");
    const grid = host.querySelector<HTMLElement>("[data-page-icon-grid]");
    const filterSoon = new Debouncer((value: string) => paint(host, value), { wait: 120 });
    input?.addEventListener("input", () => filterSoon.maybeExecute(input.value));
    none?.addEventListener("click", () => {
      void dotnet.invokeMethodAsync("ClearPageIcon");
    });
    grid?.addEventListener("click", (event) => {
      const button = (event.target as Element | null)?.closest<HTMLButtonElement>("[data-page-icon]");
      const name = button?.dataset.pageIcon;
      if (!name) return;
      void dotnet.invokeMethodAsync("PickPageIcon", name);
    });
  }

  const input = host.querySelector("input");
  const searchLabel = host.querySelector(".nv-sr");
  const none = host.querySelector("[data-page-icon-none]");
  const empty = host.querySelector("[data-page-icon-empty]");
  if (input) {
    input.placeholder = options.search;
    input.setAttribute("aria-label", options.search);
  }
  if (searchLabel) searchLabel.textContent = options.search;
  if (none) none.textContent = options.none;
  if (empty) empty.textContent = options.empty;
  paint(host, input?.value || "");
}

window.noteValutPageIcons = { mount };
