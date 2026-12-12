"use strict";
import { publish } from "./deck-globals.js";
import { catalogLinkTarget } from "./catalog-rules.js";
import { DeckBridge } from "./bridge.js";
import { DeckLocale, t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
import { updateViewingHistoryMarks } from "./viewing-history.js";
import { $, btn, el, send } from "./deck-dom.js";
import {
  artwork,
  formatDate,
  games,
  label,
  neatRow,
  notice,
  rememberListPosition,
  requestTrackedLibrary,
  selectView,
  state,
  view,
} from "./deck.js";
import { DeckTranslation } from "./deck-translation.js";
import { DeckDependencies } from "./mod-dependencies.js";
import {
  appendAuthorBy,
  authorContext,
  authorQueryFields,
  authorSearchControls,
  openDeckAuthor,
  restoreCatalogReturnScroll,
} from "./catalog-authors.js";
import {
  advancedFilters,
  catalogFacetState,
  drawAdvancedSummary,
  normalizeAdvanced,
  resetAdvancedFacets,
  setAdvancedFilters,
} from "./catalog-filters.js";
import {
  cancelGameRequests,
  catalogGameSort,
  catGameScope,
  catGamesTimer,
  closeGamePicker,
  drawGamePicker,
  forgetTrackedGames,
  leaveTrackedScope,
  loadCatalogGames,
  pickCatalogGame,
  pickerContext,
  refreshMineGames,
  setGamePickerState,
  syncGameSortLabel,
  updateGamePickerContext,
  updatePickerArtwork,
} from "./catalog-games.js";
import {
  applyModFileReceipt,
  cancelDetailRequest,
  catalogBadge,
  closeGalleryViewer,
  downloadMarks,
  galleryViewer,
  modSheet,
  nextLatestSerial,
  showCatalogDetails,
} from "./catalog-mod.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  catalogRequest: [() => catalogRequest],
  catPage: [() => catPage, (v) => (catPage = v)],
  catTotal: [() => catTotal, (v) => (catTotal = v)],
  catRows: [() => catRows, (v) => (catRows = v)],
  catBusy: [() => catBusy, (v) => (catBusy = v)],
  catHasError: [() => catHasError, (v) => (catHasError = v)],
  catStarted: [() => catStarted, (v) => (catStarted = v)],
  catTimer: [() => catTimer],
  catGame: [() => catGame, (v) => (catGame = v)],
  catGameName: [() => catGameName, (v) => (catGameName = v)],
  catNum: [() => catNum],
  catSend: [() => catSend],
  catalogLayout: [() => catalogLayout],
  catalogPrefsKey: [() => catalogPrefsKey],
  catalogPrefsRestored: [() => catalogPrefsRestored, (v) => (catalogPrefsRestored = v)],
  restoreCategory: [() => restoreCategory],
  saveCatalogPrefs: [() => saveCatalogPrefs],
  syncCatalogVisibility: [() => syncCatalogVisibility],
  catRendered: [() => catRendered, (v) => (catRendered = v)],
  lastCatalogQuery: [() => lastCatalogQuery],
  loadCatalog: [() => loadCatalog],
  loadCatalogCategories: [() => loadCatalogCategories],
  drawCatalog: [() => drawCatalog],
  catalogTag: [() => catalogTag],
  catalogTagOptions: [() => catalogTagOptions],
  setTagText: [() => setTagText],
  applyCatalogTag: [() => applyCatalogTag],
  startQuickCatalog: [() => startQuickCatalog],
  makeCatalogDownloadPair: [() => makeCatalogDownloadPair],
  forgetRestoreCategory: [() => forgetRestoreCategory],
  setCatalogGame: [() => setCatalogGame],
  enterAuthorCatalog: [() => enterAuthorCatalog],
  invalidateCatalogRequests: [() => invalidateCatalogRequests],
  resetCatalogStart: [() => resetCatalogStart],
});
export let catalogRequest = 0,
  categoryRequest = 0,
  catPage = 0,
  catTotal = 0,
  catRows = [],
  catBusy = false,
  catHasError = false,
  catStarted = false,
  catTimer,
  catGame = "",
  catGameName = "";
