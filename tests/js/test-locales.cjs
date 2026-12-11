"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const code = ["bridge.js", "deck-locale.js", "deck-translation.js"]
  .map((x) => fs.readFileSync(path.join(__dirname, "..", "..", "ui", x), "utf8"))
  .join("\n");
const en = {
  "Interface language": "Interface language",
  "Translation language": "Translation language",
  "Example {0}": "Example {0}",
  "Pair {name}": "Pair {name}",
  Default: "Default",
};
const ru = { "Example {0}": "Пример {0}", Default: "По умолчанию" };
class Node {
  constructor(tag) {
    this.tagName = tag;
    this.children = [];
    this.attrs = new Map();
    this.events = {};
    this.textContent = "";
    this.value = "";
    this.isConnected = true;
  }
  append(...nodes) {
    this.children.push(...nodes);
  }
  addEventListener(name, fn) {
    this.events[name] = fn;
  }
  setAttribute(name, val) {
    this.attrs.set(name, val);
  }
  getAttribute(name) {
    return this.attrs.get(name) ?? null;
  }
  querySelectorAll(selector) {
    const checks = selector.match(/^\[(.+)\]$/);
    return this.children.flatMap((n) =>
      [(checks ? n.attrs.has(checks[1]) : n.tagName === selector) ? n : null, ...n.querySelectorAll(selector)].filter(
        Boolean,
      ),
    );
  }
}
function boot({
  windowsLanguage = "de-DE",
  manualLanguage = "",
  available = ["ru", "en", "de", "ar", "zh-TW", "pt-BR"],
  catalogs = { en, ru, de: { "Example {0}": "Beispiel {0}" } },
  storage = new Map(),
} = {}) {
  const doc = new Node("document");
  doc.documentElement = new Node("html");
  doc.append(doc.documentElement);
  doc.createElement = (t) => new Node(t);
  doc.createTextNode = (t) => Object.assign(new Node("#text"), { textContent: t });
  const button = new Node("button");
  button.textContent = "Default";
  button.setAttribute("data-i18n", "");
  doc.documentElement.append(button);
  const bridge = {
    postMessage(message) {
      bridge.message = message;
    },
    addEventListener() {},
    removeEventListener() {},
  };
  const localStorage = {
    getItem: (k) => storage.get(k) ?? null,
    setItem: (k, v) => storage.set(k, String(v)),
    removeItem: (k) => storage.delete(k),
  };
  const ctx = vm.createContext({
    document: doc,
    navigator: { language: "en-US" },
    localStorage,
    window: {
      __nexusDeckLocale: { windowsLanguage, manualLanguage, available, catalogs },
      chrome: { webview: bridge },
    },
    console,
  });
  vm.runInContext(code, ctx);
  return { doc, button, storage, bridge, eval: (source) => vm.runInContext(source, ctx) };
}
let state = boot();
assert.equal(state.eval("DeckLocale.language"), "de");
assert.equal(state.eval("t('Example {0}',7)"), "Beispiel 7");
assert.equal(state.eval("t('Pair {name}',{name:'Ada'})"), "Pair Ada");
assert.equal(state.button.textContent, "Default");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "de");
const appSelector = state.eval("DeckLocale.settings().querySelectorAll('select')[0]");
assert.equal(appSelector.value, "");
appSelector.value = "en";
appSelector.events.change();
assert.equal(state.bridge.message.action, "setInterfaceLocale");
assert.equal(state.bridge.message.value, "en");
state = boot({ windowsLanguage: "id-ID" });
assert.equal(state.eval("DeckLocale.language"), "en");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "id");
state = boot({ windowsLanguage: "de-DE", manualLanguage: "en" });
assert.equal(state.eval("DeckLocale.translationDefault()"), "en");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "en");
const target = state.eval("DeckTranslation.settings().querySelectorAll('select')[0]");
assert.equal(target.value, "");
target.value = "en";
target.events.change();
assert.equal(state.storage.get("nexusDeck.translation.target"), "en");
state = boot({ windowsLanguage: "de-DE", manualLanguage: "ar", storage: state.storage });
assert.equal(state.doc.documentElement.dir, "rtl");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "en");
const changed = state.eval("DeckTranslation.settings().querySelectorAll('select')[0]");
changed.value = "";
changed.events.change();
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "ar");
assert.equal(state.storage.has("nexusDeck.translation.target"), false);
state = boot({ windowsLanguage: "zh-Hant-HK", storage: new Map([["nexusDeck.translation.target", "es-ES"]]) });
assert.equal(state.eval("DeckLocale.language"), "zh-TW");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "es");
assert.equal(state.eval("DeckTranslation.normalizeTarget('zh-Hant-HK')"), "zh-TW");
state = boot({ windowsLanguage: "pt-PT", manualLanguage: "ru" });
assert.equal(state.eval("t('Example {0}',7)"), "Пример 7");
assert.equal(state.eval("DeckTranslation.normalizeTarget('pt-BR')"), "pt");
assert.equal(state.eval("DeckTranslation.normalizeTarget('cs-CZ')"), "cs");
assert.equal(state.eval("DeckTranslation.normalizeTarget('nl-BE')"), "nl");
state = boot({ windowsLanguage: "ja-JP", available: [], catalogs: {} });
assert.equal(state.eval("DeckLocale.language"), "en");
assert.equal(state.eval("DeckTranslation.targetLanguage()"), "ja");
console.log("Locale preference, fallback, RTL, settings, and translator integration checks passed");
