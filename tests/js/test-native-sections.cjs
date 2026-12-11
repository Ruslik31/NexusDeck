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
function logsRoot() {
  const blocks = ["author", "users"].map((filter) => {
    const lazy = node({
      dataset: {
        lazyUrl: "/Core/Libs/Common/Widgets/ModActionLogMonthlyViewer?id=1&game_id=11125&offset=0&filter=" + filter,
      },
    });
    return node({ querySelector: (s) => (s === "[data-lazy-url]" ? lazy : null) });
  });
  return node({
    querySelector: (s) =>
      s === ".tabbed-section > p" ? node({ textContent: "This page was last updated on December 7" }) : null,
    querySelectorAll: (s) => (s === ".act-log-container" ? blocks : []),
  });
}
function logsDoc(hasRows) {
  const entry = node({ querySelector: (s) => (s === ".log-change h4" ? node({ textContent: "File updated" }) : null) });
  return node({ querySelectorAll: (s) => (s === "ul.action-log > li" && hasRows ? [entry] : []) });
}
async function run(tab, page, document, opts = {}) {
  const window = opts.window || {};
  let notify;
  const pending = new Promise((resolve) => {
    notify = resolve;
  });
  Object.defineProperty(window, "__deckParsed", {
    set(value) {
      if (value.data) notify(value.data);
      this.parsed = value;
    },
    get() {
      return this.parsed;
    },
  });
  const context = {
    window,
    document,
    URL,
    AbortSignal,
    location: { origin: "https://www.nexusmods.com" },
    setTimeout: (fn) =>
      queueMicrotask(() => {
        opts.tick?.();
        fn();
      }),
    fetch: opts.fetch,
    DOMParser: class {
      parseFromString(body) {
        return logsDoc(body.includes("File updated"));
      }
    },
  };
  vm.runInNewContext("(" + source + ")(" + JSON.stringify({ tab, page, token: "qa" }) + ")", context);
  return JSON.parse(JSON.stringify(await pending));
}
test("activity retains allowed entries and exposes the blocked group as partial", async () => {
  const root = logsRoot();
  const out = await run(
    "logs",
    1,
    { querySelector: () => root },
    {
      fetch: async (u) =>
        u.searchParams.get("filter") === "author"
          ? { status: 200, ok: true, text: async () => "<li>File updated</li>" }
          : { status: 403, ok: false },
    },
  );
  assert.equal(out.state, "ok");
  assert.equal(out.partial, true);
  assert.equal(out.lastChanged, "December 7");
  assert.equal(out.groups[0].rows[0].title, "File updated");
  assert.equal(out.groups[1].state, "blocked");
  assert.deepEqual(out.groups[1].rows, []);
});
test("activity does not represent two blocked groups as a successful empty log", async () => {
  const root = logsRoot();
  const out = await run("logs", 1, { querySelector: () => root }, { fetch: async () => ({ status: 403, ok: false }) });
  assert.equal(out.state, "blocked");
  assert.equal(out.lastChanged, "December 7");
  assert.equal(
    out.groups.every((group) => group.state === "blocked" && group.rows.length === 0),
    true,
  );
});
test("activity distinguishes an available empty log from a transient failure", async () => {
  const root = logsRoot();
  const doc = { querySelector: () => root };
  const empty = await run("logs", 1, doc, { fetch: async () => ({ status: 200, ok: true, text: async () => "" }) });
  assert.equal(empty.state, "empty");
  const unavailable = await run("logs", 1, doc, {
    fetch: async () => {
      throw new Error("test timeout");
    },
  });
  assert.equal(unavailable.state, "unavailable");
});
test("posts page 2 is parsed from the replacement section even after the old wait bound", async () => {
  const comment = node({
    querySelector: (s) => (s === ".comment-content-text" ? node({ innerHTML: "second page comment" }) : null),
    classList: { contains: () => false },
  });
  let current,
    ticks = 0,
    clicked = false;
  const next = node({
    textContent: "2",
    getAttribute: (name) => (name === "onclick" ? "return window.RH_CommentContainer.Send('page', '2');" : null),
    click() {
      clicked = true;
    },
  });
  const page1 = node({
    querySelector: (s) => (s === ".pagination .page-selected" ? node({ textContent: "1" }) : null),
    querySelectorAll: (s) => (s === ".pagination a" ? [next] : []),
  });
  const page2 = node({
    querySelector: (s) => (s === ".pagination .page-selected" ? next : null),
    querySelectorAll: (s) => (s === ".pagination a" ? [next] : s === "li.comment" ? [comment] : []),
  });
  current = page1;
  const out = await run(
    "posts",
    2,
    { querySelector: () => current, title: "Nexus Mods" },
    {
      tick() {
        if (clicked && ++ticks === 24) current = page2;
      },
    },
  );
  assert.equal(out.state, "ok");
  assert.equal(out.pages, 2);
  assert.equal(out.groups[0].rows[0].body, "second page comment");
});
