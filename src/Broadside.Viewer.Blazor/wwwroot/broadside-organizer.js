// Broadside Blazor page organizer: the browser half of PdfPageOrganizer (issue #654). It forwards the grid's keys (with its column
// count, so up and down move a row) to the viewer core's PageOrganizer and prevents the browser's default only for a key it handled,
// tracks the column count as the grid resizes, and runs HTML5 drag and drop of thumbnails: the gap under the pointer is computed from
// the cell's box and shown as a drop indicator; a drag held near the grid's top or bottom edge scrolls it (the step comes from the
// viewer core's PageOrganizer.GetAutoScrollStep, issue #755). Everything else (selection, edits, rendering) runs in .NET. No dependencies.

const organizers = new Map();
let interop = null;

async function exportsOf() {
  if (interop === null) {
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports("Broadside.Viewer.Blazor.dll");
    interop = exports.Broadside.Viewer.Blazor.OrganizerInterop;
  }
  return interop;
}

function modifiers(e) {
  return (e.shiftKey ? 1 : 0) | (e.ctrlKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);
}

// How many cells the first row holds.
function columns(grid) {
  const cells = grid.querySelectorAll(":scope > [data-page]");
  if (cells.length === 0) return 1;
  const top = cells[0].offsetTop;
  let count = 0;
  for (const cell of cells) {
    if (cell.offsetTop !== top) break;
    count++;
  }
  return Math.max(1, count);
}

// The gap a drop at the pointer means: before the cell under it (left half) or after it (right half); after the last page past the end.
function gapAt(grid, e) {
  const cell = e.target instanceof Element ? e.target.closest("[data-page]") : null;
  if (cell && grid.contains(cell)) {
    const box = cell.getBoundingClientRect();
    const page = Number(cell.dataset.page);
    return e.clientX > box.left + box.width / 2 ? page + 1 : page;
  }
  return e.target instanceof Element && e.target.closest(".bs-organizer-end") ? grid.querySelectorAll(":scope > [data-page]").length : -1;
}

function showGap(o, gap) {
  if (o.gap === gap) return;
  o.gap = gap;
  for (const cell of o.grid.querySelectorAll(".bs-drop-before,.bs-drop-after")) cell.classList.remove("bs-drop-before", "bs-drop-after");
  if (gap < 0) return;
  const cells = o.grid.querySelectorAll(":scope > [data-page]");
  if (gap < cells.length) cells[gap].classList.add("bs-drop-before");
  else if (cells.length > 0) cells[cells.length - 1].classList.add("bs-drop-after");
}

// What scrolls the grid: the grid itself when the page gives it a height, otherwise the nearest ancestor that scrolls.
function scrollerOf(grid) {
  for (let e = grid; e && e !== document.body; e = e.parentElement) {
    const overflow = getComputedStyle(e).overflowY;
    if ((overflow === "auto" || overflow === "scroll") && e.scrollHeight > e.clientHeight) return e;
  }
  return document.scrollingElement;
}

// Scrolls the grid a step while a drag is held near the top or bottom edge of what scrolls it; stops once the pointer leaves the edge
// or the drag ends.
function autoScroll(o, x) {
  const scroller = scrollerOf(o.grid);
  if (!scroller) return;
  const stepOf = () => {
    const top = scroller === document.scrollingElement ? 0 : scroller.getBoundingClientRect().top + scroller.clientTop;
    return o.dragging ? x.AutoScrollStep(o.pointerY - top, scroller.clientHeight) : 0;
  };
  const step = () => {
    const delta = stepOf();
    const before = scroller.scrollTop;
    if (delta !== 0) scroller.scrollTop = before + delta;
    if (delta === 0 || scroller.scrollTop === before) stopAutoScroll(o);
  };
  if (!o.scroller && stepOf() !== 0) o.scroller = setInterval(step, 30);
}

function stopAutoScroll(o) {
  if (o.scroller) clearInterval(o.scroller);
  o.scroller = 0;
}

export async function attach(id, elementId) {
  const x = await exportsOf();
  const grid = document.getElementById(elementId);
  if (!grid) return;
  const abort = new AbortController();
  const signal = abort.signal;
  const o = { grid, abort, gap: -1, dragging: false, observer: null, pointerY: 0, scroller: 0 };
  organizers.set(id, o);

  grid.addEventListener("keydown", (e) => {
    if (e.defaultPrevented || e.target.closest("input,textarea,select")) return;
    if (x.OnKey(id, e.key, modifiers(e), columns(grid))) e.preventDefault();
  }, { signal });

  grid.addEventListener("dragstart", (e) => {
    const cell = e.target instanceof Element ? e.target.closest("[data-page]") : null;
    if (!cell || !grid.contains(cell) || !x.OnDragStart(id, Number(cell.dataset.page))) {
      e.preventDefault();
      return;
    }
    o.dragging = true;
    e.dataTransfer.effectAllowed = "move";
    e.dataTransfer.setData("text/plain", "broadside-pages");
  }, { signal });
  grid.addEventListener("dragover", (e) => {
    if (!o.dragging) return;
    o.pointerY = e.clientY;
    autoScroll(o, x);
    const gap = gapAt(grid, e);
    if (gap < 0) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = "move";
    showGap(o, gap);
  }, { signal });
  grid.addEventListener("dragleave", (e) => {
    if (o.dragging && !grid.contains(e.relatedTarget)) showGap(o, -1);
  }, { signal });
  grid.addEventListener("drop", (e) => {
    if (!o.dragging) return;
    e.preventDefault();
    const gap = gapAt(grid, e);
    o.dragging = false;
    stopAutoScroll(o);
    showGap(o, -1);
    if (gap >= 0) x.OnDrop(id, gap);
  }, { signal });
  grid.addEventListener("dragend", () => {
    o.dragging = false;
    stopAutoScroll(o);
    showGap(o, -1);
    x.OnDragEnd(id);
  }, { signal });

  o.observer = new ResizeObserver(() => x.OnColumns(id, columns(grid)));
  o.observer.observe(grid);
  x.OnColumns(id, columns(grid));
}

export function detach(id) {
  const o = organizers.get(id);
  if (!o) return;
  o.abort.abort();
  o.observer?.disconnect();
  stopAutoScroll(o);
  organizers.delete(id);
}

// Moves the keyboard focus to a page's thumbnail (after the keys moved the selection), and scrolls it into view.
export function focusPage(id, page) {
  const o = organizers.get(id);
  const target = o?.grid.querySelector(`:scope > [data-page="${page}"] [role=option]`);
  if (!target) return;
  if (o.grid.contains(document.activeElement)) target.focus({ preventScroll: true });
  target.scrollIntoView({ block: "nearest" });
}

// The column count after a render changed the cells.
export function measure(id) {
  const o = organizers.get(id);
  return o ? columns(o.grid) : 1;
}
