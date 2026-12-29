const noteValut = (window as Window & {
  noteValut?: {
    watchTheme?: () => void;
    bindSideTips?: () => void;
    bindScrollTop?: () => void;
  watchOffline?: () => void;
  };
}).noteValut;

noteValut?.watchTheme?.();
noteValut?.bindSideTips?.();
noteValut?.bindScrollTop?.();
noteValut?.watchOffline?.();
window.noteValutAlpine?.scan();
if (document.querySelector(".nv-folio")) {
  document.documentElement.classList.remove("nv-booting");
}
