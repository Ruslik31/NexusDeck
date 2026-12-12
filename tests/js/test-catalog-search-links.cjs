"use strict";
const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const test = require("node:test");
// catalog-rules.js only imports deck-globals.js, so node loads the module the page uses.
test("pasted Nexus links route to a mod tab, an author or a game", async () => {
  const { catalogLinkTarget } = await import(
    pathToFileURL(path.join(__dirname, "..", "..", "ui", "catalog-rules.js")).href
  );
  const route = (value) => catalogLinkTarget(value);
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
  assert.deepEqual(catalogLinkTarget(" 189092 ", "skyrimspecialedition")?.url, base + "?tab=description");
  assert.equal(catalogLinkTarget("189092", ""), null);
  assert.equal(catalogLinkTarget("189092", "../badgame"), null);
  assert.equal(catalogLinkTarget("2147483648", "skyrimspecialedition"), null);
  console.log("Catalog link parser tests passed");
});
