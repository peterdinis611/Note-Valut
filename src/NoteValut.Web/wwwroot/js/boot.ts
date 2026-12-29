type ThemePaint = {
  accent: string;
  bg: string;
  text: string;
  side: string;
};

const hex = /^#[0-9a-fA-F]{6}$/;

function rgb(value: string) {
  return [parseInt(value.slice(1, 3), 16), parseInt(value.slice(3, 5), 16), parseInt(value.slice(5, 7), 16)] as const;
}

function mix(a: string, b: string, amount: number) {
  const left = rgb(a);
  const right = rgb(b);
  return "#" + left.map((channel, index) => {
    const next = Math.round(channel + (right[index] - channel) * amount);
    return next.toString(16).padStart(2, "0");
  }).join("");
}

function paintCustom(theme: ThemePaint) {
  const root = document.documentElement;
  const dark = (rgb(theme.bg)[0] * 299 + rgb(theme.bg)[1] * 587 + rgb(theme.bg)[2] * 114) / 1000 < 140;
  const line = rgb(theme.text);
  root.classList.toggle("dark", dark);
  root.style.colorScheme = dark ? "dark" : "light";
  root.style.setProperty("--bg", theme.bg);
  root.style.setProperty("--bg-side", theme.side);
  root.style.setProperty("--bg-elev", theme.bg);
  root.style.setProperty("--bg-soft", mix(theme.bg, theme.text, 0.08));
  root.style.setProperty("--bg-hover", mix(theme.bg, theme.text, 0.08));
  root.style.setProperty("--bg-active", mix(theme.bg, theme.text, 0.12));
  root.style.setProperty("--text", theme.text);
  root.style.setProperty("--mute", mix(theme.text, theme.bg, 0.38));
  root.style.setProperty("--faint", mix(theme.text, theme.bg, 0.55));
  root.style.setProperty("--line", "rgba(" + line[0] + ", " + line[1] + ", " + line[2] + ", 0.16)");
  root.style.setProperty("--accent", theme.accent);
  root.style.setProperty("--nv-brand", theme.accent);
  root.style.setProperty("--accent-soft", "rgba(" + rgb(theme.accent).join(", ") + ", 0.16)");
  root.style.setProperty("--ink", theme.text);
  root.style.setProperty("--work", theme.accent);
}

function cleanFont(value: string | null) {
  const name = String(value || "").trim().replace(/\s+/g, " ");
  if (!/^[A-Za-z0-9](?:[A-Za-z0-9 .'-]{0,78}[A-Za-z0-9])?$/.test(name)) return "";
  return name;
}

function loadFont(family: string) {
  if (!family) return;
  const id = "nv-font-" + family.toLowerCase().replace(/[^a-z0-9]+/g, "-");
  if (document.getElementById(id)) return;
  const link = document.createElement("link");
  link.id = id;
  link.rel = "stylesheet";
  link.href = "https://fonts.googleapis.com/css2?family=" + encodeURIComponent(family).replace(/%20/g, "+") + "&display=swap";
  document.head.appendChild(link);
}

document.addEventListener("click", (event) => {
  if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
  const target = event.target;
  if (!(target instanceof Element)) return;
  const link = target.closest("a[href]");
  if (!link) return;
  const href = link.getAttribute("href") || "";
  if (!href.startsWith("/locale/") && !href.startsWith("/account/entra")) return;
  event.preventDefault();
  event.stopImmediatePropagation();
  location.assign((link as HTMLAnchorElement).href);
}, true);

const sync = document.cookie.match(/(?:^|; )nv-lang-sync=([^;]+)/);
if (sync) {
  localStorage.setItem("nv-lang", decodeURIComponent(sync[1]));
  document.cookie = "nv-lang-sync=;path=/;max-age=0;samesite=lax";
}

const stored = localStorage.getItem("nv-theme");
let custom: ThemePaint | null = null;
if (stored === "custom") {
  try {
    custom = JSON.parse(localStorage.getItem("nv-theme-custom") || "null") as ThemePaint | null;
  } catch {
    custom = null;
  }
}
if (custom && hex.test(custom.accent) && hex.test(custom.bg) && hex.test(custom.text) && hex.test(custom.side)) {
  paintCustom(custom);
} else {
  const dark = stored ? stored === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches;
  document.documentElement.classList.toggle("dark", dark);
  document.documentElement.style.colorScheme = dark ? "dark" : "light";
}

const fontUi = cleanFont(localStorage.getItem("nv-font-ui"));
const fontDisplay = cleanFont(localStorage.getItem("nv-font-display"));
if (fontUi) {
  loadFont(fontUi);
  document.documentElement.style.setProperty("--nv-font-ui", '"' + fontUi + '", -apple-system, BlinkMacSystemFont, "SF Pro Text", sans-serif');
}
if (fontDisplay) {
  loadFont(fontDisplay);
  document.documentElement.style.setProperty("--nv-font-display", '"' + fontDisplay + '", -apple-system, BlinkMacSystemFont, "SF Pro Display", sans-serif');
}

document.documentElement.classList.toggle("nv-side-pre", localStorage.getItem("nv-side") === "collapsed");
const navDefaults = ["dashboard", "inbox", "tickets", "calendar", "notes", "graph", "databases", "templates", "tasks", "events", "trips", "diagrams", "widgets", "settings", "logs", "trash"];
const navOrder: string[] = [];
try {
  const storedNav = JSON.parse(localStorage.getItem("nv-nav-order") || "null") as unknown;
  if (Array.isArray(storedNav)) {
    storedNav.forEach((id) => {
      if (typeof id === "string" && navDefaults.includes(id) && !navOrder.includes(id)) navOrder.push(id);
    });
  }
} catch {
  navOrder.length = 0;
}
navDefaults.forEach((id) => {
  if (!navOrder.includes(id)) navOrder.push(id);
});
navOrder.forEach((id, index) => {
  document.documentElement.style.setProperty("--nv-nav-" + id, String(index));
});

document.documentElement.classList.add("nv-booting");
const lang = localStorage.getItem("nv-lang");
if ((lang === "sk" || lang === "en") && lang !== document.documentElement.lang) {
  document.cookie = "nv-lang=" + lang + ";path=/;max-age=31536000;samesite=lax";
  location.reload();
}
if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
  document.documentElement.classList.add("nv-anime");
  window.setTimeout(() => {
    const motion = (window as Window & { noteValutMotion?: { ready?: boolean } }).noteValutMotion;
    if (!motion?.ready) {
      document.documentElement.classList.remove("nv-anime");
    }
  }, 2500);
}
window.setTimeout(() => {
  document.documentElement.classList.remove("nv-booting");
}, 8000);
