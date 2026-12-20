(function () {
  const weekdays = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];
  const monthNames = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
  const hourHeight = 48;

  const state = {
    host: null,
    view: localStorage.getItem("nv-cal-view") === "week" ? "week" : "month",
    cursor: startOfDay(new Date()),
    events: [],
    draft: null,
    error: "",
    loading: false
  };

  function ico(name, className) {
    return window.noteValutIcons?.svg(name, className) || "";
  }

  function startOfDay(date) {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate());
  }

  function addDays(date, days) {
    const next = new Date(date);
    next.setDate(next.getDate() + days);
    return next;
  }

  function startOfWeek(date) {
    const day = (date.getDay() + 6) % 7;
    return addDays(startOfDay(date), -day);
  }

  function startOfMonth(date) {
    return new Date(date.getFullYear(), date.getMonth(), 1);
  }

  function sameDay(a, b) {
    return a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate();
  }

  function pad(value) {
    return String(value).padStart(2, "0");
  }

  function dateKey(date) {
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
  }

  function timeKey(date) {
    return `${pad(date.getHours())}:${pad(date.getMinutes())}`;
  }

  function parseLocal(dateStr, timeStr) {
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

  function eventsOn(day) {
    const start = startOfDay(day).getTime();
    const end = addDays(day, 1).getTime();
    return state.events
      .filter((event) => new Date(event.start).getTime() < end && new Date(event.end).getTime() > start)
      .sort((a, b) => new Date(a.start) - new Date(b.start));
  }

  async function api(path, options) {
    const response = await fetch(path, {
      credentials: "same-origin",
      headers: { "Content-Type": "application/json", ...(options?.headers || {}) },
      ...options
    });
    if (response.status === 204) return null;
    const text = await response.text();
    const data = text ? JSON.parse(text) : null;
    if (!response.ok) {
      const message = data?.errors?.[0] || data?.error || "The calendar could not save that.";
      throw new Error(message);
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
      state.events = await api(`/api/events?${query}`);
      state.error = "";
    } catch (error) {
      state.error = error.message || "The calendar could not load.";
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
        ? `${start.getDate()}–${end.getDate()} ${monthNames[start.getMonth()]} ${start.getFullYear()}`
        : `${start.getDate()} ${monthNames[start.getMonth()].slice(0, 3)} – ${end.getDate()} ${monthNames[end.getMonth()].slice(0, 3)} ${end.getFullYear()}`;
    }
    return `${monthNames[state.cursor.getMonth()]} ${state.cursor.getFullYear()}`;
  }

  function openDraft(partial) {
    state.draft = {
      id: partial.id || null,
      title: partial.title || "",
      date: partial.date,
      start: partial.start || "09:00",
      end: partial.end || "10:00",
      description: partial.description || ""
    };
    state.error = "";
    render();
    state.host?.querySelector("[data-cal-title]")?.focus();
  }

  function syncDraft(form) {
    if (!state.draft || !form) return;
    state.draft.title = form.title.value;
    state.draft.date = form.date.value;
    state.draft.start = form.start.value;
    state.draft.end = form.end.value;
    state.draft.description = form.description.value;
  }

  function draftFromEvent(event) {
    const start = new Date(event.start);
    const end = new Date(event.end);
    openDraft({
      id: event.id,
      title: event.title,
      date: dateKey(start),
      start: timeKey(start),
      end: timeKey(end),
      description: event.description || ""
    });
  }

  function closeDraft() {
    state.draft = null;
    state.error = "";
    render();
  }

  async function saveDraft(form) {
    syncDraft(form);
    const title = form.title.value.trim();
    const date = form.date.value;
    const start = form.start.value;
    const end = form.end.value;
    const description = form.description.value.trim();
    if (!title) {
      state.error = "Title is required.";
      window.noteValutToast?.error(state.error);
      render();
      return;
    }
    const startAt = parseLocal(date, start);
    const endAt = parseLocal(date, end);
    if (!(endAt > startAt)) {
      state.error = "End time must be after start.";
      window.noteValutToast?.error(state.error);
      render();
      return;
    }
    const payload = {
      title,
      start: startAt.toISOString(),
      end: endAt.toISOString(),
      description: description || null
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
      window.noteValutToast?.success(updated ? "Event updated" : "Event saved");
    } catch (error) {
      state.error = error.message;
      window.noteValutToast?.error(state.error);
      render();
    }
  }

  async function deleteDraft() {
    if (!state.draft?.id) return;
    if (!window.confirm("Delete this event?")) return;
    try {
      await api(`/api/events/${state.draft.id}`, { method: "DELETE" });
      state.draft = null;
      await loadEvents();
      window.noteValutToast?.success("Event deleted");
    } catch (error) {
      state.error = error.message;
      window.noteValutToast?.error(state.error);
      render();
    }
  }

  function shift(step) {
    if (state.view === "week") state.cursor = addDays(state.cursor, step * 7);
    else state.cursor = new Date(state.cursor.getFullYear(), state.cursor.getMonth() + step, 1);
    loadEvents();
  }

  function renderMonth() {
    const range = visibleRange();
    const today = startOfDay(new Date());
    let html = `<div class="nv-cal-month">`;
    for (let i = 0; i < 42; i++) {
      const day = addDays(range.from, i);
      const outside = day.getMonth() !== state.cursor.getMonth();
      const items = eventsOn(day);
      html += `<button type="button" class="nv-cal-day${outside ? " is-outside" : ""}${sameDay(day, today) ? " is-today" : ""}" data-cal-day="${dateKey(day)}">
        <span class="nv-cal-num">${day.getDate()}</span>
        <span class="nv-cal-events">`;
      items.slice(0, 3).forEach((event) => {
        const start = new Date(event.start);
        html += `<span class="nv-cal-chip" data-cal-event="${event.id}"><small>${timeKey(start)}</small>${escapeHtml(event.title)}</span>`;
      });
      if (items.length > 3) html += `<span class="nv-cal-more">${items.length - 3} more</span>`;
      html += `</span></button>`;
    }
    html += `</div>`;
    return html;
  }

  function renderWeek() {
    const start = startOfWeek(state.cursor);
    const today = startOfDay(new Date());
    let head = `<div class="nv-cal-week-head"><span></span>`;
    for (let i = 0; i < 7; i++) {
      const day = addDays(start, i);
      head += `<button type="button" class="nv-cal-week-day${sameDay(day, today) ? " is-today" : ""}" data-cal-day="${dateKey(day)}"><small>${weekdays[i]}</small><strong>${day.getDate()}</strong></button>`;
    }
    head += `</div>`;
    let body = `<div class="nv-cal-week-body"><div class="nv-cal-hours">`;
    for (let hour = 0; hour < 24; hour++) body += `<span>${pad(hour)}:00</span>`;
    body += `</div>`;
    for (let i = 0; i < 7; i++) {
      const day = addDays(start, i);
      body += `<div class="nv-cal-col" data-cal-day="${dateKey(day)}">`;
      for (let hour = 0; hour < 24; hour++) body += `<button type="button" class="nv-cal-slot" data-cal-slot="${dateKey(day)}T${pad(hour)}:00" aria-label="Add event"></button>`;
      eventsOn(day).forEach((event) => {
        const from = new Date(event.start);
        const to = new Date(event.end);
        const dayStart = startOfDay(day);
        const topMin = Math.max(0, (from - dayStart) / 60000);
        const endMin = Math.min(24 * 60, (to - dayStart) / 60000);
        const top = (topMin / 60) * hourHeight;
        const height = Math.max(22, ((endMin - topMin) / 60) * hourHeight - 2);
        body += `<button type="button" class="nv-cal-block" data-cal-event="${event.id}" style="top:${top}px;height:${height}px"><small>${timeKey(from)}–${timeKey(to)}</small><strong>${escapeHtml(event.title)}</strong></button>`;
      });
      body += `</div>`;
    }
    body += `</div>`;
    return `<div class="nv-cal-week">${head}${body}</div>`;
  }

  function renderPanel() {
    if (!state.draft) return "";
    const editing = Boolean(state.draft.id);
    return `<aside class="nv-cal-panel" role="dialog" aria-label="${editing ? "Edit event" : "New event"}">
      <form data-cal-form>
        <div class="nv-cal-panel-head">
          <h2>${editing ? "Edit event" : "New event"}</h2>
          <button type="button" class="nv-cal-icon" data-cal-close aria-label="Close">${ico("x")}</button>
        </div>
        ${state.error ? `<p class="nv-error" role="alert">${escapeHtml(state.error)}</p>` : ""}
        <label>Title<input data-cal-title name="title" maxlength="200" value="${escapeAttr(state.draft.title)}" placeholder="Write a title"></label>
        <label>Date<input name="date" type="date" value="${escapeAttr(state.draft.date)}"></label>
        <div class="nv-cal-times">
          <label>Start<input name="start" type="time" value="${escapeAttr(state.draft.start)}"></label>
          <label>End<input name="end" type="time" value="${escapeAttr(state.draft.end)}"></label>
        </div>
        <label>Notes<textarea name="description" rows="5" maxlength="4000" placeholder="Add details">${escapeHtml(state.draft.description)}</textarea></label>
        <div class="nv-cal-panel-actions">
          ${editing ? `<button type="button" class="nv-cal-danger" data-cal-delete>Delete</button>` : `<span></span>`}
          <button type="submit" class="nv-cal-save">Save</button>
        </div>
      </form>
    </aside>`;
  }

  function escapeHtml(value) {
    return String(value || "").replace(/[&<>"']/g, (char) => ({
      "&": "&amp;",
      "<": "&lt;",
      ">": "&gt;",
      '"': "&quot;",
      "'": "&#39;"
    }[char]));
  }

  function escapeAttr(value) {
    return escapeHtml(value);
  }

  function render() {
    if (!state.host) return;
    const panelError = state.draft ? "" : state.error;
    const scrollTop = state.host.querySelector(".nv-cal-week-body")?.scrollTop;
    state.host.innerHTML = `
      <header class="nv-cal-bar">
        <div>
          <p class="nv-cal-kicker">Calendar</p>
          <h1>${titleText()}</h1>
        </div>
        <div class="nv-cal-tools">
          <div class="nv-cal-switch" role="tablist" aria-label="Calendar view">
            <button type="button" role="tab" aria-selected="${state.view === "month"}" data-cal-view="month">Month</button>
            <button type="button" role="tab" aria-selected="${state.view === "week"}" data-cal-view="week">Week</button>
          </div>
          <button type="button" data-cal-prev aria-label="Previous">${ico("chevron-left")}</button>
          <button type="button" data-cal-today>Today</button>
          <button type="button" data-cal-next aria-label="Next">${ico("chevron-right")}</button>
          <button type="button" class="nv-cal-new" data-cal-new>${ico("plus")} New event</button>
        </div>
      </header>
      ${panelError ? `<p class="nv-error nv-banner" role="alert">${escapeHtml(panelError)}</p>` : ""}
      <div class="nv-cal-board${state.loading ? " is-loading" : ""}">
        ${state.view === "week" ? renderWeek() : `<div class="nv-cal-dow">${weekdays.map((day) => `<span>${day}</span>`).join("")}</div>${renderMonth()}`}
      </div>
      ${renderPanel()}`;
    if (state.view === "week") {
      const body = state.host.querySelector(".nv-cal-week-body");
      if (body) body.scrollTop = scrollTop ?? 7 * hourHeight;
    }
  }

  function onClick(event) {
    const target = event.target.closest("button, [data-cal-event]");
    if (!target || !state.host?.contains(target)) return;
    if (target.matches("[data-cal-prev]")) return shift(-1);
    if (target.matches("[data-cal-next]")) return shift(1);
    if (target.matches("[data-cal-today]")) {
      state.cursor = startOfDay(new Date());
      return loadEvents();
    }
    if (target.dataset.calView) {
      state.view = target.dataset.calView;
      localStorage.setItem("nv-cal-view", state.view);
      return loadEvents();
    }
    if (target.matches("[data-cal-new]")) {
      return openDraft({ date: dateKey(state.cursor) });
    }
    if (target.matches("[data-cal-close]")) return closeDraft();
    if (target.matches("[data-cal-delete]")) return deleteDraft();
    const eventId = target.dataset.calEvent || target.closest("[data-cal-event]")?.dataset.calEvent;
    if (eventId) {
      event.stopPropagation();
      const found = state.events.find((item) => item.id === eventId);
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

  function onSubmit(event) {
    if (!event.target.matches("[data-cal-form]")) return;
    event.preventDefault();
    saveDraft(event.target);
  }

  function onInput(event) {
    if (event.target.closest("[data-cal-form]")) syncDraft(event.target.closest("[data-cal-form]"));
  }

  function onKey(event) {
    if (event.key === "Escape" && state.draft) closeDraft();
  }

  function mountCalendar() {
    const host = document.querySelector("[data-calendar]");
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
    loadEvents();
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
  }

  window.noteValut = window.noteValut || {};
  window.noteValut.mountCalendar = mountCalendar;
  window.noteValut.unmountCalendar = unmountCalendar;

  const observer = new MutationObserver(() => {
    if (document.querySelector("[data-calendar]")) mountCalendar();
  });
  observer.observe(document.documentElement, { childList: true, subtree: true });
})();
