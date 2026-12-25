(function () {
  document.addEventListener("click", function (event) {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    var target = event.target;
    if (!(target instanceof Element)) return;
    var link = target.closest("a[href]");
    if (!link) return;
    var href = link.getAttribute("href") || "";
    if (href.indexOf("/locale/") !== 0 && href.indexOf("/account/entra") !== 0) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    location.assign(link.href);
  }, true);

  var sync = document.cookie.match(/(?:^|; )nv-lang-sync=([^;]+)/);
  if (sync) {
    localStorage.setItem("nv-lang", decodeURIComponent(sync[1]));
    document.cookie = "nv-lang-sync=;path=/;max-age=0;samesite=lax";
  }

  var hex = /^#[0-9a-fA-F]{6}$/;
  function rgb(value) {
    return [parseInt(value.slice(1, 3), 16), parseInt(value.slice(3, 5), 16), parseInt(value.slice(5, 7), 16)];
  }
  function mix(a, b, amount) {
    var left = rgb(a);
    var right = rgb(b);
    return "#" + left.map(function (channel, index) {
      var next = Math.round(channel + (right[index] - channel) * amount);
      return next.toString(16).padStart(2, "0");
    }).join("");
  }
  function paintCustom(theme) {
    var root = document.documentElement;
    var dark = (rgb(theme.bg)[0] * 299 + rgb(theme.bg)[1] * 587 + rgb(theme.bg)[2] * 114) / 1000 < 140;
    var line = rgb(theme.text);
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

  var stored = localStorage.getItem("nv-theme");
  var custom = null;
  if (stored === "custom") {
    try {
      custom = JSON.parse(localStorage.getItem("nv-theme-custom") || "null");
    } catch (error) {
      custom = null;
    }
  }
  if (custom && hex.test(custom.accent) && hex.test(custom.bg) && hex.test(custom.text) && hex.test(custom.side)) {
    paintCustom(custom);
  } else {
    var dark = stored ? stored === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches;
    document.documentElement.classList.toggle("dark", dark);
    document.documentElement.style.colorScheme = dark ? "dark" : "light";
  }
  function cleanFont(value) {
    var name = String(value || "").trim().replace(/\s+/g, " ");
    if (!/^[A-Za-z0-9](?:[A-Za-z0-9 .'-]{0,78}[A-Za-z0-9])?$/.test(name)) return "";
    return name;
  }
  function loadFont(family) {
    if (!family) return;
    var id = "nv-font-" + family.toLowerCase().replace(/[^a-z0-9]+/g, "-");
    if (document.getElementById(id)) return;
    var link = document.createElement("link");
    link.id = id;
    link.rel = "stylesheet";
    link.href = "https://fonts.googleapis.com/css2?family=" + encodeURIComponent(family).replace(/%20/g, "+") + "&display=swap";
    document.head.appendChild(link);
  }
  var fontUi = cleanFont(localStorage.getItem("nv-font-ui"));
  var fontDisplay = cleanFont(localStorage.getItem("nv-font-display"));
  if (fontUi) {
    loadFont(fontUi);
    document.documentElement.style.setProperty("--nv-font-ui", '"' + fontUi + '", "Figtree", "Avenir Next", "Segoe UI", sans-serif');
  }
  if (fontDisplay) {
    loadFont(fontDisplay);
    document.documentElement.style.setProperty("--nv-font-display", '"' + fontDisplay + '", "Fraunces", Georgia, serif');
  }
  document.documentElement.classList.toggle("nv-side-pre", localStorage.getItem("nv-side") === "collapsed");
  var navDefaults = ["dashboard", "calendar", "notes", "graph", "databases", "templates", "tasks", "events", "trips", "diagrams", "widgets", "settings", "logs", "trash"];
  var navOrder = [];
  try {
    var storedNav = JSON.parse(localStorage.getItem("nv-nav-order") || "null");
    if (Array.isArray(storedNav)) {
      storedNav.forEach(function (id) {
        if (navDefaults.indexOf(id) !== -1 && navOrder.indexOf(id) === -1) navOrder.push(id);
      });
    }
  } catch (error) {
    navOrder = [];
  }
  navDefaults.forEach(function (id) {
    if (navOrder.indexOf(id) === -1) navOrder.push(id);
  });
  navOrder.forEach(function (id, index) {
    document.documentElement.style.setProperty("--nv-nav-" + id, String(index));
  });
  document.documentElement.classList.add("nv-booting");
  var lang = localStorage.getItem("nv-lang");
  if ((lang === "sk" || lang === "en") && lang !== document.documentElement.lang) {
    document.cookie = "nv-lang=" + lang + ";path=/;max-age=31536000;samesite=lax";
    location.reload();
  }
  if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
    document.documentElement.classList.add("nv-anime");
    window.setTimeout(function () {
      if (!window.noteValutMotion || !window.noteValutMotion.ready) {
        document.documentElement.classList.remove("nv-anime");
      }
    }, 2500);
  }
  window.setTimeout(function () {
    document.documentElement.classList.remove("nv-booting");
  }, 8000);
})();
