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
const temp = fs.mkdtempSync(path.join(os.tmpdir(), "deck-translation-test-"));
try {
  const file = path.join(temp, "translation.html"),
    code = require("./ui-script.cjs").uiScript("deck-translation.js", {
      external: ["bridge.js", "deck-locale.js", "deck-storage.js"],
    }),
    bridgeCode = require("./ui-script.cjs").uiScript("bridge.js");
  function setup() {
    window.testBridge = new EventTarget();
    window.messages = [];
    window.testBridge.postMessage = (p) => {
      window.messages.push(p);
    };
    Object.defineProperty(window, "chrome", { value: { webview: window.testBridge }, configurable: true });
  }
  function test() {
    const target = document.getElementById("sample"),
      panel = document.getElementById("comments"),
      checks = {};
    const get = (r, s) => r.querySelector(s),
      click = (r, s) => get(r, s).click();
    const reply = (p, blocks, error) =>
      testBridge.dispatchEvent(
        new MessageEvent("message", {
          data: { type: "reply", requestId: p.requestId, status: "ok", data: { language: p.language, blocks, error } },
        }),
      );
    const settled = () => new Promise((resolve) => setTimeout(resolve, 0));
    (async () => {
      DeckTranslation.setAppLanguage("ru-RU");
      const toolbar = DeckTranslation.mount(target, "test:desc");
      checks.appLanguage = get(toolbar, "select").value === "ru";
      checks.noAutomaticRequests = messages.length === 0;
      const body = get(target, ".cat-text"),
        before = body.innerHTML,
        link = get(body, "a"),
        picture = get(body, "img"),
        spoiler = get(body, "details"),
        code = get(body, "code");
      click(toolbar, ".nd-translation-start");
      const request = messages[0],
        wire = request.blocks.join(" ");
      checks.grouped = /<a i="0">Alpha<\/a>.*<a i="1">bravo<\/a>/.test(wire);
      checks.privateExcluded = !/example|private|hidden\.dll|AuthorOnly|NeverTranslate/.test(wire);
      const blocks = request.blocks.map(
        (b) =>
          "<pre>" +
          b
            .replace(/>Alpha</g, ">Альфа<")
            .replace(/>bravo</g, ">браво<")
            .replace(/>Spoiler</g, ">Спойлер<") +
          "</pre>",
      );
      reply(request, blocks);
      await settled();
      checks.safeRepaint =
        body.innerText.includes("Альфа") &&
        link.textContent === "браво" &&
        link.href.includes("private.example") &&
        picture === get(body, "img") &&
        spoiler === get(body, "details") &&
        code.textContent === "NeverTranslate";
      click(toolbar, ".nd-translation-toggle");
      checks.original = body.innerHTML === before;
      click(toolbar, ".nd-translation-toggle");
      checks.toggleUsesLocal = !messages[1] && body.innerText.includes("Альфа");
      const picker = get(toolbar, "select");
      picker.value = "es";
      picker.dispatchEvent(new Event("change"));
      checks.persistedLanguage = get(DeckTranslation.mount(panel, "test:posts:1"), "select").value === "es";
      checks.pickerRestoresOriginal = body.innerHTML === before;
      click(panel, ".nd-translation-start");
      const next = messages.at(-1),
        wire2 = next.blocks.join(" ");
      checks.postsOnly = wire2.includes("Comment text") && !wire2.includes("AuthorOnly");
      reply(
        next,
        next.blocks.map((b) => '<a i="0" onclick="alert(1)">unsafe</a>'),
      );
      await settled();
      const fallback = messages.at(-1);
      checks.fallbackRemovesIndexes = fallback !== next && fallback.blocks[0] === "Comment text";
      reply(
        fallback,
        fallback.blocks.map(() => '<span onmouseover="alert(1)">unsafe</span>'),
      );
      await settled();
      checks.invalidMarkupRejected = panel.innerText.includes("Comment text") && !panel.innerText.includes("unsafe");
      click(panel, ".nd-translation-start");
      const old = messages.at(-1);
      panel.replaceChildren(
        Object.assign(document.createElement("p"), { className: "cat-text", textContent: "New page" }),
      );
      DeckTranslation.mount(panel, "test:posts:2");
      reply(
        old,
        old.blocks.map((b) => b.replace("Comment text", "Old translation")),
      );
      await settled();
      checks.staleReplyIgnored = panel.innerText.includes("New page") && !panel.innerText.includes("Old translation");
      const orientation = document.createElement("section");
      orientation.innerHTML =
        '<div class="cat-text"><p>Start a new game <em>with only</em> <a href="https://example.com">the official add-on.</a></p></div>';
      document.body.append(orientation);
      const japanese = DeckTranslation.mount(orientation, "order", { targetLanguage: "ja" });
      click(japanese, ".nd-translation-start");
      reply(messages.at(-1), [
        '<pre><a i="2">公式アドオン</a><a i="1">のみを使用して</a><a i="0">新しいゲームを開始します</a>。</pre>',
      ]);
      await settled();
      checks.reorderedGoogleAnchors =
        orientation.querySelector("p").textContent.includes("新しいゲームを開始します。") &&
        orientation.querySelector("p > a").textContent === "公式アドオン";
      const wait = () => new Promise((resolve) => setTimeout(resolve, 200));
      const seq = messages.length;
      const box = orientation.querySelector(".nd-translation-check input");
      checks.autoOffByDefault = !box.checked;
      const preview = document.createElement("div");
      preview.innerHTML = '<p class="cat-text">An entirely different paragraph.</p>';
      document.body.append(preview);
      const previewBar = DeckTranslation.mount(preview, "auto-desc", { targetLanguage: "ru" });
      checks.autoDisclosure = previewBar
        .querySelector(".nd-translation-disclosure")
        .innerText.includes("Google Translate");
      await wait();
      checks.autoRemainsOff = messages.length === seq;
      const toggle = previewBar.querySelector(".nd-translation-check input");
      toggle.checked = true;
      toggle.dispatchEvent(new Event("change"));
      await wait();
      checks.autoSendsOpenTab =
        messages.length === seq + 1 && messages.at(-1).blocks[0].includes("different paragraph");
      const autoRequest = messages.at(-1);
      reply(autoRequest, ['<pre><a i="0">Новый абзац.</a></pre>']);
      await settled();
      checks.autoReplies =
        preview.querySelector(".cat-text").textContent === "Новый абзац." &&
        localStorage.getItem("nexusDeck.translation.auto") === "true";
      click(previewBar, ".nd-translation-toggle");
      preview.replaceChildren(
        Object.assign(document.createElement("p"), {
          className: "cat-text",
          textContent: "An entirely different paragraph.",
        }),
      );
      DeckTranslation.mount(preview, "auto-desc", { targetLanguage: "ru" });
      await wait();
      checks.autoHonorsOriginal =
        messages.length === seq + 1 &&
        preview.querySelector(".cat-text").textContent === "An entirely different paragraph.";
      const hidden = document.createElement("div");
      hidden.hidden = true;
      hidden.innerHTML = '<p class="cat-text">Hidden page should not leave.</p>';
      document.body.append(hidden);
      DeckTranslation.mount(hidden, "hidden", { targetLanguage: "ru" });
      await wait();
      checks.autoSkipsHidden = messages.length === seq + 1;
      const mirror = DeckTranslation.settings();
      document.body.append(mirror);
      const mirrorToggle = mirror.querySelector("input");
      checks.autoSettingMirrors = mirrorToggle.checked;
      mirrorToggle.checked = false;
      mirrorToggle.dispatchEvent(new Event("change"));
      checks.autoCanTurnOff =
        localStorage.getItem("nexusDeck.translation.auto") === "false" &&
        !preview.querySelector(".nd-translation-check input").checked;
      const long = document.createElement("section");
      long.innerHTML =
        '<div class="cat-text">' +
        Array.from({ length: 260 }, (_, i) => "<p>Independent line " + i + "</p>").join("") +
        "<p>Last paragraph marker.</p></div>";
      document.body.append(long);
      const longBar = DeckTranslation.mount(long, "long", { targetLanguage: "ru" });
      let pos = messages.length;
      click(longBar, ".nd-translation-start");
      for (let guard = 0; guard < 30 && get(longBar, ".nd-translation-start").disabled; guard++) {
        const work = messages[pos++];
        if (!work) break;
        reply(
          work,
          work.blocks.map((b) =>
            b.replace("Independent line", "Строка").replace("Last paragraph marker", "Последний абзац"),
          ),
        );
        await settled();
      }
      checks.pastPreviousLimit = long.querySelector(".cat-text").lastElementChild.textContent === "Последний абзац.";
      const sample = document.createElement("section");
      sample.innerHTML = '<div class="nd-body"><p>First <strong>comment</strong> here.</p><p>Second comment.</p></div>';
      document.body.append(sample);
      const sampleBar = DeckTranslation.mount(sample, "recovered-first", { targetLanguage: "ru" });
      click(sampleBar, ".nd-translation-start");
      const first = messages.at(-1);
      reply(first, ['<pre><a i="0">Lost indexes</a></pre>', '<pre><a i="0">Второй комментарий.</a></pre>']);
      await settled();
      const redo = messages.at(-1);
      reply(redo, ["<pre>Первый</pre>", "<pre>комментарий</pre>", "<pre>здесь.</pre>"]);
      await settled();
      checks.firstCommentRecovered =
        sample.querySelector("p").textContent === "Первый комментарий здесь." &&
        sample.querySelector("strong").textContent === "комментарий" &&
        sample.querySelectorAll("p")[1].textContent === "Второй комментарий.";
      document.getElementById("result").textContent = JSON.stringify(checks);
    })().catch((error) => {
      document.getElementById("result").textContent = JSON.stringify({ error: String(error) });
    });
  }
  const fixture =
    '<!doctype html><meta charset="utf-8"><html lang="ru"><body><pre id="result"></pre>' +
    '<div id="sample"><div class="cat-text"><p>Alpha <a href="https://private.example/?id=123">bravo</a> ' +
    ' visit https://private.example/download and author@private.example and hidden.dll <img alt="NeverTranslate"></p>' +
    "<details><summary>Spoiler</summary><p>secret words</p></details><code>NeverTranslate</code></div></div>" +
    '<div id="comments"><div class="nd-comment-head"><b class="nd-author">AuthorOnly</b></div><div class="nd-body"><p>Comment text</p></div></div>' +
    "<script>(" +
    setup.toString() +
    ")()</script><script>" +
    bridgeCode +
    "</script><script>" +
    code +
    "</script><script>(" +
    test.toString() +
    ")()</script>";
  fs.writeFileSync(file, fixture);
  const args = [
    "--headless=new",
    "--virtual-time-budget=15000",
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
  assert.equal(Object.keys(checks).length, 25);
  console.log(Object.keys(checks).join(", ") + ": passed");
} finally {
  try {
    fs.rmSync(temp, { recursive: true, force: true, maxRetries: 3 });
  } catch {}
}