export const catNum = new Intl.NumberFormat(DeckLocale.language);
export const catSend = (action, data) => window.chrome?.webview?.postMessage({ action, ...data });

let catalogLinkSerial = 0,
  catalogLinkJob = null;
const catalogLinkInput = $("catQuery");
catalogLinkInput.maxLength = 2100;
function clearCatalogLink() {
  clearTimeout(catalogLinkJob?.timeout);
  catalogLinkJob = null;
}
function renderCatalogLinkStatus() {
  const job = catalogLinkJob;
  if (!job || job.raw !== catalogLinkInput.value) return;
  $("catStatus").textContent = job.error || t("Searching Nexus Mods…");
  $("catRetry").hidden = !job.error;
  $("catOpenAuthor").hidden = true;
}
function startCatalogLink(target) {
  const raw = catalogLinkInput.value,
    key = JSON.stringify(target);
  if (catalogLinkJob?.raw === raw && catalogLinkJob.key === key && !catalogLinkJob.error) {
    renderCatalogLinkStatus();
    return;
  }
  clearCatalogLink();
  clearTimeout(catTimer);
  ++catalogRequest;
  catBusy = catHasError = false;
  passiveCatalogId = "";
  const id = "catalog-link-" + ++catalogLinkSerial,
    job = { id, raw, key, error: "" };
  catalogLinkJob = job;
  job.timeout = setTimeout(() => {
    if (catalogLinkJob !== job) return;
    job.error = t("The Nexus link lookup timed out. Try again.");
    renderCatalogLinkStatus();
  }, 19000);
  drawCatalog(true);
  DeckBridge.request("catalogSearchLink", target).then((reply) =>
    acceptCatalogSearchLink({ ...(reply.status === "ok" && reply.data ? reply.data : { error: true }), id }),
  );
}
function acceptCatalogSearchLink(d) {
  const job = catalogLinkJob;
  if (!job || d.id !== job.id || catalogLinkInput.value !== job.raw || view !== "catalog") return;
  clearTimeout(job.timeout);
  if (d.error || (!d.card?.mod && !d.profile?.memberId && !d.game?.domain)) {
    job.error = t("Nexus Deck could not open this link. Check the URL and try again.");
    renderCatalogLinkStatus();
    return;
  }
  clearCatalogLink();
  catalogLinkInput.value = d.game ? "" : lastCatalogQuery?.term || "";
  authorSearchControls();
  if (d.game) {
    pickCatalogGame(d.game.domain, d.game.name);
    return;
  }
  if (d.profile) {
    openDeckAuthor(d.profile.name, d.profile);
    return;
  }
  drawCatalog(true);
  showCatalogDetails(d.card, d.tab || "desc");
}

export let catalogLayout = "grid";
try {
  catalogLayout = DeckDiskStorage.preferences.getItem("deckCatalogLayout") === "list" ? "list" : "grid";
} catch {}
const catalogLayouts = [
  ["catGridBtn", "grid"],
  ["catListBtn", "list"],
];
for (const [id, value] of catalogLayouts)
  $(id).onclick = () => {
    catalogLayout = value;
    try {
      DeckDiskStorage.preferences.setItem("deckCatalogLayout", value);
    } catch {}
    drawCatalog();
  };
export const catalogPrefsKey = "nexusDeck.catalog.v1";
export let catalogPrefsRestored = false,
  restoreCategory = null;
