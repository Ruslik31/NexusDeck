"use strict";
import { publish } from "./deck-globals.js";
// Catalog rules with no page dependencies, so tests import this module as it is.
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  imageSource: [() => imageSource],
});

/**
 * What a pasted search-box value points at: a mod page (with the tab to open), an author or a
 * game, or null for anything else. A bare mod number means a mod of the selected game.
 * @returns {CatalogSearchLinkRequest | null}
 */
export function catalogLinkTarget(raw, selectedGame) {
  const value = typeof raw === "string" ? raw.trim() : "";
  if (!value || value.length > 2100 || /[\u0000-\u001f\u007f]/u.test(value)) return null;
  const numeric = /^[1-9]\d{0,9}$/.test(value) && Number(value) <= 2147483647;
  if (numeric && typeof selectedGame === "string" && /^[a-z0-9][a-z0-9_-]{0,80}$/.test(selectedGame)) {
    return { kind: "mod", url: "https://www.nexusmods.com/" + selectedGame + "/mods/" + value + "?tab=description" };
  }
  const supplied = /^(?:www\.)?nexusmods\.com(?:\/|$)/i.test(value) ? "https://" + value : value;
  const beforeQuery = supplied.split(/[?#]/, 1)[0];
  if (beforeQuery.includes("\\") || /(?:^|\/)(?:\.|%2e){1,2}(?=\/|$)/i.test(beforeQuery)) return null;
  let url;
  try {
    url = new URL(supplied);
  } catch {
    return null;
  }
  if (
    !["https:", "http:"].includes(url.protocol) ||
    url.port ||
    url.username ||
    url.password ||
    !["www.nexusmods.com", "nexusmods.com"].includes(url.hostname)
  )
    return null;
  const positiveInt = (s) => Number(s) <= 2147483647;
  const mod = url.pathname.match(/^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/mods\/([1-9]\d{0,9})\/?$/i);
  if (mod && positiveInt(mod[2])) {
    const supported = [
      "description",
      "files",
      "requirements",
      "posts",
      "images",
      "videos",
      "docs",
      "articles",
      "bugs",
      "stats",
      "forum",
      "logs",
      "activity",
      "changelog",
    ];
    const requested = [...url.searchParams].find(([key]) => key.toLowerCase() === "tab")?.[1]?.toLowerCase();
    const tab =
      supported.includes(requested) && requested !== "description"
        ? requested
        : /^#requirements$/i.test(url.hash)
          ? "requirements"
          : "description";
    return {
      kind: "mod",
      url: "https://www.nexusmods.com/" + mod[1].toLowerCase() + "/mods/" + mod[2] + "?tab=" + tab,
    };
  }
  const author = url.pathname.match(/^\/users\/([1-9]\d{0,9})\/?$/i);
  if (author && positiveInt(author[1])) return { kind: "author", memberId: author[1] };
  const gameRoute = url.pathname.match(/^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})(?:\/mods)?\/?$/i);
  if (gameRoute) {
    const domain = gameRoute[1].toLowerCase();
    if (
      ![
        "about",
        "account",
        "articles",
        "collections",
        "downloads",
        "games",
        "login",
        "mods",
        "news",
        "search",
        "users",
      ].includes(domain)
    )
      return { kind: "game", domain };
  }
  return null;
}

/** The image URL when it is https on Nexus Mods, its CDN or i.imgur.com, otherwise "". */
export function imageSource(raw) {
  try {
    const u = new URL(raw);
    return u.protocol === "https:" &&
      (/(^|\.)(nexusmods\.com|nexus-cdn\.com)$/.test(u.hostname) || u.hostname === "i.imgur.com") &&
      !u.username &&
      !u.password
      ? u.href
      : "";
  } catch {
    return "";
  }
}
