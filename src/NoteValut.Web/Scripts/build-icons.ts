import { icons, type IconNode, type SVGProps } from "lucide";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");

const names = [
  "menu",
  "vault",
  "panel-left-close",
  "panel-left-open",
  "chevron-down",
  "chevron-left",
  "chevron-right",
  "chevron-up",
  "search",
  "plus",
  "house",
  "sun",
  "moon",
  "clock",
  "calendar",
  "calendar-days",
  "plane",
  "map-pin",
  "luggage",
  "file-text",
  "square-check",
  "folder",
  "tag",
  "log-out",
  "grip-vertical",
  "image",
  "file",
  "file-spreadsheet",
  "file-code",
  "download",
  "x",
  "zoom-in",
  "zoom-out",
  "undo-2",
  "redo-2",
  "bold",
  "italic",
  "underline",
  "strikethrough",
  "highlighter",
  "palette",
  "link",
  "list",
  "list-ordered",
  "list-todo",
  "quote",
  "ellipsis",
  "heading-1",
  "heading-2",
  "heading-3",
  "align-left",
  "align-center",
  "align-right",
  "align-justify",
  "indent-increase",
  "indent-decrease",
  "pilcrow",
  "code",
  "square-code",
  "subscript",
  "superscript",
  "eraser",
  "table",
  "minus",
  "paperclip",
  "upload",
  "scissors",
  "circle-check",
  "circle-alert",
  "info",
  "triangle-alert",
  "trash-2",
  "pin",
  "bell",
  "rotate-ccw",
  "settings",
  "plug",
  "play",
  "pause",
  "volume-2",
  "volume-x",
  "rewind",
  "fast-forward",
  "skip-back",
  "skip-forward",
  "repeat",
  "maximize",
  "minimize",
  "rotate-cw",
  "film",
  "scroll-text",
  "workflow",
  "newspaper",
  "message-circle",
  "sparkles",
  "pencil",
  "mouse-pointer-2",
  "calculator",
  "layout-template",
  "copy-plus",
  "copy",
  "database",
  "inbox",
  "life-buoy",
  "gantt-chart",
  "layout-grid",
  "images",
  "history",
  "megaphone",
  "chevrons-down-up",
  "list-tree",
  "smile",
  "link-2",
  "share-2",
  "file-down",
  "unlink",
  "arrow-up-right",
  "book",
  "bookmark",
  "columns-2",
  "columns-3",
  "lock",
  "lock-open",
  "message-square",
  "refresh-cw",
  "briefcase",
  "camera",
  "coffee",
  "compass",
  "feather",
  "flag",
  "flame",
  "gift",
  "globe",
  "heart",
  "key-round",
  "leaf",
  "lightbulb",
  "map",
  "mountain",
  "music",
  "notebook-pen",
  "star",
  "target",
  "tent",
  "users",
  "utensils",
  "wallet",
  "wrench",
  "zap"
];

type LucideNode = [string, SVGProps?, LucideNode[]?];

function pascal(name: string) {
  return name.split("-").map((part) => part.charAt(0).toUpperCase() + part.slice(1)).join("");
}

function escapeAttr(value: string | number) {
  return String(value).replaceAll("&", "&amp;").replaceAll('"', "&quot;").replaceAll("<", "&lt;");
}

function renderNode(node: LucideNode): string {
  const [tag, attrs = {}, children = []] = node;
  const rendered = Object.entries(attrs)
    .filter(([key]) => key !== "key")
    .map(([key, value]) => `${key}="${escapeAttr(value ?? "")}"`)
    .join(" ");
  const open = rendered ? `<${tag} ${rendered}` : `<${tag}`;
  if (!children.length) return `${open}/>`;
  return `${open}>${children.map(renderNode).join("")}</${tag}>`;
}

function inner(name: string) {
  const node = (icons as Record<string, IconNode | undefined>)[pascal(name)];
  if (!node) throw new Error(`Lucide icon missing: ${name}`);
  return (node as unknown as LucideNode[]).map(renderNode).join("");
}

function kebab(name: string) {
  return name
    .replace(/([a-z0-9])([A-Z])/g, "$1-$2")
    .replace(/([A-Z]+)([A-Z][a-z])/g, "$1-$2")
    .replace(/([a-zA-Z])([0-9])/g, "$1-$2")
    .toLowerCase();
}

