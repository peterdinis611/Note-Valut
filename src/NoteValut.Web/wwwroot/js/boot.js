(function () {
  var sync = document.cookie.match(/(?:^|; )nv-lang-sync=([^;]+)/);
  if (sync) {
    localStorage.setItem("nv-lang", decodeURIComponent(sync[1]));
    document.cookie = "nv-lang-sync=;path=/;max-age=0;samesite=lax";
  }

  var stored = localStorage.getItem("nv-theme");
  var dark = stored ? stored === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches;
  document.documentElement.classList.toggle("dark", dark);
  document.documentElement.style.colorScheme = dark ? "dark" : "light";
  document.documentElement.classList.toggle("nv-side-pre", localStorage.getItem("nv-side") === "collapsed");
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
