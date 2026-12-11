"use strict";
// One way to talk to the host (src/Bridge/BridgeRouter.cs).
// send(action, data): fire-and-forget.
// request(action, data, {signal}): resolves exactly once with {status, data}:
//   "ok" | "failed" | "cancelled" from the host, or {status: "cancelled", local: true} as soon as the signal aborts.
//   A reply that arrives after that is dropped.
const DeckBridge = (() => {
  const host = window.chrome?.webview;
  const pending = new Map();
  const prefix = "r" + Date.now().toString(36);
  let serial = 0;
  function send(action, data = {}) {
    try {
      host?.postMessage({ ...data, action });
    } catch {}
  }
  function request(action, data = {}, { signal } = {}) {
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
  host?.addEventListener("message", (e) => {
    const d = e.data;
    if (d?.type !== "reply" || typeof d.requestId !== "string") return;
    pending.get(d.requestId)?.({ status: String(d.status || "failed"), data: d.data ?? null });
  });
  return { send, request };
})();
