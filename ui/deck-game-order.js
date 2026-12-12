"use strict";
import { publish } from "./deck-globals.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckGameOrder: [() => DeckGameOrder],
});

export const DeckGameOrder = (() => {
  const key = "nexusDeck.gameOrder.v1",
    fallback = "recent",
    day = 86400000;
  const modes = ["name", "total", "recent"];
  const collator = new Intl.Collator(DeckLocale.language, { numeric: true, sensitivity: "base" });
  let prefs = {};
  try {
    const saved = JSON.parse(DeckDiskStorage.preferences.getItem(key) || "{}");
    if (saved && typeof saved === "object" && !Array.isArray(saved)) prefs = saved;
  } catch {}
  const current = (scope) =>
    scope === "sidebar"
      ? modes.includes(prefs.sidebar)
        ? prefs.sidebar
        : fallback
      : modes.includes(prefs[scope]) || (scope === "library" && prefs.library === "popular")
        ? prefs[scope]
        : "default";
  const effective = (mode) => (mode === "default" ? current("sidebar") : mode);
  const personal = (mode) => ["total", "recent"].includes(effective(mode));
  function save(scope, mode) {
    if (
      !["sidebar", "library", "history", "collections"].includes(scope) ||
      !(
        modes.includes(mode) ||
        (scope !== "sidebar" && mode === "default") ||
        (scope === "library" && mode === "popular")
      )
    )
      return;
    prefs = { ...prefs, [scope]: mode };
    try {
      DeckDiskStorage.preferences.setItem(key, JSON.stringify(prefs));
    } catch {}
  }
  function caption(mode) {
    if (mode === "name") return t("A–Z");
    if (mode === "total") return t("Most downloaded");
    if (mode === "recent") return t("Most downloaded in the last 30 days");
    return t("Same as sidebar");
  }
  function measure(entries, now = Date.now()) {
    const byGame = new Map(),
      seen = new Map();
    for (const entry of entries) {
      if (!entry?.game || !entry.downloaded) continue;
      const stamp = Date.parse(entry.downloaded);
      if (!Number.isFinite(stamp) || stamp > now) continue;
      const id = entry.modId || entry.uid;
      if (!id) continue;
      const k = entry.game + ":" + id,
        old = seen.get(k);
      if (!old || stamp > old.stamp) seen.set(k, { domain: entry.game, stamp });
    }
    for (const { domain, stamp } of seen.values()) {
      const row = byGame.get(domain) || { total: 0, recent: 0 };
      row.total++;
      if (stamp >= now - 30 * day) row.recent++;
      byGame.set(domain, row);
    }
    return byGame;
  }
  let lastEntries, lastHour, lastScores;
  function scores() {
    const hour = Math.floor(Date.now() / 3600000);
    const source = state.demo ? null : state.entries;
    if (lastEntries !== source || lastHour !== hour) {
      lastEntries = source;
      lastHour = hour;
      lastScores = measure(source || []);
    }
    return lastScores;
  }
  function sorted(rows, mode, counts = scores()) {
    const order = effective(mode),
      value = (row, k) => counts.get(row.domain)?.[k] || 0;
    return [...rows].sort(
      (a, b) =>
        (order === "recent" ? value(b, "recent") - value(a, "recent") : 0) ||
        (order === "total" || order === "recent"
          ? value(b, "total") - value(a, "total")
          : order === "popular"
            ? (b.count || 0) - (a.count || 0)
            : 0) ||
        collator.compare(a.name, b.name) ||
        a.domain.localeCompare(b.domain),
    );
  }
  function combine(rows, term, mode, nameOf = label, counts = scores()) {
    if (!personal(mode)) return sorted(rows, mode, counts);
    const known = new Map(rows.map((row) => [row.domain, row])),
      query = term.trim().toLocaleLowerCase();
    for (const [domain, { total }] of counts) {
      if (!total || known.has(domain)) continue;
      const name = nameOf(domain);
      if (!query || (name + " " + domain).toLocaleLowerCase().includes(query))
        known.set(domain, { domain, name, count: null });
    }
    return sorted(known.values(), mode, counts);
  }
  function control(id, scope, onchange) {
    const node = el("select");
    node.id = id;
    for (const mode of scope === "sidebar" ? modes : ["default", ...modes]) node.add(new Option(caption(mode), mode));
    node.value = current(scope);
    node.onchange = () => {
      save(scope, node.value);
      onchange();
    };
    const wrap = el("label");
    wrap.append(el("span", "", t("Sort games")), node);
    return wrap;
  }
  function settings() {
    const box = el("div", "game-order-settings");
    box.append(
      el("h3", "", t("Game list")),
      control("sidebarGameSort", "sidebar", () => {
        paint(true);
        if (view === "catalog" && catalogGameSort === "default") loadCatalogGames();
        window.DeckCollections?.refreshGameOrder();
      }),
      el("small", "", t("Uses your download history. Each mod counts once, by its latest download.")),
    );
    return box;
  }
  return { current, effective, personal, caption, measure, scores, sorted, combine, control, settings, save };
})();
// Classic scripts, the host and QA still reach it through the global object.
