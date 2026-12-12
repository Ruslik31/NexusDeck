"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
// nexus-filter-link.js only imports deck-globals.js, so node loads the module the page uses.
let parse;
test.before(async () => {
  ({
    NexusFilterLink: { parse },
  } = await import(pathToFileURL(path.join(__dirname, "..", "..", "ui", "nexus-filter-link.js")).href));
});
test("Nexus game catalog filters: repeated names are values, commas are not separators", () => {
  const f = parse(
    "https://www.nexusmods.com/games/skyrimspecialedition/mods?title=fire&categoryName=Alchemy&categoryName=Animation&categoryName=Body%2C+Face%2C+and+Hair&tag=User+Interface&excludedTag=Translation&languageName=Russian&utm_source=source&page=3#mainContent",
  );
  assert.equal(f.game, "skyrimspecialedition");
  assert.equal(f.sort, "new");
  assert.deepEqual(f.advanced, {
    title: "fire",
    categories: ["Alchemy", "Animation", "Body, Face, and Hair"],
    includeTags: ["User Interface"],
    excludeTags: ["Translation"],
    languages: ["Russian"],
    sortDirection: "DESC",
  });
  assert.deepEqual(f.ignored, []);
});
test("Nexus ranges are expressed in KB and convert without rounding away small limits", () => {
  const f = parse(
    "www.nexusmods.com/skyrimspecialedition/mods/?minFileSize=1&maxFileSize=512000&minDownloads=1000&maxDownloads=10000&minEndorsements=50&maxEndorsements=100&timeRange=7&sort=endorsements&sortDirection=ASC&supportsVortex=true&hasUpdated=true",
  );
  assert.equal(f.sort, "likes");
  assert.deepEqual(f.advanced, {
    sizeMin: 0.001,
    sizeMax: 512,
    downloadsMin: 1000,
    downloadsMax: 10000,
    endorsementsMin: 50,
    endorsementsMax: 100,
    timeDays: 7,
    sortDirection: "ASC",
    vortex: true,
    updated: true,
  });
});
test("invalid range values and unsupported parameters are not silently applied", () => {
  const f = parse("https://nexusmods.com/mods?sort=random&minDownloads=-23&opaque=test");
  assert.equal(f.game, "");
  assert.equal(f.applied, 0);
  assert.deepEqual(f.ignored, ["sort", "minDownloads", "opaque"]);
});
test("rejects mod pages and external or identity-confused URLs", () => {
  for (const x of [
    "https://www.nexusmods.com/skyrim/mods/10?title=test",
    "javascript:alert(1)",
    "https://nexusmods.com.test/skyrim/mods?title=test",
    "https://outside.test@nexusmods.com/mods",
    "https://nexusmods.com:999/mods",
    "https://forums.nexusmods.com/mods",
    "https://nexusmods.com/collections?title=test",
    "x".repeat(32769),
  ])
    assert.equal(parse(x), null, x.slice(0, 90));
});
