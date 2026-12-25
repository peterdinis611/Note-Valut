const noteValut = (window as Window & {
  noteValut?: {
    watchTheme?: () => void;
    bindSideTips?: () => void;
    bindScrollTop?: () => void;
  };
}).noteValut;

noteValut?.watchTheme?.();
noteValut?.bindSideTips?.();
noteValut?.bindScrollTop?.();
if (document.querySelector(".nv-folio")) {
  document.documentElement.classList.remove("nv-booting");
}
