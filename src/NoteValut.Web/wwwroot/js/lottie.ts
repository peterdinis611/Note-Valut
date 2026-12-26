import lottie, { type AnimationItem } from "lottie-web/build/player/lottie_light";

const players = new Map<HTMLElement, AnimationItem>();
let scanning = false;

function reduced() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

function hostRoot(host: HTMLElement) {
  return host.closest(".nv-blank-mark, .nv-reload-mark, .nv-motion-art");
}

function destroy(host: HTMLElement) {
  const player = players.get(host);
  if (player) {
    player.destroy();
    players.delete(host);
  }
  host.classList.remove("is-live");
  hostRoot(host)?.classList.remove("is-live");
}

function mount(host: HTMLElement) {
  const name = host.dataset.lottie;
  if (!name) return;

  if (reduced()) {
    if (host.dataset.lottieReady === name && host.classList.contains("is-still")) return;
    destroy(host);
    host.replaceChildren();
    host.dataset.lottieReady = name;
    host.dataset.lottieLoading = "0";
    host.classList.add("is-still");
    hostRoot(host)?.classList.add("is-still");
    return;
  }

  const same = host.dataset.lottieReady === name;
  if (same && players.has(host) && (host.dataset.lottieLoading === "1" || host.querySelector("svg"))) {
    return;
  }

  destroy(host);
  host.replaceChildren();
  host.classList.remove("is-still");
  hostRoot(host)?.classList.remove("is-still");
  host.dataset.lottieReady = name;
  host.dataset.lottieLoading = "1";
  const gen = String(Number(host.dataset.lottieGen || "0") + 1);
  host.dataset.lottieGen = gen;

  const player = lottie.loadAnimation({
    container: host,
    renderer: "svg",
    loop: host.dataset.loop !== "false",
    autoplay: true,
    path: `/lottie/${name}.json?v=8`
  });
  players.set(host, player);
  player.addEventListener("DOMLoaded", () => {
    if (host.dataset.lottieGen !== gen) {
      player.destroy();
      return;
    }
    host.dataset.lottieLoading = "0";
    host.classList.add("is-live");
    hostRoot(host)?.classList.add("is-live");
    document.documentElement.classList.add("nv-lottie-ready");
    player.play();
  });
  player.addEventListener("data_failed", () => {
    if (host.dataset.lottieGen !== gen) return;
    destroy(host);
    host.dataset.lottieLoading = "0";
    host.classList.add("is-still");
    hostRoot(host)?.classList.add("is-still");
  });
}

function scan() {
  scanning = false;
  for (const [host] of players) {
    if (!host.isConnected) destroy(host);
  }
  document.querySelectorAll<HTMLElement>("[data-lottie]").forEach((host) => {
    if (!host.isConnected) return;
    mount(host);
  });
}

function schedule() {
  if (scanning) return;
  scanning = true;
  requestAnimationFrame(scan);
}

function start() {
  scan();
  const observer = new MutationObserver(schedule);
  observer.observe(document.documentElement, { childList: true, subtree: true });
}

window.noteValutLottie = { scan };

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", start, { once: true });
} else {
  start();
}
