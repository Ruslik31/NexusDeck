const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const src = fs.readFileSync("ui/slow-download.js", "utf8");
test("only the single enabled visible Slow button, once, no timer edits", () => {
  const clicks = [];
  const button = (innerText, disabled = false, visible = true) => ({
    innerText,
    disabled,
    getAttribute: () => null,
    getClientRects: () => (visible ? [{}] : []),
    closest: () => false,
    click: () => clicks.push(innerText),
  });
  const slow = button("Slow download"),
    fast = button("Fast download - free trial"),
    disabled = button("Slow download", true),
    hidden = button("Slow download", false, false);
  const win = {};
  const doc = {
    title: "Downloads",
    querySelector: () => null,
    querySelectorAll: (q) => (q.startsWith("mod-") ? [] : [fast, disabled, hidden, slow]),
  };
  const env = { window: win, document: doc, getComputedStyle: () => ({ visibility: "visible" }) };
  assert.equal(vm.runInNewContext(src, env), "clicked");
  assert.equal(vm.runInNewContext(src, env), "already");
  assert.deepEqual(clicks, ["Slow download"]);
  assert.equal(vm.runInNewContext(src, { ...env, document: { ...doc, title: "Just a moment" } }), "challenge");
  assert.equal(
    vm.runInNewContext(src, {
      ...env,
      window: {},
      document: { ...doc, querySelectorAll: (q) => (q.startsWith("mod-") ? [] : [slow, slow]) },
    }),
    "wait",
  );
});
