const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
// Same as the app (NexusSectionSource): the file is one expression, used as "(source)(options)".
const source = fs
  .readFileSync(path.join(__dirname, "..", "..", "ui", "nexus-extract.js"), "utf8")
  .trimEnd()
  .replace(/;$/, "");
const selector =
  ":scope > .tab-description > .accordionitems > dl.accordion > dd > .tabbed-block > table.translation-table";
const node = (props = {}) => ({
  textContent: "",
  getAttribute() {
    return null;
  },
  querySelector() {
    return null;
  },
  querySelectorAll() {
    return [];
  },
  ...props,
});

function row(url, title, language = "French", author = "Wunduniik Team") {
  const link = node({ textContent: language, getAttribute: (name) => (name === "href" ? url : null) });
  const notes = node({ textContent: title });
  const authorWrapper = node({
    cloneNode() {
      const copy = node({
        textContent: "Author:" + author,
        querySelector: (s) =>
          s === "strong"
            ? {
                remove() {
                  copy.textContent = author;
                },
              }
            : null,
      });
      return copy;
    },
  });
  return node({
    querySelector: (s) =>
      ({
        "td.table-translation-name > a": link,
        "td.table-translation-notes .sortme": notes,
        "td.table-translation-name .table-author-name": authorWrapper,
      })[s] || null,
  });
}
function table(rows, siteOwned = true) {
  return node({
    parentElement: {
      parentElement: {
        previousElementSibling: node({
          querySelector: (s) => (s === ".translations-summary" && siteOwned ? {} : null),
        }),
      },
    },
    querySelectorAll: (s) => (s === "tbody > tr" ? rows : []),
  });
}
async function run(tables) {
  const root = node({ querySelectorAll: (s) => (s === selector ? tables : []) });
  const window = {};
  let done;
  const result = new Promise((resolve) => {
    done = resolve;
  });
  Object.defineProperty(window, "__deckParsed", {
    set(value) {
      this.parsed = value;
      if (value.data) done(value.data);
    },
    get() {
      return this.parsed;
    },
  });
  const context = {
    window,
    URL,
    location: { href: "https://www.nexusmods.com/skyrimspecialedition/mods/12604?tab=description" },
    document: { querySelector: (s) => (s === ".tabcontent-mod-page" ? root : null) },
  };
  vm.runInNewContext("(" + source + ')({tab:"mod-translations",token:"fixture"})', context);
  return JSON.parse(JSON.stringify(await result));
}
test("translations stay native, keep language and author, and canonicalize only exact Nexus mod targets", async () => {
  const data = await run([
    table([
      row(
        "https://www.nexusmods.com/skyrimspecialedition/mods/95367?source_placement=translation",
        "SkyUI - Traduction Française",
      ),
      row("/skyrimspecialedition/mods/95367", "Duplicate"),
      row("/skyrimspecialedition/mods/95367", "Same mod supporting two languages", "German"),
      row("https://nexusmods.com.evil.example/skyrimspecialedition/mods/95367", "Foreign host"),
      row("javascript:alert(1)", "Script URL"),
      row("https://www.nexusmods.com/skyrimspecialedition/mods/9999999999", "Number outside int32"),
    ]),
    table([row("/skyrimspecialedition/mods/23", "Untrusted lookalike accordion")], false),
  ]);
  assert.equal(data.state, "ok");
  assert.deepEqual(data.rows, [
    {
      title: "SkyUI - Traduction Française",
      language: "French",
      author: "Wunduniik Team",
      game: "skyrimspecialedition",
      modId: 95367,
      url: "https://www.nexusmods.com/skyrimspecialedition/mods/95367",
    },
    {
      title: "Same mod supporting two languages",
      language: "German",
      author: "Wunduniik Team",
      game: "skyrimspecialedition",
      modId: 95367,
      url: "https://www.nexusmods.com/skyrimspecialedition/mods/95367",
    },
  ]);
});
test("translations report proper empty and unavailable states for missing or unparseable sections", async () => {
  assert.deepEqual(await run([]), { state: "empty", rows: [] });
  assert.deepEqual(await run([table([row("https://example.com/translation", "Not listed on Nexus")])]), {
    state: "unavailable",
    rows: [],
  });
});

test("site dependency table keeps Nexus rows and notes, with one validated request per search page", async () => {
  const get = (n) => (name) => (name === "href" ? n : null);
  const heading = node({ tagName: "DT", textContent: "Mods using this mod (2,030)" });
  const block = (url) => node({ parentElement: { previousElementSibling: heading }, getAttribute: () => url });
  const root = node({
    querySelectorAll: (s) =>
      s.includes("data-lazy-url")
        ? [
            block("https://outside.example/api/games/1704/mods/12604/required-by"),
            block("/api/games/1704/mods/123/required-by"),
            block("/api/games/1704/mods/12604/required-by?show_adult_content=0&ignored=1"),
          ]
        : [],
  });
  const makeRow = (href, title, notes = "") =>
    node({
      querySelector: (s) =>
        ({
          "td.table-require-name > a": node({ getAttribute: get(href), textContent: title }),
          "td.table-require-notes": node({ textContent: notes }),
        })[s] || null,
    });
  const table = node({
    querySelectorAll: (s) =>
      s === "tbody > tr"
        ? [
            makeRow("/skyrimspecialedition/mods/182085?source=example", "MCM Patch", "optional"),
            makeRow("https://outside.example/skyrimspecialedition/mods/182085", "Foreign"),
          ]
        : [],
  });
  const doc = {
    querySelector: (s) => (s === "table.required-by-table" ? table : null),
    querySelectorAll: () => [node({ textContent: "3" })],
  };
  const window = {};
  let done;
  let result = new Promise((resolve) => {
    done = resolve;
  });
  Object.defineProperty(window, "__deckParsed", {
    set(value) {
      this.parsed = value;
      if (value.data) done(value.data);
    },
    get() {
      return this.parsed;
    },
  });
  const calls = [];
  const context = {
    window,
    URL,
    AbortSignal,
    location: {
      origin: "https://www.nexusmods.com",
      href: "https://www.nexusmods.com/skyrimspecialedition/mods/12604?tab=description",
    },
    document: { querySelector: (s) => (s === ".tabcontent-mod-page" ? root : null) },
    DOMParser: class {
      parseFromString() {
        return doc;
      }
    },
    async fetch(url, options) {
      calls.push([String(url), options.redirect]);
      return { ok: true, text: async () => "<table></table>" };
    },
  };
  vm.runInNewContext(
    "(" + source + ')({tab:"mod-dependents",modId:12604,page:2,term:"MCM & Patch",token:"fixture"})',
    context,
  );
  assert.deepEqual(JSON.parse(JSON.stringify(await result)), {
    state: "ok",
    rows: [
      { title: "MCM Patch", url: "https://www.nexusmods.com/skyrimspecialedition/mods/182085", notes: "optional" },
    ],
    page: 2,
    pages: 3,
    total: null,
  });
  assert.deepEqual(calls, [
    [
      "https://www.nexusmods.com/api/games/1704/mods/12604/required-by?show_adult_content=0&page=2&sort=ASC&search=MCM+%26+Patch",
      "error",
    ],
  ]);
  result = new Promise((resolve) => {
    done = resolve;
  });
  vm.runInNewContext("(" + source + ')({tab:"mod-dependents",modId:12604,token:"first-page"})', context);
  assert.equal((await result).state, "ok");
  assert.deepEqual(calls.at(-1), [
    "https://www.nexusmods.com/api/games/1704/mods/12604/required-by?show_adult_content=0&page=1&sort=ASC",
    "error",
  ]);
});
