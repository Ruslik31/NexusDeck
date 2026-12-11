"use strict";
import { publish } from "./deck-globals.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  $: [() => $],
  state: [() => state, (v) => (state = v)],
  view: [() => view, (v) => (view = v)],
  game: [() => game, (v) => (game = v)],
  shown: [() => shown, (v) => (shown = v)],
  layout: [() => layout, (v) => (layout = v)],
  timer: [() => timer, (v) => (timer = v)],
  games: [() => games],
  titles: [() => titles],
  heading: [() => heading],
  label: [() => label],
  send: [() => send],
  el: [() => el],
  btn: [() => btn],
  formatDate: [() => formatDate],
  selectView: [() => selectView],
  notice: [() => notice],
  names: [() => names],
  trackedLibraryState: [() => trackedLibraryState, (v) => (trackedLibraryState = v)],
  trackedLibraryId: [() => trackedLibraryId, (v) => (trackedLibraryId = v)],
  libraryBaseRows: [() => libraryBaseRows],
  requestTrackedLibrary: [() => requestTrackedLibrary],
  receiveTrackedLibrary: [() => receiveTrackedLibrary],
  neatRow: [() => neatRow],
  rememberListPosition: [() => rememberListPosition],
  paint: [() => paint],
  draw: [() => draw],
  artwork: [() => artwork],
  // @ts-expect-error QA replaces this function by name; internal calls must see the replacement.
  card: [() => card, (v) => (card = v)],
  modal: [() => modal],
  details: [() => details],
  settings: [() => settings],
  setLayout: [() => setLayout],
  fileView: [() => fileView, (v) => (fileView = v)],
  displayedFileDownload: [() => displayedFileDownload],
  requestFileBadges: [() => requestFileBadges],
  categories: [() => categories],
  startManagerDownload: [() => startManagerDownload],
  showFiles: [() => showFiles],
  displayBytes: [() => displayBytes],
  renderFilePicker: [() => renderFilePicker],
  downloads: [() => downloads, (v) => (downloads = v)],
  refreshDownloadBadge: [() => refreshDownloadBadge],
  openDownloads: [() => openDownloads],
  sidebarArtwork: [() => sidebarArtwork],
  sidebarRequested: [() => sidebarRequested],
  sidebarBadge: [() => sidebarBadge],
  requestSidebarArtwork: [() => requestSidebarArtwork],
  drawSidebarGames: [() => drawSidebarGames],
  setDeckGame: [() => setDeckGame],
  showLibraryGame: [() => showLibraryGame],
  restoreDeckView: [() => restoreDeckView],
  clearFileView: [() => clearFileView],
});
/** Page elements by id; typed loosely because callers use dialog, input and select members. @type {(id: string) => any} */
export const $ = (id) => document.getElementById(id);
export let state = { entries: [], stars: {}, demo: true, user: "", connected: false, busy: false },
  view = "library",
  game = "",
  shown = 48,
  layout = "grid",
  timer;
try {
  layout = DeckDiskStorage.preferences.getItem("deckLayout") === "list" ? "list" : "grid";
} catch {}
export const games = {
  skyrimspecialedition: "Skyrim Special Edition",
  cyberpunk2077: "Cyberpunk 2077",
  baldursgate3: "Baldur’s Gate 3",
  stardewvalley: "Stardew Valley",
  fallout4: "Fallout 4",
  enshrouded: "Enshrouded",
};
export const titles = {
  collections: t("Collections"),
  tracked: t("Tracked"),
  catalog: t("Catalog"),
  library: t("Library"),
  updates: t("Updates"),
  stars: t("Favorites"),
  history: t("Browsing history"),
  unknown: t("No status"),
};
export const heading = {
  collections: t("Collections"),
  tracked: t("Tracked mods"),
  catalog: t("Nexus Mods catalog"),
  library: t("Downloads"),
  updates: t("Updates available"),
  stars: t("Favorites"),
  history: t("Browsing history"),
  unknown: t("No status"),
};
export const label = (g) =>
  Object.hasOwn(games, g)
    ? games[g]
    : String(g || "")
        .replace(/[-_]+/g, " ")
        .replace(/(^|\s)\p{L}/gu, (x) => x.toLocaleUpperCase());
export const send = (action, value = "", tab = "") => window.chrome?.webview?.postMessage({ action, value, tab });
export function el(tag, css, txt) {
  const node = document.createElement(tag);
  if (css) node.className = css;
  if (txt !== undefined) node.textContent = txt;
  return node;
}
export function btn(txt, css, cb) {
  const b = el("button", css, txt);
  b.onclick = cb;
  return b;
}
/** @type {Intl.DateTimeFormatOptions} */
const deckDateOptions = { year: "numeric", month: "short", day: "numeric" };
const deckDateOnly = new Intl.DateTimeFormat(DeckLocale.language, { ...deckDateOptions, timeZone: "UTC" });
const deckDateAndTime = new Intl.DateTimeFormat(DeckLocale.language, {
  ...deckDateOptions,
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
});
export function formatDate(raw, fallback = "—") {
  const value = typeof raw === "string" ? raw.trim() : raw;
  let date,
    precise = false;
  if (typeof value === "string" && /^\d{4}-\d{2}-\d{2}$/.test(value)) {
    date = new Date(value + "T00:00:00Z");
    if (!Number.isFinite(+date) || date.toISOString().slice(0, 10) !== value) return fallback;
  } else if (typeof value === "number" || (typeof value === "string" && /^-?\d{9,15}$/.test(value))) {
    const epoch = Number(value);
    if (!Number.isSafeInteger(epoch) || epoch <= 0) return fallback;
    date = new Date(epoch < 1e11 ? epoch * 1000 : epoch);
    precise = true;
  } else if (
    typeof value === "string" &&
    /^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d{1,9})?)?(?:Z|[+-]\d{2}:?\d{2})$/i.test(value)
  ) {
    const start = value.slice(0, 10),
      day = new Date(start + "T00:00:00Z");
    if (!Number.isFinite(+day) || day.toISOString().slice(0, 10) !== start) return fallback;
    date = new Date(value.replace(" ", "T"));
    precise = true;
  } else return fallback;
  return Number.isFinite(+date) ? (precise ? deckDateAndTime : deckDateOnly).format(date) : fallback;
}
function entryStatus(m) {
  return m.changed === true
    ? [t("Update available"), "yes"]
    : m.changed === false
      ? [t("Up to date"), "no"]
      : [t("Not checked"), ""];
}
export function selectView(v, reset = false) {
  if (reset && typeof leaveDeckAuthor === "function" && authorContext) {
    leaveDeckAuthor(v);
    return;
  }
  view = v;
  if (reset) game = "";
  shown = 48;
  if (v === "history") setViewingShown(48);
  if (v === "tracked") requestTrackedLibrary();
  paint();
  if (view === "history") $("viewHistory").scrollIntoView({ block: "nearest" });
  else if (view === "collections") $("deckCollections").scrollIntoView({ block: "start" });
  else if (view === "catalog") $("catalog").scrollIntoView({ block: "nearest" });
  else $("cards").closest("section").scrollIntoView({ block: "nearest" });
}
export function notice(s) {
  $("toast").hidden = false;
  $("toast").textContent = s;
  clearTimeout(timer);
  timer = setTimeout(() => ($("toast").hidden = true), 6200);
}
export function names(xs) {
  return [...new Set(xs.map((m) => m.game))];
}

