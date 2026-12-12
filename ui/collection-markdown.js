"use strict";
import { publish } from "./deck-globals.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  CollectionMarkdown: [() => CollectionMarkdown],
});

// CommonMark first, then the application's DOM allowlist. Raw HTML is disabled;
// only our disclosure tokens produce literal details/summary elements.
export const CollectionMarkdown = (() => {
  const md = globalThis.markdownit({ html: false, breaks: false, maxNesting: 24 });
  const sanitizeLink = md.validateLink.bind(md);
  md.validateLink = (url) => sanitizeLink(url) && !/^data:|^vbscript:|^javascript:|^file:/i.test(url.trim());
  const blockText = (state, line) =>
    state.src.slice(state.bMarks[line] + state.tShift[line], state.eMarks[line]).trim();
  md.block.ruler.before(
    "html_block",
    "nexus_disclosure",
    (state, start, end, silent) => {
      if (state.sCount[start] - state.blkIndent >= 4) return false;
      const line = blockText(state, start);
      const open = line.match(/^<details(?:[ \t]+open)?[ \t]*>\s*(?:<summary[ \t]*>(.*?)<\/summary[ \t]*>\s*)?$/i);
      const closed = /^<\/details[ \t]*>$/i.test(line);
      if (!open && !closed) return false;
      if (silent) return true;
      let next = start + 1,
        summary = open?.[1] || "";
      if (open && !summary && next < end) {
        const match = blockText(state, next).match(/^<summary[ \t]*>(.*?)<\/summary[ \t]*>$/i);
        if (match) {
          summary = match[1];
          next++;
        }
      }
      const token = state.push("nexus_disclosure", "", 0);
      token.block = true;
      token.meta = { open: !!open, summary: summary.slice(0, 250) };
      state.line = next;
      return true;
    },
    { alt: ["paragraph", "reference", "blockquote", "list"] },
  );
  md.renderer.rules.nexus_disclosure = (tokens, i, _, env) => {
    const item = tokens[i].meta;
    if (item.open) {
      if (env.disclosures >= 16) {
        env.ignoredDisclosures++;
        return "";
      }
      env.disclosures++;
      return "<details><summary>" + md.renderInline(item.summary || "…") + "</summary>\n";
    }
    if (env.ignoredDisclosures > 0) {
      env.ignoredDisclosures--;
      return "";
    }
    if (env.disclosures > 0) {
      env.disclosures--;
      return "</details>\n";
    }
    return "";
  };
  md.inline.ruler.before("html_inline", "nexus_break", (state, silent) => {
    const br = state.src.slice(state.pos, state.pos + 8).match(/^<br\s*\/?>/i);
    if (!br) return false;
    if (!silent) state.push("hardbreak", "br", 0);
    state.pos += br[0].length;
    return true;
  });
  md.core.ruler.after("block", "nexus_heading_level", (state) => {
    // The collection page already has its own h1 and section headings.
    for (const token of state.tokens)
      if (token.type === "heading_open" || token.type === "heading_close")
        token.tag = "h" + Math.min(6, Number(token.tag.slice(1)) + 2);
  });
  function normalize(raw) {
    let fence = null;
    return String(raw || "")
      .slice(0, 200000)
      .replace(/\r\n?/g, "\n")
      .split("\n")
      .slice(0, 8000)
      .map((line) => {
        // Preserve code fences, including fences nested in blockquotes.
        const fenceMatch = line.match(/^(?:[ \t]*>[ \t]?)*[ \t]*(\x60{3,}|~{3,})(.*)$/);
        if (fenceMatch) {
          const run = fenceMatch[1],
            rest = fenceMatch[2];
          if (fence && run[0] === fence[0] && run.length >= fence.length && !rest.trim()) fence = null;
          else if (!fence) fence = run;
          return line;
        }
        if (fence || /^(?: {4}|\t)/.test(line)) return line;
        return line
          .replace(/^((?: {0,3}>[ \t]?)* {0,3})\\([-+*])(?=[ \t])/, "$1$2")
          .replace(/^((?: {0,3}>[ \t]?)* {0,3})(?:\\|#{1,6})[ \t]*$/, "$1");
      })
      .join("\n");
  }
  function markup(raw) {
    const env = { disclosures: 0, ignoredDisclosures: 0 };
    const html = md.render(normalize(raw), env);
    return html + "</details>\n".repeat(env.disclosures);
  }
  return { markup };
})();
// Classic scripts, the host and QA still reach it through the global object.
