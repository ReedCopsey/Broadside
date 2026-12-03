// Broadside Blazor viewer: the minimal browser half of PdfViewer (issue #221). It blits tiles the .NET side rasterized into a
// canvas, forwards pointer, wheel, keyboard, focus and clipboard events to the viewer core, and positions the accessible text layer.
// Everything else (layout, scheduling, hit-testing, selection, accessibility tree) runs in .NET. No dependencies.

const viewers = new Map();
let interop = null;

// Every child of .bs-viewer is absolutely positioned, so it has no content height of its own (#393). Size containment gives it an
// intrinsic height instead: a bare viewer in normal flow is min(80vh, 600px) tall, while anything the host sets (a height, flex or grid
// sizing, insets) still decides, as it would for any content. The rule has no specificity (:where), so a host's own rule always wins.
const STYLE = `
.bs-viewer{position:relative;overflow:hidden;touch-action:none;outline:none;background:var(--broadside-background,#e8e8ec);user-select:none;-webkit-user-select:none}
:where(.bs-viewer){contain:size;contain-intrinsic-block-size:min(80vh,600px)}
.bs-viewer:focus-visible{box-shadow:inset 0 0 0 2px var(--broadside-focus,#3584e4)}
.bs-viewer>canvas{position:absolute;left:0;top:0;width:100%;height:100%;display:block}
.bs-viewer>.bs-status{position:absolute;inset-inline-start:12px;top:12px;font:14px system-ui,sans-serif;color:var(--broadside-chrome-text,#1f1f23)}
.bs-a11y{position:absolute;left:0;top:0;width:0;height:0;pointer-events:none;color:transparent}
.bs-a11y>section{position:absolute;left:0;top:0;width:0;height:0;transform-origin:0 0}
.bs-a11y [data-bs-node]{white-space:pre;line-height:1;font-size:8px;margin:0;padding:0}
.bs-a11y [data-bs-box]{position:absolute}
.bs-a11y :focus{outline:none}
.bs-a11y :focus-visible{outline:2px solid var(--broadside-focus,#3584e4);outline-offset:0}
.bs-viewer>.bs-field{position:absolute;display:none;box-sizing:border-box;margin:0;padding:0 2px;border:1px solid var(--broadside-accent,#337aff);background:#fff;color:#000;font-family:Helvetica,Arial,sans-serif;resize:none;outline:none;user-select:text;-webkit-user-select:text;touch-action:auto}
.bs-viewer>.bs-password{position:absolute;inset:0;margin:auto;max-width:360px;height:fit-content;box-sizing:border-box;padding:16px;background:var(--broadside-chrome,#f3f3f5);color:var(--broadside-chrome-text,#1f1f23);border:1px solid #888;box-shadow:0 4px 16px rgba(0,0,0,.3);z-index:11;font:14px system-ui,sans-serif;user-select:text;-webkit-user-select:text;touch-action:auto}
.bs-password>p{margin:0 0 8px}
.bs-password>input{display:block;box-sizing:border-box;width:100%;margin:0 0 12px;padding:4px}
.bs-password>div{display:flex;justify-content:flex-end;gap:8px}
.bs-viewer.bs-reflowing>canvas,.bs-viewer.bs-reflowing>.bs-a11y{display:none}
.bs-viewer>.bs-reflow{position:absolute;inset:0;overflow:auto;overscroll-behavior:contain;box-sizing:border-box;padding:0 16px;touch-action:auto;user-select:text;-webkit-user-select:text;background:var(--broadside-chrome,#f3f3f5);color:var(--broadside-chrome-text,#1f1f23);font-family:system-ui,sans-serif;line-height:1.5;overflow-wrap:break-word}
.bs-reflow>section{max-width:40em;margin:0 auto;padding:.5em 0;content-visibility:auto;contain-intrinsic-size:auto 40em}
.bs-reflow a{color:var(--broadside-accent,#337aff)}
.bs-reflow ul{list-style:none;padding:0}
.bs-reflow figure{margin:1em 0}
.bs-reflow img{display:block;max-width:100%;height:auto}
.bs-reflow .bs-reflow-figure{min-height:4em;border:1px dashed currentColor;opacity:.4}
.bs-reflow .bs-reflow-table{overflow-x:auto}
.bs-reflow table{border-collapse:collapse}
.bs-reflow td{border:1px solid currentColor;padding:.25em .5em;vertical-align:top}
.bs-reflow .bs-reflow-page{margin:1em 0 0;font-size:.75em;opacity:.7;border-top:1px solid currentColor}
.bs-reflow .bs-reflow-caption,.bs-reflow aside{font-size:.875em}
.bs-reflow .bs-reflow-loading{opacity:.6;min-height:20em}
.bs-reflow :focus-visible{outline:2px solid var(--broadside-focus,#3584e4)}`;