export let trackedLibrary = [],
  trackedLibraryState = "idle",
  trackedLibraryId = 0,
  trackedLibraryAt = 0,
  lastSection = "";
export function libraryBaseRows() {
  if (view === "tracked") return trackedLibrary;
  const rows = state.entries;
  if (view === "stars") return [...rows, ...(state.catalogPins || [])].filter((x) => state.stars[x.uid]);
  if (view === "updates") return rows.filter((x) => x.changed === true);
  if (view === "current") return rows.filter((x) => x.changed === false);
  if (view === "unknown") return rows.filter((x) => x.changed == null);
  return rows;
}
export function requestTrackedLibrary(force = false) {
  if (trackedLibraryState === "loading") return;
  if (!force && trackedLibraryState === "ready" && Date.now() - trackedLibraryAt < 90000) return;
  trackedLibraryState = "loading";
  renderTrackedNotice();
  const id = String(++trackedLibraryId);
  DeckBridge.request("trackedMods", { refresh: force ? "1" : "" }).then((reply) =>
    receiveTrackedLibrary({ ...(reply.status === "ok" && reply.data ? reply.data : { error: true }), id }),
  );
}
function renderTrackedNotice() {
  const n = $("trackedNotice");
  n.hidden = view !== "tracked";
  if (n.hidden) return;
  n.replaceChildren();
  const descriptions = {
    idle: t("Load tracked mods from Nexus."),
    loading: t("Loading tracked mods…"),
    connect: t("Connect your Nexus account to see tracked mods."),
    error: t("Couldn't load tracked mods."),
    ready: trackedLibrary.length
      ? t("Tracked mods: ") + trackedLibrary.length
      : t("You aren't tracking any mods on Nexus yet."),
  };
  n.append(el("span", "", descriptions[trackedLibraryState]));
  if (trackedLibraryState === "connect") n.append(btn(t("Connect Nexus"), "secondary", settings));
  else if (trackedLibraryState !== "loading")
    n.append(btn(t("↻ Refresh list"), "secondary", () => requestTrackedLibrary(true)));
}
export function receiveTrackedLibrary(d) {
  if (d.id !== String(trackedLibraryId)) return;
  trackedLibraryState = d.connect ? "connect" : d.error ? "error" : "ready";
  if (d.rows && !d.error) trackedLibrary = d.rows;
  if (d.gameNames) for (const [domain, name] of Object.entries(d.gameNames)) if (name) games[domain] = name;
  if (trackedLibraryState === "ready") trackedLibraryAt = Date.now();
  requestSidebarArtwork(trackedLibrary.map((m) => m.game));
  if (view === "tracked") paint(true);
}
export function neatRow(m, c = null) {
  const row = el("article", "card dense-mod"),
    name = btn(m.name, "name", () => (c ? showCatalogDetails(c) : details(m)));
  name.title = m.name;
  row.dataset.uid = m.uid;
  const info = el("div", "dense-info"),
    detailsLine = el("div", "dense-details"),
    stats = el("div", "dense-details"),
    actions = el("div", "dense-actions");
  const meta = [m.author, [c?.gameName || label(m.game), c?.category].filter(Boolean).join(" / ")]
    .filter(Boolean)
    .join(" · ");
  info.append(
    name,
    typeof appendAuthorBy === "function"
      ? appendAuthorBy(
          el("small", "dense-by"),
          m.author,
          c?.uploader,
          [c?.gameName || label(m.game), c?.category].filter(Boolean).join(" / "),
        )
      : el("small", "dense-by", meta),
    el("small", "dense-summary", m.summary || ""),
  );
  detailsLine.append(
    el("span", "", m.version ? "v" + m.version : t("No version available")),
    el("small", "", m.updated ? t("Updated ") + formatDate(m.updated) : t("Unknown update date")),
  );
  if (c)
    detailsLine.append(el("small", "", "↓ " + catNum.format(c.downloads) + " · ★ " + catNum.format(m.endorsements)));
  else if (m.endorsements > 0)
    detailsLine.append(el("small", "", "★ " + m.endorsements.toLocaleString(DeckLocale.language)));
  if (c || view === "tracked") stats.append(catalogBadge(c || { mod: m }));
  else {
    const [txt, cls] = entryStatus(m);
    stats.append(el("span", "tag " + cls, txt));
    if (m.downloaded) stats.append(el("small", "", t("Downloaded ") + formatDate(m.downloaded)));
  }
  if (m.modId) {
    const get = btn(t("↓ Files"), "secondary", () =>
      c ? showCatalogDetails(c, "files") : showModFromLibrary(m, "files"),
    );
    get.setAttribute("aria-label", t("Files: ") + m.name);
    actions.append(get);
    if (c) actions.prepend(makeCatalogDownloadPair(c, true));
  }
  const fav = btn(state.stars[m.uid] ? "★" : "☆", "dense-star secondary", () => send("star", m.uid));
  fav.setAttribute("aria-label", t("Favorite: ") + m.name);
  fav.setAttribute("aria-pressed", String(!!state.stars[m.uid]));
  actions.append(fav);
  row.append(artwork(m), info, detailsLine, stats, actions);
  return row;
}
export function rememberListPosition(list) {
  const y = scrollY,
    x = scrollX;
  if (!list || list.hidden || !list.getClientRects().length) return () => {};
  const nodes = [...list.children],
    visible = nodes.filter(
      (n) => n.dataset.uid && n.getBoundingClientRect().bottom > 0 && n.getBoundingClientRect().top < innerHeight,
    );
  const anchors = visible.map((n) => [n.dataset.uid, n.getBoundingClientRect().top]);
  const active = document.activeElement,
    activeCard = /** @type {HTMLElement} */ (active?.closest("[data-uid]"));
  const buttonIndex =
    activeCard && list.contains(activeCard)
      ? [...activeCard.querySelectorAll("button")].indexOf(/** @type {HTMLButtonElement} */ (active))
      : -1;
  return () => {
    const current = new Map([...list.children].map((n) => [n.dataset.uid, n]));
    const anchor = anchors.find(([uid]) => current.has(uid));
    if (buttonIndex >= 0 && !active.isConnected)
      current.get(activeCard.dataset.uid)?.querySelectorAll("button")[buttonIndex]?.focus({ preventScroll: true });
    if (anchor) {
      const [uid, top] = anchor;
      window.scrollTo(x, scrollY + current.get(uid).getBoundingClientRect().top - top);
    } else window.scrollTo(x, y);
  };
}
function syncSettings() {
  const box = el("div", "sync-settings");
  const date = (value) =>
    value
      ? new Date(value).toLocaleString(DeckLocale.language, { dateStyle: "short", timeStyle: "short" })
      : t("hasn't run yet");
  const add = (name, caption, checked, sub) => {
    const label = el("label", "sync-toggle"),
      check = el("input");
    check.type = "checkbox";
    check.checked = checked;
    check.onchange = () => send("syncPrefs", name, String(check.checked));
    label.append(check, el("span", "", caption));
    box.append(label);
    const hint = el("small", "sync-hint", sub);
    hint.dataset.syncDetail = name;
    box.append(hint);
  };
  add(
    "history",
    t("Import history automatically"),
    state.syncHistoryAuto !== false,
    state.historySyncState === "unavailable"
      ? t("Sign in again via “Import history”.")
      : state.lastImported
        ? t("Last sync: ") + date(state.lastImported)
        : t("Requires signing in to Nexus inside Deck."),
  );
  add(
    "mods",
    t("Check for updates automatically"),
    state.syncModsAuto !== false,
    t("Last check: ") + date(state.lastChecked),
  );
  return box;
}
export function paint(keepPosition = false) {
  const restore =
    keepPosition && view !== "history"
      ? rememberListPosition(view === "catalog" ? $("catCards") : $("cards"))
      : () => {};
  if (typeof syncCatalogVisibility === "function") syncCatalogVisibility();
  window.DeckCollections?.sync();
  const rows = state.entries,
    updates = rows.filter((m) => m.changed === true).length,
    xgames =
      view === "history"
        ? viewingHistoryGames().map(([id]) => id)
        : names(view === "catalog" ? rows : libraryBaseRows());
  if (view !== lastSection) {
    lastSection = view;
    document.title = "Nexus Deck · " + titles[view];
    send("setSection", view);
  }
  $("viewHistory").hidden = view !== "history";
  $("cards").closest("section").hidden = ["catalog", "history", "collections"].includes(view);
  $("exports").hidden = ["catalog", "history", "collections"].includes(view);
  for (const n of document.querySelectorAll(/** @type {"div"} */ (".hero,.metrics")))
    n.hidden = ["catalog", "tracked", "history", "collections"].includes(view);
  $("railTracked").textContent = trackedLibraryState === "ready" ? String(trackedLibrary.length) : "";
  $("mode").textContent = state.demo
    ? t("DEMO · EXAMPLES")
    : state.connected
      ? "NEXUS MODS · " + state.user
      : t("LOCAL LIBRARY");
  $("account").textContent = state.connected ? state.user + "  ▾" : t("Connect Nexus");
  $("crumb").textContent = titles[view];
  $("heading").textContent = heading[view];
  $("railCount").textContent = rows.length || "";
  $("railUpdates").textContent = updates || "";
  $("refresh").disabled = state.busy;
  $("refresh").textContent = state.busy
    ? state.refreshTotal
      ? t("Checked ") + state.refreshDone + " / " + state.refreshTotal
      : t("Checking…")
    : t("↻ Check for mod updates");
  $("import").disabled = state.busy;
  document
    .querySelectorAll(/** @type {"button"} */ ("#nav button"))
    .forEach((b) => b.classList.toggle("selected", b.dataset.view === view));
  drawSidebarGames(xgames);
  const metrics = $("metrics");
  metrics.replaceChildren();
  for (const [icon, num, txt, cls, dest] of [
    ["▦", rows.length, t("Mods in library"), "", "library"],
    ["↻", updates, t("With updates"), "warm", "updates"],
    ["✓", rows.filter((m) => m.changed === false).length, t("No updates"), "green", "current"],
    ["?", rows.filter((m) => m.changed == null).length, t("No status"), "", "unknown"],
  ]) {
    const b = btn("", "metric " + cls, () => DeckNavigation.section(dest));
    const body = el("div");
    body.append(el("strong", "", num), el("small", "", txt));
    b.append(el("span", "", icon), body);
    metrics.append(b);
  }
  if (
    !keepPosition &&
    view !== "catalog" &&
    game &&
    !xgames.includes(game) &&
    !(view === "tracked" && trackedLibraryState === "loading")
  )
    game = "";
  if (view !== "history" && typeof updateGamePickerContext === "function") updateGamePickerContext();
  renderTrackedNotice();
  if (view === "history") {
    document.body.classList.remove("library-list");
    renderViewingHistory();
  } else if (view !== "catalog" && view !== "collections") draw();
  restore();
}
titles.current = t("Up-to-date mods");
heading.current = t("No updates");
export function draw() {
  document.body.classList.toggle("library-list", view !== "catalog" && layout === "list");
  const search = $("search").value.toLocaleLowerCase().trim(),
    order = $("order").value;
  let rows = libraryBaseRows().filter(
    (m) =>
      (!game || m.game === game) &&
      (!search || [m.name, m.author, label(m.game)].join(" ").toLocaleLowerCase().includes(search)),
  );
  rows.sort((a, b) =>
    order === "name"
      ? a.name.localeCompare(b.name, DeckLocale.language)
      : order === "likes"
        ? b.endorsements - a.endorsements
        : order === "updated"
          ? (b.updated || "").localeCompare(a.updated || "")
          : (b.downloaded || "").localeCompare(a.downloaded || ""),
  );
  const out = $("cards");
  out.classList.toggle("list", layout === "list");
  $("gridBtn").classList.toggle("active", layout === "grid");
  $("listBtn").classList.toggle("active", layout === "list");
  out.replaceChildren(...rows.slice(0, shown).map((x) => (layout === "list" ? neatRow(x) : card(x))));
  if (!rows.length && !(view === "tracked" && ((!search && !game) || trackedLibraryState !== "ready")))
    out.append(
      el(
        "div",
        "empty",
        search || game
          ? t("Nothing matches these filters.")
          : state.entries.length
            ? t("There's nothing here yet.")
            : t("Import your history to fill your library."),
      ),
    );
  $("more").hidden = rows.length <= shown;
}
export function artwork(m) {
  const art = el("div", "art");
  const palette = [
    ["#ae5e3b", "#32261d"],
    ["#317c85", "#222d39"],
    ["#618c58", "#27382b"],
    ["#7c6061", "#342c30"],
    ["#577990", "#293843"],
  ];
  const [a, b] = palette[[...m.game].reduce((v, c) => v + c.charCodeAt(0), 0) % palette.length];
  art.style.setProperty("--a", a);
  art.style.setProperty("--b", b);
  art.append(
    el(
      "strong",
      "",
      label(m.game)
        .split(/[\s’-]+/)
        .slice(0, 2)
        .map((s) => s[0] || "")
        .join("")
        .slice(0, 2)
        .toUpperCase(),
    ),
  );
  try {
    const u = new URL(m.image);
    if (u.protocol === "https:" && /\.(nexusmods\.com|nexus-cdn\.com)$/.test(u.hostname)) {
      const img = el("img");
      img.alt = "";
      img.loading = "lazy";
      img.referrerPolicy = "no-referrer";
      img.onerror = () => img.remove();
      img.src = u.href;
      art.append(img);
    }
  } catch {}
  art.append(el("span", "game-tag", label(m.game)));
  return art;
}
export function card(m) {
  const box = el("article", "card"),
    fav = btn(state.stars[m.uid] ? "★" : "☆", "favor" + (state.stars[m.uid] ? " on" : ""), () => send("star", m.uid));
  fav.setAttribute("aria-label", t("Favorite: ") + m.name);
  fav.setAttribute("aria-pressed", String(!!state.stars[m.uid]));
  if (m.modId) {
    const get = btn("↓", "grab", () => showFiles(m));
    get.setAttribute("aria-label", t("Download ") + m.name);
    get.title = t("Choose a file to download");
    box.append(get);
  }
  box.dataset.uid = m.uid;
  const body = el("div", "body");
  const name = btn(m.name, "name", () => details(m));
  name.title = m.name;
  body.append(
    name,
    typeof appendAuthorBy === "function"
      ? appendAuthorBy(el("div", "by"), m.author, null, "", t("Author: "))
      : el("div", "by", m.author ? t("Author: ") + m.author : "Nexus Mods"),
  );
  const [txt, css] = entryStatus(m),
    meta = el("div", "meta");
  meta.append(
    el("span", "tag " + css, txt),
    el("span", "", m.downloaded ? formatDate(m.downloaded) : m.version ? "v" + m.version : ""),
  );
  body.append(view === "tracked" ? catalogBadge({ mod: m }) : meta);
  if (m.updated) body.append(el("small", "cat-updated", t("Updated ") + formatDate(m.updated)));
  box.append(artwork(m), fav, body);
  return box;
}
export function modal(nodes) {
  if (typeof clearInlineNexus === "function") clearInlineNexus();
  $("modal").replaceChildren(...nodes);
  if (!$("dialog").open) $("dialog").showModal();
}
export function details(m) {
  if (m.modId && typeof showModFromLibrary === "function") {
    showModFromLibrary(m);
    return;
  }
  fileView = null;
  const [txt, css] = entryStatus(m),
    row = el("div", "row");
  row.append(el("span", "tag " + css, txt));
  if (m.modId) {
    row.append(
      btn(t("Nexus page ↗"), "primary", () => send("open", m.uid)),
      btn(t("Download"), "primary", () => showFiles(m)),
      btn(t("Changes ↗"), "secondary", () => send("open", m.uid, "logs")),
    );
  }
  modal([
    el("div", "caption", label(m.game)),
    el("h2", "", m.name),
    el("p", "", m.summary || t("Description not loaded.")),
    el("p", "", t("Downloaded: ") + formatDate(m.downloaded) + t(" · Last updated: ") + formatDate(m.updated)),
    el(
      "p",
      "",
      m.version
        ? t("Nexus version: ") + m.version + t(" · Endorsements: ") + m.endorsements
        : t("Nexus version: unknown"),
    ),
    row,
  ]);
}
let availableAppVersion = "";
function refreshSettingsUpdate() {
  const action = document.querySelector(".settings-update-action");
  if (!action) return;
  action.classList.toggle("primary", !!availableAppVersion);
  action.classList.toggle("secondary", !availableAppVersion);
  action.textContent = availableAppVersion
    ? t("Update Nexus Deck to {0}", availableAppVersion)
    : t("Check for app updates");
}
export function settings() {
  fileView = null;
  const appUpdateRow = el("section", "settings-update"),
    info = el("div", "settings-update-info");
  const emblem = el("span", "settings-update-emblem", "N");
  emblem.setAttribute("aria-hidden", "true");
  const product = el("div", "settings-update-product");
  product.append(el("strong", "", "Nexus Deck"));
  if (state.programVersion) product.append(el("span", "settings-update-version", "v" + state.programVersion));
  info.append(emblem, product);
  appUpdateRow.append(
    info,
    btn("", "settings-update-action secondary", () => send("appUpdateCheck")),
  );
  const key = el("input");
  key.type = "password";
  key.autocomplete = "off";
  key.spellcheck = false;
  key.placeholder = t("Personal Nexus Mods API key");
  key.setAttribute("aria-label", key.placeholder);
  const keyHelp = el(
    "p",
    "",
    t(
      "Use the button below to open API Access. Create or copy your Personal API Key in your Nexus Mods account, paste it here, and select “Connect API key”.",
    ),
  );
  keyHelp.id = "nexus-api-key-help";
  key.setAttribute("aria-describedby", keyHelp.id);
  const a = el("div", "row"),
    b = el("div", "row");
  a.append(
    btn(t("Open API access ↗"), "secondary", () => send("keypage")),
    btn(t("Connect API key"), "primary", () => {
      const v = key.value;
      key.value = "";
      $("dialog").close();
      send("savekey", v);
    }),
  );
  b.append(
    btn(t("Show demo"), "secondary", () => {
      $("dialog").close();
      send("demo");
    }),
    btn(t("My library"), "secondary", () => {
      $("dialog").close();
      send("showlibrary");
    }),
    btn(t("Disconnect and clear data"), "secondary", () => {
      $("dialog").close();
      send("disconnect");
    }),
  );
  modal([
    el("div", "caption", t("SETTINGS")),
    el("h2", "", state.connected ? t("Account: ") + state.user : t("Connect to Nexus Mods")),
    keyHelp,
    key,
    a,
    el(
      "p",
      "",
      t(
        "The key is needed to check for updates, view tracked mods, and download files. To import your history, sign in to the same account on the Nexus Mods website. The key is stored encrypted on this PC.",
      ),
    ),
    el("p", "", t("Update status compares with your last Nexus download, not with the files installed in your game.")),
    b,
    appUpdateRow,
    DeckLocale.settings(),
    el("h3", "", t("Sync")),
    syncSettings(),
    ...(typeof DeckTranslation !== "undefined" && typeof DeckTranslation.settings === "function"
      ? [el("h3", "", t("Translation")), DeckTranslation.settings()]
      : []),
    el("h3", "", t("Appearance")),
    deckLayoutSettings(),
    DeckGameOrder.settings(),
    el("p", "", t("Zoom: Ctrl + wheel or Ctrl + “+” / “−”; reset: Ctrl + 0.")),
  ]);
  refreshSettingsUpdate();
}
for (const button of document.querySelectorAll(/** @type {"button"} */ ("#nav button")))
  button.onclick = () => DeckNavigation.section(button.dataset.view);
