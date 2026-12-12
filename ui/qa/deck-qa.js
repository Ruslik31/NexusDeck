"use strict";
// Loaded only in QA builds (see tests/Native/QaScripts.cs); runs before the app scripts and uses their globals when called.
window.qa = () => {
  const tests = {
    demo: state.demo && state.entries.length === 6,
    cards: document.querySelectorAll(".card").length === 6,
  };
  $("search").value = "skyui";
  draw();
  tests.search = document.querySelectorAll(".card").length === 1;
  $("search").value = "";
  view = "updates";
  draw();
  tests.updates = document.querySelectorAll(".card").length === 3;
  view = "library";
  game = "cyberpunk2077";
  draw();
  tests.game = document.querySelectorAll(".card").length === 2;
  game = "";
  setLayout("list");
  tests.list = $("cards").classList.contains("list");
  setLayout("grid");
  $("cards").querySelector(".name")?.click();
  tests.details = $("dialog").open;
  $("dialog").close();
  settings();
  tests.key = $("dialog").querySelector("input").type === "password";
  $("dialog").close();
  paint();
  return tests;
};

// --qa-files / --qa-native: open the file picker for the demo mod "d1", check what it preselects,
// pick an old version, and send it the way the picker's download path does. The host answers with
// downloadQa (--qa-files) or nativeQa (--qa-native); src/App/Program.cs polls window.fileQaResult.
window.qaFiles = () => {
  const mod = state.entries.find((m) => m.uid === "d1");
  if (!mod) {
    window.fileQaResult = { noDemo: true };
    return;
  }
  let picked = null;
  DeckBridge.on(["files", "filesError", "downloadQa", "nativeQa"], (d) => {
    if (d.type === "filesError") window.fileQaResult = { error: d.message };
    if (d.type === "downloadQa" && picked) window.fileQaResult = { ...picked, url: d.url };
    if (d.type === "nativeQa" && picked)
      window.fileQaResult = { ...picked, native: d.linkRequired, selected: d.fileId };
    if (d.type !== "files" || picked || d.data?.uid !== mod.uid) return;
    // deck.js registered its handler first, so the picker is already drawn.
    const model = d.data,
      list = $("dialog").querySelector("select.file-select"),
      browser = $("dialog").querySelector("select.file-browser");
    if (!list) {
      window.fileQaResult = { noPicker: true };
      return;
    }
    const old = list.querySelector('optgroup[data-file-category="OLD_VERSION"] option');
    const chosen = list.selectedOptions[0];
    const defaultDate = model.files.find((f) => f.id === model.defaultId)?.date || 0;
    picked = {
      latest: chosen?.parentElement.dataset.fileCategory === "MAIN",
      defaultMatches: chosen?.value === String(model.defaultId),
      latestByDate: model.files.filter((f) => f.category === "MAIN").every((f) => f.date <= defaultDate),
      hasChoice: list.options.length > 1,
      oldVisible: !!old,
      chosen: old ? Number(old.value) : model.defaultId,
    };
    if (old) list.value = old.value;
    window.chrome.webview.postMessage({
      action: window.qaNative ? "nativeDownload" : "download",
      value: model.uid,
      tab: list.value,
      browser: browser?.value || "default",
    });
  });
  showFiles(mod);
};