async function exportsOf() {
  if (interop === null) {
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports("Broadside.Viewer.Blazor.dll");
    interop = exports.Broadside.Viewer.Blazor.ViewerInterop;
  }
  return interop;
}

function modifiers(e) {
  return (e.shiftKey ? 1 : 0) | (e.ctrlKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);
}

function pointerKind(type) {
  return type === "touch" ? 1 : type === "pen" ? 2 : 0;
}

const CURSORS = ["default", "pointer", "text", "grabbing"];

export async function attach(id, elementId) {
  const x = await exportsOf();
  if (!document.getElementById("bs-viewer-style")) {
    const style = document.createElement("style");
    style.id = "bs-viewer-style";
    style.textContent = STYLE;
    document.head.appendChild(style);
  }

  const host = document.getElementById(elementId);
  const canvas = host.querySelector("canvas");
  const context = canvas.getContext("2d", { alpha: false });
  const abort = new AbortController();
  const signal = abort.signal;
  const v = { host, canvas, context, abort, tiles: new Map(), sections: new Map(), cursor: 0, frames: 0, sum: 0, max: 0, long: 0, frameStart: 0 };
  viewers.set(id, v);

  const point = (e) => {
    const r = host.getBoundingClientRect();
    return [e.clientX - r.left, e.clientY - r.top];
  };
  const resize = () => {
    const r = host.getBoundingClientRect();
    const ratio = window.devicePixelRatio || 1;
    const w = Math.max(1, Math.round(r.width * ratio));
    const h = Math.max(1, Math.round(r.height * ratio));
    if (canvas.width !== w || canvas.height !== h) {
      // Resizing clears the canvas (to black: it has no alpha). Repaint the last frame at once, before the browser shows the cleared
      // canvas; the next frame lays it out for the new size (#346).
      canvas.width = w;
      canvas.height = h;
      if (v.last) paint(v, v.last);
    }
    x.OnResize(id, Math.max(1, r.width), Math.max(1, r.height), ratio);
  };

  const inEditor = (e) => v.editor && v.editor.contains(e.target);
  const inDialog = (e) => e.target instanceof Element && e.target.closest(".bs-dialog") !== null; // the password box (#664), the signature dialog and the redaction confirmation
  // The reading mode (#693) is native HTML: the browser scrolls, selects, copies and focuses it.
  const inReflow = (e) => e.target instanceof Element && e.target.closest(".bs-reflow") !== null;
  host.addEventListener("pointerdown", (e) => {
    if (inEditor(e) || inDialog(e) || inReflow(e)) return; // the field editor places its own caret (#218)
    if (e.pointerType === "mouse" && e.button !== 0) return;
    host.setPointerCapture(e.pointerId);
    host.focus({ preventScroll: true });
    const [px, py] = point(e);
    // A pen's eraser end (buttons bit 32) or barrel button (bit 2) erases whatever the annotation tool (#637).
    const eraser = e.pointerType === "pen" && (e.buttons & 34) !== 0;
    x.OnPointerDown(id, e.pointerId, pointerKind(e.pointerType), px, py, e.detail || 1, modifiers(e), eraser);
    e.preventDefault();
  }, { signal });
  host.addEventListener("pointermove", (e) => {
    const [px, py] = point(e);
    const cursor = x.OnPointerMove(id, e.pointerId, px, py);
    if (cursor !== v.cursor) {
      v.cursor = cursor;
      host.style.cursor = CURSORS[cursor] || "default";
    }
  }, { signal });
  host.addEventListener("pointerup", (e) => {
    const [px, py] = point(e);
    x.OnPointerUp(id, e.pointerId, px, py);
  }, { signal });
  host.addEventListener("pointercancel", (e) => x.OnPointerCancel(id, e.pointerId), { signal });
  host.addEventListener("wheel", (e) => {
    if (inReflow(e)) return;
    const [px, py] = point(e);
    x.OnWheel(id, e.deltaX, e.deltaY, e.deltaMode, modifiers(e), px, py);
    e.preventDefault();
  }, { signal, passive: false });
  host.addEventListener("keydown", (e) => {
    if (inEditor(e) || inDialog(e) || inReflow(e)) return; // handled by the field editor's (or the dialog's) own listener
    if (x.OnKeyDown(id, e.key, modifiers(e))) e.preventDefault();
  }, { signal });
  host.addEventListener("copy", (e) => {
    if (inReflow(e)) return;
    const text = x.OnCopy(id);
    if (text !== null && text !== undefined) {
      e.clipboardData.setData("text/plain", text);
      e.preventDefault();
    }
  }, { signal });
  host.addEventListener("focusin", (e) => {
    if (e.target !== host && e.target.id && !inEditor(e) && !inReflow(e)) x.OnNodeFocused(id, e.target.id);
  }, { signal });
  // The reading mode reports the first page in view as it scrolls, once a frame, so the pages near it are read (#693).
  let reflowFrame = 0;
  host.addEventListener("scroll", (e) => {
    if (!(e.target instanceof Element) || !e.target.classList.contains("bs-reflow") || reflowFrame) return;
    reflowFrame = requestAnimationFrame(() => {
      reflowFrame = 0;
      const first = firstVisible(e.target, "section[data-page]");
      if (first) x.OnReflowScroll(id, Number(first.dataset.page));
    });
  }, { signal, capture: true, passive: true });

  const observer = new ResizeObserver(resize);
  observer.observe(host);
  v.observer = observer;
  resize();
}

