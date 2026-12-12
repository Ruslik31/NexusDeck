"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
import { DeckGameOrder } from "./deck-game-order.js";
import { $, btn, el } from "./deck-dom.js";
import { artwork, formatDate, game, label, modal, notice, paint, setDeckGame, state, view } from "./deck.js";
import { imageSource } from "./catalog-rules.js";
import { catNum } from "./catalog.js";
import { DeckNavigation } from "./deck-navigation.js";
import { downloadMarks, showModFromLibrary, statusOfMod } from "./catalog-mod.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  viewingHistoryKey: [() => viewingHistoryKey],
  readViewingHistory: [() => readViewingHistory],
  viewingRows: [() => viewingRows, (v) => (viewingRows = v)],
  viewingShown: [() => viewingShown],
  recordViewingHistory: [() => recordViewingHistory],
  clearViewingHistory: [() => clearViewingHistory],
  viewingHistoryGames: [() => viewingHistoryGames],
  updateViewingHistoryMarks: [() => updateViewingHistoryMarks],
  saveViewedCovers: [() => saveViewedCovers],
  renderViewingHistory: [() => renderViewingHistory],
  wireViewingHistory: [() => wireViewingHistory],
  setViewingShown: [() => setViewingShown],
});

export const viewingHistoryKey = "nexusDeck.viewingHistory.v1";
const viewingHistoryLimit = 500;
const viewingStatusLabels = Object.freeze({
  update: t("Update available"),
  downloaded: t("Downloaded"),
  none: t("Not downloaded"),
  unknown: t("Download history has not been checked"),
});

function viewingText(value, max) {
  return typeof value === "string" ? value.trim().slice(0, max) : "";
}
function viewingIso(value) {
  if (typeof value !== "string" || value.length > 70) return "";
  const date = new Date(value);
  return Number.isFinite(+date) ? date.toISOString() : "";
}
function viewingMark(mark) {
  const kind = mark?.kind;
  return {
    kind: typeof kind === "string" && Object.hasOwn(viewingStatusLabels, kind) ? kind : "unknown",
    downloaded: viewingIso(mark?.downloaded) || null,
  };
}
function viewingRecord(source) {
  const m = source?.mod;
  if (!m) return null;
  const uid = viewingText(m.uid, 91),
    game = viewingText(m.game, 80).toLowerCase(),
    modId = Number(m.modId);
  const openedAt = viewingIso(source.openedAt);
  if (
    !uid ||
    (!/^\d{1,20}$/.test(uid) && uid !== game + ":" + modId) ||
    !/^[a-z0-9][a-z0-9_-]*$/.test(game) ||
    !Number.isSafeInteger(modId) ||
    modId <= 0 ||
    modId > 2147483647 ||
    !openedAt
  )
    return null;
  return {
    key: game + ":" + modId,
    mod: {
      uid,
      game,
      modId,
      name: viewingText(m.name, 250) || t("Mod ") + modId,
      author: viewingText(m.author, 150),
      summary: viewingText(m.summary, 500),
      image: viewingText(m.image, 1024),
      version: viewingText(m.version, 80),
      updated: viewingIso(m.updated) || null,
      downloaded: viewingIso(m.downloaded) || null,
      changed: typeof m.changed === "boolean" ? m.changed : null,
      endorsements: Number.isSafeInteger(m.endorsements) && m.endorsements >= 0 ? m.endorsements : 0,
    },
    gameName: viewingText(source.gameName, 160),
    openedAt,
    mark: viewingMark(source.mark),
  };
}
export function readViewingHistory() {
  try {
    const value = DeckDiskStorage.historyRaw();
    if (!value || value.length > 2_000_000) return [];
    const parsed = JSON.parse(value);
    if (!Array.isArray(parsed)) return [];
    const seen = new Set();
    return parsed
      .slice(0, viewingHistoryLimit)
      .map(viewingRecord)
      .filter(Boolean)
      .sort((a, b) => b.openedAt.localeCompare(a.openedAt))
      .filter((row) => !seen.has(row.key) && !!seen.add(row.key));
  } catch {
    return [];
  }
}
export let viewingRows = readViewingHistory(),
  viewingShown = 48,
  viewingHistoryUnsaved = false;

