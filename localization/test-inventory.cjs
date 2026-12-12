"use strict";
// Every location in the two inventories must point at a file that still uses the string.
// Line numbers can drift with unrelated edits; refresh them with: node localization/inventory.cjs
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const root = path.resolve(__dirname, "..");
const text = (file) => fs.readFileSync(path.join(root, file), "utf8");
const encodeAttr = (value) =>
  value.replaceAll("&", "&amp;").replaceAll('"', "&quot;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");

const ui = JSON.parse(text("localization/ui-source.json"));
const html = text("ui/index.html");
let checked = 0;
for (const { source, locations } of ui) {
  assert(locations.length > 0, "No locations: " + source);
  for (const location of locations) {
    const script = /^([\w.-]+\.js):(\d+)$/.exec(location);
    const markup = /^index\.html \[([\w-]+)\]$/.exec(location);
    assert(script || markup, "Unknown location format: " + location);
    if (script) {
      const code = text("ui/" + script[1]);
      assert(Number(script[2]) <= code.split("\n").length, location + " is past the end of the file");
      const single = "'" + source.replaceAll("\\", "\\\\").replaceAll("'", "\\'") + "'";
      assert(code.includes(JSON.stringify(source)) || code.includes(single), `${location} no longer uses: ${source}`);
    } else {
      assert(html.includes(encodeAttr(source)), `index.html no longer uses: ${source}`);
    }
    checked++;
  }
}

const native = JSON.parse(text("localization/native-source.json"));
for (const [source, locations] of Object.entries(native)) {
  for (const location of locations) {
    const [, file, line] = /^(.+\.cs):(\d+)$/.exec(location) || [];
    assert(file && fs.existsSync(path.join(root, file)), "Missing file for " + location);
    const code = text(file);
    assert(Number(line) <= code.split("\n").length, location + " is past the end of the file");
    assert(code.includes(JSON.stringify(source)), `${location} no longer uses: ${source}`);
    checked++;
  }
}
console.log(`${checked} inventory locations point at files that still use their strings.`);
