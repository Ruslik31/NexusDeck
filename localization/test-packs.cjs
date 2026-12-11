"use strict";
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const root = path.join(__dirname, "..");
const read = (file) => JSON.parse(fs.readFileSync(path.join(root, file), "utf8").replace(/^\uFEFF/, ""));
const files = read("ui/locales/available.json");
assert.equal(new Set(files).size, files.length);
assert(files.includes("ru") && files.includes("en"));
assert(files.length >= 15 && files.length <= 20, "Release must include 15–20 locales");
const ui = read("localization/ui-source.json").map((x) => x.source);
const native = Object.keys(read("localization/native-source.json"));
const preferences = Object.keys(read("localization/preferences-source.json"));
const expected = new Set([...ui, ...native, ...preferences]);
const english = read("ui/locales/en.json");
const russian = read("ui/locales/ru.json");
const sourceKeys = new Set(Object.keys(english));
assert.deepEqual(
  Object.keys(russian).sort(),
  [...sourceKeys].sort(),
  "English and Russian must cover the same source keys",
);
assert(
  [...sourceKeys].every((key) => !/\p{Script=Cyrillic}/u.test(key)),
  "English locale keys must not be Russian",
);
const html = fs.readFileSync(path.join(root, "ui/index.html"), "utf8");
assert.match(html, /<html lang="en">/);
const decodeAttr = (value) =>
  value.replaceAll("&quot;", '"').replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&amp;", "&");
for (const m of html.matchAll(/\bdata-i18n(?:-[\w-]+)?="([^"]*)"/g))
  if (m[1]) assert(sourceKeys.has(decodeAttr(m[1])), "Unknown HTML locale key: " + m[1]);
for (const file of fs.readdirSync(path.join(root, "ui")).filter((f) => f.endsWith(".js"))) {
  const script = fs.readFileSync(path.join(root, "ui", file), "utf8");
  for (const m of script.matchAll(/\b(?:t|translate|err)\(\s*("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')/g)) {
    const key = m[1][0] === '"' ? JSON.parse(m[1]) : m[1].slice(1, -1).replaceAll("\\'", "'").replaceAll("\\\\", "\\");
    assert(sourceKeys.has(key), file + ": unknown locale key " + key);
  }
}
const placeholders = (x) => [...x.matchAll(/\{[0-9a-z_]+\}/gi)].map((m) => m[0]).sort();
for (const language of files) {
  assert.doesNotThrow(() => new Intl.DateTimeFormat(language).format(new Date(0)));
  assert.doesNotThrow(() => new Intl.NumberFormat(language).format(12345));
  const messages = read("ui/locales/" + language + ".json");
  assert(
    !Array.isArray(messages) && messages && typeof messages === "object",
    language + ": flat message map required",
  );
  for (const key of language === "en" || language === "ru" ? new Set([...expected, ...sourceKeys]) : expected) {
    assert(
      Object.hasOwn(messages, key) && typeof messages[key] === "string" && messages[key].trim(),
      language + ": missing " + key,
    );
    assert.deepEqual(placeholders(messages[key]), placeholders(key), language + ": altered placeholders " + key);
    assert(!/\uFFFD/.test(messages[key]), language + ": replacement character in " + key);
    assert(!/<script\b/i.test(messages[key]), language + ": executable content in " + key);
  }
}
console.log(
  files.length +
    " locales validated; " +
    expected.size +
    " core keys per locale; " +
    sourceKeys.size +
    " English and Russian source keys.",
);
