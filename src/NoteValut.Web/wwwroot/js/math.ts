import { create, all } from "mathjs";

export type MathEvalOk = { ok: true; value: string; raw: unknown };
export type MathEvalErr = { ok: false; error: string };
export type MathEvalResult = MathEvalOk | MathEvalErr;

const math = create(all, {
  number: "number",
  precision: 64
});

math.import(
  {
    import: () => {
      throw new Error("import is disabled");
    },
    createUnit: () => {
      throw new Error("createUnit is disabled");
    }
  },
  { override: true }
);

function looksUnsafe(source: string) {
  return /(?:^|[^a-zA-Z0-9_])(?:import|createUnit|evaluate|parse|simplify|resolve|compile|parser)\s*\(/i.test(source)
    || /constructor\s*\(|Function\s*\(|__proto__|prototype\s*\[/.test(source);
}

function formatValue(value: unknown) {
  if (value === null || value === undefined) return "null";
  if (typeof value === "string") return value;
  if (typeof value === "boolean") return value ? "true" : "false";
  if (typeof value === "bigint") return value.toString();
  if (typeof value === "number") {
    if (!Number.isFinite(value)) return String(value);
    return math.format(value, { precision: 14 });
  }
  return math.format(value as never, { precision: 14 });
}

export function evaluateExpression(source: string): MathEvalResult {
  const expr = source.replace(/^=\s*/, "").trim();
  if (!expr) {
    return { ok: false, error: "empty" };
  }
  if (expr.length > 500) {
    return { ok: false, error: "long" };
  }
  if (looksUnsafe(expr)) {
    return { ok: false, error: "unsafe" };
  }

  try {
    const raw = math.evaluate(expr, {});
    if (typeof raw === "function") {
      return { ok: false, error: "function" };
    }
    return { ok: true, value: formatValue(raw), raw };
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return { ok: false, error: message || "failed" };
  }
}

window.noteValutMath = {
  evaluate: evaluateExpression
};
