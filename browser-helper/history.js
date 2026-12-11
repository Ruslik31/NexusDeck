(async () => {
  const err = (message) => ({ entries: [], message });
  try {
    const res = await fetch("/Core/Libs/Common/Managers/Mods?GetDownloadHistory", {
      credentials: "same-origin",
      redirect: "error",
      signal: AbortSignal.timeout(18000),
    });
    if (!res.ok) return err("Nexus did not return your history. Check that you are signed in and try again.");
    const data = await res.json();
    if (!Array.isArray(data.data)) return err("Nexus returned an unexpected history format.");
    if (!data.data.length) return err("There are no downloads in your history yet.");
    if (data.data.length > 10000) return err("This file is too large to import into Nexus Deck history.");
    const out = new Map(),
      parser = new DOMParser();
    for (const row of data.data) {
      if (!Array.isArray(row)) continue;
      const uid = String(row[14] ?? ""),
        game = String(row[9] ?? "").toLowerCase();
      if (!/^\d{1,22}$/.test(uid) || !/^[a-z0-9][a-z0-9_-]{0,80}$/.test(game) || out.has(uid)) continue;
      const html = parser.parseFromString(String(row[1] ?? ""), "text/html");
      const name = html.body.textContent.trim().slice(0, 180) || "Mod " + uid;
      let modId = 0;
      for (const a of html.querySelectorAll("a[href]")) {
        try {
          const u = new URL(a.getAttribute("href"), location.origin);
          const m = u.pathname.match(/\/mods\/(\d+)\/?$/);
          if (u.hostname === "www.nexusmods.com" && m && Number(m[1]) <= 2147483647) {
            modId = Number(m[1]);
            break;
          }
        } catch {}
      }
      out.set(uid, { uid, game, name, modId });
    }
    return out.size
      ? { entries: [...out.values()] }
      : err("The history format changed, so the entries could not be read.");
  } catch {
    return err("Download history did not load. Make sure you are signed in on Nexus Mods.");
  }
})();
