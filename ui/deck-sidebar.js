"use strict";
import { layoutPrefs, rememberLayout } from "./deck-layout.js";
(() => {
  const rail = document.querySelector(".rail"),
    toggle = document.getElementById("railToggle"),
    games = document.getElementById("games"),
    upgrade = document.getElementById("appUpgrade");
  const narrow = matchMedia("(max-width:660px)"),
    reduced = matchMedia("(prefers-reduced-motion: reduce)");
  const fixedButtons = [...rail.querySelectorAll("#nav button,#settings")];
  let hovered = null,
    focused = null,
    moving = null,
    animation = null;
  for (const button of fixedButtons) {
    const icon = button.firstElementChild,
      label = button.querySelector("[data-i18n]");
    icon?.setAttribute("aria-hidden", "true");
    if (label) button.setAttribute("aria-label", label.textContent.trim());
  }
  function stop() {
    animation?.cancel();
    animation = null;
    moving?.classList.remove("name-scrolling");
    moving = null;
  }
  function compact() {
    return layoutPrefs.sidebarMode === "compact" || (layoutPrefs.sidebarMode === "auto" && narrow.matches);
  }
  function showName() {
    const row = hovered?.isConnected ? hovered : focused?.isConnected ? focused : null;
    if (row === moving) return;
    stop();
    if (!row) return;
    if (compact() || reduced.matches) {
      row.title = row.getAttribute("aria-label") || "";
      return;
    }
    const lane = row.querySelector(".game-name"),
      name = lane?.firstElementChild;
    if (!name) return;
    const pixels = name.scrollWidth - lane.clientWidth;
    if (pixels <= 2) return;
    const distance = getComputedStyle(lane).direction === "rtl" ? pixels : -pixels;
    const slide = Math.max(850, Math.ceil((pixels / 36) * 1000));
    const lead = 420,
      tail = 760,
      turn = lead + slide + tail;
    row.classList.add("name-scrolling");
    moving = row;
    animation = name.animate(
      [
        { transform: "translateX(0px)", offset: 0 },
        { transform: "translateX(0px)", offset: lead / turn },
        { transform: "translateX(" + distance + "px)", offset: (lead + slide) / turn },
        { transform: "translateX(" + distance + "px)", offset: 1 },
      ],
      { duration: turn, iterations: 1, fill: "forwards" },
    );
  }
  function updateHints() {
    const collapsed = compact(),
      fallbackNames = collapsed || reduced.matches;
    for (const button of /** @type {HTMLElement[]} */ ([...fixedButtons, ...games.children])) {
      const label = button.getAttribute("aria-label");
      if (label && fallbackNames) button.title = label;
      else button.removeAttribute("title");
    }
    if (!upgrade.hidden) upgrade.title = upgrade.textContent.trim();
  }
  function render() {
    const collapsed = compact();
    document.body.classList.toggle("rail-compact", collapsed);
    toggle.setAttribute("aria-expanded", String(!collapsed));
    stop();
    updateHints();
    showName();
  }
  toggle.addEventListener("click", () => {
    layoutPrefs.sidebarMode = compact() ? "expanded" : "compact";
    rememberLayout();
    render();
  });
  const rowAt = (target) => (target instanceof Element ? target.closest("#games > button") : null);
  games.addEventListener("pointerover", (event) => {
    if (event.pointerType === "touch") return;
    const row = rowAt(event.target);
    if (row && row !== rowAt(event.relatedTarget)) {
      hovered = row;
      showName();
    }
  });
  games.addEventListener("pointerout", (event) => {
    const row = rowAt(event.target);
    if (row === hovered && row !== rowAt(event.relatedTarget)) {
      hovered = null;
      showName();
    }
  });
  games.addEventListener("focusin", (event) => {
    const row = rowAt(event.target);
    focused = row?.matches(":focus-visible") ? row : null;
    showName();
  });
  games.addEventListener("focusout", () => {
    focused = null;
    showName();
  });
  // The catalog may redraw the list when game artwork arrives.
  new MutationObserver(() => {
    updateHints();
    showName();
  }).observe(games, { childList: true });
  new MutationObserver(updateHints).observe(upgrade, {
    childList: true,
    attributes: true,
    attributeFilter: ["hidden"],
  });
  narrow.addEventListener("change", render);
  reduced.addEventListener("change", render);
  new ResizeObserver(() => {
    stop();
    showName();
  }).observe(games);
  render();
})();
// Loaded as an ES module; nothing outside this file uses its top-level names.
export {};
