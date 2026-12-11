"use strict";
// Reports uncaught UI errors to the host log (DeckLog). Limited so a failing loop cannot flood the disk.
(() => {
  let sent = 0;
  const report = (message, where) => {
    if (sent >= 20) return;
    sent++;
    try {
      window.chrome?.webview?.postMessage({
        action: "clientError",
        value: String(message || "").slice(0, 2000),
        tab: String(where || "").slice(0, 300),
      });
    } catch {}
  };
  window.addEventListener("error", (e) =>
    report(e.error?.stack || e.message, (e.filename || "").replace(location.origin, "") + ":" + e.lineno),
  );
  window.addEventListener("unhandledrejection", (e) => report(e.reason?.stack || e.reason, "unhandled promise"));
})();
