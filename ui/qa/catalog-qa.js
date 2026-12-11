"use strict";
// Loaded only in QA builds (see tests/Native/QaScripts.cs); runs before the app scripts and uses their globals when called.
window.qaCatalog = async () => {
  window.deckCatalogQa = true;
  const wait = async (f, ms = 12000) => {
    const end = Date.now() + ms;
    while (Date.now() < end) {
      if (f()) return true;
      await new Promise((r) => setTimeout(r, 80));
    }
    return false;
  };
  const result = {};
  try {
    selectView("catalog", true);
    $("catGameSort").value = "popular";
    $("catGameSort").onchange();
    result.tab = !$("catalog").hidden && document.querySelector(".collection").hidden;
    $("catListBtn").click();
    result.catalogList = await wait(
      () => $("catCards").classList.contains("list") && !!$("catCards").querySelector(".dense-mod .dense-details"),
    );
    $("catGridBtn").click();
    result.catalogGrid = !$("catCards").classList.contains("list") && !!$("catCards").querySelector(".cat-card");
    result.quickCatalogGrid = !!$("catCards").querySelector(".catalog-quick");
    selectView("library", true);
    $("catGameTrigger").click();
    result.libraryPicker =
      $("libraryGameMount").contains($("catGamePicker")) &&
      !$("catGamePanel").hidden &&
      !!$("catGameRows").querySelector('[data-domain="cyberpunk2077"]');
    $("catGameRows").querySelector('[data-domain="cyberpunk2077"]')?.click();
    result.libraryGameFilter = game === "cyberpunk2077" && $("cards").querySelectorAll(".card").length === 2;
    setLayout("list");
    result.denseLibrary =
      !!$("cards").querySelector(".dense-mod .dense-details small") &&
      !!$("cards").querySelector(".dense-mod .dense-actions");
    setLayout("grid");
    selectView("tracked", true);
    result.trackedLibraryConnect = await wait(() => trackedLibraryState === "connect" && !$("trackedNotice").hidden);
    receiveTrackedLibrary({ id: String(trackedLibraryId), rows: [state.entries[0]] });
    result.trackedLibraryShowsRows =
      $("cards").querySelectorAll(".card").length === 1 &&
      $("railTracked").textContent === "1" &&
      document.title.includes(titles.tracked);
    selectView("catalog", true);

    result.gameIcons = await wait(() => $("games").querySelectorAll(".has-game-icon img").length >= 2);
    result.gameInitials =
      !!sidebarBadge("unknown-game").querySelector(".rail-game-fallback") &&
      !sidebarBadge("unknown-game").querySelector("img");

    $("catGameTrigger").click();
    result.games = await wait(() => catGameRows.length >= 60 && !$("catGamePanel").hidden);
    result.pickArtwork = await wait(() => $("catGameRows").querySelectorAll(".has-game-icon img").length >= 3);
    const scroll = $("catGameScroll"),
      more = $("catGameMore");
    scroll.scrollTop = scroll.scrollHeight;
    const oldTop = scroll.scrollTop,
      firstGame = catGameRows[0]?.domain;
    more.dispatchEvent(new MouseEvent("click", { bubbles: true, detail: 1 }));
    result.moreInList = await wait(() => catGameRows.length >= 119 && !catGameBusy);
    result.moreKeepsPlace =
      oldTop > 0 &&
      Math.abs(scroll.scrollTop - oldTop) < 4 &&
      firstGame === catGameRows[0]?.domain &&
      !$("catGamePanel").hidden &&
      scroll.contains(more);
    scroll.scrollTop = scroll.scrollHeight;
    more.dispatchEvent(new MouseEvent("click", { bubbles: true, detail: 1 }));
    result.moreAgain = await wait(() => catGameRows.length >= 178 && !catGameBusy);
    const savedDemo = state.demo;
    state.demo = false;
    setGameScope("mine");
    result.myGames = catGameRows.length === names(state.entries).length && catGameRows.length > 0 && more.hidden;
    state.demo = savedDemo;
    setGameScope("all");
    $("catGameSort").value = "name";
    $("catGameSort").onchange();
    result.sortGames = await wait(
      () => !catGameBusy && catGameRows.length >= 60 && catGameRows[0]?.domain !== firstGame,
    );
    $("catGameSort").value = "popular";
    $("catGameQuery").value = "Skyrim";
    loadCatalogGames();
    result.gameSearch = await wait(
      () =>
        catGameRows.length > 0 &&
        catGameRows.some((r) => r.domain === "skyrimspecialedition") &&
        catGameRows.length < 12,
    );
    $("catGameQuery").dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    result.escapeCloses = $("catGamePanel").hidden && document.activeElement === $("catGameTrigger");
    $("catGameTrigger").click();
    $("catQuery").value = "SkyUI";
    $("catSort").value = "likes";
    $("catGameRows").querySelector('[data-domain="skyrimspecialedition"]')?.click();
    result.picksAndCloses =
      catGame === "skyrimspecialedition" &&
      $("catGamePanel").hidden &&
      $("catGameSelected").textContent === "Skyrim Special Edition";

    result.search = await wait(() => !catBusy && !catHasError && catRows[0]?.mod.name === "SkyUI");
    result.categoryList = await wait(() =>
      Array.from($("catCategory").options).some((o) => o.value === "User Interface"),
    );
    result.tagOptions = await wait(() => catalogTagOptions.some((x) => x.value === "Gameplay"));
    $("catQuery").value = "";
    $("catTagQuery").value = "Gameplay";
    applyCatalogTag();
    result.tagSearch = await wait(
      () =>
        !catBusy &&
        !catHasError &&
        catalogTag === "Gameplay" &&
        catRows.length >= 12 &&
        catRows.every((x) => x.tags?.includes("Gameplay")),
    );
    result.tagChips = !!$("catCards").querySelector(".catalog-tag-chip");
    $("catQuery").value = "SkyUI";
    $("catTagClear").click();
    result.tagClear = await wait(
      () => !catBusy && !catHasError && catalogTag === "" && catRows[0]?.mod.name === "SkyUI",
    );
    $("catCategory").value = "User Interface";
    loadCatalog();
    result.filter = await wait(
      () => !catBusy && !catHasError && catRows.length > 0 && catRows.every((x) => x.category === "User Interface"),
    );
    saveCatalogPrefs();
    catGame = catGameName = "";
    $("catQuery").value = "";
    $("catSort").value = "updated";
    $("catCategory").value = "";
    catStarted = false;
    catalogPrefsRestored = false;
    syncCatalogVisibility();
    result.remembersFilters = await wait(
      () =>
        !catBusy &&
        !catHasError &&
        catGame === "skyrimspecialedition" &&
        $("catCategory").value === "User Interface" &&
        $("catQuery").value === "SkyUI" &&
        $("catSort").value === "likes" &&
        catRows[0]?.mod.name === "SkyUI",
    );
    $("catGameTrigger").click();
    $("catGameQuery").value = "";
    setGameScope("tracked");
    result.trackedConnect = await wait(() => !catGameBusy && trackedConnectionNeeded);
    acceptTrackedGames({
      id: String(gameRequest),
      rows: [
        { domain: "skyrimspecialedition", count: 3 },
        { domain: "fallout4", count: 1 },
      ],
    });
    result.trackedNotFavorites =
      catGameRows.length === 2 &&
      catGameRows[0].domain === "skyrimspecialedition" &&
      catGameRows[0].count === 3 &&
      $("catGameScopeTracked").getAttribute("aria-pressed") === "true";
    $("catGameQuery").value = "fallout";
    loadCatalogGames();
    result.trackedSearch = catGameRows.length === 1 && catGameRows[0].domain === "fallout4";
    $("catGameQuery").value = "";
    setGameScope("all");
    closeGamePicker();

    const first = catRows[0]?.mod.uid;
    $("catNext").click();
    result.pagination = await wait(
      () => catPage === 1 && !catBusy && !catHasError && catRows.length > 0 && catRows[0]?.mod.uid !== first,
    );

    const topInput = $("catPageInputTop"),
      bottomInput = $("catPageInputBottom");
    result.pagersInSync = topInput.value === "2" && bottomInput.value === "2";
    topInput.value = "3";
    topInput.form.requestSubmit();
    result.jumpFromTop = await wait(() => catPage === 2 && !catBusy && !catHasError && bottomInput.value === "3");
    bottomInput.value = "99999";
    bottomInput.form.requestSubmit();
    result.invalidPage = catPage === 2 && !catBusy && bottomInput.getAttribute("aria-invalid") === "true";
    bottomInput.value = "1";
    bottomInput.form.requestSubmit();
    result.jumpFromBottom = await wait(
      () => catPage === 0 && !catBusy && !catHasError && catRows[0]?.mod.name === "SkyUI" && topInput.value === "1",
    );

    $("catCards").querySelector(".name")?.click();

    result.details = await wait(() => $("dialog").open && !!$("dialog").querySelector(".cat-text"));
    result.allTabs =
      $("dialog").querySelectorAll("[role=tab]").length === modTabs.length &&
      ["translations", "dependents", "collections"].every((k) => !!$("mod-tab-" + k));
    $("mod-tab-req")?.click();
    result.dependencies = await wait(() => !!$("dialog").querySelector(".nd-dep-requirements .nd-dep-row"));
    $("mod-tab-files")?.click();
    result.files = await wait(() => !!$("dialog").querySelector(".mod-file"));
    const fileModel = modSheet?.files?.files || [];
    result.versionPicker = fileModel.length > 1 && !!document.querySelector(".mod-file-section");
    result.browsedFilesHaveNoPreferredAction =
      !!modSheet?.pane.querySelector(".mod-file-actions button.secondary") &&
      !modSheet.pane.querySelector(".mod-file-actions button.primary");
    if (fileModel.length > 1) {
      const original = modSheet.files;
      modSheet.files = {
        ...original,
        files: fileModel.map((f, i) => ({ ...f, downloaded: i === 0 ? "2026-01-03T08:30:00Z" : null })),
      };
      renderModPane();
      const marks = [...document.querySelectorAll(".mod-file-downloaded")];
      result.fileCloudIsExact =
        marks.length === 1 &&
        marks[0].closest(".mod-file")?.querySelector("b")?.textContent === fileModel[0].name &&
        !!marks[0].title;
      result.fileCloudIsInline =
        marks.length === 1 &&
        marks[0].parentElement?.tagName === "B" &&
        !!marks[0].querySelector("svg") &&
        getComputedStyle(marks[0]).display === "inline-flex" &&
        getComputedStyle(marks[0]).backgroundColor === "rgba(0, 0, 0, 0)";
      const visibleReceipt = marks[0]?.closest(".mod-file")?.querySelector("time.mod-file-receipt-time");
      result.fileDownloadTimeVisible =
        visibleReceipt?.dateTime === "2026-01-03T08:30:00Z" &&
        visibleReceipt.textContent.includes(formatDate(fileModel[0].downloaded || "2026-01-03T08:30:00Z")) &&
        visibleReceipt.getBoundingClientRect().width > 0;
      const panel = modSheet.pane,
        section = panel.querySelector(".mod-file-section");
      applyModFileReceipt(
        modSheet,
        { uid: modSheet.c.mod.uid, fileId: fileModel[0].id, downloaded: "2026-01-04" },
        true,
      );
      result.fileDownloadDayNotInvented =
        panel.querySelector(".mod-file-receipt-time")?.dateTime === "2026-01-04" &&
        panel.querySelector(".mod-file-receipt-time")?.textContent.endsWith(formatDate("2026-01-04"));
      applyModFileReceipt(modSheet, {
        uid: modSheet.c.mod.uid,
        fileId: fileModel[1].id,
        downloaded: "2026-01-03T08:31:00Z",
      });
      result.fileCloudUpdatesInPlace =
        panel.querySelector(".mod-file-section") === section &&
        Array.from(panel.querySelectorAll(".mod-file-downloaded")).some(
          (x) => x.closest(".mod-file").dataset.fileId === String(fileModel[1].id),
        );
      modSheet.files = original;
      renderModPane();
    }
    $("mod-tab-logs")?.click();
    result.logs =
      $("mod-tab-logs")?.getAttribute("aria-selected") === "true" &&
      !!$("dialog").querySelector(".mod-tab-panel .secondary");
    $("mod-tab-images")?.click();
    result.gallery = !!$("dialog").querySelector(".mod-gallery img");
    $("dialog").querySelector(".media-tile")?.click();
    result.galleryExpands = !!$("dialog").querySelector(".media-viewer img");
    closeGalleryViewer();
    $("mod-tab-activity")?.click();
    result.activityViewer = !!$("dialog").querySelector(".nd-section");
    $("mod-tab-bugs")?.click();
    result.bugsViewer = !!$("dialog").querySelector(".nd-section");
    $("mod-tab-videos")?.click();
    result.videoViewer = !!$("dialog").querySelector(".nd-section");
    $("mod-tab-posts")?.click();
    result.posts = !!$("dialog").querySelector(".nd-section");
    $("dialog").querySelector(".mod-quick")?.click();
    result.latest = await wait(
      () =>
        !!window.qaLatest &&
        ((window.qaLatest.choose && modSheet?.tab === "files") ||
          (window.qaLatest.requirements && !!document.querySelector(".nd-dep-dialog[open]"))),
    );
    document.querySelector(".nd-dep-dialog[open] .nd-dep-close")?.click();
    if ($("dialog").open) $("dialog").close();
    $("catCards").querySelector(".catalog-quick")?.click();
    result.quickCatalogSelectsLatest = await wait(
      () =>
        !!window.qaCatalogQuick &&
        ((window.qaCatalogQuick.choose && modSheet?.tab === "files" && $("dialog").open) ||
          (window.qaCatalogQuick.requirements && !!document.querySelector(".nd-dep-dialog[open]"))),
    );
    result.quickRegularFirstAndHighlighted = await wait(
      () =>
        window.qaCatalogQuick?.choose &&
        modSheet?.preferredDownload === "download" &&
        [...modSheet.pane.querySelectorAll(".mod-file-actions")].length > 0 &&
        [...modSheet.pane.querySelectorAll(".mod-file-actions")].every(
          (row) =>
            row.firstElementChild.matches("button.primary[aria-label]") &&
            row.lastElementChild.matches("button.secondary"),
        ),
    );
    document.querySelector(".nd-dep-dialog[open] .nd-dep-close")?.click();
    if ($("dialog").open) $("dialog").close();
    const downloadPair = $("catCards").querySelector(".catalog-download-pair");
    const managerButton = downloadPair?.querySelector(".catalog-manager-quick");
    result.quickManagerBesideDownload =
      !!managerButton &&
      managerButton.previousElementSibling === downloadPair?.firstElementChild &&
      !!managerButton.getAttribute("aria-label");
    window.qaCatalogQuick = null;
    managerButton?.click();
    result.quickManagerIsSeparate = await wait(
      () =>
        !!window.qaCatalogQuick &&
        (window.qaCatalogQuick.manager === true ||
          (window.qaCatalogQuick.choose &&
            modSheet?.tab === "files" &&
            modSheet?.preferredDownload === "manager" &&
            !!modSheet.pane.querySelector(".mod-file-actions button.primary"))),
    );
    result.quickManagerIconPreserved = !!$("catCards").querySelector(".catalog-manager-quick svg");
    $("catListBtn").click();
    result.quickManagerInList = !!$("catCards").querySelector(
      ".dense-mod .catalog-quick-mini + .catalog-manager-quick",
    );
    $("catGridBtn").click();
    if ($("dialog").open) $("dialog").close();
    const own = catalogBadge({
      mod: { uid: "badge-test" },
      mark: { kind: "update", downloaded: "2026-01-03T00:00:00Z" },
    });
    result.badge =
      !!own.querySelector(".status-update") && own.querySelector("time")?.dateTime === "2026-01-03T00:00:00Z";
    result.notDownloaded = !!catalogBadge({ mod: { uid: "badge-test2" }, mark: { kind: "none" } }).querySelector(
      ".status-none",
    );

    if ($("dialog").open) $("dialog").close();
    $("catCards").querySelector(".favor")?.click();
    result.favorite = await wait(() => !!state.stars[catRows[0]?.mod.uid]);
    selectView("stars", true);
    result.stars = !!Array.from($("cards").querySelectorAll(".name")).find((b) => b.textContent === "SkyUI");
    selectView("catalog", true);
    $("catQuery").value = "3D HUD Quests Markers";
    $("catCategory").value = "";
    $("catSort").value = "relevance";
    loadCatalog();
    result.exactMod = await wait(() => !catBusy && !catHasError && catRows.some((x) => x.mod.modId === 202257));
    if (result.exactMod) {
      showCatalogDetails(catRows.find((x) => x.mod.modId === 202257));
      result.formattedDescription = await wait(() => !!$("modal").querySelector(".cat-text li"));
      const desc = $("modal").querySelector(".cat-text");
      result.realBreaks = !!desc?.querySelector("br");
      result.realLists = (desc?.querySelectorAll("li").length || 0) >= 15;
      result.realEmphasis = !!desc?.querySelector("strong") && !!desc?.querySelector(".nd-size-4");
      result.realLinks = !!desc?.querySelector('a[href^="https://www.nexusmods.com/"]');
      result.noRawMarkup = !!desc && !/<br|\[\/?\*]/i.test(desc.textContent);
    }
    const fixture = el("div");
    fixture.append(
      NexusDescription.render(
        '<p id="untrusted">[b]bold[/b] [i]italic[/i] [url=file:///nowhere]blocked address[/url]<br><a href="/skyrimspecialedition/mods/202257">relative</a></p>[list=1][*]One[*]Two[/list][spoiler=More]Details[/spoiler]<form><input></form><iframe src="about:blank"></iframe>',
        () => {},
      ),
    );
    result.mixed =
      !!fixture.querySelector("p>strong") &&
      !!fixture.querySelector("p>em") &&
      fixture.querySelectorAll("ol>li").length === 2 &&
      !!fixture.querySelector("details>summary");
    result.allowlist =
      fixture.querySelectorAll("a").length === 1 &&
      !fixture.querySelector("[id],form,input,iframe") &&
      fixture.querySelector("a").hostname === "www.nexusmods.com";
  } catch (e) {
    result.error = String(e);
  }
  window.qaCatalogResult = result;
};
