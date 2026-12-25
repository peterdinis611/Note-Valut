type ClipResult = File | null;

type CaptureVideo = HTMLVideoElement & {
  captureStream?: () => MediaStream;
  mozCaptureStream?: () => MediaStream;
};

type Segment = {
  id: string;
  start: number;
  end: number;
};

const speeds = [0.5, 1, 1.5, 2];
const frameStep = 1 / 30;
const minSpan = 0.2;

const clips = {
  offer,
  fromUrl
};

window.noteValutClip = clips;

function offer(file: File) {
  return openClipper(file, file.name, true);
}

async function fromUrl(url: string, fileName: string) {
  const response = await fetch(url, { credentials: "same-origin" });
  if (!response.ok) throw new Error(window.nvT("js.fileOpen"));
  const blob = await response.blob();
  const file = new File([blob], fileName, { type: blob.type || "video/mp4" });
  return openClipper(file, fileName, false);
}

function openClipper(file: File, fileName: string, allowWhole: boolean) {
  return new Promise<ClipResult>((resolve) => {
    const url = URL.createObjectURL(file);
    const root = document.createElement("div");
    root.className = "nv-clip";
    root.setAttribute("role", "dialog");
    root.setAttribute("aria-modal", "true");
    root.setAttribute("aria-label", window.nvT("clip.title"));
    root.innerHTML = `
      <div class="nv-clip-bench">
        <header class="nv-clip-head">
          <div>
            <p class="nv-clip-kicker">${escapeHtml(window.nvT("clip.kicker"))}</p>
            <h2></h2>
          </div>
          <button type="button" class="nv-clip-close" data-clip-cancel></button>
        </header>
        <div class="nv-clip-scroll">
          <div class="nv-clip-stage">
            <video playsinline preload="auto"></video>
            <div class="nv-clip-hud">
              <output data-clip-now>0:00.00</output>
              <span data-clip-kept>0:00.0</span>
            </div>
            <p class="nv-clip-fail" hidden></p>
          </div>
          <div class="nv-clip-timeline" data-clip-timeline>
            <div class="nv-clip-strip" aria-hidden="true"></div>
            <div class="nv-clip-shade" data-clip-shade></div>
            <div class="nv-clip-track">
              <div class="nv-clip-ranges" data-clip-ranges></div>
              <input type="range" data-clip-in min="0" max="0" step="0.01" value="0" />
              <input type="range" data-clip-out min="0" max="0" step="0.01" value="0" />
              <i data-clip-playhead></i>
            </div>
          </div>
          <div class="nv-clip-times">
            <label>${escapeHtml(window.nvT("clip.in"))} <output data-clip-in-label>0:00.0</output></label>
            <strong data-clip-span>0:00.0</strong>
            <label>${escapeHtml(window.nvT("clip.out"))} <output data-clip-out-label>0:00.0</output></label>
          </div>
          <div class="nv-clip-transport" data-clip-transport></div>
          <div class="nv-clip-edit">
            <button type="button" data-clip-set-in></button>
            <button type="button" data-clip-set-out></button>
            <button type="button" data-clip-preview></button>
            <button type="button" data-clip-play-kept></button>
            <button type="button" data-clip-split></button>
            <button type="button" data-clip-drop></button>
            <button type="button" data-clip-keep></button>
            <button type="button" data-clip-undo></button>
            <button type="button" data-clip-reset></button>
          </div>
          <div class="nv-clip-segs" data-clip-segs></div>
          <div class="nv-clip-export">
            <label>
              <span>${escapeHtml(window.nvT("clip.name"))}</span>
              <input type="text" data-clip-name maxlength="80" />
            </label>
            <label class="nv-clip-check">
              <input type="checkbox" data-clip-mute-export />
              <span>${escapeHtml(window.nvT("clip.muteExport"))}</span>
            </label>
            <p data-clip-estimate></p>
          </div>
          <p class="nv-clip-status" data-clip-status></p>
          <p class="nv-clip-keys">${escapeHtml(window.nvT("clip.keys"))}</p>
          <div class="nv-clip-progress" hidden><i></i></div>
        </div>
        <footer class="nv-clip-actions">
          <button type="button" class="nv-ghost" data-clip-cancel></button>
          <button type="button" class="nv-ghost" data-clip-whole ${allowWhole ? "" : "hidden"}></button>
          <button type="button" class="nv-btn" data-clip-save></button>
        </footer>
      </div>
    `;

    const title = root.querySelector("h2");
    if (title) title.textContent = fileName;
    const video = root.querySelector("video");
    const fail = root.querySelector(".nv-clip-fail");
    const strip = root.querySelector(".nv-clip-strip");
    const timeline = root.querySelector("[data-clip-timeline]");
    const ranges = root.querySelector("[data-clip-ranges]");
    const inHandle = root.querySelector("[data-clip-in]");
    const outHandle = root.querySelector("[data-clip-out]");
    const playhead = root.querySelector("[data-clip-playhead]");
    const inLabel = root.querySelector("[data-clip-in-label]");
    const outLabel = root.querySelector("[data-clip-out-label]");
    const span = root.querySelector("[data-clip-span]");
    const nowLabel = root.querySelector("[data-clip-now]");
    const keptLabel = root.querySelector("[data-clip-kept]");
    const status = root.querySelector("[data-clip-status]");
    const progress = root.querySelector(".nv-clip-progress");
    const progressBar = progress?.querySelector("i");
    const transport = root.querySelector("[data-clip-transport]");
    const segsHost = root.querySelector("[data-clip-segs]");
    const nameInput = root.querySelector("[data-clip-name]");
    const muteExport = root.querySelector("[data-clip-mute-export]");
    const estimate = root.querySelector("[data-clip-estimate]");
    const setIn = root.querySelector("[data-clip-set-in]");
    const setOut = root.querySelector("[data-clip-set-out]");
    const preview = root.querySelector("[data-clip-preview]");
    const playKept = root.querySelector("[data-clip-play-kept]");
    const splitBtn = root.querySelector("[data-clip-split]");
    const dropBtn = root.querySelector("[data-clip-drop]");
    const keepBtn = root.querySelector("[data-clip-keep]");
    const undoBtn = root.querySelector("[data-clip-undo]");
    const resetBtn = root.querySelector("[data-clip-reset]");
    const closeBtn = root.querySelector(".nv-clip-close");
    const cancelBtns = root.querySelectorAll("[data-clip-cancel]");
    const wholeBtn = root.querySelector("[data-clip-whole]");
    const saveBtn = root.querySelector("[data-clip-save]");

    if (
      !(video instanceof HTMLVideoElement) ||
      !(inHandle instanceof HTMLInputElement) ||
      !(outHandle instanceof HTMLInputElement) ||
      !(setIn instanceof HTMLButtonElement) ||
      !(setOut instanceof HTMLButtonElement) ||
      !(preview instanceof HTMLButtonElement) ||
      !(playKept instanceof HTMLButtonElement) ||
      !(splitBtn instanceof HTMLButtonElement) ||
      !(dropBtn instanceof HTMLButtonElement) ||
      !(keepBtn instanceof HTMLButtonElement) ||
      !(undoBtn instanceof HTMLButtonElement) ||
      !(resetBtn instanceof HTMLButtonElement) ||
      !(saveBtn instanceof HTMLButtonElement) ||
      !(closeBtn instanceof HTMLButtonElement) ||
      !(nameInput instanceof HTMLInputElement) ||
      !(muteExport instanceof HTMLInputElement) ||
      !(transport instanceof HTMLElement) ||
      !(segsHost instanceof HTMLElement) ||
      !(timeline instanceof HTMLElement)
    ) {
      URL.revokeObjectURL(url);
      resolve(allowWhole ? file : null);
      return;
    }

    closeBtn.setAttribute("aria-label", window.nvT("common.close"));
    closeBtn.innerHTML = window.noteValutIcons?.svg("x") || "×";
    inHandle.setAttribute("aria-label", window.nvT("clip.in"));
    outHandle.setAttribute("aria-label", window.nvT("clip.out"));
    setIn.textContent = window.nvT("clip.markIn");
    setOut.textContent = window.nvT("clip.markOut");
    preview.textContent = window.nvT("clip.preview");
    playKept.textContent = window.nvT("clip.playKept");
    splitBtn.textContent = window.nvT("clip.split");
    dropBtn.textContent = window.nvT("clip.drop");
    keepBtn.textContent = window.nvT("clip.keepOnly");
    undoBtn.textContent = window.nvT("clip.undo");
    resetBtn.textContent = window.nvT("clip.reset");
    saveBtn.textContent = window.nvT("clip.save");
    cancelBtns.forEach((button) => {
      if (button instanceof HTMLButtonElement && button !== closeBtn) button.textContent = window.nvT("clip.skip");
    });
    if (wholeBtn instanceof HTMLButtonElement) wholeBtn.textContent = window.nvT("clip.whole");
    if (status) status.textContent = window.nvT("clip.hint");
    nameInput.value = defaultClipName(fileName);
    nameInput.setAttribute("aria-label", window.nvT("clip.name"));

    const playBtn = toolButton(window.nvT("js.play"), "play");
    const backBtn = toolButton(window.nvT("clip.back"), "rewind");
    const frameBackBtn = toolButton(window.nvT("clip.frameBack"), "skip-back");
    const frameForwardBtn = toolButton(window.nvT("clip.frameForward"), "skip-forward");
    const forwardBtn = toolButton(window.nvT("clip.forward"), "fast-forward");
    const loopBtn = toolButton(window.nvT("clip.loop"), "repeat");
    const muteBtn = toolButton(window.nvT("js.mute"), "volume-2");
    const speedBtn = document.createElement("button");
    speedBtn.type = "button";
    speedBtn.className = "nv-clip-speed";
    speedBtn.dataset.clipSpeed = "1";
    transport.append(backBtn, frameBackBtn, playBtn, frameForwardBtn, forwardBtn, loopBtn, muteBtn, speedBtn);

    let duration = 0;
    let segments: Segment[] = [];
    let activeId = "";
    let history: Segment[][] = [];
    let busy = false;
    let previewing = false;
    let playingKept = false;
    let looping = false;
    let speedIndex = 1;
    let settled = false;
    let scrubbing = false;

    const active = () => segments.find((segment) => segment.id === activeId) || segments[0];

    const finish = (value: ClipResult) => {
      if (settled) return;
      settled = true;
      video.pause();
      document.removeEventListener("keydown", onKey);
      root.remove();
      URL.revokeObjectURL(url);
      resolve(value);
    };

    const snapshot = () => {
      history.push(segments.map((segment) => ({ ...segment })));
      if (history.length > 40) history.shift();
    };

    const keptDuration = () => segments.reduce((sum, segment) => sum + Math.max(0, segment.end - segment.start), 0);

    const paint = () => {
      const current = active();
      const start = current?.start ?? 0;
      const end = current?.end ?? 0;
      const safeDuration = duration || 1;
      inHandle.max = String(duration);
      outHandle.max = String(duration);
      inHandle.value = String(start);
      outHandle.value = String(end);
      if (inLabel) inLabel.textContent = stamp(start);
      if (outLabel) outLabel.textContent = stamp(end);
      if (span) span.textContent = stamp(Math.max(0, end - start));
      if (nowLabel) nowLabel.textContent = stampFine(video.currentTime);
      if (keptLabel) keptLabel.textContent = window.nvT("clip.kept", stamp(keptDuration()), String(segments.length));
      if (playhead instanceof HTMLElement) {
        playhead.style.left = `${(video.currentTime / safeDuration) * 100}%`;
      }
      if (ranges instanceof HTMLElement) {
        ranges.replaceChildren(...segments.map((segment) => {
          const bar = document.createElement("b");
          bar.className = segment.id === activeId ? "is-active" : "";
          bar.style.left = `${(segment.start / safeDuration) * 100}%`;
          bar.style.width = `${(Math.max(0, segment.end - segment.start) / safeDuration) * 100}%`;
          return bar;
        }));
      }
      paintShade(root.querySelector("[data-clip-shade]"), segments, duration);
      segsHost.replaceChildren(...segments.map((segment, index) => {
        const chip = document.createElement("button");
        chip.type = "button";
        chip.className = segment.id === activeId ? "is-active" : "";
        chip.textContent = `${index + 1}  ${stamp(segment.start)} – ${stamp(segment.end)}`;
        chip.addEventListener("click", () => {
          activeId = segment.id;
          video.currentTime = segment.start;
          paint();
        });
        return chip;
      }));
      playBtn.innerHTML = window.noteValutIcons?.svg(video.paused ? "play" : "pause") || "";
      playBtn.setAttribute("aria-label", video.paused ? window.nvT("js.play") : window.nvT("js.pause"));
      muteBtn.innerHTML = window.noteValutIcons?.svg(video.muted ? "volume-x" : "volume-2") || "";
      muteBtn.setAttribute("aria-label", video.muted ? window.nvT("js.unmute") : window.nvT("js.mute"));
      loopBtn.classList.toggle("is-on", looping);
      loopBtn.setAttribute("aria-pressed", looping ? "true" : "false");
      speedBtn.textContent = `${speeds[speedIndex]}×`;
      speedBtn.setAttribute("aria-label", window.nvT("clip.speed"));
      undoBtn.disabled = history.length === 0 || busy;
      dropBtn.disabled = segments.length < 2 || busy;
      splitBtn.disabled = busy;
      if (estimate) {
        const bytes = duration ? Math.round(file.size * (keptDuration() / duration)) : 0;
        estimate.textContent = window.nvT("clip.estimate", formatSize(bytes));
      }
    };

    const clampActive = () => {
      const index = segments.findIndex((segment) => segment.id === activeId);
      const current = segments[index];
      if (!current) return;
      const floor = index > 0 ? segments[index - 1].end : 0;
      const ceil = index < segments.length - 1 ? segments[index + 1].start : duration;
      current.start = Math.min(Math.max(floor, current.start), Math.max(floor, ceil - minSpan));
      current.end = Math.min(Math.max(current.start + minSpan, current.end), ceil || current.start + minSpan);
      paint();
    };

    const seekTo = (time: number) => {
      video.currentTime = Math.min(Math.max(0, time), duration || 0);
      paint();
    };

    const containing = (time: number) =>
      segments.find((segment) => time >= segment.start && time <= segment.end) || null;

    const onKey = (event: KeyboardEvent) => {
      if (busy) return;
      if (event.target instanceof HTMLInputElement && event.target.type === "text") return;
      if (event.key === "Escape") {
        event.preventDefault();
        finish(null);
        return;
      }
      if (event.key === " " && !(event.target instanceof HTMLButtonElement) && !(event.target instanceof HTMLInputElement)) {
        event.preventDefault();
        togglePlay();
      }
      if (event.key === "i" || event.key === "I") {
        snapshot();
        const current = active();
        if (current) current.start = video.currentTime;
        clampActive();
      }
      if (event.key === "o" || event.key === "O") {
        snapshot();
        const current = active();
        if (current) current.end = video.currentTime;
        clampActive();
      }
      if (event.key === "s" || event.key === "S") {
        event.preventDefault();
        splitAtPlayhead();
      }
      if (event.key === "ArrowLeft") {
        event.preventDefault();
        seekTo(video.currentTime - (event.shiftKey ? 1 : frameStep));
      }
      if (event.key === "ArrowRight") {
        event.preventDefault();
        seekTo(video.currentTime + (event.shiftKey ? 1 : frameStep));
      }
      if ((event.key === "z" || event.key === "Z") && (event.metaKey || event.ctrlKey)) {
        event.preventDefault();
        undo();
      }
    };

    const togglePlay = () => {
      previewing = false;
      playingKept = false;
      if (video.paused) void video.play();
      else video.pause();
    };

    const splitAtPlayhead = () => {
      const time = video.currentTime;
      const host = containing(time) || active();
      if (!host || time < host.start + minSpan || time > host.end - minSpan) {
        window.noteValutToast?.warning(window.nvT("clip.splitFail"));
        return;
      }
      snapshot();
      const next: Segment = { id: uid(), start: time, end: host.end };
      host.end = time;
      const index = segments.findIndex((segment) => segment.id === host.id);
      segments.splice(index + 1, 0, next);
      activeId = next.id;
      paint();
    };

    const undo = () => {
      const previous = history.pop();
      if (!previous) return;
      segments = previous.map((segment) => ({ ...segment }));
      activeId = segments[0]?.id || "";
      paint();
    };

    const timeFromPointer = (event: PointerEvent) => {
      const box = timeline.getBoundingClientRect();
      const ratio = box.width ? (event.clientX - box.left) / box.width : 0;
      return Math.min(1, Math.max(0, ratio)) * duration;
    };

    video.src = url;
    video.addEventListener("loadedmetadata", () => {
      void (async () => {
        duration = await readDuration(video);
        segments = [{ id: uid(), start: 0, end: duration }];
        activeId = segments[0].id;
        history = [];
        paint();
        void paintThumbs(video, strip instanceof HTMLElement ? strip : null, duration);
      })();
    });
    video.addEventListener("error", () => {
      if (fail instanceof HTMLElement) {
        fail.hidden = false;
        fail.textContent = window.nvT("js.videoFail");
      }
      saveBtn.disabled = true;
      preview.disabled = true;
    });
    video.addEventListener("timeupdate", () => {
      if (previewing || playingKept) {
        const current = playingKept ? containing(video.currentTime) || nextAfter(segments, video.currentTime) : active();
        if (playingKept && current && video.currentTime < current.start - 0.02) {
          video.currentTime = current.start;
        }
        const stopAt = playingKept
          ? (containing(video.currentTime)?.end ?? current?.end ?? duration)
          : (active()?.end ?? duration);
        if (video.currentTime >= stopAt - 0.04) {
          if (playingKept) {
            const following = nextAfter(segments, stopAt + 0.01);
            if (following) {
              video.currentTime = following.start;
            } else if (looping) {
              video.currentTime = segments[0]?.start ?? 0;
            } else {
              video.pause();
              video.currentTime = stopAt;
              playingKept = false;
            }
          } else if (looping) {
            video.currentTime = active()?.start ?? 0;
          } else {
            video.pause();
            video.currentTime = stopAt;
            previewing = false;
          }
        }
      }
      paint();
    });
    video.addEventListener("play", paint);
    video.addEventListener("pause", paint);

    inHandle.addEventListener("pointerdown", snapshot);
    outHandle.addEventListener("pointerdown", snapshot);
    inHandle.addEventListener("input", () => {
      const current = active();
      if (!current) return;
      current.start = Number(inHandle.value);
      video.currentTime = current.start;
      clampActive();
    });
    outHandle.addEventListener("input", () => {
      const current = active();
      if (!current) return;
      current.end = Number(outHandle.value);
      video.currentTime = current.end;
      clampActive();
    });

    timeline.addEventListener("pointerdown", (event) => {
      if (event.target instanceof HTMLInputElement) return;
      scrubbing = true;
      timeline.setPointerCapture(event.pointerId);
      const time = timeFromPointer(event);
      const hit = containing(time);
      if (hit) activeId = hit.id;
      seekTo(time);
    });
    timeline.addEventListener("pointermove", (event) => {
      if (!scrubbing) return;
      seekTo(timeFromPointer(event));
    });
    timeline.addEventListener("pointerup", () => {
      scrubbing = false;
    });

    playBtn.addEventListener("click", togglePlay);
    backBtn.addEventListener("click", () => seekTo(video.currentTime - 1));
    forwardBtn.addEventListener("click", () => seekTo(video.currentTime + 1));
    frameBackBtn.addEventListener("click", () => seekTo(video.currentTime - frameStep));
    frameForwardBtn.addEventListener("click", () => seekTo(video.currentTime + frameStep));
    loopBtn.addEventListener("click", () => {
      looping = !looping;
      paint();
    });
    muteBtn.addEventListener("click", () => {
      video.muted = !video.muted;
      paint();
    });
    speedBtn.addEventListener("click", () => {
      speedIndex = (speedIndex + 1) % speeds.length;
      video.playbackRate = speeds[speedIndex];
      paint();
    });
    setIn.addEventListener("click", () => {
      snapshot();
      const current = active();
      if (current) current.start = video.currentTime;
      clampActive();
    });
    setOut.addEventListener("click", () => {
      snapshot();
      const current = active();
      if (current) current.end = video.currentTime;
      clampActive();
    });
    preview.addEventListener("click", () => {
      const current = active();
      if (!current) return;
      previewing = true;
      playingKept = false;
      video.currentTime = current.start;
      void video.play();
    });
    playKept.addEventListener("click", () => {
      if (!segments.length) return;
      previewing = false;
      playingKept = true;
      video.currentTime = segments[0].start;
      void video.play();
    });
    splitBtn.addEventListener("click", splitAtPlayhead);
    dropBtn.addEventListener("click", () => {
      if (segments.length < 2) return;
      snapshot();
      const index = segments.findIndex((segment) => segment.id === activeId);
      segments = segments.filter((segment) => segment.id !== activeId);
      activeId = segments[Math.max(0, index - 1)]?.id || segments[0].id;
      paint();
    });
    keepBtn.addEventListener("click", () => {
      const current = active();
      if (!current) return;
      snapshot();
      segments = [{ ...current, id: uid() }];
      activeId = segments[0].id;
      paint();
    });
    undoBtn.addEventListener("click", undo);
    resetBtn.addEventListener("click", () => {
      snapshot();
      segments = [{ id: uid(), start: 0, end: duration }];
      activeId = segments[0].id;
      video.currentTime = 0;
      paint();
    });
    cancelBtns.forEach((button) => button.addEventListener("click", () => finish(null)));
    if (wholeBtn instanceof HTMLButtonElement) {
      wholeBtn.addEventListener("click", () => finish(file));
    }
    saveBtn.addEventListener("click", () => {
      if (busy || !segments.length) return;
      busy = true;
      saveBtn.disabled = true;
      paint();
      if (status) status.textContent = window.nvT(segments.length > 1 ? "clip.cuttingMany" : "clip.cutting");
      if (progress instanceof HTMLElement) progress.hidden = false;
      const exportName = nameInput.value.trim() || defaultClipName(fileName);
      void cutClip(video, segments, exportName, muteExport.checked, (ratio) => {
        if (progressBar instanceof HTMLElement) progressBar.style.width = `${Math.round(ratio * 100)}%`;
      }).then((clipped) => {
        if (clipped.size > 12 * 1024 * 1024) {
          busy = false;
          saveBtn.disabled = false;
          if (progress instanceof HTMLElement) progress.hidden = true;
          if (status) status.textContent = window.nvT("clip.tooBig");
          window.noteValutToast?.warning(window.nvT("clip.tooBig"));
          paint();
          return;
        }
        finish(clipped);
      }).catch((error) => {
        busy = false;
        saveBtn.disabled = false;
        if (progress instanceof HTMLElement) progress.hidden = true;
        if (status) status.textContent = window.nvT("clip.fail");
        window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("clip.fail")));
        paint();
      });
    });

    document.body.append(root);
    document.addEventListener("keydown", onKey);
    saveBtn.focus();
  });
}

