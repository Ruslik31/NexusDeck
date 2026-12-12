"use strict";
import { publish } from "./deck-globals.js";
import { DeckLocale, t } from "./deck-locale.js";
import { $, btn, el, send } from "./deck-dom.js";
import {
  categories,
  clearFileView,
  displayBytes,
  displayedFileDownload,
  formatDate,
  label,
  modal,
  openDownloads,
  requestFileBadges,
  startManagerDownload,
} from "./deck.js";
import { imageSource } from "./catalog-rules.js";
import { catalogTagChips, catRows, latestReply } from "./catalog.js";
import {
  cancelNativeSection,
  clearInlineNexus,
  mountNativeSection,
  readMedia,
  showNexusVideo,
} from "./nexus-sections.js";
import { recordViewingHistory, saveViewedCovers } from "./viewing-history.js";
import { renderModAuthors } from "./catalog-authors.js";
import { modResizeHandles } from "./deck-layout.js";
import { DeckBridge } from "./bridge.js";
import { DeckDependencies } from "./mod-dependencies.js";
import { NexusDescription } from "./nexus-description.js";
import { offerDeckLink } from "./deck-links.js";
import { DeckTranslation } from "./deck-translation.js";
import { DeckModRelations } from "./mod-relations.js";
import { DeckCollections } from "./collections.js";
// The mod sheet the catalog, library and history open: its cover and gallery, tabs, files with
// their download marks, the description and the Nexus panes. catalog.js owns the search and list.
// Names the host or the native QA use by name; see deck-globals.js.
publish({
  galleryViewer: [() => galleryViewer],
  closeGalleryViewer: [() => closeGalleryViewer],
  mountMediaViewer: [() => mountMediaViewer],
  showGalleryViewer: [() => showGalleryViewer],
  modSheet: [() => modSheet],
  downloadMarks: [() => downloadMarks],
  modTabs: [() => modTabs],
  statusOfMod: [() => statusOfMod],
  catalogBadge: [() => catalogBadge],
  updateModCover: [() => updateModCover],
  // @ts-expect-error QA replaces this function by name; internal calls must see the replacement.
  showModFromLibrary: [() => showModFromLibrary, (v) => (showModFromLibrary = v)],
  showCatalogDetails: [() => showCatalogDetails],
  switchModTab: [() => switchModTab],
  acceptCatalogFileBadges: [() => acceptCatalogFileBadges],
  descriptionBlock: [() => descriptionBlock],
  fileDescription: [() => fileDescription],
  applyModFileReceipt: [() => applyModFileReceipt],
  renderModPane: [() => renderModPane],
});

export let detailRequest = 0;
const nexusReaderTabs = {
  activity: ["logs", t("Activity log")],
  posts: ["posts", t("Posts")],
  bugs: ["bugs", t("Bugs")],
  videos: ["videos", t("Videos")],
  docs: ["docs", t("Documentation")],
  articles: ["articles", t("Articles")],
  forum: ["forum", t("Forum")],
  stats: ["stats", t("Statistics")],
};
export let galleryViewer = null;
export function closeGalleryViewer() {
  const g = galleryViewer;
  if (!g) return;
  galleryViewer = null;
  g.node.remove();
  if (g.own && $("dialog").open) $("dialog").close();

  if (g.anchor?.isConnected) g.anchor.focus({ preventScroll: true });
}
export function mountMediaViewer(node, anchor) {
  const dialog = $("dialog"),
    own = !dialog.open;
  if (own) modal([]);
  dialog.append(node);
  galleryViewer = { node, anchor, own };
}
export function showGalleryViewer(images, index, anchor) {
  closeGalleryViewer();
  const node = el("div", "media-viewer"),
    photo = el("img"),
    actions = el("div", "media-viewer-actions"),
    caption = el("span", ""),
    prev = btn("←", "secondary", () => step(-1)),
    next = btn("→", "secondary", () => step(1)),
    full = btn(t("100% / Fit"), "secondary", () => {
      node.classList.toggle("media-actual");
    }),
    exitButton = btn(t("Close ×"), "secondary", closeGalleryViewer);
  node.setAttribute("role", "dialog");
  node.setAttribute("aria-modal", "true");
  node.setAttribute("aria-label", t("Image viewer"));
  const stage = el("div", "media-viewer-stage");
  photo.alt = t("Mod image");
  photo.referrerPolicy = "no-referrer";
  function show() {
    photo.src = images[index];
    caption.textContent = index + 1 + " / " + images.length;
    prev.disabled = index === 0;
    next.disabled = index === images.length - 1;
    stage.scrollTo(0, 0);
  }
  function step(offset) {
    index = Math.max(0, Math.min(images.length - 1, index + offset));
    show();
  }
  node.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      closeGalleryViewer();
    }
    if (e.key === "ArrowLeft" || e.key === "ArrowRight") {
      e.preventDefault();
      step(e.key === "ArrowLeft" ? -1 : 1);
    }
    if (e.key === "Tab") {
      const buttons = [...actions.querySelectorAll("button:not(:disabled)")],
        first = buttons[0],
        last = buttons.at(-1);
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last?.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first?.focus();
      }
    }
  });
  node.addEventListener("pointerdown", (e) => {
    if (e.target === node) closeGalleryViewer();
  });
  actions.append(prev, caption, next, full, exitButton);
  stage.append(photo);
  node.append(actions, stage);
  mountMediaViewer(node, anchor);
  show();
  exitButton.focus();
}
export let modSheet = null,
  modFilesSerial = 0,
  modLatestSerial = 0;
