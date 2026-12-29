import { build } from "esbuild";
import { spawnSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, readdirSync, rmSync, statSync, utimesSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const force = process.argv.includes("--force");
const jsOnly = process.argv.includes("--js");

function mtime(path) {
  try {
    return statSync(path).mtimeMs;
  } catch {
    return 0;
  }
}

function newest(paths) {
  let latest = 0;
  for (const path of paths) {
    if (!existsSync(path)) continue;
    const stat = statSync(path);
    if (stat.isDirectory()) {
      for (const entry of readdirSync(path, { withFileTypes: true })) {
        latest = Math.max(latest, newest([join(path, entry.name)]));
      }
    } else {
      latest = Math.max(latest, stat.mtimeMs);
    }
  }
  return latest;
}

function stale(inputs, outputs) {
  if (force) return true;
  const outputTimes = outputs.map(mtime);
  if (outputTimes.some((time) => time === 0)) return true;
  return newest(inputs) > Math.min(...outputTimes);
}

function copyEmbedPdf() {
  const dist = join(root, "node_modules/@embedpdf/viewer/dist");
  const target = join(root, "wwwroot/build/embedpdf");
  const files = ["embedpdf.js", "embedpdf.wasm", "embedpdf-worker.js", "encoder-worker.js"];
  const inputs = [...files.map((file) => join(dist, file)), join(dist, "chunks")];
  const outputs = [...files.map((file) => join(target, file)), join(target, "chunks")];
  if (!stale(inputs, outputs)) return;
  mkdirSync(target, { recursive: true });
  for (const file of files) cpSync(join(dist, file), join(target, file));
  rmSync(join(target, "chunks"), { recursive: true, force: true });
  cpSync(join(dist, "chunks"), join(target, "chunks"), { recursive: true });
  console.log("copied embedpdf");
}

function buildIcons() {
  const stamp = join(root, "obj/icons-stamp");
  const outputs = [
    stamp,
    join(root, "Components/Shared/LucideIcons.cs"),
    join(root, "Components/Shared/PageIcons.cs"),
    join(root, "../NoteValut.Application/Validation/LucidePageIcons.cs"),
    join(root, "wwwroot/js/icons.ts"),
    join(root, "wwwroot/js/page-icon-data.ts"),
  ];
  const inputs = [join(root, "Scripts/build-icons.ts"), join(root, "node_modules/lucide/package.json")];
  if (!force && outputs.every((path) => existsSync(path)) && mtime(stamp) >= newest(inputs)) return;
  const result = spawnSync(process.execPath, [join(root, "Scripts/build-icons.ts")], { cwd: root, stdio: "inherit" });
  if (result.status !== 0) process.exit(result.status ?? 1);
  mkdirSync(join(root, "obj"), { recursive: true });
  writeFileSync(stamp, "");
}

async function bundle(entry, outfile, minify) {
  await build({
    entryPoints: [join(root, entry)],
    bundle: true,
    format: entry.endsWith("ReconnectModal.razor.ts") ? "esm" : "iife",
    outfile: join(root, outfile),
    minify,
    target: "es2020",
    logLevel: "warning",
  });
}

async function buildJs() {
  buildIcons();
  const jobs = [
    ["wwwroot/js/boot.ts", "wwwroot/build/boot.js", true],
    ["wwwroot/js/boot-ready.ts", "wwwroot/build/boot-ready.js", true],
    ["wwwroot/js/math.ts", "wwwroot/build/math.js", true],
    ["wwwroot/js/editor.ts", "wwwroot/build/editor.js", true],
    ["wwwroot/js/motion.ts", "wwwroot/build/motion.js", true],
    ["wwwroot/js/lottie.ts", "wwwroot/build/lottie.js", true],
    ["wwwroot/js/files.ts", "wwwroot/build/files.js", true],
    ["wwwroot/js/sheet.ts", "wwwroot/build/sheet.js", true],
    ["wwwroot/js/pdf-export.ts", "wwwroot/build/pdf-export.js", true],
    ["wwwroot/js/video-clip.ts", "wwwroot/build/video-clip.js", true],
    ["wwwroot/js/diagrams.ts", "wwwroot/build/diagrams.js", true],
    ["wwwroot/js/widgets.ts", "wwwroot/build/widgets.js", true],
    ["wwwroot/js/code-editor.ts", "wwwroot/build/code-editor.js", true],
    ["wwwroot/js/page-icon-picker.ts", "wwwroot/build/page-icons.js", true],
    ["wwwroot/js/table.ts", "wwwroot/build/table.js", true],
    ["wwwroot/js/toast.ts", "wwwroot/build/toast.js", true],
    ["wwwroot/js/notevalut.ts", "wwwroot/build/notevalut.js", true],
    ["wwwroot/js/alpine.ts", "wwwroot/build/alpine.js", true],
    ["wwwroot/js/tasks.ts", "wwwroot/build/tasks.js", true],
    ["wwwroot/js/folders.ts", "wwwroot/build/folders.js", true],
    ["wwwroot/js/nav.ts", "wwwroot/build/nav.js", true],
    ["wwwroot/js/template-builder.ts", "wwwroot/build/template-builder.js", true],
    ["wwwroot/js/calendar.ts", "wwwroot/build/calendar.js", true],
    ["wwwroot/js/graph.ts", "wwwroot/build/graph.js", true],
    ["wwwroot/js/icons.ts", "wwwroot/build/icons.js", true],
    ["Components/Layout/ReconnectModal.razor.ts", "Components/Layout/ReconnectModal.razor.js", true],
  ];
  const shared = [
    join(root, "wwwroot/js"),
    join(root, "package.json"),
    join(root, "package-lock.json"),
  ];
  await Promise.all(jobs.map(([entry, outfile, minify]) => {
    if (!stale([join(root, entry), ...shared], [join(root, outfile)])) return Promise.resolve();
    return bundle(entry, outfile, minify);
  }));
  console.log("frontend scripts ready");
}

function buildCss() {
  const inputs = [
    join(root, "Styles"),
    join(root, "Components"),
    join(root, "package.json"),
  ];
  const outputs = [join(root, "wwwroot/app.css"), join(root, "wwwroot/css/apple.css")];
  cpSync(join(root, "Styles/apple.css"), join(root, "wwwroot/css/apple.css"));
  if (!stale(inputs, [outputs[0]])) {
    const now = new Date();
    utimesSync(outputs[1], now, now);
    return;
  }
  const result = spawnSync("npx", ["@tailwindcss/cli", "-i", "./Styles/app.css", "-o", "./wwwroot/app.css"], {
    cwd: root,
    stdio: "inherit",
  });
  if (result.status !== 0) process.exit(result.status ?? 1);
  const now = new Date();
  utimesSync(outputs[0], now, now);
  utimesSync(outputs[1], now, now);
}

if (!jsOnly) copyEmbedPdf();
await buildJs();
if (!jsOnly) buildCss();
mkdirSync(join(root, "obj"), { recursive: true });
writeFileSync(join(root, "obj/frontend-stamp"), "");