export function detach(id) {
  const v = viewers.get(id);
  if (!v) return;
  v.abort.abort();
  v.observer.disconnect();
  for (const tile of v.tiles.values()) closeTile(tile);
  v.tiles.clear();
  viewers.delete(id);
}

export function nextFrame(id) {
  return new Promise((resolve) => requestAnimationFrame((time) => {
    const v = viewers.get(id);
    if (v) v.frameStart = performance.now();
    resolve();
  }));
}

function closeTile(tile) {
  if (tile && typeof tile.close === "function") tile.close(); // an ImageBitmap from the render worker
}

export function putTile(id, key, width, height, pixels) {
  const v = viewers.get(id);
  if (!v) return;
  let tile = v.tiles.get(key);
  if (!(tile instanceof HTMLCanvasElement) || tile.width !== width || tile.height !== height) {
    closeTile(tile);
    tile = document.createElement("canvas");
    tile.width = width;
    tile.height = height;
    v.tiles.set(key, tile);
  }
  const image = new ImageData(width, height);
  pixels.copyTo(new Uint8Array(image.data.buffer));
  tile.getContext("2d").putImageData(image, 0, 0);
}

// A tile the WebGL backend (#353) left in its canvas: copied GPU to GPU, no read-back.
export function putTileFromCanvas(id, key, width, height, source) {
  const v = viewers.get(id);
  if (!v) return;
  let tile = v.tiles.get(key);
  if (!(tile instanceof HTMLCanvasElement) || tile.width !== width || tile.height !== height) {
    closeTile(tile);
    tile = document.createElement("canvas");
    tile.width = width;
    tile.height = height;
    v.tiles.set(key, tile);
  }
  const context = tile.getContext("2d");
  context.clearRect(0, 0, width, height);
  context.drawImage(source, 0, 0, width, height, 0, 0, width, height);
}

// A tile the render worker drew (#357): its ImageBitmap is drawn as it is, nothing is copied on this thread.
export function putTileFromImage(id, key, image) {
  const v = viewers.get(id);
  if (!v) {
    closeTile(image);
    return;
  }
  const old = v.tiles.get(key);
  if (old !== image) closeTile(old);
  v.tiles.set(key, image);
}

export function dropTile(id, key) {
  const v = viewers.get(id);
  if (!v) return;
  closeTile(v.tiles.get(key));
  v.tiles.delete(key);
}

export function markWorker(id, on) {
  const v = viewers.get(id);
  if (v) v.host.dataset.bsWorker = on ? "yes" : "no";
}

