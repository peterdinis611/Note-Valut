(() => {
  let board: HTMLElement | null = null;
  let dotNet: DotNetRef | null = null;
  let drag: {
    card: HTMLElement;
    id: string | undefined;
    from: string | undefined;
    pointerId: number;
    startX: number;
    startY: number;
    active: boolean;
    ghost: HTMLElement | null;
    offsetX?: number;
    offsetY?: number;
  } | null = null;

  function bind(ref: DotNetRef) {
    unbind(false);
    dotNet = ref;
    board = document.querySelector("[data-kanban]");
    if (!board) return;
    board.addEventListener("pointerdown", onDown);
    window.addEventListener("keydown", onKey);
  }

  function unbind(clearRef = true) {
    stopDrag(false);
    board?.removeEventListener("pointerdown", onDown);
    window.removeEventListener("keydown", onKey);
    board = null;
    if (clearRef) dotNet = null;
  }

  function onDown(event: PointerEvent) {
    if (event.button !== 0 || !board) return;
    const target = event.target as Element | null;
    if (target?.closest("button, select, input, a, label")) return;
    const card = target?.closest(".nv-kanban-card");
    if (!(card instanceof HTMLElement) || !board.contains(card)) return;

    drag = {
      card,
      id: card.dataset.taskId,
      from: card.dataset.status,
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      active: false,
      ghost: null
    };
    card.setPointerCapture?.(event.pointerId);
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
    moveGhost(event);
    markColumn(columnAt(event.clientX, event.clientY));
  }

  function onUp(event: PointerEvent) {
    if (!drag || event.pointerId !== drag.pointerId) return;
    const column = drag.active ? columnAt(event.clientX, event.clientY) : null;
    const next = column?.dataset.status;
    const id = drag.id;
    const from = drag.from;
    stopDrag(true);
    if (id && next && next !== from && dotNet) {
      void dotNet.invokeMethodAsync("MoveTask", id, next);
    }
  }

  function onCancel() {
    stopDrag(true);
  }

  function onKey(event: KeyboardEvent) {
    if (event.key === "Escape" && drag?.active) {
      event.preventDefault();
      stopDrag(true);
    }
  }

  function startDrag(event: PointerEvent) {
    if (!drag) return;
    drag.active = true;
    drag.card.classList.add("dragging");
    drag.card.setAttribute("aria-grabbed", "true");
    document.body.classList.add("nv-kanban-drag");
    const rect = drag.card.getBoundingClientRect();
    const ghost = drag.card.cloneNode(true) as HTMLElement;
    ghost.classList.add("nv-kanban-ghost");
    ghost.removeAttribute("tabindex");
    ghost.style.width = `${rect.width}px`;
    document.body.appendChild(ghost);
    drag.ghost = ghost;
    drag.offsetX = event.clientX - rect.left;
    drag.offsetY = event.clientY - rect.top;
    moveGhost(event);
  }

  function moveGhost(event: PointerEvent) {
    if (!drag?.ghost) return;
    drag.ghost.style.transform = `translate(${event.clientX - (drag.offsetX ?? 0)}px, ${event.clientY - (drag.offsetY ?? 0)}px)`;
  }

  function columnAt(x: number, y: number) {
    const node = document.elementFromPoint(x, y);
    return node?.closest?.("[data-kanban] [data-status].nv-kanban-col") as HTMLElement | null;
  }

  function markColumn(column: HTMLElement | null) {
    board?.querySelectorAll(".nv-kanban-col").forEach((col) => {
      col.classList.toggle("is-drop", col === column && column.dataset.status !== drag?.from);
    });
  }

  function stopDrag(resetCard: boolean) {
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onCancel);
    if (drag?.card && resetCard) {
      drag.card.classList.remove("dragging");
      drag.card.setAttribute("aria-grabbed", "false");
    }
    drag?.ghost?.remove();
    board?.querySelectorAll(".nv-kanban-col.is-drop").forEach((col) => col.classList.remove("is-drop"));
    document.body.classList.remove("nv-kanban-drag");
    drag = null;
  }

  window.noteValutTasks = { bind, unbind };
})();
