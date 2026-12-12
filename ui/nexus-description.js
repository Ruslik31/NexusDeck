"use strict";
import { publish } from "./deck-globals.js";
import { t } from "./deck-locale.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  NexusDescription: [() => NexusDescription],
});

// A Nexus description may mix BBCode with HTML (<br />, paragraphs, tables).
// Templates are inert. Only freshly created, allowlisted nodes reach the app DOM.
export const NexusDescription = (() => {
  const tokens = new Map(
    Object.entries({
      b: "strong",
      i: "em",
      u: "u",
      s: "s",
      strike: "s",
      h1: "h2",
      h2: "h3",
      h3: "h4",
      quote: "blockquote",
      code: "pre",
      table: "table",
      tr: "tr",
      td: "td",
      th: "th",
      spoiler: "nd-spoiler",
      list: "ul",
      ol: "ol",
      ul: "ul",
      li: "li",
      center: "nd-center",
      left: "nd-left",
      right: "nd-right",
      size: "nd-size",
      color: "nd-color",
      url: "nd-link",
      img: "nd-image",
      youtube: "nd-youtube",
      line: "hr",
      hr: "hr",
      br: "br",
      font: "span",
    }),
  );
  const safe = new Set(
    "a strong b em i u s del strike span div section p br hr ul ol li dl dt dd h1 h2 h3 h4 h5 h6 blockquote pre code kbd table thead tbody tfoot tr td th img details summary sub sup small mark figure figcaption".split(
      " ",
    ),
  );
  const banned = new Set(
    "script style iframe frame frameset object embed svg math video audio source track link base meta input select textarea button form template noscript".split(
      " ",
    ),
  );
  const entities = { "&": "&amp;", '"': "&quot;", "'": "&#39;", "<": "&lt;", ">": "&gt;" };
  const escapeAttr = (v) => v.replace(/[&"'<>]/g, (c) => entities[c]);
  function mixedMarkup(source) {
    // Do not transform BBCode inside existing HTML attributes, comments or code.
    const sourceHasBlocks = /<(?:br\b|p\b|div\b|ul\b|ol\b|pre\b)/i.test(source);
    const stack = [];
    let literal = 0;
    return source.replace(
      /<!--[\s\S]*?-->|<\/?[a-z][a-z0-9-]*(?:\s+(?:"[^"]*"|'[^']*'|[^"'><])*)?\s*\/?>|\[(\/?)([a-z][a-z0-9]*|\*)(?:=([^\]\r\n]{0,2048})|[ \t]+(width[ \t]*=[ \t]*["']?\d{1,5}["']?))?\]|\r?\n/gi,
      (all, closing, key, arg, widthSpec) => {
        if (all[0] === "<") {
          if (/^<(?:pre|code|script|style)(?:\s|>)/i.test(all)) literal++;
          if (/^<\/(?:pre|code|script|style)\s*>$/i.test(all) && literal) literal--;
          return all;
        }
        if (literal || (stack.at(-1)?.key === "code" && key?.toLowerCase() !== "code")) return all;
        if (!key) return sourceHasBlocks ? "" : "<br>";
        key = key.toLowerCase();
        if (widthSpec && key !== "img") return all;
        arg = (widthSpec || arg || "").trim().replace(/^(["'])(.*)\1$/, "$2");
        if (key === "*") {
          if (closing) return stack.at(-1)?.key === "*" ? (stack.pop(), "</li>") : "";
          if (stack.at(-1)?.key === "*") stack.pop();
          if (!stack.some((x) => x.key === "list" || x.tag === "ul" || x.tag === "ol")) return "• ";
          stack.push({ key, tag: "li" });
          return "<li>";
        }
        let tag = tokens.get(key);
        if (!tag) return all;
        if (closing) {
          const index = stack.findLastIndex((x) => x.key === key);
          if (index < 0) return "";
          return stack
            .splice(index)
            .reverse()
            .map((x) => "</" + x.tag + ">")
            .join("");
        }
        if (key === "list" && /^(?:\d+|[aAiI])$/.test(arg)) tag = "ol";
        if (tag === "br" || tag === "hr") return "<" + tag + ">";
        stack.push({ key, tag });
        return "<" + tag + (arg ? ' data-value="' + escapeAttr(arg) + '"' : "") + ">";
      },
    );
  }
  function webUrl(raw) {
    if (typeof raw !== "string" || !raw.trim() || raw.length > 2048) return null;
    try {
      const url = new URL(raw.trim(), "https://www.nexusmods.com/");
      if (
        !["https:", "http:"].includes(url.protocol) ||
        url.username ||
        url.password ||
        !url.hostname.includes(".") ||
        url.hostname.endsWith(".local")
      )
        return null;
      return url;
    } catch {
      return null;
    }
  }
  function imageAllowed(url) {
    return (
      url?.protocol === "https:" &&
      !url.port &&
      (/(^|\.)(nexusmods\.com|nexus-cdn\.com)$/.test(url.hostname) || url.hostname === "i.imgur.com")
    );
  }
  function collectionImageUrl(raw) {
    const url = webUrl(raw);
    if (!url || url.protocol !== "https:" || url.port) return "";
    if (imageAllowed(url)) return url.href;
    const host = url.hostname,
      path = url.pathname;
    if (!/\.(?:png|jpe?g|gif|webp|avif|bmp)$/i.test(path)) return "";
    const published =
      ((host === "cdn.discordapp.com" || host === "media.discordapp.net") && path.startsWith("/attachments/")) ||
      (/^s\d{1,2}\.gifyu\.com$/.test(host) && path.startsWith("/images/")) ||
      (host === "static.wixstatic.com" && path.startsWith("/media/"));
    return published ? url.href : "";
  }
  function imageTarget(url, collection = false) {
    return (
      !!url &&
      (imageAllowed(url) || (collection && !!collectionImageUrl(url.href))) &&
      !url.port &&
      /\.(?:png|jpe?g|gif|webp|avif|bmp)$/i.test(url.pathname)
    );
  }
  function videoTarget(url) {
    if (!url || url.protocol !== "https:" || url.port) return null;
    if (/(^|\.)(nexusmods\.com|nexus-cdn\.com)$/.test(url.hostname) && /\.(?:mp4|webm)$/i.test(url.pathname))
      return url.href;
    let id;
    if (url.hostname === "youtu.be") id = url.pathname.match(/^\/([\w-]{11})\/?$/)?.[1];
    else if (
      ["www.youtube.com", "m.youtube.com", "youtube.com", "www.youtube-nocookie.com", "youtube-nocookie.com"].includes(
        url.hostname,
      )
    )
      id =
        url.pathname === "/watch"
          ? url.searchParams.get("v")
          : url.pathname.match(/^\/(?:embed|shorts|live)\/([\w-]{11})\/?$/)?.[1];
    if (/^[\w-]{11}$/.test(id || "")) return "https://www.youtube.com/watch?v=" + id;
    if (["player.vimeo.com", "www.vimeo.com", "vimeo.com"].includes(url.hostname)) {
      id = url.pathname.match(/^\/(?:video\/)?(\d{1,15})\/?$/)?.[1];
      if (id) return "https://vimeo.com/" + id;
    }
    return null;
  }
  /**
   * @param {string} source
   * @param {Function} openExternal
   * @param {{openImage?: Function, openVideo?: Function, emoticons?: any, collection?: boolean}} [options]
   */
  function render(source, openExternal, { openImage, openVideo, emoticons, collection = false } = {}) {
    const tpl = document.createElement("template");
    tpl.innerHTML = collection
      ? String(source || "").slice(0, 450000)
      : mixedMarkup(String(source || "").slice(0, 160000));
    const result = document.createDocumentFragment();
    let visited = 0,
      images = 0;
    const allowedImage = (url) => imageAllowed(url) || (collection && !!url && !!collectionImageUrl(url.href));
    function link(parent, raw, title, build, imageAlt = "") {
      const url = webUrl(raw);
      if (!url) {
        if (build) build(parent);
        else if (title) parent.append(document.createTextNode(title));
        return;
      }
      const a = document.createElement("a");
      a.href = url.href;
      a.rel = "noopener noreferrer";
      const video = videoTarget(url);
      const previewImage = !!openImage && imageTarget(url, collection);
      if (video && openVideo) a.classList.add("nd-description-video");
      if (previewImage) a.classList.add("nd-description-image-link");
      else if (imageAlt && !video) {
        a.classList.add("nd-description-banner");
        a.title = t("Open link: ") + url.hostname;
      }
      a.addEventListener("click", (e) => {
        e.preventDefault();
        if (video && openVideo) openVideo(video, a, title || a.textContent.trim() || t("Videos"));
        else if (previewImage) openImage(url.href, a, imageAlt || title || a.textContent.trim() || t("Image"));
        else openExternal(url.href);
      });
      if (build) {
        build(a);
        if (!a.textContent.trim() && !a.querySelector("img"))
          a.textContent = imageAlt && imageAlt !== "Mod image" ? imageAlt : url.hostname + " ↗";
      } else a.textContent = title || url.hostname;
      parent.append(a);
    }
    function imageInto(parent, raw, alt, width) {
      const url = webUrl(raw);
      if (!url) return;
      const emoji =
        (url.origin === "https://www.nexusmods.com" || url.origin === "https://nexusmods.com") &&
        url.pathname.match(/^\/assets\/images\/emoticons\/(?:dark|light)\/([a-z0-9_-]+)\.gif$/i);
      if (emoji) {
        const code = emoji[1].toLowerCase(),
          data = emoticons?.[url.pathname];
        const emoticon = document.createElement("img");
        emoticon.className = "nd-emoticon";
        emoticon.alt = alt || ":" + code + ":";
        emoticon.referrerPolicy = "no-referrer";
        emoticon.addEventListener(
          "error",
          () => {
            emoticon.replaceWith(document.createTextNode(emoticon.alt));
          },
          { once: true },
        );
        emoticon.src =
          typeof data === "string" && data.length <= 10924 && /^R0lGOD[dl]h[A-Za-z0-9+/]*={0,2}$/.test(data)
            ? "data:image/gif;base64," + data
            : url.origin + url.pathname;
        parent.append(emoticon);
        return;
      }
      if (images >= 60) return;
      if (!allowedImage(url)) {
        if (!parent.closest?.("a")) {
          link(parent, url.href, alt || t("Open image ↗"));
          if (collection) parent.append(document.createTextNode(" "));
        }
        return;
      }
      images++;
      const image = document.createElement("img");
      image.loading = "lazy";
      image.referrerPolicy = "no-referrer";
      image.alt = alt || t("Mod image");
      if (Number.isInteger(width) && width > 0) image.width = Math.min(width, 1600);
      image.src = url.href;
      const existing = parent.closest?.("a");
      if (openImage && !existing) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "nd-description-image";
        button.setAttribute("aria-label", t("Open: ") + image.alt);
        button.addEventListener("click", () => openImage(url.href, button, image.alt));
        button.append(image);
        parent.append(button);
      } else parent.append(image);
      image.addEventListener(
        "error",
        () => {
          const fallback = document.createElement("span");
          fallback.className = "nd-image-unavailable";
          fallback.textContent = t("Image failed to load");
          image.insertAdjacentElement("afterend", fallback);
          image.hidden = true;
        },
        { once: true },
      );
    }
    function textInto(data, parent) {
      if ((!openImage && !openVideo) || parent.closest?.("a,pre,code")) {
        parent.append(document.createTextNode(data));
        return;
      }
      const urls = /https:\/\/[^\s<>"']{1,2048}/gi;
      let cursor = 0;
      for (const hit of data.matchAll(urls)) {
        const index = hit.index,
          raw = hit[0].replace(/[.,;:!?)}\]]+$/, "");
        const url = webUrl(raw);
        if (!((openImage && imageTarget(url, collection)) || (openVideo && videoTarget(url)))) continue;
        parent.append(document.createTextNode(data.slice(cursor, index)));
        link(parent, raw, raw);
        cursor = index + raw.length;
      }
      if (cursor < data.length) parent.append(document.createTextNode(data.slice(cursor)));
    }
    function copy(node, parent, depth) {
      if (++visited > 12000 || depth > 100) return;
      if (node.nodeType === 3) {
        textInto(node.data, parent);
        return;
      }
      if (node.nodeType !== 1 || node.namespaceURI !== "http://www.w3.org/1999/xhtml") return;
      const name = node.localName,
        contents = (out) => {
          for (const child of node.childNodes) copy(child, out, depth + 1);
        };
      if (name === "iframe" || name === "video") {
        const raw = node.getAttribute("src") || node.querySelector?.("source")?.getAttribute("src");
        if (openVideo && videoTarget(webUrl(raw))) link(parent, raw, node.getAttribute("title") || t("▶ Watch video"));
        return;
      }
      if (banned.has(name)) return;
      const param = node.getAttribute("data-value") || "";
      if (name === "a" || name === "nd-link") {
        const media = node.querySelector("img,nd-image");
        const onlyImage =
          !!media && !node.textContent.replace(media.localName === "nd-image" ? media.textContent : "", "").trim();
        const raw = name === "a" ? node.getAttribute("href") : param || node.textContent;
        const mediaAlt = media?.getAttribute("alt") || t("Mod image");
        link(parent, raw, "", contents, onlyImage ? mediaAlt : "");
        return;
      }
      if (name === "img" || name === "nd-image") {
        const original = node.getAttribute("src"),
          lazy = node.getAttribute("data-src");
        const width = Number(param.match(/^(?:width\s*=\s*)?["']?(\d{1,5})["']?$/i)?.[1] || node.getAttribute("width"));
        imageInto(
          parent,
          name === "img" ? (allowedImage(webUrl(lazy)) ? lazy : original) : node.textContent,
          node.getAttribute("alt") || "",
          width,
        );
        return;
      }
      if (name === "nd-youtube") {
        const id = (param || node.textContent).trim();
        if (/^[A-Za-z0-9_-]{11}$/.test(id)) link(parent, "https://www.youtube.com/watch?v=" + id, t("▶ Watch video"));
        else if (videoTarget(webUrl(id))) link(parent, id, t("▶ Watch video"));
        return;
      }
      const converted = {
        "nd-center": "div",
        "nd-left": "div",
        "nd-right": "div",
        "nd-size": "span",
        "nd-color": "span",
        "nd-spoiler": "details",
      }[name];
      if (!converted && !safe.has(name)) {
        contents(parent);
        return;
      }
      const out = document.createElement(converted || name);
      if (["nd-center", "nd-left", "nd-right"].includes(name)) out.className = name;
      if (name === "nd-size" && /^[1-7]$/.test(param)) out.className = "nd-size-" + param;
      if (name === "nd-color") {
        const colors = {
          red: "#ff9292",
          orange: "#ffb561",
          yellow: "#f3df86",
          green: "#94de9b",
          blue: "#93cbff",
          purple: "#d8afff",
          pink: "#ffb7d7",
          gray: "#c4bcb5",
          grey: "#c4bcb5",
          white: "#ffffff",
        };
        const color = colors[param.toLowerCase()] || (/^#[a-f0-9]{6}$/i.test(param) ? param : "");
        if (color) out.style.color = color;
      }
      if (name === "td" || name === "th")
        for (const prop of ["colspan", "rowspan"]) {
          const v = node.getAttribute(prop);
          if (v && /^[1-9]\d?$/.test(v) && Number(v) <= 20) out.setAttribute(prop, v);
        }
      if (name === "nd-spoiler") {
        const summary = document.createElement("summary");
        summary.textContent = param || t("Spoiler");
        out.append(summary);
      }
      contents(out);
      parent.append(out);
    }
    for (const node of tpl.content.childNodes) copy(node, result, 0);
    return result;
  }
  return { render, collectionImageUrl };
})();
// Classic scripts, the host and QA still reach it through the global object.