function toolButton(label: string, icon: string) {
  const button = document.createElement("button");
  button.type = "button";
  button.setAttribute("aria-label", label);
  button.innerHTML = window.noteValutIcons?.svg(icon) || label;
  return button;
}

function paintShade(host: Element | null, segments: Segment[], duration: number) {
  if (!(host instanceof HTMLElement) || !duration) return;
  const gaps: Array<{ start: number; end: number }> = [];
  let cursor = 0;
  for (const segment of segments) {
    if (segment.start > cursor) gaps.push({ start: cursor, end: segment.start });
    cursor = Math.max(cursor, segment.end);
  }
  if (cursor < duration) gaps.push({ start: cursor, end: duration });
  host.replaceChildren(...gaps.map((gap) => {
    const shade = document.createElement("i");
    shade.style.left = `${(gap.start / duration) * 100}%`;
    shade.style.width = `${((gap.end - gap.start) / duration) * 100}%`;
    return shade;
  }));
}

function nextAfter(segments: Segment[], time: number) {
  return segments.find((segment) => segment.start >= time - 0.01) || null;
}

async function paintThumbs(video: HTMLVideoElement, strip: HTMLElement | null, duration: number) {
  if (!strip || !duration) return;
  const canvas = document.createElement("canvas");
  canvas.width = 120;
  canvas.height = 68;
  const context = canvas.getContext("2d");
  if (!context) return;
  const frames = 12;
  strip.replaceChildren();
  for (let index = 0; index < frames; index += 1) {
    const time = duration * ((index + 0.5) / frames);
    try {
      await seek(video, time);
      context.drawImage(video, 0, 0, canvas.width, canvas.height);
      const img = document.createElement("img");
      img.alt = "";
      img.src = canvas.toDataURL("image/jpeg", 0.62);
      strip.append(img);
    } catch {
      break;
    }
  }
  video.currentTime = 0;
}