function saveViewingHistory() {
  try {
    if (!DeckDiskStorage.writeHistory(viewingRows))
      localStorage.setItem(viewingHistoryKey, JSON.stringify(viewingRows));
    viewingHistoryUnsaved = false;
    return true;
  } catch {}
  viewingHistoryUnsaved = true;
  return false;
}
window.addEventListener("deckHistorySaved", (e) => {
  viewingHistoryUnsaved = !(/** @type {CustomEvent} */ (e).detail);
  refreshViewingHistory();
});
export function recordViewingHistory(mod, mark, gameName, when = new Date()) {
  const openedAt = when instanceof Date && Number.isFinite(+when) ? when.toISOString() : "";
  const row = viewingRecord({ mod, mark, gameName, openedAt });
  if (!row) return false;
  const old = viewingRows.find((x) => x.key === row.key);
  if (old) {
    if (row.mark.kind === "unknown") row.mark = old.mark;
    if (!row.gameName) row.gameName = old.gameName;
    for (const field of ["image", "author", "summary", "version", "updated", "downloaded"])
      if (!row.mod[field] && old.mod[field]) row.mod[field] = old.mod[field];
  }
  viewingRows = [row, ...viewingRows.filter((x) => x.key !== row.key)].slice(0, viewingHistoryLimit);
  saveViewingHistory();
  refreshViewingHistory();
  return true;
}
export function clearViewingHistory() {
  const previous = viewingRows;
  viewingRows = [];
  let mirrored = false,
    forwarded = false;
  try {
    localStorage.removeItem(viewingHistoryKey);
    mirrored = true;
  } catch {}
  try {
    forwarded = DeckDiskStorage.writeHistory([]);
  } catch {}
  if (!mirrored && !forwarded) {
    viewingRows = previous;
    return false;
  }
  historyCoverAttempted.clear();
  historyCoverFailures.clear();
  historyCoverQueue.clear();
  viewingHistoryUnsaved = false;
  viewingShown = 48;
  return true;
}
export function viewingHistoryGames() {
  const found = new Map();
  for (const row of viewingRows)
    if (!found.has(row.mod.game)) found.set(row.mod.game, row.gameName || label(row.mod.game));
  return DeckGameOrder.sorted(
    [...found].map(([domain, name]) => ({ domain, name })),
    DeckGameOrder.current("history"),
  ).map((row) => [row.domain, row.name]);
}
function viewingLocalDate(openedAt) {
  const dt = new Date(openedAt),
    pad = (n) => String(n).padStart(2, "0");
  return String(dt.getFullYear()).padStart(4, "0") + "-" + pad(dt.getMonth() + 1) + "-" + pad(dt.getDate());
}
function viewingMatches(row, criteria, mark = row.mark) {
  if (criteria.game && row.mod.game !== criteria.game) return false;
  if (criteria.kind && mark.kind !== criteria.kind) return false;
  if (criteria.from || criteria.to) {
    const day = viewingLocalDate(row.openedAt);
    if ((criteria.from && day < criteria.from) || (criteria.to && day > criteria.to)) return false;
  }
  const term = criteria.search?.toLocaleLowerCase().trim();
  return (
    !term || [row.mod.name, row.mod.author, row.gameName, row.mod.game].join(" ").toLocaleLowerCase().includes(term)
  );
}
function liveViewingMark(row, library) {
  const latest = library.get(row.mod.uid);
  const stored = row.mark;
  // The current account/backend data wins. Offline history retains the last known status.
  if (latest || downloadMarks.has(row.mod.uid)) {
    const mark = viewingMark(statusOfMod({ mod: latest || row.mod }));
    if (mark.kind !== "unknown") return mark;
  }
  return stored;
}
export function updateViewingHistoryMarks(marks) {
  let changed = false;
  for (const row of viewingRows) {
    if (!marks || !Object.hasOwn(marks, row.mod.uid)) continue;
    const mark = viewingMark(marks[row.mod.uid]);
    if (mark.kind === "unknown" || (mark.kind === row.mark.kind && mark.downloaded === row.mark.downloaded)) continue;
    row.mark = mark;
    changed = true;
  }
  if (changed) saveViewingHistory();
  refreshViewingHistory();
}
function openViewedMod(row) {
  const { uid, game, modId, name, author, image, version } = row.mod;
  window.chrome?.webview?.postMessage({
    action: "rememberViewedMod",
    value: uid,
    game,
    modId,
    name,
    author,
    image,
    version,
  });
  showModFromLibrary(row.mod);
}
function showViewingClearDialog() {
  if (!viewingRows.length) return;
  const actions = el("div", "row");
  actions.append(
    btn(t("Cancel"), "secondary", () => $("dialog").close()),
    btn(t("Clear history"), "primary", () => {
      if (!clearViewingHistory()) {
        notice(t("Couldn't clear history. Try again."));
        return;
      }
      $("dialog").close();
      setDeckGame("");
      paint();
      $("viewHistorySearch").focus();
      notice(t("Browsing history cleared."));
    }),
  );
  modal([
    el("h2", "", t("Clear browsing history?")),
    el("p", "", t("This only removes the list of mods opened on this PC. Downloads, library, and favorites are kept.")),
    actions,
  ]);
  actions.querySelector("button").focus();
}
const historyCoverFailures = new Set(),
  historyCoverAttempted = new Set(),
  historyCoverQueue = new Map();