export const downloadMarks = new Map();
export const modTabs = [
  ["desc", t("Description")],
  ["translations", t("Translations")],
  ["files", t("Downloads")],
  ["req", t("Requirements")],
  ["posts", t("Posts")],
  ["bugs", t("Bugs")],
  ["images", t("Images")],
  ["videos", t("Videos")],
  ["logs", t("Versions")],
  ["activity", t("Log")],
  ["dependents", t("Mods using this mod")],
  ["collections", t("Collections containing this mod")],
  ["forum", t("Forum")],
  ["articles", t("Articles")],
  ["docs", t("Documentation")],
  ["stats", t("Statistics")],
];
export function statusOfMod(c) {
  const m = c.mod,
    mark = downloadMarks.get(m.uid) || c.mark;
  if (mark && (mark.kind !== "unknown" || !m.downloaded)) return mark;
  return m.downloaded || m.changed === true
    ? { kind: m.changed === true ? "update" : "downloaded", downloaded: m.downloaded }
    : { kind: "unknown" };
}
export function catalogBadge(c) {
  const mark = statusOfMod(c);
  const words = {
    update: t("Update available"),
    downloaded: t("Downloaded"),
    none: t("Not downloaded"),
    unknown: t("Download history not checked"),
  };
  const row = el("div", "mod-status"),
    badge = el("span", "tag status-" + mark.kind, words[mark.kind] || words.unknown);
  row.append(badge);
  if (mark.downloaded) {
    const dt = new Date(mark.downloaded);
    if (!Number.isNaN(+dt)) {
      const time = el("time", "", t("Downloaded ") + formatDate(mark.downloaded));
      time.dateTime = mark.downloaded;
      time.title = dt.toLocaleString(DeckLocale.language);
      row.append(time);
    }
  } else if (mark.kind === "downloaded" || mark.kind === "update") row.append(el("small", "", t("Unknown date")));
  return row;
}
export function updateModCover(d) {
  const { head, c, detail } = d,
    m = c.mod;
  const choices = [...new Set([detail?.picture, c.picture, m.image].map(imageSource).filter(Boolean))];
  if (!choices.length) return;
  const existing = head.querySelector(".mod-cover");
  const preferred = choices[0];
  if (existing?.dataset.request === preferred || d.coverRequest === preferred) return;
  d.coverRequest = preferred;
  const cover = btn("", "mod-cover", () => showGalleryViewer([photo.currentSrc || photo.src], 0, cover));
  const photo = el("img");
  photo.alt = "";
  photo.decoding = "async";
  photo.referrerPolicy = "no-referrer";
  cover.dataset.request = preferred;
  cover.title = t("Open full-size cover");
  cover.setAttribute("aria-label", cover.title);
  let index = 0;
  photo.onload = () => {
    if (!head.isConnected || d !== modSheet || d.coverRequest !== preferred) return;
    const previous = head.querySelector(".mod-cover");
    if (previous !== cover) {
      if (previous) previous.replaceWith(cover);
      else head.append(cover);
    }
  };
  photo.onerror = () => {
    if (++index < choices.length) photo.src = choices[index];
  };
  cover.append(photo);
  photo.src = preferred;
}
export function showModFromLibrary(m, tab = "desc") {
  const existing = catRows.find((x) => x.mod.uid === m.uid);
  showCatalogDetails(existing || { mod: m, gameName: label(m.game), category: "", downloads: null }, tab);
}
export function cancelNexusPane(sheet) {
  if (!sheet) return;
  // Aborting a request settles it in the UI at once and tells the host to stop it (DeckBridge "cancelRequest").
  DeckModRelations.cancel(sheet);
  if (nexusReaderTabs[sheet.tab]) cancelNativeSection();
}
export function showCatalogDetails(c, tab = "desc", files = null, preferredDownload = null) {
  cancelNexusPane(modSheet);
  if (c.mod.modId > 0)
    recordViewingHistory({ ...c.mod, image: c.mod.image || c.picture || "" }, statusOfMod(c), c.gameName);
  clearFileView();
  const sheet = el("div", "mod-sheet"),
    head = el("div", "mod-sheet-head"),
    tabs = el("div", "mod-tabs"),
    pane = el("div", "mod-tab-panel"),
    footer = el("div", "mod-sheet-footer");
  const heading = el("div", "mod-sheet-heading");
  const authorMeta = el("div", "mod-meta");
  heading.append(
    el("div", "caption", [c.gameName, c.category].filter(Boolean).join(" · ")),
    el("h2", "", c.mod.name),
    authorMeta,
    catalogBadge(c),
  );
  head.append(heading);
  renderModAuthors(authorMeta, c);
  tabs.setAttribute("role", "tablist");
  tabs.setAttribute("aria-label", t("Mod sections"));
  pane.id = "mod-tab-panel";
  pane.setAttribute("role", "tabpanel");
  pane.tabIndex = 0;
  const status = el("span", "mod-quick-note");
  status.setAttribute("role", "status");
  const quick = btn(t("↓ Latest version"), "primary mod-quick", () => downloadLatestFromSheet());
  quick.title = t("Download the latest main file in the background");
  footer.append(
    btn(t("Nexus page ↗"), "secondary", () =>
      send(
        "open",
        c.mod.uid,
        nexusReaderTabs[modSheet?.tab]?.[0] ||
          (modSheet?.tab === "images" ? "images" : modSheet?.tab === "files" ? "files" : ""),
      ),
    ),
    status,
    quick,
  );
  sheet.append(head, tabs, pane, footer, ...modResizeHandles());
  modSheet = {
    c,
    authorMeta,
    tab: "",
    detail: null,
    files,
    preferredDownload,
    filesPending: false,
    filesError: false,
    filesId: "",
    websiteFilesId: "",
    latestId: "",
    tabs,
    pane,
    quick,
    status,
    head,
  };
  modal([sheet]);
  updateModCover(modSheet);
  switchModTab(tab);
  const detailId = ++detailRequest,
    uid = c.mod.uid;
  DeckBridge.request("catalogDetails", { uid }).then((reply) => {
    if (detailId !== detailRequest) return;
    acceptCatalogDetails(reply.status === "ok" && reply.data ? reply.data : { uid, error: true });
  });
}
export function switchModTab(tab) {
  const d = modSheet;
  if (!d) return;
  cancelNexusPane(d);
  d.tab = tab;
  d.tabs.replaceChildren();
  for (const [key, labelText] of modTabs) {
    const tabButton = btn(labelText, "mod-tab", () => {
      if (d.tab !== key) switchModTab(key);
    });
    tabButton.id = "mod-tab-" + key;
    tabButton.dataset.modTab = key;
    tabButton.setAttribute("role", "tab");
    tabButton.setAttribute("aria-controls", d.pane.id);
    tabButton.setAttribute("aria-selected", String(key === tab));
    tabButton.tabIndex = key === tab ? 0 : -1;
    tabButton.onkeydown = (e) => {
      const index = modTabs.findIndex((x) => x[0] === key),
        n = modTabs.length;
      const next =
        e.key === "ArrowRight"
          ? (index + 1) % n
          : e.key === "ArrowLeft"
            ? (index + n - 1) % n
            : e.key === "Home"
              ? 0
              : e.key === "End"
                ? n - 1
                : -1;
      if (next >= 0) {
        e.preventDefault();
        switchModTab(modTabs[next][0]);
        $("mod-tab-" + modTabs[next][0])?.focus();
      }
    };
    d.tabs.append(tabButton);
  }
  d.pane.setAttribute("aria-labelledby", "mod-tab-" + tab);
  d.pane.scrollTop = 0;
  renderModPane();
  if ((tab === "files" || tab === "logs") && !d.files && !d.filesError && !d.filesPending) requestModFiles();
  if (tab === "files" && d.files?.files?.length) d.websiteFilesId = requestFileBadges(d.c.mod.uid, "catalog");
}
function requestModFiles() {
  const d = modSheet;
  if (!d || d.filesPending) return;
  d.filesError = false;
  d.filesPending = true;
  const id = (d.filesId = String(++modFilesSerial));
  renderModPane();
  DeckBridge.request("catalogFiles", { uid: d.c.mod.uid }).then((reply) =>
    acceptModFiles(d, id, reply.status === "ok" && reply.data ? reply.data : { error: true }),
  );
}
function downloadLatestFromSheet() {
  const d = modSheet;
  if (!d || d.quick.disabled) return;
  d.quick.disabled = true;
  d.status.textContent = t("Finding the main file…");
  const id = (d.latestId = String(++modLatestSerial)),
    uid = d.c.mod.uid;
  DeckBridge.request("downloadLatest", { uid }).then((reply) => acceptSheetLatest({ ...latestReply(reply), uid, id }));
}
function acceptSheetLatest(d) {
  const sheet = modSheet;
  if (sheet?.latestId !== d.id || sheet.c.mod.uid !== d.uid || !sheet.quick.isConnected || !$("dialog").open) return;
  sheet.quick.disabled = false;
  sheet.status.textContent =
    d.error ||
    (d.choose || d.requirements || d.qa ? "" : d.version ? t("Queued · v") + d.version : t("Added to queue"));
  if (d.choose) {
    sheet.preferredDownload = "download";
    sheet.files = d.data || null;
    sheet.filesPending = false;
    sheet.filesError = false;
    sheet.filesId = "";
    switchModTab("files");
  } else if (d.requirements && d.fileId > 0) void DeckDependencies.prompt(d.uid, d.fileId);
  if (d.qa) window.qaLatest = d;
}
export function acceptCatalogFileBadges(uid, id, rows) {
  const sheet = modSheet;
  if (sheet?.c.mod.uid !== uid || sheet.websiteFilesId !== id || !$("dialog").querySelector(".mod-sheet")) return;
  for (const row of rows) applyModFileReceipt(sheet, { uid, ...row }, true);
}
export function descriptionBlock(content, emoticons, collection = false) {
  const body = el("div", "cat-text");
  const safeImage = collection ? NexusDescription.collectionImageUrl : imageSource;
  const openImage = (url, anchor) => {
    const chosen = safeImage(url);
    if (!chosen) return;
    const images = [
      ...new Set([...body.querySelectorAll("img:not(.nd-emoticon)")].map((img) => safeImage(img.src)).filter(Boolean)),
    ];
    if (!images.includes(chosen)) images.push(chosen);
    showGalleryViewer(images, images.indexOf(chosen), anchor);
  };
  const openVideo = (url, anchor, title) => {
    const media = readMedia(url);
    if (media) showNexusVideo(media, title || t("Video from the description"), anchor);
  };
  body.append(
    NexusDescription.render(content, (url) => offerDeckLink(url), { openImage, openVideo, emoticons, collection }),
  );
  return body;
}
export function fileDescription(file) {
  const content = file?.description?.trim();
  if (!content) return null;
  const body = descriptionBlock(content);
  if (!body.textContent.trim() && !body.querySelector("img,button")) return null;
  body.classList.add("mod-file-description");
  return body;
}
function fileReceiptMark(downloaded) {
  if (!downloaded) return null;
  const label = t("Downloaded: ") + formatDate(downloaded);
  const mark = el("span", "mod-file-downloaded");
  mark.title = label;
  mark.setAttribute("aria-hidden", "true");
  const ns = "http://www.w3.org/2000/svg",
    svg = document.createElementNS(ns, "svg"),
    path = document.createElementNS(ns, "path");
  for (const [key, value] of Object.entries({
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    "stroke-width": "1.8",
    "stroke-linecap": "round",
    "stroke-linejoin": "round",
    focusable: "false",
  }))
    svg.setAttribute(key, value);
  path.setAttribute("d", "M7 17.5H6a4 4 0 0 1-.2-8A6 6 0 0 1 17.4 8a4.8 4.8 0 0 1 1.6 9.5h-1.2M9 16.5l2 2 4-4");
  svg.append(path);
  mark.append(svg);
  return mark;
}
function renderFileReceipt(info, file) {
  const title = info.querySelector("b"),
    meta = info.querySelector("small");
  title.querySelector(".mod-file-downloaded")?.remove();
  meta.querySelector(".mod-file-receipt-time")?.remove();
  const downloaded = displayedFileDownload(file);
  const mark = fileReceiptMark(downloaded);
  if (mark) {
    title.append(mark);
    const date = el("time", "mod-file-receipt-time", mark.title);
    date.dateTime = downloaded;
    meta.append(date);
  }
}
export function applyModFileReceipt(sheet, { uid, fileId, downloaded }, site = false) {
  if (sheet?.c.mod.uid !== uid || !sheet.files || (!site && !downloaded)) return;
  const row = sheet.files.files.find((f) => f.id === fileId);
  if (!row) return;
  if (site) row.siteDownloaded = downloaded;
  else row.downloaded = downloaded;
  const info = [...sheet.pane.querySelectorAll(".mod-file")]
    .find((x) => x.dataset.fileId === String(fileId))
    ?.querySelector(".mod-file-info");
  if (info) renderFileReceipt(info, row);
}
export function renderModPane() {
  const d = modSheet;
  if (!d) return;
  const { pane, c, tab, detail, files } = d,
    m = c.mod;
  clearInlineNexus();
  pane.replaceChildren();
  const website = (labelText, which) => btn(labelText, "secondary", () => send("open", m.uid, which));
  if (tab === "desc") {
    const content = el("div", "translate-mod-content");
    if (m.summary) content.append(el("p", "mod-summary", m.summary));
    const chips = catalogTagChips(detail?.tags || c.tags);
    if (chips.children.length) pane.append(chips);
    if (detail?.description) content.append(el("h3", "", t("Full description")), descriptionBlock(detail.description));
    else pane.append(el("p", "", detail ? t("No full description available.") : t("Loading the description…")));
    pane.append(content);
    if (content.childElementCount && detail) DeckTranslation.mount(content, m.uid + ":desc");
  } else if (tab === "req") {
    if (!detail) {
      pane.append(el("p", "", t("Loading requirements…")));
      return;
    }
    if (detail.error) {
      pane.append(el("p", "", t("Couldn't load requirements.")), website(t("Open on Nexus ↗"), "description"));
      return;
    }
    if (!detail.requirements?.length) {
      pane.append(el("p", "", t("No required files listed on Nexus.")));
      return;
    }
    DeckDependencies.renderRequirements(pane, detail.requirements);
  } else if (tab === "translations" || tab === "dependents") {
    DeckModRelations.renderModPane(d, pane);
  } else if (tab === "collections") {
    DeckCollections.renderModPane(d, pane);
  } else if (tab === "files" || tab === "logs") {
    if (!files) {
      if (d.filesError)
        pane.append(
          el("p", "", t("Couldn't get the files from Nexus.")),
          btn(t("Retry"), "secondary", requestModFiles),
          website(t("Files on Nexus ↗"), "files"),
        );
      else pane.append(el("p", "", t("Loading the file list…")));
      return;
    }
    if (tab === "logs") {
      const withNotes = files.files.filter((f) => f.changes?.length);
      if (!withNotes.length)
        pane.append(el("p", "", t("Nexus didn't provide file notes. You can read the full changelog on the website.")));
      for (const f of withNotes) {
        const row = el("details", "mod-log");
        row.append(
          el("summary", "", [f.name, f.version ? "v" + f.version : "", formatDate(f.date)].filter(Boolean).join(" · ")),
        );
        const list = el("ul");
        for (const change of f.changes) {
          const li = el("li");
          li.append(descriptionBlock(change));
          list.append(li);
        }
        row.append(list);
        pane.append(row);
      }
      pane.append(website(t("Full changelog on Nexus ↗"), "logs"));
      return;
    }
    if (!files.files.length) {
      pane.append(el("p", "", t("No files available.")), website(t("Files on Nexus ↗"), "files"));
      return;
    }
    for (const [cat, title] of categories) {
      const rows = files.files.filter((f) => f.category === cat);
      if (!rows.length) continue;
      const section = el("details", "mod-file-section");
      section.open = cat !== "OLD_VERSION";
      section.append(el("summary", "", title + " · " + rows.length));
      for (const f of rows) {
        const row = el("div", "mod-file"),
          info = el("div", "mod-file-info");
        info.append(el("b", "", f.name), el("small", ""));
        info
          .querySelector("small")
          .append(
            el(
              "span",
              "",
              [f.version ? "v" + f.version : "", f.date ? formatDate(f.date) : "", displayBytes(f.bytes)]
                .filter(Boolean)
                .join(" · "),
            ),
          );
        row.dataset.fileId = String(f.id);
        renderFileReceipt(info, f);
        const description = fileDescription(f);
        if (description) info.append(description);
        const action = btn(t("↓ Download"), d.preferredDownload === "download" ? "primary" : "secondary", () =>
          DeckDependencies.prompt(m.uid, f.id),
        );
        action.setAttribute("aria-label", t("Download ") + f.name);
        const manager = btn(
          t("Download with Manager"),
          d.preferredDownload === "manager" ? "primary" : "secondary",
          () => startManagerDownload(m.uid, f.id),
        );
        const actions = el("div", "mod-file-actions");
        actions.append(...(d.preferredDownload === "manager" ? [manager, action] : [action, manager]));
        row.append(info, actions);
        section.append(row);
      }
      pane.append(section);
    }
    const fileActions = el("div", "row");
    fileActions.append(website(t("Files on Nexus ↗"), "files"), btn(t("Open the queue"), "secondary", openDownloads));
    pane.append(fileActions);
  } else if (tab === "images") {
    const gallery = el("div", "mod-gallery"),
      candidates = [detail?.picture || c.picture || m.image];
    if (detail?.description)
      candidates.push(
        ...Array.from(descriptionBlock(detail.description).querySelectorAll("img:not(.nd-emoticon)")).map((x) => x.src),
      );
    const images = [...new Set(candidates.map(imageSource).filter(Boolean))];
    for (const [index, src] of images.entries()) {
      const open = btn("", "media-tile", () => showGalleryViewer(images, index, open));
      open.setAttribute("aria-label", t("Open image ") + (index + 1));
      const pic = el("img");
      pic.alt = "";
      pic.loading = "lazy";
      pic.referrerPolicy = "no-referrer";
      pic.src = src;
      open.append(pic);
      gallery.append(open);
    }
    if (gallery.children.length) pane.append(gallery);
    mountNativeSection(pane, m, "images");
  } else if (nexusReaderTabs[tab]) {
    mountNativeSection(pane, m, nexusReaderTabs[tab][0]);
  }
}
function acceptCatalogDetails(d) {
  const sheet = modSheet;
  if (sheet?.c.mod.uid !== d.uid || !$("dialog").querySelector(".mod-sheet")) return;
  sheet.detail = d;
  if (d.picture) saveViewedCovers([{ key: sheet.c.mod.game + ":" + sheet.c.mod.modId, image: d.picture }]);
  if (d.mark) sheet.c.mark = d.mark;
  updateModCover(sheet);
  renderModAuthors(sheet.authorMeta, sheet.c, d.uploader);
  sheet.head.querySelector(".mod-status")?.replaceWith(catalogBadge(sheet.c));
  if (["desc", "req"].includes(sheet.tab) || (sheet.tab === "images" && !galleryViewer)) renderModPane();
}
function acceptModFiles(sheet, id, d) {
  if (modSheet !== sheet || sheet.filesId !== id) return;
  sheet.filesPending = false;
  sheet.filesError = !!d.error;
  sheet.files = d.data || null;
  if ($("dialog").querySelector(".mod-sheet") && ["files", "logs"].includes(sheet.tab)) {
    renderModPane();
    if (sheet.tab === "files" && sheet.files?.files?.length)
      sheet.websiteFilesId = requestFileBadges(sheet.c.mod.uid, "catalog");
  }
}
/** The quick downloads in catalog.js and the sheet's "Latest version" share one reply counter. */
export function nextLatestSerial() {
  return ++modLatestSerial;
}
// Closing the dialog closes the sheet in it.
$("dialog").addEventListener("close", () => {
  if (!$("dialog").open) {
    cancelNexusPane(modSheet);
    modSheet = null;
    closeGalleryViewer();
  }
});
// catalog.js calls this when the host cancels the mod detail in flight.
export function cancelDetailRequest() {
  ++detailRequest;
}
