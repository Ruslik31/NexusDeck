"use strict";
// Rewrites where each source string is used in localization/ui-source.json and
// localization/native-source.json. Run after moving or reformatting code:
//   node localization/inventory.cjs
// It drops inventory entries that the code no longer uses and lists strings the
// code uses that no inventory covers yet (those need translations first).
const fs = require("node:fs");
const path = require("node:path");

const root = path.resolve(__dirname, "..");
const BOM = String.fromCharCode(0xfeff);
// Keep the line endings the checkout already uses.
const writeJson = (file, value) => {
  const eol = fs.readFileSync(path.join(root, file), "utf8").includes("\r\n") ? "\r\n" : "\n";
  fs.writeFileSync(path.join(root, file), (JSON.stringify(value, null, 2) + "\n").replace(/\n/g, eol));
};
const readText = (file) => fs.readFileSync(path.join(root, file), "utf8").replace(BOM, "").replace(/\r\n/g, "\n");
const readJson = (file) => JSON.parse(readText(file));
const lineAt = (text, index) => text.slice(0, index).split("\n").length;
const decodeAttr = (value) =>
  value.replaceAll("&quot;", '"').replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&amp;", "&");
const jsKey = (literal) =>
  literal[0] === '"' ? JSON.parse(literal) : literal.slice(1, -1).replaceAll("\\'", "'").replaceAll("\\\\", "\\");

/** Every t()/translate()/err() string literal in ui/*.js and every data-i18n key in ui/index.html. */
function scanUi() {
  const found = new Map();
  const add = (key, location) => {
    if (!found.has(key)) found.set(key, []);
    if (!found.get(key).includes(location)) found.get(key).push(location);
  };
  const scripts = fs
    .readdirSync(path.join(root, "ui"))
    .filter((name) => name.endsWith(".js"))
    .sort();
  const texts = {};
  for (const name of scripts) {
    const text = (texts[name] = readText("ui/" + name));
    for (const m of text.matchAll(/\b(?:t|translate|err)\(\s*("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')/g))
      add(jsKey(m[1]), name + ":" + lineAt(text, m.index));
  }
  const html = readText("ui/index.html");
  for (const m of html.matchAll(/\bdata-i18n(?:-([\w-]+))?="([^"]*)"/g)) {
    let key = decodeAttr(m[2]);
    if (!key && !m[1]) {
      const open = html.indexOf(">", m.index);
      key = decodeAttr(html.slice(open + 1, html.indexOf("<", open)).trim());
    }
    if (key) add(key, "index.html [" + (m[1] || "text") + "]");
  }
  return { found, texts };
}

/** Every L("...") literal in the C# sources under src, as path:line. */
function scanNative() {
  const found = new Map();
  const files = fs
    .readdirSync(path.join(root, "src"), { recursive: true })
    .filter((name) => name.endsWith(".cs"))
    .map((name) => "src/" + name.replaceAll("\\", "/"))
    .sort();
  for (const file of files) {
    const text = readText(file);
    for (const m of text.matchAll(/\bL\(\s*("(?:[^"\\]|\\.)*")/g)) {
      const key = JSON.parse(m[1]);
      if (!found.has(key)) found.set(key, []);
      found.get(key).push(file + ":" + lineAt(text, m.index));
    }
  }
  return found;
}

function main() {
  const report = { removed: [], uncovered: [] };
  const { found: ui, texts } = scanUi();
  const native = scanNative();

  const uiInventory = readJson("localization/ui-source.json");
  const nextUi = [];
  for (const entry of uiInventory) {
    let locations = ui.get(entry.source);
    if (!locations) {
      // Used as a plain literal (for example, through a lookup table) rather than t("...").
      const literal = JSON.stringify(entry.source);
      locations = Object.entries(texts)
        .filter(([, text]) => text.includes(literal))
        .map(([name, text]) => name + ":" + lineAt(text, text.indexOf(literal)));
    }
    if (locations.length) nextUi.push({ source: entry.source, locations });
    else report.removed.push(entry.source);
  }

  const nativeInventory = readJson("localization/native-source.json");
  const nextNative = {};
  for (const key of Object.keys(nativeInventory)) {
    if (native.has(key)) nextNative[key] = native.get(key);
    else report.removed.push(key);
  }
  for (const [key, locations] of native) if (!(key in nextNative)) nextNative[key] = locations;

  const covered = new Set([
    ...nextUi.map((entry) => entry.source),
    ...Object.keys(nextNative),
    ...Object.keys(readJson("localization/preferences-source.json")),
  ]);
  for (const key of ui.keys()) if (!covered.has(key)) report.uncovered.push(key);

  writeJson("localization/ui-source.json", nextUi);
  writeJson("localization/native-source.json", nextNative);
  console.log(`ui-source: ${nextUi.length} strings; native-source: ${Object.keys(nextNative).length} strings.`);
  if (report.removed.length) console.log("Removed (no longer used):\n  " + report.removed.join("\n  "));
  if (report.uncovered.length)
    console.log("Used by the UI but in no inventory (translate them, then add):\n  " + report.uncovered.join("\n  "));
}

main();
