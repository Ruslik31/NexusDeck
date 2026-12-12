"use strict";
import { DeckBridge } from "./bridge.js";
import { DeckLocale, t } from "./deck-locale.js";
import { $, btn, el, send } from "./deck-dom.js";
import { notice, refreshDownloadBadge } from "./deck.js";
import { catSend } from "./catalog.js";
import { deckLinkRoutes, offerDeckLink } from "./deck-links.js";
export const DeckCollectionDownloads = (() => {
  let jobs = [],
    lastControls = null;
  const active = (j) => j.state === "preparing" || j.state === "active";
  const byRevision = (card, revision) =>
    jobs.find((j) => j.game === card.game && j.slug === card.slug && j.revision === revision);
  const reasons = (code) =>
    ({
      busy: t("Another collection is downloading."),
      account: t("Connect Nexus"),
      authorization: t("Sign in to Nexus via Import History."),
      external: t("External resource: open manually."),
      missing: t("Collection file unavailable."),
      unmatched: t("No update found for this variant."),
      download: t("Could not download the file."),
      rate: t("Nexus Mods rate limit reached. Wait for the quota to reset."),
      disk: t("Not enough disk space."),
    })[code] || "";
  const stateLabel = (j) =>
    j.state === "preparing"
      ? t("Fetching results…")
      : j.state === "active"
        ? t("Downloading collection")
        : j.state === "complete"
          ? t("Done")
          : j.state === "cancelled"
            ? t("Canceled")
            : j.state === "paused"
              ? t("Paused")
              : j.state === "partial"
                ? t("Some files not downloaded")
                : t("Error");
  const count = (j) => String(j.success) + " / " + String(j.total);
  const progress = (j) =>
    j.total > 0
      ? Math.min(
          100,
          Math.floor(
            (100 * (j.success + (active(j) && j.expected > 0 ? Math.min(0.99, j.loaded / j.expected) : 0))) / j.total,
          ),
        )
      : j.state === "complete"
        ? 100
        : 0;
  const calc = (j) =>
    count(j) +
    " · " +
    new Intl.NumberFormat(DeckLocale.language, { style: "percent", maximumFractionDigits: 0 }).format(
      progress(j) / 100,
    );
  function action(label, cls, handler, key = "") {
    const b = btn(label, cls, handler);
    b.type = "button";
    if (key) b.dataset.action = key;
    return b;
  }
  function statusNode(job) {
    const node = el("div", "ndc-download-progress"),
      head = el("div", "ndc-download-stat"),
      countLabel = calc(job);
    head.append(el("strong", "", stateLabel(job)), el("span", "", countLabel));
    const bar = el("progress");
    bar.max = 100;
    bar.value = progress(job);
    bar.setAttribute("aria-label", t("Downloading collection") + " " + countLabel);
    node.append(head, bar);
    const extra = job.current || reasons(job.code);
    if (extra) node.append(el("span", "ndc-meta", extra));
    const controls = el("div", "ndc-actions");
    if (job.hasFolder)
      controls.append(
        action(t("Open downloads folder"), "secondary", () => send("collectionDownloadFolder", job.id), "folder"),
      );
    if (active(job))
      controls.append(action(t("Stop"), "secondary", () => send("collectionDownloadCancel", job.id), "cancel"));
    if (controls.children.length) node.append(controls);
    if (job.issueCount) {
      const log = el("details", "ndc-download-errors"),
        summary = el("summary", "", t("Skipped files and errors") + ": " + job.issueCount);
      log.append(summary);
      for (const issue of job.issues || []) {
        const row = el("div", "ndc-row"),
          link = deckLinkRoutes.valid(issue.url);
        row.append(
          link ? action(issue.name, "ndc-link", () => offerDeckLink(link.href)) : el("span", "", issue.name),
          el("small", "ndc-meta", reasons(issue.code)),
        );
        log.append(row);
      }
      if (job.issueCount > job.issues.length) log.append(el("small", "ndc-meta", "NexusDeck-collection-issues.json"));
      node.append(log);
    }
    return node;
  }
  function repaintStatus(host, job) {
    const opened = host.querySelector("details")?.open,
      focus = host.contains(document.activeElement)
        ? /** @type {HTMLElement} */ (document.activeElement)?.dataset.action
        : "";
    host.replaceChildren(...(job ? [statusNode(job)] : []));
    if (opened && host.querySelector("details")) host.querySelector("details").open = true;
    if (focus) host.querySelector("[data-action=" + focus + "]")?.focus({ preventScroll: true });
  }
  function controls(card, selection) {
    const block = el("div", "ndc-batch"),
      revision = Number(selection.revision);
    if (!selection.managerUrl || !Number.isInteger(revision) || revision < 1 || !selection.items?.length) return block;
    const options = el("div", "ndc-actions"),
      optional = el("input");
    optional.type = "checkbox";
    optional.checked = true;
    const label = el("label", "ndc-batch-optional");
    label.append(optional, el("span", "", t("Include optional mods")));
    const start = action(t("Download collection"), "primary", () => {
      start.disabled = true;
      catSend("collectionDownloadStart", {
        game: card.game,
        slug: card.slug,
        revision: String(revision),
        optional: optional.checked,
      });
    });
    const stat = el("div");
    options.append(start);
    if (selection.items.some((i) => i.optional)) options.append(label);
    block.append(options, stat);
    function paint() {
      const job = byRevision(card, revision);
      start.disabled = jobs.some(active);
      optional.disabled = start.disabled;
      start.textContent =
        job && !active(job) && job.state !== "complete" ? t("Resume download") : t("Download collection");
      repaintStatus(stat, job);
    }
    lastControls = { block, paint };
    paint();
    return block;
  }
  function queueNode() {
    const root = el("div", "ndc-download-jobs");
    root.id = "collectionDownloadRows";
    paintQueue(root);
    return root;
  }
  function paintQueue(root = $("collectionDownloadRows")) {
    if (!root) return;
    const old = new Map([...root.children].map((c) => [c.dataset.job, c]));
    for (const job of jobs) {
      let card = old.get(job.id);
      if (!card) {
        card = el("section", "transfer ndc-download-card");
        card.dataset.job = job.id;
        card.append(el("h3", "", job.name + " · r" + job.revision), el("div"));
        root.append(card);
      }
      repaintStatus(card.lastElementChild, job);
      old.delete(job.id);
    }
    for (const card of old.values()) card.remove();
    root.hidden = jobs.length === 0;
  }
  DeckBridge.on("collectionDownloadIssue", (d) => {
    notice(reasons(d.code));
    if (lastControls?.block.isConnected) lastControls.paint();
  });
  DeckBridge.on("collectionDownloads", (d) => {
    jobs = d.rows || [];
    if (lastControls?.block.isConnected) lastControls.paint();
    paintQueue();
    refreshDownloadBadge();
  });
  return { controls, queueNode, hasActive: () => jobs.some(active), hasJobs: () => jobs.length > 0 };
})();
// Loaded as an ES module; nothing outside this file uses its top-level names.
export {};
