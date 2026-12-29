interface DotNetRef {
  invokeMethodAsync<T = unknown>(method: string, ...args: unknown[]): Promise<T>;
}

interface NoteValutIcons {
  svg(name: string, className?: string): string;
}

interface NoteValutPageIcons {
  mount(host: HTMLElement, options: { selected?: string | null; search: string; none: string; empty: string; count: string }, dotnet: DotNetRef): void;
}

interface NoteValutTable {
  order(request: unknown): { ids: string[]; page: number; pageCount: number; total: number };
}

interface NoteValutToastOptions {
  kind?: string;
  title?: string;
  message?: string;
  detail?: string;
  duration?: number;
  action?: { label: string; run?: () => void };
}

interface NoteValutToast {
  show(kind: string, message: string): void;
  show(options: NoteValutToastOptions): void;
  success(message: string | NoteValutToastOptions): void;
  error(message: string | NoteValutToastOptions): void;
  info(message: string | NoteValutToastOptions): void;
  warning(message: string | NoteValutToastOptions): void;
  dismiss(): void;
}

interface NoteValutEditor {
  mount(selector: string | Element, html: string, dotNet: DotNetRef): void;
  setContent(html: string): void;
  unmount(): void;
  html(): string;
  words(): number;
  alive(): boolean;
  sync(): boolean;
  paintSaved(label: string, pending?: boolean): void;
  insertImage(src: string, alt?: string): void;
  paintCode(root: ParentNode): void;
  setLocked(locked: boolean): void;
  bindPage(noteId: string, locked: boolean): void;
}

interface NoteValutMath {
  evaluate(source: string): { ok: true; value: string; raw: unknown } | { ok: false; error: string };
}

interface NoteValutFile {
  id: string;
  fileName: string;
  kind: string;
  url?: string;
}

interface NoteValutFiles {
  render(host: HTMLElement, file: NoteValutFile): Promise<void>;
  close(): void;
  pdfStep(delta: number): Promise<void>;
  pdfZoom(delta: number): Promise<void>;
  exportPdf(title: string, html: string): Promise<void>;
  exportPdfBytes(title: string, html: string): Promise<string>;
  upload(noteId: string, file: File): Promise<{ id: string; fileName: string; kind: string }>;
  bindDrop(root: HTMLElement, noteId: string, dotNet: DotNetRef): void;
  bindUploader(noteId: string, dotNet: DotNetRef): void;
  bindPage(dotNet: DotNetRef): void;
  previewImage(src: string, alt?: string): void;
  attachPicked(noteId: string, dotNet: DotNetRef): Promise<void>;
}

interface NoteValutLottie {
  scan(): void;
}

interface NoteValutMotion {
  ready: boolean;
  bootOut(done?: () => void): void;
  land(root?: Element | null): void;
  dashboard(home?: Element | null): void;
  notes(page?: Element | null): void;
  editor(page?: Element | null): void;
  calendar(page?: Element | null): void;
  palette(node?: Element | null): void;
  auth(card?: Element | null): void;
  connectedApps(): void;
  stopConnectedApps(): void;
  scan(): void;
}

interface NoteValutTasks {
  bind(ref: DotNetRef): void;
  unbind(): void;
}

interface NoteValutFolders {
  bind(ref: DotNetRef): void;
  unbind(): void;
}

interface NoteValutNav {
  bind(ref: DotNetRef): void;
  unbind(): void;
}

interface NoteValutStencil {
  bind(ref: DotNetRef): void;
  unbind(): void;
}

interface NoteValutWidgets {
  mountAll(vault: Record<string, unknown>): void;
  compile(source: string): Promise<{ ok: boolean; message: string }>;
  bindDrop(dotNet: DotNetRef): void;
}

interface NoteValutCode {
  mount(root: HTMLElement, value: string, dotNet: DotNetRef, max: number): void;
  setValue(root: HTMLElement, value: string): void;
  value(root: HTMLElement): string;
  unmount(root: HTMLElement): void;
}

interface DashBox {
  x: number;
  y: number;
  w: number;
  h: number;
}

interface DashPos {
  x: number;
  y: number;
  w: number;
  h?: number;
}

interface DashLayout {
  __board?: number;
  __max?: string;
  [id: string]: DashPos | number | string | undefined;
}

interface SearchItem {
  title?: string;
  body?: string;
  detail?: string;
  [key: string]: unknown;
}

