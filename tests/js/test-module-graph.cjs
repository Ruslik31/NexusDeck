"use strict";
// The page loads as one module graph from ui/main.js. Modules that import each other form a cycle,
// and inside a cycle a module can run before the modules it imports: their let, const and class
// bindings are not initialized yet, and touching one throws. These tests keep the cycle safe:
// while a cycle module loads, it may name another cycle module's function declarations (they exist
// before any module runs) but not call them or read any other binding from the cycle.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
// Prettier's Babel parser (its public plugin API); the TypeScript 7 package has no JS API.
const { parsers } = require("prettier/plugins/babel");

const ui = path.join(__dirname, "..", "..", "ui");
const modules = new Map();
const skip = new Set([
  "loc",
  "start",
  "end",
  "range",
  "extra",
  "comments",
  "leadingComments",
  "trailingComments",
  "innerComments",
]);
function* children(node) {
  for (const [key, value] of Object.entries(node)) {
    if (skip.has(key) || !value || typeof value !== "object") continue;
    if (Array.isArray(value)) {
      for (const item of value) if (item && typeof item.type === "string") yield [key, item];
    } else if (typeof value.type === "string") yield [key, value];
  }
}
async function load(file) {
  if (modules.has(file)) return;
  const ast = await parsers.babel.parse(fs.readFileSync(path.join(ui, file), "utf8"), {});
  const info = { body: ast.program.body, imports: new Map(), deps: [], functions: new Set() };
  modules.set(file, info);
  for (const st of info.body) {
    const decl = st.type === "ExportNamedDeclaration" ? st.declaration : st;
    if (st.type === "ImportDeclaration" && st.source.value.startsWith("./")) {
      const dep = st.source.value.slice(2);
      info.deps.push(dep);
      for (const spec of st.specifiers)
        if (spec.type === "ImportSpecifier") info.imports.set(spec.local.name, { from: dep, name: spec.imported.name });
    } else if (decl?.type === "FunctionDeclaration" && decl.id) info.functions.add(decl.id.name);
  }
  for (const dep of info.deps) await load(dep);
}

// Strongly connected components (Tarjan): each one with more than one module is a cycle.
const cycleOf = new Map();
function findCycles() {
  let index = 0;
  const stack = [],
    onStack = new Set(),
    ix = new Map(),
    low = new Map();
  const visit = (v) => {
    ix.set(v, index);
    low.set(v, index++);
    stack.push(v);
    onStack.add(v);
    for (const w of modules.get(v).deps) {
      if (!ix.has(w)) {
        visit(w);
        low.set(v, Math.min(low.get(v), low.get(w)));
      } else if (onStack.has(w)) low.set(v, Math.min(low.get(v), ix.get(w)));
    }
    if (low.get(v) === ix.get(v)) {
      const group = new Set();
      let w;
      do {
        w = stack.pop();
        onStack.delete(w);
        group.add(w);
      } while (w !== v);
      if (group.size > 1) for (const m of group) cycleOf.set(m, group);
    }
  };
  for (const m of modules.keys()) if (!ix.has(m)) visit(m);
}
test.before(async () => {
  await load("main.js");
  findCycles();
});

const later = new Set(["FunctionDeclaration", "ClassDeclaration", "ClassMethod", "ObjectMethod", "ClassPrivateMethod"]);
/** Identifiers imported from the same cycle that the module reaches while it loads. */
function loadTimeReads(file) {
  const info = modules.get(file),
    group = cycleOf.get(file),
    found = [];
  if (!group) return found;
  const local = new Map();
  for (const st of info.body) {
    const decl = st.type === "ExportNamedDeclaration" ? st.declaration : st;
    if (decl?.type === "FunctionDeclaration" && decl.id) local.set(decl.id.name, decl);
  }
  const entered = new Set();
  const visit = (node, parent, key, via) => {
    if (node.type === "ImportDeclaration" || later.has(node.type)) return;
    // A function expression runs now only when it is called on the spot (an IIFE).
    if (
      (node.type === "FunctionExpression" || node.type === "ArrowFunctionExpression") &&
      !(parent?.type === "CallExpression" && key === "callee")
    )
      return;
    if (node.type === "CallExpression" && node.callee.type === "Identifier" && local.has(node.callee.name)) {
      const name = node.callee.name;
      if (!entered.has(name)) {
        entered.add(name);
        for (const [k, child] of children(local.get(name).body)) visit(child, local.get(name).body, k, name);
      }
    }
    if (node.type === "Identifier" && info.imports.has(node.name)) {
      const property =
        (parent?.type === "MemberExpression" && key === "property" && !parent.computed) ||
        (parent?.type === "ObjectProperty" && key === "key" && !parent.computed && !parent.shorthand);
      const source = info.imports.get(node.name);
      if (!property && group.has(source.from)) {
        const called = (parent?.type === "CallExpression" || parent?.type === "NewExpression") && key === "callee";
        const declared = modules.get(source.from).functions.has(source.name);
        if (called || !declared)
          found.push(
            `${file}:${node.loc.start.line} ${called ? "calls" : "reads"} ${node.name} from ${source.from}${via ? " (in " + via + "())" : ""}`,
          );
      }
    }
    for (const [k, child] of children(node)) visit(child, node, k, via);
  };
  for (const st of info.body) visit(st, null, null, null);
  return found;
}

test("index.html runs the page as one module graph from main.js", () => {
  const html = fs.readFileSync(path.join(ui, "index.html"), "utf8");
  const scripts = [...html.matchAll(/<script\b[^>]*>/g)].map((m) => m[0]);
  assert.deepEqual(scripts, [
    '<script src="deck-errors.js">',
    '<script src="vendor/markdown-it-15.0.3.min.js" defer>',
    '<script src="main.js" type="module">',
  ]);
  const files = fs.readdirSync(ui).filter((f) => f.endsWith(".js"));
  const injected = [
    "deck-errors.js",
    "main.js",
    "nexus-extract.js",
    "instant-download.js",
    "slow-download.js",
    "auto-history.js",
    "history.js",
  ];
  assert.deepEqual(
    files.filter((f) => !injected.includes(f) && !modules.has(f)),
    [],
    "every page module is reachable from main.js",
  );
});

test("main.js starts the page after every module has loaded", () => {
  const last = modules.get("main.js").body.at(-1);
  assert.equal(last.type, "ExpressionStatement");
  assert.equal(last.expression.callee?.name, "startDeck");
});

test("modules in an import cycle only name each other's function declarations while they load", () => {
  assert.ok(cycleOf.has("deck.js"), "deck.js is expected in the cycle; update this test if the cycle is gone");
  const found = [...modules.keys()].flatMap(loadTimeReads);
  assert.deepEqual(found, []);
});