// ---- The render worker (#357) ----

let worker = null;

async function workerExports() {
  const runtime = await globalThis.getDotnetRuntime(0);
  const exports = await runtime.getAssemblyExports("Broadside.Viewer.Blazor.dll");
  return exports.Broadside.Viewer.Blazor.RenderWorker;
}

// Where the page's own runtime came from, so the worker boots the same files (any runtime folder).
function dotnetUrl() {
  const entry = performance.getEntriesByType("resource").find((e) => /\/dotnet\.js(\?|$)/.test(e.name));
  return entry ? entry.name : new URL("_framework/dotnet.js", document.baseURI).href;
}

// Starts the worker; resolves "ready", "notServed" (the app's Main does not call RenderWorker.Serve) or why it failed.
export function startWorker(timeoutMs) {
  if (typeof Worker === "undefined" || typeof createImageBitmap === "undefined") return Promise.resolve("unsupported");
  return new Promise((resolve) => {
    let settled = false;
    const started = performance.now();
    const done = (status) => {
      if (settled) return;
      settled = true;
      // Diagnostics for the app and the benchmarks: how the worker started and how long its runtime took to boot.
      globalThis.broadsideRenderWorker = { status, bootMs: Math.round(performance.now() - started) };
      if (status !== "ready" && worker) {
        worker.terminate();
        worker = null;
      }
      resolve(status);
    };
    let w;
    try {
      const script = new URL("./broadside-render-worker.js", import.meta.url);
      script.searchParams.set("dotnet", dotnetUrl());
      w = new Worker(script, { type: "module" });
    } catch (error) {
      resolve("failed: " + error);
      return;
    }
    worker = w;
    const timer = setTimeout(() => done("timeout"), timeoutMs);
    // A failure after startup (#357): the page's thread takes every tile over, including those the worker still had.
    const failed = async (message) => {
      if (!settled) {
        clearTimeout(timer);
        done("failed: " + message);
        return;
      }
      if (worker === w) {
        worker = null;
        w.terminate();
        globalThis.broadsideRenderWorker = { ...(globalThis.broadsideRenderWorker || {}), status: "failed: " + message };
        (await workerExports()).OnWorkerFailed(message);
      }
    };
    w.onerror = (e) => { e.preventDefault?.(); failed(e.message || "error"); };
    w.onmessageerror = () => failed("a message could not be read");
    w.onmessage = async (e) => {
      const m = e.data;
      if (m.type === "ready") {
        clearTimeout(timer);
        done(m.served ? "ready" : "notServed");
        return;
      }
      if (m.type === "bootFailed") {
        clearTimeout(timer);
        done("failed: " + m.message);
        return;
      }
      const x = await workerExports();
      switch (m.type) {
        case "opened": x.OnOpened(m.doc, true, null); break;
        case "openFailed": x.OnOpened(m.doc, false, m.message); break;
        case "rendered": x.OnRendered(m.job, m.image); break;
        case "failed": x.OnFailed(m.job, m.message); break;
        case "cancelled": x.OnCancelled(m.job); break;
      }
    };
  });
}

export function workerOpen(doc, intent, bytes) {
  const copy = bytes.slice(); // a MemoryView: copy it out of the runtime's heap, then hand the copy over
  worker?.postMessage({ type: "open", doc, intent, bytes: copy.buffer }, [copy.buffer]);
}

export function workerOpenAddress(doc, intent, address) {
  worker?.postMessage({ type: "openAddress", doc, intent, address });
}

export function workerClose(doc) {
  worker?.postMessage({ type: "close", doc });
}

export function workerRender(job, doc, page, scale, rotation, x, y, width, height, layers, samples, filter) {
  worker?.postMessage({ type: "render", job, doc, page, scale, rotation, x, y, width, height, layers, samples, filter });
}

export function workerCancel(job) {
  worker?.postMessage({ type: "cancel", job });
}

