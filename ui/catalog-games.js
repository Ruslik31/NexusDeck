"use strict";
import { publish } from "./deck-globals.js";
import { DeckGameOrder } from "./deck-game-order.js";
import {
  game,
  label,
  libraryBaseRows,
  paint,
  requestSidebarArtwork,
  settings,
  showLibraryGame,
  sidebarBadge,
  state,
  view,
} from "./deck.js";
import { $, btn, el } from "./deck-dom.js";
import {
  catGame,
  catGameName,
  catNum,
  forgetRestoreCategory,
  loadCatalog,
  loadCatalogCategories,
  saveCatalogPrefs,
  setCatalogGame,
} from "./catalog.js";
import { DeckLocale, t } from "./deck-locale.js";
import { DeckBridge } from "./bridge.js";
import { advancedFilters, setAdvancedFilters } from "./catalog-filters.js";
// The catalog game picker: the game list it searches, its "All", "From my downloads" and tracked
// scopes, and the same picker for the library. catalog.js owns the mod search itself.
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  gameRequest: [() => gameRequest],
  catGameRows: [() => catGameRows, (v) => (catGameRows = v)],
  catalogGameSort: [() => catalogGameSort],
  updateGamePickerContext: [() => updateGamePickerContext],
  catGameBusy: [() => catGameBusy],
  catGameCachedNames: [() => catGameCachedNames],
  trackedConnectionNeeded: [() => trackedConnectionNeeded],
  acceptTrackedGames: [() => acceptTrackedGames],
  drawGamePicker: [() => drawGamePicker],
  loadCatalogGames: [() => loadCatalogGames],
  closeGamePicker: [() => closeGamePicker],
  setGameScope: [() => setGameScope],
  pickCatalogGame: [() => pickCatalogGame],
});

export let gameRequest = 0,
  catGameRows = [],
  catCanMoreGames = false,
  catNextGameOffset = 0,
  catGamesTimer;
export let pickerContext = "catalog",
  libraryGameQuery = "",
  catalogGameQuery = "",
  libraryGameSort = DeckGameOrder.current("library"),
  catalogGameSort = "default";
export function updateGamePickerContext() {
  const context = view === "catalog" ? "catalog" : "library",
    node = $("catGamePicker"),
    mount = $(context === "catalog" ? "catalogGameMount" : "libraryGameMount");
  if (node.parentNode !== mount) {
    closeGamePicker();
    if (pickerContext === "catalog") {
      catalogGameQuery = $("catGameQuery").value;
      catalogGameSort = $("catGameSort").value;
    } else {
      libraryGameQuery = $("catGameQuery").value;
      libraryGameSort = $("catGameSort").value;
    }
    mount.append(node);
    pickerContext = context;
    $("catGameQuery").value = context === "catalog" ? catalogGameQuery : libraryGameQuery;
    $("catGameSort").value = context === "catalog" ? catalogGameSort : libraryGameSort;
    syncGameSortLabel();
  }
  if (context === "library") drawGamePicker({ keepScroll: true });
  else if (pickerContext === "catalog" && $("catGamePanel").hidden) drawGamePicker({ keepScroll: true });
}
let pickerArtObserver;
function observeGameArtwork() {
  pickerArtObserver?.disconnect();
  if ($("catGamePanel").hidden) return;
  pickerArtObserver = new IntersectionObserver(
    (entries) => {
      const domains = entries
        .filter((x) => x.isIntersecting)
        .map((x) => /** @type {HTMLElement} */ (x.target).dataset.domain);
      if (domains.length) requestSidebarArtwork(domains);
    },
    { root: $("catGameScroll"), rootMargin: "150px 0px" },
  );
  for (const node of $("catGameRows").querySelectorAll("[data-domain]"))
    if (node.dataset.domain) pickerArtObserver.observe(node);
}
function pickerRows() {
  if (pickerContext === "catalog")
    return catGameScope === "all" && DeckGameOrder.personal($("catGameSort").value)
      ? DeckGameOrder.combine(
          catGameRows,
          $("catGameQuery").value,
          $("catGameSort").value,
          (g) => catGameCachedNames.get(g) || label(g),
        )
      : DeckGameOrder.sorted(catGameRows, $("catGameSort").value);
  const counts = new Map();
  for (const m of libraryBaseRows()) counts.set(m.game, (counts.get(m.game) || 0) + 1);
  const q = $("catGameQuery").value.trim().toLocaleLowerCase();
  return DeckGameOrder.sorted(
    [...counts]
      .map(([domain, count]) => ({ domain, count, name: label(domain) }))
      .filter((x) => !q || (x.name + " " + x.domain).toLocaleLowerCase().includes(q)),
    $("catGameSort").value,
  );
}
export function updatePickerArtwork(rows) {
  const names = new Map(rows.map((r) => [r.game, r.name]));
  for (const [domain, name] of names) if (name) catGameCachedNames.set(domain, name);
  for (const button of $("catGameRows").querySelectorAll("[data-domain]")) {
    const domain = button.dataset.domain;
    if (!names.has(domain)) continue;
    button.querySelector(".rail-game-icon")?.replaceWith(sidebarBadge(domain));
    const n = button.querySelector(".cat-game-option-name");
    if (n && names.get(domain)) n.textContent = names.get(domain);
  }
  const picked = pickerContext === "catalog" ? catGame : game;
  if (names.get(picked)) $("catGameSelected").textContent = names.get(picked);
}
export let catGameBusy = false,
  catGameFailed = false,
  catGameScope = "all",
  catGameAppend = false,
  catGameKeyboardAppend = false;