let historyCoverTimer;
function historyCoverUrl(raw) {
  const url = imageSource(raw);
  return url && url.length <= 1024 && !new URL(url).port && !historyCoverFailures.has(url) ? url : "";
}
function viewingArtwork(row, live) {
  const art = artwork({ ...row.mod, image: "" });
  art.setAttribute("aria-hidden", "true");
  const url = historyCoverUrl(live?.image) || historyCoverUrl(row.mod.image);
  if (url) {
    const img = el("img");
    img.alt = "";
    img.loading = "lazy";
    img.decoding = "async";
    img.referrerPolicy = "no-referrer";
    img.onload = () => art.classList.add("has-view-cover");
    img.onerror = () => {
      historyCoverFailures.add(url);
      img.remove();
      art.classList.remove("has-view-cover");
      if (img.isConnected || art.isConnected) refreshViewingHistory();
    };
    img.src = url;
    art.append(img);
  }
  return art;
}
function scheduleViewingCovers(visible, library) {
  historyCoverQueue.clear();
  for (const { row } of visible)
    if (
      !historyCoverUrl(row.mod.image) &&
      !historyCoverUrl(library.get(row.mod.uid)?.image) &&
      !historyCoverAttempted.has(row.key)
    )
      historyCoverQueue.set(row.key, row.mod);
  if (!historyCoverQueue.size) return;
  clearTimeout(historyCoverTimer);
  historyCoverTimer = setTimeout(() => {
    if (view !== "history") return;
    const rows = [...historyCoverQueue].filter(([key]) => !historyCoverAttempted.has(key)).slice(0, 48);
    if (!rows.length) return;
    for (const [key] of rows) historyCoverAttempted.add(key);
    window.chrome?.webview?.postMessage({
      action: "loadViewedCovers",
      rows: rows.map(([, { game, modId }]) => ({ game, modId })),
    });
  }, 100);
}
export function saveViewedCovers(covers) {
  let changed = false;
  const map = new Map(covers.map((x) => [x.key, historyCoverUrl(x.image) || historyCoverUrl(x.alternate)]));
  for (const row of viewingRows) {
    const cover = map.get(row.key);
    if (cover && !historyCoverUrl(row.mod.image)) {
      row.mod.image = cover;
      changed = true;
    }
  }
  if (changed) {
    saveViewingHistory();
    refreshViewingHistory();
  }
}
DeckBridge.on("viewedCovers", (d) => {
  if (Array.isArray(d.rows)) saveViewedCovers(d.rows);
});

