(function () {
  const hourHeight = 48;

  function locale() {
    return window.__nvI18n?.lang === "sk" ? "sk-SK" : "en-GB";
  }

  function weekdays() {
    const monday = new Date(2026, 11, 14);
    return Array.from({ length: 7 }, (_, index) => {
      const day = new Date(monday);
      day.setDate(monday.getDate() + index);
      return day.toLocaleDateString(locale(), { weekday: "short" });
    });
  }

  function monthName(date: Date, short = false) {
    return date.toLocaleDateString(locale(), { month: short ? "short" : "long" });
  }

  const holidayCache = new Map<number, Map<string, string>>();

  function easterSunday(year: number) {
    const a = year % 19;
    const b = Math.floor(year / 100);
    const c = year % 100;
    const d = Math.floor(b / 4);
    const e = b % 4;
    const f = Math.floor((b + 8) / 25);
    const g = Math.floor((b - f + 1) / 3);
    const h = (19 * a + b - d - g + 15) % 30;
    const i = Math.floor(c / 4);
    const k = c % 4;
    const l = (32 + 2 * e + 2 * i - h - k) % 7;
    const m = Math.floor((a + 11 * h + 22 * l) / 451);
    const month = Math.floor((h + l - 7 * m + 114) / 31);
    const day = ((h + l - 7 * m + 114) % 31) + 1;
    return new Date(year, month - 1, day);
  }

  function holidayName(key: string) {
    const slovak = window.__nvI18n?.lang === "sk";
    const names: Record<string, [string, string]> = {
      republic: ["Deň vzniku Slovenskej republiky", "Day of the Establishment of the Slovak Republic"],
      epiphany: ["Zjavenie Pána", "Epiphany"],
      goodFriday: ["Veľký piatok", "Good Friday"],
      easterMonday: ["Veľkonočný pondelok", "Easter Monday"],
      labour: ["Sviatok práce", "Labour Day"],
      victory: ["Deň víťazstva nad fašizmom", "Victory over Fascism Day"],
      cyril: ["Sviatok svätého Cyrila a Metoda", "St Cyril and Methodius Day"],
      uprising: ["Výročie SNP", "Slovak National Uprising Anniversary"],
      constitution: ["Deň Ústavy Slovenskej republiky", "Constitution Day"],
      sorrow: ["Sedembolestná Panna Mária", "Our Lady of Sorrows"],
      saints: ["Sviatok všetkých svätých", "All Saints' Day"],
      freedom: ["Deň boja za slobodu a demokraciu", "Struggle for Freedom and Democracy Day"],
      christmasEve: ["Štedrý deň", "Christmas Eve"],
      christmas: ["Prvý sviatok vianočný", "Christmas Day"],
      stephen: ["Druhý sviatok vianočný", "St Stephen's Day"]
    };
    const pair = names[key];
    return pair ? pair[slovak ? 0 : 1] : key;
  }

  function holidaysFor(year: number) {
    const cached = holidayCache.get(year);
    if (cached) return cached;
    const easter = easterSunday(year);
    const goodFriday = new Date(easter);
    goodFriday.setDate(easter.getDate() - 2);
    const easterMonday = new Date(easter);
    easterMonday.setDate(easter.getDate() + 1);
    const days = new Map<string, string>();
    const add = (date: Date, key: string) => days.set(dateKey(date), holidayName(key));
    add(new Date(year, 0, 1), "republic");
    add(new Date(year, 0, 6), "epiphany");
    add(goodFriday, "goodFriday");
    add(easterMonday, "easterMonday");
    add(new Date(year, 4, 1), "labour");
    add(new Date(year, 4, 8), "victory");
    add(new Date(year, 6, 5), "cyril");
    add(new Date(year, 7, 29), "uprising");
    add(new Date(year, 8, 1), "constitution");
    add(new Date(year, 8, 15), "sorrow");
    add(new Date(year, 10, 1), "saints");
    add(new Date(year, 10, 17), "freedom");
    add(new Date(year, 11, 24), "christmasEve");
    add(new Date(year, 11, 25), "christmas");
    add(new Date(year, 11, 26), "stephen");
    holidayCache.set(year, days);
    return days;
  }

  function holidayOn(day: Date) {
    if (!state.holidays) return "";
    return holidaysFor(day.getFullYear()).get(dateKey(day)) || "";
  }

  type CalView = "week" | "month";

  type CalTag = { id?: string; name: string };

  type CalEvent = {
    id: string;
    title: string;
    start: string;
    end: string;
    description?: string | null;
    tags?: CalTag[];
    source?: string;
    externalUrl?: string | null;
    allDay?: boolean;
  };

  type CalDraft = {
    id: string | null;
    title: string;
    date: string;
    start: string;
    end: string;
    description: string;
    tags: string[];
    newTag: string;
  };

  type DraftPartial = {
    id?: string | null;
    title?: string;
    date: string;
    start?: string;
    end?: string;
    description?: string;
    tags?: string[];
  };

  type CalForm = HTMLFormElement & {
    title: HTMLInputElement;
    date: HTMLInputElement;
    start: HTMLInputElement;
    end: HTMLInputElement;
    description: HTMLTextAreaElement;
    newTag?: HTMLInputElement;
  };

  const state: {
    host: HTMLElement | null;
    view: CalView;
    cursor: Date;
    events: CalEvent[];
    tags: CalTag[];
    draft: CalDraft | null;
    google: CalEvent | null;
    holidays: boolean;
    error: string;
    loading: boolean;
  } = {
    host: null,
    view: localStorage.getItem("nv-cal-view") === "week" ? "week" : "month",
    cursor: startOfDay(new Date()),
    events: [],
    tags: [],
    draft: null,
    google: null,
    holidays: localStorage.getItem("nv-cal-holidays") !== "0",
    error: "",
    loading: false
  };

  function ico(name: string, className?: string) {
    return window.noteValutIcons?.svg(name, className) || "";
  }

  function startOfDay(date: Date) {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate());
  }

  function addDays(date: Date, days: number) {
    const next = new Date(date);
    next.setDate(next.getDate() + days);
    return next;
  }

  function startOfWeek(date: Date) {
    const day = (date.getDay() + 6) % 7;
    return addDays(startOfDay(date), -day);
  }

  function startOfMonth(date: Date) {
    return new Date(date.getFullYear(), date.getMonth(), 1);
  }

  function sameDay(a: Date, b: Date) {
    return a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate();
  }

  function pad(value: number) {
    return String(value).padStart(2, "0");
  }

  function dateKey(date: Date) {
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
  }

  function timeKey(date: Date) {
    return `${pad(date.getHours())}:${pad(date.getMinutes())}`;
  }

  function parseLocal(dateStr: string, timeStr: string) {
    return new Date(`${dateStr}T${timeStr}:00`);
  }

  function visibleRange() {
    if (state.view === "week") {
      const from = startOfWeek(state.cursor);
      return { from, to: addDays(from, 7) };
    }
    const from = startOfWeek(startOfMonth(state.cursor));
    return { from, to: addDays(from, 42) };
  }

  function eventsOn(day: Date) {
    const start = startOfDay(day).getTime();
    const end = addDays(day, 1).getTime();
    return state.events
      .filter((event) => new Date(event.start).getTime() < end && new Date(event.end).getTime() > start)
      .sort((a, b) => new Date(a.start).getTime() - new Date(b.start).getTime());
  }

  async function api(path: string, options?: RequestInit) {
    const response = await fetch(path, {
      credentials: "same-origin",
      headers: { "Content-Type": "application/json", ...(options?.headers || {}) },
      ...options
    });
    if (response.status === 204) return null;
    const text = await response.text();
    const data = text ? JSON.parse(text) as { errors?: string[]; error?: string } : null;
    if (!response.ok) {
      const message = data?.errors?.[0] || data?.error || window.nvT("js.calSave");
      throw new Error(window.nvErr(message));
    }
    return data;
  }

  async function loadEvents() {
    const range = visibleRange();
    state.loading = true;
    render();
    try {
      const query = new URLSearchParams({
        from: range.from.toISOString(),
        to: range.to.toISOString()
      });
      const [events, tags] = await Promise.all([
        api(`/api/events?${query}`) as Promise<CalEvent[]>,
        api("/api/tags") as Promise<CalTag[] | null>
      ]);
      state.events = events;
      state.tags = tags || [];
      state.error = "";
    } catch (error) {
      state.error = window.nvErr(error instanceof Error ? error.message : window.nvT("js.calLoad"));
      window.noteValutToast?.error(state.error);
    } finally {
      state.loading = false;
      render();
    }
  }

  function titleText() {
    if (state.view === "week") {
      const start = startOfWeek(state.cursor);
      const end = addDays(start, 6);
      const sameMonth = start.getMonth() === end.getMonth();
      return sameMonth
        ? `${start.getDate()}–${end.getDate()} ${monthName(start)} ${start.getFullYear()}`
        : `${start.getDate()} ${monthName(start, true)} – ${end.getDate()} ${monthName(end, true)} ${end.getFullYear()}`;
    }
    return `${monthName(state.cursor)} ${state.cursor.getFullYear()}`;
  }

  function openDraft(partial: DraftPartial) {
    state.google = null;
    state.draft = {
      id: partial.id || null,
      title: partial.title || "",
      date: partial.date,
      start: partial.start || "09:00",
      end: partial.end || "10:00",
      description: partial.description || "",
      tags: [...(partial.tags || [])],
      newTag: ""
    };
    state.error = "";
    render();
    (state.host?.querySelector("[data-cal-title]") as HTMLInputElement | null)?.focus();
  }

  function syncDraft(form: CalForm | null) {
    if (!state.draft || !form) return;
    state.draft.title = form.title.value;
    state.draft.date = form.date.value;
    state.draft.start = form.start.value;
    state.draft.end = form.end.value;
    state.draft.description = form.description.value;
    if (form.newTag) state.draft.newTag = form.newTag.value;
  }

  function draftFromEvent(event: CalEvent) {
    const start = new Date(event.start);
    const end = new Date(event.end);
    openDraft({
      id: event.id,
      title: event.title,
      date: dateKey(start),
      start: timeKey(start),
      end: timeKey(end),
      description: event.description || "",
      tags: (event.tags || []).map((tag) => tag.name)
    });
  }

  function closeDraft() {
    state.draft = null;
    state.google = null;
    state.error = "";
    render();
  }

  async function saveDraft(form: CalForm) {
    syncDraft(form);
    const title = form.title.value.trim();
    const date = form.date.value;
    const start = form.start.value;
    const end = form.end.value;
    const description = form.description.value.trim();
    if (!title) {
      state.error = window.nvT("js.titleRequired");
      window.noteValutToast?.error(state.error);
      render();
      return;
    }
    const startAt = parseLocal(date, start);
    const endAt = parseLocal(date, end);
    if (!(endAt > startAt)) {
      state.error = window.nvT("js.endAfter");
      window.noteValutToast?.error(state.error);
      render();
      return;
    }
    const payload = {
      title,
      start: startAt.toISOString(),
      end: endAt.toISOString(),
      description: description || null,
      tags: [...(state.draft?.tags || [])]
    };
    try {
      if (state.draft?.id) {
        await api(`/api/events/${state.draft.id}`, { method: "PUT", body: JSON.stringify(payload) });
      } else {
        await api("/api/events", { method: "POST", body: JSON.stringify({ ...payload, taskId: null, noteId: null }) });
      }
      const updated = Boolean(state.draft?.id);
      state.draft = null;
      await loadEvents();
      window.noteValutToast?.success({
        message: updated ? window.nvT("js.eventUpdated") : window.nvT("js.eventSaved"),
        detail: title
      });
    } catch (error) {
      state.error = window.nvErr(error instanceof Error ? error.message : window.nvT("js.calSave"));
      window.noteValutToast?.error(state.error);
      render();
    }
  }

  async function deleteDraft() {
    const id = state.draft?.id;
    if (!id) return;
    const ok = await window.noteValut.confirm({
      title: window.nvT("js.deleteEvent"),
      body: window.nvT("js.eventLeaves", state.draft?.title || window.nvT("js.thisEvent")),
      detail: window.nvT("js.eventTags")
    });
    if (!ok) return;
    try {
      await api(`/api/events/${id}`, { method: "DELETE" });
      state.draft = null;
      await loadEvents();
      window.noteValutToast?.success(window.nvT("js.eventDeleted"));
    } catch (error) {
      state.error = window.nvErr(error instanceof Error ? error.message : window.nvT("js.calSave"));
      window.noteValutToast?.error(state.error);
      render();
    }
  }

  function shift(step: number) {
    if (state.view === "week") state.cursor = addDays(state.cursor, step * 7);
    else state.cursor = new Date(state.cursor.getFullYear(), state.cursor.getMonth() + step, 1);
    void loadEvents();
  }

  function renderMonth() {
    const range = visibleRange();
    const today = startOfDay(new Date());
    let html = `<div class="nv-cal-month">`;
    for (let i = 0; i < 42; i++) {
      const day = addDays(range.from, i);
      const outside = day.getMonth() !== state.cursor.getMonth();
      const items = eventsOn(day);
      const holiday = holidayOn(day);
      const room = holiday ? 2 : 3;
      html += `<button type="button" class="nv-cal-day${outside ? " is-outside" : ""}${sameDay(day, today) ? " is-today" : ""}${holiday ? " is-holiday" : ""}" data-cal-day="${dateKey(day)}">
        <span class="nv-cal-num">${day.getDate()}</span>
        <span class="nv-cal-events">`;
      if (holiday) html += `<span class="nv-cal-holiday" data-cal-holiday="${dateKey(day)}">${escapeHtml(holiday)}</span>`;
      items.slice(0, room).forEach((event) => {
        const start = new Date(event.start);
        html += `<span class="nv-cal-chip${event.source === "google" ? " is-google" : ""}" data-cal-event="${event.id}"><small>${event.allDay ? window.nvT("js.allDay") : timeKey(start)}</small>${escapeHtml(event.title)}</span>`;
      });
      if (items.length > room) html += `<span class="nv-cal-more">${window.nvT("js.more", items.length - room)}</span>`;
      html += `</span></button>`;
    }
    html += `</div>`;
    return html;
  }

  function renderWeek() {
    const start = startOfWeek(state.cursor);
    const today = startOfDay(new Date());
    const names = weekdays();
    let head = `<div class="nv-cal-week-head"><span></span>`;
    for (let i = 0; i < 7; i++) {
      const day = addDays(start, i);
      const holiday = holidayOn(day);
      head += `<button type="button" class="nv-cal-week-day${sameDay(day, today) ? " is-today" : ""}${holiday ? " is-holiday" : ""}" data-cal-day="${dateKey(day)}"><small>${names[i]}</small><strong>${day.getDate()}</strong>${holiday ? `<em>${escapeHtml(holiday)}</em>` : ""}</button>`;
    }
    head += `</div>`;
    let body = `<div class="nv-cal-week-body"><div class="nv-cal-hours">`;
    for (let hour = 0; hour < 24; hour++) body += `<span>${pad(hour)}:00</span>`;
    body += `</div>`;
    for (let i = 0; i < 7; i++) {
      const day = addDays(start, i);
      body += `<div class="nv-cal-col" data-cal-day="${dateKey(day)}">`;
      for (let hour = 0; hour < 24; hour++) body += `<button type="button" class="nv-cal-slot" data-cal-slot="${dateKey(day)}T${pad(hour)}:00" aria-label="${window.nvT("js.addEvent")}"></button>`;
      eventsOn(day).forEach((event) => {
        const from = new Date(event.start);
        const to = new Date(event.end);
        const dayStart = startOfDay(day);
        const topMin = Math.max(0, (from.getTime() - dayStart.getTime()) / 60000);
        const endMin = Math.min(24 * 60, (to.getTime() - dayStart.getTime()) / 60000);
        const top = (topMin / 60) * hourHeight;
        const height = Math.max(22, ((endMin - topMin) / 60) * hourHeight - 2);
        body += `<button type="button" class="nv-cal-block${event.source === "google" ? " is-google" : ""}" data-cal-event="${event.id}" style="top:${top}px;height:${height}px"><small>${event.allDay ? window.nvT("js.allDay") : `${timeKey(from)}–${timeKey(to)}`}</small><strong>${escapeHtml(event.title)}</strong></button>`;
      });
      body += `</div>`;
    }
    body += `</div>`;
    return `<div class="nv-cal-week">${head}${body}</div>`;
  }

  function renderGoogle(event: CalEvent) {
    const start = new Date(event.start);
    const end = new Date(event.end);
    const when = event.allDay
      ? window.nvT("js.allDay")
      : `${dateKey(start)} · ${timeKey(start)}–${timeKey(end)}`;
    const link = event.externalUrl
      ? `<a class="nv-cal-save" href="${escapeAttr(event.externalUrl)}" target="_blank" rel="noreferrer">${window.nvT("js.openGoogle")}</a>`
      : "";
    return `<aside class="nv-cal-panel" role="dialog" aria-label="${window.nvT("js.googleEvent")}">
      <div class="nv-cal-panel-head">
        <h2>${escapeHtml(event.title)}</h2>
        <button type="button" class="nv-cal-icon" data-cal-close aria-label="${window.nvT("js.close")}">${ico("x")}</button>
      </div>
      <p class="nv-cal-kicker">${window.nvT("js.googleEvent")}</p>
      <p>${escapeHtml(when)}</p>
      ${event.description ? `<p>${escapeHtml(event.description)}</p>` : ""}
      <p class="nv-cal-kicker">${window.nvT("js.googleReadOnly")}</p>
      <div class="nv-cal-panel-actions">${link}<button type="button" data-cal-close>${window.nvT("js.close")}</button></div>
    </aside>`;
  }

  function renderPanel() {
    if (state.google) return renderGoogle(state.google);
    if (!state.draft) return "";
    const editing = Boolean(state.draft.id);
    return `<aside class="nv-cal-panel" role="dialog" aria-label="${editing ? window.nvT("js.editEvent") : window.nvT("js.newEvent")}">
      <form data-cal-form>
        <div class="nv-cal-panel-head">
          <h2>${editing ? window.nvT("js.editEvent") : window.nvT("js.newEvent")}</h2>
          <button type="button" class="nv-cal-icon" data-cal-close aria-label="${window.nvT("js.close")}">${ico("x")}</button>
        </div>
        ${state.error ? `<p class="nv-error" role="alert">${escapeHtml(state.error)}</p>` : ""}
        <label>${window.nvT("js.title")}<input data-cal-title name="title" maxlength="200" value="${escapeAttr(state.draft.title)}" placeholder="${window.nvT("js.writeTitle")}"></label>
        <label>${window.nvT("js.date")}<input name="date" type="date" value="${escapeAttr(state.draft.date)}"></label>
        <p><a href="/daily/${escapeAttr(state.draft.date)}">${window.nvT("js.dailyOpen")}</a></p>
        <div class="nv-cal-times">
          <label>${window.nvT("js.start")}<input name="start" type="time" value="${escapeAttr(state.draft.start)}"></label>
          <label>${window.nvT("js.end")}<input name="end" type="time" value="${escapeAttr(state.draft.end)}"></label>
        </div>
        <label>${window.nvT("js.notes")}<textarea name="description" rows="5" maxlength="4000" placeholder="${window.nvT("js.addDetails")}">${escapeHtml(state.draft.description)}</textarea></label>
        <div class="nv-cal-tagpick">
          <span>${window.nvT("js.tags")}</span>
          <div class="nv-cal-tags">${renderTagChoices()}</div>
          <div class="nv-cal-times">
            <input name="newTag" maxlength="40" placeholder="${window.nvT("js.newTag")}" value="${escapeAttr(state.draft.newTag || "")}">
            <button type="button" data-cal-add-tag>${window.nvT("js.add")}</button>
          </div>
        </div>
        <div class="nv-cal-panel-actions">
          ${editing ? `<button type="button" class="nv-cal-danger" data-cal-delete>${window.nvT("js.delete")}</button>` : `<span></span>`}
          <button type="submit" class="nv-cal-save">${window.nvT("js.save")}</button>
        </div>
      </form>
    </aside>`;
  }

  function renderTagChoices() {
    const selected = new Set((state.draft?.tags || []).map((name) => name.toLowerCase()));
    const names = [...state.tags.map((tag) => tag.name)];
    (state.draft?.tags || []).forEach((name) => {
      if (!names.some((item) => item.toLowerCase() === name.toLowerCase())) names.push(name);
    });
    if (names.length === 0) return `<span class="nv-cal-kicker">${window.nvT("js.noTags")}</span>`;
    return names.map((name) => `<button type="button" class="${selected.has(name.toLowerCase()) ? "on" : ""}" data-cal-tag="${escapeAttr(name)}">${escapeHtml(name)}</button>`).join("");
  }

  function toggleDraftTag(name: string) {
    if (!state.draft) return;
    const index = state.draft.tags.findIndex((item) => item.toLowerCase() === name.toLowerCase());
    if (index >= 0) state.draft.tags.splice(index, 1);
    else if (state.draft.tags.length < 12) state.draft.tags.push(name);
    render();
    (state.host?.querySelector("[data-cal-title]") as HTMLInputElement | null)?.focus();
  }

  function addDraftTag() {
    if (!state.draft) return;
    const form = state.host?.querySelector("[data-cal-form]") as CalForm | null;
    syncDraft(form);
    const name = (state.draft.newTag || "").trim();
    if (!name) return;
    if (name.length > 40) {
      state.error = window.nvT("js.tagMax");
      window.noteValutToast?.error(state.error);
      render();
      return;
    }
    if (!state.draft.tags.some((item) => item.toLowerCase() === name.toLowerCase())) {
      if (state.draft.tags.length >= 12) {
        state.error = window.nvT("js.tagCount");
        window.noteValutToast?.error(state.error);
        render();
        return;
      }
      state.draft.tags.push(name);
    }
    state.draft.newTag = "";
    state.error = "";
    render();
  }

  function escapeHtml(value: string) {
    return String(value || "").replace(/[&<>"']/g, (char) => ({
      "&": "&amp;",
      "<": "&lt;",
      ">": "&gt;",
      '"': "&quot;",
      "'": "&#39;"
    }[char] || char));
  }

  function escapeAttr(value: string) {
    return escapeHtml(value);
  }

  function render() {
    if (!state.host) return;
    const panelError = state.draft ? "" : state.error;
    const scrollTop = state.host.querySelector(".nv-cal-week-body")?.scrollTop;
    state.host.innerHTML = `
      <header class="nv-cal-bar">
        <div>
          <p class="nv-cal-kicker">${window.nvT("js.calendar")}</p>
          <h1>${titleText()}</h1>
        </div>
        <div class="nv-cal-tools">
          <div class="nv-cal-switch" role="tablist" aria-label="${window.nvT("js.calendarView")}">
            <button type="button" role="tab" aria-selected="${state.view === "month"}" data-cal-view="month">${window.nvT("js.month")}</button>
            <button type="button" role="tab" aria-selected="${state.view === "week"}" data-cal-view="week">${window.nvT("js.week")}</button>
          </div>
          <button type="button" data-cal-prev aria-label="${window.nvT("js.previous")}">${ico("chevron-left")}</button>
          <button type="button" data-cal-today>${window.nvT("js.today")}</button>
          <button type="button" data-cal-daily>${window.nvT("js.daily")}</button>
          <button type="button" data-cal-next aria-label="${window.nvT("js.next")}">${ico("chevron-right")}</button>
          <button type="button" class="nv-cal-holiday-toggle${state.holidays ? " on" : ""}" data-cal-holidays aria-pressed="${state.holidays}">${window.nvT("js.holidays")}</button>
          <button type="button" class="nv-cal-new" data-cal-new>${ico("plus")} ${window.nvT("js.newEvent")}</button>
        </div>
      </header>
      ${panelError ? `<p class="nv-error nv-banner" role="alert">${escapeHtml(panelError)}</p>` : ""}
      <div class="nv-cal-board${state.loading ? " is-loading" : ""}">
        ${state.view === "week" ? renderWeek() : `<div class="nv-cal-dow">${weekdays().map((day) => `<span>${day}</span>`).join("")}</div>${renderMonth()}`}
      </div>
      ${renderPanel()}`;
    if (state.view === "week") {
      const body = state.host.querySelector(".nv-cal-week-body");
      if (body) body.scrollTop = scrollTop ?? 7 * hourHeight;
    }
  }

  function onClick(event: Event) {
    const mouse = event as MouseEvent;
    const target = (mouse.target as Element | null)?.closest("button, [data-cal-event]") as HTMLElement | null;
    if (!target || !state.host?.contains(target)) return;
    if (target.matches("[data-cal-prev]")) return shift(-1);
    if (target.matches("[data-cal-next]")) return shift(1);
    if (target.matches("[data-cal-today]")) {
      state.cursor = startOfDay(new Date());
      return void loadEvents();
    }
    if (target.matches("[data-cal-daily]")) {
      window.location.href = "/daily";
      return;
    }
    if (target.dataset.calView) {
      state.view = target.dataset.calView === "week" ? "week" : "month";
      localStorage.setItem("nv-cal-view", state.view);
      return void loadEvents();
    }
    if (target.matches("[data-cal-holidays]")) {
      state.holidays = !state.holidays;
      localStorage.setItem("nv-cal-holidays", state.holidays ? "1" : "0");
      render();
      return;
    }
    if (target.matches("[data-cal-new]")) {
      return openDraft({ date: dateKey(state.cursor) });
    }
    if (target.matches("[data-cal-close]")) return closeDraft();
    if (target.matches("[data-cal-delete]")) return void deleteDraft();
    if (target.dataset.calTag) return toggleDraftTag(target.dataset.calTag);
    if (target.matches("[data-cal-add-tag]")) return addDraftTag();
    const eventId = target.dataset.calEvent || target.closest("[data-cal-event]")?.getAttribute("data-cal-event");
    if (eventId) {
      event.stopPropagation();
      const found = state.events.find((item) => item.id === eventId);
      if (found?.source === "google") {
        state.draft = null;
        state.google = found;
        render();
        return;
      }
      if (found) draftFromEvent(found);
      return;
    }
    if (target.dataset.calSlot) {
      const [date, time] = target.dataset.calSlot.split("T");
      const hour = Number(time.slice(0, 2));
      return openDraft({ date, start: time, end: hour >= 23 ? "23:59" : `${pad(hour + 1)}:00` });
    }
    if (target.dataset.calDay) {
      openDraft({ date: target.dataset.calDay });
    }
  }

  function onSubmit(event: Event) {
    const form = event.target as HTMLElement;
    if (!form.matches("[data-cal-form]")) return;
    event.preventDefault();
    void saveDraft(form as CalForm);
  }

  function onInput(event: Event) {
    const form = (event.target as Element | null)?.closest("[data-cal-form]") as CalForm | null;
    if (form) syncDraft(form);
  }

  function onKey(event: KeyboardEvent) {
    if (event.key === "Escape" && (state.draft || state.google)) closeDraft();
  }

  function mountCalendar() {
    const host = document.querySelector("[data-calendar]") as HTMLElement | null;
    if (!host) return false;
    if (state.host !== host) {
      unmountCalendar();
      state.host = host;
      host.addEventListener("click", onClick);
      host.addEventListener("submit", onSubmit);
      host.addEventListener("input", onInput);
      window.addEventListener("keydown", onKey);
    }
    if (host.querySelector(".nv-cal-bar")) return true;
    render();
    void loadEvents();
    return true;
  }

  function unmountCalendar() {
    if (!state.host) return;
    state.host.removeEventListener("click", onClick);
    state.host.removeEventListener("submit", onSubmit);
    state.host.removeEventListener("input", onInput);
    window.removeEventListener("keydown", onKey);
    state.host.dataset.ready = "";
    state.host = null;
    state.draft = null;
    state.google = null;
  }

  function reloadCalendar() {
    if (!state.host) return false;
    void loadEvents();
    return true;
  }

  window.noteValut = window.noteValut || ({} as NoteValutApi);
  window.noteValut.mountCalendar = mountCalendar;
  window.noteValut.unmountCalendar = unmountCalendar;
  window.noteValut.reloadCalendar = reloadCalendar;

  const observer = new MutationObserver(() => {
    if (document.querySelector("[data-calendar]")) mountCalendar();
  });
  observer.observe(document.documentElement, { childList: true, subtree: true });
})();
