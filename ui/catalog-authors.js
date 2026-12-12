"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { t } from "./deck-locale.js";
import { $, btn } from "./deck-dom.js";
import { formatDate, game, paint, restoreDeckView, selectView, shown, view } from "./deck.js";
import {
  catalogPrefsRestored,
  catalogRequest,
  catalogTag,
  catBusy,
  catGame,
  catGameName,
  catNum,
  catPage,
  catTimer,
  enterAuthorCatalog,
  forgetRestoreCategory,
  invalidateCatalogRequests,
  loadCatalog,
  loadCatalogCategories,
  resetCatalogStart,
  setCatalogGame,
  setTagText,
} from "./catalog.js";
import { offerDeckLink } from "./deck-links.js";
import { advancedFilters, restoreAdvancedState, setAdvancedFilters } from "./catalog-filters.js";
import { closeGamePicker, drawGamePicker } from "./catalog-games.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  authorContext: [() => authorContext],
  appendAuthorBy: [() => appendAuthorBy],
  authorQueryFields: [() => authorQueryFields],
  authorSearchControls: [() => authorSearchControls],
  openDeckAuthor: [() => openDeckAuthor],
  leaveDeckAuthor: [() => leaveDeckAuthor],
  restoreCatalogReturnScroll: [() => restoreCatalogReturnScroll],
  renderModAuthors: [() => renderModAuthors],
  clearAuthorContext: [() => clearAuthorContext],
});
export let authorContext = null,
  authorReturn = null,
  authorSerial = 0;