const markup = Object.fromEntries(names.map((name) => [name, inner(name)]));

const pageCatalog = new Map<string, string>();
for (const key of Object.keys(icons).sort()) {
  const name = kebab(key);
  if (pageCatalog.has(name)) continue;
  const node = (icons as Record<string, IconNode | undefined>)[key];
  if (!node) continue;
  pageCatalog.set(name, (node as unknown as LucideNode[]).map(renderNode).join(""));
}

const featured = [
  "book", "bookmark", "briefcase", "camera", "coffee", "compass", "database",
  "feather", "flag", "flame", "folder", "gift", "globe", "heart", "house",
  "image", "key-round", "leaf", "lightbulb", "luggage", "map", "map-pin",
  "mountain", "music", "newspaper", "notebook-pen", "palette", "pencil",
  "pin", "plane", "sparkles", "star", "tag", "target", "tent", "users",
  "utensils", "wallet", "wrench", "zap"
];
for (const name of featured) {
  if (!pageCatalog.has(name)) throw new Error(`Featured Lucide icon missing: ${name}`);
}

const pageNames = [...featured, ...[...pageCatalog.keys()].filter((name) => !featured.includes(name)).sort()];

const csharp = `// Generated from the lucide package. Do not edit by hand.
namespace NoteValut.Web.Components.Shared;

internal static class LucideIcons
{
    private static readonly Dictionary<string, string> MarkupByName = new(StringComparer.Ordinal)
    {
${names.map((name) => `        ["${name}"] = """${markup[name]}""",`).join("\n")}
    };

    public static string Markup(string name) =>
        MarkupByName.TryGetValue(name, out var markup) ? markup : MarkupByName["file"];
}
`;

const ts = `const icons: Record<string, string> = ${JSON.stringify(markup)};

function svg(name: string, className?: string) {
  const inner = icons[name] || icons.file;
  const cls = className ? \` class="\${className}"\` : "";
  return \`<svg\${cls} xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">\${inner}</svg>\`;
}

window.noteValutIcons = { svg };
`;

const pageCsharp = `// Generated from the lucide package. Do not edit by hand.
namespace NoteValut.Web.Components.Shared;

internal static class PageIcons
{
    private static readonly Dictionary<string, string> MarkupByName = new(StringComparer.Ordinal)
    {
${pageNames.map((name) => `        ["${name}"] = """${pageCatalog.get(name)}""",`).join("\n")}
    };

    public static bool TryMarkup(string name, out string markup) =>
        MarkupByName.TryGetValue(name, out markup!);
}
`;

const pageNamesCsharp = `// Generated from the lucide package. Do not edit by hand.
namespace NoteValut.Application.Validation;

public static class LucidePageIcons
{
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
${pageNames.map((name) => `        "${name}",`).join("\n")}
    };

    public static int Count => Names.Count;

    public static bool Contains(string name) => Names.Contains(name);
}
`;

const pageData = `export const pageIconNames = ${JSON.stringify(pageNames)};
export const pageIconMarkup: Record<string, string> = ${JSON.stringify(Object.fromEntries(pageNames.map((name) => [name, pageCatalog.get(name)])))};
`;

mkdirSync(join(root, "Components/Shared"), { recursive: true });
mkdirSync(join(root, "wwwroot/js"), { recursive: true });
mkdirSync(join(root, "../NoteValut.Application/Validation"), { recursive: true });
function writeIfChanged(path: string, contents: string) {
  try {
    if (readFileSync(path, "utf8") === contents) return false;
  } catch {
  }
  writeFileSync(path, contents);
  return true;
}

const changed = [
  writeIfChanged(join(root, "Components/Shared/LucideIcons.cs"), csharp),
  writeIfChanged(join(root, "Components/Shared/PageIcons.cs"), pageCsharp),
  writeIfChanged(join(root, "../NoteValut.Application/Validation/LucidePageIcons.cs"), pageNamesCsharp),
  writeIfChanged(join(root, "wwwroot/js/icons.ts"), ts),
  writeIfChanged(join(root, "wwwroot/js/page-icon-data.ts"), pageData),
].filter(Boolean).length;
console.log(`wrote ${names.length} lucide icons and ${pageNames.length} page icons${changed ? "" : " (unchanged)"}`);