// Header: [records, pageCount, currentPage, zoom, tilesPresented, dark, 0, 0, 0]; then records of 9 numbers:
// 1 paper (x, y, w, h) | 2 tile (key, x, y, w, h) | 3 selection quad (x1, y1 ... x4, y4) | 4 text layer (page, a, b, c, d, e, f) |
// 5 live link or field (x, y, w, h, 1 hover | 2 pressed) | 6 search match quad | 7 current search match quad (x1, y1 ... x4, y4) |
// 8 form-field editor (x, y, w, h).
export function draw(id, commands) {
  const v = viewers.get(id);
  if (!v) return;
  const c = commands.slice();
  v.last = c;
  const link = paint(v, c);

  const ms = performance.now() - v.frameStart;
  v.frames++;
  v.sum += ms;
  if (ms > v.max) v.max = ms;
  if (ms > 50) v.long++;
  const d = v.host.dataset;
  d.pageCount = c[1];
  d.currentPage = c[2] + 1;
  d.zoom = c[3];
  d.tilesPresented = c[4];
  d.frames = v.frames;
  d.maxFrameMs = v.max.toFixed(1);
  d.meanFrameMs = (v.sum / v.frames).toFixed(2);
  d.longFrames = v.long;
  d.linkState = link;
  d.searchHighlights = v.searchHighlights;
}

// The theme's colors as the host's computed CSS custom properties, with the light (or dark) defaults when a property is not set.
function themeOf(v, dark) {
  const s = getComputedStyle(v.host);
  const read = (name, light, darkValue) => s.getPropertyValue(name).trim() || (dark ? darkValue : light);
  return {
    background: read("--broadside-background", "#e8e8ec", "#2b2b2b"),
    paper: read("--broadside-paper", "#ffffff", "#000000"),
    shadow: read("--broadside-shadow", "#00000028", "#00000028"),
    selection: read("--broadside-selection", "#337aff55", "#337aff55"),
    searchMatch: read("--broadside-search-match", "#ffd40066", "#ffd40066"),
    currentMatch: read("--broadside-current-match", "#ff8c0099", "#ff8c0099"),
    accent: read("--broadside-accent", "#337aff", "#337aff"),
    chrome: read("--broadside-chrome", "#f5f5f7", "#2d2d30"),
    chromeText: read("--broadside-chrome-text", "#1f1f1f", "#f0f0f0"),
  };
}