function authorName(raw) {
  return typeof raw === "string" ? raw.trim().slice(0, 100) : "";
}
function clickableAuthor(raw, known = null) {
  const name = authorName(raw);
  if (!name) return null;
  const button = btn(name, "deck-author-link", () => openDeckAuthor(name, known));
  button.title = t("Mods by: ") + name;
  return button;
}
export function appendAuthorBy(root, raw, known, suffix = "", prefix = "") {
  const author = clickableAuthor(raw, known);
  if (author && prefix) root.append(document.createTextNode(prefix));
  if (author) root.append(author);
  else if (!suffix) root.textContent = "Nexus Mods";
  if (suffix) root.append(document.createTextNode((author ? " · " : "") + suffix));
  return root;
}
export function authorQueryFields() {
  const fields = { mode: $("catSearchMode").value };
  if (!authorContext) return fields;
  if (authorContext.scope === "published" && authorContext.profile?.memberId)
    fields.authorId = String(authorContext.profile.memberId);
  else fields.credited = authorContext.name;
  return fields;
}
export function authorSearchControls() {
  const inProfile = !!authorContext,
    byAuthor = $("catSearchMode").value === "author";
  $("catQuery").placeholder = inProfile
    ? t("Search this author's mods")
    : byAuthor
      ? t("For example, sasnikol")
      : t("Name, Nexus link, or mod ID");
  $("catOpenAuthor").hidden = inProfile || !byAuthor || !authorName($("catQuery").value);
  const panel = $("catAuthorPanel");
  panel.hidden = !inProfile;
  $("catCatalogIntro").hidden = inProfile;
  if (!inProfile) return;
  const { name, profile, loading, error, scope } = authorContext;
  $("catAuthorName").textContent = profile?.name || name;
  const pic = $("catAuthorAvatar");
  const initial = $("catAuthorInitial");
  initial.textContent = (profile?.name || name).slice(0, 2).toLocaleUpperCase();
  let imageUrl = "";
  try {
    const u = new URL(profile?.avatar || "");
    if (u.protocol === "https:" && u.hostname === "avatars.nexusmods.com" && !u.port && !u.username && !u.password)
      imageUrl = u.href;
  } catch {}
  if (pic.dataset.authorImage !== imageUrl) {
    pic.dataset.authorImage = imageUrl;
    pic.hidden = !imageUrl;
    initial.hidden = !!imageUrl;
    if (imageUrl) pic.src = imageUrl;
    else pic.removeAttribute("src");
  }
  pic.onerror = () => {
    pic.hidden = true;
    initial.hidden = false;
  };
  $("catAuthorMode").value = scope;
  $("catAuthorMode").querySelector("[value=published]").disabled = !profile?.memberId;
  $("catAuthorSite").hidden = !profile?.memberId;
  $("catAuthorInfo").textContent = loading
    ? t("Looking up the Nexus Mods profile…")
    : profile
      ? t("Published by: ") + catNum.format(profile.modCount)
      : error
        ? t("The Nexus profile is unavailable. Showing mods with this author credit.")
        : t("No matching user account. Showing mods with this author credit.");
}
export function openDeckAuthor(raw, known = null) {
  const name = authorName(raw);
  if (!name) return;
  if (!authorContext) {
    authorReturn = {
      view,
      game,
      shown,
      scroll: window.scrollY,
      restorePrefs: !catalogPrefsRestored,
      catGame,
      catGameName,
      catPage,
      query: $("catQuery").value,
      mode: $("catSearchMode").value,
      sort: $("catSort").value,
      category: $("catCategory").value,
      categoryOptions: [...$("catCategory").options].map((o) => [o.textContent, o.value]),
      tag: catalogTag,
      advanced: advancedFilters,
    };
  }
  clearTimeout(catTimer);
  closeGamePicker();
  if ($("dialog").open) $("dialog").close();
  const profile =
    known && authorName(known.name).toLowerCase() === name.toLowerCase() && Number(known.memberId) > 0 ? known : null;
  authorContext = {
    name,
    profile,
    scope: profile ? "published" : "credited",
    loading: !profile,
    error: false,
    id: "author-" + ++authorSerial,
  };
  enterAuthorCatalog();
  setAdvancedFilters({});
  $("catQuery").value = "";
  $("catSearchMode").value = "title";
  $("catSort").value = "updated";
  setTagText("");
  if (view !== "catalog") selectView("catalog", false);
  else authorSearchControls();
  loadCatalogCategories();
  loadCatalog(0);
  if (!profile) requestAuthorProfile(authorContext);
  $("catAuthorPanel").scrollIntoView({ block: "start" });
  $("catAuthorBack").focus({ preventScroll: true });
}
export function leaveDeckAuthor(nextView = null) {
  if (!authorContext) return;
  const previous = authorReturn;
  authorContext = authorReturn = null;
  clearTimeout(catTimer);
  invalidateCatalogRequests();
  closeGamePicker();
  if (!previous) {
    authorSearchControls();
    loadCatalog(0);
    return;
  }
  setCatalogGame(previous.catGame, previous.catGameName);
  forgetRestoreCategory();
  restoreAdvancedState(previous.advanced || {});
  $("catQuery").value = previous.query;
  $("catSearchMode").value = previous.mode;
  $("catSort").value = previous.sort;
  const select = $("catCategory");
  select.replaceChildren(...previous.categoryOptions.map(([name, value]) => new Option(name, value)));
  select.value = previous.category;
  select.disabled = false;
  setTagText(previous.tag);
  authorSearchControls();
  drawGamePicker({ keepScroll: true });
  if (previous.restorePrefs && previous.view !== "catalog") {
    resetCatalogStart();
  } else loadCatalog(previous.catPage);
  if (nextView && nextView !== previous.view) {
    selectView(nextView, true);
    return;
  }
  if (previous.view !== "catalog") {
    restoreDeckView(previous);
    paint();
    window.scrollTo(0, previous.scroll);
  } else {
    const requestId = catalogRequest;
    requestAnimationFrame(() => {
      if (requestId === catalogRequest && !catBusy) window.scrollTo(0, previous.scroll);
      else catalogReturnScroll = { id: requestId, y: previous.scroll };
    });
    $("catQuery").focus({ preventScroll: true });
  }
}
let catalogReturnScroll = null;
$("catAuthorBack").onclick = () => leaveDeckAuthor();
$("catAuthorMode").onchange = () => {
  if (!authorContext) return;
  authorContext.scope = $("catAuthorMode").value;
  loadCatalog(0);
};
$("catAuthorSite").onclick = () => {
  const id = authorContext?.profile?.memberId;
  if (Number.isInteger(id) && id > 0) offerDeckLink("https://www.nexusmods.com/users/" + id + "?tab=user+files");
};
$("catOpenAuthor").onclick = () => openDeckAuthor($("catQuery").value);
$("catSearchMode").onchange = () => {
  clearTimeout(catTimer);
  authorSearchControls();
  loadCatalog(0);
};
function requestAuthorProfile(context) {
  DeckBridge.request("catalogAuthor", { name: context.name }).then((reply) => {
    if (authorContext !== context) return;
    const d = reply.data || {};
    context.loading = false;
    context.error = reply.status !== "ok" || !!d.error;
    context.profile = d.profile || null;
    if (context.profile?.memberId) {
      context.scope = "published";
      if (view === "catalog") loadCatalog(0);
    }
    authorSearchControls();
  });
}
// Called by ui/catalog.js when catalog request `id` has drawn its results.
export function restoreCatalogReturnScroll(id) {
  if (catalogReturnScroll?.id !== id) return;
  const y = catalogReturnScroll.y;
  catalogReturnScroll = null;
  window.scrollTo(0, y);
}
export function renderModAuthors(root, c, profile = null) {
  const m = c.mod,
    uploader = profile || c.uploader;
  root.replaceChildren();
  const author = clickableAuthor(m.author, uploader);
  if (author) root.append(author);
  if (uploader?.name && uploader.name.toLocaleLowerCase() !== authorName(m.author).toLocaleLowerCase()) {
    if (root.childNodes.length) root.append(document.createTextNode(" · "));
    root.append(document.createTextNode(t("Uploaded by: ")), clickableAuthor(uploader.name, uploader));
  }
  const suffix = [
    m.version ? "v" + m.version : "",
    c.downloads == null ? "" : "↓ " + catNum.format(c.downloads),
    m.updated ? t("Updated ") + formatDate(m.updated) : "",
  ]
    .filter(Boolean)
    .join(" · ");
  if (suffix) root.append(document.createTextNode((root.childNodes.length ? " · " : "") + suffix));
}
export function clearAuthorContext() {
  authorContext = authorReturn = null;
}
