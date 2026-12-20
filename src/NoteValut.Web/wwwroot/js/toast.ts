import { animate } from "animejs";

type ToastKind = "success" | "error" | "info" | "warning";

type ToastAction = {
  label: string;
  run?: () => void;
};

type ToastOptions = {
  kind?: string;
  title?: string;
  message?: string;
  detail?: string;
  duration?: number;
  action?: ToastAction;
};

type ToastInput = string | ToastOptions;

type ToastSpec = {
  kind: ToastKind;
  title: string;
  message: string;
  detail: string;
  duration: number;
  action?: ToastAction;
};

type LifeMotion = {
  pause: () => void;
  play: () => void;
  cancel?: () => void;
};

type ActiveToast = {
  key: string;
  kind: ToastKind;
  title: string;
  message: string;
  detail: string;
  count: number;
  duration: number;
  remaining: number;
  started: number;
  timer: number;
  paused: boolean;
  node: HTMLElement;
  life: HTMLElement;
  countNode: HTMLElement;
  motion: LifeMotion | null;
};

const limit = 4;
const queue: ToastSpec[] = [];
const active: ActiveToast[] = [];

function reduced() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

function kindOf(value: string | undefined): ToastKind {
  if (value === "success" || value === "error" || value === "warning") return value;
  return "info";
}

function titleFor(kind: ToastKind) {
  if (kind === "success") return window.nvT?.("js.toastDone") || "Done";
  if (kind === "error") return window.nvT?.("js.toastFail") || "Could not finish";
  if (kind === "warning") return window.nvT?.("js.toastCheck") || "Check this";
  return window.nvT?.("js.toastNote") || "Note";
}

function iconFor(kind: ToastKind) {
  if (kind === "success") return "circle-check";
  if (kind === "error") return "circle-alert";
  if (kind === "warning") return "triangle-alert";
  return "info";
}

function durationFor(kind: ToastKind, duration?: number) {
  if (typeof duration === "number") return duration;
  if (kind === "error") return 5200;
  if (kind === "warning") return 4600;
  return 3400;
}

function host() {
  let node = document.querySelector(".nv-toast-host");
  if (node instanceof HTMLElement) return node;
  node = document.createElement("div");
  node.className = "nv-toast-host";
  node.setAttribute("aria-live", "polite");
  node.setAttribute("aria-relevant", "additions");
  node.setAttribute("aria-label", window.nvT?.("js.notifications") || "Notifications");
  document.body.append(node);
  return node;
}

function normalize(kindOrOptions: string | ToastInput, message?: string) {
  if (typeof kindOrOptions === "object" && kindOrOptions) {
    const kind = kindOf(kindOrOptions.kind);
    const text = String(kindOrOptions.message || kindOrOptions.title || "").trim();
    return {
      kind,
      title: String(kindOrOptions.title || titleFor(kind)).trim(),
      message: text,
      detail: String(kindOrOptions.detail || "").trim(),
      duration: durationFor(kind, kindOrOptions.duration),
      action: kindOrOptions.action
    } satisfies ToastSpec;
  }

  const kind = kindOf(typeof kindOrOptions === "string" ? kindOrOptions : "info");
  return {
    kind,
    title: titleFor(kind),
    message: String(message || "").trim(),
    detail: "",
    duration: durationFor(kind),
    action: undefined
  } satisfies ToastSpec;
}

function keyOf(spec: ToastSpec) {
  return `${spec.kind}:${spec.title}:${spec.message}:${spec.detail}`;
}

function paint(item: ActiveToast) {
  const copy = item.node.querySelector(".nv-toast-copy");
  if (copy) copy.textContent = item.message;
  item.countNode.hidden = item.count < 2;
  item.countNode.textContent = String(item.count);
  item.countNode.setAttribute("aria-label", window.nvT?.("js.times", item.count) || `${item.count} times`);
}

function stopLife(item: ActiveToast) {
  item.motion?.cancel?.();
  item.motion?.pause();
  item.motion = null;
}

function arm(item: ActiveToast) {
  window.clearTimeout(item.timer);
  item.started = Date.now();
  item.paused = false;
  item.node.classList.remove("is-paused");
  if (item.duration <= 0) {
    item.life.hidden = true;
    return;
  }
  item.timer = window.setTimeout(() => dismiss(item), item.remaining);
  if (reduced()) return;
  stopLife(item);
  item.motion = animate(item.life, {
    scaleX: [item.remaining / item.duration, 0],
    duration: item.remaining,
    ease: "linear"
  }) as unknown as LifeMotion;
}

function pause(item: ActiveToast) {
  if (item.paused || item.duration <= 0 || item.node.dataset.leaving === "1") return;
  item.paused = true;
  item.node.classList.add("is-paused");
  item.remaining = Math.max(0, item.remaining - (Date.now() - item.started));
  window.clearTimeout(item.timer);
  item.motion?.pause();
}

function resume(item: ActiveToast) {
  if (!item.paused) return;
  arm(item);
}

