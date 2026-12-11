"use strict";

const deckLinkRoutes = (() => {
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

let deckLinkChoice = null,
  deckLinkSerial = 0;

function dismissDeckLink(cancelFocus = true) {
  const choice = deckLinkChoice;
  if (!choice) return;
  deckLinkChoice = null;
  clearTimeout(choice.timeout);
  choice.dialog.removeEventListener("close", choice.onClose);
  choice.shade.remove();
  if (choice.own && choice.dialog.open) choice.dialog.close();
  if (cancelFocus && choice.anchor?.isConnected) choice.anchor.focus({ preventScroll: true });
}
function offerDeckLink(raw, anchor) {
  const url = deckLinkRoutes.valid(raw);
  if (!url) {
    notice(t("This link can't be opened."));
    return;
  }
  dismissDeckLink(false);
  if (!anchor) anchor = document.activeElement;
  const dependency =
    anchor?.closest?.("dialog.nd-dep-dialog[open]") || document.querySelector("dialog.nd-dep-dialog[open]");
  const collection = window.DeckCollections?.collectionLink(url.href),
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
          window.DeckCollections.openLink(collection);
          return;
        }
        internal.disabled = true;
        note.textContent = t("Loading the mod page…");
        choice.timeout = setTimeout(() => {
          if (deckLinkChoice !== choice) return;
          note.textContent = t("Loading took too long. Try again or open it in your browser.");
          internal.disabled = false;
        }, 19000);
        catSend("resolveDeckLink", { value: id, url: url.href });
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
window.chrome?.webview?.addEventListener("message", (e) => {
  const m = e.data,
    c = deckLinkChoice;
  if (m?.type === "deckLinkOffer") {
    offerDeckLink(m.url);
    return;
  }
  if (m?.type !== "deckLinkResolved" || !c || m.id !== c.id || !c.shade.isConnected) return;
  clearTimeout(c.timeout);
  if (m.error || !m.card?.mod || !m.tab) {
    c.note.textContent = m.error || t("Mod not found.");
    if (c.internal) c.internal.disabled = false;
    return;
  }
  dismissDeckLink(false);
  if (c.dependency?.open) c.dependency.close();
  showCatalogDetails(m.card, m.tab);
});
