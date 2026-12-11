"use strict";
let messages = {};
const translate = (source) => (Object.hasOwn(messages, source) ? messages[source] : source);
const ready = (async () => {
  if (!/^ru(?:-|$)/i.test(chrome.i18n.getUILanguage())) return;
  try {
    const packed = document.getElementById("popup-ru");
    messages = packed
      ? JSON.parse(packed.textContent)
      : await (await fetch(chrome.runtime.getURL("popup-ru.json"))).json();
    document.documentElement.lang = "ru";
    for (const node of document.querySelectorAll("[data-i18n]")) node.textContent = translate(node.textContent);
  } catch {
    /* English remains available if the locale file is missing. */
  }
})();
const historyUrl = "https://www.nexusmods.com/users/myaccount?tab=download+history";
const status = document.getElementById("status"),
  save = document.getElementById("save");
document.getElementById("open").onclick = () => chrome.tabs.create({ url: historyUrl });
save.onclick = async () => {
  save.disabled = true;
  await ready;
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (!tab?.id || !tab.url) {
      status.textContent = translate("Open your download history on Nexus Mods.");
      return;
    }
    const u = new URL(tab.url);
    if (
      u.origin !== "https://www.nexusmods.com" ||
      !u.pathname.endsWith("/users/myaccount") ||
      u.searchParams.get("tab")?.toLowerCase() !== "download history"
    ) {
      status.textContent = translate("Open your download history first. Sign in if needed.");
      return;
    }
    status.textContent = translate("Reading history…");
    const [{ result }] = await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ["history.js"] });
    if (!result?.entries?.length) {
      status.textContent = translate(result?.message ?? "Download history did not load.");
      return;
    }
    const url = URL.createObjectURL(
      new Blob([JSON.stringify({ format: "nexus-deck-history-v1", entries: result.entries })], {
        type: "application/json",
      }),
    );
    const link = document.createElement("a");
    link.href = url;
    link.download = "NexusDeck-history.json";
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 2000);
    status.textContent = translate("File saved. In Nexus Deck, select Import history → From file.");
  } catch {
    status.textContent = translate("Could not read the history. Check that the page is open and shows your downloads.");
  } finally {
    save.disabled = false;
  }
};