function dismiss(item: ActiveToast) {
  if (item.node.dataset.leaving === "1") return;
  item.node.dataset.leaving = "1";
  window.clearTimeout(item.timer);
  stopLife(item);
  const index = active.indexOf(item);
  if (index >= 0) active.splice(index, 1);

  let done = false;
  const finish = () => {
    if (done) return;
    done = true;
    item.node.remove();
    flush();
  };

  if (reduced() || document.hidden) {
    finish();
    return;
  }

  animate(item.node, {
    opacity: [1, 0],
    y: [0, 12],
    scale: [1, 0.98],
    duration: 220,
    ease: "inCubic",
    onComplete: finish
  });
  window.setTimeout(finish, 280);
}

function mount(spec: ToastSpec) {
  const node = document.createElement("article");
  node.className = `nv-toast nv-toast-${spec.kind}`;
  node.setAttribute("role", spec.kind === "error" ? "alert" : "status");
  node.tabIndex = 0;

  const mark = document.createElement("span");
  mark.className = "nv-toast-mark";
  mark.setAttribute("aria-hidden", "true");
  mark.innerHTML = window.noteValutIcons?.svg(iconFor(spec.kind)) || "";

  const body = document.createElement("div");
  body.className = "nv-toast-body";
  const kicker = document.createElement("span");
  kicker.className = "nv-toast-kicker";
  kicker.textContent = spec.title;
  const copy = document.createElement("p");
  copy.className = "nv-toast-copy";
  copy.textContent = spec.message;
  body.append(kicker, copy);
  if (spec.detail) {
    const detail = document.createElement("p");
    detail.className = "nv-toast-detail";
    detail.textContent = spec.detail;
    body.append(detail);
  }

  const countNode = document.createElement("span");
  countNode.className = "nv-toast-count";
  countNode.hidden = true;

  const close = document.createElement("button");
  close.type = "button";
  close.className = "nv-toast-close";
  close.setAttribute("aria-label", window.nvT?.("js.dismiss") || "Dismiss");
  close.innerHTML = window.noteValutIcons?.svg("x") || "×";

  const life = document.createElement("i");
  life.className = "nv-toast-life";
  life.setAttribute("aria-hidden", "true");
  life.hidden = spec.duration <= 0;

  node.append(mark, body, countNode, close);
  node.append(life);

  const item: ActiveToast = {
    key: keyOf(spec),
    kind: spec.kind,
    title: spec.title,
    message: spec.message,
    detail: spec.detail,
    count: 1,
    duration: spec.duration,
    remaining: spec.duration,
    started: Date.now(),
    timer: 0,
    paused: false,
    node,
    life,
    countNode,
    motion: null
  };

  if (spec.action?.label) {
    const action = document.createElement("button");
    action.type = "button";
    action.className = "nv-toast-action";
    action.textContent = spec.action.label;
    action.addEventListener("click", () => {
      spec.action?.run?.();
      dismiss(item);
    });
    node.insertBefore(action, life);
  }

  close.addEventListener("click", () => dismiss(item));
  node.addEventListener("mouseenter", () => pause(item));
  node.addEventListener("mouseleave", () => resume(item));
  node.addEventListener("focusin", () => pause(item));
  node.addEventListener("focusout", (event) => {
    if (!node.contains(event.relatedTarget as Node | null)) resume(item);
  });
  node.addEventListener("keydown", (event) => {
    if (event.key === "Escape") {
      event.preventDefault();
      dismiss(item);
    }
  });

  const hostNode = host();
  hostNode.setAttribute("aria-live", spec.kind === "error" ? "assertive" : "polite");
  hostNode.append(node);
  active.push(item);
  paint(item);

  if (reduced() || document.hidden) {
    node.style.opacity = "1";
  } else {
    animate(node, {
      opacity: [0, 1],
      y: [16, 0],
      scale: [0.98, 1],
      duration: 280,
      ease: "outCubic"
    });
    window.setTimeout(() => {
      if (node.dataset.leaving === "1") return;
      node.style.opacity = "1";
    }, 320);
  }
  arm(item);
}

function flush() {
  while (active.length < limit && queue.length) {
    const next = queue.shift();
    if (next) mount(next);
  }
}

function bump(item: ActiveToast) {
  item.count += 1;
  item.remaining = item.duration;
  paint(item);
  arm(item);
  if (item.node.matches(":hover") || item.node.contains(document.activeElement)) pause(item);
}

function show(kindOrOptions: string | ToastInput, message?: string) {
  const spec = normalize(kindOrOptions, message);
  if (!spec.message) return;
  const key = keyOf(spec);

  const existing = active.find((item) => item.key === key && item.node.dataset.leaving !== "1");
  if (existing) {
    bump(existing);
    return;
  }

  const queued = queue.find((item) => keyOf(item) === key);
  if (queued) return;

  if (active.length >= limit) {
    queue.push(spec);
    return;
  }

  mount(spec);
}

function emit(kind: ToastKind, message: string | ToastOptions) {
  if (typeof message === "object" && message) {
    show({ ...message, kind });
    return;
  }
  show(kind, message);
}

window.noteValutToast = {
  show,
  success(message) { emit("success", message); },
  error(message) { emit("error", message); },
  info(message) { emit("info", message); },
  warning(message) { emit("warning", message); },
  dismiss() {
    [...active].forEach((item) => dismiss(item));
    queue.length = 0;
  }
};
