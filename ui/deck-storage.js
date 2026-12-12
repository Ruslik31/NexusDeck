"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckDiskStorage: [() => DeckDiskStorage],
});
/* Nexus Deck settings are persisted by the native host. localStorage is a migration and recovery mirror. */
export const DeckDiskStorage = (() => {
  const seed = window.__nexusDeckStorage;
  const bridge = seed && window.chrome?.webview;
  const historyKey = "nexusDeck.viewingHistory.v1",
    pendingHistoryKey = "nexusDeck.historyPending.v1",
    pendingSettingsKey = "nexusDeck.settingsPending.v1";
  const cache = new Map();
  let historySerial = 0,
    historyReady = false,
    historyRaw = null;
  function localGet(key) {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }
  function localPut(key, value) {
    try {
      if (value === null) localStorage.removeItem(key);
      else localStorage.setItem(key, value);
      return true;
    } catch {
      return false;
    }
  }
  const pending = Object.create(null);
  function savePending() {
    const keys = Object.keys(pending);
    localPut(pendingSettingsKey, keys.length ? JSON.stringify(pending) : null);
  }
  // Entries stay in the pending mirror until the host confirms them, so a failed write is retried on next start.
  /** @param {"importWebSettings" | "writeWebSettings"} action @param {Record<string, string>} entries */
  function requestSettings(action, entries) {
    if (!bridge || !Object.keys(entries).length) return;
    const sent = { ...entries };
    DeckBridge.request(action, { entries: sent }).then((reply) => {
      if (reply.status !== "ok" || !reply.data?.success) return;
      for (const [k, v] of Object.entries(sent)) if (pending[k] === v) delete pending[k];
      savePending();
    });
  }
  function writeHistory(rows) {
    if (!bridge) return false;
    historyRaw = JSON.stringify(rows);
    historyReady = true;
    const id = ++historySerial;
    localPut(pendingHistoryKey, historyRaw);
    DeckBridge.request("writeViewingHistory", { rows }).then((reply) => {
      if (id !== historySerial) return;
      const success = reply.status === "ok" && !!reply.data?.success;
      if (success) localPut(pendingHistoryKey, null);
      window.dispatchEvent(new CustomEvent("deckHistorySaved", { detail: success }));
    });
    return true;
  }
  if (bridge) {
    const imports = Object.create(null);
    let oldPending = null;
    try {
      oldPending = JSON.parse(localGet(pendingSettingsKey) || "null");
    } catch {}
    for (const key of seed.keys) {
      if (Object.hasOwn(oldPending || {}, key) && (typeof oldPending[key] === "string" || oldPending[key] === null)) {
        pending[key] = oldPending[key];
        cache.set(key, pending[key]);
        localPut(key, pending[key]);
      } else if (Object.hasOwn(seed.web, key)) {
        cache.set(key, seed.web[key]);
        localPut(key, seed.web[key]);
      } else {
        const old = localGet(key);
        if (old !== null) {
          imports[key] = old;
          cache.set(key, old);
        }
      }
    }
    requestSettings("importWebSettings", imports);
    requestSettings("writeWebSettings", pending);
    const pendingRaw = localGet(pendingHistoryKey);
    const oldRaw = localGet(historyKey);
    if (!pendingRaw && typeof seed.history === "string") {
      historyRaw = seed.history;
      historyReady = true;
    } else {
      const recovery = pendingRaw || oldRaw;
      if (recovery && recovery.length <= 2_000_000)
        try {
          const rows = JSON.parse(recovery);
          if (Array.isArray(rows) && rows.length <= 500) writeHistory(rows);
        } catch {}
    }
  }
  function update(key, value) {
    const saved = localPut(key, value);
    if (!bridge) {
      if (!saved) throw new Error("Storage unavailable");
      return;
    }
    cache.set(key, value);
    pending[key] = value;
    savePending();
    requestSettings("writeWebSettings", { [key]: value });
  }
  return Object.freeze({
    preferences: {
      getItem: (key) => (bridge && cache.has(key) ? cache.get(key) : localGet(key)),
      setItem: (key, value) => update(key, String(value)),
      removeItem: (key) => update(key, null),
    },
    historyRaw: () => (bridge && historyReady ? historyRaw : localGet(historyKey)),
    writeHistory,
  });
})();
