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

// Sent with a variable action name, so the scan above cannot see them. Keep this list empty when possible.
const sentIndirectly = new Set([]);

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

// Request bodies: types/bridge-messages.d.ts (checked against the UI call sites by tsc) must match the
// C# records the host reads them into (src/Bridge/Messages.cs).
function csharpRecords() {
  const records = new Map();
  for (const m of read("src/Bridge/Messages.cs").matchAll(/sealed record (\w+)\(([\s\S]*?)\);/g))
    records.set(
      m[1],
      new Map(
        m[2]
          .split(",")
          .map((s) => s.trim().split(/\s+/))
          .filter((p) => p.length === 2)
          .map(([type, name]) => [name.toLowerCase(), type]),
      ),
    );
  return records;
}

function requestRoutes() {
  const routes = new Map();
  for (const m of read("src/App/Program.cs").matchAll(/bridge\.MapRequest(?:<(\w+)>)?\(\s*"(\w+)"/g))
    routes.set(m[2], m[1] || null);
  return routes;
}

function typeScriptShapes() {
  const source = read("types/bridge-messages.d.ts");
  const interfaces = new Map();
  for (const m of source.matchAll(/interface (\w+) \{([^}]*)\}/g))
    interfaces.set(
      m[1],
      new Map([...m[2].matchAll(/^\s*(\w+)\??:\s*([^;]+);/gm)].map((p) => [p[1].toLowerCase(), p[2].trim()])),
    );
  return interfaces;
}

test("every host request has a body type for the UI, naming the same record", () => {
  const routes = requestRoutes();
  const map = typeScriptShapes().get("BridgeRequests");
  assert.ok(map, "types/bridge-messages.d.ts has no BridgeRequests interface");
  for (const [action, record] of routes)
    assert.equal(map.get(action.toLowerCase()), record || "Record<string, never>", "body type of " + action);
  assert.deepEqual(
    [...map.keys()].filter((action) => ![...routes.keys()].some((a) => a.toLowerCase() === action)),
    [],
    "BridgeRequests lists actions the host does not handle as requests",
  );
});

test("each request body type has the same fields as its C# record", () => {
  const records = csharpRecords();
  const shapes = typeScriptShapes();
  const allowed = (cs) =>
    cs.startsWith("string")
      ? ["string"]
      : /^(int|long)\??$/.test(cs)
        ? ["number | string", "number", "string"]
        : /^bool\??$/.test(cs)
          ? ["boolean"]
          : cs === "JsonElement"
            ? ["unknown"]
            : [];
  for (const record of new Set([...requestRoutes().values()].filter(Boolean))) {
    const cs = records.get(record),
      js = shapes.get(record);
    assert.ok(cs, "src/Bridge/Messages.cs has no record " + record);
    assert.ok(js, "types/bridge-messages.d.ts has no interface " + record);
    assert.deepEqual([...js.keys()].sort(), [...cs.keys()].sort(), record + ": fields differ");
    // A C# string property fails the whole request on a JSON number, so the UI type must not allow one.
    for (const [field, type] of cs)
      assert.ok(allowed(type).includes(js.get(field)), `${record}.${field}: C# ${type} vs TS ${js.get(field)}`);
  }
});
