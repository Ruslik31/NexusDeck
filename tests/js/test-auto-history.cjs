"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const script = fs.readFileSync(path.join(__dirname, "..", "..", "ui", "auto-history.js"), "utf8");
const tuple = (mod, game = "skyrimspecialedition", last = 1750000000, name = "SkyUI") => [
  "",
  name,
  last,
  "Author",
  "Category",
  1740000000,
  "",
  0,
  mod,
  game,
  0,
  0,
  0,
  0,
  String((1704n << 32n) | BigInt(mod)),
];
async function run(rows, tableExists = true) {
  const selector = "#tab-my-download-history table.dataTable",
    table = {};
  const jquery = () => ({ DataTable: () => ({ rows: () => ({ data: () => ({ toArray: () => rows }) }) }) });
  jquery.fn = { dataTable: { isDataTable: (node) => node === table } };
  let now = 0;
  class Clock extends Date {
    static now() {
      return now;
    }
  }
  const found = await vm.runInNewContext(script, {
    document: { querySelector: (s) => (s === selector && tableExists ? table : null) },
    jQuery: jquery,
    Date: Clock,
    setTimeout: (cb) => {
      now += 250;
      cb();
    },
    fetch: () => {
      throw new Error("Should not make extra network requests");
    },
  });
  return JSON.parse(JSON.stringify(found));
}
test("uses complete first-party array, latest duplicates, exact mod id, and ordered dates", async () => {
  const results = await run([
    tuple(31),
    tuple(42, "fallout4", 1770000000, "FO4 Mod"),
    tuple(31, "skyrimspecialedition", 1760000000, "SkyUI updated title"),
  ]);
  assert.deepEqual(
    results.entries.map(({ uid, name, modId, game, downloaded, updated }) => ({
      uid,
      name,
      modId,
      game,
      downloaded,
      updated,
    })),
    [
      {
        uid: tuple(42)[14],
        name: "FO4 Mod",
        modId: 42,
        game: "fallout4",
        downloaded: new Date(1770000000000).toISOString(),
        updated: new Date(1740000000000).toISOString(),
      },
      {
        uid: tuple(31)[14],
        name: "SkyUI updated title",
        modId: 31,
        game: "skyrimspecialedition",
        downloaded: new Date(1760000000000).toISOString(),
        updated: new Date(1740000000000).toISOString(),
      },
    ],
  );
});
test("rejects invalid game, a mismatched packed uid, and unsafe numeric uid", async () => {
  const badUid = tuple(25);
  badUid[14] = tuple(31)[14];
  const unsafe = tuple(25);
  unsafe[14] = Number.MAX_SAFE_INTEGER + 10;
  const results = await run([tuple(24, "../invalid"), badUid, unsafe, tuple(28)]);
  assert.deepEqual(
    results.entries.map((x) => x.modId),
    [28],
  );
});
test("distinguishes empty known account history from unavailable or unreadable", async () => {
  assert.deepEqual(await run([]), { entries: [] });
  assert.ok((await run([], false)).message);
  assert.ok((await run([[1, 2, 3]])).message);
});
