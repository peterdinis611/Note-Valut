type ClipResult = File | null;

type CaptureVideo = HTMLVideoElement & {
  captureStream?: () => MediaStream;
  mozCaptureStream?: () => MediaStream;
};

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
            <p class="nv-clip-fail" hidden></p>
          </div>
          <div class="nv-clip-strip" aria-hidden="true"></div>
          <div class="nv-clip-track">
            <div class="nv-clip-range"></div>
            <input type="range" data-clip-in min="0" max="0" step="0.05" value="0" />
            <input type="range" data-clip-out min="0" max="0" step="0.05" value="0" />
            <i data-clip-playhead></i>
          </div>
          <div class="nv-clip-times">
            <label>${escapeHtml(window.nvT("clip.in"))} <output data-clip-in-label>0:00.0</output></label>
            <strong data-clip-span>0:00.0</strong>
            <label>${escapeHtml(window.nvT("clip.out"))} <output data-clip-out-label>0:00.0</output></label>
          </div>
          <div class="nv-clip-tools">
            <button type="button" data-clip-play></button>
            <button type="button" data-clip-set-in></button>
            <button type="button" data-clip-set-out></button>
            <button type="button" data-clip-preview></button>
          </div>
          <p class="nv-clip-status" data-clip-status></p>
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
    const range = root.querySelector(".nv-clip-range");
    const inHandle = root.querySelector("[data-clip-in]");
    const outHandle = root.querySelector("[data-clip-out]");
    const playhead = root.querySelector("[data-clip-playhead]");
    const inLabel = root.querySelector("[data-clip-in-label]");
    const outLabel = root.querySelector("[data-clip-out-label]");
    const span = root.querySelector("[data-clip-span]");
    const status = root.querySelector("[data-clip-status]");
    const progress = root.querySelector(".nv-clip-progress");
    const progressBar = progress?.querySelector("i");
    const playBtn = root.querySelector("[data-clip-play]");
    const setIn = root.querySelector("[data-clip-set-in]");
    const setOut = root.querySelector("[data-clip-set-out]");
    const preview = root.querySelector("[data-clip-preview]");
    const closeBtn = root.querySelector(".nv-clip-close");
    const cancelBtns = root.querySelectorAll("[data-clip-cancel]");
    const wholeBtn = root.querySelector("[data-clip-whole]");
    const saveBtn = root.querySelector("[data-clip-save]");

    if (
      !(video instanceof HTMLVideoElement) ||
      !(inHandle instanceof HTMLInputElement) ||
      !(outHandle instanceof HTMLInputElement) ||
      !(playBtn instanceof HTMLButtonElement) ||
      !(setIn instanceof HTMLButtonElement) ||
      !(setOut instanceof HTMLButtonElement) ||
      !(preview instanceof HTMLButtonElement) ||
      !(saveBtn instanceof HTMLButtonElement) ||
      !(closeBtn instanceof HTMLButtonElement)
    ) {
      URL.revokeObjectURL(url);
      resolve(allowWhole ? file : null);
      return;
    }

    closeBtn.setAttribute("aria-label", window.nvT("common.close"));
    closeBtn.innerHTML = window.noteValutIcons?.svg("x") || "×";
    inHandle.setAttribute("aria-label", window.nvT("clip.in"));
    outHandle.setAttribute("aria-label", window.nvT("clip.out"));
    playBtn.textContent = window.nvT("js.play");
    setIn.textContent = window.nvT("clip.markIn");
    setOut.textContent = window.nvT("clip.markOut");
    preview.textContent = window.nvT("clip.preview");
    saveBtn.textContent = window.nvT("clip.save");
    cancelBtns.forEach((button) => {
      if (button instanceof HTMLButtonElement && button !== closeBtn) button.textContent = window.nvT("clip.skip");
    });
    if (wholeBtn instanceof HTMLButtonElement) wholeBtn.textContent = window.nvT("clip.whole");
    if (status) status.textContent = window.nvT("clip.hint");

    let duration = 0;
    let start = 0;
    let end = 0;
    let busy = false;
    let previewing = false;
    let settled = false;

    const finish = (value: ClipResult) => {
      if (settled) return;
      settled = true;
      video.pause();
      document.removeEventListener("keydown", onKey);
      root.remove();
      URL.revokeObjectURL(url);
      resolve(value);
    };

    const paint = () => {
      const safeDuration = duration || 1;
      inHandle.max = String(duration);
      outHandle.max = String(duration);
      inHandle.value = String(start);
      outHandle.value = String(end);
      if (inLabel) inLabel.textContent = stamp(start);
      if (outLabel) outLabel.textContent = stamp(end);
      if (span) span.textContent = stamp(Math.max(0, end - start));
      if (range instanceof HTMLElement) {
        range.style.left = `${(start / safeDuration) * 100}%`;
        range.style.width = `${(Math.max(0, end - start) / safeDuration) * 100}%`;
      }
      if (playhead instanceof HTMLElement) {
        playhead.style.left = `${(video.currentTime / safeDuration) * 100}%`;
      }
      playBtn.textContent = video.paused ? window.nvT("js.play") : window.nvT("js.pause");
    };

    const clamp = () => {
      start = Math.min(Math.max(0, start), Math.max(0, duration - 0.2));
      end = Math.min(Math.max(start + 0.2, end), duration || start + 0.2);
      paint();
    };

    const onKey = (event: KeyboardEvent) => {
      if (busy) return;
      if (event.key === "Escape") {
        event.preventDefault();
        finish(null);
      }
      if (event.key === " " && !(event.target instanceof HTMLInputElement) && !(event.target instanceof HTMLButtonElement)) {
        event.preventDefault();
        if (video.paused) void video.play();
        else video.pause();
      }
      if (event.key === "i" || event.key === "I") {
        start = video.currentTime;
        clamp();
      }
      if (event.key === "o" || event.key === "O") {
        end = video.currentTime;
        clamp();
      }
    };

    video.src = url;
    const arm = async () => {
      duration = await readDuration(video);
      start = 0;
      end = duration;
      clamp();
      void paintThumbs(video, strip instanceof HTMLElement ? strip : null, duration);
    };
    video.addEventListener("loadedmetadata", () => {
      void arm();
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
      if (previewing && video.currentTime >= end - 0.04) {
        video.pause();
        video.currentTime = end;
        previewing = false;
      }
      paint();
    });
    video.addEventListener("play", paint);
    video.addEventListener("pause", paint);

    inHandle.addEventListener("input", () => {
      start = Number(inHandle.value);
      if (start > end - 0.2) start = Math.max(0, end - 0.2);
      video.currentTime = start;
      clamp();
    });
    outHandle.addEventListener("input", () => {
      end = Number(outHandle.value);
      if (end < start + 0.2) end = Math.min(duration, start + 0.2);
      video.currentTime = end;
      clamp();
    });
    playBtn.addEventListener("click", () => {
      if (video.paused) void video.play();
      else video.pause();
    });
    setIn.addEventListener("click", () => {
      start = video.currentTime;
      clamp();
    });
    setOut.addEventListener("click", () => {
      end = video.currentTime;
      clamp();
    });
    preview.addEventListener("click", () => {
      previewing = true;
      video.currentTime = start;
      void video.play();
    });
    cancelBtns.forEach((button) => button.addEventListener("click", () => finish(null)));
    if (wholeBtn instanceof HTMLButtonElement) {
      wholeBtn.addEventListener("click", () => finish(file));
    }
    saveBtn.addEventListener("click", () => {
      if (busy) return;
      busy = true;
      saveBtn.disabled = true;
      if (status) status.textContent = window.nvT("clip.cutting");
      if (progress instanceof HTMLElement) progress.hidden = false;
      void cutClip(video, start, end, fileName, (ratio) => {
        if (progressBar instanceof HTMLElement) progressBar.style.width = `${Math.round(ratio * 100)}%`;
      }).then((clipped) => {
        if (clipped.size > 12 * 1024 * 1024) {
          busy = false;
          saveBtn.disabled = false;
          if (progress instanceof HTMLElement) progress.hidden = true;
          if (status) status.textContent = window.nvT("clip.tooBig");
          window.noteValutToast?.warning(window.nvT("clip.tooBig"));
          return;
        }
        finish(clipped);
      }).catch((error) => {
        busy = false;
        saveBtn.disabled = false;
        if (progress instanceof HTMLElement) progress.hidden = true;
        if (status) status.textContent = window.nvT("clip.fail");
        window.noteValutToast?.error(window.nvErr(error instanceof Error ? error.message : window.nvT("clip.fail")));
      });
    });

    document.body.append(root);
    document.addEventListener("keydown", onKey);
    saveBtn.focus();
  });
}

