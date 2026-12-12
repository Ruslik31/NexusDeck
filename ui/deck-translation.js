"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { DeckLocale } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckTranslation: [() => DeckTranslation],
});

export const DeckTranslation = (() => {
  const prefs = typeof DeckDiskStorage === "undefined" ? localStorage : DeckDiskStorage.preferences;
  const t = (source, ...args) =>
    typeof DeckLocale === "undefined"
      ? source.replace(/\{(\d+)\}/g, (token, index) => args[index] ?? token)
      : DeckLocale.t(source, ...args);
  const languages = Object.freeze({
    ru: "Русский",
    en: "English",
    de: "Deutsch",
    fr: "Français",
    es: "Español",
    it: "Italiano",
    pt: "Português",
    pl: "Polski",
    uk: "Українська",
    tr: "Türkçe",
    cs: "Čeština",
    nl: "Nederlands",
    ja: "日本語",
    ko: "한국어",
    "zh-CN": "简体中文",
    "zh-TW": "繁體中文",
    ar: "العربية",
    vi: "Tiếng Việt",
    id: "Bahasa Indonesia",
  });
  function targetName(code) {
    const locale = typeof DeckLocale === "undefined" ? document.documentElement.lang : DeckLocale.language;
    try {
      return (
        new Intl.DisplayNames(locale || "en", { type: "language" }).of(
          code === "zh-CN" ? "zh-Hans" : code === "zh-TW" ? "zh-Hant" : code,
        ) || languages[code]
      );
    } catch {
      return languages[code] || code;
    }
  }
  const own = (code) => Object.prototype.hasOwnProperty.call(languages, code);
  const normalize = (code) => {
    const raw = String(code || "")
      .trim()
      .replace("_", "-");
    if (own(raw)) return raw;
    const parts = raw.toLowerCase().split("-"),
      base = parts[0];
    return base === "zh"
      ? parts.includes("hant") || parts.some((x) => ["tw", "hk", "mo"].includes(x))
        ? "zh-TW"
        : "zh-CN"
      : own(base)
        ? base
        : "";
  };
  const preference = "nexusDeck.translation.target",
    autoPreference = "nexusDeck.translation.auto";
  let appLanguage = "",
    autoSerial = 0,
    active = null;
  const mounts = new WeakMap(),
    transfers = new Map(),
    originalScopes = new Set(),
    mirrors = new Set();
  const fallback = () => {
    if (typeof DeckLocale !== "undefined")
      return normalize(DeckLocale.translationDefault()) || normalize(DeckLocale.language) || "en";
    return normalize(appLanguage) || normalize(document.documentElement.lang) || normalize(navigator.language) || "en";
  };
  let explicitTarget = "";
  try {
    explicitTarget = normalize(prefs.getItem(preference));
  } catch {}
  const getTarget = () => explicitTarget || fallback();
  function setTarget(value) {
    explicitTarget = normalize(value);
    try {
      if (explicitTarget) prefs.setItem(preference, explicitTarget);
      else prefs.removeItem(preference);
    } catch {}
  }
  let automatic = false;
  try {
    automatic = prefs.getItem(autoPreference) === "true";
  } catch {}
  const consent = t(
    "When enabled, the open description and current posts page are automatically sent to Google Translate.",
  );
  function setAutomatic(value) {
    automatic = !!value;
    try {
      prefs.setItem(autoPreference, String(automatic));
    } catch {}
    for (const input of mirrors) {
      if (!input.isConnected) {
        mirrors.delete(input);
        continue;
      }
      input.checked = automatic;
    }
    if (automatic && active) queueAuto(active);
  }
  const blocked =
    "script,style,pre,code,kbd,samp,video,audio,iframe,img,textarea,input,select,option,button:not(.nd-entry-button),.nd-translation,.nd-author,.nd-editor,.edit-link,.nd-comment-head,.nd-section-bar,.nd-pager,.nd-group-title,.nd-entry small,.nd-stat,.nd-log-event small,time,.mod-status,.mod-file,.nd-emoticon";
  const paragraph =
    "p,li,th,td,summary,blockquote,h1,h2,h3,h4,h5,h6,dt,dd,.nd-entry-button,.nd-entry strong,.nd-log-event b";
  const textAreas = ".cat-text,.mod-summary,.nd-body,.nd-entry-button,.nd-entry strong,.nd-log-event b";
  const esc = (value) => value.replace(/[&<>]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;" })[c]);
  // Leave URLs (including signed asset URLs), email addresses and Windows/Unix paths in place locally.
  const privateToken =
    /(?:\b(?:[a-z][a-z0-9+.-]*:\/\/|www\.)[^\s<>"']+|\b[\p{L}\d._%+-]+@[\p{L}\d.-]+\.[\p{L}]{2,}\b|\b[A-Z]:\\[^\s<>"']+|(?:^|[\s(])\/(?:[^\s<>"'/]+\/)+[^\s<>"']*|\b[\p{L}\d_+.-]+\.(?:dll|exe|ini|json|yaml|toml|xml|esp|esl|esm|bsa|ba2|pak|zip|7z|rar|png|jpe?g|gif|webp|mp4|webm)\b)/giu;
  const MAX_NODES = 18000,
    MAX_CHARS = 220000,
    MAX_BLOCK = 880,
    MAX_BLOCKS = 1200;
  const MAX_BATCH = 22,
    MAX_BATCH_CHARS = 9500;
  function parts(value) {
    const result = [];
    let cursor = 0;
    function natural(bit) {
      const left = bit.match(/^\s*/)?.[0] || "",
        tail = bit.slice(left.length),
        right = tail.match(/\s*$/)?.[0] || "";
      const core = tail.slice(0, tail.length - right.length);
      if (left) result.push({ value: left });
      if (core) {
        if (!/\p{L}/u.test(core)) result.push({ value: core });
        else {
          // Chunk only unusually long segments, preferably on a space.
          let rest = core;
          while (esc(rest.slice(0, 401)).length > 440 || rest.length > 400) {
            let end = Math.min(400, rest.length);
            while (end > 1 && esc(rest.slice(0, end)).length > 440) end = Math.floor(end * 0.8);
            if (/[\uD800-\uDBFF]$/.test(rest.slice(0, end))) end--;
            const cut = rest.lastIndexOf(" ", end);
            const pos = cut > Math.min(150, Math.floor(end * 0.5)) ? cut : Math.max(1, end);
            result.push({ value: rest.slice(0, pos), translate: true });
            rest = rest.slice(pos);
            const gap = rest.match(/^\s+/)?.[0];
            if (gap) {
              result.push({ value: gap });
              rest = rest.slice(gap.length);
            }
          }
          if (rest) result.push({ value: rest, translate: true });
        }
      }
      if (right) result.push({ value: right });
    }
    for (const match of value.matchAll(privateToken)) {
      natural(value.slice(cursor, match.index));
      result.push({ value: match[0] });
      cursor = match.index + match[0].length;
    }
    natural(value.slice(cursor));
    return result;
  }
  function collect(container) {
    const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT),
      blocks = [],
      items = [];
    let node,
      last = null,
      block = null,
      total = 0,
      truncated = false,
      count = 0;
    const add = (part, key) => {
      const escaped = esc(part.value),
        wrap = escaped.length + 23;
      if (last !== key || !block || block.size + wrap > MAX_BLOCK || block.parts.length >= 20) {
        if (blocks.length >= MAX_BLOCKS) {
          truncated = true;
          return;
        }
        block = { parts: [], id: blocks.length, size: 0 };
        blocks.push(block);
        last = key;
      }
      if (total + wrap > MAX_CHARS) {
        truncated = true;
        return;
      }
      block.parts.push(part);
      block.size += wrap;
      total += wrap;
      part.queued = true;
    };
    while ((node = walker.nextNode())) {
      if (++count > MAX_NODES || truncated) {
        truncated = true;
        break;
      }
      const owner = node.parentElement,
        text = node.data;
      if (!owner || owner.closest(blocked) || !owner.closest(textAreas) || !/\p{L}/u.test(text)) continue;
      if (owner.closest("a.nd-description-video,a.nd-description-image-link")) continue;
      const segments = parts(text);
      if (!segments.some((p) => p.translate)) continue;
      const key = owner.closest(paragraph) || owner;
      for (const segment of segments) if (segment.translate) add(segment, key);
      items.push({ node, text, segments });
    }
    for (const b of blocks) b.html = b.parts.map((p, i) => '<a i="' + i + '">' + esc(p.value) + "</a>").join(" ");
    return { blocks: blocks.filter((b) => b.parts.length), items, truncated };
  }
  function readResult(markup, count) {
    if (typeof markup !== "string" || markup.length > 24000 || count < 1) return null;
    const tmp = document.createElement("template");
    tmp.innerHTML = markup;
    const outer = tmp.content,
      wrapper = outer.firstElementChild;
    const root =
      wrapper?.localName === "pre" &&
      !wrapper.attributes.length &&
      Array.from(outer.childNodes).every(
        (n) => n === wrapper || (n.nodeType === 3 && !(/** @type {Text} */ (n).data.trim())),
      )
        ? wrapper
        : outer;
    const values = Array(count);
    let elements = 0,
      previous = -1,
      prefix = "";
    if (
      count === 1 &&
      !root.children.length &&
      Array.from(root.childNodes).every((n) => n.nodeType === 3) &&
      root.textContent.trim()
    )
      return [root.textContent.trim().slice(0, 8000)];
    for (const node of /** @type {NodeListOf<Element & Text>} */ (root.childNodes)) {
      if (node.nodeType === 3) {
        const trailing = node.data.trim();
        if (!trailing) continue;
        // Google occasionally emits closing punctuation outside an indexed span.
        // Accept only Unicode punctuation, never stray prose, tags, or controls.
        if (!/^[\p{P}\p{Zs}]{1,24}$/u.test(trailing)) return null;
        if (previous < 0) prefix += trailing;
        else values[previous] += trailing;
        continue;
      }
      if (node.nodeType !== 1 || node.localName !== "a" || node.attributes.length !== 1 || node.children.length)
        return null;
      const label = node.getAttribute("i");
      if (!/^\d{1,2}$/.test(label || "")) return null;
      const idx = Number(label);
      if (idx >= count || values[idx] !== undefined || !node.textContent.trim()) return null;
      values[idx] = prefix + node.textContent.trim().slice(0, 8000);
      prefix = "";
      previous = idx;
      elements++;
    }
    return elements === count ? values : null;
  }
  // Resolves with the translated blocks. Rejects with the host's message, or with "transport" (no host or
  // cancelled) or "provider" (a reply that does not fit the request), which the toolbar words itself.
  async function translate(blocks, language) {
    if (!window.chrome?.webview) throw Error("transport");
    const reply = await DeckBridge.request("translateBlocks", { language, blocks });
    const data = reply.data || {};
    if (typeof data.error === "string" && data.error) throw Error(data.error);
    if (reply.status !== "ok") throw Error("transport");
    if (data.language !== language || !Array.isArray(data.blocks) || data.blocks.length !== blocks.length)
      throw Error("provider");
    return data.blocks;
  }
  const elt = (tag, className, text) => {
    const el = document.createElement(tag);
    if (className) el.className = className;
    if (text !== undefined) el.textContent = text;
    return el;
  };
  function mainButton(label, className) {
    const b = elt("button", className, label);
    b.type = "button";
    return b;
  }
  function autoControl() {
    const box = elt("div", "nd-translation-auto"),
      label = elt("label", "nd-translation-check"),
      input = elt("input", ""),
      caption = elt("small", "nd-translation-disclosure", consent);
    input.type = "checkbox";
    input.checked = automatic;
    caption.id = "nd-auto-explanation-" + ++autoSerial;
    input.setAttribute("aria-describedby", caption.id);
    label.append(input, document.createTextNode(" " + t("Auto-translate")));
    box.append(label, caption);
    for (const old of mirrors) if (!old.isConnected) mirrors.delete(old);
    mirrors.add(input);
    input.addEventListener("change", () => setAutomatic(input.checked));
    return box;
  }
  function targetOptions(select) {
    for (const code of Object.keys(languages)) {
      const option = elt("option", "", targetName(code));
      option.value = code;
      select.append(option);
    }
  }
  function translationSettings() {
    const section = elt("div", "translation-settings"),
      label = elt("label", "nd-translation-language", t("Translation language"));
    const select = elt("select", "nd-translation-picker"),
      follow = elt("option", "", t("Automatic ({0})", targetName(fallback())));
    follow.value = "";
    select.id = "translation-target";
    select.append(follow);
    targetOptions(select);
    select.value = explicitTarget;
    select.addEventListener("change", () => setTarget(select.value));
    label.append(select);
    section.append(label, autoControl());
    return section;
  }
  function visible(state) {
    return (
      current(state) &&
      !state.container.closest("[hidden],dialog:not([open])") &&
      !!state.bar.getClientRects().length &&
      document.visibilityState !== "hidden"
    );
  }
  function queueAuto(state) {
    clearTimeout(state.autoTimer);
    if (!automatic || originalScopes.has(state.scope)) return;
    // Mount callers replace content synchronously; wait for its layout before checking visibility.
    state.autoTimer = setTimeout(() => {
      if (automatic && active === state && visible(state) && !originalScopes.has(state.scope) && !state.showing)
        void perform(state, true);
    }, 140);
  }
  document.addEventListener("visibilitychange", () => {
    if (active && document.visibilityState === "visible") queueAuto(active);
  });
  function reuse(blocks, language, isAuto) {
    const key = language + "\n" + JSON.stringify(blocks);
    const old = transfers.get(key),
      now = Date.now();
    if (old && (!old.until || (old.until > now && (isAuto || !old.failed)))) return old.promise;
    if (transfers.size >= 90) {
      const disposable = Array.from(transfers).find(([, v]) => v.until);
      if (disposable) transfers.delete(disposable[0]);
    }
    const slot = { until: 0, failed: false };
    slot.promise = translate(blocks, language).then(
      (value) => {
        slot.until = Date.now() + 5 * 60 * 1000;
        return value;
      },
      (error) => {
        slot.failed = true;
        slot.until = Date.now() + 24 * 1000;
        throw error;
      },
    );
    transfers.set(key, slot);
    return slot.promise;
  }
  /** @param {HTMLElement} container @param {string} scope @param {{targetLanguage?: string}} [options] */
  function mount(container, scope, { targetLanguage } = {}) {
    const previous = mounts.get(container);
    if (previous?.scope === scope && previous.bar.parentElement === container) {
      active = previous;
      queueAuto(previous);
      return previous.bar;
    }
    if (previous) {
      previous.cancelled = true;
      clearTimeout(previous.autoTimer);
      if (previous.showing) restore(previous);
      previous.bar.remove();
    }
    const bar = elt("div", "nd-translation"),
      controls = elt("div", "nd-translation-controls"),
      icon = elt("span", "nd-translation-icon", "文");
    icon.setAttribute("aria-hidden", "true");
    const label = elt("label", "nd-translation-language", t("Translate to"));
    const picker = elt("select", "nd-translation-picker");
    targetOptions(picker);
    picker.value = normalize(targetLanguage) || getTarget();
    label.append(picker);
    const primary = mainButton(t("Translate"), "secondary nd-translation-start");
    const toggle = mainButton(t("Original"), "secondary nd-translation-toggle");
    toggle.hidden = true;
    const note = elt(
      "span",
      "nd-translation-note",
      automatic
        ? t("Translation provided by Google Translate.")
        : t("The text is sent to Google Translate when you click Translate."),
    );
    note.setAttribute("role", "status");
    note.setAttribute("aria-live", "polite");
    controls.append(icon, label, primary, toggle);
    bar.append(controls, note, autoControl());
    container.prepend(bar);
    const state = {
      bar,
      scope,
      container,
      note,
      primary,
      toggle,
      picker,
      showing: false,
      items: null,
      busy: false,
      cancelled: false,
    };
    mounts.set(container, state);
    active = state;
    picker.addEventListener("change", () => {
      setTarget(picker.value);
      restore(state);
      state.items = null;
      state.toggle.hidden = true;
      note.textContent = automatic
        ? t("Translation provided by Google Translate.")
        : t("The text is sent to Google Translate when you click Translate.");
      queueAuto(state);
    });
    toggle.addEventListener("click", () => {
      if (!state.items || state.busy) return;
      if (state.showing) {
        if (originalScopes.size >= 100 && !originalScopes.has(state.scope))
          originalScopes.delete(originalScopes.values().next().value);
        originalScopes.add(state.scope);
        restore(state);
      } else {
        originalScopes.delete(state.scope);
        apply(state);
      }
    });
    primary.addEventListener("click", () => {
      originalScopes.delete(state.scope);
      void perform(state, false);
    });
    queueAuto(state);
    return bar;
  }
  function current(state) {
    return (
      !state.cancelled &&
      state.bar.isConnected &&
      state.bar.parentElement === state.container &&
      mounts.get(state.container) === state
    );
  }
  function apply(state) {
    if (!state.items || !current(state)) return;
    for (const item of state.items) {
      if (!state.container.contains(item.node) || item.node.data !== item.text) continue;
      const updated = [];
      for (const segment of item.segments) {
        if (
          segment.result &&
          /^[,.\u3001\u3002]/u.test(segment.result) &&
          updated.length &&
          /^\s+$/u.test(updated.at(-1))
        )
          updated.pop();
        updated.push(segment.result ?? segment.value);
      }
      item.applied = updated.join("");
      item.node.data = item.applied;
    }
    state.showing = true;
    state.toggle.textContent = t("Original");
  }
  function restore(state) {
    for (const item of state.items || [])
      if (item.applied !== undefined && item.node.data === item.applied) item.node.data = item.text;
    state.showing = false;
    state.toggle.textContent = t("Show translation");
  }
  async function perform(state, isAuto) {
    if (state.busy || !current(state) || (isAuto && !automatic)) return;
    restore(state);
    state.items = null;
    state.toggle.hidden = true;
    const selection = collect(state.container);
    if (!selection.blocks.length) {
      state.note.textContent = t("There's no text to translate on this tab.");
      return;
    }
    const language = state.picker.value;
    if (!own(language)) return;
    state.busy = true;
    state.primary.disabled = state.picker.disabled = true;
    state.note.textContent = t("Translating with Google Translate…");
    let pieces = 0,
      requestError = "";
    const missing = [];
    const running = () => current(state) && (!isAuto || (automatic && visible(state)));
    async function process(work, salvage) {
      for (let i = 0; i < work.length;) {
        if (!running()) return;
        const batch = [];
        let size = 0;
        while (i < work.length && batch.length < MAX_BATCH && size + work[i].html.length <= MAX_BATCH_CHARS) {
          const block = work[i++];
          size += block.html.length;
          batch.push(block);
        }
        if (!batch.length) break;
        let answers;
        try {
          answers = await reuse(
            batch.map((x) => x.html),
            language,
            isAuto,
          );
        } catch (e) {
          requestError = String(e?.message || "");
          return;
        }
        if (!running()) return;
        for (const [j, b] of batch.entries()) {
          const read = readResult(answers[j], b.parts.length);
          if (!read) {
            if (!salvage) missing.push(...b.parts);
            continue;
          }
          for (const [k, value] of read.entries()) {
            b.parts[k].result = value;
            pieces++;
          }
        }
        state.note.textContent = t("Translating with Google Translate · {0} / {1}", i, work.length);
      }
    }
    try {
      await process(selection.blocks, false);
      if (!running()) return;
      // If Google drops or merges inline indexes, translate only the missed text segments.
      // Their surrounding DOM (links, emphasis and media) is never replaced.
      if (missing.length && !requestError) {
        state.note.textContent = t("Retrying the untranslated parts…");
        await process(
          missing.map((p) => ({ parts: [p], html: esc(p.value) })),
          true,
        );
      }
      if (!running()) return;
      if (!pieces) {
        state.note.textContent =
          requestError && !/^(provider|transport|timeout)$/.test(requestError)
            ? requestError
            : requestError
              ? t("Google Translate didn't respond. Try again.")
              : t("Couldn't translate this tab.");
        return;
      }
      state.items = selection.items;
      apply(state);
      state.toggle.hidden = false;
      const left = selection.items.reduce(
        (n, x) => n + x.segments.filter((p) => p.translate && p.result === undefined).length,
        0,
      );
      state.note.textContent =
        requestError || left || selection.truncated
          ? (requestError && !/^(provider|transport|timeout)$/.test(requestError)
              ? requestError + " "
              : "Google Translate · ") +
            (left ? t("Untranslated passages: {0}.", left) : t("Some text is still in the original language."))
          : t("Translated with Google Translate.");
    } finally {
      state.busy = false;
      state.primary.disabled = state.picker.disabled = false;
      if (isAuto && !automatic && current(state)) state.note.textContent = t("Auto-translate is off.");
    }
  }
  return {
    mount,
    settings: translationSettings,
    targetLanguage: getTarget,
    normalizeTarget: normalize,
    setAppLanguage(lang) {
      appLanguage = normalize(lang);
    },
  };
})();
