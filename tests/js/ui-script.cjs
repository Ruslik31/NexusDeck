"use strict";
// Reads a page module as a classic script, for tests that run it with vm or inline it in a page:
// relative imports are replaced by the imported file's own (stripped) source, once per call, and
// top-level "export" keywords are removed. Its publish() and globalThis assignments still put its
// API on the global object, so tests run it with vm or inline it in a page as before.
// Files named in external are not inlined: the test provides their names as globals instead,
// which is how a test stubs deck.js or catalog.js. uiScripts() joins several files and inlines
// each shared import once.
const fs = require("node:fs");
const path = require("node:path");

function strip(name, external, seen) {
  seen.add(name);
  const source = fs.readFileSync(path.join(__dirname, "..", "..", "ui", name), "utf8");
  return source
    .replace(/^import \{[^}]*\} from "\.\/([\w-]+\.js)";\r?$/gm, (_, file) =>
      external.includes(file) || seen.has(file) ? "" : strip(file, external, seen),
    )
    .replace(/^export \{\};\r?$/gm, "")
    .replace(/^export (?=const |let |function |async function |class )/gm, "");
}
/** @param {string} name @param {{ external?: string[] }} [options] */
function uiScript(name, { external = [] } = {}) {
  return strip(name, external, new Set());
}
/** @param {string[]} names @param {{ external?: string[] }} [options] */
function uiScripts(names, { external = [] } = {}) {
  const seen = new Set();
  return names.map((name) => (seen.has(name) ? "" : strip(name, external, seen))).join("\n");
}

module.exports = { uiScript, uiScripts };
