(() => {
  let dotNet: DotNetRef | null = null;
  let bound = false;
  let drag: {
    row: HTMLElement;
    id: string;
    parentId: string;
    pointerId: number;
    startX: number;
    startY: number;
    active: boolean;
    ghost: HTMLElement | null;
    offsetX: number;
    offsetY: number;
    hoverId: string | null;
    hoverTimer: number | null;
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
    if (target?.closest("[data-folder-row], [data-folder-root]")) event.preventDefault();
  }

  function onDown(event: PointerEvent) {
    if (event.button !== 0 || drag) return;
    if (document.querySelector(".nv-app.side-collapsed")) return;
    const target = event.target as Element | null;
    if (target?.closest("button")) return;
    const row = target?.closest("[data-folder-row]") as HTMLElement | null;
    if (!row?.dataset.folderId || !row.closest(".nv-folder-tree")) return;

    drag = {
      row,
      id: row.dataset.folderId,
      parentId: row.dataset.parentId || "",
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      active: false,
      ghost: null,
      offsetX: 0,
      offsetY: 0,
      hoverId: null,
      hoverTimer: null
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
    markTarget(targetAt(event.clientX, event.clientY));
  }

  function onUp(event: PointerEvent) {
    if (!drag || event.pointerId !== drag.pointerId) return;
    const wasActive = drag.active;
    const target = wasActive ? targetAt(event.clientX, event.clientY) : null;
    const id = drag.id;
    const from = drag.parentId;
    const next = target ? (target.parentId || "") : from;
    const moved = Boolean(wasActive && target && next !== from);
    stopDrag(true);
    if (wasActive) blockNextClick();
    if (moved && id && dotNet) {
      void dotNet.invokeMethodAsync("OnFolderDropped", id, target?.parentId || null);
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
    if (!target?.closest("[data-folder-row], [data-folder-root], .nv-folder-ghost")) return;
    event.preventDefault();
    event.stopPropagation();
  }

  function startDrag(event: PointerEvent) {
    if (!drag) return;
    drag.active = true;
    drag.row.classList.add("dragging");
    document.body.classList.add("nv-folder-drag");
    const rect = drag.row.getBoundingClientRect();
    const ghost = drag.row.cloneNode(true) as HTMLElement;
    ghost.classList.remove("dragging", "is-folder-drop");
    ghost.classList.add("nv-folder-ghost");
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

  function targetAt(x: number, y: number) {
    const node = document.elementFromPoint(x, y);
    if (!(node instanceof Element) || !drag) return null;
    const root = node.closest("[data-folder-root]") as HTMLElement | null;
    if (root) {
      return drag.parentId ? { id: "root", parentId: null as string | null, el: root } : null;
    }

    const row = node.closest("[data-folder-row]") as HTMLElement | null;
    const id = row?.dataset.folderId;
    if (!row || !id || id === drag.id || isInside(id, drag.id)) return null;
    return { id, parentId: id, el: row };
  }

  function isInside(candidateId: string, ancestorId: string) {
    const rows = [...document.querySelectorAll<HTMLElement>("[data-folder-row]")];
    const parents = new Map(rows.map((row) => [row.dataset.folderId || "", row.dataset.parentId || ""]));
    let current = candidateId;
    const seen = new Set<string>();
    while (current && seen.add(current)) {
      if (current === ancestorId) return true;
      current = parents.get(current) || "";
    }
    return false;
  }

  function markTarget(target: { id: string; parentId: string | null; el: HTMLElement } | null) {
    document.querySelectorAll(".is-folder-drop").forEach((el) => el.classList.remove("is-folder-drop"));
    document.querySelectorAll(".is-folder-drop-root").forEach((el) => el.classList.remove("is-folder-drop-root"));
    if (!target) {
      clearHover();
      return;
    }

    if (target.id === "root") target.el.classList.add("is-folder-drop-root");
    else target.el.classList.add("is-folder-drop");

    if (target.parentId && drag && drag.hoverId !== target.parentId) {
      clearHover();
      drag.hoverId = target.parentId;
      drag.hoverTimer = window.setTimeout(() => {
        if (dotNet && drag?.hoverId) void dotNet.invokeMethodAsync("ExpandFolder", drag.hoverId);
      }, 420);
    }
  }

  function clearHover() {
    if (!drag) return;
    if (drag.hoverTimer) window.clearTimeout(drag.hoverTimer);
    drag.hoverTimer = null;
    drag.hoverId = null;
  }

  function stopDrag(reset: boolean) {
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onCancel);
    clearHover();
    if (drag?.row && reset) drag.row.classList.remove("dragging");
    drag?.ghost?.remove();
    document.querySelectorAll(".is-folder-drop, .is-folder-drop-root").forEach((el) => {
      el.classList.remove("is-folder-drop", "is-folder-drop-root");
    });
    document.body.classList.remove("nv-folder-drag");
    drag = null;
  }

  window.noteValutFolders = { bind, unbind };
})();
