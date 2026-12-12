"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { spawnSync } = require("node:child_process");
const { pathToFileURL } = require("node:url");
const exe = [
  process.env.NEXUS_CHROMIUM,
  process.env["ProgramFiles(x86)"] &&
    path.join(process.env["ProgramFiles(x86)"], "Microsoft/Edge/Application/msedge.exe"),
  process.env.ProgramFiles && path.join(process.env.ProgramFiles, "Google/Chrome/Application/chrome.exe"),
  "/usr/bin/chromium",
  "/usr/bin/google-chrome",
].find((p) => p && fs.existsSync(p));
if (!exe) throw Error("Set NEXUS_CHROMIUM to a Chromium browser executable.");
const temp = fs.mkdtempSync(path.join(os.tmpdir(), "deck-link-test-"));
try {
  const file = path.join(temp, "links.html"),
    code = require("./ui-script.cjs").uiScript("deck-links.js", {
      external: [
        "bridge.js",
        "deck-locale.js",
        "deck-dom.js",
        "deck.js",
        "catalog.js",
        "catalog-mod.js",
        "collections.js",
      ],
    });
  function setup() {
    window.testBridge = new EventTarget();
    window.log = [];
    window.t = (source) => source;
    Object.defineProperty(window, "chrome", { value: { webview: window.testBridge }, configurable: true });
    window.$ = (id) => document.getElementById(id);
    window.el = (tag, cls, label) => {
      const n = document.createElement(tag);
      n.className = cls || "";
      if (label) n.textContent = label;
      return n;
    };
    window.btn = (label, cls, onClick) => {
      const n = el("button", cls, label);
      n.type = "button";
      n.onclick = onClick;
      return n;
    };
    window.notice = (message) => log.push(["notice", message]);
    window.send = (action, url) => log.push([action, url]);
    window.catSend = (action, data) => log.push([action, data]);
    window.DeckBridge = {
      request: (action, data) => new Promise((resolve) => log.push([action, data, resolve])),
      on: (type, fn) => testBridge.addEventListener("message", (e) => e.data?.type === type && fn(e.data)),
    };
    // Collection links are covered by the native collections QA; here no URL is a collection.
    window.DeckCollections = { collectionLink: () => null, openLink() {} };
    window.showCatalogDetails = (card, tab) => {
      log.push(["showMod", card.mod.modId, tab]);
    };
    window.modal = (children) => {
      $("modal").replaceChildren(...children);
      if (!$("dialog").open) $("dialog").showModal();
    };
  }
  async function test() {
    const settle = async (reply) => {
      reply();
      for (let i = 0; i < 4; i++) await Promise.resolve();
    };
    const url = "https://www.nexusmods.com/skyrimspecialedition/mods/189092",
      get = (selector) => document.querySelector(selector);
    const c = {};
    c.exactMod =
      deckLinkRoutes.route(new URL(url + "?tab=files")) === "files" &&
      deckLinkRoutes.route(new URL(url + "#requirements")) === "req";
    c.trackingAndGamesAlias =
      deckLinkRoutes.route(
        new URL(
          "https://www.nexusmods.com/games/skyrimspecialedition/mods/189092?utm_source=abc&tab=files&source_placement=modpage",
        ),
      ) === "files" && !deckLinkRoutes.route(new URL(url + "?utm_source=abc&tab=files&file_id=1234"));
    c.exactLogs = deckLinkRoutes.route(new URL(url + "?tab=logs")) === "activity";
    c.outsideOrMalformed = [
      "https://www.nexusmods.com.example/not",
      "https://nexusmods.com:444/foo/mods/13",
      "http://nexusmods.com/foo/mods/13",
      url + "?tab=forum&thread=1234",
      url + "?file_id=1234",
      url + "?tab=posts#comment-1234",
      url + "?tab=files&tab=description",
    ].every((x) => !deckLinkRoutes.route(new URL(x)));
    c.invalidUrls = [
      "javascript:x",
      "file:///c:/foo",
      "https://nexusmods.com@evil.example/",
      "https://127.0.0.1/",
      "https://api.localhost/",
      "https://deck.local/",
    ].every((x) => !deckLinkRoutes.valid(x));
    offerDeckLink(url + "?tab=files");
    c.noAutomaticOpens = log.length === 0 && get(".deck-link-actions").children.length === 3;
    get(".deck-link-actions button").click();
    c.internalResolutionOnly =
      log.length === 1 && log[0][0] === "resolveDeckLink" && log[0][1].url.endsWith("tab=files");
    await settle(() => log[0][2]({ status: "ok", data: { card: { mod: { modId: 189092 } }, tab: "files" } }));
    c.onExactResolvedTab = log.at(-1).join() === ["showMod", 189092, "files"].join();
    offerDeckLink("https://example.com/public");
    c.offsiteBrowserOnly = get(".deck-link-actions").children.length === 2;
    get(".deck-link-actions button").click();
    c.externalExplicit = log.at(-1).join() === ["openDescriptionLink", "https://example.com/public"].join();
    $("dialog").showModal();
    $("modal").append(el("div", "mod-sheet", "Previous mod"));
    offerDeckLink(url);
    const close = get(".deck-link-actions button:last-child");
    close.click();
    c.cancellationPreservesMod =
      $("dialog").open && get(".mod-sheet").textContent === "Previous mod" && !get(".deck-link-panel");
    testBridge.dispatchEvent(new MessageEvent("message", { data: { type: "deckLinkOffer", url } }));
    c.hostOffer = !!get(".deck-link-panel") && log.at(-1)[0] === "openDescriptionLink";
    dismissDeckLink(false);
    const dependency = el("dialog", "nd-dep-dialog"),
      inside = el("button", "", "Dependency");
    document.body.append(dependency);
    dependency.append(inside);
    dependency.showModal();
    inside.focus();
    offerDeckLink(url, inside);
    c.dependencyTopLayer = !!dependency.querySelector(".deck-link-panel");
    dependency.querySelector(".deck-link-actions button:last-child").click();
    c.cancelPreservesDependencies = dependency.open && !dependency.querySelector(".deck-link-panel");
    offerDeckLink(url, inside);
    dependency.querySelector(".deck-link-actions button").click();
    await settle(() => log.at(-1)[2]({ status: "ok", data: { card: { mod: { modId: 189092 } }, tab: "desc" } }));
    c.internalClosesOnlyDependency = !dependency.open && $("dialog").open && log.at(-1)[0] === "showMod";
    $("result").textContent = JSON.stringify(c);
  }
  const fixture =
    '<!doctype html><meta charset="utf-8"><dialog id="dialog"><div id="modal"></div></dialog><pre id="result"></pre>' +
    "<script>(" +
    setup.toString() +
    ")()</script><script>" +
    code +
    "</script><script>(" +
    test.toString() +
    ")()</script>";
  fs.writeFileSync(file, fixture);
  const args = [
    "--headless=new",
    "--disable-gpu",
    "--disable-background-networking",
    "--no-first-run",
    "--no-default-browser-check",
    "--user-data-dir=" + path.join(temp, "profile"),
    "--dump-dom",
    pathToFileURL(file).href,
  ];
  if (process.getuid?.() === 0) args.unshift("--no-sandbox");
  const result = spawnSync(exe, args, {
    encoding: "utf8",
    timeout: 30000,
    windowsHide: true,
    maxBuffer: 4 * 1024 * 1024,
  });
  if (result.error) throw result.error;
  const marker = result.stdout.match(/<pre id="result">([^<]+)<\/pre>/);
  assert.ok(marker, result.stderr || "Chromium did not return results.");
  const checks = JSON.parse(marker[1]);
  for (const [name, passed] of Object.entries(checks)) assert.equal(passed, true, name);
  assert.equal(Object.keys(checks).length, 15);
  console.log(Object.keys(checks).join(", ") + ": passed");
} finally {
  try {
    fs.rmSync(temp, { recursive: true, force: true, maxRetries: 3 });
  } catch {}
}