async function paintThumbs(video: HTMLVideoElement, strip: HTMLElement | null, duration: number) {
  if (!strip || !duration) return;
  const canvas = document.createElement("canvas");
  canvas.width = 96;
  canvas.height = 54;
  const context = canvas.getContext("2d");
  if (!context) return;
  const frames = 8;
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
  start: number,
  end: number,
  fileName: string,
  onProgress: (ratio: number) => void
) {
  const source = preview.currentSrc || preview.src;
  const video = document.createElement("video");
  video.playsInline = true;
  video.preload = "auto";
  video.src = source;
  video.muted = false;
  video.setAttribute("aria-hidden", "true");
  video.style.cssText = "position:fixed;left:-9999px;width:1px;height:1px;opacity:0;pointer-events:none";
  document.body.append(video);
  await once(video, "loadedmetadata");
  await readDuration(video);
  const capture = video as CaptureVideo;
  const stream = capture.captureStream?.() || capture.mozCaptureStream?.();
  if (!stream || typeof MediaRecorder === "undefined") {
    throw new Error(window.nvT("clip.unsupported"));
  }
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
  preview.pause();
  await seek(video, start);
  recorder.start(120);
  try {
    await video.play();
  } catch {
    video.muted = true;
    await video.play();
  }
  await new Promise<void>((resolve) => {
    const tick = () => {
      const span = Math.max(0.2, end - start);
      onProgress(Math.min(1, Math.max(0, (video.currentTime - start) / span)));
      if (video.currentTime >= end - 0.03 || video.ended) {
        video.pause();
        resolve();
        return;
      }
      window.requestAnimationFrame(tick);
    };
    tick();
  });
  if (recorder.state !== "inactive") recorder.stop();
  stream.getTracks().forEach((track) => track.stop());
  const blob = await stopped;
  video.removeAttribute("src");
  video.load();
  video.remove();
  const extension = blob.type.includes("mp4") ? "mp4" : "webm";
  const base = fileName.replace(/\.[^.]+$/, "") || "clip";
  return new File([blob], `${base}-clip.${extension}`, { type: blob.type || `video/${extension}` });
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

function stamp(value: number) {
  if (!Number.isFinite(value)) return "0:00.0";
  const safe = Math.max(0, value);
  const minutes = Math.floor(safe / 60);
  const seconds = safe - minutes * 60;
  return `${minutes}:${seconds.toFixed(1).padStart(4, "0")}`;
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