async function cutClip(
  preview: HTMLVideoElement,
  segments: Segment[],
  fileName: string,
  muteExport: boolean,
  onProgress: (ratio: number) => void
) {
  const source = preview.currentSrc || preview.src;
  const video = document.createElement("video");
  video.playsInline = true;
  video.preload = "auto";
  video.src = source;
  video.muted = false;
  video.playbackRate = 1;
  video.setAttribute("aria-hidden", "true");
  video.style.cssText = "position:fixed;left:-9999px;width:1px;height:1px;opacity:0;pointer-events:none";
  document.body.append(video);
  await once(video, "loadedmetadata");
  await readDuration(video);
  const capture = video as CaptureVideo;
  const raw = capture.captureStream?.() || capture.mozCaptureStream?.();
  if (!raw || typeof MediaRecorder === "undefined") {
    throw new Error(window.nvT("clip.unsupported"));
  }
  const stream = muteExport ? new MediaStream(raw.getVideoTracks()) : raw;
  const mime = recorderType();
  const recorder = mime ? new MediaRecorder(stream, { mimeType: mime }) : new MediaRecorder(stream);
  const chunks: BlobPart[] = [];
  recorder.addEventListener("dataavailable", (event) => {
    if (event.data.size) chunks.push(event.data);
  });
  const stopped = new Promise<Blob>((resolve, reject) => {
    recorder.addEventListener("stop", () => resolve(new Blob(chunks, { type: recorder.mimeType || "video/webm" })));
    recorder.addEventListener("error", () => reject(new Error(window.nvT("clip.fail"))));
  });
  const total = Math.max(0.2, segments.reduce((sum, segment) => sum + (segment.end - segment.start), 0));
  let finished = 0;
  preview.pause();
  recorder.start(120);
  for (const [index, segment] of segments.entries()) {
    if (index > 0 && typeof recorder.pause === "function" && recorder.state === "recording") recorder.pause();
    await seek(video, segment.start);
    if (typeof recorder.resume === "function" && recorder.state === "paused") recorder.resume();
    try {
      await video.play();
    } catch {
      video.muted = true;
      await video.play();
    }
    await new Promise<void>((resolve) => {
      const tick = () => {
        const span = Math.max(0.2, segment.end - segment.start);
        onProgress(Math.min(1, (finished + Math.max(0, video.currentTime - segment.start)) / total));
        if (video.currentTime >= segment.end - 0.03 || video.ended) {
          video.pause();
          resolve();
          return;
        }
        window.requestAnimationFrame(tick);
      };
      tick();
    });
    finished += segment.end - segment.start;
  }
  if (recorder.state !== "inactive") recorder.stop();
  raw.getTracks().forEach((track) => track.stop());
  const blob = await stopped;
  video.removeAttribute("src");
  video.load();
  video.remove();
  return new File([blob], exportFileName(fileName, blob.type), { type: blob.type || "video/webm" });
}

