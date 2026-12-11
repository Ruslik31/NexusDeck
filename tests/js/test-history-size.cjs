const vm = require("node:vm");
const fs = require("node:fs");
const assert = require("node:assert/strict");
const test = require("node:test");
class DOMParser {
  parseFromString(value) {
    return { body: { textContent: value }, querySelectorAll: () => [] };
  }
}
const rows = (size) =>
  Array.from({ length: size }, (_, i) => {
    const row = [];
    row[1] = "Sample " + i;
    row[8] = i + 1;
    row[9] = "skyrimspecialedition";
    row[14] = String(4294967296 + i + 1);
    return row;
  });
const ctx = (data) => ({
  fetch: async () => ({ ok: true, json: async () => ({ data }) }),
  location: { origin: "https://www.nexusmods.com" },
  AbortSignal,
  URL,
  DOMParser,
  document: { querySelector: () => ({}) },
  jQuery: Object.assign(() => ({ DataTable: () => ({ rows: () => ({ data: () => ({ toArray: () => data }) }) }) }), {
    fn: { dataTable: { isDataTable: () => true } },
  }),
});
for (const f of ["ui/history.js", "browser-helper/history.js", "ui/auto-history.js"]) {
  const code = fs.readFileSync(f, "utf8");
  test(f + " imports beyond 1000", async () =>
    assert.equal((await vm.runInNewContext(code, ctx(rows(1500)))).entries.length, 1500),
  );
  test(f + " rejects unsupported history size clearly instead of losing records", async () => {
    const result = await vm.runInNewContext(code, ctx(rows(10001)));
    assert.equal(result.entries.length, 0);
    assert.match(result.message, /too large/);
  });
}
