import { icons } from "lucide";
import { mkdirSync, writeFileSync } from "node:fs";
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
  "search",
  "plus",
  "house",
  "sun",
  "moon",
  "clock",
  "calendar",
  "calendar-days",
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
  "code",
  "table",
  "minus",
  "paperclip",
  "trash-2",
  "pin"
];

function pascal(name) {
  return name.split("-").map((part) => part.charAt(0).toUpperCase() + part.slice(1)).join("");
}

function escapeAttr(value) {
  return String(value).replaceAll("&", "&amp;").replaceAll('"', "&quot;").replaceAll("<", "&lt;");
}

function renderNode(node) {
  const [tag, attrs = {}, children = []] = node;
  const rendered = Object.entries(attrs)
    .filter(([key]) => key !== "key")
    .map(([key, value]) => `${key}="${escapeAttr(value)}"`)
    .join(" ");
  const open = rendered ? `<${tag} ${rendered}` : `<${tag}`;
  if (!children.length) return `${open}/>`;
  return `${open}>${children.map(renderNode).join("")}</${tag}>`;
}

function inner(name) {
  const node = icons[pascal(name)];
  if (!node) throw new Error(`Lucide icon missing: ${name}`);
  return node.map(renderNode).join("");
}

const markup = Object.fromEntries(names.map((name) => [name, inner(name)]));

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

const js = `(() => {
  const icons = ${JSON.stringify(markup)};
  function svg(name, className) {
    const inner = icons[name] || icons.file;
    const cls = className ? \` class="\${className}"\` : "";
    return \`<svg\${cls} xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">\${inner}</svg>\`;
  }
  window.noteValutIcons = { svg };
})();
`;

mkdirSync(join(root, "Components/Shared"), { recursive: true });
mkdirSync(join(root, "wwwroot/js"), { recursive: true });
writeFileSync(join(root, "Components/Shared/LucideIcons.cs"), csharp);
writeFileSync(join(root, "wwwroot/js/icons.js"), js);
console.log(`wrote ${names.length} lucide icons`);
