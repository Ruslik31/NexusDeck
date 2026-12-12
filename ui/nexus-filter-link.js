"use strict";
import { publish } from "./deck-globals.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  NexusFilterLink: [() => NexusFilterLink],
});

export const NexusFilterLink = (() => {
  const lists = {
    categoryName: "categories",
    languageName: "languages",
    tag: "includeTags",
    excludedTag: "excludeTags",
  };
  const flags = { supportsVortex: "vortex", hasUpdated: "updated" };
  const limits = {
    minFileSize: "sizeMin",
    maxFileSize: "sizeMax",
    minDownloads: "downloadsMin",
    maxDownloads: "downloadsMax",
    minEndorsements: "endorsementsMin",
    maxEndorsements: "endorsementsMax",
  };
  const sorts = {
    createdAt: "new",
    updatedAt: "updated",
    downloads: "downloads",
    uniqueDownloads: "unique",
    endorsements: "likes",
    name: "name",
    size: "size",
    lastComment: "comments",
    relevance: "relevance",
  };
  const days = [1, 7, 14, 28, 365];
  function parse(raw) {
    let input = String(raw || "").trim();
    if (!input || input.length > 32768) return null;
    if (/^(?:www\.)?nexusmods\.com\//i.test(input)) input = "https://" + input;
    let url;
    try {
      url = new URL(input);
    } catch {
      return null;
    }
    if (
      !["https:", "http:"].includes(url.protocol) ||
      !["www.nexusmods.com", "nexusmods.com"].includes(url.hostname) ||
      url.port ||
      url.username ||
      url.password
    )
      return null;
    const path = url.pathname.toLowerCase(),
      gamePath = /^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/mods\/?$/.exec(path);
    if (!gamePath && !/^\/mods\/?$/.test(path)) return null;
    const game = gamePath?.[1] || "",
      advanced = {},
      ignored = new Set();
    let sort = "new",
      applied = 0;
    for (const [key, value] of url.searchParams) {
      const v = value.trim();
      if (
        ["page", "pageSize", "perPage", "view", "display"].includes(key) ||
        /^utm_\w+$/.test(key) ||
        key === "source_placement"
      )
        continue;
      if (Object.hasOwn(lists, key)) {
        const k = lists[key],
          values = (advanced[k] ??= []);
        if (v && v.length <= 120 && !/[\u0000-\u001f\u007f]/.test(v)) {
          if (values.some((x) => x.toLowerCase() === v.toLowerCase())) continue;
          if (values.length < 100) {
            values.push(v);
            applied++;
            continue;
          }
        }
      } else if (["title", "description", "author", "uploader"].includes(key)) {
        if (v && v.length <= 100 && !/[\u0000-\u001f\u007f]/.test(v)) {
          advanced[key] = v;
          applied++;
          continue;
        }
      } else if (Object.hasOwn(flags, key)) {
        if (v === "true" || v === "false") {
          if (v === "true") advanced[flags[key]] = true;
          else delete advanced[flags[key]];
          applied++;
          continue;
        }
      } else if (Object.hasOwn(limits, key)) {
        const k = limits[key],
          n = Number(v);
        if (/^\d+$/.test(v) && Number.isSafeInteger(n) && n <= 2147483647) {
          advanced[k] = k.startsWith("size") ? n / 1000 : n;
          applied++;
          continue;
        }
      } else if (key === "sort") {
        if (Object.hasOwn(sorts, v)) {
          sort = sorts[v];
          applied++;
          continue;
        }
      } else if (key === "sortDirection") {
        if (/^(asc|desc)$/i.test(v)) {
          advanced.sortDirection = v.toUpperCase();
          applied++;
          continue;
        }
      } else if (key === "timeRange") {
        if (v === "allTime" || days.includes(Number(v))) {
          if (v !== "allTime") advanced.timeDays = Number(v);
          applied++;
          continue;
        }
      } else if (key === "showAdult" || key === "adultContent" || key === "viewAdultContent") {
        if (v === "true" || v === "false" || v === "only") {
          advanced.adult = v === "only" ? "only" : v === "true" ? "any" : "hide";
          applied++;
          continue;
        }
      } else if (key === "onlyAdultContent" || key === "hideAdultContent") {
        if (v === "true" || v === "false") {
          if (key === "onlyAdultContent" && v === "true") advanced.adult = "only";
          if (key === "hideAdultContent" && advanced.adult !== "only") advanced.adult = v === "true" ? "hide" : "any";
          applied++;
          continue;
        }
      }
      if (key) ignored.add(key.slice(0, 40));
    }
    advanced.sortDirection ??= "DESC";
    return { game, sort, advanced, applied, ignored: [...ignored].slice(0, 8) };
  }
  return { parse, days };
})();
// Classic scripts, the host and QA still reach it through the global object.