export function saveCatalogPrefs() {
  if (authorContext || catalogLinkTarget($("catQuery").value, catGame)) return;
  try {
    DeckDiskStorage.preferences.setItem(
      catalogPrefsKey,
      JSON.stringify({
        game: catGame,
        gameName: catGameName,
        term: $("catQuery").value,
        sort: $("catSort").value,
        mode: $("catSearchMode").value,
        category: restoreCategory ?? $("catCategory").value,
        tag: catalogTag,
        advanced: advancedFilters,
        scope: catGameScope,
        gameOrder: pickerContext === "catalog" ? $("catGameSort").value : catalogGameSort,
      }),
    );
  } catch {}
}
function restoreCatalogPrefs() {
  let prefs;
  try {
    prefs = JSON.parse(DeckDiskStorage.preferences.getItem(catalogPrefsKey) || "{}");
  } catch {
    return;
  }
  if (!prefs || typeof prefs !== "object") return;
  setAdvancedFilters(normalizeAdvanced(prefs.advanced));
  if (typeof prefs.game === "string" && /^[a-z0-9][a-z0-9_-]{0,80}$/.test(prefs.game)) {
    catGame = prefs.game;
    catGameName = typeof prefs.gameName === "string" ? prefs.gameName.slice(0, 120) : label(catGame);
  }
  if (typeof prefs.term === "string") $("catQuery").value = prefs.term.slice(0, 100);
  if (["all", "title", "author"].includes(prefs.mode)) $("catSearchMode").value = prefs.mode;
  if ([...$("catSort").options].some((o) => o.value === prefs.sort)) $("catSort").value = prefs.sort;
  if (typeof prefs.category === "string" && prefs.category.length > 0 && prefs.category.length <= 120)
    restoreCategory = prefs.category;
  if (typeof prefs.tag === "string" && prefs.tag.length <= 100) setTagText(prefs.tag);
  setGamePickerState({
    scope: ["all", "mine", "tracked"].includes(prefs.scope) ? prefs.scope : "",
    sort: ["name", "total", "recent", "popular"].includes(prefs.gameOrder)
      ? prefs.gameOrder
      : prefs.gameSort === "name"
        ? "name"
        : "default",
  });
  $("catGameSort").value = catalogGameSort;
  syncGameSortLabel();
}
export function syncCatalogVisibility() {
  const active = view === "catalog",
    panel = $("catalog");
  panel.hidden = !active;
  document.querySelectorAll(/** @type {"div"} */ (".hero,.metrics,.collection")).forEach((n) => (n.hidden = active));
  $("exports").hidden = active;
  if (!active) return;
  updateGamePickerContext();
  authorSearchControls();
  if (!catStarted) {
    catStarted = true;
    if (!catalogPrefsRestored) {
      catalogPrefsRestored = true;
      restoreCatalogPrefs();
    }
    loadCatalogGames();
    loadCatalogCategories();
    if (restoreCategory) {
      catBusy = true;
      drawCatalog();
    } else loadCatalog(0);
  } else if (!catRendered) drawCatalog();
}
export let catRendered = false,
  passiveCatalogId = "",
  lastPassiveCatalog = 0,
  lastCatalogQuery = /** @type {CatalogSearchRequest | null} */ (null),
  visibleSyncTimer;