function recorderType() {
  const types = ["video/webm;codecs=vp9,opus", "video/webm;codecs=vp8,opus", "video/webm", "video/mp4"];
  return types.find((type) => MediaRecorder.isTypeSupported(type)) || "";
}

function readDuration(video: HTMLVideoElement) {
  if (Number.isFinite(video.duration) && video.duration > 0) {
    return Promise.resolve(video.duration);
  }
  return new Promise<number>((resolve) => {
    let settled = false;
    const finish = () => {
      if (settled) return;
      settled = true;
      video.removeEventListener("durationchange", onChange);
      video.removeEventListener("seeked", onChange);
      const duration = Number.isFinite(video.duration) && video.duration > 0 ? video.duration : 0;
      video.currentTime = 0;
      resolve(duration);
    };
    const onChange = () => {
      if (Number.isFinite(video.duration) && video.duration > 0) finish();
    };
    video.addEventListener("durationchange", onChange);
    video.addEventListener("seeked", onChange);
    try {
      video.currentTime = 1e101;
    } catch {
      finish();
    }
    window.setTimeout(finish, 1200);
  });
}

function seek(video: HTMLVideoElement, time: number) {
  return new Promise<void>((resolve, reject) => {
    const target = Math.max(0, time);
    if (Math.abs(video.currentTime - target) < 0.01) {
      resolve();
      return;
    }
    const done = () => {
      video.removeEventListener("seeked", done);
      video.removeEventListener("error", fail);
      resolve();
    };
    const fail = () => {
      video.removeEventListener("seeked", done);
      video.removeEventListener("error", fail);
      reject(new Error(window.nvT("clip.fail")));
    };
    video.addEventListener("seeked", done);
    video.addEventListener("error", fail);
    video.currentTime = target;
  });
}

