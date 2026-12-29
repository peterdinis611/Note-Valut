(() => {
  type Vault = Record<string, unknown>;
  type Theme = { text: string; mute: string; line: string; bg: string; scheme: string };

  let listening = false;

  function theme(): Theme {
    const style = getComputedStyle(document.documentElement);
    return {
      text: style.getPropertyValue("--text").trim() || "#e3e2e0",
      mute: style.getPropertyValue("--mute").trim() || "#9b9a97",
      line: style.getPropertyValue("--line").trim() || "rgba(255,255,255,0.13)",
      bg: style.getPropertyValue("--bg-side").trim() || style.getPropertyValue("--bg").trim() || "transparent",
      scheme: document.documentElement.classList.contains("dark") ? "dark" : "light"
    };
  }

  function scriptJson(value: string) {
    return JSON.stringify(value).replace(/</g, "\\u003c");
  }

  function frameDoc(source: string) {
    const boot = `
      const SOURCE = ${scriptJson(source)};
      function paint(theme) {
        const root = document.documentElement;
        root.style.setProperty("--text", theme.text);
        root.style.setProperty("--mute", theme.mute);
        root.style.setProperty("--line", theme.line);
        root.style.colorScheme = theme.scheme || "dark";
        document.documentElement.style.background = "transparent";
        document.body.style.background = "transparent";
        document.body.style.color = theme.text;
      }
      function open(href) {
        parent.postMessage({ type: "nv-widget-open", href: String(href || "") }, "*");
      }
      window.addEventListener("message", (event) => {
        if (!event.data || event.data.type !== "nv-widget") return;
        paint(event.data.theme || {});
        try {
          const run = new Function("vault", "open", SOURCE + "\\n;if (typeof render === 'function') { const html = render(vault); if (typeof html === 'string') document.body.innerHTML = html; }");
          run(event.data.vault, open);
          parent.postMessage({ type: "nv-widget-ready", id: event.data.id }, "*");
        } catch (err) {
          const message = err && err.message ? err.message : String(err);
          document.body.textContent = message;
          parent.postMessage({ type: "nv-widget-error", id: event.data.id, message }, "*");
        }
      });
      parent.postMessage({ type: "nv-widget-boot" }, "*");
    `;
    return `<!DOCTYPE html><html><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline' 'unsafe-eval'; style-src 'unsafe-inline'; img-src data:;"><style>
      html,body{margin:0;background:transparent;color:#f5f5f7;color-scheme:dark;font:14px/1.45 -apple-system,BlinkMacSystemFont,sans-serif}
      body{padding:2px 0}
      p,ul{margin:0 0 8px}
      ul{padding-left:18px}
      a{color:inherit}
      li{margin:0 0 4px}
    </style></head><body><script>${boot}</script></body></html>`;
  }

  function listen() {
    if (listening) return;
    listening = true;
    window.addEventListener("message", (event) => {
      const data = event.data;
      if (!data || data.type !== "nv-widget-open") return;
      const href = String(data.href || "");
      if (!href.startsWith("/") || href.startsWith("//")) return;
      const frame = [...document.querySelectorAll("iframe.nv-widget-frame")].find((item) => (item as HTMLIFrameElement).contentWindow === event.source);
      if (!frame) return;
      window.location.assign(href);
    });
  }

  function mountFrame(frame: HTMLIFrameElement, source: string, vault: Vault, id: string) {
    listen();
    const key = `${id}:${source.length}:${source.slice(0, 24)}`;
    if (frame.dataset.mounted === key && frame.dataset.vault === JSON.stringify(vault).length.toString()) {
      frame.contentWindow?.postMessage({ type: "nv-widget", id, vault, theme: theme() }, "*");
      return;
    }
    frame.dataset.mounted = key;
    frame.dataset.vault = JSON.stringify(vault).length.toString();
    frame.srcdoc = frameDoc(source);
    const send = (event: MessageEvent) => {
      if (event.source !== frame.contentWindow || event.data?.type !== "nv-widget-boot") return;
      window.removeEventListener("message", send);
      frame.contentWindow?.postMessage({ type: "nv-widget", id, vault, theme: theme() }, "*");
    };
    window.addEventListener("message", send);
  }

  function mountAll(vault: Vault) {
    document.querySelectorAll<HTMLIFrameElement>("iframe.nv-widget-frame").forEach((frame) => {
      const source = frame.dataset.source || "";
      const id = frame.dataset.frame || "";
      if (source) mountFrame(frame, source, vault, id);
    });
  }

  function compile(source: string) {
    return new Promise<{ ok: boolean; message: string }>((resolve) => {
      const frame = document.createElement("iframe");
      frame.className = "nv-widget-frame";
      frame.setAttribute("sandbox", "allow-scripts");
      frame.style.cssText = "position:absolute;width:0;height:0;border:0;opacity:0;pointer-events:none";
      document.body.appendChild(frame);
      const id = "compile";
      const timer = window.setTimeout(() => {
        cleanup();
        resolve({ ok: false, message: "Widget compile timed out." });
      }, 2500);
      const onMessage = (event: MessageEvent) => {
        if (event.source !== frame.contentWindow) return;
        if (event.data?.type === "nv-widget-boot") {
          frame.contentWindow?.postMessage({
            type: "nv-widget",
            id,
            vault: { tasks: [], notes: [], events: [], habits: [], openTasks: 0, today: "" },
            theme: theme()
          }, "*");
        }
        if (event.data?.type === "nv-widget-ready" && event.data.id === id) {
          cleanup();
          resolve({ ok: true, message: "" });
        }
        if (event.data?.type === "nv-widget-error" && event.data.id === id) {
          cleanup();
          resolve({ ok: false, message: String(event.data.message || "Widget code could not compile.") });
        }
      };
      const cleanup = () => {
        window.clearTimeout(timer);
        window.removeEventListener("message", onMessage);
        frame.remove();
      };
      window.addEventListener("message", onMessage);
      frame.srcdoc = frameDoc(source);
    });
  }

  let dropRef: { invokeMethodAsync: (name: string, over: boolean) => Promise<void> } | null = null;

  function bindDrop(dotNet: { invokeMethodAsync: (name: string, over: boolean) => Promise<void> }) {
    dropRef = dotNet;
    const zone = document.querySelector<HTMLElement>("[data-widget-drop]");
    if (!zone || zone.dataset.dropReady === "1") return;
    zone.dataset.dropReady = "1";
    const setOver = (over: boolean) => {
      zone.classList.toggle("is-over", over);
      void dropRef?.invokeMethodAsync("SetDropOver", over);
    };
    const stop = (event: Event) => {
      event.preventDefault();
      event.stopPropagation();
    };
    zone.addEventListener("dragenter", (event) => {
      stop(event);
      setOver(true);
    });
    zone.addEventListener("dragover", (event) => {
      stop(event);
      setOver(true);
    });
    zone.addEventListener("dragleave", (event) => {
      if (!zone.contains(event.relatedTarget as Node | null)) setOver(false);
    });
    zone.addEventListener("drop", (event) => {
      stop(event);
      setOver(false);
      const input = zone.querySelector<HTMLInputElement>("input[type=file]");
      const file = event.dataTransfer?.files?.[0];
      if (!input || input.disabled || !file) return;
      const transfer = new DataTransfer();
      transfer.items.add(file);
      input.files = transfer.files;
      input.dispatchEvent(new Event("change", { bubbles: true }));
    });
  }

  window.noteValutWidgets = { mountAll, compile, bindDrop };
})();