export function loadCatalog(page = 0) {
  const target = catalogLinkTarget(catalogLinkInput.value, catGame);
  if (target) {
    startCatalogLink(target);
    return;
  }
  clearCatalogLink();
  catPage = page;
  catBusy = true;
  catHasError = false;
  passiveCatalogId = "";
  saveCatalogPrefs();
  authorSearchControls();
  drawCatalog();
  lastCatalogQuery = {
    term: $("catQuery").value.trim().slice(0, 100),
    game: catGame,
    category: $("catCategory").value,
    tag: catalogTag,
    sort: $("catSort").value,
    page: String(page),
    advanced: advancedFilters,
    ...authorQueryFields(),
  };
  drawAdvancedSummary();
  requestCatalogPage(++catalogRequest);
}
// The reply for catalog request `id`; a newer request or a reset makes it stale.
function requestCatalogPage(id) {
  DeckBridge.request("catalogSearch", lastCatalogQuery).then((reply) => {
    if (id !== catalogRequest) return;
    const passive = String(id) === passiveCatalogId;
    if (reply.status === "ok" && Array.isArray(reply.data?.rows)) {
      passiveCatalogId = "";
      catRows = reply.data.rows;
      catTotal = reply.data.total;
      catPage = reply.data.page;
      catBusy = catHasError = false;
      drawCatalog(passive);
      restoreCatalogReturnScroll(id);
    } else if (passive) passiveCatalogId = "";
    else {
      catBusy = false;
      catHasError = true;
      drawCatalog();
    }
  });
}
function refreshVisibleLists(force = false) {
  clearTimeout(visibleSyncTimer);
  visibleSyncTimer = setTimeout(
    () => {
      if (!state.connected || state.demo) return;
      if (view === "tracked") requestTrackedLibrary(force);
      if (
        view !== "catalog" ||
        catBusy ||
        catHasError ||
        !lastCatalogQuery ||
        passiveCatalogId ||
        $("dialog").open ||
        !$("catGamePanel").hidden ||
        Date.now() - lastPassiveCatalog < 30000
      )
        return;
      if (
        $("catQuery").value.trim().slice(0, 100) !== lastCatalogQuery.term ||
        $("catTagQuery").value !== lastCatalogQuery.tag
      )
        return;
      passiveCatalogId = String(++catalogRequest);
      lastPassiveCatalog = Date.now();
      requestCatalogPage(catalogRequest);
    },
    force ? 1800 : 350,
  );
}

export function loadCatalogCategories() {
  resetAdvancedFacets();
  $("catCategory").replaceChildren(new Option(t("All categories"), ""));
  $("catCategory").disabled = true;
  const id = ++categoryRequest;
  DeckBridge.request("catalogCategories", { game: catGame }).then((reply) => {
    if (id !== categoryRequest) return;
    acceptCatalogCategories(
      reply.status === "ok" && Array.isArray(reply.data?.rows) ? reply.data : { rows: [], tags: [], error: true },
    );
  });
}
function cardCatalog(c) {
  const m = c.mod;
  games[m.game] = c.gameName || m.game;
  const box = el("article", "card cat-card"),
    fav = btn(state.stars[m.uid] ? "★" : "☆", "favor" + (state.stars[m.uid] ? " on" : ""), () => send("star", m.uid));
  box.dataset.uid = m.uid;
  fav.setAttribute("aria-label", t("Favorite: ") + m.name);
  fav.setAttribute("aria-pressed", String(!!state.stars[m.uid]));
  const body = el("div", "body");
  const title = btn(m.name, "name", () => showCatalogDetails(c));
  title.title = m.name;
  body.append(
    title,
    appendAuthorBy(el("div", "by"), m.author, c.uploader, c.category),
    el("p", "cat-summary", m.summary || t("No summary available.")),
  );
  const meta = el("div", "meta");
  meta.append(
    el("span", "tag", "↓ " + catNum.format(c.downloads)),
    el("span", "", "★ " + catNum.format(m.endorsements)),
    el("span", "", m.version ? "v" + m.version : ""),
  );
  body.append(meta);
  const bar = el("div", "cat-actions");
  bar.append(
    makeCatalogDownloadPair(c),
    btn(t("Versions"), "secondary", () => showCatalogDetails(c, "files")),
  );
  if (m.updated) body.append(el("small", "cat-updated", t("Updated ") + formatDate(m.updated)));
  body.append(catalogBadge(c));
  const chips = catalogTagChips(c.tags, 3);
  if (chips.children.length) body.append(chips);
  body.append(bar);
  box.append(artwork(m), fav, body);
  return box;
}
export function drawCatalog(keepPosition = false) {
  catRendered = true;
  const out = $("catCards"),
    restore = keepPosition ? rememberListPosition(out) : () => {};
  $("catRetry").hidden = !catHasError;
  out.classList.toggle("list", catalogLayout === "list");
  for (const [id, value] of catalogLayouts) {
    $(id).classList.toggle("active", value === catalogLayout);
    $(id).setAttribute("aria-pressed", String(value === catalogLayout));
  }
  if (catBusy) {
    $("catStatus").textContent = t("Loading the catalog…");
    out.replaceChildren(el("div", "empty", t("Loading mods from Nexus Mods…")));
  } else if (catHasError) {
    $("catStatus").textContent = t("Connection error");
    out.replaceChildren(el("div", "empty", t("Couldn't load the catalog. Try the request again.")));
  } else {
    $("catStatus").textContent = t("Results: ") + catNum.format(catTotal);
    out.replaceChildren(...catRows.map((c) => (catalogLayout === "list" ? neatRow(c.mod, c) : cardCatalog(c))));
    if (!catRows.length) out.append(el("div", "empty", t("No mods found. Change your search or clear some filters.")));
  }
  drawCatalogPages();
  renderCatalogLinkStatus();
  restore();
}

