(() => {
  let dotNet: DotNetRef | null = null;
  let bound = false;
  let drag: {
    row: HTMLElement;
    id: string;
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
    document.addEventListener("dragstart", onNativeDrag, true);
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
    document.removeEventListener("dragstart", onNativeDrag, true);
    window.removeEventListener("keydown", onKey);
    dotNet = null;
  }

  function onNativeDrag(event: DragEvent) {
    const target = event.target as Element | null;
    if (target?.closest("[data-nav-id]")) event.preventDefault();
  }

  function onDown(event: PointerEvent) {
    if (event.button !== 0) return;
    if (drag) stopDrag(true);
    const target = event.target as Element | null;
    const row = target?.closest("[data-nav-id]") as HTMLElement | null;
    if (!row?.dataset.navId || !row.closest(".nv-nav")) return;
    const collapsed = Boolean(document.querySelector(".nv-app.side-collapsed"));
    if (!collapsed && !target?.closest(".nv-nav-grip")) return;
    if (collapsed && target?.closest("button:not(.nv-nav-grip)")) return;

    drag = {
      row,
      id: row.dataset.navId,
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      active: false,
      ghost: null,
      offsetX: 0,
      offsetY: 0
    };
    try {
      row.setPointerCapture?.(event.pointerId);
    } catch {
      /* Capture can fail if the pointer is already gone. */
    }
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
    const id = drag.id;
    const next = wasActive ? orderAfterDrop(id, event.clientY) : null;
    stopDrag(true);
    if (wasActive) blockNextClick();
    if (wasActive && next && dotNet) {
      void dotNet.invokeMethodAsync("OnNavReordered", next);
    }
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
    if (!target?.closest("[data-nav-id], .nv-nav-ghost")) return;
    event.preventDefault();
    event.stopPropagation();
  }

  function startDrag(event: PointerEvent) {
    if (!drag) return;
    drag.active = true;
    drag.row.classList.add("dragging");
    document.body.classList.add("nv-nav-drag");
    const rect = drag.row.getBoundingClientRect();
    const ghost = drag.row.cloneNode(true) as HTMLElement;
    ghost.classList.remove("dragging", "is-nav-drop-before", "is-nav-drop-after");
    ghost.classList.add("nv-nav-ghost");
    ghost.querySelectorAll("button").forEach((button) => button.remove());
    ghost.style.width = `${Math.max(rect.width, 148)}px`;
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

  function rows() {
    return [...document.querySelectorAll<HTMLElement>(".nv-nav [data-nav-id]")];
  }

  function markDrop(y: number) {
    if (!drag) return;
    document.querySelectorAll(".is-nav-drop-before, .is-nav-drop-after").forEach((el) => {
      el.classList.remove("is-nav-drop-before", "is-nav-drop-after");
    });
    const rest = rows().filter((row) => row.dataset.navId !== drag?.id);
    if (rest.length === 0) return;
    let target = rest[rest.length - 1];
    let after = true;
    for (const row of rest) {
      const rect = row.getBoundingClientRect();
      if (y < rect.top + rect.height / 2) {
        target = row;
        after = false;
        break;
      }
    }
    target.classList.add(after ? "is-nav-drop-after" : "is-nav-drop-before");
  }

  function orderAfterDrop(id: string, y: number) {
    const rest = rows().filter((row) => row.dataset.navId !== id).map((row) => row.dataset.navId || "");
    let index = rest.length;
    const others = rows().filter((row) => row.dataset.navId !== id);
    for (let i = 0; i < others.length; i++) {
      const rect = others[i].getBoundingClientRect();
      if (y < rect.top + rect.height / 2) {
        index = i;
        break;
      }
    }
    rest.splice(index, 0, id);
    return rest.filter(Boolean);
  }

  function stopDrag(reset: boolean) {
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onCancel);
    if (drag?.row && reset) drag.row.classList.remove("dragging");
    drag?.ghost?.remove();
    document.querySelectorAll(".is-nav-drop-before, .is-nav-drop-after").forEach((el) => {
      el.classList.remove("is-nav-drop-before", "is-nav-drop-after");
    });
    document.body.classList.remove("nv-nav-drag");
    drag = null;
  }

  window.noteValutNav = { bind, unbind };
})();