interface NoteValutApi {
  fuse: typeof import("fuse.js").default | null;
  fuseReady: Promise<typeof import("fuse.js").default> | null;
  searchIndex?: import("fuse.js").default<SearchItem>;
  dashGap: number;
  ensureFuse(): Promise<typeof import("fuse.js").default>;
  downloadText(fileName: string, text: string, type?: string): void;
  downloadUrl(url: string, fileName: string): Promise<void>;
  ensureEditor(): Promise<void>;
  ensureMath(): Promise<void>;
  ensureFeature(name: string): Promise<void>;
  mountGraph?: () => boolean;
  unmountGraph?: () => void;
  mountPageIcons(host: HTMLElement, options: { selected?: string | null; search: string; none: string; empty: string; count: string }, dotnet: DotNetRef): Promise<void>;
  wait(key: string, ms: number): Promise<boolean>;
  orderDatabase(request: unknown): Promise<{ ids: string[]; page: number; pageCount: number; total: number }>;
  setSearchIndex(items: SearchItem[] | null | undefined): Promise<void>;
  fuzzySearch(term: string, limit?: number): Promise<SearchItem[]>;
  bindSchemaStage(): void;
  unbindSchemaStage(): void;
  bindCapture(dotNet: DotNetRef): void;
  bindPager(dotNet: DotNetRef): void;
  unbindPager(): void;
  bindScrollTop(): void;
  scrollStageTop(): void;
  openCapture(): void;
  hideBoot(): void;
  isDark(): boolean;
  isSideCollapsed(): boolean;
  defaultNavOrder(): string[];
  normalizeNavOrder(ids: unknown): string[];
  applyNavOrder(ids: string[]): string[];
  navOrder(): string[];
  setNavOrder(ids: string[]): string[];
  resetNavOrder(): string[];
  calendarView(): "week" | "month";
  setCalendarView(view: string): void;
  notifyPrefs(): void;
  setSideCollapsed(collapsed: boolean): void;
  applyTheme(dark: boolean): void;
  setTheme(dark: boolean): void;
  themeMode(): "light" | "dark" | "custom";
  readCustomTheme(): { accent: string; bg: string; text: string; side: string };
  setCustomTheme(theme: { accent: string; bg: string; text: string; side: string }): void;
  applyCustomTheme(theme: { accent: string; bg: string; text: string; side: string }): void;
  clearCustomTheme(): void;
  parseCustomTheme(raw: string | null): { accent: string; bg: string; text: string; side: string } | null;
  cssHex(value: string, fallback: string): string;
  hexRgb(value: string): number[];
  mixHex(a: string, b: string, amount: number): string;
  luma(value: string): number;
  vaultFontCatalog: string[];
  cleanFont(value: string | null | undefined): string;
  readVaultFonts(): { ui: string; display: string };
  searchVaultFonts(query: string): string[];
  googleFontHref(family: string): string;
  loadGoogleFont(family: string): Promise<boolean>;
  applyVaultFonts(): { ui: string; display: string };
  setVaultFont(slot: string, family: string): Promise<{ ok: boolean; ui: string; display: string }>;
  resetVaultFonts(): { ui: string; display: string };
  previewVaultFonts(names: string[]): Promise<string[]>;
  toggleTheme(): void;
  bindPrefs(dotNet: DotNetRef): void;
  bindSideTips(): void;
  applyDashboard(): void;
  resetDashboard(): void;
  hasDashWidget(id: string): boolean;
  setDashWidget(id: string, on: boolean): void;
  markDashFocus(id: string): void;
  revealDashWidget(id?: string): boolean;
  readDashApps(ids: string[]): { hidden: string[]; linked: Record<string, boolean> };
  readDashHidden(): string[];
  syncDashWidgets(): string[];
  isAppLinked(id: string): boolean;
  setAppLinked(id: string, on: boolean): void;
  readWeatherPlace(): { name: string; label: string; latitude: number; longitude: number } | null;
  saveWeatherPlace(place: { name?: string; label?: string; latitude: number; longitude: number }): void;
  readLinkedApps(): Record<string, unknown>;
  readDashboard(): DashLayout | null;
  saveDashboard(board: HTMLElement): void;
  readRestore(widget: HTMLElement): DashPos | null;
  syncMaximize(board: HTMLElement): void;
  clearMaximize(board: HTMLElement): void;
  applyMaximize(board: HTMLElement, id: string): void;
  toggleMaximize(board: HTMLElement, widget: HTMLElement): void;
  layoutDashboard(board: HTMLElement): void;
  scaleDashboard(saved: DashLayout | null, width: number): DashLayout | null;
  pushDashboard(board: HTMLElement, pinned: HTMLElement): void;
  widgetBox(widget: HTMLElement): DashBox;
  boxesClear(a: DashBox, b: DashBox, gap: number): boolean;
  fitsDashboard(board: HTMLElement, widget: HTMLElement, x: number, y: number, w: number): boolean;
  constrainDashboard(
    board: HTMLElement,
    widget: HTMLElement,
    x: number,
    y: number,
    lastX: number,
    lastY: number
  ): { x: number; y: number };
  restoreTodayPair(board: HTMLElement): void;
  compactDashboard(board: HTMLElement): boolean;
  separateDashboard(board: HTMLElement): boolean;
  sizeDashboard(board: HTMLElement, bottom: number): void;
  snapshotDashboard(board: HTMLElement): Record<string, DashPos>;
  restoreDashboard(board: HTMLElement, layout: Record<string, DashPos>, except?: HTMLElement | null): void;
  dropTarget(board: HTMLElement, dragged: HTMLElement, layout: Record<string, DashPos>): HTMLElement | null;
  bindDashboard(board: HTMLElement): void;
  watchDashboardSize(board: HTMLElement): void;
  watchTheme(): void;
  autosize(el: HTMLTextAreaElement | HTMLElement | null): void;
  landInit(): void;
  watchInbox(enabled: boolean): void;
  watchOffline(): void;
  browserTimeZone(): string;
  completeOnboarding(payload: Record<string, unknown>): Promise<{ ok: boolean; error?: string }>;
  copyText(text: string): Promise<void>;
  confirm(options: { title: string; body: string; detail?: string; confirmLabel?: string; cancelLabel?: string }): Promise<boolean>;
  mountCalendar?: () => boolean;
  unmountCalendar?: () => void;
  reloadCalendar?: () => boolean;
  mountDiagram?: () => boolean;
  unmountDiagram?: () => void;
}

