(options) => {
  const { tab, page = 1, item = 0, modId = 0, term = "" } = options,
    result = { groups: [], pages: 1, page };
  const $ = (s, r = document) => r?.querySelector(s),
    all = (s, r = document) => Array.from(r?.querySelectorAll(s) || []);
  const text = (node, max = 500) =>
    String(node?.textContent || "")
      .trim()
      .replace(/\s+/g, " ")
      .slice(0, max);
  const html = (node, max = 24000) => String(node?.innerHTML || "").slice(0, max);
  const time = (n) => {
    const t = $("time", n);
    return (
      t?.getAttribute("datetime") ||
      (Number(t?.dataset.date) > 0 ? new Date(Number(t.dataset.date) * 1000).toISOString() : text(t))
    );
  };
  const href = (n, s) => $(s, n)?.getAttribute("href") || "";
  const row = (n, s) => text($(s, n));
  const group = (title, rows, local = true) => {
    result.groups.push({ title, titleKey: local ? title : "", rows: rows.slice(0, 100) });
  };
  // Request only the site's own emoticon files from the same public page, never author-provided hosts.
  async function collectEmoticons(data) {
    if (data.state !== "ok" || !Array.isArray(data.groups)) return data;
    const paths = new Set();
    for (const g of data.groups)
      for (const r of g.rows) {
        if (!r.body || !r.body.includes("/emoticons/")) continue;
        const tpl = document.createElement("template");
        tpl.innerHTML = r.body;
        for (const node of tpl.content.querySelectorAll("img[src]")) {
          try {
            const u = new URL(node.getAttribute("src"), location.origin);
            if (
              u.origin === location.origin &&
              /^\/assets\/images\/emoticons\/(?:dark|light)\/[a-z0-9_-]+\.gif$/i.test(u.pathname) &&
              paths.size < 18
            )
              paths.add(u.pathname);
          } catch {}
        }
      }
    if (!paths.size) return data;
    const files = await Promise.all(
      [...paths].map(async (path) => {
        try {
          const response = await fetch(path, {
            credentials: "same-origin",
            redirect: "error",
            signal: AbortSignal.timeout(3800),
          });
          if (!response.ok || !/^image\/gif\b/i.test(response.headers.get("content-type") || "")) return null;
          const size = Number(response.headers.get("content-length"));
          if (size > 8192) return null;
          const stream = response.body?.getReader();
          if (!stream) return null;
          const buf = new Uint8Array(8192);
          let n = 0;
          for (;;) {
            const { value, done } = await stream.read();
            if (done) break;
            if (n + value.length > buf.length) {
              void stream.cancel().catch(() => {});
              return null;
            }
            buf.set(value, n);
            n += value.length;
          }
          const gif = String.fromCharCode(...buf.subarray(0, n));
          if (!/^GIF8[79]a/.test(gif)) return null;
          return [path, btoa(gif)];
        } catch {
          return null;
        }
      }),
    );
    return { ...data, emoticons: Object.fromEntries(files.filter(Boolean)) };
  }
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  let root = $(".tabcontent-mod-page");
  const pagerState = () =>
    Number(row(document.querySelector(".tabcontent-mod-page"), ".pagination .page-selected")) || 1;

  const status = (state) => ({ ...result, state });
  const listPages = (base = root) =>
    Math.max(
      1,
      ...all(".pagination a", base)
        .map((a) => parseInt(text(a), 10))
        .filter((n) => Number.isSafeInteger(n) && n <= 1000),
    );
  const comments = (base) =>
    all("li.comment", base)
      .slice(0, 50)
      .filter((n) => $(".comment-content-text", n))
      .map((n) => ({
        author: row(n, ".comment-details a") || $(".comment-user img", n)?.alt || "",
        image: $(".comment-user img", n)?.getAttribute("src") || "",
        date: time(n),
        body: html($(".comment-content-text", n)),
        pinned: n.classList.contains("comment-sticky"),
      }));
  async function run() {
    if (tab === "articles" && item) {
      const article = $(
        "#article-content, .article-content, .article-body, .article-text, .article-description, [itemprop=articleBody], #section.articlepage .container article",
      );
      if (!article) return status("unavailable");
      group("Article", [{ title: text($("h1"), 200), body: html(article, 70000) }]);
      return status("ok");
    }
    if (!root) {
      if (/sign in|access denied|just a moment/i.test(document.title)) return status("blocked");
      return status("unavailable");
    }
    if (tab === "mod-dependents") {
      const own = ":scope > .tab-description > .accordionitems > dl.accordion > dd > .tabbed-block[data-lazy-url]";
      const blocks = all(own, root);
      const requestPath = new RegExp("^/api/games/[1-9][0-9]*/mods/" + String(modId) + "/required-by$");
      const urlFor = (block) => {
        try {
          const u = new URL(block.getAttribute("data-lazy-url"), location.href);
          return u.origin === location.origin && !u.username && !u.password && requestPath.test(u.pathname) ? u : null;
        } catch {
          return null;
        }
      };
      const block = blocks.find((b) => b.parentElement?.previousElementSibling?.tagName === "DT" && urlFor(b));
      if (!block) return status("unavailable");
      const url = urlFor(block);
      const adult = url.searchParams.get("show_adult_content") === "1" ? "1" : "0";
      url.search = "";
      url.searchParams.set("show_adult_content", adult);
      // Every page must use the same order, otherwise paging repeats some mods and skips others.
      url.searchParams.set("page", String(page));
      url.searchParams.set("sort", "ASC");
      if (term) url.searchParams.set("search", term);
      const response = await fetch(url, {
        credentials: "same-origin",
        redirect: "error",
        headers: { "X-Requested-With": "XMLHttpRequest" },
        signal: AbortSignal.timeout(6500),
      });
      if (!response.ok) return status(response.status === 401 || response.status === 403 ? "blocked" : "unavailable");
      const resultText = await response.text();
      if (resultText.length > 500000) return status("unavailable");
      const doc = new DOMParser().parseFromString(resultText, "text/html");
      const table = $("table.required-by-table", doc);
      if (!table) return status("unavailable");
      const rows = [],
        known = new Set();
      for (const tr of all("tbody > tr", table)) {
        const a = $("td.table-require-name > a", tr);
        if (!a) continue;
        let u;
        try {
          u = new URL(a.getAttribute("href"), location.href);
        } catch {
          continue;
        }
        if (
          u.protocol !== "https:" ||
          u.port ||
          u.username ||
          u.password ||
          !["www.nexusmods.com", "nexusmods.com"].includes(u.hostname)
        )
          continue;
        if (!/^\/(?:games\/)?[a-z0-9][a-z0-9_-]{0,80}\/mods\/[1-9][0-9]{0,9}\/?$/i.test(u.pathname)) continue;
        u.search = "";
        u.hash = "";
        const title = text(a, 240);
        if (!title || known.has(u.pathname)) continue;
        known.add(u.pathname);
        rows.push({ title, url: u.href, notes: text($("td.table-require-notes", tr), 3000) });
      }
      const pages = Math.max(
        1,
        page,
        ...all(".pagination a[data-required-by-page-url]", doc)
          .map((a) => Number(text(a)))
          .filter((n) => Number.isSafeInteger(n) && n <= 10000),
      );
      const label = text(block.parentElement.previousElementSibling, 180);
      const total = Number(label.match(/\(([0-9,. ]+)\)\s*$/)?.[1]?.replace(/[^0-9]/g, ""));
      return {
        state: rows.length ? "ok" : "empty",
        rows,
        page,
        pages,
        total: !term && Number.isSafeInteger(total) ? total : null,
      };
    }
    if (tab === "mod-translations") {
      // Only the site-owned accordion before the author description, not matching tables in user HTML.
      const tables = all(
        ":scope > .tab-description > .accordionitems > dl.accordion > dd > .tabbed-block > table.translation-table",
        root,
      ).filter((n) => n.parentElement?.parentElement?.previousElementSibling?.querySelector(".translations-summary"));
      const known = new Set(),
        rows = [];
      for (const table of tables) {
        for (const tr of all("tbody > tr", table)) {
          if (rows.length >= 150) break;
          const link = $("td.table-translation-name > a", tr);
          if (!link) continue;
          let url;
          try {
            url = new URL(link.getAttribute("href"), location.href);
          } catch {
            continue;
          }
          if (
            url.protocol !== "https:" ||
            url.port ||
            url.username ||
            url.password ||
            !["www.nexusmods.com", "nexusmods.com"].includes(url.hostname)
          )
            continue;
          const matched = url.pathname.match(/^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/mods\/([1-9][0-9]{0,9})\/?$/i);
          if (!matched) continue;
          const game = matched[1].toLowerCase(),
            modId = Number(matched[2]);
          if (modId > 2147483647) continue;
          const title = row(tr, "td.table-translation-notes .sortme") || row(tr, "td.table-translation-notes"),
            language = text(link, 100);
          const reference = game + ":" + modId + ":" + language;
          if (!title || !language || known.has(reference)) continue;
          const authorNode = $("td.table-translation-name .table-author-name", tr)?.cloneNode(true);
          if (authorNode) $("strong", authorNode)?.remove();
          known.add(reference);
          rows.push({
            title,
            language,
            author: text(authorNode, 220),
            game,
            modId,
            url: "https://www.nexusmods.com/" + game + "/mods/" + modId,
          });
        }
      }
      return { state: rows.length ? "ok" : tables.length ? "unavailable" : "empty", rows };
    }
    if (page > 1 && ["posts", "bugs", "forum", "articles"].includes(tab)) {
      const current = pagerState();
      if (current !== page) {
        const link = all(".pagination a", root).find((a) => Number(text(a)) === page);
        const handler = {
          posts: "RH_CommentContainer",
          bugs: "RH_ModBugsTab",
          forum: "RH_ModTopicsTab",
          articles: "RH_ModArticlesTab",
        }[tab];
        if (
          link &&
          new RegExp("window\\." + handler + "\\.Send\\('page', '" + page + "'\\)").test(
            link.getAttribute("onclick") || "",
          )
        )
          link.click();
        else if (window[handler] && typeof window[handler].Send === "function")
          window[handler].Send("page", String(page));
        for (let i = 0; i < 36 && pagerState() !== page; i++) await sleep(175);
        if (pagerState() !== page) return status("page-unavailable");
        root = $(".tabcontent-mod-page");
        if (!root) return status("page-unavailable");
      }
    }
    result.pages = listPages();
    if (tab === "posts" || (tab === "forum" && item)) {
      if (tab === "forum" && item) {
        const link = all("a.go-to-topic", root).find((n) => {
          try {
            return Number(new URL(n.href).searchParams.get("topic_id")) === item;
          } catch {
            return false;
          }
        });
        if (link && (link.getAttribute("onclick") || "").includes("'/Core/Libs/Common/Widgets/CommentContainer?"))
          link.click();
        for (let i = 0; i < 24 && !comments(root).length; i++) await sleep(175);
      }
      const entries = comments(root);
      result.total = Number($("#comment-count", root)?.dataset.commentCount) || null;
      group(tab === "posts" ? "Comments" : "Discussion", entries);
    } else if (tab === "bugs") {
      if (item) {
        const trigger = $("#issueClickLink_" + item, root);
        if (!trigger || trigger.getAttribute("onclick") !== "loadIssueReplies(" + item + ");")
          return status("unavailable");
        const response = await fetch("/Core/Libs/Common/Widgets/ModBugReplyList", {
          method: "POST",
          redirect: "error",
          headers: { "X-Requested-With": "XMLHttpRequest" },
          body: new URLSearchParams({ issue_id: String(item) }),
          signal: AbortSignal.timeout(6000),
        });
        if (!response.ok) return status(response.status === 403 ? "blocked" : "unavailable");
        const markup = (await response.text()).slice(0, 170000);
        const doc = new DOMParser().parseFromString(
          "<table><tbody><tr>" + markup + "</tr></tbody></table>",
          "text/html",
        );
        doc.querySelectorAll("script,style,svg,.replybutton,.comment-actions,.post-reply").forEach((n) => n.remove());
        const parts = comments(doc);
        const details = doc.querySelector("#mainissue_" + item) || doc.querySelector(".bug-comment") || doc.body;
        if (!details?.textContent?.trim() && !parts.length) return status("empty");
        const issueTitle = text(trigger);
        group(issueTitle || "Bug description", parts.length ? parts : [{ body: html(details, 24000) }], !issueTitle);
      } else
        group(
          "Bug reports",
          all("tr.mod-issue-row", root).map((n) => ({
            id: Number(n.dataset.issueId),
            title: row(n, ".issue-title"),
            label: row(n, ".table-bug-status"),
            info: [row(n, ".table-bug-version"), row(n, ".table-bug-priority")].filter(Boolean).join(" · "),
            replies: row(n, ".table-bug-replies"),
            date: time(n),
          })),
        );
    } else if (tab === "forum") {
      group(
        "Forum topics",
        all("a.go-to-topic", root).map((n) => {
          const tr = n.closest("tr");
          let id = 0;
          try {
            id = Number(new URL(n.href, location.href).searchParams.get("topic_id")) || 0;
          } catch {}
          return {
            id,
            title: text(n),
            author: row(tr, ".table-author"),
            info: all("td", tr)
              .slice(2)
              .map((x) => text(x))
              .join(" · "),
          };
        }),
      );
    } else if (tab === "images") {
      for (const [i, title] of ["Author images", "User images"].entries()) {
        const section = $("#list-modimages-" + (i + 1), root);
        group(
          title,
          all(".image-tile a.mod-image", section).map((n) => ({
            title: String(n.dataset.subHtml || "").slice(0, 400),
            url: n.getAttribute("href") || "",
            image:
              $('img[id^="mod-image"]', n)?.getAttribute("src") ||
              $('img[id^="mod-image"]', n.closest(".image-tile"))?.getAttribute("src") ||
              "",
          })),
        );
      }
    } else if (tab === "videos") {
      for (const [i, title] of ["Author videos", "User videos"].entries()) {
        group(
          title,
          all(".video-tile", $("#list-modvideos-" + (i + 1), root)).map((n) => ({
            title: row(n, "h4"),
            url: href(n, "a.mod-image"),
            info: row(n, ".author"),
          })),
        );
      }
    } else if (tab === "logs") {
      const blocks = all(".act-log-container", root);
      const names = ["Author activity", "Mod page activity"];
      function events(scope) {
        return all("ul.action-log > li", scope)
          .map((n) => ({
            title: row(n, ".log-change h4"),
            body: html($(".log-change p", n), 5000),
            date: row(n, ".log-modified"),
            author: row(n, ".log-modified a"),
          }))
          .filter((e) => e.title || e.body)
          .slice(0, 100);
      }
      const readLog = async (block, i) => {
        const title = names[i],
          make = (state, rows = []) => ({ title, titleKey: title, rows, state });
        const lazy = $("[data-lazy-url]", block);
        if (!lazy) return make("ok", events(block));
        let u;
        try {
          u = new URL(lazy.dataset.lazyUrl, location.origin);
        } catch {
          return make("unavailable");
        }
        if (
          u.origin !== location.origin ||
          u.username ||
          u.password ||
          u.hash ||
          u.pathname !== "/Core/Libs/Common/Widgets/ModActionLogMonthlyViewer" ||
          u.searchParams.get("filter") !== (i === 0 ? "author" : "users") ||
          !Array.from(u.searchParams.keys()).every((k) => ["id", "game_id", "filter", "offset"].includes(k))
        )
          return make("unavailable");
        try {
          const response = await fetch(u, {
            method: "GET",
            redirect: "error",
            headers: { "X-Requested-With": "XMLHttpRequest" },
            signal: AbortSignal.timeout(4800),
          });
          if (!response.ok) return make(response.status === 401 || response.status === 403 ? "blocked" : "unavailable");
          const markup = (await response.text()).slice(0, 350000);
          const doc = new DOMParser().parseFromString(markup, "text/html");
          return make("ok", events(doc));
        } catch {
          return make("unavailable");
        }
      };
      const logInfo = row(root, ".tabbed-section > p"),
        lastChanged = logInfo.match(/^This page was last updated on (.+)/i)?.[1];
      if (lastChanged) result.lastChanged = lastChanged;
      else result.info = logInfo;
      result.groups = await Promise.all(blocks.slice(0, 2).map(readLog));
      const failed = result.groups.filter((g) => g.state !== "ok");
      if (failed.length === result.groups.length && failed.length)
        return status(failed.every((g) => g.state === "blocked") ? "blocked" : "unavailable");
      if (failed.length) result.partial = true;
      return status(result.groups.some((g) => g.rows.length) ? "ok" : "empty");
    } else if (tab === "docs") {
      group(
        "Documentation",
        all(".mod-document", root).map((n) => ({ title: row(n, "h3"), body: html($(".mod-doc", n), 50000) })),
      );
    } else if (tab === "articles") {
      group(
        "Author articles",
        all(".article-tile", root).map((n) => ({
          id: Number(n.id.replace(/^article-/, "")),
          title: row(n, ".tile-name a"),
          author: row(n, ".author"),
          date: time(n),
          url: href(n, ".tile-name a"),
          body: html($(".tile-desc .tile-content", n), 2000),
        })),
      );
    } else if (tab === "stats") {
      // Cumulative counters are read via the official catalog model, not the site's chart widgets.
      const rows = all(".mod-stats li,#pagetitle .statlist li,.stats li")
        .map((n) => ({ title: text(n) }))
        .filter((x) => x.title);
      group("Statistics", rows);
    }
    return status(result.groups.some((g) => g.rows.length) ? "ok" : "empty");
  }
  const token = options.token;
  window.__deckParsed = { token, data: null };
  run()
    .then(collectEmoticons)
    .then(
      (data) => {
        if (window.__deckParsed?.token === token) window.__deckParsed = { token, data };
      },
      () => {
        if (window.__deckParsed?.token === token) window.__deckParsed = { token, data: status("unavailable") };
      },
    );
  return true;
};
