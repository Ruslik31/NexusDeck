"use strict";

window.DeckModRelations = (() => {
  let serial = 0;
  const pending = new Map(),
    resolving = new Map();
  const read = (sheet, kind) =>
    ((sheet.relationTabs ??= {})[kind] ??= { page: 1, term: "", data: null, waiting: false });
  const format = (n) => Number(n || 0).toLocaleString(document.documentElement.lang);
  const live = (sheet, kind) => modSheet === sheet && sheet.tab === kind && sheet.pane.isConnected && $("dialog").open;
  function start(sheet, kind, page = 1, term = "") {
    const state = read(sheet, kind);
    if (state.request) pending.delete(state.request);
    state.page = page;
    state.term = term;
    state.waiting = true;
    state.data = null;
    const id = "relations-" + ++serial;
    state.request = id;
    pending.set(id, { sheet, kind });
    catSend("modRelations", { value: id, uid: sheet.c.mod.uid, kind, page, term });
  }
  function navigate(url, button) {
    offerDeckLink(url, button);
  }
  function quick(sheet, row, button) {
    if (button.disabled) return;
    const id = "translation-" + ++serial;
    button.disabled = true;
    button.textContent = "…";
    resolving.set(id, { sheet, button });
    catSend("modTranslationResolve", { value: id, uid: sheet.c.mod.uid, game: row.game, modId: row.modId });
  }
  function pageBar(sheet, kind, state) {
    const nav = el("nav", "mod-rel-pager");
    nav.setAttribute("aria-label", t("Page"));
    const go = (page) => {
      start(sheet, kind, page, state.term);
      renderModPane();
      sheet.pane.scrollTop = 0;
      sheet.pane.querySelector(".mod-rel-search input")?.focus({ preventScroll: true });
    };
    const prev = btn(t("← Back"), "secondary", () => go(state.page - 1));
    const next = btn(t("Continue →"), "secondary", () => go(state.page + 1));
    prev.disabled = state.page <= 1;
    next.disabled = state.page >= state.data.pages;
    const count = el("span", "mod-rel-pagenumber", format(state.page) + " / " + format(state.data.pages));
    nav.append(prev, count, next);
    return nav;
  }
  function renderModPaneFor(sheet, pane) {
    const kind = sheet.tab,
      state = read(sheet, kind),
      translations = kind === "translations";
    if (!state.waiting && !state.data) start(sheet, kind, state.page, state.term);
    const section = el("section", "mod-relations");
    section.dataset.state = state.waiting ? "loading" : state.data?.state || "unavailable";
    const heading = el("h3", "mod-rel-heading", translations ? t("Translations") : t("Mods using this mod"));
    const count =
      translations && state.data?.state === "ok"
        ? new Set(state.data.rows.map((x) => x.language)).size
        : state.data?.total;
    if (typeof count === "number") heading.append(el("span", "mod-rel-count", format(count)));
    pane.append(section);
    section.append(heading);
    const nexus = () => send("open", sheet.c.mod.uid, "description");
    if (!translations) {
      const form = el("form", "mod-rel-search");
      form.setAttribute("role", "search");
      const input = el("input");
      input.type = "search";
      input.maxLength = 100;
      input.value = state.term;
      input.placeholder = t("Search by mod name…");
      input.setAttribute("aria-label", input.placeholder);
      const button = btn(t("Search"), "secondary", () => {});
      button.type = "submit";
      form.append(input, button);
      form.addEventListener("submit", (e) => {
        e.preventDefault();
        start(sheet, kind, 1, input.value.trim());
        renderModPane();
        pane.querySelector(".mod-rel-search input")?.focus({ preventScroll: true });
      });
      section.append(form);
    }
    if (state.waiting) {
      const p = el("p", "muted", t("Fetching results…"));
      p.setAttribute("role", "status");
      section.append(p);
      return;
    }
    if (!state.data || !["ok", "empty"].includes(state.data.state)) {
      const p = el(
        "p",
        "muted",
        translations ? t("Could not load translations.") : t("Could not load dependent mods."),
      );
      p.setAttribute("role", "status");
      section.append(
        p,
        btn(t("Retry"), "secondary", () => {
          start(sheet, kind, state.page, state.term);
          renderModPane();
        }),
        btn(t("Open on Nexus ↗"), "secondary", nexus),
      );
      return;
    }
    if (state.data.apiFallback) {
      const p = el("p", "muted", t("Showing the public API list. The Nexus page may have more results."));
      p.setAttribute("role", "status");
      section.append(
        p,
        btn(t("Retry"), "secondary", () => {
          start(sheet, kind, state.page, state.term);
          renderModPane();
        }),
        btn(t("Open on Nexus ↗"), "secondary", nexus),
      );
    }
    if (state.data.partial) {
      const p = el("p", "muted", t("Search is limited to the first 8,000 entries."));
      p.setAttribute("role", "status");
      section.append(p);
    }
    const rows = state.data.rows || [];
    if (!rows.length) {
      const p = el("p", "muted", translations ? t("No translations found.") : t("No dependent mods found."));
      p.setAttribute("role", "status");
      section.append(p);
    } else {
      const table = el("div", "mod-rel-table");
      table.setAttribute("role", "table");
      table.setAttribute("aria-label", heading.firstChild.textContent);
      const headers = el("div", "mod-rel-row mod-rel-headers " + (translations ? "translation" : "dependent"));
      headers.setAttribute("role", "row");
      for (const label of translations
        ? [t("Language"), t("Mod"), t("Download translation")]
        : [t("Mod"), t("Notes")]) {
        const col = el("span", "", label);
        col.setAttribute("role", "columnheader");
        headers.append(col);
      }
      table.append(headers);
      for (const row of rows) {
        const tr = el("div", "mod-rel-row " + (translations ? "translation" : "dependent"));
        tr.setAttribute("role", "row");
        const name = el("div", "mod-rel-title");
        name.setAttribute("role", "cell");
        const link = row.url
          ? btn(row.title, "mod-rel-link", () => navigate(row.url, link))
          : el("span", "", row.title);
        name.append(link);
        if (translations) {
          const lang = el("div", "mod-rel-language");
          lang.setAttribute("role", "cell");
          lang.append(el("span", "", row.language));
          if (row.author) lang.append(el("small", "muted", row.author));
          const action = el("div", "mod-rel-action");
          action.setAttribute("role", "cell");
          if (row.game && row.modId > 0) {
            const button = btn(t("↓ Download"), "secondary", () => quick(sheet, row, button));
            button.setAttribute("aria-label", t("Download translation") + ": " + row.title);
            action.append(button);
          }
          tr.append(lang, name, action);
        } else {
          const notes = el("div", "mod-rel-notes", row.notes || "—");
          notes.setAttribute("role", "cell");
          tr.append(name, notes);
        }
        table.append(tr);
      }
      section.append(table);
    }
    if (!translations && state.data.pages > 1) section.append(pageBar(sheet, kind, state));
  }
  window.chrome?.webview?.addEventListener("message", (e) => {
    const d = e.data;
    if (d?.type === "modRelations") {
      const job = pending.get(d.id);
      if (!job || d.kind !== job.kind || d.uid !== job.sheet.c.mod.uid) return;
      pending.delete(d.id);
      const state = read(job.sheet, job.kind);
      state.waiting = false;
      state.data = d;
      if (live(job.sheet, job.kind)) {
        const input = job.sheet.pane.querySelector(".mod-rel-search input");
        const focused = input && document.activeElement === input,
          draft = input?.value;
        renderModPane();
        const next = job.sheet.pane.querySelector(".mod-rel-search input");
        if (next && draft !== undefined) next.value = draft;
        if (focused) next?.focus({ preventScroll: true });
      }
    } else if (d?.type === "modTranslationResolved") {
      const job = resolving.get(d.id);
      if (!job || d.uid !== job.sheet.c.mod.uid) return;
      resolving.delete(d.id);
      job.button.disabled = false;
      job.button.textContent = t("↓ Download");
      if (!live(job.sheet, "translations")) return;
      if (!d.card?.mod) {
        notice(t("Could not open this translation."));
        return;
      }
      startQuickCatalog(d.card, job.button, job.sheet);
    }
  });
  function cancel(sheet) {
    for (const state of Object.values(sheet.relationTabs || {})) {
      if (!state.waiting) continue;
      pending.delete(state.request);
      state.request = null;
      state.waiting = false;
    }
  }
  return { renderModPane: renderModPaneFor, cancel };
})();