interface BlazorApi {
  reconnect(): Promise<boolean>;
  resumeCircuit(): Promise<boolean>;
}

interface NvI18n {
  lang: string;
  text: Record<string, string>;
  errors: Record<string, string>;
}

interface NoteValutSheet {
  read(buffer: ArrayBuffer): Array<{ name: string; rows: string[][] }>;
}

interface NoteValutPdf {
  exportPdf(title: string, html: string): Promise<void>;
  exportPdfBytes(title: string, html: string): Promise<string>;
}

interface NoteValutClip {
  offer(file: File): Promise<File | null>;
  fromUrl(url: string, fileName: string): Promise<File | null>;
}

interface NoteValutPresence {
  beat(kind: string, id: string, editing: boolean): Promise<Array<{ userId: string; name: string; editing: boolean; seenAt: string }>>;
}

interface NoteValutAlpine {
  scan(root?: ParentNode): void;
}

interface Window {
  nvAssets?: Record<string, string>;
  Alpine?: Alpine.Alpine;
  noteValutAlpine?: NoteValutAlpine;
  noteValut: NoteValutApi;
  noteValutPresence?: NoteValutPresence;
  noteValutSheet?: NoteValutSheet;
  noteValutPdf?: NoteValutPdf;
  noteValutClip?: NoteValutClip;
  __nvI18n?: NvI18n;
  nvT(key: string, ...args: Array<string | number>): string;
  nvErr(message: string): string;
  noteValutEditor?: NoteValutEditor;
  noteValutMath?: NoteValutMath;
  noteValutFiles?: NoteValutFiles;
    noteValutMotion?: NoteValutMotion;
    noteValutLottie?: NoteValutLottie;
  noteValutToast?: NoteValutToast;
  noteValutIcons?: NoteValutIcons;
  noteValutPageIcons?: NoteValutPageIcons;
  noteValutTable?: NoteValutTable;
  noteValutTasks?: NoteValutTasks;
  noteValutFolders?: NoteValutFolders;
  noteValutNav?: NoteValutNav;
  noteValutStencil?: NoteValutStencil;
  noteValutWidgets?: NoteValutWidgets;
  noteValutCode?: NoteValutCode;
  __nvCaptureRef?: DotNetRef;
  __nvPagerRef?: DotNetRef;
  __nvScrollTop?: boolean;
  __nvPrefs?: () => void;
  __nvSideTips?: boolean;
  __nvDashResize?: boolean;
  __nvDashObserver?: ResizeObserver;
  __nvDashBoard?: HTMLElement;
  __nvDashWidth?: number;
  __nvThemeWatch?: boolean;
  __nvFilePage?: DotNetRef;
}

declare const Blazor: BlazorApi;
