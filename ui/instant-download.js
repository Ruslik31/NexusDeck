async (fileId, gameId, manager = false) => {
  if (location.hostname !== "www.nexusmods.com") {
    return { status: "login" };
  }
  if (
    document.querySelector("#challenge-form,#cf-challenge-running") ||
    /just a moment|attention required|access denied/i.test(document.title)
  ) {
    return { status: "challenge" };
  }
  if (document.querySelector('input[type="password"]')) {
    return { status: "login" };
  }
  if (manager) {
    // The current Nexus manager page publishes the issued URI on its download component.
    // Read only the requested manager file; no CDN request or click is needed.
    for (const node of document.querySelectorAll("mod-file-download[is-nmm-download][file-id][download-url]")) {
      const mode = node.getAttribute("is-nmm-download")?.trim().toLowerCase();
      if ((mode !== "" && mode !== "true" && mode !== "1") || node.getAttribute("file-id") !== String(fileId)) continue;
      const url = node.getAttribute("download-url")?.trim() || "";
      if (/^nxm:\/\//i.test(url)) return { status: "ok", url };
    }
    for (const node of document.querySelectorAll("[data-download-url]")) {
      const url = node.getAttribute("data-download-url")?.trim() || "";
      if (/^nxm:\/\//i.test(url)) return { status: "ok", url };
    }
    for (const node of document.querySelectorAll("#dl_link")) {
      const url = (node.value || node.getAttribute("value") || "").trim();
      if (/^nxm:\/\//i.test(url)) return { status: "ok", url };
    }
    return { status: "no_url" };
  }
  const resolvedGameId = String(
    gameId || document.querySelector("#section.modpage")?.getAttribute("data-game-id") || "",
  ).trim();
  if (!/^\d+$/.test(resolvedGameId)) {
    return { status: "no_game_id" };
  }
  try {
    const body = new URLSearchParams({ fid: String(fileId), game_id: resolvedGameId });
    const res = await fetch("/Core/Libs/Common/Managers/Downloads?GenerateDownloadUrl", {
      method: "POST",
      credentials: "same-origin",
      redirect: "error",
      headers: {
        "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8",
        "X-Requested-With": "XMLHttpRequest",
      },
      body: body.toString(),
      signal: AbortSignal.timeout(15000),
    });
    if (!res.ok) {
      return { status: "http_error", code: res.status };
    }
    const text = await res.text();
    let data = null;
    try {
      data = JSON.parse(text);
    } catch {}
    const url = typeof data?.url === "string" ? data.url.trim() : "";
    if (!url) {
      return { status: "no_url", message: typeof data?.message === "string" ? data.message : "" };
    }
    return { status: "ok", url };
  } catch (err) {
    return { status: "error", message: typeof err?.message === "string" ? err.message : "fetch_failed" };
  }
};