$("account").onclick = $("settings").onclick = settings;
$("appUpgrade").onclick = () => send("appUpdateCheck");
DeckBridge.on("appUpdate", (d) => {
  const control = $("appUpgrade"),
    version = String(d.version || "");
  control.hidden = !/^\d+\.\d+\.\d+$/.test(version);
  availableAppVersion = control.hidden ? "" : version;
  control.textContent = availableAppVersion ? t("Update Nexus Deck to {0}", availableAppVersion) : "";
  refreshSettingsUpdate();
});
$("import").onclick = () => send("history");
$("refresh").onclick = () => send("refresh");
$("exports").onclick = () => send("export");
$("close").onclick = () => $("dialog").close();
$("search").oninput = () => {
  shown = 48;
  draw();
};
$("order").onchange = draw;
$("more").onclick = () => {
  shown += 48;
  draw();
};
$("gridBtn").onclick = () => setLayout("grid");
$("listBtn").onclick = () => setLayout("list");
export function setLayout(v) {
  layout = v;
  try {
    DeckDiskStorage.preferences.setItem("deckLayout", v);
  } catch {}
  draw();
}
DeckBridge.on(["state", "checkProgress", "notice", "catalogReset", "catalogAuthChanged"], (d) => {
  if (d.type === "state") {
    state = d;
    paint(true);
    const preferences = document.querySelector(".sync-settings");
    if (preferences) {
      const hints = syncSettings().querySelectorAll(".sync-hint");
      preferences.querySelectorAll(".sync-hint").forEach((hint, i) => (hint.textContent = hints[i].textContent));
    }
  }
  if (d.type === "checkProgress") $("refresh").textContent = t("Checked ") + d.refreshDone + " / " + d.refreshTotal;
  if (d.type === "notice") notice(d.message);
  if (d.type === "catalogReset" || d.type === "catalogAuthChanged") {
    ++trackedLibraryId;
    trackedLibrary = [];
    trackedLibraryState = "idle";
    trackedLibraryAt = 0;
    if (view === "tracked") requestTrackedLibrary(true);
  }
});
export let fileView = null,
  websiteBadgeRequest = 0;
