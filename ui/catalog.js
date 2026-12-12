"use strict";
import { publish } from "./deck-globals.js";
import { catalogLinkTarget, imageSource } from "./catalog-rules.js";
import { DeckBridge } from "./bridge.js";
import { DeckLocale, t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
import { modResizeHandles } from "./deck-layout.js";
import { recordViewingHistory, saveViewedCovers, updateViewingHistoryMarks } from "./viewing-history.js";
import { $, btn, el, send } from "./deck-dom.js";
import {
  artwork,
  categories,
  clearFileView,
  displayBytes,
  displayedFileDownload,
  formatDate,
  games,
  label,
  modal,
  neatRow,
  notice,
  openDownloads,
  rememberListPosition,
  requestFileBadges,
  requestTrackedLibrary,
  selectView,
  startManagerDownload,
  state,
  view,
} from "./deck.js";
import { NexusDescription } from "./nexus-description.js";
import {
  cancelNativeSection,
  clearInlineNexus,
  mountNativeSection,
  readMedia,
  showNexusVideo,
} from "./nexus-sections.js";
import { DeckTranslation } from "./deck-translation.js";
import { offerDeckLink } from "./deck-links.js";
import { DeckDependencies } from "./mod-dependencies.js";
import {
  appendAuthorBy,
  authorContext,
  authorQueryFields,
  authorSearchControls,
  openDeckAuthor,
  renderModAuthors,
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
  galleryViewer: [() => galleryViewer],
  closeGalleryViewer: [() => closeGalleryViewer],
  mountMediaViewer: [() => mountMediaViewer],
  showGalleryViewer: [() => showGalleryViewer],
  modSheet: [() => modSheet],
  downloadMarks: [() => downloadMarks],
  modTabs: [() => modTabs],
  statusOfMod: [() => statusOfMod],
  catalogBadge: [() => catalogBadge],
  updateModCover: [() => updateModCover],
  // @ts-expect-error QA replaces this function by name; internal calls must see the replacement.
  showModFromLibrary: [() => showModFromLibrary, (v) => (showModFromLibrary = v)],
  showCatalogDetails: [() => showCatalogDetails],
  switchModTab: [() => switchModTab],
  acceptCatalogFileBadges: [() => acceptCatalogFileBadges],
  descriptionBlock: [() => descriptionBlock],
  fileDescription: [() => fileDescription],
  applyModFileReceipt: [() => applyModFileReceipt],
  renderModPane: [() => renderModPane],
  forgetRestoreCategory: [() => forgetRestoreCategory],
  setCatalogGame: [() => setCatalogGame],
  enterAuthorCatalog: [() => enterAuthorCatalog],
  invalidateCatalogRequests: [() => invalidateCatalogRequests],
  resetCatalogStart: [() => resetCatalogStart],
});
export let catalogRequest = 0,
  categoryRequest = 0,
  detailRequest = 0,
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
function catalogTagChips(tags, limit = 30) {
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
  const id = String(++modLatestSerial);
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
function latestReply(reply) {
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
const nexusReaderTabs = {
  activity: ["logs", t("Activity log")],
  posts: ["posts", t("Posts")],
  bugs: ["bugs", t("Bugs")],
  videos: ["videos", t("Videos")],
  docs: ["docs", t("Documentation")],
  articles: ["articles", t("Articles")],
  forum: ["forum", t("Forum")],
  stats: ["stats", t("Statistics")],
};
export let galleryViewer = null;
export function closeGalleryViewer() {
  const g = galleryViewer;
  if (!g) return;
  galleryViewer = null;
  g.node.remove();
  if (g.own && $("dialog").open) $("dialog").close();

  if (g.anchor?.isConnected) g.anchor.focus({ preventScroll: true });
}
export function mountMediaViewer(node, anchor) {
  const dialog = $("dialog"),
    own = !dialog.open;
  if (own) modal([]);
  dialog.append(node);
  galleryViewer = { node, anchor, own };
}
export function showGalleryViewer(images, index, anchor) {
  closeGalleryViewer();
  const node = el("div", "media-viewer"),
    photo = el("img"),
    actions = el("div", "media-viewer-actions"),
    caption = el("span", ""),
    prev = btn("←", "secondary", () => step(-1)),
    next = btn("→", "secondary", () => step(1)),
    full = btn(t("100% / Fit"), "secondary", () => {
      node.classList.toggle("media-actual");
    }),
    exitButton = btn(t("Close ×"), "secondary", closeGalleryViewer);
  node.setAttribute("role", "dialog");
  node.setAttribute("aria-modal", "true");
  node.setAttribute("aria-label", t("Image viewer"));
  const stage = el("div", "media-viewer-stage");
  photo.alt = t("Mod image");
  photo.referrerPolicy = "no-referrer";
  function show() {
    photo.src = images[index];
    caption.textContent = index + 1 + " / " + images.length;
    prev.disabled = index === 0;
    next.disabled = index === images.length - 1;
    stage.scrollTo(0, 0);
  }
  function step(offset) {
    index = Math.max(0, Math.min(images.length - 1, index + offset));
    show();
  }
  node.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      closeGalleryViewer();
    }
    if (e.key === "ArrowLeft" || e.key === "ArrowRight") {
      e.preventDefault();
      step(e.key === "ArrowLeft" ? -1 : 1);
    }
    if (e.key === "Tab") {
      const buttons = [...actions.querySelectorAll("button:not(:disabled)")],
        first = buttons[0],
        last = buttons.at(-1);
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last?.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first?.focus();
      }
    }
  });
  node.addEventListener("pointerdown", (e) => {
    if (e.target === node) closeGalleryViewer();
  });
  actions.append(prev, caption, next, full, exitButton);
  stage.append(photo);
  node.append(actions, stage);
  mountMediaViewer(node, anchor);
  show();
  exitButton.focus();
}
export let modSheet = null,
  modFilesSerial = 0,
  modLatestSerial = 0;
