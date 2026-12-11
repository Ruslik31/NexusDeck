(async () => {
  // Read the table that Nexus populated for this account. No extra request or cookie access.
  const until = Date.now() + 12000;
  while (Date.now() < until) {
    const jq = globalThis.jQuery;
    const table = document.querySelector("#tab-my-download-history table.dataTable");
    if (table && typeof jq?.fn?.dataTable?.isDataTable === "function" && jq.fn.dataTable.isDataTable(table)) {
      const rows = jq(table).DataTable().rows().data().toArray();
      if (!rows.length) return { entries: [] };
      if (rows.length > 10000)
        return { entries: [], message: "This file is too large to import into Nexus Deck history." };
      const out = new Map();
      const iso = (seconds) =>
        Number.isInteger(seconds) && seconds >= 946684800 && seconds <= 4102444800
          ? new Date(seconds * 1000).toISOString()
          : null;
      for (const row of rows) {
        if (!Array.isArray(row) || row.length < 15 || typeof row[1] !== "string" || typeof row[9] !== "string")
          continue;
        if (typeof row[14] === "number" && !Number.isSafeInteger(row[14])) continue;
        const uid = String(row[14] ?? ""),
          game = row[9].toLowerCase(),
          modId = Number(row[8]);
        if (
          !/^\d{1,20}$/.test(uid) ||
          !/^[a-z0-9][a-z0-9_-]{0,80}$/.test(game) ||
          !Number.isInteger(modId) ||
          modId <= 0 ||
          modId > 2147483647 ||
          Number(BigInt(uid) & 0xffffffffn) !== modId
        )
          continue;
        const name = row[1].trim().slice(0, 180) || "Mod " + uid;
        const downloaded = iso(row[2]),
          updated = iso(row[5]);
        const prior = out.get(uid);
        if (!prior || (downloaded ?? "") > (prior.downloaded ?? "")) {
          out.set(uid, { uid, game, modId, name, downloaded, updated });
        }
      }
      return out.size
        ? { entries: [...out.values()].sort((a, b) => (b.downloaded ?? "").localeCompare(a.downloaded ?? "")) }
        : { entries: [], message: "Couldn't recognize the Nexus Mods history table." };
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  return { entries: [], message: "The Nexus Mods history table didn't load." };
})();
