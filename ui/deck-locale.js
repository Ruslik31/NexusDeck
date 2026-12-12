"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckLocale: [() => DeckLocale],
  t: [() => t],
});

export const DeckLocale = (() => {
  const autonyms = Object.freeze({
    ru: "Русский",
    en: "English",
    uk: "Українська",
    de: "Deutsch",
    fr: "Français",
    es: "Español",
    it: "Italiano",
    "pt-BR": "Português (Brasil)",
    pl: "Polski",
    tr: "Türkçe",
    cs: "Čeština",
    nl: "Nederlands",
    ja: "日本語",
    ko: "한국어",
    "zh-CN": "简体中文",
    "zh-TW": "繁體中文",
    ar: "العربية",
    vi: "Tiếng Việt",
  });
  const own = (object, key) => Object.prototype.hasOwnProperty.call(object || {}, key);
  const config = typeof window === "object" ? window.__nexusDeckLocale || {} : {};
  const packs = config.catalogs || {};
  const available = Object.keys(autonyms).filter(
    (code) => code === "en" || (config.available || Object.keys(packs)).includes(code),
  );
  const fallback = "en";
  function normalize(raw) {
    const parts = String(raw || "")
      .trim()
      .replaceAll("_", "-")
      .toLowerCase()
      .split("-");
    return parts[0] === "zh"
      ? parts.includes("hant") || parts.some((x) => ["tw", "hk", "mo"].includes(x))
        ? "zh-TW"
        : "zh-CN"
      : parts[0] === "pt"
        ? "pt-BR"
        : parts[0];
  }
  const windowsLanguage = String(config.windowsLanguage || navigator.language || "en");
  const manualLanguage = available.includes(config.manualLanguage) ? config.manualLanguage : "";
  const auto = normalize(windowsLanguage);
  const language = available.includes(config.language)
    ? config.language
    : manualLanguage || (available.includes(auto) ? auto : fallback);
  const translate = (source, ...args) => {
    const raw = String(source ?? "");
    const lookup = (locale) =>
      own(packs[locale], raw) && typeof packs[locale][raw] === "string" ? packs[locale][raw] : null;
    const message = lookup(language) ?? lookup("en") ?? raw;
    const values =
      args.length === 1 && args[0] && typeof args[0] === "object" && !Array.isArray(args[0]) ? args[0] : args;
    return message.replace(/\{([a-zA-Z0-9_]+)\}/g, (token, key) =>
      own(values, key) ? String(values[key] ?? "") : token,
    );
  };
  const translationDefault = () => manualLanguage || windowsLanguage;
  function applyStatic(root = document) {
    for (const node of root.querySelectorAll("[data-i18n]")) {
      const source = node.getAttribute("data-i18n") || node.textContent;
      if (!node.getAttribute("data-i18n")) node.setAttribute("data-i18n", source);
      node.textContent = translate(source).replaceAll("&nbsp;", "\u00a0");
    }
    for (const attr of ["placeholder", "title", "aria-label", "alt", "value"]) {
      for (const node of root.querySelectorAll("[data-i18n-" + attr + "]")) {
        const name = "data-i18n-" + attr,
          source = node.getAttribute(name) || node.getAttribute(attr) || "";
        if (!node.getAttribute(name)) node.setAttribute(name, source);
        node.setAttribute(attr, translate(source));
      }
    }
  }
  function settings() {
    const wrapper = document.createElement("div"),
      label = document.createElement("label"),
      select = document.createElement("select");
    const title = document.createElement("span"),
      status = document.createElement("p");
    wrapper.className = "interface-language-setting";
    label.className = "nd-translation-language";
    title.textContent = translate("Interface language");
    select.id = "interface-language";
    select.className = "nd-translation-picker";
    status.className = "note";
    status.setAttribute("role", "status");
    const option = (value, text) => {
      const o = document.createElement("option");
      o.value = value;
      o.textContent = text;
      select.append(o);
    };
    option("", translate("Follow Windows ({0})", autonyms[available.includes(auto) ? auto : fallback]));
    for (const code of available) option(code, autonyms[code]);
    select.value = manualLanguage;
    label.append(title, select);
    wrapper.append(label, status);
    select.addEventListener("change", () => {
      if (!window.chrome?.webview) {
        select.value = manualLanguage;
        return;
      }
      select.disabled = true;
      status.textContent = translate("Changing the interface language…");
      window.chrome.webview.postMessage({ action: "setInterfaceLocale", value: select.value });
    });
    // "state" arrives often, so a closed settings panel drops its handler soon.
    const stop = DeckBridge.on(["localeError", "state"], (d) => {
      if (!wrapper.isConnected) {
        stop();
        return;
      }
      if (d.type !== "localeError") return;
      select.disabled = false;
      select.value = manualLanguage;
      status.textContent = translate("Couldn't save the interface language.");
    });
    return wrapper;
  }
  document.documentElement.lang = language;
  document.documentElement.dir = language === "ar" ? "rtl" : "ltr";
  applyStatic();
  return Object.freeze({
    language,
    windowsLanguage,
    manualLanguage,
    available: Object.freeze(available),
    normalize,
    translationDefault,
    t: translate,
    settings,
    applyStatic,
  });
})();
export const t = DeckLocale.t;
// Classic scripts, the host and QA still reach it through the global object.
