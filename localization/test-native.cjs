"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const root = path.resolve(__dirname, "..", "src");
const inventory = JSON.parse(fs.readFileSync(path.join(__dirname, "native-source.json"), "utf8"));
const strings = new Set();
for (const name of fs.readdirSync(root, { recursive: true }).filter((name) => name.endsWith(".cs"))) {
  const code = fs.readFileSync(path.join(root, name), "utf8");
  for (const match of code.matchAll(/\bL\(\s*("(?:[^"\\]|\\.)*")/g)) strings.add(JSON.parse(match[1]));
}
assert.deepEqual(
  [...strings].sort(),
  Object.keys(inventory).sort(),
  "Native localization sources and C# call sites have drifted.",
);
for (const [source, occurrences] of Object.entries(inventory)) {
  assert(occurrences.length > 0 && occurrences.every((x) => /^[^:]+\.cs:\d+$/.test(x)), source);
  const fields = [...new Set(Array.from(source.matchAll(/\{(\d+)\}/g), (m) => Number(m[1])))].sort((a, b) => a - b);
  assert(
    fields.every((index, position) => index === position),
    `Non-contiguous format fields: ${source}`,
  );
}
for (const filename of process.argv.slice(2)) {
  const pack = JSON.parse(fs.readFileSync(path.resolve(filename), "utf8"));
  for (const source of strings) {
    assert(typeof pack[source] === "string" && pack[source].trim(), `Missing in ${filename}: ${source}`);
    const markers = (text) => Array.from(text.matchAll(/\{(\d+)\}/g), (m) => m[1]).sort();
    assert.deepEqual(markers(pack[source]), markers(source), `Format fields changed in ${filename}: ${source}`);
  }
}
console.log(`${strings.size} native source strings checked; ${process.argv.length - 2} translation packs checked.`);
