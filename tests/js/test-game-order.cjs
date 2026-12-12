"use strict";
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const assert = require("node:assert/strict"),
  test = require("node:test");
// game-order-rules.js has no imports, so the test loads the module the page uses, not a copy.
let createGameOrder;
test.before(async () => {
  ({ createGameOrder } = await import(
    pathToFileURL(path.join(__dirname, "..", "..", "ui", "game-order-rules.js")).href
  ));
});
const now = Date.parse("2026-12-10T12:00:00Z"),
  days = 86400000;
function boot(entries = [], store = new Map()) {
  const api = createGameOrder({
    language: "en",
    t: (source) => source,
    storage: {
      getItem: (key) => store.get(key),
      setItem: (key, value) => store.set(key, value),
    },
  });
  api.connect({ entries: () => entries, name: (domain) => domain });
  return api;
}
const when = (ago) => new Date(now - ago * days).toISOString();
const entry = (game, modId, downloaded) => ({ game, modId, downloaded });
const rows = [
  { domain: "a", name: "Alpha" },
  { domain: "b", name: "Beta" },
  { domain: "c", name: "Gamma" },
];
const fixture = [
  entry("a", 1, when(31)),
  entry("a", 2, when(60)),
  entry("a", 3, when(62)),
  entry("b", 1, when(30)),
  entry("b", 1, when(12)),
  entry("b", 2, when(29)),
  entry("c", 1, null),
  entry("c", 2, "bad date"),
  entry("c", 3, when(-1)),
];
const ids = (rows) => Array.from(rows, (x) => x.domain);
test("game ordering defaults to 30 days and counts each mod once from its most recent recorded download", () => {
  const api = boot(),
    counts = api.measure(fixture, now);
  assert.equal(api.current("sidebar"), "recent");
  assert.deepEqual(
    [...counts].map(([id, x]) => [id, x.total, x.recent]),
    [
      ["a", 3, 0],
      ["b", 2, 2],
    ],
  );
  assert.deepEqual(ids(api.sorted(rows, "default", counts)), ["b", "a", "c"]);
  assert.deepEqual(ids(api.sorted(rows, "total", counts)), ["a", "b", "c"]);
  assert.deepEqual(ids(api.sorted(rows, "name", counts)), ["a", "b", "c"]);
  assert.equal(api.measure([entry("b", 1, when(30))], now).get("b").recent, 1);
  assert.equal(api.measure([entry("b", 1, when(30))], now + 1).get("b").recent, 0);
});
test("game pickers inherit the sidebar, persist overrides, and do not expand limited sections", () => {
  const store = new Map(),
    api = boot([], store);
  api.save("sidebar", "total");
  api.save("history", "recent");
  api.save("library", "popular");
  api.save("collections", "invalid");
  const resumed = boot([], store);
  assert.equal(resumed.effective("default"), "total");
  assert.equal(resumed.current("history"), "recent");
  assert.equal(resumed.current("library"), "popular");
  assert.equal(resumed.current("collections"), "default");
  const counts = resumed.measure(fixture, now);
  assert.deepEqual(ids(resumed.sorted([rows[2]], "recent", counts)), ["c"]);
  assert.deepEqual(ids(resumed.combine([rows[2]], "", "recent", (g) => g, counts)), ["b", "a", "c"]);
  assert.deepEqual(ids(resumed.combine([rows[1]], "", "total", (g) => g, counts)), ["a", "b"]);
  assert.deepEqual(ids(resumed.combine([], "b", "recent", (g) => g, counts)), ["b"]);
  assert.deepEqual(ids(resumed.combine([rows[2]], "", "name", (g) => g, counts)), ["c"]);
});