export function displayedFileDownload(file) {
  const local = file.downloaded || "",
    site = file.siteDownloaded || "";
  // Website only exposes a calendar day. Keep a precise local timestamp on the same day.
  return site.slice(0, 10) > local.slice(0, 10) ? site : local || site;
}
// Asks which files the Nexus website marks as downloaded. The caller stores the returned id; a newer
// request or a reset (siteFileMarksReset) makes the reply stale.
export function requestFileBadges(uid, scope) {
  const id = String(++websiteBadgeRequest);
  DeckBridge.request("siteFileMarks", { uid }).then((reply) => {
    const rows = reply.status === "ok" && Array.isArray(reply.data?.rows) ? reply.data.rows : [];
    if (!rows.length) return;
    if (scope === "library") acceptLibraryFileBadges(uid, id, rows);
    else if (typeof acceptCatalogFileBadges === "function") acceptCatalogFileBadges(uid, id, rows);
  });
  return id;
}
function acceptLibraryFileBadges(uid, id, rows) {
  if (fileView?.uid !== uid || fileView.websiteId !== id || !$("dialog").open) return;
  for (const row of rows) fileView.noteReceipt?.(row.fileId, row.downloaded, true);
}
export const categories = [
  ["MAIN", t("Main files")],
  ["UPDATE", t("Patches and updates")],
  ["OPTIONAL", t("Optional files")],
  ["MISCELLANEOUS", t("Miscellaneous")],
  ["OLD_VERSION", t("Old versions")],
];
export function startManagerDownload(uid, fileId) {
  if (!fileId) return;
  send("managerDownload", uid, String(fileId));
  openDownloads();
}
export function showFiles(mod) {
  fileView = { uid: mod.uid, mod };
  modal([
    el("div", "caption", t("DOWNLOAD")),
    el("h2", "", mod.name),
    el("p", "", t("Loading the Nexus Mods file list…")),
  ]);
  send("files", mod.uid);
}
export function displayBytes(n) {
  if (!n || n < 1) return "";
  if (n < 1024) return n + t(" B");
  if (n < 1048576) return (n / 1024).toLocaleString(DeckLocale.language, { maximumFractionDigits: 1 }) + t(" KB");
  if (n < 1073741824) return (n / 1048576).toLocaleString(DeckLocale.language, { maximumFractionDigits: 1 }) + t(" MB");
  return (n / 1073741824).toLocaleString(DeckLocale.language, { maximumFractionDigits: 2 }) + t(" GB");
}
export function renderFilePicker(model) {
  if (!$("dialog").open || fileView?.uid !== model.uid) return;
  const desc = el(
    "p",
    "",
    t(
      "Choose a file. Deck will use the normal Nexus download in the background. Free accounts require sign-in via “Import history”.",
    ),
  );
  const rows = el("div", "row"),
    site = btn(t("Files on the website ↗"), "secondary", () => send("open", model.uid, "files"));
  if (!model.files.length) {
    rows.append(site);
    modal([
      el("div", "caption", t("DOWNLOAD")),
      el("h2", "", model.title),
      el("p", "", t("Nexus didn't list any downloadable files.")),
      rows,
    ]);
    return;
  }
  const list = el("select", "file-select");
  list.setAttribute("aria-label", t("File version"));
  let choose = document.createElement("label");
  choose.className = "file-label";
  choose.append(el("span", "", t("File and version")), list);
  for (const [category, title] of categories) {
    const files = model.files.filter((f) => f.category === category);
    if (!files.length) continue;
    const group = document.createElement("optgroup");
    group.label = title;
    group.dataset.fileCategory = category;
    for (const f of files) {
      const text = [f.name, f.version ? "v" + f.version : "", displayBytes(f.bytes)].filter(Boolean).join(" · ");
      group.append(
        new Option((displayedFileDownload(f) ? "☁✓ " : "") + text, String(f.id), false, f.id === model.defaultId),
      );
    }
    list.append(group);
  }
  list.value = String(model.defaultId);
  const meta = el("div", "file-meta"),
    selectedDescription = el("div", "file-picker-description");
  const drawDescription = () => {
    const description = fileDescription(model.files.find((f) => String(f.id) === list.value));
    selectedDescription.replaceChildren(...(description ? [description] : []));
    selectedDescription.hidden = !description;
  };
  const browser = el("select", "file-browser");
  browser.setAttribute("aria-label", t("Browser"));
  browser.append(new Option(t("Default browser"), "default"));
  if (model.hasFirefox) browser.append(new Option("Firefox", "firefox"));
  browser.value = model.preferFirefox && model.hasFirefox ? "firefox" : "default";
  browser.onchange = () => send("chooseBrowser", browser.value);
  const drawMeta = () => {
    const f = model.files.find((f) => String(f.id) === list.value);
    meta.textContent = f
      ? [
          f.id === model.defaultId && f.category === "MAIN"
            ? t("Latest main file")
            : categories.find((c) => c[0] === f.category)?.[1],
          formatDate(f.date, ""),
          displayBytes(f.bytes),
          displayedFileDownload(f) ? t("Downloaded: ") + formatDate(displayedFileDownload(f)) : "",
        ]
          .filter(Boolean)
          .join(" · ")
      : "";
  };
  list.onchange = () => {
    drawMeta();
    drawDescription();
  };
  drawMeta();
  drawDescription();
  fileView.noteReceipt = (id, date, site = false) => {
    const f = model.files.find((file) => file.id === id),
      option = [...list.options].find((x) => Number(x.value) === id);
    if (!f || !option || !list.isConnected) return;
    if (site) f.siteDownloaded = date;
    else f.downloaded = date;
    option.text = (displayedFileDownload(f) ? "☁✓ " : "") + option.text.replace(/^☁✓ /, "");
    drawMeta();
  };
  fileView.clearSiteMarks = () => {
    for (const f of model.files.filter((f) => f.siteDownloaded)) fileView.noteReceipt(f.id, "", true);
    fileView.websiteId = "";
  };
  const download = btn(t("Download in background"), "primary", () => {
    if (!list.value) return;
    if (!window.qaFileMode) {
      void DeckDependencies.prompt(model.uid, Number(list.value));
      return;
    }
    window.chrome.webview.postMessage({
      action: window.qaFileMode && !window.qaNative ? "download" : "nativeDownload",
      value: model.uid,
      tab: list.value,
      browser: browser.value,
    });
    if (!window.qaFileMode) openDownloads();
  });
  download.id = "download-selected";
  const manager = btn(t("Download with Manager"), "secondary", () => startManagerDownload(model.uid, list.value));
  rows.append(
    download,
    manager,
    site,
    btn(t("Paste NXM link"), "secondary", () =>
      authLink({
        uid: model.uid,
        fileId: Number(list.value),
        message: t("Use the link Nexus has already issued for this file, if available."),
      }),
    ),
  );
  modal([
    el("div", "caption", t("DOWNLOAD")),
    el("h2", "", model.title),
    desc,
    choose,
    meta,
    selectedDescription,
    rows,
  ]);
  if (!window.qaFileMode) fileView.websiteId = requestFileBadges(model.uid, "library");
  if (window.qaFileMode) {
    const old = list.querySelector('optgroup[data-file-category="OLD_VERSION"] option');
    const chosen = list.selectedOptions[0];
    window.qaFileModel = {
      latest: chosen?.parentElement.dataset.fileCategory === "MAIN",
      defaultMatches: chosen?.value === String(model.defaultId),
      latestByDate: model.files
        .filter((f) => f.category === "MAIN")
        .every((f) => f.date <= (model.files.find((f) => f.id === model.defaultId)?.date || 0)),
      hasChoice: list.options.length > 1,
      oldVisible: !!old,
    };
    if (old) {
      list.value = old.value;
      window.qaFileModel.chosen = Number(old.value);
    } else window.qaFileModel.chosen = model.defaultId;
    download.click();
  }
}
window.qaFiles = () => {
  window.qaFileMode = true;
  const exists = state.entries.find((m) => m.uid === "d1");
  if (exists) showFiles(exists);
  else window.fileQaResult = { noDemo: true };
};
DeckBridge.on(["files", "downloadReceipt", "siteFileMarksReset", "filesError", "downloadQa"], (d) => {
  if (d.type === "files") renderFilePicker(d.data);
  if (d.type === "downloadReceipt" && fileView?.uid === d.uid && $("dialog").open)
    fileView.noteReceipt?.(d.fileId, d.downloaded);
  if (d.type === "siteFileMarksReset") fileView?.clearSiteMarks?.();
  if (d.type === "filesError") {
    if (window.qaFileMode) window.fileQaResult = { error: d.message };
    if (fileView?.uid !== d.uid || !$("dialog").open) return;
    modal([
      el("div", "caption", t("DOWNLOAD")),
      el("h2", "", fileView.mod.name),
      el("p", "", d.message),
      btn(t("Files on the website ↗"), "secondary", () => send("open", d.uid, "files")),
    ]);
  }
  if (d.type === "downloadQa" && window.qaFileMode) window.fileQaResult = { ...window.qaFileModel, url: d.url };
});

