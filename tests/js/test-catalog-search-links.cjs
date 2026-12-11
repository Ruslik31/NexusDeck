"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const code = fs.readFileSync(require("node:path").join(__dirname, "..", "..", "ui", "catalog.js"), "utf8");
const read = code.slice(code.indexOf("function catalogLinkTarget("), code.indexOf("let catalogLinkSerial"));
const context = { URL };
assert.ok(read.includes("function catalogLinkTarget("), "search-link parser is present");
vm.runInNewContext(read, context);
const route = (value) => JSON.parse(JSON.stringify(context.catalogLinkTarget(value)));
const base = "https://www.nexusmods.com/skyrimspecialedition/mods/189092";
assert.deepEqual(route(base + "?foo=bar&tab=files&file_id=1234#anything"), { kind: "mod", url: base + "?tab=files" });
assert.deepEqual(route(" nexusmods.com/games/skyrimspecialedition/mods/189092/?tab=other#requirements "), {
  kind: "mod",
  url: base + "?tab=requirements",
});
assert.deepEqual(route(base + "?tab=description#Requirements"), { kind: "mod", url: base + "?tab=requirements" });
assert.deepEqual(route(base + "?tab=forum&thread=2#1"), { kind: "mod", url: base + "?tab=forum" });
assert.deepEqual(route("HTTP://www.nexusmods.com/users/4613231?tab=user+files#mods"), {
  kind: "author",
  memberId: "4613231",
});
assert.deepEqual(route("https://nexusmods.com/games/skyrimspecialedition/mods/?category=1"), {
  kind: "game",
  domain: "skyrimspecialedition",
});
for (const bad of [
  "SkyUI",
  base.replace("www.nexusmods.com", "nexusmods.com.example.org"),
  base.replace("www.nexusmods.com", "www.nexusmods.com@evil.example"),
  "https://www.nexusmods.com:8001/users/4",
  "https://nexusmods.com/users/0",
  "https://nexusmods.com/users/2147483648",
  "javascript:alert(1)",
  "https://nexusmods.com/games",
  "https://next.nexusmods.com/skyrimspecialedition/collections/slug",
  "https://nexusmods.com/users/44/unsupported",
  "https://nexusmods.com/skyrimspecialedition/mods/1/../../elsewhere",
  "https://nexusmods.com/downloads",
  "https://nexusmods.com/collections",
])
  assert.equal(route(bad), null, bad);
assert.deepEqual(context.catalogLinkTarget(" 189092 ", "skyrimspecialedition")?.url, base + "?tab=description");
assert.equal(context.catalogLinkTarget("189092", ""), null);
assert.equal(context.catalogLinkTarget("189092", "../badgame"), null);
assert.equal(context.catalogLinkTarget("2147483648", "skyrimspecialedition"), null);
console.log("Catalog link parser tests passed");
