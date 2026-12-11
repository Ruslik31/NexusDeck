"use strict";
// Reads a page script as the classic script it was before it became an ES module:
// relative imports are replaced by the imported file's own (stripped) source and the
// top-level "export" keywords are removed. Its publish() and globalThis assignments still
// put its API on the global object, so tests run it with vm or inline it in a page as before.
const fs = require("node:fs");
const path = require("node:path");

function uiScript(name) {
  const source = fs.readFileSync(path.join(__dirname, "..", "..", "ui", name), "utf8");
  return source
    .replace(/^import \{[^}]*\} from "\.\/([\w-]+\.js)";\r?$/gm, (_, file) => uiScript(file))
    .replace(/^export \{\};\r?$/gm, "")
    .replace(/^export (?=const |let |function |async function |class )/gm, "");
}

module.exports = { uiScript };