export let downloads = [];
function authLink(data) {
  const input = el("input");
  input.type = "password";
  input.autocomplete = "off";
  input.placeholder = "nxm://…";
  input.setAttribute("aria-label", t("Nexus download permission for the selected file"));
  const row = el("div", "row");
  row.append(
    btn(t("Start download"), "primary", () => {
      const text = input.value.trim();
      if (!text) {
        notice(t("Paste the NXM link for this file."));
        return;
      }
      input.value = "";
      $("dialog").close();
      window.chrome.webview.postMessage({
        action: "nativeDownload",
        value: data.uid,
        tab: String(data.fileId),
        link: text,
      });
    }),
    btn(t("Open file on Nexus ↗"), "secondary", () => send("open", data.uid, "files")),
  );
  modal([
    el("div", "caption", t("NEXUS DOWNLOAD PERMISSION")),
    el("h2", "", t("A Nexus Mods link is required")),
    el("p", "", data.message),
    el(
      "p",
      "",
      t(
        "With a free account, choose “Mod Manager Download” on the website and confirm. If Nexus has issued an nxm:// link, paste it here to download in Nexus Deck. Your browser only opens if you choose “Open file on Nexus”.",
      ),
    ),
    input,
    row,
  ]);
}
function drawDownloads() {
  const node = $("downloadRows");
  if (!node) return;
  node.replaceChildren();
  if (!downloads.length) {
    node.append(el("p", "", t("No downloads in this session yet.")));
    return;
  }
  const labels = {
    queued: t("Queued"),
    link: t("Getting link"),
    authorization: t("Permission required"),
    active: t("Downloading"),
    complete: t("Done"),
    handedOff: t("Sent to manager"),
    cancelled: t("Canceled"),
    error: t("Error"),
  };
  for (const d of downloads) {
    const item = el("div", "transfer");
    const head = el("div", "transfer-head");
    head.append(
      el("b", "", d.name + (d.version ? " · " + d.version : "")),
      el("span", "tag", labels[d.status] || d.status),
    );
    item.append(head);
    if (d.status === "active") {
      const bar = el("progress");
      if (d.expected) {
        bar.max = d.expected;
        bar.value = d.loaded;
      }
      item.append(
        bar,
        el("small", "", displayBytes(d.loaded) + (d.expected ? t(" of ") + displayBytes(d.expected) : "")),
      );
    }
    if (d.queuedAt)
      item.append(
        el(
          "small",
          "",
          d.completedAt ? t("Completed ") + formatDate(d.completedAt) : t("Added ") + formatDate(d.queuedAt),
        ),
      );
    if (d.message) item.append(el("p", "transfer-info", d.message));
    if (["queued", "link", "active"].includes(d.status))
      item.append(btn(t("Cancel task"), "secondary", () => send("cancelDownload", d.id)));
    if (d.manager && d.status === "error")
      item.append(btn(t("Open file on Nexus"), "secondary", () => send("managerWebsite", d.modUid, String(d.fileId))));
    node.append(item);
  }
}
export function refreshDownloadBadge() {
  $("downloadQueue").textContent =
    t("↓ Downloads") +
    (downloads.some((x) => x.status === "active" || x.status === "link" || x.status === "queued") ||
    window.DeckCollectionDownloads?.hasActive()
      ? " •"
      : "");
}
export function openDownloads() {
  const list = el("div", "transfer-list");
  list.id = "downloadRows";
  modal([
    el("div", "caption", "NEXUS MODS"),
    el("h2", "", t("Downloads")),
    ...(window.DeckCollectionDownloads ? [window.DeckCollectionDownloads.queueNode()] : []),
    list,
    btn(t("Open downloads folder"), "secondary", () => send("downloadsFolder")),
  ]);
  drawDownloads();
}
$("downloadQueue").onclick = openDownloads;
DeckBridge.on(["transfers", "nxmRequired", "nativeQa"], (d) => {
  if (d.type === "transfers") {
    downloads = d.rows;
    refreshDownloadBadge();
    drawDownloads();
  }
  if (d.type === "nxmRequired") authLink(d);
  if (d.type === "nativeQa" && window.qaFileMode)
    window.fileQaResult = { ...window.qaFileModel, native: d.linkRequired, selected: d.fileId };
});
export const sidebarArtwork = new Map(),
  sidebarRequested = new Set();