export let catalogTag = "",
  catalogTagOptions = [];
export function setTagText(value) {
  catalogTag = value;
  $("catTagQuery").value = value;
  $("catTagClear").hidden = !value;
}
export function applyCatalogTag() {
  const input = $("catTagQuery"),
    raw = input.value.trim();
  if (!raw) {
    setTagText("");
    loadCatalog(0);
    return;
  }
  const choice = catalogTagOptions.find(
    (t) =>
      t.label.toLocaleLowerCase() === raw.toLocaleLowerCase() ||
      t.value.toLocaleLowerCase() === raw.toLocaleLowerCase(),
  );
  if (choice) {
    setTagText(choice.value);
    loadCatalog(0);
  } else if (raw === catalogTag) return;
  else {
    setTagText(catalogTag);
    notice(t("Choose a tag from the suggestions."));
  }
}
function selectTagFromMod(tag) {
  if (!tag) return;
  if (galleryViewer) closeGalleryViewer();
  if ($("dialog").open) $("dialog").close();
  if (view !== "catalog") selectView("catalog", false);
  $("catQuery").value = "";
  $("catCategory").value = "";
  restoreCategory = null;
  setAdvancedFilters({});
  setTagText(tag);
  loadCatalog(0);
}
export function catalogTagChips(tags, limit = 30) {
  const row = el("div", "catalog-tag-chips");
  for (const tag of (Array.isArray(tags) ? tags : []).slice(0, limit)) {
    if (typeof tag !== "string" || !tag.trim()) continue;
    const b = btn(tag, "catalog-tag-chip", () => selectTagFromMod(tag));
    b.title = t("Find mods tagged “{0}”", tag);
    row.append(b);
  }
  return row;
}
const quickCatalogJobs = new Map();
export function startQuickCatalog(c, button, originSheet = null, manager = false) {
  const m = c.mod;
  if (quickCatalogJobs.has(m.uid)) return;
  const id = String(nextLatestSerial());
  quickCatalogJobs.set(m.uid, { id, c, button, originSheet, manager, text: button.textContent });
  if (originSheet) {
    button.disabled = true;
    button.textContent = "…";
  }
  updateCatalogDownloadButtons(m.uid);
  DeckBridge.request("downloadLatest", { uid: m.uid, mode: manager ? "manager" : "" }).then((reply) =>
    acceptCatalogQuick({ ...latestReply(reply), uid: m.uid, id }),
  );
}
// downloadLatest replies: the host's answer, or its failure shape ({ choose, error }).
export function latestReply(reply) {
  return reply.data && typeof reply.data === "object"
    ? reply.data
    : { choose: true, error: t("Deck couldn't accept the request. Try again.") };
}
function makeQuickCatalog(c, compact = false) {
  const m = c.mod,
    button = btn(
      compact ? "↓" : t("↓ Download"),
      "primary catalog-quick" + (compact ? " catalog-quick-mini" : ""),
      () => startQuickCatalog(c, button),
    );
  button.dataset.quickUid = m.uid;
  paintCatalogDownloadButton(button);
  button.title = t("Download the latest main file in the background");
  button.setAttribute("aria-label", t("Download the latest version: ") + m.name);
  return button;
}
export function makeCatalogDownloadPair(c, compact = false) {
  const pair = el("div", "catalog-download-pair"),
    label = t("Download with Manager");
  const manager = btn("", "secondary catalog-quick catalog-manager-quick", () =>
    startQuickCatalog(c, manager, null, true),
  );
  const ns = "http://www.w3.org/2000/svg",
    icon = document.createElementNS(ns, "svg"),
    path = document.createElementNS(ns, "path");
  icon.setAttribute("viewBox", "0 0 24 24");
  icon.setAttribute("aria-hidden", "true");
  path.setAttribute("d", "M12 3v10m-4-4 4 4 4-4M7 15l-4 5h18l-4-5M9 17h6");
  icon.append(path);
  manager.append(icon);
  manager.append(el("span", "catalog-manager-pending", "…"));
  manager.dataset.quickUid = c.mod.uid;
  manager.title = label;
  manager.setAttribute("aria-label", label + ": " + c.mod.name);
  paintCatalogDownloadButton(manager);
  pair.append(makeQuickCatalog(c, compact), manager);
  return pair;
}
function paintCatalogDownloadButton(button) {
  const job = quickCatalogJobs.get(button.dataset.quickUid),
    manager = button.classList.contains("catalog-manager-quick");
  const pending = !!job && job.manager === manager;
  button.disabled = !!job;
  button.setAttribute("aria-busy", String(pending));
  if (!manager)
    button.textContent = pending ? "…" : button.classList.contains("catalog-quick-mini") ? "↓" : t("↓ Download");
}
function updateCatalogDownloadButtons(uid) {
  for (const button of document.querySelectorAll(/** @type {"button"} */ (".catalog-quick")))
    if (button.dataset.quickUid === uid) paintCatalogDownloadButton(button);
}
function acceptCatalogQuick(d) {
  const job = quickCatalogJobs.get(d.uid);
  if (job?.id !== d.id) return;
  quickCatalogJobs.delete(d.uid);
  if (job.originSheet && job.button?.isConnected) {
    job.button.disabled = false;
    job.button.textContent = job.text;
  }
  updateCatalogDownloadButtons(d.uid);
  if (d.qa) window.qaCatalogQuick = d;
  if (d.error) notice(d.error);
  else if (!d.choose && !d.requirements && !d.qa)
    notice(t("Queued: ") + job.c.mod.name + (d.version ? " · v" + d.version : ""));
  if (
    job.originSheet
      ? modSheet !== job.originSheet || modSheet.tab !== "translations" || !$("dialog").open
      : view !== "catalog" || $("dialog").open
  )
    return;
  if (d.choose) showCatalogDetails(job.c, "files", d.data || null, job.manager ? "manager" : "download");
  else if (d.requirements && d.fileId > 0) void DeckDependencies.prompt(d.uid, d.fileId);
}
function catalogPageCount() {
  return Math.max(1, Math.min(416, Math.ceil(catTotal / 24)));
}
function drawCatalogPages() {
  const pages = catalogPageCount(),
    current = String(catPage + 1),
    blocked = catBusy || catHasError || pages === 1;
  for (const bar of document.querySelectorAll(/** @type {"div"} */ ("[data-catalog-pager]"))) {
    bar.hidden = !catTotal;
    bar.querySelector("[data-page-total]").textContent = t("of ") + catNum.format(pages);
    const input = bar.querySelector("input");
    if (document.activeElement !== input || input.dataset.current !== current) {
      input.value = current;
      input.removeAttribute("aria-invalid");
    }
    input.dataset.current = current;
    input.disabled = blocked;
    bar.querySelector(/** @type {"button"} */ ("button[type=submit]")).disabled = blocked;
    bar.querySelector(/** @type {"button"} */ ("[data-page-prev]")).disabled = blocked || catPage === 0;
    bar.querySelector(/** @type {"button"} */ ("[data-page-next]")).disabled = blocked || catPage + 1 >= pages;
  }
}
function catalogPage(page) {
  if (catBusy || catHasError || !Number.isInteger(page) || page < 0 || page >= catalogPageCount() || page === catPage)
    return;
  loadCatalog(page);
  $("catPagerTop").scrollIntoView({ block: "start" });
}
for (const bar of document.querySelectorAll("[data-catalog-pager]")) {
  const input = bar.querySelector("input");
  input.oninput = () => input.removeAttribute("aria-invalid");
  bar.querySelector(/** @type {"button"} */ ("[data-page-prev]")).onclick = () => catalogPage(catPage - 1);
  bar.querySelector(/** @type {"button"} */ ("[data-page-next]")).onclick = () => catalogPage(catPage + 1);
  bar.querySelector("form").onsubmit = (e) => {
    e.preventDefault();
    if (input.disabled) return;
    const raw = input.value.trim(),
      n = Number(raw),
      max = catalogPageCount();
    if (!/^\d+$/.test(raw) || n < 1 || n > max) {
      input.setAttribute("aria-invalid", "true");
      notice(t("Enter a page number from 1 to {0}.", catNum.format(max)));
      input.focus();
      input.select();
      return;
    }
    input.value = String(n);
    input.removeAttribute("aria-invalid");
    catalogPage(n - 1);
  };
}
catalogLinkInput.oninput = () => {
  clearCatalogLink();
  authorSearchControls();
  saveCatalogPrefs();
  clearTimeout(catTimer);
  ++catalogRequest;
  catBusy = true;
  drawCatalog();
  catTimer = setTimeout(() => loadCatalog(0), 380);
};
catalogLinkInput.onkeydown = (e) => {
  if (e.key === "Enter" && !e.isComposing) {
    e.preventDefault();
    clearTimeout(catTimer);
    loadCatalog(0);
  }
};
$("catCategory").onchange = $("catSort").onchange = () => loadCatalog(0);
$("catTagQuery").onchange = applyCatalogTag;
$("catTagQuery").onkeydown = (e) => {
  if (e.key === "Enter") {
    e.preventDefault();
    applyCatalogTag();
  }
};
$("catTagClear").onclick = () => {
  setTagText("");
  loadCatalog(0);
};
$("catReset").onclick = () => {
  clearTimeout(catTimer);
  clearTimeout(catGamesTimer);
  $("catQuery").value = $("catGameQuery").value = "";
  $("catSearchMode").value = authorContext ? "title" : "all";
  $("catSort").value = "updated";
  setGamePickerState({ scope: "all", sort: "default" });
  $("catGameSort").value = "default";
  catGame = catGameName = "";
  restoreCategory = null;
  setAdvancedFilters({});
  setTagText("");
  syncGameSortLabel();
  closeGamePicker();
  drawGamePicker();
  loadCatalogGames();
  loadCatalogCategories();
  loadCatalog(0);
};
$("catRetry").onclick = () => loadCatalog(catPage);
function acceptCatalogCategories(d) {
  catalogFacetState(d);
  for (const v of d.rows) $("catCategory").append(new Option(v, v));
  $("catCategory").disabled = !d.rows.length;
  catalogTagOptions = (d.tags || []).filter((t) => t && typeof t.label === "string" && typeof t.value === "string");
  $("catTags").replaceChildren(
    ...catalogTagOptions.map(
      (t) => new Option(t.count == null ? t.label : t.label + " · " + catNum.format(t.count), t.value),
    ),
  );
  if (restoreCategory) {
    if (d.rows.includes(restoreCategory)) $("catCategory").value = restoreCategory;
    restoreCategory = null;
    loadCatalog(0);
  }
}
DeckBridge.on(
  [
    "sidebarArtwork",
    "catalogMarks",
    "downloadReceipt",
    "siteFileMarksReset",
    "refreshVisible",
    "state",
    "catalogReset",
    "catalogAuthChanged",
  ],
  (d) => {
    if (d.type === "sidebarArtwork") updatePickerArtwork(d.rows || []);
    const sheet = modSheet;
    if (d.type === "catalogMarks") {
      for (const [id, mark] of Object.entries(d.rows || {})) downloadMarks.set(id, mark);
      updateViewingHistoryMarks(d.rows);
      if (!catBusy)
        for (const card of $("catCards").children) {
          const uid = card.dataset.uid;
          if (!uid || !Object.hasOwn(d.rows || {}, uid)) continue;
          card.querySelector(".mod-status")?.replaceWith(catalogBadge({ mod: { uid } }));
        }
      if (view === "tracked")
        for (const card of $("cards").children) {
          const uid = card.dataset.uid;
          if (!uid || !Object.hasOwn(d.rows || {}, uid)) continue;
          card.querySelector(".mod-status")?.replaceWith(catalogBadge({ mod: { uid } }));
        }
      if (sheet && d.rows?.[sheet.c.mod.uid])
        sheet.head.querySelector(".mod-status")?.replaceWith(catalogBadge(sheet.c));
    }
    if (d.type === "downloadReceipt") applyModFileReceipt(sheet, d);
    if (d.type === "siteFileMarksReset" && sheet) {
      sheet.websiteFilesId = "";
      for (const f of sheet.files?.files || [])
        if (f.siteDownloaded) applyModFileReceipt(sheet, { uid: sheet.c.mod.uid, fileId: f.id, downloaded: "" }, true);
    }
    if (d.type === "refreshVisible") refreshVisibleLists(!!d.afterDownload);
    if (d.type === "state") {
      DeckTranslation.setAppLanguage(d.appLanguage);
      if (view === "catalog" && catGameScope === "mine") refreshMineGames();
    }
    if (d.type === "state" && view === "catalog") {
      for (const card of $("catCards").children) {
        const favorite = card.querySelector(".favor,.dense-star");
        if (favorite && card.dataset.uid) {
          const on = !!state.stars[card.dataset.uid];
          favorite.textContent = on ? "★" : "☆";
          favorite.classList.toggle("on", on);
          favorite.setAttribute("aria-pressed", String(on));
        }
      }
    }
    if (d.type === "catalogReset") {
      // The host cancelled the catalog page, game list and mod detail in flight; their replies are stale now.
      ++catalogRequest;
      cancelDetailRequest();
      passiveCatalogId = "";
      catBusy = false;
      cancelGameRequests();
    }
    if (d.type === "catalogReset" || d.type === "catalogAuthChanged") {
      downloadMarks.clear();
      forgetTrackedGames();
      catRows = catRows.map((x) => ({ ...x, mark: null, mod: { ...x.mod, downloaded: null, changed: null } }));
      if (d.type === "catalogAuthChanged") refreshVisibleLists(true);
      if (d.type === "catalogReset") leaveTrackedScope();
      if (view === "catalog" && !catBusy) drawCatalog(true);
    }
  },
);
// Catalog search state changes made from other files; catalog.js owns these variables.
export function forgetRestoreCategory() {
  restoreCategory = null;
}
export function setCatalogGame(domain, name) {
  catGame = domain;
  catGameName = name;
}
export function enterAuthorCatalog() {
  catStarted = true;
  catalogPrefsRestored = true;
  catGame = catGameName = "";
  restoreCategory = null;
}
export function invalidateCatalogRequests() {
  ++categoryRequest;
  ++catalogRequest;
  catBusy = false;
  passiveCatalogId = "";
}
export function resetCatalogStart() {
  catStarted = false;
  catalogPrefsRestored = false;
}