// Returns the state of the link or field drawn live: "pressed", "hover" or "".
function paint(v, c) {
  let link = "";
  let editor = false;
  v.searchHighlights = 0;
  const g = v.context;
  // The theme's colors (#665), CSS custom properties the .NET side sets from the view's ViewerTheme (dark paper and surroundings
  // under dark mode, header 5, #219) and an app may override with its own rule.
  const dark = c[5] === 1;
  const theme = themeOf(v, dark);
  g.fillStyle = theme.background;
  g.fillRect(0, 0, v.canvas.width, v.canvas.height);
  const records = c[0];
  delete v.host.dataset.measureReadout;
  for (let i = 0, o = 9; i < records; i++, o += 9) {
    switch (c[o]) {
      case 1:
        g.fillStyle = theme.paper;
        g.shadowColor = theme.shadow;
        g.shadowBlur = 4;
        g.fillRect(c[o + 1], c[o + 2], c[o + 3], c[o + 4]);
        g.shadowBlur = 0;
        g.shadowColor = "transparent";
        break;
      case 2: {
        const tile = v.tiles.get(c[o + 1]);
        if (tile) g.drawImage(tile, c[o + 2], c[o + 3], c[o + 4], c[o + 5]);
        break;
      }
      case 3:
      case 6:
      case 7:
        g.fillStyle = c[o] === 3 ? theme.selection : c[o] === 6 ? theme.searchMatch : theme.currentMatch;
        if (c[o] === 6) v.searchHighlights++;
        g.beginPath();
        g.moveTo(c[o + 1], c[o + 2]);
        g.lineTo(c[o + 3], c[o + 4]);
        g.lineTo(c[o + 5], c[o + 6]);
        g.lineTo(c[o + 7], c[o + 8]);
        g.closePath();
        g.fill();
        break;
      case 9: {
        // The annotation tools' preview color, 0xAARRGGBB (#637).
        const argb = c[o + 1];
        v.toolColor = `rgba(${Math.floor(argb / 65536) % 256},${Math.floor(argb / 256) % 256},${argb % 256},${(Math.floor(argb / 16777216) % 256) / 255})`;
        break;
      }
      case 14:
        // A measurement's live reading (#667): where (x, y) and the pixel ratio; op 15 brings its text, op 16 draws it.
        v.readout = { x: c[o + 1], y: c[o + 2], r: c[o + 3] || 1, t: "" };
        break;
      case 15:
        if (v.readout) {
          for (let k = 1; k <= 8 && c[o + k] !== 0; k++) v.readout.t += String.fromCharCode(c[o + k]);
        }
        break;
      case 16: {
        const ro = v.readout;
        v.readout = null;
        if (!ro || !ro.t) break;
        const r = ro.r, pad = 4 * r, left = ro.x + 12 * r, top = ro.y + 12 * r;
        g.font = `${12 * r}px system-ui, sans-serif`;
        g.textBaseline = "top";
        const w = g.measureText(ro.t).width + 2 * pad, h = 14 * r + 2 * pad;
        g.fillStyle = theme.chrome;
        g.fillRect(left, top, w, h);
        g.strokeStyle = theme.chromeText;
        g.lineWidth = r;
        g.strokeRect(left, top, w, h);
        g.fillStyle = theme.chromeText;
        g.fillText(ro.t, left + pad, top + pad);
        v.host.dataset.measureReadout = ro.t;
        break;
      }
      case 10:
        g.fillStyle = v.toolColor || "rgba(0,0,0,1)";
        g.beginPath();
        g.moveTo(c[o + 1], c[o + 2]);
        g.lineTo(c[o + 3], c[o + 4]);
        g.lineTo(c[o + 5], c[o + 6]);
        g.lineTo(c[o + 7], c[o + 8]);
        g.closePath();
        g.fill();
        break;
      case 4: {
        let section = v.sections.get(c[o + 1]);
        if (!section || !section.isConnected) {
          section = v.host.querySelector(`section[data-bs-page="${c[o + 1]}"]`);
          if (!section) break;
          v.sections.set(c[o + 1], section);
        }
        const transform = `matrix(${c[o + 2]},${c[o + 3]},${c[o + 4]},${c[o + 5]},${c[o + 6]},${c[o + 7]})`;
        if (section.style.transform !== transform) section.style.transform = transform;
        break;
      }
      case 5: {
        const pressed = c[o + 5] === 2;
        g.fillStyle = theme.accent;
        g.globalAlpha = pressed ? 0.28 : 0.12;
        g.fillRect(c[o + 1], c[o + 2], c[o + 3], c[o + 4]);
        g.strokeStyle = theme.accent;
        g.globalAlpha = 0.8;
        g.lineWidth = Math.max(1, Math.round(window.devicePixelRatio || 1));
        g.strokeRect(c[o + 1], c[o + 2], c[o + 3], c[o + 4]);
        g.globalAlpha = 1;
        link = pressed ? "pressed" : "hover";
        break;
      }
      case 8:
        editor = true;
        placeEditor(v, c[o + 1], c[o + 2], c[o + 3], c[o + 4]);
        break;
      case 11:
        // A resize handle of the content-editing mode's selected image or path (#807), in the theme's accent.
        g.fillStyle = theme.accent;
        g.fillRect(c[o + 1], c[o + 2], c[o + 3], c[o + 4]);
        break;
    }
  }

  if (v.editor && v.editor.style.display !== "none" && !editor) v.editor.style.visibility = "hidden"; // its page is not drawn
  return link;
}

// The first element matching selector, in document order, whose bottom is below the top of the scrolled container.
function firstVisible(container, selector) {
  const items = container.querySelectorAll(selector);
  const top = container.getBoundingClientRect().top;
  let low = 0, high = items.length - 1, found = null;
  while (low <= high) {
    const middle = (low + high) >> 1;
    if (items[middle].getBoundingClientRect().bottom > top + 1) { found = items[middle]; high = middle - 1; } else low = middle + 1;
  }
  return found;
}

export function reflowScrollTo(id, elementId) {
  const v = viewers.get(id);
  const target = v && document.getElementById(elementId);
  if (target) target.scrollIntoView({ block: "start" });
}

export function reflowFirstVisible(id) {
  const v = viewers.get(id);
  const container = v && v.host.querySelector(".bs-reflow");
  const first = container && firstVisible(container, "[data-bs-block]");
  return first ? first.id : null;
}