export const catGameCachedNames = new Map();
export let trackedGamesRows = null,
  trackedConnectionNeeded = false,
  trackedFetchedAt = 0;
export function syncGameSortLabel() {
  $("catGameSort").querySelector("[value=popular]").textContent =
    pickerContext === "library"
      ? t("By mod count in this section")
      : catGameScope === "mine"
        ? t("By my downloads")
        : catGameScope === "tracked"
          ? t("By tracked mods")
          : t("By mod count");
}
function redrawTrackedRows(term, keepScroll = false) {
  const match = term.trim().toLocaleLowerCase();
  catGameRows = (trackedGamesRows || [])
    .map((g) => ({ ...g, name: catGameCachedNames.get(g.domain) || label(g.domain) }))
    .filter((g) => !match || (g.name + " " + g.domain).toLocaleLowerCase().includes(match))
    .sort(
      (a, b) =>
        ($("catGameSort").value === "name" ? 0 : b.count - a.count) ||
        a.name.localeCompare(b.name, DeckLocale.language),
    );
  drawGamePicker({ keepScroll });
}
export function acceptTrackedGames(d) {
  if (catGameScope !== "tracked" || d.id !== String(gameRequest)) return;
  catGameBusy = false;
  catGameFailed = !!d.error;
  trackedConnectionNeeded = !!d.connect;
  if (!catGameFailed && !trackedConnectionNeeded) {
    trackedGamesRows = d.rows || [];
    trackedFetchedAt = Date.now();
    requestSidebarArtwork(trackedGamesRows.map((x) => x.domain));
  }
  if (pickerContext === "catalog") redrawTrackedRows($("catGameQuery").value);
}
function makeGameRow(item) {
  const name = item.name || label(item.domain),
    picked = item.domain === (pickerContext === "catalog" ? catGame : game);
  const b = btn("", "cat-game-row", () => {
    if (pickerContext === "library") {
      showLibraryGame(item.domain);
      paint();
    } else pickCatalogGame(item.domain, name);
    closeGamePicker(true);
  });
  b.type = "button";
  b.dataset.domain = item.domain;
  b.setAttribute("aria-pressed", String(picked));
  const title = el("span", "cat-game-option-name", name),
    badge = sidebarBadge(item.domain);
  if (!item.domain) {
    badge.replaceChildren(el("span", "rail-game-fallback", "◈"));
  }
  const mode = DeckGameOrder.effective($("catGameSort").value),
    personal = DeckGameOrder.personal(mode);
  const score = DeckGameOrder.scores().get(item.domain);
  const count = el(
    "span",
    "cat-game-count",
    personal
      ? score
        ? catNum.format(score[mode])
        : ""
      : item.count == null
        ? ""
        : catNum.format(item.count) +
          (pickerContext === "library"
            ? t(" mods")
            : catGameScope === "mine"
              ? t(" in history")
              : catGameScope === "tracked"
                ? t(" tracked")
                : ""),
  );
  b.append(badge, title, count);
  if (picked) b.append(el("span", "cat-game-check", "✓"));
  return b;
}
export function drawGamePicker({ keepScroll = false, focusDomain = null } = {}) {
  const scroll = $("catGameScroll"),
    top = scroll.scrollTop,
    body = $("catGameRows");
  const local = pickerContext === "library",
    selected = local ? game : catGame,
    rows = pickerRows();
  $("catGameSelected").textContent = selected
    ? catGameCachedNames.get(selected) || (local ? label(selected) : catGameName || label(selected))
    : t("All games");
  $("catGameScopeAll").parentElement.hidden = local;
  $("catGameScopeAll").setAttribute("aria-pressed", String(catGameScope === "all"));
  $("catGameScopeMine").setAttribute("aria-pressed", String(catGameScope === "mine"));
  $("catGameScopeTracked").setAttribute("aria-pressed", String(catGameScope === "tracked"));
  body.replaceChildren(makeGameRow({ domain: "", name: t("All games"), count: null }));
  if (selected && !rows.some((r) => r.domain === selected))
    body.append(
      makeGameRow({
        domain: selected,
        name: catGameCachedNames.get(selected) || (local ? label(selected) : catGameName || label(selected)),
        count: null,
      }),
    );
  for (const row of rows) body.append(makeGameRow(row));
  const more = $("catGameMore");
  more.hidden = local || (!catCanMoreGames && !(catGameFailed && catGameAppend));
  more.setAttribute("aria-disabled", String(catGameBusy));
  more.textContent = catGameBusy
    ? t("Fetching results…")
    : catGameFailed && catGameAppend
      ? t("Retry loading ↻")
      : t("More games ↓");
  const hint = $("catGameHint");
  hint.replaceChildren();
  if (local)
    hint.append(
      rows.length ? t("Games in this section: ") + catNum.format(rows.length) : t("No games found in this section."),
    );
  else if (catGameBusy && !catGameAppend) hint.append(t("Loading games…"));
  else if (trackedConnectionNeeded && catGameScope === "tracked")
    hint.append(
      t("Connect your Nexus account to see games with tracked mods. "),
      btn(t("Connect"), "secondary", () => {
        closeGamePicker();
        settings();
      }),
    );
  else if (catGameFailed && !catGameAppend)
    hint.append(
      t("Couldn't load the list. "),
      btn(t("Retry"), "secondary", () => loadCatalogGames()),
    );
  else if (!rows.length)
    hint.append(
      catGameScope === "mine" && !$("catGameQuery").value.trim()
        ? t("No games in your imported history.")
        : catGameScope === "tracked" && !$("catGameQuery").value.trim()
          ? t("You aren't tracking any mods on Nexus yet.")
          : t("No games found."),
    );
  else if (catGameScope === "mine") hint.append(t("Only games in your imported Nexus Deck history."));
  else if (catGameScope === "tracked")
    hint.append(
      t("From the mods you track on Nexus. "),
      btn(t("Refresh"), "secondary", () => {
        trackedFetchedAt = 0;
        loadCatalogGames();
      }),
    );
  else hint.append(t("Games shown: {0}", catNum.format(rows.length)) + (catCanMoreGames ? t(" · more below") : ""));
  scroll.scrollTop = keepScroll ? top : 0;
  observeGameArtwork();
  if (focusDomain !== null)
    [...body.querySelectorAll("button")].find((x) => x.dataset.domain === focusDomain)?.focus({ preventScroll: true });
}
function mineGameRows(term) {
  // Every game in the library is listed, also mods without a usable download date; the scores only order the list.
  const counts = new Map(),
    seen = new Set();
  if (!state.demo)
    for (const m of state.entries) {
      if (!m?.game) continue;
      const k = m.game + ":" + (m.modId || m.uid || "");
      if (m.modId || m.uid) {
        if (seen.has(k)) continue;
        seen.add(k);
      }
      counts.set(m.game, (counts.get(m.game) || 0) + 1);
    }
  const items = [...counts].map(([domain, count]) => ({
    domain,
    count,
    name: catGameCachedNames.get(domain) || label(domain),
  }));
  const match = term.toLocaleLowerCase().trim();
  return items
    .filter((g) => !match || (g.name + " " + g.domain).toLocaleLowerCase().includes(match))
    .sort(
      (a, b) =>
        ($("catGameSort").value === "name" ? 0 : b.count - a.count) ||
        a.name.localeCompare(b.name, DeckLocale.language),
    );
}
export function refreshMineGames() {
  // State updates arrive often (downloads, syncs, stars); keep the list current without moving the user's place.
  if (catGameBusy) return;
  catGameRows = mineGameRows($("catGameQuery").value);
  if (!$("catGamePanel").hidden && pickerContext === "catalog") drawGamePicker({ keepScroll: true });
}
export function loadCatalogGames(append = false, keyboard = false) {
  if (append && (catGameBusy || (!catCanMoreGames && !(catGameFailed && catGameAppend)))) return;
  catGameAppend = append;
  catGameKeyboardAppend = keyboard;
  catGameFailed = false;
  const token = ++gameRequest,
    term = $("catGameQuery").value;
  if (!append) {
    catGameRows = [];
    catNextGameOffset = 0;
    catCanMoreGames = false;
  }
  if (catGameScope === "mine") {
    catGameBusy = false;
    catGameRows = mineGameRows(term);
    drawGamePicker();
    return;
  }
  if (catGameScope === "tracked") {
    if (trackedGamesRows && Date.now() - trackedFetchedAt < 90000) {
      catGameBusy = false;
      redrawTrackedRows(term);
      return;
    }
    catGameBusy = true;
    trackedConnectionNeeded = false;
    drawGamePicker();
    DeckBridge.request("trackedGames").then((reply) =>
      acceptTrackedGames({
        ...(reply.status === "ok" && reply.data ? reply.data : { error: true }),
        id: String(token),
      }),
    );
    return;
  }
  catGameBusy = true;
  if (append) {
    $("catGameMore").setAttribute("aria-disabled", "true");
    $("catGameMore").textContent = t("Fetching results…");
  } else drawGamePicker();
  DeckBridge.request("catalogGames", {
    term,
    offset: String(append ? catNextGameOffset : 0),
    sort: DeckGameOrder.effective($("catGameSort").value) === "popular" ? "popular" : "name",
  }).then((reply) =>
    handleGameResults(
      reply.status === "ok" && Array.isArray(reply.data?.rows)
        ? { ...reply.data, id: String(token) }
        : { id: String(token), error: true },
    ),
  );
}
function openGamePicker() {
  $("catGamePanel").hidden = false;
  $("catGameTrigger").setAttribute("aria-expanded", "true");
  $("catGameQuery").focus({ preventScroll: true });
  observeGameArtwork();
  if (
    pickerContext === "catalog" &&
    catGameScope === "tracked" &&
    !catGameBusy &&
    (trackedGamesRows === null || Date.now() - trackedFetchedAt >= 90000)
  )
    loadCatalogGames();
}
export function closeGamePicker(focus = false) {
  if ($("catGamePanel").hidden) return;
  pickerArtObserver?.disconnect();
  $("catGamePanel").hidden = true;
  $("catGameTrigger").setAttribute("aria-expanded", "false");
  if (focus) $("catGameTrigger").focus({ preventScroll: true });
}
export function setGameScope(scope) {
  if (catGameScope === scope) return;
  catGameScope = scope;
  syncGameSortLabel();
  saveCatalogPrefs();
  clearTimeout(catGamesTimer);
  loadCatalogGames();
}
export function pickCatalogGame(domain, title) {
  forgetRestoreCategory();
  if (catGame !== domain) setAdvancedFilters({ ...advancedFilters, categories: [] });
  setCatalogGame(domain, domain ? title || label(domain) : "");
  drawGamePicker({ keepScroll: true });
  loadCatalogCategories();
  loadCatalog(0);
}
$("catGameTrigger").onclick = () => ($("catGamePanel").hidden ? openGamePicker() : closeGamePicker(true));
$("catGameTrigger").onkeydown = (e) => {
  if (e.key === "ArrowDown") {
    e.preventDefault();
    openGamePicker();
  }
};
$("catGameScopeAll").onclick = () => setGameScope("all");
$("catGameScopeMine").onclick = () => setGameScope("mine");
$("catGameScopeTracked").onclick = () => setGameScope("tracked");
$("catGameSort").onchange = () => {
  if (pickerContext === "library") {
    libraryGameSort = $("catGameSort").value;
    DeckGameOrder.save("library", libraryGameSort);
    drawGamePicker({ keepScroll: true });
    return;
  }
  clearTimeout(catGamesTimer);
  catalogGameSort = $("catGameSort").value;
  saveCatalogPrefs();
  loadCatalogGames();
};
$("catGameQuery").oninput = () => {
  if (pickerContext === "library") {
    libraryGameQuery = $("catGameQuery").value;
    drawGamePicker();
    return;
  }
  clearTimeout(catGamesTimer);
  ++gameRequest;
  if (catGameScope === "mine" || (catGameScope === "tracked" && trackedGamesRows)) {
    loadCatalogGames();
    return;
  }
  catGameBusy = true;
  catGameAppend = false;
  catGameFailed = false;
  catCanMoreGames = false;
  catGameRows = [];
  drawGamePicker();
  catGamesTimer = setTimeout(() => loadCatalogGames(), 300);
};
$("catGameMore").onclick = (e) => loadCatalogGames(true, e.detail === 0);
document.addEventListener("pointerdown", (e) => {
  if (!$("catGamePicker").contains(e.target)) closeGamePicker();
});
$("catGamePicker").addEventListener("focusout", (e) => {
  if (e.relatedTarget && !$("catGamePicker").contains(e.relatedTarget)) closeGamePicker();
});
$("catGamePicker").addEventListener("keydown", (e) => {
  if ($("catGamePanel").hidden) return;
  if (e.key === "Escape") {
    e.preventDefault();
    e.stopPropagation();
    closeGamePicker(true);
    return;
  }
  const options = [
    ...$("catGameRows").querySelectorAll("button"),
    ...(!$("catGameMore").hidden ? [$("catGameMore")] : []),
  ];
  const i = options.indexOf(e.target);
  if (e.target === $("catGameQuery") && (e.key === "ArrowDown" || e.key === "Enter")) {
    e.preventDefault();
    (e.key === "Enter" ? options.find((x) => x.dataset.domain) || options[0] : options[0])?.[
      e.key === "Enter" ? "click" : "focus"
    ]();
    return;
  }
  if (i < 0 || !["ArrowDown", "ArrowUp", "Home", "End"].includes(e.key)) return;
  e.preventDefault();
  const next = e.key === "Home" ? 0 : e.key === "End" ? options.length - 1 : e.key === "ArrowDown" ? i + 1 : i - 1;
  if (next < 0) $("catGameQuery").focus();
  else options[Math.min(options.length - 1, next)]?.focus();
});
function handleGameResults(d) {
  if (d.id !== String(gameRequest)) return;
  catGameBusy = false;
  catGameFailed = !!d.error;
  const wasAppend = catGameAppend,
    previous = catGameRows.length;
  if (!d.error) {
    const known = new Set(catGameRows.map((g) => g.domain));
    for (const g of d.rows) {
      catGameCachedNames.set(g.domain, g.name);
      if (!known.has(g.domain)) {
        known.add(g.domain);
        catGameRows.push(g);
      }
    }
    catNextGameOffset = d.offset + 60;
    catCanMoreGames = d.next;
  }
  const focus =
    wasAppend && !d.error && (catGameKeyboardAppend || (!d.next && document.activeElement === $("catGameMore")))
      ? catGameRows[previous]?.domain
      : null;
  if (pickerContext === "catalog") drawGamePicker({ keepScroll: wasAppend, focusDomain: focus ?? null });
}
/** Sets the picker's scope and sort without redrawing; catalog.js restores and resets them. */
export function setGamePickerState({ scope = "", sort = "" }) {
  if (scope) catGameScope = scope;
  if (sort) catalogGameSort = sort;
}
// catalog.js calls these when the host resets the catalog or the signed-in account changes.
export function cancelGameRequests() {
  ++gameRequest;
  catGameBusy = false;
}
export function forgetTrackedGames() {
  trackedGamesRows = null;
  trackedFetchedAt = 0;
  trackedConnectionNeeded = false;
}
export function leaveTrackedScope() {
  if (catGameScope !== "tracked") return;
  catGameScope = "all";
  syncGameSortLabel();
  saveCatalogPrefs();
}