function once(target: HTMLVideoElement, event: string) {
  return new Promise<void>((resolve, reject) => {
    const done = () => {
      target.removeEventListener(event, done);
      target.removeEventListener("error", fail);
      resolve();
    };
    const fail = () => {
      target.removeEventListener(event, done);
      target.removeEventListener("error", fail);
      reject(new Error(window.nvT("js.videoFail")));
    };
    target.addEventListener(event, done);
    target.addEventListener("error", fail);
  });
}

function defaultClipName(fileName: string) {
  return `${fileName.replace(/\.[^.]+$/, "") || "clip"}-clip`;
}

function exportFileName(fileName: string, type: string) {
  const extension = type.includes("mp4") ? "mp4" : "webm";
  const base = fileName.replace(/\.[^.]+$/, "").replace(/[\\/:*?"<>|]+/g, "-").trim() || "clip";
  return `${base}.${extension}`;
}

function formatSize(bytes: number) {
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function stamp(value: number) {
  if (!Number.isFinite(value)) return "0:00.0";
  const safe = Math.max(0, value);
  const minutes = Math.floor(safe / 60);
  const seconds = safe - minutes * 60;
  return `${minutes}:${seconds.toFixed(1).padStart(4, "0")}`;
}

function stampFine(value: number) {
  if (!Number.isFinite(value)) return "0:00.00";
  const safe = Math.max(0, value);
  const minutes = Math.floor(safe / 60);
  const seconds = safe - minutes * 60;
  return `${minutes}:${seconds.toFixed(2).padStart(5, "0")}`;
}

function uid() {
  return Math.random().toString(36).slice(2, 9);
}

function escapeHtml(value: string) {
  return value.replace(/[&<>"']/g, (char) => ({
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;"
  }[char] || char));
}
