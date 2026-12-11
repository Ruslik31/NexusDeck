"use strict";
const fs = require("node:fs"),
  vm = require("node:vm"),
  assert = require("node:assert/strict");
const path = require("node:path");
const markup = vm.runInNewContext(
  fs.readFileSync(path.join(__dirname, "..", "..", "ui", "collection-markdown.js"), "utf8") +
    "\nCollectionMarkdown.markup",
  { markdownit: require("../../ui/vendor/markdown-it-15.0.3.min.js") },
);
const input = [
  "# Heading",
  "",
  "<details><summary>View **content**</summary>",
  "- ***Nested emphasis***",
  "  - Next level &amp; spacing&#x20;test",
  "",
  "> \\- First item",
  "> \\- Second item",
  "> \\",
  "",
  "<details>",
  "<summary>Inner</summary>",
  "",
  "[![Badge](https://static.wixstatic.com/media/test.png)](https://www.patreon.com/example)",
  "",
  "</details>",
  "</details>",
  "</details>",
  "",
  "###",
  "",
  "Read this<br>again\\",
  "And this.",
  "<img onerror=alert(1)> [B](javascript:alert(2))",
  "",
  "~~~html",
  "<details><summary>literal</summary>",
  "\\- keep escape",
  "~~~",
].join("\n");
const out = markup(input);
assert.match(out, /<h3>Heading<\/h3>/);
assert.match(out, /<details><summary>View <strong>content<\/strong><\/summary>/);
assert.match(out, /<em><strong>Nested emphasis<\/strong><\/em>/);
assert.match(out, /<li>Next level &amp; spacing test<\/li>/);
assert.match(out, /<blockquote>\s*<ul>\s*<li>First item<\/li>\s*<li>Second item<\/li>/);
assert.match(
  out,
  /<a href="https:\/\/www.patreon.com\/example"><img src="https:\/\/static.wixstatic.com\/media\/test.png" alt="Badge"><\/a>/,
);
assert.match(out, /Read this<br>\s*again<br>\s*And this\./);
assert.equal((out.match(/<\/details>/g) || []).length, 2);
assert.doesNotMatch(out, /<h[1-6]><\/h[1-6]>|<img onerror|href="javascript:|&amp;#x20;/);
assert.match(out, /<pre><code.*?>&lt;details&gt;&lt;summary&gt;literal&lt;\/summary&gt;\n\\- keep escape/s);
assert.doesNotMatch(markup("data image ![test](data:image/png;base64,QQQQ)"), /src="data:/);
console.log("Collection Markdown spoilers, nested lists, entities, blockquotes, banners and untrusted input passed.");
