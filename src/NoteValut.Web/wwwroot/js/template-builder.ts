(() => {
  let dotNet: DotNetRef | null = null;
  let bound = false;
  let drag: {
    kind: string | null;
    id: string | null;
    pointerId: number;
    startX: number;
    startY: number;
    active: boolean;
    ghost: HTMLElement | null;
    offsetX: number;
    offsetY: number;
  } | null = null;
  let suppressClick = false;

  function bind(ref: DotNetRef) {
    dotNet = ref;
    if (bound) return;
    bound = true;
    document.addEventListener("pointerdown", onDown);
    document.addEventListener("click", onClick, true);
    window.addEventListener("keydown", onKey);
  }

  function unbind() {
    stopDrag(false);
    if (!bound) {
      dotNet = null;
      return;
    }
    bound = false;
    document.removeEventListener("pointerdown", onDown);
    document.removeEventListener("click", onClick, true);
    window.removeEventListener("keydown", onKey);
    dotNet = null;
  }

  function onDown(event: PointerEvent) {
    if (event.button !== 0 || drag) return;
    const target = event.target as Element | null;
    if (!target?.closest("[data-stencil-bench]")) return;
    const chip = target.closest("[data-stencil-kind]") as HTMLElement | null;
    const grip = target.closest("[data-stencil-grip]") as HTMLElement | null;
    const block = grip?.closest("[data-stencil-block]") as HTMLElement | null;
    if (!chip && !block) return;
    if (chip && target.closest("input, textarea, select")) return;

    drag = {
      kind: chip?.dataset.stencilKind || null,
      id: block?.dataset.stencilBlock || null,
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      active: false,
      ghost: null,
      offsetX: 0,
      offsetY: 0
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onCancel);
  }

  function onMove(event: PointerEvent) {
    if (!drag || event.pointerId !== drag.pointerId) return;
    const dx = event.clientX - drag.startX;
    const dy = event.clientY - drag.startY;
    if (!drag.active) {
      if (Math.hypot(dx, dy) < 6) return;
      startDrag(event);
    }
    event.preventDefault();
    moveGhost(event);
    markDrop(event.clientY);
  }

  function onUp(event: PointerEvent) {
    if (!drag || event.pointerId !== drag.pointerId) return;
    const wasActive = drag.active;
    const kind = drag.kind;
    const id = drag.id;
    const beforeId = wasActive ? dropBefore(event.clientY) : null;
    const overCanvas = wasActive && Boolean((event.target as Element | null)?.closest?.("[data-stencil-canvas], [data-stencil-bench]") || document.elementFromPoint(event.clientX, event.clientY)?.closest("[data-stencil-canvas]"));
    stopDrag(true);
    if (wasActive) blockNextClick();
    if (!wasActive || !dotNet || !overCanvas) return;
    if (kind) void dotNet.invokeMethodAsync("OnStencilDrop", kind, beforeId);
    else if (id) void dotNet.invokeMethodAsync("OnStencilReorder", id, beforeId);
  }

  function blockNextClick() {
    suppressClick = true;
    window.setTimeout(() => {
      suppressClick = false;
    }, 0);
  }

  function onCancel() {
    const blocked = Boolean(drag?.active);
    stopDrag(true);
    if (blocked) blockNextClick();
  }

  function onKey(event: KeyboardEvent) {
    if (event.key === "Escape" && drag?.active) {
      event.preventDefault();
      stopDrag(true);
      blockNextClick();
    }
  }

  function onClick(event: MouseEvent) {
    if (!suppressClick) return;
    suppressClick = false;
    const target = event.target as Element | null;
    if (!target?.closest("[data-stencil-kind], [data-stencil-block], .nv-bench-ghost")) return;
    event.preventDefault();
    event.stopPropagation();
  }

  function startDrag(event: PointerEvent) {
    if (!drag) return;
    drag.active = true;
    document.body.classList.add("nv-bench-drag");
    const source = drag.kind
      ? document.querySelector(`[data-stencil-kind="${drag.kind}"]`)
      : document.querySelector(`[data-stencil-block="${drag.id}"]`);
    if (!(source instanceof HTMLElement)) return;
    source.classList.add("dragging");
    const rect = source.getBoundingClientRect();
    const ghost = source.cloneNode(true) as HTMLElement;
    ghost.classList.add("nv-bench-ghost");
    ghost.style.width = `${Math.max(rect.width, 168)}px`;
    document.body.appendChild(ghost);
    drag.ghost = ghost;
    drag.offsetX = event.clientX - rect.left;
    drag.offsetY = event.clientY - rect.top;
    moveGhost(event);
  }

  function moveGhost(event: PointerEvent) {
    if (!drag?.ghost) return;
    drag.ghost.style.transform = `translate(${event.clientX - drag.offsetX}px, ${event.clientY - drag.offsetY}px)`;
  }

  function blocks() {
    return [...document.querySelectorAll<HTMLElement>("[data-stencil-block]")];
  }

  function dropBefore(y: number) {
    const rows = blocks().filter((row) => row.dataset.stencilBlock !== drag?.id);
    for (const row of rows) {
      const rect = row.getBoundingClientRect();
      if (y < rect.top + rect.height / 2) return row.dataset.stencilBlock || null;
    }
    return null;
  }

  function markDrop(y: number) {
    document.querySelectorAll(".is-stencil-drop").forEach((el) => el.classList.remove("is-stencil-drop"));
    const before = dropBefore(y);
    if (before) {
      document.querySelector(`[data-stencil-block="${before}"]`)?.classList.add("is-stencil-drop");
      return;
    }
    document.querySelector("[data-stencil-canvas]")?.classList.add("is-stencil-drop");
  }

  function stopDrag(reset: boolean) {
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onCancel);
    if (reset) {
      document.querySelectorAll(".dragging").forEach((el) => el.classList.remove("dragging"));
    }
    drag?.ghost?.remove();
    document.querySelectorAll(".is-stencil-drop").forEach((el) => el.classList.remove("is-stencil-drop"));
    document.body.classList.remove("nv-bench-drag");
    drag = null;
  }

  window.noteValutStencil = { bind, unbind };
})();
