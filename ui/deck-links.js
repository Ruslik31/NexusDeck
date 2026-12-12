"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { t } from "./deck-locale.js";
import { $, btn, el, send } from "./deck-dom.js";
import { modal, notice } from "./deck.js";
import { showCatalogDetails } from "./catalog-mod.js";
import { DeckCollections } from "./collections.js";
// Names the host or the native QA use by name; see deck-globals.js.
publish({
  deckLinkRoutes: [() => deckLinkRoutes],
  deckLinkChoice: [() => deckLinkChoice],
  dismissDeckLink: [() => dismissDeckLink],
  offerDeckLink: [() => offerDeckLink],
});

export const deckLinkRoutes = (() => {
  const tabs = new Map(
    Object.entries({
      description: "desc",
      files: "files",
      requirements: "req",
      posts: "posts",
      images: "images",
      videos: "videos",
      docs: "docs",
      articles: "articles",
      bugs: "bugs",
      stats: "stats",
      forum: "forum",
      logs: "activity",
      activity: "activity",
      changelog: "logs",
    }),
  );
  function valid(raw) {
    if (typeof raw !== "string" || !raw || raw.length > 2100 || /[\u0000-\u001f\u007f]/u.test(raw)) return null;
    try {
      const url = new URL(raw);
      if (
        !["https:", "http:"].includes(url.protocol) ||
        url.username ||
        url.password ||
        !/^([a-z0-9-]+\.)+[a-z0-9-]+$/i.test(url.hostname) ||
        /^[\d.]+$/.test(url.hostname) ||
        /\.(?:localhost|local|internal|test|invalid)$/i.test(url.hostname)
      )
        return null;
      return url;
    } catch {
      return null;
    }
  }
  function route(url) {
    if (url.protocol !== "https:" || url.port || !["www.nexusmods.com", "nexusmods.com"].includes(url.hostname))
      return null;
    const path = url.pathname.match(/^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/mods\/([1-9][0-9]{0,9})\/?$/i);
    if (!path || Number(path[2]) > 2147483647) return null;
    let selector = "description",
      sawTab = false;
    for (const [key, val] of url.searchParams) {
      if (/^utm_[a-z0-9_]+$/i.test(key) || key.toLowerCase() === "source_placement") continue;
      if (key.toLowerCase() !== "tab" || sawTab || !/^[a-z]+$/i.test(val)) return null;
      selector = val.toLowerCase();
      sawTab = true;
    }
    if (url.hash) {
      if (url.hash !== "#requirements" || selector !== "description") return null;
      selector = "requirements";
    }
    return tabs.get(selector) || null;
  }
  return { valid, route };
})();

export let deckLinkChoice = null,
  deckLinkSerial = 0;

export function dismissDeckLink(cancelFocus = true) {
  const choice = deckLinkChoice;
  if (!choice) return;
  deckLinkChoice = null;
  choice.dialog.removeEventListener("close", choice.onClose);
  choice.shade.remove();
  if (choice.own && choice.dialog.open) choice.dialog.close();
  if (cancelFocus && choice.anchor?.isConnected) choice.anchor.focus({ preventScroll: true });
}
export function offerDeckLink(raw, anchor) {
  const url = deckLinkRoutes.valid(raw);
  if (!url) {
    notice(t("This link can't be opened."));
    return;
  }
  dismissDeckLink(false);
  if (!anchor) anchor = document.activeElement;
  const dependency =
    anchor?.closest?.("dialog.nd-dep-dialog[open]") || document.querySelector("dialog.nd-dep-dialog[open]");
  const collection = DeckCollections.collectionLink(url.href),
    tab = collection ? "collection" : deckLinkRoutes.route(url),
    dialog = dependency || $("dialog"),
    own = !dialog.open;
  const shade = el("div", "deck-link-shade"),
    panel = el("section", "deck-link-panel");
  const id = "deck-link-" + ++deckLinkSerial,
    heading = el("h3", "deck-link-title", tab ? t("Where should this link open?") : t("Open in browser?"));
  heading.id = id + "-title";
  panel.setAttribute("role", "dialog");
  panel.setAttribute("aria-modal", "true");
  panel.setAttribute("aria-labelledby", heading.id);
  const description = el("p", "deck-link-address", url.hostname + url.pathname + (url.search || "") + (url.hash || ""));
  description.title = url.href;
  const note = el(
    "p",
    "deck-link-state",
    tab ? t("This mod page can open right in Nexus Deck.") : t("This link can only open in a browser."),
  );
  note.setAttribute("role", "status");
  const actions = el("div", "deck-link-actions");
  const cancel = btn(t("Cancel"), "secondary", () => dismissDeckLink());
  const browser = btn(t("In browser ↗"), tab ? "secondary" : "primary", () => {
    dismissDeckLink();
    send("openDescriptionLink", url.href);
  });
  const internal = tab
    ? btn(t("In Nexus Deck"), "primary", () => {
        const choice = deckLinkChoice;
        if (!choice || choice.id !== id || internal.disabled) return;
        if (collection) {
          dismissDeckLink(false);
          if (dependency?.open) dependency.close();
          if ($("dialog").open) $("dialog").close();
          DeckCollections.openLink(collection);
          return;
        }
        internal.disabled = true;
        note.textContent = t("Loading the mod page…");
        // The host always answers, with an error message after its own 17 s limit.
        DeckBridge.request("resolveDeckLink", { url: url.href }).then((reply) => {
          if (deckLinkChoice !== choice || !choice.shade.isConnected) return;
          const m = reply.data || {};
          if (reply.status !== "ok" || m.error || !m.card?.mod || !m.tab) {
            note.textContent = m.error || t("Mod not found.");
            internal.disabled = false;
            return;
          }
          dismissDeckLink(false);
          if (choice.dependency?.open) choice.dependency.close();
          showCatalogDetails(m.card, m.tab);
        });
      })
    : null;
  if (internal) actions.append(internal);
  actions.append(browser, cancel);
  panel.append(heading, description, note, actions);
  shade.append(panel);
  if (own) modal([shade]);
  else dialog.append(shade);
  const onClose = () => {
    if (deckLinkChoice?.id === id && !dialog.open) dismissDeckLink(false);
  };
  deckLinkChoice = { id, shade, panel, anchor, dialog, own, dependency, note, internal, onClose };
  shade.addEventListener("pointerdown", (e) => {
    if (e.target === shade) dismissDeckLink();
  });
  panel.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      dismissDeckLink();
      return;
    }
    if (e.key !== "Tab") return;
    const list = Array.from(panel.querySelectorAll("button:not(:disabled)"));
    if (e.shiftKey && document.activeElement === list[0]) {
      e.preventDefault();
      list.at(-1)?.focus();
    } else if (!e.shiftKey && document.activeElement === list.at(-1)) {
      e.preventDefault();
      list[0]?.focus();
    }
  });
  dialog.addEventListener("close", onClose);
  (internal || cancel).focus();
}
DeckBridge.on("deckLinkOffer", (m) => offerDeckLink(m.url));
