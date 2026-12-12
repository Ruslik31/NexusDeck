"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { DeckLocale, t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
import { DeckGameOrder } from "./deck-game-order.js";
import { $, btn, el, send } from "./deck-dom.js";
import { formatDate, label, notice, selectView, view } from "./deck.js";
import { imageSource } from "./catalog-rules.js";
import { deckLinkRoutes, offerDeckLink } from "./deck-links.js";
import { CollectionMarkdown } from "./collection-markdown.js";
import { descriptionBlock, showCatalogDetails, showGalleryViewer } from "./catalog-mod.js";
import { DeckCollectionDownloads } from "./collection-downloads.js";
// Names the host or the native QA use by name; see deck-globals.js.
publish({
  DeckCollections: [() => DeckCollections],
});

export const DeckCollections = (() => {
  const seen = new WeakMap();
  let availableGames = [];
  let root,
    list,
    status,
    top,
    bottom,
    detail,
    filter,
    form,
    gameWords,
    gameSelect,
    query,
    sort,
    savedOnly,
    active = false,
    started = false;
  let listRev = 0,
    gameRev = 0,
    detailRev = 0,
    owner = null,
    detailCard = null,
    detailState = null,
    detailAdult = "";
  const validGame = (value) => typeof value === "string" && /^[a-z0-9][a-z0-9_-]{0,80}$/.test(value);
  const validSlug = (value) => typeof value === "string" && /^[a-z0-9][a-z0-9_-]{0,79}$/.test(value);
  const num = (value) => new Intl.NumberFormat(DeckLocale.language).format(Number(value) || 0);
  const saveKey = "nexusDeck.collections.saved.v1";
  let saved = [];
  try {
    const parsed = JSON.parse(DeckDiskStorage.preferences.getItem(saveKey) || "[]");
    if (Array.isArray(parsed)) saved = parsed.filter(validCard).slice(0, 250);
  } catch {}
  function validCard(row) {
    return !!row && validGame(row.game) && validSlug(row.slug) && typeof row.name === "string" && row.name.length > 0;
  }
  const key = (row) => row.game + "/" + row.slug;
  const favorite = (row) => saved.some((item) => key(item) === key(row));
  function toggle(row) {
    saved = favorite(row) ? saved.filter((item) => key(item) !== key(row)) : [row, ...saved].slice(0, 250);
    try {
      DeckDiskStorage.preferences.setItem(saveKey, JSON.stringify(saved));
    } catch {}
  }
  // Rejects on failure, timeout or when a newer request of the same kind replaced this one; callers drop stale results.
  /**
   * @template {"collectionSearch" | "modCollections" | "collectionDetails" | "collectionGamesSearch"} A
   * @param {A} action
   * @param {BridgeRequests[A]} data
   */
  async function call(action, data) {
    const reply = await DeckBridge.request(action, data);
    if (reply.status !== "ok" || !reply.data || reply.data.error) throw new Error(reply.status);
    return reply.data.result ?? reply.data.rows;
  }
  const button = (label, css, fn) => {
    const b = btn(label, css, fn);
    b.type = "button";
    return b;
  };
  const search = (caption, max = 100) => {
    const e = el("input");
    e.type = "search";
    e.maxLength = max;
    e.placeholder = caption;
    return e;
  };
  function labelFor(title, control, css) {
    const l = el("label", css);
    l.append(el("span", "", title), control);
    return l;
  }
  function live(e) {
    e.setAttribute("role", "status");
    return e;
  }
  function image(raw) {
    const src = imageSource(raw);
    if (!src) return null;
    const img = el("img");
    img.src = src;
    img.alt = "";
    img.loading = "lazy";
    img.referrerPolicy = "no-referrer";
    return img;
  }
  function official(raw) {
    try {
      const u = new URL(raw);
      return u.protocol === "https:" &&
        ["www.nexusmods.com", "nexusmods.com", "next.nexusmods.com", "collections.nexusmods.com"].includes(
          u.hostname,
        ) &&
        !u.port &&
        !u.username &&
        !u.password
        ? u.href
        : "";
    } catch {
      return "";
    }
  }
  const onNexus = (text, url) =>
    official(url) ? button(text, "secondary", () => send("openDescriptionLink", official(url))) : null;
  function collectionLink(raw) {
    if (!official(raw)) return null;
    const u = new URL(raw),
      m = u.pathname.match(
        /^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/collections\/([a-z0-9][a-z0-9_-]{0,79})(?:\/revisions\/([1-9][0-9]{0,6}))?\/?$/,
      );
    return m ? { game: m[1], slug: m[2], revision: Number(m[3]) || 0, name: m[2] } : null;
  }
  function favoriteButton(row, after) {
    const b = button("", "secondary", () => {
      toggle(row);
      sync();
      after?.();
    });
    function sync() {
      const marked = favorite(row);
      b.textContent = marked ? "★" : "☆";
      b.setAttribute("aria-pressed", String(marked));
      b.title = t(marked ? "Remove from favorites" : "Add to favorites");
      b.setAttribute("aria-label", b.title);
    }
    sync();
    return b;
  }
  function metadata(row) {
    const box = el("div", "ndc-metadata"),
      identity = el("div", "ndc-identity"),
      stats = el("div", "ndc-stats");
    identity.append(el("strong", "", row.gameName || label(row.game)));
    if (row.author) identity.append(el("span", "", row.author));
    if (row.adult) identity.append(el("span", "ndc-adult", "18+"));
    function chip(icon, text, caption) {
      const badge = el("span", "ndc-chip"),
        symbol = el("span", "ndc-chip-icon", icon);
      symbol.setAttribute("aria-hidden", "true");
      badge.title = caption;
      badge.setAttribute("aria-label", caption);
      badge.append(symbol, el("span", "", text));
      stats.append(badge);
    }
    if (Number.isFinite(row.modCount)) chip("▤", num(row.modCount), t("Mods: {0}", num(row.modCount)));
    if (row.endorsements) chip("★", num(row.endorsements), t("Endorsements") + ": " + num(row.endorsements));
    if (row.ratingCount && row.rating != null) {
      const score = new Intl.NumberFormat(DeckLocale.language, { style: "percent", maximumFractionDigits: 1 }).format(
        row.rating / 100,
      );
      chip("♥", score, t("Rating") + ": " + score + " · " + num(row.ratingCount));
    }
    if (row.downloads) chip("↓", num(row.downloads), t("Downloads") + ": " + num(row.downloads));
    box.append(identity, stats);
    if (row.updated) {
      const time = el("time", "ndc-updated", formatDate(row.updated));
      time.dateTime = row.updated;
      time.title = t("Updated") + ": " + time.textContent;
      box.append(time);
    }
    return box;
  }
  function card(row, enter, rerender) {
    const box = el("article", "ndc-card"),
      art = el("div", "ndc-art"),
      thumb = image(row.image);
    const placeholder = () => art.replaceChildren(el("span", "ndc-art-placeholder", "▤"));
    placeholder();
    if (thumb) {
      thumb.className = "ndc-art-front";
      art.append(thumb);
      const fit = () => {
        if (!thumb.naturalHeight || !thumb.naturalWidth) return;
        const ratio = thumb.naturalWidth / thumb.naturalHeight;
        if (ratio < 1.38 || ratio > 2.42) {
          art.classList.add("ndc-art-contain");
          const backdrop = image(row.image);
          backdrop.className = "ndc-art-back";
          art.prepend(backdrop);
        }
        art.querySelector(".ndc-art-placeholder")?.remove();
      };
      thumb.addEventListener("load", fit, { once: true });
      thumb.addEventListener("error", placeholder, { once: true });
      if (thumb.complete && thumb.naturalHeight) {
        fit();
        thumb.removeEventListener("load", fit);
      }
    }
    const base = el("div", "ndc-card-main"),
      title = el("h3"),
      actions = el("div", "ndc-actions");
    const open = button(row.name, "ndc-link", () => enter(row, open));
    open.title = row.name;
    title.append(open);
    const openAction = button(t("Open collection"), "secondary", () => enter(row, openAction));
    actions.append(openAction, favoriteButton(row, rerender));
    base.append(title, metadata(row));
    if (row.summary?.trim()) base.append(el("p", "ndc-summary", row.summary.trim()));
    base.append(actions);
    box.append(art, base);
    return box;
  }
  function pager(where, result, reload) {
    where.replaceChildren();
    if (!result || !result.pageSize) {
      where.hidden = true;
      return;
    }
    const count = Math.max(1, Math.min(416, Math.ceil(result.total / result.pageSize)));
    where.hidden = count === 1;
    if (where.hidden) return;
    const prev = button(t("← Back"), "secondary", () => reload(result.page - 1)),
      next = button(t("Next →"), "secondary", () => reload(result.page + 1));
    prev.disabled = result.page === 0;
    next.disabled = result.page >= count - 1;
    const jump = el("form", "catalog-jump"),
      n = el("input");
    jump.noValidate = true;
    n.type = "text";
    n.inputMode = "numeric";
    n.pattern = "[0-9]+";
    n.maxLength = 5;
    n.autocomplete = "off";
    n.value = String(result.page + 1);
    n.setAttribute("aria-label", t("Page"));
    const total = el("span", "", t("of ") + num(count));
    total.setAttribute("data-page-total", "");
    const go = el("button", "secondary", t("Go"));
    go.type = "submit";
    jump.append(el("span", "", t("Page")), n, total, go);
    n.oninput = () => n.removeAttribute("aria-invalid");
    jump.onsubmit = (e) => {
      e.preventDefault();
      const raw = n.value.trim(),
        p = Number(raw);
      if (!/^\d+$/.test(raw) || p < 1 || p > count) {
        n.setAttribute("aria-invalid", "true");
        notice(t("Enter a page number from 1 to {0}.", num(count)));
        n.focus();
        n.select();
        return;
      }
      n.value = String(p);
      n.removeAttribute("aria-invalid");
      if (p - 1 !== result.page) reload(p - 1);
    };
    where.append(prev, jump, next);
  }
  function drawList(result) {
    const rows = (result.rows || []).filter(validCard);
    status.textContent = rows.length ? t("Collections: {0}", num(result.total)) : t("No collections found.");
    list.replaceChildren(
      ...rows.map((row) =>
        card(row, openFromList, () => {
          if (savedOnly.checked) load(0);
        }),
      ),
    );
    pager(top, result, changePage);
    pager(bottom, result, changePage);
  }
  function changePage(n) {
    load(n);
    root.scrollIntoView({ block: "start" });
  }
  async function load(n) {
    const version = ++listRev;
    status.textContent = t("Fetching results…");
    list.replaceChildren();
    pager(top, null);
    pager(bottom, null);
    const term = query.value.trim(),
      game = gameSelect.value,
      currentSort = sort.value,
      adult = $("ndcAdult").checked ? "any" : "";
    try {
      let result;
      if (savedOnly.checked) {
        const lower = term.toLocaleLowerCase();
        const pool = saved.filter(
          (x) =>
            (adult || !x.adult) &&
            (!game || x.game === game) &&
            (!lower ||
              [x.name, x.summary, x.author].some((v) =>
                String(v || "")
                  .toLocaleLowerCase()
                  .includes(lower),
              )),
        );
        if (currentSort === "new") pool.sort((a, b) => (b.updated || "").localeCompare(a.updated || ""));
        if (currentSort === "likes" || currentSort === "rating")
          pool.sort(
            (a, b) =>
              Number(b[currentSort === "likes" ? "endorsements" : "rating"] || 0) -
              Number(a[currentSort === "likes" ? "endorsements" : "rating"] || 0),
          );
        result = { rows: pool.slice(n * 24, n * 24 + 24), total: pool.length, page: n, pageSize: 24 };
      } else result = await call("collectionSearch", { game, term, sort: currentSort, page: String(n), adult });
      if (version === listRev) drawList(result);
    } catch {
      if (version === listRev)
        status.replaceChildren(
          t("Could not load collections."),
          " ",
          button(t("Retry"), "secondary", () => load(n)),
        );
    }
  }
  function drawGameRows(rows = availableGames) {
    availableGames = rows;
    rows = DeckGameOrder.combine(rows, gameWords.value, DeckGameOrder.current("collections"));
    const previous = gameSelect.selectedOptions[0];
    gameSelect.replaceChildren(new Option(t("All games"), ""));
    if (previous?.value && !rows.some((x) => x.domain === previous.value)) gameSelect.append(previous);
    for (const item of rows)
      if (validGame(item.domain)) gameSelect.append(new Option(item.name || label(item.domain), item.domain));
    gameSelect.value = previous?.value || "";
  }
  async function games(term) {
    const version = ++gameRev;
    try {
      const items = await call("collectionGamesSearch", { term });
      if (version === gameRev) drawGameRows(items || []);
    } catch {}
  }
  function init() {
    if (root) return;
    root = $("deckCollections");
    list = $("ndcList");
    status = $("ndcStatus");
    top = $("ndcTop");
    bottom = $("ndcBottom");
    detail = $("ndcDetail");
    filter = $("ndcCatalog");
    form = $("ndcFilters");
    query = $("ndcQuery");
    gameWords = $("ndcGameWords");
    gameSelect = $("ndcGame");
    sort = $("ndcSort");
    savedOnly = $("ndcSaved");
    gameSelect.closest("label").after(DeckGameOrder.control("collectionGameSort", "collections", () => drawGameRows()));
    drawGameRows(
      ["skyrimspecialedition", "cyberpunk2077", "baldursgate3", "fallout4", "stardewvalley"].map((domain) => ({
        domain,
        name: label(domain),
      })),
    );
    form.onsubmit = (e) => {
      e.preventDefault();
      load(0);
    };
    gameSelect.onchange = sort.onchange = savedOnly.onchange = $("ndcAdult").onchange = () => load(0);
    let timer;
    gameWords.oninput = () => {
      clearTimeout(timer);
      timer = setTimeout(() => games(gameWords.value.trim()), 250);
    };
  }
  function sync() {
    init();
    const was = active;
    active = view === "collections";
    root.hidden = !active;
    if (!active) {
      if (was) {
        detailRev++;
        detailCard = null;
        detailState = null;
        detailAdult = "";
        owner = null;
        filter.hidden = false;
        detail.hidden = true;
        detail.replaceChildren();
      }
      return;
    }
    if (!started) {
      started = true;
      games("");
      load(0);
    }
  }
  function openFromList(row, trigger) {
    /** @type {ScrollToOptions} */
    const origin = { left: scrollX, top: scrollY, behavior: "instant" };
    show(row, 0, () => {
      (trigger?.isConnected ? trigger : query).focus({ preventScroll: true });
      scrollTo(origin);
    });
  }
  function openFromMod(row, d) {
    if (!validCard(row)) return;
    const v = view;
    $("dialog").close();
    selectView("collections");
    show(
      row,
      0,
      () => {
        selectView(v);
        showCatalogDetails(d.c, "collections");
      },
      true,
      null,
      "any",
    );
  }
  function browseForGame(domain) {
    if (!validGame(domain)) return;
    $("dialog").close();
    selectView("collections");
    closeDetail(false);
    if (!Array.from(gameSelect.options).some((o) => o.value === domain))
      gameSelect.append(new Option(label(domain), domain));
    gameSelect.value = domain;
    query.value = "";
    savedOnly.checked = false;
    load(0);
    root.scrollIntoView({ block: "start" });
  }
  function closeDetail(back = true) {
    detailRev++;
    detailCard = null;
    detailState = null;
    detailAdult = "";
    filter.hidden = false;
    detail.hidden = true;
    detail.replaceChildren();
    const restore = owner;
    owner = null;
    if (back && restore) restore();
    else if (active) {
      root.scrollIntoView({ block: "start" });
      $("ndcQuery").focus({ preventScroll: true });
    }
  }
  async function show(
    row,
    revision = 0,
    returnTo = owner,
    scroll = true,
    remember = null,
    adult = $("ndcAdult").checked ? "any" : "",
  ) {
    if (!validCard(row)) return;
    detailState = remember ||
      (detailCard && key(row) === key(detailCard) ? detailState : null) || {
        tab: "description",
        query: "",
        kind: "",
        limit: 60,
      };
    detailCard = row;
    detailAdult = adult;
    owner = returnTo;
    const version = ++detailRev;
    filter.hidden = true;
    detail.hidden = false;
    const back = () => {
      const control = button(t("← Back"), "secondary", () => closeDetail());
      control.dataset.collectionBack = "";
      return control;
    };
    detail.replaceChildren(back(), live(el("p", "ndc-meta", t("Fetching results…"))));
    if (scroll) root.scrollIntoView({ block: "start" });
    try {
      const data = await call("collectionDetails", {
        game: row.game,
        slug: row.slug,
        revision: String(revision),
        adult,
      });
      if (version !== detailRev || !active) return;
      renderDetail(data, back(), detailState, adult);
    } catch {
      if (version !== detailRev || !active) return;
      const retry = button(t("Retry"), "secondary", () => show(row, revision, returnTo, false, null, adult));
      const site = onNexus(
        t("Nexus page ↗"),
        row.url || "https://www.nexusmods.com/" + row.game + "/collections/" + row.slug,
      );
      detail.replaceChildren(
        back(),
        live(el("p", "ndc-meta", t("Could not open this collection."))),
        retry,
        ...(site ? [site] : []),
      );
    }
  }
  function subsection(title) {
    const block = el("section", "ndc-body");
    block.append(el("h3", "", title));
    return block;
  }
  function detailTabs(state) {
    const anchor = el("div", "ndc-tabs-anchor"),
      bar = el("div", "ndc-tabs"),
      panels = {},
      tabs = [];
    bar.setAttribute("role", "tablist");
    bar.setAttribute("aria-label", t("Collections"));
    const names = [
      ["description", t("Description")],
      ["changelog", t("Changelog")],
      ["mods", t("Mods")],
    ];
    function select(index, focus = false, resetScroll = false) {
      const prev = state.tab;
      state.tab = names[index][0];
      const scrollToTop = resetScroll && prev !== state.tab && anchor.getBoundingClientRect().top < 0;
      tabs.forEach((tab, i) => {
        const selected = i === index;
        tab.tabIndex = selected ? 0 : -1;
        tab.setAttribute("aria-selected", String(selected));
        panels[names[i][0]].hidden = !selected;
      });
      if (scrollToTop) anchor.scrollIntoView({ block: "start" });
      if (focus) tabs[index].focus({ preventScroll: true });
    }
    names.forEach(([id, label], i) => {
      const tab = button(label, "ndc-tab", () => select(i, false, true)),
        panel = el("section", "ndc-tab-panel");
      tab.id = "ndc-tab-" + id;
      panel.id = "ndc-panel-" + id;
      tab.setAttribute("role", "tab");
      tab.setAttribute("aria-controls", panel.id);
      panel.setAttribute("role", "tabpanel");
      panel.setAttribute("aria-labelledby", tab.id);
      panel.tabIndex = 0;
      tab.addEventListener("keydown", (e) => {
        if (e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
        const rtl = getComputedStyle(bar).direction === "rtl" ? -1 : 1;
        const step = e.key === "ArrowRight" ? rtl : e.key === "ArrowLeft" ? -rtl : 0;
        const target = step
          ? (i + step + names.length) % names.length
          : e.key === "Home"
            ? 0
            : e.key === "End"
              ? names.length - 1
              : -1;
        if (target < 0) return;
        e.preventDefault();
        select(target, true, true);
      });
      bar.append(tab);
      tabs.push(tab);
      panels[id] = panel;
    });
    select(
      Math.max(
        0,
        names.findIndex(([id]) => id === state.tab),
      ),
    );
    detail.append(anchor, bar, ...Object.values(panels));
    return panels;
  }
  function renderDetail(data, back, state, adult) {
    const row = validCard(data.card) ? data.card : detailCard;
    const selected = data.selected || {},
      hero = el("section", "ndc-hero"),
      heading = el("div"),
      avatar = image(row.image);
    if (avatar) {
      hero.append(avatar);
      avatar.addEventListener(
        "error",
        () => {
          avatar.remove();
          hero.classList.add("ndc-noart");
        },
        { once: true },
      );
    } else hero.classList.add("ndc-noart");
    const actions = el("div", "ndc-actions");
    const site = onNexus(t("Nexus page ↗"), selected.url || row.url);
    const handoff = onNexus(
      row.schemaId === 2 ? t("Open on Nexus for Wabbajack ↗") : t("Open on Nexus for Vortex ↗"),
      selected.url || row.url,
    );
    if (data.vortexAvailable && selected.managerUrl) {
      actions.append(
        button(t("Install with Vortex"), "primary", () => send("collectionManagerOpen", selected.managerUrl)),
      );
      if (site) actions.append(site);
    } else if (handoff) actions.append(handoff);
    else if (site) actions.append(site);
    actions.append(favoriteButton(row));
    heading.append(
      el("div", "caption", t("Collections")),
      el("h1", "", row.name),
      metadata(row),
      el("p", "", row.summary || ""),
      actions,
    );
    hero.append(heading);
    const tools = el("div", "ndc-detail-tools"),
      revisions = el("select");
    const selectedNo = Number(selected.revision ?? row.revision);
    if (selectedNo > 0) detailCard = { ...row, revision: selectedNo };
    const options = new Map(
      (data.revisions || []).map((r) => [Number(typeof r === "number" ? r : (r.revision ?? r.revisionNumber)), r]),
    );
    if (selectedNo > 0 && !options.has(selectedNo)) options.set(selectedNo, selected);
    for (const [rev, r] of [...options].sort((a, b) => b[0] - a[0])) {
      if (!Number.isInteger(rev) || rev < 1) continue;
      const date = r?.updated || r?.created;
      revisions.add(new Option("v" + rev + (date ? " · " + formatDate(date) : ""), String(rev)));
    }
    if (revisions.options.length) {
      revisions.value = String(selectedNo);
      revisions.onchange = () => show(row, Number(revisions.value), owner, false, null, adult);
      tools.append(labelFor(t("Collection revision"), revisions));
    }
    const sizes = Number(selected.totalSize) > 0 ? num(Math.round(Number(selected.totalSize) / 1048576)) + " MB" : "";
    if (sizes || selected.gameVersions?.length)
      tools.append(
        el(
          "p",
          "ndc-meta",
          [
            sizes,
            (selected.gameVersions || [])
              .map((v) => (typeof v === "string" ? v : v.version || v.name))
              .filter(Boolean)
              .join(", "),
          ]
            .filter(Boolean)
            .join(" · "),
        ),
      );
    detail.replaceChildren(back, hero, tools);
    const download = DeckCollectionDownloads.controls(row, selected);
    if (download?.children.length) detail.append(download);
    const tags = [...(data.badges || []), row.category, ...(data.tags || [])].filter(Boolean);
    if (tags.length) {
      const chips = el("div", "ndc-chips");
      for (const tag of new Set(tags)) chips.append(el("span", "tag", tag));
      detail.append(chips);
    }
    const panels = detailTabs(state);
    const gallery = (data.media || [])
      .map((item) => ({ title: item.title, src: imageSource(item.url) }))
      .filter((item) => item.src);
    if (gallery.length) {
      const gallerySection = subsection(t("Images")),
        strip = el("div", "ndc-gallery");
      gallery.forEach((item, index) => {
        const a = button("", "secondary", () =>
          showGalleryViewer(
            gallery.map((x) => x.src),
            index,
            a,
          ),
        );
        a.setAttribute("aria-label", item.title || t("Images"));
        a.append(image(item.src));
        strip.append(a);
      });
      gallerySection.append(strip);
      panels.description.append(gallerySection);
    }
    if (data.description) {
      const desc = subsection(t("Description"));
      desc.append(descriptionBlock(CollectionMarkdown.markup(data.description), null, true));
      panels.description.append(desc);
    } else panels.description.append(el("p", "ndc-meta", t("No full description available.")));
    if (selected.installationInfo) {
      const instructions = subsection(t("Installation instructions"));
      instructions.append(descriptionBlock(CollectionMarkdown.markup(selected.installationInfo), null, true));
      panels.description.append(instructions);
    }
    if (selected.changelog) {
      const changes = subsection(t("Changelog"));
      changes.append(descriptionBlock(CollectionMarkdown.markup(selected.changelog), null, true));
      panels.changelog.append(changes);
    } else panels.changelog.append(el("p", "ndc-meta", t("No entries yet.")));
    const items = Array.isArray(selected.items) ? selected.items : [];
    const contents = subsection(t("Collection contents")),
      controls = el("div", "ndc-native-search"),
      q = search(t("Search by mod name…")),
      choice = el("select"),
      matches = live(el("span", "ndc-meta")),
      output = el("div"),
      more = button(t("Show more"), "secondary", () => {
        state.limit += 60;
        draw(false);
      });
    q.setAttribute("aria-label", q.placeholder);
    for (const [value, name] of [
      ["", t("All")],
      ["required", t("Required")],
      ["optional", t("Optional")],
    ])
      choice.add(new Option(name, value));
    choice.setAttribute("aria-label", t("Collection contents"));
    controls.append(q, choice, matches);
    q.value = state.query;
    choice.value = state.kind;
    function draw(reset = true) {
      if (reset) state.limit = 60;
      state.query = q.value;
      state.kind = choice.value;
      const term = q.value.trim().toLocaleLowerCase();
      const filtered = items.filter(
        (item) =>
          (!choice.value || (choice.value === "optional") === !!item.optional) &&
          (!term ||
            [item.name, item.modName, item.fileName].some((v) =>
              String(v || "")
                .toLocaleLowerCase()
                .includes(term),
            )),
      );
      matches.textContent = t("Mods: {0}", num(filtered.length));
      output.replaceChildren(
        ...filtered.slice(0, state.limit).map((item) => {
          const line = el("div", "ndc-row"),
            name = item.modName || item.name || item.fileName || "—";
          const gid = item.game || row.game,
            id = Number(item.modId);
          if (validGame(gid) && Number.isSafeInteger(id) && id > 0)
            line.append(
              button(name, "ndc-link", () => offerDeckLink("https://www.nexusmods.com/" + gid + "/mods/" + id)),
            );
          else line.append(el("strong", "", name));
          line.append(
            el(
              "span",
              "ndc-meta",
              [
                item.fileName && item.fileName !== name ? item.fileName : "",
                item.version,
                item.optional ? t("Optional dependency") : t("Required dependency"),
              ]
                .filter(Boolean)
                .join(" · "),
            ),
          );
          return line;
        }),
      );
      if (!filtered.length) output.append(el("p", "ndc-meta", t("Nothing matches these filters.")));
      more.hidden = filtered.length <= state.limit;
    }
    q.oninput = () => draw();
    choice.onchange = () => draw();
    draw(false);
    contents.append(controls, output, more);
    panels.mods.append(contents);
    if (selected.resources?.length) {
      const links = subsection(t("External resources"));
      for (const resource of selected.resources) {
        const line = el("div", "ndc-row"),
          link = deckLinkRoutes.valid(resource.url);
        line.append(
          link ? button(resource.name, "ndc-link", () => offerDeckLink(link.href)) : el("strong", "", resource.name),
          el(
            "span",
            "ndc-meta",
            [resource.author, resource.version, resource.optional ? t("Optional dependency") : t("Required dependency")]
              .filter(Boolean)
              .join(" · "),
          ),
        );
        links.append(line);
      }
      panels.mods.append(links);
    }
  }
  function renderModPane(d, pane) {
    if (!d?.c?.mod?.uid || d.c.mod.modId <= 0) {
      pane.append(el("p", "ndc-meta", t("No collections found.")));
      return;
    }
    let entry = seen.get(d);
    if (!entry) {
      entry = { page: 0, result: null, pending: false, error: false };
      seen.set(d, entry);
    }
    const node = el("section"),
      message = live(el("p", "ndc-meta")),
      results = el("div", "ndc-grid"),
      pages = el("nav", "catalog-pages");
    node.append(message, results, pages);
    pane.append(node);
    function paint() {
      if (d.tab !== "collections" || !node.isConnected) return;
      results.replaceChildren();
      message.replaceChildren();
      pager(pages, null);
      if (entry.pending) {
        message.textContent = t("Fetching results…");
        return;
      }
      if (entry.error) {
        message.append(
          t("Could not load collections."),
          " ",
          button(t("Retry"), "secondary", () => request(entry.page)),
        );
        return;
      }
      const result = entry.result;
      if (!result) return;
      message.textContent = result.total ? t("Collections: {0}", num(result.total)) : t("No collections found.");
      for (const row of (result.rows || []).filter(validCard)) results.append(card(row, (x) => openFromMod(x, d)));
      pager(pages, result, request);
    }
    async function request(n) {
      if (entry.pending) return;
      entry.page = n;
      entry.pending = true;
      entry.error = false;
      entry.render?.();
      try {
        entry.result = await call("modCollections", { uid: d.c.mod.uid, sort: "likes", page: String(n), adult: "any" });
      } catch {
        entry.error = true;
      } finally {
        entry.pending = false;
        entry.render?.();
      }
    }
    entry.render = paint;
    paint();
    if (!entry.result && !entry.pending && !entry.error) request(0);
  }
  function openLink(row) {
    init();
    if (!validCard(row)) return;
    const v = view,
      previous = detailCard,
      previousOwner = owner,
      previousState = detailState,
      previousAdult = detailAdult;
    selectView("collections");
    const same = previous && key(row) === key(previous);
    show(
      row,
      row.revision || 0,
      v !== "collections"
        ? () => selectView(v)
        : previous && !same
          ? () => show(previous, previous.revision || 0, previousOwner, true, previousState, previousAdult)
          : previousOwner,
      true,
      null,
      same ? previousAdult : undefined,
    );
  }
  function refreshGameOrder() {
    if (gameSelect) drawGameRows();
  }
  DeckBridge.on("state", () => refreshGameOrder());
  return { sync, renderModPane, browseForGame, collectionLink, openLink, refreshGameOrder };
})();
// Loaded as an ES module; nothing outside this file uses its top-level names.
export {};
