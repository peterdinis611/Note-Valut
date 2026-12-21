import { getHotkeyManager, type HotkeyRegistrationHandle } from "@tanstack/hotkeys";

type Handle = HotkeyRegistrationHandle;

const captureHandles: Handle[] = [];
let pagerHandles: Handle[] = [];
let dashEscape: Handle | null = null;

function drop(handles: Handle[]) {
  handles.splice(0).forEach((handle) => handle.unregister());
}

export function bindCaptureHotkeys(dotNet: DotNetRef) {
  drop(captureHandles);
  const manager = getHotkeyManager();
  captureHandles.push(
    manager.register("Mod+K", () => {
      void dotNet.invokeMethodAsync("OpenCapture");
    }, {
      preventDefault: true,
      requireReset: true,
      meta: { name: "Search or create" }
    }),
    manager.register("Escape", () => {
      void dotNet.invokeMethodAsync("CloseCapture");
    }, {
      preventDefault: false,
      stopPropagation: false,
      conflictBehavior: "allow",
      meta: { name: "Close capture" }
    })
  );
}

export function bindPagerHotkeys(dotNet: DotNetRef) {
  unbindPagerHotkeys();
  window.__nvPagerRef = dotNet;
  const manager = getHotkeyManager();
  pagerHandles = [
    manager.register("ArrowLeft", () => {
      void window.__nvPagerRef?.invokeMethodAsync("PrevPage");
    }, { meta: { name: "Previous page" } }),
    manager.register("ArrowRight", () => {
      void window.__nvPagerRef?.invokeMethodAsync("NextPage");
    }, { meta: { name: "Next page" } })
  ];
}

export function unbindPagerHotkeys() {
  pagerHandles.forEach((handle) => handle.unregister());
  pagerHandles = [];
  window.__nvPagerRef = undefined;
}

export function bindDashboardEscape(run: () => void) {
  dashEscape?.unregister();
  dashEscape = getHotkeyManager().register("Escape", () => run(), {
    preventDefault: false,
    stopPropagation: false,
    conflictBehavior: "allow",
    meta: { name: "Dashboard escape" }
  });
}