export const downloadMarks = new Map();
export const modTabs = [
  ["desc", t("Description")],
  ["translations", t("Translations")],
  ["files", t("Downloads")],
  ["req", t("Requirements")],
  ["posts", t("Posts")],
  ["bugs", t("Bugs")],
  ["images", t("Images")],
  ["videos", t("Videos")],
  ["logs", t("Versions")],
  ["activity", t("Log")],
  ["dependents", t("Mods using this mod")],
  ["collections", t("Collections containing this mod")],
  ["forum", t("Forum")],
  ["articles", t("Articles")],
  ["docs", t("Documentation")],
  ["stats", t("Statistics")],
];
export function statusOfMod(c) {
  const m = c.mod,
    mark = downloadMarks.get(m.uid) || c.mark;
  if (mark && (mark.kind !== "unknown" || !m.downloaded)) return mark;
  return m.downloaded || m.changed === true
    ? { kind: m.changed === true ? "update" : "downloaded", downloaded: m.downloaded }
    : { kind: "unknown" };
}
export function catalogBadge(c) {
  const mark = statusOfMod(c);
  const words = {
    update: t("Update available"),
    downloaded: t("Downloaded"),
    none: t("Not downloaded"),
    unknown: t("Download history not checked"),
  };
  const row = el("div", "mod-status"),
    badge = el("span", "tag status-" + mark.kind, words[mark.kind] || words.unknown);
  row.append(badge);
  if (mark.downloaded) {
    const dt = new Date(mark.downloaded);
    if (!Number.isNaN(+dt)) {
      const time = el("time", "", t("Downloaded ") + formatDate(mark.downloaded));
      time.dateTime = mark.downloaded;
      time.title = dt.toLocaleString(DeckLocale.language);
      row.append(time);
    }
  } else if (mark.kind === "downloaded" || mark.kind === "update") row.append(el("small", "", t("Unknown date")));
  return row;
}
export function updateModCover(d) {
  const { head, c, detail } = d,
    m = c.mod;
  const choices = [...new Set([detail?.picture, c.picture, m.image].map(imageSource).filter(Boolean))];
  if (!choices.length) return;
  const existing = head.querySelector(".mod-cover");
  const preferred = choices[0];
  if (existing?.dataset.request === preferred || d.coverRequest === preferred) return;
  d.coverRequest = preferred;
  const cover = btn("", "mod-cover", () => showGalleryViewer([photo.currentSrc || photo.src], 0, cover));
  const photo = el("img");
  photo.alt = "";
  photo.decoding = "async";
  photo.referrerPolicy = "no-referrer";
  cover.dataset.request = preferred;
  cover.title = t("Open full-size cover");
  cover.setAttribute("aria-label", cover.title);
  let index = 0;
  photo.onload = () => {
    if (!head.isConnected || d !== modSheet || d.coverRequest !== preferred) return;
    const previous = head.querySelector(".mod-cover");
    if (previous !== cover) {
      if (previous) previous.replaceWith(cover);
      else head.append(cover);
    }
  };
  photo.onerror = () => {
    if (++index < choices.length) photo.src = choices[index];
  };
  cover.append(photo);
  photo.src = preferred;
}
export function showModFromLibrary(m, tab = "desc") {
  const existing = catRows.find((x) => x.mod.uid === m.uid);
  showCatalogDetails(existing || { mod: m, gameName: label(m.game), category: "", downloads: null }, tab);
}
function cancelNexusPane(sheet) {
  if (!sheet) return;
  // Aborting a request settles it in the UI at once and tells the host to stop it (DeckBridge "cancelRequest").
  window.DeckModRelations?.cancel(sheet);
  if (nexusReaderTabs[sheet.tab]) cancelNativeSection();
}
export function showCatalogDetails(c, tab = "desc", files = null, preferredDownload = null) {
  cancelNexusPane(modSheet);
  if (c.mod.modId > 0)
    recordViewingHistory({ ...c.mod, image: c.mod.image || c.picture || "" }, statusOfMod(c), c.gameName);
  clearFileView();
  const sheet = el("div", "mod-sheet"),
    head = el("div", "mod-sheet-head"),
    tabs = el("div", "mod-tabs"),
    pane = el("div", "mod-tab-panel"),
    footer = el("div", "mod-sheet-footer");
  const heading = el("div", "mod-sheet-heading");
  const authorMeta = el("div", "mod-meta");
  heading.append(
    el("div", "caption", [c.gameName, c.category].filter(Boolean).join(" · ")),
    el("h2", "", c.mod.name),
    authorMeta,
    catalogBadge(c),
  );
  head.append(heading);
  renderModAuthors(authorMeta, c);
  tabs.setAttribute("role", "tablist");
  tabs.setAttribute("aria-label", t("Mod sections"));
  pane.id = "mod-tab-panel";
  pane.setAttribute("role", "tabpanel");
  pane.tabIndex = 0;
  const status = el("span", "mod-quick-note");
  status.setAttribute("role", "status");
  const quick = btn(t("↓ Latest version"), "primary mod-quick", () => downloadLatestFromSheet());
  quick.title = t("Download the latest main file in the background");
  footer.append(
    btn(t("Nexus page ↗"), "secondary", () =>
      send(
        "open",
        c.mod.uid,
        nexusReaderTabs[modSheet?.tab]?.[0] ||
          (modSheet?.tab === "images" ? "images" : modSheet?.tab === "files" ? "files" : ""),
      ),
    ),
    status,
    quick,
  );
  sheet.append(head, tabs, pane, footer, ...modResizeHandles());
  modSheet = {
    c,
    authorMeta,
    tab: "",
    detail: null,
    files,
    preferredDownload,
    filesPending: false,
    filesError: false,
    filesId: "",
    websiteFilesId: "",
    latestId: "",
    tabs,
    pane,
    quick,
    status,
    head,
  };
  modal([sheet]);
  updateModCover(modSheet);
  switchModTab(tab);
  const detailId = ++detailRequest,
    uid = c.mod.uid;
  DeckBridge.request("catalogDetails", { uid }).then((reply) => {
    if (detailId !== detailRequest) return;
    acceptCatalogDetails(reply.status === "ok" && reply.data ? reply.data : { uid, error: true });
  });
}
export function switchModTab(tab) {
  const d = modSheet;
  if (!d) return;
  cancelNexusPane(d);
  d.tab = tab;
  d.tabs.replaceChildren();
  for (const [key, labelText] of modTabs) {
    const tabButton = btn(labelText, "mod-tab", () => {
      if (d.tab !== key) switchModTab(key);
    });
    tabButton.id = "mod-tab-" + key;
    tabButton.dataset.modTab = key;
    tabButton.setAttribute("role", "tab");
    tabButton.setAttribute("aria-controls", d.pane.id);
    tabButton.setAttribute("aria-selected", String(key === tab));
    tabButton.tabIndex = key === tab ? 0 : -1;
    tabButton.onkeydown = (e) => {
      const index = modTabs.findIndex((x) => x[0] === key),
        n = modTabs.length;
      const next =
        e.key === "ArrowRight"
          ? (index + 1) % n
          : e.key === "ArrowLeft"
            ? (index + n - 1) % n
            : e.key === "Home"
              ? 0
              : e.key === "End"
                ? n - 1
                : -1;
      if (next >= 0) {
        e.preventDefault();
        switchModTab(modTabs[next][0]);
        $("mod-tab-" + modTabs[next][0])?.focus();
      }
    };
    d.tabs.append(tabButton);
  }
  d.pane.setAttribute("aria-labelledby", "mod-tab-" + tab);
  d.pane.scrollTop = 0;
  renderModPane();
  if ((tab === "files" || tab === "logs") && !d.files && !d.filesError && !d.filesPending) requestModFiles();
  if (tab === "files" && d.files?.files?.length) d.websiteFilesId = requestFileBadges(d.c.mod.uid, "catalog");
}
function requestModFiles() {
  const d = modSheet;
  if (!d || d.filesPending) return;
  d.filesError = false;
  d.filesPending = true;
  const id = (d.filesId = String(++modFilesSerial));
  renderModPane();
  DeckBridge.request("catalogFiles", { uid: d.c.mod.uid }).then((reply) =>
    acceptModFiles(d, id, reply.status === "ok" && reply.data ? reply.data : { error: true }),
  );
}
function downloadLatestFromSheet() {
  const d = modSheet;
  if (!d || d.quick.disabled) return;
  d.quick.disabled = true;
  d.status.textContent = t("Finding the main file…");
  const id = (d.latestId = String(++modLatestSerial)),
    uid = d.c.mod.uid;
  DeckBridge.request("downloadLatest", { uid }).then((reply) => acceptSheetLatest({ ...latestReply(reply), uid, id }));
}
function acceptSheetLatest(d) {
  const sheet = modSheet;
  if (sheet?.latestId !== d.id || sheet.c.mod.uid !== d.uid || !sheet.quick.isConnected || !$("dialog").open) return;
  sheet.quick.disabled = false;
  sheet.status.textContent =
    d.error ||
    (d.choose || d.requirements || d.qa ? "" : d.version ? t("Queued · v") + d.version : t("Added to queue"));
  if (d.choose) {
    sheet.preferredDownload = "download";
    sheet.files = d.data || null;
    sheet.filesPending = false;
    sheet.filesError = false;
    sheet.filesId = "";
    switchModTab("files");
  } else if (d.requirements && d.fileId > 0) void DeckDependencies.prompt(d.uid, d.fileId);
  if (d.qa) window.qaLatest = d;
}
export function acceptCatalogFileBadges(uid, id, rows) {
  const sheet = modSheet;
  if (sheet?.c.mod.uid !== uid || sheet.websiteFilesId !== id || !$("dialog").querySelector(".mod-sheet")) return;
  for (const row of rows) applyModFileReceipt(sheet, { uid, ...row }, true);
}
export function descriptionBlock(content, emoticons, collection = false) {
  const body = el("div", "cat-text");
  const safeImage = collection ? NexusDescription.collectionImageUrl : imageSource;
  const openImage = (url, anchor) => {
    const chosen = safeImage(url);
    if (!chosen) return;
    const images = [
      ...new Set([...body.querySelectorAll("img:not(.nd-emoticon)")].map((img) => safeImage(img.src)).filter(Boolean)),
    ];
    if (!images.includes(chosen)) images.push(chosen);
    showGalleryViewer(images, images.indexOf(chosen), anchor);
  };
  const openVideo = (url, anchor, title) => {
    const media = readMedia(url);
    if (media) showNexusVideo(media, title || t("Video from the description"), anchor);
  };
  body.append(
    NexusDescription.render(content, (url) => offerDeckLink(url), { openImage, openVideo, emoticons, collection }),
  );
  return body;
}
export function fileDescription(file) {
  const content = file?.description?.trim();
  if (!content) return null;
  const body = descriptionBlock(content);
  if (!body.textContent.trim() && !body.querySelector("img,button")) return null;
  body.classList.add("mod-file-description");
  return body;
}
function fileReceiptMark(downloaded) {
  if (!downloaded) return null;
  const label = t("Downloaded: ") + formatDate(downloaded);
  const mark = el("span", "mod-file-downloaded");
  mark.title = label;
  mark.setAttribute("aria-hidden", "true");
  const ns = "http://www.w3.org/2000/svg",
    svg = document.createElementNS(ns, "svg"),
    path = document.createElementNS(ns, "path");
  for (const [key, value] of Object.entries({
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    "stroke-width": "1.8",
    "stroke-linecap": "round",
    "stroke-linejoin": "round",
    focusable: "false",
  }))
    svg.setAttribute(key, value);
  path.setAttribute("d", "M7 17.5H6a4 4 0 0 1-.2-8A6 6 0 0 1 17.4 8a4.8 4.8 0 0 1 1.6 9.5h-1.2M9 16.5l2 2 4-4");
  svg.append(path);
  mark.append(svg);
  return mark;
}
function renderFileReceipt(info, file) {
  const title = info.querySelector("b"),
    meta = info.querySelector("small");
  title.querySelector(".mod-file-downloaded")?.remove();
  meta.querySelector(".mod-file-receipt-time")?.remove();
  const downloaded = displayedFileDownload(file);
  const mark = fileReceiptMark(downloaded);
  if (mark) {
    title.append(mark);
    const date = el("time", "mod-file-receipt-time", mark.title);
    date.dateTime = downloaded;
    meta.append(date);
  }
}
export function applyModFileReceipt(sheet, { uid, fileId, downloaded }, site = false) {
  if (sheet?.c.mod.uid !== uid || !sheet.files || (!site && !downloaded)) return;
  const row = sheet.files.files.find((f) => f.id === fileId);
  if (!row) return;
  if (site) row.siteDownloaded = downloaded;
  else row.downloaded = downloaded;
  const info = [...sheet.pane.querySelectorAll(".mod-file")]
    .find((x) => x.dataset.fileId === String(fileId))
    ?.querySelector(".mod-file-info");
  if (info) renderFileReceipt(info, row);
}
export function renderModPane() {
  const d = modSheet;
  if (!d) return;
  const { pane, c, tab, detail, files } = d,
    m = c.mod;
  clearInlineNexus();
  pane.replaceChildren();
  const website = (labelText, which) => btn(labelText, "secondary", () => send("open", m.uid, which));
  if (tab === "desc") {
    const content = el("div", "translate-mod-content");
    if (m.summary) content.append(el("p", "mod-summary", m.summary));
    const chips = catalogTagChips(detail?.tags || c.tags);
    if (chips.children.length) pane.append(chips);
    if (detail?.description) content.append(el("h3", "", t("Full description")), descriptionBlock(detail.description));
    else pane.append(el("p", "", detail ? t("No full description available.") : t("Loading the description…")));
    pane.append(content);
    if (content.childElementCount && detail) DeckTranslation.mount(content, m.uid + ":desc");
  } else if (tab === "req") {
    if (!detail) {
      pane.append(el("p", "", t("Loading requirements…")));
      return;
    }
    if (detail.error) {
      pane.append(el("p", "", t("Couldn't load requirements.")), website(t("Open on Nexus ↗"), "description"));
      return;
    }
    if (!detail.requirements?.length) {
      pane.append(el("p", "", t("No required files listed on Nexus.")));
      return;
    }
    DeckDependencies.renderRequirements(pane, detail.requirements);
  } else if (tab === "translations" || tab === "dependents") {
    window.DeckModRelations?.renderModPane(d, pane);
  } else if (tab === "collections") {
    window.DeckCollections?.renderModPane(d, pane);
  } else if (tab === "files" || tab === "logs") {
    if (!files) {
      if (d.filesError)
        pane.append(
          el("p", "", t("Couldn't get the files from Nexus.")),
          btn(t("Retry"), "secondary", requestModFiles),
          website(t("Files on Nexus ↗"), "files"),
        );
      else pane.append(el("p", "", t("Loading the file list…")));
      return;
    }
    if (tab === "logs") {
      const withNotes = files.files.filter((f) => f.changes?.length);
      if (!withNotes.length)
        pane.append(el("p", "", t("Nexus didn't provide file notes. You can read the full changelog on the website.")));
      for (const f of withNotes) {
        const row = el("details", "mod-log");
        row.append(
          el("summary", "", [f.name, f.version ? "v" + f.version : "", formatDate(f.date)].filter(Boolean).join(" · ")),
        );
        const list = el("ul");
        for (const change of f.changes) {
          const li = el("li");
          li.append(descriptionBlock(change));
          list.append(li);
        }
        row.append(list);
        pane.append(row);
      }
      pane.append(website(t("Full changelog on Nexus ↗"), "logs"));
      return;
    }
    if (!files.files.length) {
      pane.append(el("p", "", t("No files available.")), website(t("Files on Nexus ↗"), "files"));
      return;
    }
    for (const [cat, title] of categories) {
      const rows = files.files.filter((f) => f.category === cat);
      if (!rows.length) continue;
      const section = el("details", "mod-file-section");
      section.open = cat !== "OLD_VERSION";
      section.append(el("summary", "", title + " · " + rows.length));
      for (const f of rows) {
        const row = el("div", "mod-file"),
          info = el("div", "mod-file-info");
        info.append(el("b", "", f.name), el("small", ""));
        info
          .querySelector("small")
          .append(
            el(
              "span",
              "",
              [f.version ? "v" + f.version : "", f.date ? formatDate(f.date) : "", displayBytes(f.bytes)]
                .filter(Boolean)
                .join(" · "),
            ),
          );
        row.dataset.fileId = String(f.id);
        renderFileReceipt(info, f);
        const description = fileDescription(f);
        if (description) info.append(description);
        const action = btn(t("↓ Download"), d.preferredDownload === "download" ? "primary" : "secondary", () =>
          DeckDependencies.prompt(m.uid, f.id),
        );
        action.setAttribute("aria-label", t("Download ") + f.name);
        const manager = btn(
          t("Download with Manager"),
          d.preferredDownload === "manager" ? "primary" : "secondary",
          () => startManagerDownload(m.uid, f.id),
        );
        const actions = el("div", "mod-file-actions");
        actions.append(...(d.preferredDownload === "manager" ? [manager, action] : [action, manager]));
        row.append(info, actions);
        section.append(row);
      }
      pane.append(section);
    }
    const fileActions = el("div", "row");
    fileActions.append(website(t("Files on Nexus ↗"), "files"), btn(t("Open the queue"), "secondary", openDownloads));
    pane.append(fileActions);
  } else if (tab === "images") {
    const gallery = el("div", "mod-gallery"),
      candidates = [detail?.picture || c.picture || m.image];
    if (detail?.description)
      candidates.push(
        ...Array.from(descriptionBlock(detail.description).querySelectorAll("img:not(.nd-emoticon)")).map((x) => x.src),
      );
    const images = [...new Set(candidates.map(imageSource).filter(Boolean))];
    for (const [index, src] of images.entries()) {
      const open = btn("", "media-tile", () => showGalleryViewer(images, index, open));
      open.setAttribute("aria-label", t("Open image ") + (index + 1));
      const pic = el("img");
      pic.alt = "";
      pic.loading = "lazy";
      pic.referrerPolicy = "no-referrer";
      pic.src = src;
      open.append(pic);
      gallery.append(open);
    }
    if (gallery.children.length) pane.append(gallery);
    mountNativeSection(pane, m, "images");
  } else if (nexusReaderTabs[tab]) {
    mountNativeSection(pane, m, nexusReaderTabs[tab][0]);
  }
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
$("dialog").addEventListener("close", () => {
  if (!$("dialog").open) {
    cancelNexusPane(modSheet);
    modSheet = null;
    closeGalleryViewer();
  }
});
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
function acceptCatalogDetails(d) {
  const sheet = modSheet;
  if (sheet?.c.mod.uid !== d.uid || !$("dialog").querySelector(".mod-sheet")) return;
  sheet.detail = d;
  if (d.picture) saveViewedCovers([{ key: sheet.c.mod.game + ":" + sheet.c.mod.modId, image: d.picture }]);
  if (d.mark) sheet.c.mark = d.mark;
  updateModCover(sheet);
  renderModAuthors(sheet.authorMeta, sheet.c, d.uploader);
  sheet.head.querySelector(".mod-status")?.replaceWith(catalogBadge(sheet.c));
  if (["desc", "req"].includes(sheet.tab) || (sheet.tab === "images" && !galleryViewer)) renderModPane();
}
function acceptModFiles(sheet, id, d) {
  if (modSheet !== sheet || sheet.filesId !== id) return;
  sheet.filesPending = false;
  sheet.filesError = !!d.error;
  sheet.files = d.data || null;
  if ($("dialog").querySelector(".mod-sheet") && ["files", "logs"].includes(sheet.tab)) {
    renderModPane();
    if (sheet.tab === "files" && sheet.files?.files?.length)
      sheet.websiteFilesId = requestFileBadges(sheet.c.mod.uid, "catalog");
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
      ++detailRequest;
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