export function focusNode(id, elementId, follow) {
  const element = document.getElementById(elementId);
  if (!element) return false;
  // Following the viewer to a new page (scrolling) moves the keyboard only while it is already on the text layer: a pointer user's
  // focus stays on the viewer, so no focus ring appears over content scrolling into view (#349).
  if (follow && !(document.activeElement && document.activeElement.hasAttribute("data-bs-node"))) return true;
  // The keyboard follows the viewer's reading focus only while the viewer (or nothing) has it: a focus change the host page caused,
  // e.g. through AnnotationLayer.Focus while the user types in the host's own form, must not take the keyboard from that element.
  const active = document.activeElement;
  const v = viewers.get(id);
  // The field editor keeps the keyboard while it is open (#218): the accessible focus is on the same field.
  if (v && v.editor && v.editor.style.display !== "none" && active === v.editor) return true;
  if (active && active !== document.body && v && !v.host.contains(active)) return true;
  if (active !== element) element.focus({ preventScroll: true });
  return true;
}

// Issue #664: "Open file" clicks the viewer's hidden <input type=file> (Blazor's InputFile reads the file); resolves to whether one
// was picked, false when the picker was dismissed.
export function pickFile(elementId) {
  const input = document.getElementById(elementId)?.querySelector("input.bs-file-input");
  if (!input) return Promise.resolve(false);
  return new Promise((resolve) => {
    const done = (picked) => {
      input.removeEventListener("change", changed);
      input.removeEventListener("cancel", canceled);
      resolve(picked);
    };
    const changed = () => done(input.files !== null && input.files.length > 0);
    const canceled = () => done(false);
    input.addEventListener("change", changed);
    input.addEventListener("cancel", canceled);
    input.value = "";
    input.click();
  });
}

// Issue #663: "Import data" clicks the viewer's hidden data input (XFDF, FDF), as pickFile does the PDF one.
export function pickDataFile(elementId) {
  const input = document.getElementById(elementId)?.querySelector("input.bs-data-input");
  if (!input) return Promise.resolve(false);
  return new Promise((resolve) => {
    const done = (picked) => {
      input.removeEventListener("change", changed);
      input.removeEventListener("cancel", canceled);
      resolve(picked);
    };
    const changed = () => done(input.files !== null && input.files.length > 0);
    const canceled = () => done(false);
    input.addEventListener("change", changed);
    input.addEventListener("cancel", canceled);
    input.value = "";
    input.click();
  });
}

// Issue #664: downloads a saved document. The bytes are a view over the WebAssembly heap, valid during the call only: slice() copies them.
export function download(bytes, fileName, mimeType) {
  const url = URL.createObjectURL(new Blob([bytes.slice()], { type: mimeType }));
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  link.style.display = "none";
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 30000);
}

export function writeClipboard(text) {
  if (navigator.clipboard) navigator.clipboard.writeText(text).catch(() => {});
}

// ---- The form-field editor (#218) ----
// A native input, textarea or select over the focused field's widget: typing, input methods and on-screen keyboards work as in any
// page, the text goes to FormFilling as it changes, and the value is written through the form API once, when the field loses focus.

function placeEditor(v, x, y, w, h) {
  const e = v.editor;
  if (!e || e.style.display === "none") return;
  const ratio = window.devicePixelRatio || 1;
  e.style.visibility = "visible";
  e.style.left = x / ratio + "px";
  e.style.top = y / ratio + "px";
  e.style.width = w / ratio + "px";
  e.style.height = h / ratio + "px";
  const share = e.tagName === "INPUT" ? 0.65 : 0.35;
  e.style.fontSize = Math.max(8, Math.min((h / ratio) * share, 24)) + "px";
  if (e.dataset.ftSize) {
    // A free text's text area (#752): the page's points at the view's zoom.
    const scale = Math.sqrt(((w / ratio) * (h / ratio)) / (Number(e.dataset.ftWidth) * Number(e.dataset.ftHeight)));
    e.style.fontSize = Math.max(1, Number(e.dataset.ftSize) * scale) + "px";
  }
}

