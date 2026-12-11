"use strict";
// Reads a page script as the classic script it was before it became an ES module:
// the top-level "export" keywords are removed, and its globalThis assignments still
// publish its API. Tests then run it with vm or inline it in a test page as before.
const fs = require("node:fs");
const path = require("node:path");

function uiScript(name) {
  const source = fs.readFileSync(path.join(__dirname, "..", "..", "ui", name), "utf8");
  return source.replace(/^export (?=const |let |function |class )/gm, "");
}

module.exports = { uiScript };
