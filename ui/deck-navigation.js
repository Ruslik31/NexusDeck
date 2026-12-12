"use strict";
import { publish } from "./deck-globals.js";
import { setViewingShown, viewingShown } from "./viewing-history.js";
import { $ } from "./deck-dom.js";
import { game, paint, requestTrackedLibrary, restoreDeckView, selectView, shown, view } from "./deck.js";
import { deckLinkChoice, dismissDeckLink } from "./deck-links.js";
import { authorContext, leaveDeckAuthor } from "./catalog-authors.js";
import { closeGamePicker } from "./catalog-games.js";
import { closeGalleryViewer, galleryViewer } from "./catalog-mod.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckNavigation: [() => DeckNavigation],
});
export const DeckNavigation = (() => {
  const previous = [];
  const snapshot = () => ({ view, game, shown, viewingShown, scrollX, scrollY });
  function remember() {
    const current = snapshot(),
      last = previous.at(-1);
    if (last?.view === current.view && last.game === current.game) previous[previous.length - 1] = current;
    else previous.push(current);
    if (previous.length > 40) previous.shift();
  }
  function section(next) {
    // The author screen keeps its own return point.
    if (!authorContext && (view !== next || game)) remember();
    selectView(next, true);
  }
  function restorePrevious() {
    while (previous.length) {
      const saved = previous.pop();
      if (saved.view === view && saved.game === game) continue;
      restoreDeckView(saved);
      setViewingShown(saved.viewingShown);
      if (view === "tracked") requestTrackedLibrary();
      paint();
      document.querySelector(/** @type {"button"} */ ("#nav button.selected"))?.focus({ preventScroll: true });
      scrollTo(saved.scrollX, saved.scrollY);
      return true;
    }
    return false;
  }
  function closeOverlay() {
    const active = document.activeElement;
    const dialog = /** @type {HTMLDialogElement & {requestClose?: () => void}} */ (
      active?.closest?.("dialog[open]") || [...document.querySelectorAll("dialog[open]")].at(-1)
    );
    if (dialog) {
      if (deckLinkChoice?.dialog === dialog) {
        dismissDeckLink();
        return true;
      }
      if (galleryViewer?.node?.isConnected && dialog.contains(galleryViewer.node)) {
        closeGalleryViewer();
        return true;
      }
      // Respect cancel handlers (e.g. the dependencies dialog stays open during a pending operation).
      if (typeof dialog.requestClose === "function") dialog.requestClose();
      else if (dialog.dispatchEvent(new Event("cancel", { cancelable: true }))) dialog.close();
      return true;
    }
    if (!$("catGamePanel").hidden) {
      closeGamePicker(true);
      return true;
    }
    return false;
  }
  function back(allowPage) {
    if (closeOverlay()) return true;
    if (!allowPage) return false;
    const collection = /** @type {HTMLElement} */ (
      document.querySelector("#deckCollections:not([hidden]) #ndcDetail:not([hidden]) > [data-collection-back]")
    );
    if (collection) {
      collection.click();
      return true;
    }
    if (authorContext) {
      leaveDeckAuthor();
      return true;
    }
    return restorePrevious();
  }
  function editing(target) {
    const input = target?.closest?.("input");
    if (input && !/^(checkbox|radio|button|submit|reset|image|file|color|range|hidden)$/i.test(input.type)) return true;
    return !!target?.closest?.("textarea,select,[role=textbox]") || !!target?.isContentEditable;
  }
  window.addEventListener("keydown", (e) => {
    if (e.defaultPrevented || e.isComposing || e.shiftKey || e.ctrlKey || e.metaKey) return;
    const regular = !e.altKey && (e.key === "Backspace" || e.key === "Escape");
    const alternate = (e.altKey && e.key === "ArrowLeft") || (!e.altKey && e.key === "BrowserBack");
    if (!regular && !alternate) return;
    const typing = editing(e.target);
    if (e.key === "Backspace" && typing) return;
    if (e.repeat) {
      e.preventDefault();
      return;
    }
    if (back(!typing || alternate) || e.key !== "Escape") e.preventDefault();
  });
  return Object.freeze({ section, remember });
})();