async function makeEditor(v, id, tag) {
  const x = await exportsOf();
  const e = document.createElement(tag);
  e.className = "bs-field";
  e.addEventListener("input", () => {
    if (e.tagName !== "SELECT") x.OnEditorInput(id, e.value, e.selectionEnd ?? e.value.length);
  });
  e.addEventListener("change", () => {
    if (e.tagName === "SELECT") x.OnEditorSelect(id, Array.from(e.selectedOptions).map((o) => o.index).join(","));
  });
  e.addEventListener("keydown", (k) => {
    const single = e.tagName === "INPUT";
    if (k.key === "Tab" || k.key === "Escape" || (k.key === "Enter" && single)) {
      if (x.OnEditorKey(id, k.key, modifiers(k))) k.preventDefault();
    }
    k.stopPropagation();
  });
  e.addEventListener("blur", () => {
    if (!v.closing) x.OnEditorCommit(id);
  });
  return e;
}

// kind: 1 single line, 2 multi-line, 3 password, 4 combo box, 5 single-select list box, 6 multi-select list box.
export async function openEditor(id, kind, value, maxLength, options, selected, label, required) {
  const v = viewers.get(id);
  if (!v) return;
  const tag = kind === 1 || kind === 3 ? "input" : kind === 2 ? "textarea" : "select";
  if (!v.editors) v.editors = {};
  let e = v.editors[tag];
  v.pendingStyle = null;
  if (!e) {
    v.opening = true;
    e = await makeEditor(v, id, tag);
    v.opening = false;
    v.editors[tag] = e;
    v.host.appendChild(e);
  }
  if (v.editor && v.editor !== e) hideEditor(v);
  v.editor = e;
  delete e.dataset.ftSize;
  e.style.color = e.style.textAlign = e.style.fontFamily = "";
  if (v.pendingStyle) applyFreeTextStyle(e, v.pendingStyle);
  v.pendingStyle = null;
  v.host.dataset.fieldEditor = tag;
  e.setAttribute("aria-label", label);
  e.required = !!required;
  if (tag === "select") {
    e.multiple = kind === 6;
    e.size = kind === 4 ? 0 : Math.max(2, Math.min(options.length, 6));
    const picked = new Set(selected ? selected.split(",").map(Number) : []);
    e.replaceChildren(...options.map((text, i) => {
      const o = document.createElement("option");
      o.textContent = text;
      o.selected = picked.has(i);
      return o;
    }));
    if (picked.size === 0) e.selectedIndex = -1;
  } else {
    if (tag === "input") e.type = kind === 3 ? "password" : "text";
    if (maxLength > 0) e.maxLength = maxLength; else e.removeAttribute("maxlength");
    e.value = value;
  }
  e.style.display = "block";
  e.style.visibility = "hidden"; // until the next frame places it over the widget
  // The editor takes the keyboard only from the viewer (or nobody): a field focused from the host page's own form keeps that form's.
  const active = document.activeElement;
  if (active !== e && (!active || active === document.body || v.host.contains(active))) {
    e.focus({ preventScroll: true });
    if (tag !== "select") e.select();
  }
}

// Issue #752: the editor over a free text looks like its appearance (Helvetica, the DA color and justification).
// The first open awaits the editor's creation, so a style that arrives meanwhile waits for it.
export function styleEditor(id, fontSize, color, align, pointsWidth, pointsHeight) {
  const v = viewers.get(id);
  if (!v) return;
  const style = { fontSize, color, align, pointsWidth, pointsHeight };
  if (v.opening) v.pendingStyle = style;
  else if (v.editor) applyFreeTextStyle(v.editor, style);
}

function applyFreeTextStyle(e, style) {
  e.dataset.ftSize = String(style.fontSize);
  e.dataset.ftWidth = String(style.pointsWidth);
  e.dataset.ftHeight = String(style.pointsHeight);
  e.style.color = style.color;
  e.style.textAlign = style.align;
  e.style.fontFamily = "Helvetica, Arial, sans-serif";
}

function hideEditor(v) {
  const e = v.editor;
  if (!e) return;
  v.closing = true;
  e.style.display = "none";
  delete v.host.dataset.fieldEditor;
  if (document.activeElement === e) v.host.focus({ preventScroll: true });
  v.closing = false;
}

export function closeEditor(id) {
  const v = viewers.get(id);
  if (v) hideEditor(v);
}

export function setEditorValue(id, value) {
  const v = viewers.get(id);
  if (v && v.editor && v.editor.tagName !== "SELECT") v.editor.value = value;
}
