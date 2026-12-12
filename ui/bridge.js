"use strict";
import { publish } from "./deck-globals.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckBridge: [() => DeckBridge],
});

// One way to talk to the host (src/Bridge/BridgeRouter.cs).
// send(action, data): fire-and-forget.
// request(action, data, {signal}): resolves exactly once with {status, data}:
//   "ok" | "failed" | "cancelled" from the host, or {status: "cancelled", local: true} as soon as the signal aborts.
//   A reply that arrives after that is dropped.
// on(type | [types], fn): calls fn(message) for each push message of that type, in the order handlers were added.
//   A handler that throws is reported and does not stop the others. Returns a function that removes it.
export const DeckBridge = (() => {
  const host = window.chrome?.webview;
  const pending = new Map();
  const handlers = new Map();
  const prefix = "r" + Date.now().toString(36);
  let serial = 0;
  function send(action, data = {}) {
    try {
      host?.postMessage({ ...data, action });
    } catch {}
  }
  /**
   * The body's fields are checked against types/bridge-messages.d.ts, which mirrors src/Bridge/Messages.cs.
   * @template {keyof BridgeRequests} A
   * @param {A} action
   * @param {BridgeRequests[A]} [data]
   * @param {{signal?: AbortSignal}} [options]
   * @returns {Promise<{status: string, data: any, local?: boolean}>}
   */
  function request(action, data = /** @type {BridgeRequests[A]} */ ({}), { signal } = {}) {
    const requestId = prefix + "-" + ++serial;
    return new Promise((resolve) => {
      if (signal?.aborted) {
        resolve({ status: "cancelled", data: null, local: true });
        return;
      }
      const onAbort = () => {
        if (!pending.has(requestId)) return;
        settle({ status: "cancelled", data: null, local: true });
        send("cancelRequest", { value: requestId });
      };
      const settle = (reply) => {
        if (!pending.delete(requestId)) return;
        signal?.removeEventListener("abort", onAbort);
        resolve(reply);
      };
      pending.set(requestId, settle);
      signal?.addEventListener("abort", onAbort, { once: true });
      if (!host) {
        settle({ status: "failed", data: null });
        return;
      }
      send(action, { ...data, requestId });
    });
  }
  function on(types, fn) {
    const list = [].concat(types);
    for (const type of list) {
      if (!handlers.has(type)) handlers.set(type, []);
      handlers.get(type).push(fn);
    }
    return () => {
      for (const type of list) {
        const current = handlers.get(type) || [];
        const index = current.indexOf(fn);
        if (index >= 0) current.splice(index, 1);
      }
    };
  }
  function report(error) {
    if (typeof window.reportError === "function") window.reportError(error);
    else console.error(error);
  }
  host?.addEventListener("message", (e) => {
    const d = e.data;
    if (d?.type === "reply") {
      if (typeof d.requestId === "string")
        pending.get(d.requestId)?.({ status: String(d.status || "failed"), data: d.data ?? null });
      return;
    }
    for (const fn of [...(handlers.get(d?.type) || [])])
      try {
        fn(d);
      } catch (error) {
        report(error);
      }
  });
  return { send, request, on };
})();
// Classic scripts, the host and QA still reach it through the global object.
