"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const source = fs.readFileSync(path.join(__dirname, "..", "..", "ui", "bridge.js"), "utf8");

function boot(extra = {}) {
  const sent = [];
  let listener = null;
  const host = {
    postMessage: (message) => sent.push(message),
    addEventListener: (type, fn) => {
      if (type === "message") listener = fn;
    },
  };
  const bridge = vm.runInNewContext(source + "\nDeckBridge", { window: { chrome: { webview: host }, ...extra }, Date });
  const reply = (data) => listener({ data });
  return { bridge, sent, reply };
}

test("send posts the action and its data; data cannot override the action", () => {
  const { bridge, sent } = boot();
  bridge.send("star", { value: "1", action: "other" });
  assert.deepEqual(JSON.parse(JSON.stringify(sent)), [{ value: "1", action: "star" }]);
});

test("request resolves once with the host reply and ignores a second reply", async () => {
  const { bridge, sent, reply } = boot();
  const promise = bridge.request("loadNexusSection", { tab: "docs" });
  const { requestId } = sent[0];
  assert.match(requestId, /^[A-Za-z0-9_-]{1,64}$/);
  assert.equal(sent[0].action, "loadNexusSection");
  reply({ type: "reply", requestId, status: "ok", data: { state: "ok" } });
  reply({ type: "reply", requestId, status: "failed", data: { state: "unavailable" } });
  assert.deepEqual(JSON.parse(JSON.stringify(await promise)), { status: "ok", data: { state: "ok" } });
});

test("abort settles locally at once, tells the host, and drops the late reply", async () => {
  const { bridge, sent, reply } = boot();
  const abort = new AbortController();
  const promise = bridge.request("modRelations", { kind: "dependents" }, { signal: abort.signal });
  const { requestId } = sent[0];
  abort.abort();
  const result = await promise;
  assert.equal(result.status, "cancelled");
  assert.equal(result.local, true);
  assert.deepEqual(JSON.parse(JSON.stringify(sent[1])), { value: requestId, action: "cancelRequest" });
  reply({ type: "reply", requestId, status: "cancelled", data: { state: "unavailable" } });
  assert.equal(sent.length, 2);
});

test("a host cancel for a request the UI still waits for is delivered, so the UI can stop waiting", async () => {
  const { bridge, sent, reply } = boot();
  const promise = bridge.request("modRelations", {});
  reply({ type: "reply", requestId: sent[0].requestId, status: "cancelled", data: { state: "unavailable" } });
  assert.deepEqual(JSON.parse(JSON.stringify(await promise)), { status: "cancelled", data: { state: "unavailable" } });
});

test("an already aborted signal does not send the request", async () => {
  const { bridge, sent } = boot();
  const abort = new AbortController();
  abort.abort();
  assert.equal((await bridge.request("modRelations", {}, { signal: abort.signal })).local, true);
  assert.equal(sent.length, 0);
});

test("replies for other ids and other message types are ignored", async () => {
  const { bridge, sent, reply } = boot();
  const promise = bridge.request("loadNexusSection", {});
  reply({ type: "state", requestId: sent[0].requestId });
  reply({ type: "reply", requestId: "someone-else", status: "ok" });
  reply({ type: "reply", requestId: sent[0].requestId, status: "ok", data: 1 });
  assert.equal((await promise).data, 1);
});

test("push handlers run in the order they were added, for each of their types", () => {
  const { bridge, reply } = boot();
  const seen = [];
  bridge.on("state", (d) => seen.push("first:" + d.n));
  bridge.on(["state", "notice"], (d) => seen.push("second:" + d.type));
  reply({ type: "state", n: 1 });
  reply({ type: "notice" });
  reply({ type: "unknown" });
  assert.deepEqual(seen, ["first:1", "second:state", "second:notice"]);
});

test("a throwing push handler is reported and the next one still runs", () => {
  const reported = [];
  const { bridge, reply } = boot({ reportError: (error) => reported.push(error.message) });
  const seen = [];
  bridge.on("state", () => {
    throw new Error("broken");
  });
  bridge.on("state", () => seen.push("ran"));
  reply({ type: "state" });
  assert.deepEqual(seen, ["ran"]);
  assert.deepEqual(reported, ["broken"]);
});

test("on returns a function that removes the handler from all its types", () => {
  const { bridge, reply } = boot();
  const seen = [];
  const off = bridge.on(["a", "b"], (d) => seen.push(d.type));
  reply({ type: "a" });
  off();
  reply({ type: "a" });
  reply({ type: "b" });
  assert.deepEqual(seen, ["a"]);
});

test("replies never reach push handlers", async () => {
  const { bridge, sent, reply } = boot();
  const seen = [];
  bridge.on("reply", () => seen.push("push"));
  const promise = bridge.request("x");
  reply({ type: "reply", requestId: sent[0].requestId, status: "ok", data: 1 });
  await promise;
  reply({ type: "reply" });
  assert.deepEqual(seen, []);
});
