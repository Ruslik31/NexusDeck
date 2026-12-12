"use strict";
import { publish } from "./deck-globals.js";
import { DeckBridge } from "./bridge.js";
import { DeckLocale, t } from "./deck-locale.js";
import { btn, el } from "./deck-dom.js";
import { formatDate } from "./deck.js";
import { DeckTranslation } from "./deck-translation.js";
import { imageSource } from "./catalog-rules.js";
import { closeGalleryViewer, descriptionBlock, mountMediaViewer, showGalleryViewer } from "./catalog-mod.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  clearInlineNexus: [() => clearInlineNexus],
  cancelNativeSection: [() => cancelNativeSection],
  mountNativeSection: [() => mountNativeSection],
  readMedia: [() => readMedia],
  showNexusVideo: [() => showNexusVideo],
});
export let nativeSection = null;
export function clearInlineNexus() {
  cancelNativeSection();
  nativeSection = null;
}
export function cancelNativeSection() {
  nativeSection?.abort?.abort();
  if (nativeSection) nativeSection.abort = null;
}
export function mountNativeSection(pane, mod, tab) {
  cancelNativeSection();
  const root = el("section", "nd-section");
  pane.append(root);
  const state = { root, mod, tab, page: 1, item: 0, abort: null };
  nativeSection = state;
  requestNativeSection(state);
}
function requestNativeSection(state, page = 1, item = 0, fresh = false) {
  if (nativeSection !== state) return;
  state.abort?.abort();
  const abort = new AbortController();
  state.abort = abort;
  state.page = page;
  state.item = item;
  state.root.dataset.state = "loading";
  const note = el("p", "nd-section-note", t("Loading Nexus data…"));
  note.setAttribute("role", "status");
  state.root.replaceChildren(note);
  DeckBridge.request(
    "loadNexusSection",
    { uid: state.mod.uid, tab: state.tab, page: String(page), item: String(item), fresh: fresh ? "1" : "0" },
    { signal: abort.signal },
  ).then((reply) => {
    if (reply.local || nativeSection !== state || state.abort !== abort || !state.root.isConnected) return;
    state.abort = null;
    // Failed, timed out or replaced: show the section's "unavailable" state with Refresh.
    const ok = reply.status === "ok" && reply.data && typeof reply.data === "object";
    renderNativeSection(state, ok ? reply.data : { state: "unavailable" });
  });
}
export function readMedia(raw) {
  try {
    const u = new URL(raw);
    if (u.protocol !== "https:" || u.port || u.username || u.password) return null;
    let id = "";
    if (/\.(nexusmods\.com|nexus-cdn\.com)$/.test(u.hostname) && /\.(mp4|webm)$/i.test(u.pathname))
      return { src: u.href, poster: "", direct: true };
    if (["www.youtube.com", "youtube.com", "m.youtube.com", "youtu.be"].includes(u.hostname)) {
      id =
        u.hostname === "youtu.be"
          ? u.pathname.slice(1)
          : u.searchParams.get("v") || u.pathname.match(/^\/(?:embed|shorts)\/([^/]+)$/)?.[1];
      if (!/^[\w-]{11}$/.test(id || "")) return null;
      return {
        src: "https://www.youtube-nocookie.com/embed/" + id + "?autoplay=1",
        poster: "https://i.ytimg.com/vi/" + id + "/hqdefault.jpg",
      };
    }
    if (
      ["vimeo.com", "www.vimeo.com", "player.vimeo.com"].includes(u.hostname) &&
      (id = u.pathname.match(/^\/(?:video\/)?(\d{1,15})$/)?.[1])
    )
      return { src: "https://player.vimeo.com/video/" + id + "?autoplay=1", poster: "" };
  } catch {}
  return null;
}
export function showNexusVideo(media, title, anchor) {
  closeGalleryViewer();
  const node = el("div", "media-viewer"),
    top = el("div", "media-viewer-actions"),
    frame = el(media.direct ? "video" : "iframe", "nd-video-player");
  node.setAttribute("role", "dialog");
  node.setAttribute("aria-modal", "true");
  node.setAttribute("aria-label", t("Video player"));
  const close = btn(t("Close ×"), "secondary", closeGalleryViewer);
  top.append(el("strong", "", title), close);
  frame.title = title;
  if (media.direct) {
    frame.controls = true;
    frame.autoplay = true;
    frame.playsInline = true;
    frame.addEventListener("error", () => {
      if (frame.isConnected) frame.replaceWith(el("p", "nd-section-note", t("Couldn't play the Nexus video.")));
    });
  } else {
    frame.allow = "autoplay; encrypted-media; picture-in-picture; fullscreen";
    frame.allowFullscreen = true;
    frame.referrerPolicy = "strict-origin-when-cross-origin";
    frame.setAttribute("sandbox", "allow-scripts allow-same-origin allow-presentation");
  }
  frame.src = media.src;
  node.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      closeGalleryViewer();
    }
  });
  node.append(top, frame);
  mountMediaViewer(node, anchor);
  close.focus();
}
function renderNativeSection(state, data) {
  const { root, tab, page, item } = state,
    groups = Array.isArray(data.groups) ? data.groups : [];
  root.dataset.state = data.state || "unavailable";
  root.replaceChildren();
  const toolbar = el("div", "nd-section-bar"),
    status = el("span", "nd-section-note");
  status.setAttribute("role", "status");
  const search = el("input", "nd-section-search");
  search.type = "search";
  search.placeholder = t("Search this page");
  search.setAttribute("aria-label", search.placeholder);
  search.oninput = () => {
    const q = search.value.toLocaleLowerCase().trim();
    root.querySelectorAll(".nd-filter").forEach((x) => {
      x.hidden = !!q && !((x.dataset.search || "") + " " + x.textContent).toLocaleLowerCase().includes(q);
    });
  };
  if (item) toolbar.append(btn(t("← Back to list"), "secondary", () => requestNativeSection(state, page)));
  toolbar.append(status);
  if (["posts", "bugs", "forum", "articles"].includes(tab) && data.state === "ok" && !item) toolbar.append(search);
  toolbar.append(btn(t("Refresh"), "secondary", () => requestNativeSection(state, page, item, true)));
  root.append(toolbar);
  if (!["ok", "empty"].includes(data.state)) {
    status.textContent =
      {
        blocked: t("Nexus didn't make this section available to guests."),
        "page-unavailable": t("Nexus didn't return this page."),
      }[data.state] || t("Couldn't load this section.");
    if (page > 1) toolbar.append(btn(t("← Back"), "secondary", () => requestNativeSection(state, page - 1)));
    if (data.lastChanged)
      root.append(el("p", "nd-section-note", t("Last changed: {0}", sectionDate(data.lastChanged))));
    root.append(el("div", "nd-empty", t("Try again or open this section on Nexus yourself.")));
    return;
  }
  const count = groups.reduce((n, g) => n + (Array.isArray(g.rows) ? g.rows.length : 0), 0);
  status.textContent = data.total
    ? new Intl.NumberFormat(DeckLocale.language).format(data.total) + t(" total on Nexus")
    : data.lastChanged
      ? t("Last changed: {0}", sectionDate(data.lastChanged))
      : data.info || "";
  for (const group of groups) {
    const rows = Array.isArray(group.rows) ? group.rows : [],
      box = el("section", "nd-group");
    box.append(el("h3", "nd-group-title", group.titleKey ? t(group.titleKey) : group.title || ""));
    if (tab === "logs" && group.state === "blocked") {
      box.append(el("div", "nd-empty", t("Nexus didn't make this section available to guests.")));
      root.append(box);
      continue;
    }
    if (tab === "logs" && group.state === "unavailable") {
      box.append(el("div", "nd-empty", t("Nexus didn't return the log entries.")));
      root.append(box);
      continue;
    }
    if (!rows.length) {
      box.append(el("div", "nd-empty", t("There's nothing in this section yet.")));
      root.append(box);
      continue;
    }
    if (tab === "images") {
      const grid = el("div", "nd-media mod-gallery"),
        images = rows
          .map((r) => ({ ...r, full: imageSource(r.url), thumb: imageSource(r.image) }))
          .filter((r) => r.full);
      for (const [i, row] of images.entries()) {
        const show = btn("", "media-tile", () =>
          showGalleryViewer(
            images.map((x) => x.full),
            i,
            show,
          ),
        );
        show.setAttribute("aria-label", row.title || t("Open image ") + (i + 1));
        show.title = row.title || "";
        const img = el("img");
        img.src = row.thumb || row.full;
        img.alt = row.title || "";
        img.loading = "lazy";
        img.referrerPolicy = "no-referrer";
        img.addEventListener(
          "error",
          () => {
            if (img.src !== row.full) img.src = row.full;
          },
          { once: true },
        );
        show.append(img);
        grid.append(show);
      }
      box.append(grid);
    } else if (tab === "videos") {
      const grid = el("div", "nd-media nd-videos");
      for (const row of rows) {
        const media = readMedia(row.url);
        const card = btn("", "nd-video", () => {
          if (media) showNexusVideo(media, row.title || t("Mod videos"), card);
        });
        const preview = el("span", "nd-video-preview");
        if (media?.poster) {
          const img = el("img");
          img.src = media.poster;
          img.alt = "";
          img.loading = "lazy";
          preview.append(img);
        }
        preview.append(el("span", "nd-play", "▶"));
        card.append(preview, el("b", "", row.title || t("Videos")), el("small", "", row.info || ""));
        card.disabled = !media;
        grid.append(card);
      }
      box.append(grid);
    } else if (tab === "stats") {
      const grid = el("div", "nd-stat-grid");
      for (const row of rows) {
        const stat = el("div", "nd-stat");
        stat.append(el("small", "", row.title), el("b", "", row.info || sectionDate(row.date) || "—"));
        grid.append(stat);
      }
      box.append(grid);
    } else if (tab === "logs") {
      const area = el("div", "nd-activity");
      if (rows.some((x) => x.error)) area.append(el("div", "nd-empty", t("Nexus didn't return the log entries.")));
      else
        for (const row of rows) {
          const event = el("article", "nd-log-event"),
            label = el(
              "b",
              "",
              {
                "Mod published": t("Mod published"),
                "Mod updated": t("Mod updated"),
                "File added": t("File added"),
                "File updated": t("File updated"),
              }[row.title] ||
                row.title ||
                t("Activity"),
            );
          event.append(label);
          if (row.date)
            event.append(
              el("small", "", row.date.replace(/ \| Action by:.*$/, "") + (row.author ? " · " + row.author : "")),
            );
          if (row.body) event.append(descriptionBlock(row.body, data.emoticons));
          area.append(event);
        }
      if (!area.textContent.trim()) area.append(el("div", "nd-empty", t("No entries yet.")));
      box.append(area);
    } else {
      for (const row of rows) {
        if (row.body && (["posts", "bugs", "forum", "docs"].includes(tab) || item)) {
          const entry = el("article", "nd-comment nd-filter"),
            head = el("header", "nd-comment-head");
          const avatar = imageSource(row.image);
          if (avatar) {
            const pic = el("img");
            pic.src = avatar;
            pic.alt = "";
            pic.loading = "lazy";
            head.append(pic);
          }
          if (row.author || row.title) head.append(el("strong", "nd-author", row.author || row.title));
          if (row.pinned) head.append(el("span", "tag", t("Pinned")));
          else if (row.label) head.append(el("span", "tag", row.label));
          if (row.date) head.append(el("time", "", sectionDate(row.date)));
          const content = descriptionBlock(row.body, data.emoticons);
          content.classList.add("nd-body");
          if (head.childElementCount) entry.append(head);
          entry.append(content);
          box.append(entry);
        } else {
          const entry = el("article", "nd-entry nd-filter"),
            line = el("div", "nd-entry-line");
          const title = row.title || t("Untitled");
          if (row.id && ["bugs", "forum", "articles"].includes(tab))
            line.append(btn(title, "nd-entry-button", () => requestNativeSection(state, page, row.id)));
          else line.append(el("strong", "", title));
          if (row.label) line.append(el("span", "tag", bugLabel(row.label)));
          const meta = [
            row.author,
            row.info,
            row.replies ? t("Replies: {0}", row.replies) : "",
            sectionDate(row.date),
          ].filter(Boolean);
          entry.append(line);
          if (meta.length) entry.append(el("small", "", meta.join(" · ")));
          box.append(entry);
        }
      }
    }
    root.append(box);
  }
  if (tab === "posts" && root.querySelector(".nd-body")) DeckTranslation.mount(root, state.mod.uid + ":posts:" + page);
  if (!count && !groups.length) root.append(el("div", "nd-empty", t("There's nothing in this section yet.")));
  if (!item && data.pages > 1 && ["posts", "bugs", "forum", "articles"].includes(tab)) {
    const pager = el("div", "nd-pager"),
      prev = btn(t("← Back"), "secondary", () => requestNativeSection(state, page - 1)),
      next = btn(t("Next →"), "secondary nd-next", () => requestNativeSection(state, page + 1));
    prev.disabled = page <= 1;
    next.disabled = page >= data.pages;
    pager.append(prev, el("span", "nd-page", page + " / " + data.pages), next);
    root.append(pager);
  }
}
function sectionDate(raw) {
  return raw ? formatDate(raw, raw) : "";
}
function bugLabel(raw) {
  return (
    {
      "New issue": t("New"),
      "Not a bug": t("Not a bug"),
      Fixed: t("Fixed"),
      "Being looked at": t("Under review"),
      "Known issue": t("Known"),
      Duplicate: t("Duplicate"),
    }[raw] || raw
  );
}
