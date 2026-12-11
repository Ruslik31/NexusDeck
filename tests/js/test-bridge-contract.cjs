"use strict";
// Every action the UI sends must be registered in the host's bridge table (src/App/Program.cs), and the other way round.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

const root = path.join(__dirname, "..", "..");
const read = (file) => fs.readFileSync(path.join(root, file), "utf8");
const uiFiles = fs
  .readdirSync(path.join(root, "ui"), { recursive: true })
  .filter((f) => f.endsWith(".js") && !f.startsWith("vendor"))
  .map((f) => path.join("ui", f));

function sentActions() {
  const found = new Map();
  const add = (name, file) => found.set(name, [...(found.get(name) || []), file]);
  // Wrappers whose first parameter is the action, e.g. catSend(action, data) and send(action, value, tab).
  // They are globals of the classic scripts, so one file may call a wrapper another file defines.
  const wrappers = new Set(["DeckBridge.send", "DeckBridge.request"]);
  for (const file of uiFiles)
    for (const m of read(file).matchAll(/(?:function\s+(\w+)|(?:const|let)\s+(\w+)\s*=)\s*\(\s*action\b/g))
      wrappers.add(m[1] || m[2]);
  for (const file of uiFiles) {
    const code = read(file);
    for (const name of wrappers)
      for (const m of code.matchAll(new RegExp(name.replace(".", "\\.") + '\\(\\s*"(\\w+)"', "g"))) add(m[1], file);
    // Literal object keys: { action: "x" } or { action: cond ? "a" : "b" }.
    for (const m of code.matchAll(/\baction:\s*([^,}\n]+)/g))
      for (const s of m[1].matchAll(/"(\w+)"/g)) add(s[1], file);
  }
  return found;
}

function registeredActions() {
  const code = read("src/App/Program.cs");
  const names = new Set(["cancelRequest"]); // handled by BridgeRouter itself
  for (const m of code.matchAll(/bridge\.Map(?:Request(?:<\w+>)?)?\(\s*"(\w+)"/g)) names.add(m[1]);
  return names;
}

// Sent with a variable action name, so the scan above cannot see them:
// ui/deck-storage.js requestSettings(action, ...) and ui/collections.js call(action, ...).
const sentIndirectly = new Set([
  "importWebSettings",
  "writeWebSettings",
  "collectionSearch",
  "modCollections",
  "collectionDetails",
  "collectionGamesSearch",
]);

test("every UI action is registered in the host bridge", () => {
  const registered = registeredActions();
  const missing = [...sentActions()].filter(([name]) => !registered.has(name));
  assert.deepEqual(missing, [], "UI sends actions the host does not handle");
});

test("every host action is sent by the UI", () => {
  const sent = sentActions();
  const unused = [...registeredActions()].filter((name) => !sent.has(name) && !sentIndirectly.has(name));
  assert.deepEqual(unused, [], "Host handles actions no UI file sends (remove them or list them in sentIndirectly)");
});
