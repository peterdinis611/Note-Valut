import { animate } from "animejs";
import Toastify from "toastify-js";

type Life = {
  pause: () => void;
  play: () => void;
};

function reduced() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

function dress(toast: HTMLElement, message: string) {
  const mark = document.createElement("span");
  mark.className = "nv-toast-mark";
  mark.setAttribute("aria-hidden", "true");

  const copy = document.createElement("span");
  copy.className = "nv-toast-copy";
  copy.textContent = message;

  const life = document.createElement("i");
  life.className = "nv-toast-life";
  life.setAttribute("aria-hidden", "true");

  const close = toast.querySelector(".toast-close");
  toast.replaceChildren(mark, copy);
  if (close) toast.append(close);
  toast.append(life);
  return { mark, copy, close, life };
}

function enter(toast: HTMLElement, mark: HTMLElement, copy: HTMLElement, close: Element | null) {
  toast.style.opacity = "0";
  animate(toast, {
    opacity: [0, 1],
    x: [-16, -16],
    y: [28, -16],
    scale: [0.92, 1],
    duration: 620,
    ease: "outBack(1.35)"
  });
  animate(mark, {
    scale: [0.2, 1.35, 1],
    opacity: [0, 1],
    duration: 520,
    delay: 80,
    ease: "outBack(1.8)"
  });
  animate(copy, {
    opacity: [0, 1],
    x: [10, 0],
    duration: 420,
    delay: 90,
    ease: "outCubic"
  });
  if (close) {
    animate(close, {
      opacity: [0, 1],
      scale: [0.6, 1],
      duration: 280,
      delay: 180,
      ease: "outCubic"
    });
  }
}

function leave(toast: HTMLElement) {
  if (toast.dataset.leaving === "1") return;
  toast.dataset.leaving = "1";
  animate(toast, {
    opacity: [1, 0],
    y: [-16, 14],
    scale: [1, 0.96],
    duration: 280,
    ease: "inCubic"
  });
}

function watchLife(toast: HTMLElement, life: HTMLElement, duration: number): Life {
  const motion = animate(life, {
    scaleX: [1, 0],
    duration,
    ease: "linear"
  });

  const pause = () => motion.pause();
  const play = () => motion.play();
  toast.addEventListener("mouseenter", pause);
  toast.addEventListener("mouseleave", play);
  toast.addEventListener("focusin", pause);
  toast.addEventListener("focusout", play);
  return { pause, play };
}

function show(kind: string, message: string) {
  const text = String(message || "").trim();
  if (!text) return;

  const duration = kind === "error" ? 4200 : 2800;
  const toast = Toastify({
    text,
    duration,
    gravity: "bottom",
    position: "right",
    close: true,
    stopOnFocus: true,
    escapeMarkup: true,
    ariaLive: kind === "error" ? "assertive" : "polite",
    className: "nv-toast nv-toast-" + (kind || "info"),
    style: { background: "var(--bg-elev)", color: "var(--text)" },
    offset: { x: 16, y: 16 }
  });

  toast.showToast();
  const el = toast.toastElement;
  if (!(el instanceof HTMLElement)) return;

  const parts = dress(el, text);
  if (reduced()) {
    el.style.opacity = "1";
    el.style.transform = "translate(-16px, -16px)";
    return;
  }

  enter(el, parts.mark, parts.copy, parts.close);
  if (duration > 0) watchLife(el, parts.life, duration);

  const observer = new MutationObserver(() => {
    if (!el.classList.contains("on")) {
      leave(el);
      observer.disconnect();
    }
  });
  observer.observe(el, { attributes: true, attributeFilter: ["class"] });
}

window.noteValutToast = {
  show,
  success(message) { show("success", message); },
  error(message) { show("error", message); },
  info(message) { show("info", message); }
};
