(function () {
  function show(kind, message) {
    const text = String(message || "").trim();
    if (!text || typeof Toastify !== "function") return;

    Toastify({
      text,
      duration: kind === "error" ? 4200 : 2800,
      gravity: "bottom",
      position: "right",
      close: true,
      stopOnFocus: true,
      escapeMarkup: true,
      ariaLive: kind === "error" ? "assertive" : "polite",
      className: "nv-toast nv-toast-" + (kind || "info"),
      style: { background: "var(--bg-elev)", color: "var(--text)" },
      offset: { x: 16, y: 16 }
    }).showToast();
  }

  window.noteValutToast = {
    show,
    success(message) { show("success", message); },
    error(message) { show("error", message); },
    info(message) { show("info", message); }
  };
})();
