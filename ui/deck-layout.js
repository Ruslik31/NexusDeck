"use strict";
import { publish } from "./deck-globals.js";
import { t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  layoutPrefs: [() => layoutPrefs],
  rememberLayout: [() => rememberLayout],
  updateModWindow: [() => updateModWindow],
  hideZoomTip: [() => hideZoomTip],
  setDeckZoom: [() => setDeckZoom],
  modResizeHandles: [() => modResizeHandles],
  deckLayoutSettings: [() => deckLayoutSettings],
});
const zoomLevels = [70, 80, 90, 100, 110, 125, 140, 150, 160];
const layoutStorage = "deckViewPreferences";
export let layoutPrefs = { zoom: 100, scaleModWindow: false, modWidth: 920, modHeight: 760, sidebarMode: "auto" };
try {
  const saved = JSON.parse(DeckDiskStorage.preferences.getItem(layoutStorage) || "{}");
  if (zoomLevels.includes(saved.zoom)) layoutPrefs.zoom = saved.zoom;
  layoutPrefs.scaleModWindow = saved.scaleModWindow === true;
  if (["compact", "expanded"].includes(saved.sidebarMode)) layoutPrefs.sidebarMode = saved.sidebarMode;
  if (Number.isFinite(saved.modWidth)) layoutPrefs.modWidth = Math.min(3000, Math.max(320, saved.modWidth));
  if (Number.isFinite(saved.modHeight)) layoutPrefs.modHeight = Math.min(2200, Math.max(300, saved.modHeight));
} catch {}
export function rememberLayout() {
  try {
    DeckDiskStorage.preferences.setItem(layoutStorage, JSON.stringify(layoutPrefs));
  } catch {}
}
export function updateModWindow() {
  const dialog = /** @type {HTMLDialogElement} */ (document.getElementById("dialog"));
  const factor = layoutPrefs.scaleModWindow ? 1 : layoutPrefs.zoom / 100;
  dialog.style.setProperty("--mod-gutter-x", 24 / (layoutPrefs.zoom / 100) + "px");
  dialog.style.setProperty("--mod-gutter-y", 20 / (layoutPrefs.zoom / 100) + "px");
  dialog.style.setProperty("--mod-w", layoutPrefs.modWidth / factor + "px");
  dialog.style.setProperty("--mod-h", layoutPrefs.modHeight / factor + "px");
}
const zoomTip = document.createElement("div");
zoomTip.id = "zoom-tip";
zoomTip.className = "zoom-tip";
zoomTip.setAttribute("popover", "manual");
const zoomValue = document.createElement("output");
zoomValue.setAttribute("aria-live", "polite");
zoomValue.setAttribute("aria-label", t("Interface zoom"));
const resetZoom = document.createElement("button");
resetZoom.type = "button";
resetZoom.className = "secondary";
resetZoom.textContent = t("Reset");
resetZoom.title = t("Reset zoom (Ctrl+0)");
const tipTitle = document.createElement("small");
tipTitle.textContent = t("Zoom");
zoomTip.append(tipTitle, zoomValue, resetZoom);
document.body.append(zoomTip);
let tipTimer;
function zoomTipShown() {
  const dialog = /** @type {HTMLDialogElement} */ (document.getElementById("dialog"));
  const parent = dialog.open ? dialog : document.body;
  if (zoomTip.parentElement !== parent) {
    if (zoomTip.matches(":popover-open")) zoomTip.hidePopover();
    parent.append(zoomTip);
  }
  zoomValue.value = layoutPrefs.zoom + "%";
  if (!zoomTip.matches(":popover-open")) zoomTip.showPopover();
  clearTimeout(tipTimer);
  tipTimer = setTimeout(hideZoomTip, 3600);
}
export function hideZoomTip() {
  if (!zoomTip.matches(":popover-open")) return;
  zoomTip.hidePopover();
}
export function setDeckZoom(value, show = true) {
  if (!zoomLevels.includes(value)) return;
  layoutPrefs.zoom = value;
  rememberLayout();
  updateModWindow();
  window.chrome?.webview?.postMessage({ action: "deckZoom", value: String(value) });
  if (show) zoomTipShown();
}
function bumpDeckZoom(dir) {
  const i = zoomLevels.indexOf(layoutPrefs.zoom);
  setDeckZoom(zoomLevels[Math.max(0, Math.min(zoomLevels.length - 1, i + dir))]);
}
resetZoom.onclick = () => setDeckZoom(100);
zoomTip.onmouseenter = () => clearTimeout(tipTimer);
zoomTip.onmouseleave = () => {
  clearTimeout(tipTimer);
  tipTimer = setTimeout(hideZoomTip, 1700);
};
let lastZoomWheel = -Infinity;
window.addEventListener(
  "wheel",
  (e) => {
    if (!e.ctrlKey || !e.deltaY) return;
    e.preventDefault();
    const now = performance.now();
    if (now - lastZoomWheel >= 85) {
      lastZoomWheel = now;
      bumpDeckZoom(e.deltaY < 0 ? 1 : -1);
    }
  },
  { capture: true, passive: false },
);
window.addEventListener(
  "keydown",
  (e) => {
    if (!e.ctrlKey || e.altKey || e.metaKey) return;
    const key = e.key,
      code = e.code;
    const direction =
      key === "+" || key === "=" || code === "NumpadAdd"
        ? 1
        : key === "-" || key === "_" || code === "NumpadSubtract"
          ? -1
          : 0;
    if (!direction && key !== "0" && code !== "Numpad0") return;
    e.preventDefault();
    e.stopPropagation();
    if (direction) bumpDeckZoom(direction);
    else setDeckZoom(100);
  },
  true,
);
document.getElementById("dialog").addEventListener("close", hideZoomTip);
function resizeHandle(axis) {
  const edge = document.createElement("button");
  edge.type = "button";
  edge.className = "mod-resize mod-resize-" + axis;
  edge.setAttribute(
    "aria-label",
    axis === "e" ? t("Resize card width") : axis === "s" ? t("Resize card height") : t("Resize card"),
  );
  if (axis !== "se") edge.tabIndex = -1;
  edge.title = axis === "se" ? t("Drag to resize. Double-click to restore the default size.") : "";
  let drag = null;
  const scale = () => (layoutPrefs.scaleModWindow ? 1 : layoutPrefs.zoom / 100);
  function change(width, height) {
    const px = scale(),
      maxW = Math.max(280, window.innerWidth - 2400 / layoutPrefs.zoom),
      maxH = Math.max(260, window.innerHeight - 2000 / layoutPrefs.zoom);
    const minW = Math.min((530 * 100) / layoutPrefs.zoom, maxW),
      minH = Math.min((410 * 100) / layoutPrefs.zoom, maxH);
    if (width != null) layoutPrefs.modWidth = Math.max(320, Math.min(maxW, Math.max(minW, width)) * px);
    if (height != null) layoutPrefs.modHeight = Math.max(300, Math.min(maxH, Math.max(minH, height)) * px);
    updateModWindow();
  }
  edge.onpointerdown = (e) => {
    if (e.button !== 0) return;
    const r = document.getElementById("dialog").getBoundingClientRect();
    drag = { id: e.pointerId, x: e.clientX, y: e.clientY, w: r.width, h: r.height, moved: false };
    edge.setPointerCapture(e.pointerId);
    e.preventDefault();
  };
  edge.onpointermove = (e) => {
    if (drag?.id !== e.pointerId) return;
    const dx = e.clientX - drag.x,
      dy = e.clientY - drag.y;
    if (!drag.moved && Math.hypot(dx, dy) < 2) return;
    drag.moved = true;
    change(axis.includes("e") ? drag.w + dx * 2 : null, axis.includes("s") ? drag.h + dy * 2 : null);
  };
  edge.onlostpointercapture = () => {
    if (drag?.moved) rememberLayout();
    drag = null;
  };
  edge.onkeydown = (e) => {
    if (!["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown"].includes(e.key)) return;
    e.preventDefault();
    const r = document.getElementById("dialog").getBoundingClientRect(),
      step = e.shiftKey ? 50 : 16;
    change(
      e.key === "ArrowRight" ? r.width + step : e.key === "ArrowLeft" ? r.width - step : null,
      e.key === "ArrowDown" ? r.height + step : e.key === "ArrowUp" ? r.height - step : null,
    );
    rememberLayout();
  };
  edge.ondblclick = () => {
    if (axis.includes("e")) layoutPrefs.modWidth = 920;
    if (axis.includes("s")) layoutPrefs.modHeight = 760;
    rememberLayout();
    updateModWindow();
  };
  return edge;
}
export function modResizeHandles() {
  return ["e", "s", "se"].map(resizeHandle);
}
export function deckLayoutSettings() {
  const row = document.createElement("label");
  row.className = "layout-setting";
  const checkbox = document.createElement("input");
  checkbox.type = "checkbox";
  checkbox.checked = layoutPrefs.scaleModWindow;
  checkbox.addEventListener("change", () => {
    layoutPrefs.scaleModWindow = checkbox.checked;
    rememberLayout();
    updateModWindow();
  });
  const label = document.createElement("span");
  label.textContent = t("Resize the card with interface zoom");
  row.append(checkbox, label);
  return row;
}
setDeckZoom(layoutPrefs.zoom, false);
