const vm = require("node:vm");
const fs = require("node:fs");
const assert = require("node:assert/strict");
const script = fs.readFileSync("ui/history.js", "utf8");
class DOMParser {
  parseFromString(value) {
    return {
      body: { textContent: value.replace(/<[^>]+>/g, "") },
      querySelectorAll: () => [...value.matchAll(/href="([^"]+)"/g)].map(([, href]) => ({ getAttribute: () => href })),
    };
  }
}
const run = (fetch) =>
  vm.runInNewContext(script, { fetch, location: { origin: "https://www.nexusmods.com" }, AbortSignal, URL, DOMParser });
const row = (uid, name, game) => {
  const a = [];
  a[14] = uid;
  a[1] = name;
  a[9] = game;
  return a;
};
(async () => {
  let r = await run(async (path, o) => {
    assert.equal(path, "/Core/Libs/Common/Managers/Mods?GetDownloadHistory");
    assert.equal(o.credentials, "same-origin");
    assert.equal(o.redirect, "error");
    return {
      ok: true,
      json: async () => ({
        data: [
          row("7318624284988", '<a href="/skyrimspecialedition/mods/12604">SkyUI</a>', "skyrimspecialedition"),
          row("7318624284988", "same", "skyrimspecialedition"),
          row("foo", "bad", "skyrimspecialedition"),
          row("4567", '<a href="https://invalid.example/mods/55">Other</a>', "fallout4"),
        ],
      }),
    };
  });
  assert.equal(r.entries.length, 2);
  assert.equal(r.entries[0].name, "SkyUI");
  assert.equal(r.entries[0].modId, 12604);
  assert.equal(r.entries[1].modId, 0);
  r = await run(async () => ({ ok: false }));
  assert.equal(r.entries.length, 0);
  assert.match(r.message, /signed in/);
  r = await run(async () => ({ ok: true, json: async () => ({ data: [] }) }));
  assert.match(r.message, /no downloads/);
  console.log("History tests passed");
})().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
