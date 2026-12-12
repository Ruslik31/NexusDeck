"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
// catalog-rules.js only imports deck-globals.js, so node loads the module the page uses.
let rules;
test.before(async () => {
  rules = await import(pathToFileURL(path.join(__dirname, "..", "..", "ui", "catalog-rules.js")).href);
});
const mod = (game, id, tab = "description") => ({
  kind: "mod",
  url: `https://www.nexusmods.com/${game}/mods/${id}?tab=${tab}`,
});

test("pasted mod links open the mod on a supported tab", () => {
  const target = (raw, game) => rules.catalogLinkTarget(raw, game);
  assert.deepEqual(
    target("https://www.nexusmods.com/skyrimspecialedition/mods/12604"),
    mod("skyrimspecialedition", 12604),
  );
  assert.deepEqual(target("nexusmods.com/SkyrimSpecialEdition/mods/12604/"), mod("skyrimspecialedition", 12604));
  assert.deepEqual(
    target("https://nexusmods.com/games/stardewvalley/mods/1915?tab=files"),
    mod("stardewvalley", 1915, "files"),
  );
  assert.deepEqual(
    target("https://www.nexusmods.com/stardewvalley/mods/1915?TAB=Posts#x"),
    mod("stardewvalley", 1915, "posts"),
  );
  assert.deepEqual(
    target("https://www.nexusmods.com/stardewvalley/mods/1915?tab=nonsense"),
    mod("stardewvalley", 1915),
  );
  assert.deepEqual(
    target("https://www.nexusmods.com/stardewvalley/mods/1915#requirements"),
    mod("stardewvalley", 1915, "requirements"),
  );
  assert.deepEqual(target("  4242  ", "fallout4"), mod("fallout4", 4242));
  assert.equal(target("4242", ""), null, "a bare number needs a selected game");
  assert.equal(target("4242", "../x"), null);
  assert.equal(target("https://www.nexusmods.com/fallout4/mods/2147483648"), null, "ids stay within int32");
});

test("pasted author and game links", () => {
  const target = (raw) => rules.catalogLinkTarget(raw, "");
  assert.deepEqual(target("https://www.nexusmods.com/users/123456"), { kind: "author", memberId: "123456" });
  assert.deepEqual(target("https://www.nexusmods.com/games/Cyberpunk2077/mods"), {
    kind: "game",
    domain: "cyberpunk2077",
  });
  assert.deepEqual(target("www.nexusmods.com/baldursgate3"), { kind: "game", domain: "baldursgate3" });
  for (const reserved of ["mods", "users", "collections", "news", "search", "games"])
    assert.equal(target("https://www.nexusmods.com/" + reserved), null, reserved);
});

test("pasted links outside Nexus Mods or with tricks are ignored", () => {
  const target = (raw) => rules.catalogLinkTarget(raw, "skyrim");
  const backslash = String.fromCharCode(92),
    nul = String.fromCharCode(0);
  for (const raw of [
    "",
    "   ",
    "skyrim armor",
    "https://evil.example/skyrim/mods/1",
    "https://nexusmods.com.evil.example/skyrim/mods/1",
    "https://www.nexusmods.com:8443/skyrim/mods/1",
    "https://user:pass@www.nexusmods.com/skyrim/mods/1",
    "ftp://www.nexusmods.com/skyrim/mods/1",
    "javascript:alert(1)",
    "https://www.nexusmods.com/skyrim/../users/1",
    "https://www.nexusmods.com/skyrim/%2e%2e/users/1",
    ["https://www.nexusmods.com", "skyrim", "mods", "1"].join(backslash),
    "https://www.nexusmods.com/skyrim/mods/1" + nul,
    "https://www.nexusmods.com/skyrim/mods/" + "1".repeat(2100),
  ])
    assert.equal(target(raw), null, JSON.stringify(raw.slice(0, 80)));
  assert.equal(rules.catalogLinkTarget(42, "skyrim"), null);
});

test("images only load over https from Nexus Mods, its CDN and imgur", () => {
  const ok = [
    "https://staticdelivery.nexusmods.com/mods/1704/images/1.jpg",
    "https://www.nexusmods.com/a.png",
    "https://images.nexus-cdn.com/a.webp",
    "https://i.imgur.com/abc.png",
  ];
  for (const url of ok) assert.equal(rules.imageSource(url), new URL(url).href, url);
  for (const url of [
    "http://staticdelivery.nexusmods.com/a.jpg",
    "https://evilnexusmods.com/a.jpg",
    "https://nexusmods.com.evil.example/a.jpg",
    "https://imgur.com/a.png",
    "https://user@i.imgur.com/a.png",
    "data:image/png;base64,AAAA",
    "not a url",
    "",
  ])
    assert.equal(rules.imageSource(url), "", url);
});