export function renderViewingHistory() {
  const gameSelect = $("viewHistoryGame"),
    list = $("viewHistoryRows");
  const focusKey = list.contains(document.activeElement)
    ? /** @type {HTMLElement} */ (document.activeElement)?.dataset.viewHistoryKey
    : null;
  let focusButton;
  const gamesHere = viewingHistoryGames();
  if (game && !gamesHere.some(([id]) => id === game)) setDeckGame("");
  const gameSignature = JSON.stringify(gamesHere);
  if (gameSelect.dataset.options !== gameSignature) {
    gameSelect.replaceChildren(el("option", "", t("All games")));
    gameSelect.options[0].value = "";
    for (const [id, title] of gamesHere) {
      const option = el("option", "", title);
      option.value = id;
      gameSelect.append(option);
    }
    gameSelect.dataset.options = gameSignature;
  }
  gameSelect.value = game;
  const filters = {
    game,
    kind: $("viewHistoryKind").value,
    search: $("viewHistorySearch").value,
    from: $("viewHistoryFrom").value,
    to: $("viewHistoryTo").value,
  };
  $("viewHistoryFrom").max = filters.to || "";
  $("viewHistoryTo").min = filters.from || "";
  const invalid = !!(filters.from && filters.to && filters.from > filters.to);
  const library = new Map(state.entries.map((m) => [m.uid, m]));
  const matching = invalid
    ? []
    : viewingRows
        .map((row) => ({ row, mark: liveViewingMark(row, library) }))
        .filter(({ row, mark }) => viewingMatches(row, filters, mark));
  $("viewHistoryClear").disabled = !viewingRows.length;
  $("viewHistoryReset").disabled = !Object.values(filters).some(Boolean);
  $("viewHistoryMore").hidden = matching.length <= viewingShown;
  $("viewHistoryCount").textContent = invalid
    ? t("The start date is later than the end date.")
    : matching.length === viewingRows.length
      ? t("Entries: ") + catNum.format(matching.length)
      : t("Results: {0} of {1}", catNum.format(matching.length), catNum.format(viewingRows.length));
  $("viewHistoryStorage").hidden = !viewingHistoryUnsaved;
  list.replaceChildren();
  if (!matching.length) {
    historyCoverQueue.clear();
    const empty = el("div", "empty");
    empty.append(
      el(
        "p",
        "",
        viewingRows.length
          ? t("Nothing matches these filters.")
          : t("Mods whose pages you open in Nexus Deck will show up here."),
      ),
    );
    if (!viewingRows.length) empty.append(btn(t("Open catalog"), "secondary", () => DeckNavigation.section("catalog")));
    list.append(empty);
    return;
  }
  const visible = matching.slice(0, viewingShown);
  for (const { row, mark } of visible) {
    const item = el("article", "view-history-row");
    const cover = viewingArtwork(row, library.get(row.mod.uid));
    const body = el("div", "view-history-mod");
    const name = btn(row.mod.name, "name", () => openViewedMod(row));
    name.title = row.mod.name;
    name.dataset.viewHistoryKey = row.key;
    if (name.dataset.viewHistoryKey === focusKey) focusButton = name;
    body.append(
      name,
      el(
        "div",
        "view-history-context",
        [row.gameName || label(row.mod.game), row.mod.author].filter(Boolean).join(" · "),
      ),
    );
    const time = el("time", "", formatDate(row.openedAt));
    time.dateTime = row.openedAt;
    const opened = el("div", "view-history-opened");
    opened.append(el("small", "", t("Last viewed")), time);
    const status = el("span", "tag status-" + mark.kind, viewingStatusLabels[mark.kind]);
    item.append(cover, body, opened, status);
    list.append(item);
  }
  focusButton?.focus({ preventScroll: true });
  scheduleViewingCovers(visible, library);
}
function refreshViewingHistory() {
  if (view === "history") renderViewingHistory();
}
export function wireViewingHistory() {
  $("viewHistoryGame")
    .closest("label")
    .after(DeckGameOrder.control("historyGameSort", "history", () => renderViewingHistory()));
  $("viewHistoryGame").onchange = () => {
    if (game !== $("viewHistoryGame").value) DeckNavigation.remember();
    setDeckGame($("viewHistoryGame").value);
    viewingShown = 48;
    paint();
  };
  for (const id of ["viewHistorySearch", "viewHistoryKind", "viewHistoryFrom", "viewHistoryTo"])
    $(id).oninput = () => {
      viewingShown = 48;
      renderViewingHistory();
    };
  $("viewHistoryReset").onclick = () => {
    for (const id of ["viewHistorySearch", "viewHistoryKind", "viewHistoryFrom", "viewHistoryTo"]) $(id).value = "";
    setDeckGame("");
    viewingShown = 48;
    paint();
  };
  $("viewHistoryMore").onclick = () => {
    viewingShown += 48;
    renderViewingHistory();
  };
  $("viewHistoryClear").onclick = showViewingClearDialog;
}
export function setViewingShown(count) {
  viewingShown = count;
}