function sidebarImageUrl(raw) {
  try {
    const u = new URL(raw);
    return u.protocol === "https:" &&
      u.hostname === "images.nexusmods.com" &&
      !u.username &&
      !u.password &&
      u.pathname.startsWith("/images/games/")
      ? u.href
      : "";
  } catch {
    return "";
  }
}
export function sidebarBadge(g) {
  const badge = el("span", "rail-game-icon"),
    title = label(g);
  badge.setAttribute("aria-hidden", "true");
  badge.append(
    el(
      "span",
      "rail-game-fallback",
      title
        .split(/[\s_-]+/)
        .filter(Boolean)
        .slice(0, 2)
        .map((p) => p[0])
        .join("")
        .toLocaleUpperCase() || "◇",
    ),
  );
  const item = sidebarArtwork.get(g);
  if (item) {
    const urls = [
      ...new Set([item.primary, ...(item.alternates || []), item.fallback].map(sidebarImageUrl).filter(Boolean)),
    ];
    if (urls.length) {
      const img = el("img");
      img.alt = "";
      img.referrerPolicy = "no-referrer";
      img.decoding = "async";
      img.onload = () => badge.classList.add("has-game-icon");
      img.onerror = () => {
        urls.shift();
        if (urls.length) img.src = urls[0];
        else {
          badge.classList.remove("has-game-icon");
          img.remove();
        }
      };
      img.src = urls[0];
      badge.append(img);
    }
  }
  return badge;
}
export function requestSidebarArtwork(domains) {
  const missing = [...new Set(domains)].filter((g) => !sidebarRequested.has(g));
  for (let i = 0; i < missing.length; i += 20) {
    const batch = missing.slice(i, i + 20);
    batch.forEach((g) => sidebarRequested.add(g));
    send("sidebarArtwork", batch.join(","));
  }
}
export function drawSidebarGames(xgames) {
  const rack = $("games");
  rack.replaceChildren();
  const visible = DeckGameOrder.sorted(
    xgames.map((domain) => ({ domain, name: label(domain) })),
    "default",
  )
    .slice(0, 14)
    .map((row) => row.domain);
  if (view !== "history") requestSidebarArtwork(visible);
  for (const g of visible) {
    const b = btn("", "", () => {
      if (view === "collections") {
        window.DeckCollections?.browseForGame(g);
        return;
      }
      if (view === "catalog") {
        pickCatalogGame(catGame === g ? "" : g, label(g));
        return;
      }
      DeckNavigation.remember();
      game = game === g ? "" : g;
      shown = 48;
      paint();
    });
    const name = label(g),
      labelBox = el("span", "game-name");
    b.setAttribute("aria-label", name);
    b.dataset.domain = g;
    b.classList.toggle("selected", g === (view === "catalog" ? catGame : game));
    labelBox.append(el("span", "game-name-text", name));
    b.append(sidebarBadge(g), labelBox);
    rack.append(b);
  }
}
DeckBridge.on("sidebarArtwork", (d) => {
  for (const row of d.rows || []) {
    sidebarArtwork.set(row.game, row);
    if (row.name) games[row.game] = row.name;
  }
  drawSidebarGames(
    view === "history"
      ? viewingHistoryGames().map(([id]) => id)
      : names(view === "catalog" ? state.entries : libraryBaseRows()),
  );
});

wireViewingHistory();
paint();
send("ready");
// Library view changes made from other files; deck.js owns view, game, shown and fileView.
export function setDeckGame(domain) {
  game = domain;
}
export function showLibraryGame(domain) {
  game = domain;
  shown = 48;
}
export function restoreDeckView(saved) {
  view = saved.view;
  game = saved.game;
  shown = saved.shown;
}
export function clearFileView() {
  fileView = null;
}
