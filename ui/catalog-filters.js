"use strict";
import { publish } from "./deck-globals.js";
import { DeckLocale, t } from "./deck-locale.js";
import { $, btn, el } from "./deck-dom.js";
import { label, notice } from "./deck.js";
import {
  catalogTag,
  catGame,
  catNum,
  catTimer,
  forgetRestoreCategory,
  loadCatalog,
  loadCatalogCategories,
  restoreCategory,
  setCatalogGame,
  setTagText,
} from "./catalog.js";
import { clearAuthorContext } from "./catalog-authors.js";
import { NexusFilterLink } from "./nexus-filter-link.js";
import { catGameCachedNames, closeGamePicker, drawGamePicker } from "./catalog-games.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  advancedFilters: [() => advancedFilters],
  advancedFacets: [() => advancedFacets],
  advancedDraft: [() => advancedDraft],
  advancedImport: [() => advancedImport],
  advancedFacetLoading: [() => advancedFacetLoading],
  advancedFacetError: [() => advancedFacetError],
  normalizeAdvanced: [() => normalizeAdvanced],
  drawAdvancedSummary: [() => drawAdvancedSummary],
  catalogFacetState: [() => catalogFacetState],
  resetAdvancedFacets: [() => resetAdvancedFacets],
  setAdvancedFilters: [() => setAdvancedFilters],
  restoreAdvancedState: [() => restoreAdvancedState],
});
const advancedKeys = ["categories", "includeTags", "excludeTags", "languages"];
const advancedText = [
  ["title", t("Title")],
  ["description", t("Description")],
  ["author", t("Author")],
  ["uploader", t("Uploader")],
];
const advancedRanges = [
  ["size", t("Main file size (MB)"), 2147483.647],
  ["downloads", t("Downloads"), 2147483647],
  ["endorsements", t("Endorsements"), 2147483647],
];
const advancedFlags = [
  ["hideTranslations", t("Hide translations")],
  ["vortex", t("Vortex support")],
  ["updated", t("Only mods that have been updated")],
];
export let advancedFilters = {},
  advancedFacets = {},
  advancedDraft = null,
  advancedImport = null,
  advancedFacetLoading = false,
  advancedFacetError = false;
const advancedFacetCache = new Map();
export function normalizeAdvanced(raw = {}) {
  const out = {};
  for (const k of advancedKeys) {
    const values = Array.isArray(raw?.[k]) ? raw[k] : [];
    const known = new Set();
    out[k] = values
      .filter(
        (x) =>
          typeof x === "string" &&
          x.trim() &&
          x.length <= 120 &&
          !known.has(x.toLowerCase()) &&
          known.add(x.toLowerCase()),
      )
      .slice(0, 100);
  }
  for (const [k] of advancedText) {
    const v = raw?.[k];
    if (typeof v === "string" && v.trim()) out[k] = v.trim().slice(0, 100);
  }
  for (const [k, , max] of advancedRanges)
    for (const edge of ["Min", "Max"]) {
      const v = raw?.[k + edge];
      if ((k === "size" ? typeof v === "number" && Number.isFinite(v) : Number.isInteger(v)) && v >= 0 && v <= max)
        out[k + edge] = k === "size" ? Math.round(v * 1000) / 1000 : v;
    }
  for (const [k] of advancedFlags) if (raw?.[k] === true) out[k] = true;
  if (["any", "only"].includes(raw?.adult)) out.adult = raw.adult;
  if (NexusFilterLink.days.includes(raw?.timeDays)) out.timeDays = raw.timeDays;
  if (["ASC", "DESC"].includes(raw?.sortDirection)) out.sortDirection = raw.sortDirection;
  return out;
}
function filtersForEditor() {
  const current = normalizeAdvanced(advancedFilters);
  const category = $("catCategory").value || restoreCategory;
  if (category && !current.categories.includes(category)) current.categories.push(category);
  if (catalogTag && !current.includeTags.includes(catalogTag)) current.includeTags.push(catalogTag);
  return current;
}
export function drawAdvancedSummary() {
  const out = $("catAdvancedSummary"),
    current = filtersForEditor(),
    items = [];
  const number = new Intl.NumberFormat(DeckLocale.language, { maximumFractionDigits: 3 });
  const labels = {
    categories: t("Category"),
    includeTags: t("Include tag"),
    excludeTags: t("Exclude tag"),
    languages: t("Language"),
  };
  for (const k of advancedKeys) for (const v of current[k]) items.push([labels[k] + ": " + v, k, v]);
  for (const [k, label] of advancedText) if (current[k]) items.push([label + ": " + current[k], k]);
  for (const [k, label] of advancedFlags) if (current[k]) items.push([label, k]);
  if (current.timeDays) items.push([t("Last {0} days", current.timeDays), "timeDays"]);
  if (
    (current.sortDirection === "ASC" && $("catSort").value !== "name") ||
    (current.sortDirection === "DESC" && $("catSort").value === "name")
  )
    items.push([current.sortDirection === "ASC" ? t("Ascending") : t("Descending"), "sortDirection"]);
  if (current.adult)
    items.push([current.adult === "only" ? t("Adult content only") : t("Any content rating"), "adult"]);
  for (const [k, label] of advancedRanges) {
    const min = current[k + "Min"],
      max = current[k + "Max"];
    if (min != null || max != null)
      items.push([
        label +
          ": " +
          (min == null ? t("Any time") : number.format(min)) +
          " — " +
          (max == null ? t("Any time") : number.format(max)),
        k,
        null,
        true,
      ]);
  }
  $("catAdvanced").textContent = items.length ? t("Filters · ") + items.length : t("Advanced filters");
  out.hidden = !items.length;
  out.replaceChildren(
    ...items.map(([label, k, v, range]) => {
      const b = btn(label + " ×", "advanced-chip", () => {
        const next = filtersForEditor();
        if (range) {
          delete next[k + "Min"];
          delete next[k + "Max"];
        } else if (v != null) next[k] = next[k].filter((x) => x !== v);
        else delete next[k];
        commitAdvanced(next);
      });
      b.type = "button";
      b.setAttribute("aria-label", t("Remove: ") + label);
      return b;
    }),
  );
}
function commitAdvanced(next) {
  advancedFilters = normalizeAdvanced(next);
  $("catCategory").value = "";
  forgetRestoreCategory();
  setTagText("");
  clearTimeout(catTimer);
  loadCatalog(0);
}
export function catalogFacetState(d) {
  advancedFacetLoading = false;
  advancedFacetError = !!d.error;
  if (!d.error) {
    advancedFacets = d;
    advancedFacetCache.set(catGame, d);
    if (advancedFacetCache.size > 20) advancedFacetCache.delete(advancedFacetCache.keys().next().value);
  }
  if ($("catFilterDialog").open) fillCatalogFilterChoices();
}
export function resetAdvancedFacets() {
  advancedFacetError = false;
  advancedFacets = advancedFacetCache.get(catGame) || {};
  advancedFacetLoading = true;
}
function makeCatalogFilterChoices(k, title, facet, searchHint) {
  const section = el("section", "filter-section");
  section.append(el("h3", "", title));
  const search = el("input");
  search.type = "search";
  search.placeholder = searchHint;
  search.setAttribute("aria-label", searchHint);
  const selected = el("div", "filter-selections"),
    list = el("div", "filter-options");
  list.setAttribute("role", "group");
  list.setAttribute("aria-label", title);
  const base =
    (advancedImport && advancedImport.game !== catGame
      ? advancedFacetCache.get(advancedImport.game)
      : advancedFacets)?.[facet] || [];
  function repaint() {
    const q = search.value.trim().toLocaleLowerCase();
    const values = advancedDraft[k];
    selected.replaceChildren(
      ...values.map((v) => {
        const b = btn(v + " ×", "advanced-chip", () => {
          advancedDraft[k] = advancedDraft[k].filter((x) => x !== v);
          repaint();
          search.focus();
        });
        b.type = "button";
        b.title = t("Remove ") + v;
        return b;
      }),
    );
    selected.hidden = !values.length;
    const matches = base.filter((x) => typeof x.value === "string" && x.value.toLocaleLowerCase().includes(q));
    list.replaceChildren(
      ...matches.map((x) => {
        const row = el("label", "filter-option"),
          ck = el("input");
        ck.type = "checkbox";
        ck.checked = values.includes(x.value);
        ck.dataset.value = x.value;
        ck.onchange = () => {
          if (ck.checked && values.length >= 100) {
            ck.checked = false;
            notice(t("Select up to 100 options in each group."));
            return;
          }
          advancedDraft[k] = ck.checked ? [...values, x.value] : values.filter((v) => v !== x.value);
          const opposite = k === "includeTags" ? "excludeTags" : k === "excludeTags" ? "includeTags" : "";
          if (opposite && ck.checked) {
            advancedDraft[opposite] = advancedDraft[opposite].filter((v) => v !== x.value);
            const p = $("filterChoice-" + opposite);
            p?.refreshChoices?.();
          }
          repaint();
          [...list.querySelectorAll("input")].find((e) => e.dataset.value === x.value)?.focus({ preventScroll: true });
        };
        row.append(ck, el("span", "", x.label), el("small", "", catNum.format(x.count)));
        return row;
      }),
    );
    if (!matches.length)
      list.append(
        el(
          "p",
          "filter-hint",
          advancedFacetLoading ? t("Loading…") : advancedFacetError ? t("Couldn't load the list.") : t("No matches."),
        ),
      );
  }
  section.id = "filterChoice-" + k;
  section.refreshChoices = repaint;
  search.oninput = repaint;
  section.append(search, selected, list);
  repaint();
  return section;
}
function fillCatalogFilterChoices() {
  if (!advancedDraft) return;
  $("catFilterChoices").replaceChildren(
    makeCatalogFilterChoices("categories", t("Categories · match any selected"), "categories", t("Find a category")),
    makeCatalogFilterChoices("languages", t("Languages · match any selected"), "languages", t("Find a language")),
    makeCatalogFilterChoices("includeTags", t("Include tags · match all selected"), "tags", t("Find a tag to include")),
    makeCatalogFilterChoices("excludeTags", t("Exclude tags"), "tags", t("Find a tag to exclude")),
  );
  $("catFilterRetry").hidden = !advancedFacetError;
}
function renderAdvancedInputs() {
  const text = el("section", "filter-section");
  text.append(el("h3", "", t("Search by field")));
  for (const [k, label] of advancedText) {
    const input = el("input");
    input.type = "search";
    input.maxLength = 100;
    input.value = advancedDraft[k] || "";
    input.name = k;
    input.oninput = () => (advancedDraft[k] = input.value);
    const row = el("label", "filter-label", label);
    row.append(input);
    text.append(row);
  }
  const limits = el("section", "filter-section");
  limits.append(el("h3", "", t("Ranges")));
  for (const [k, label, max] of advancedRanges) {
    const row = el("div", "filter-range");
    row.append(el("span", "", label));
    for (const [suffix, caption] of [
      ["Min", t("Min")],
      ["Max", t("Max")],
    ]) {
      const box = el("label", "", caption),
        input = el("input");
      input.type = "number";
      input.inputMode = "numeric";
      input.min = 0;
      input.max = max;
      input.step = k === "size" ? "0.001" : "1";
      input.name = k + suffix;
      input.value = advancedDraft[k + suffix] ?? "";
      input.placeholder = t("None");
      input.oninput = () => {
        advancedDraft[k + suffix] = input.value === "" ? null : input.valueAsNumber;
        $("catFilterError").hidden = true;
      };
      box.append(input);
      row.append(box);
    }
    limits.append(row);
  }
  const attrs = el("section", "filter-section");
  attrs.append(el("h3", "", t("More options")));
  for (const [k, label] of advancedFlags) {
    const row = el("label", "filter-option"),
      ck = el("input");
    ck.type = "checkbox";
    ck.name = k;
    ck.checked = !!advancedDraft[k];
    ck.onchange = () => (advancedDraft[k] = ck.checked);
    row.append(ck, el("span", "", label));
    attrs.append(row);
  }
  const age = el("label", "filter-label", t("Adult content")),
    select = el("select");
  select.name = "adult";
  select.append(
    new Option(t("Hide"), "hide"),
    new Option(t("Any"), "any"),
    new Option(t("Adult content only"), "only"),
  );
  select.value = advancedDraft.adult || "hide";
  select.onchange = () => (advancedDraft.adult = select.value);
  age.append(select);
  attrs.append(age);
  const period = el("label", "filter-label", t("Time range")),
    days = el("select");
  days.name = "timeDays";
  days.append(
    new Option(t("All time"), ""),
    ...NexusFilterLink.days.map((n) => new Option(t("Last {0} days", n), String(n))),
  );
  days.value = advancedDraft.timeDays || "";
  days.onchange = () => (advancedDraft.timeDays = Number(days.value));
  period.append(days);
  attrs.append(period);
  const dir = el("label", "filter-label", t("Sort direction")),
    direction = el("select");
  direction.name = "sortDirection";
  direction.append(
    new Option(t("Default"), ""),
    new Option(t("Ascending"), "ASC"),
    new Option(t("Descending"), "DESC"),
  );
  direction.value = advancedDraft.sortDirection || "";
  direction.onchange = () => (advancedDraft.sortDirection = direction.value);
  dir.append(direction);
  attrs.append(dir);
  $("catFilterInputs").replaceChildren(text, limits, attrs);
}
function openAdvancedFilters() {
  closeGamePicker();
  advancedImport = null;
  advancedDraft = filtersForEditor();
  $("catFilterError").hidden = true;
  $("catFilterLink").value = "";
  $("catFilterImportStatus").hidden = true;
  fillCatalogFilterChoices();
  renderAdvancedInputs();
  $("catFilterDialog").showModal();
  $("catFilterClose").focus();
}
function applyAdvancedDraft() {
  const form = $("catFilterDialog");
  for (const [k, label] of advancedRanges) {
    const min = advancedDraft[k + "Min"],
      max = advancedDraft[k + "Max"];
    const bad = [...form.querySelectorAll("input[type=number]")].find((x) => x.name.startsWith(k) && !x.validity.valid);
    if (bad || (min != null && max != null && min > max)) {
      const error = $("catFilterError");
      error.textContent = label + t(": check the range limits.");
      error.hidden = false;
      (bad || form.querySelector('[name="' + k + 'Max"]')).focus();
      return;
    }
  }
  const next = normalizeAdvanced(advancedDraft),
    imported = advancedImport;
  form.close();
  if (imported) {
    clearAuthorContext();
    $("catQuery").value = "";
    $("catSearchMode").value = "all";
    $("catSort").value = imported.sort;
    const target = imported.game;
    if (catGame !== target) {
      setCatalogGame(target, target ? catGameCachedNames.get(target) || label(target) : "");
      drawGamePicker({ keepScroll: true });
      loadCatalogCategories();
    }
  }
  commitAdvanced(next);
}
function importAdvancedLink() {
  const input = $("catFilterLink"),
    status = $("catFilterImportStatus"),
    parsed = NexusFilterLink.parse(input.value);
  const warning = parsed?.ignored.length ? t("Parameters not imported: {0}", parsed.ignored.join(", ")) : "";
  const ok = !!parsed?.applied;
  status.dataset.error = String(!ok);
  status.hidden = false;
  if (!ok) {
    status.textContent = parsed
      ? t("The link contains no supported filters.") + (warning ? " " + warning : "")
      : t("Paste a link to a mod list on nexusmods.com.");
    input.focus();
    return;
  }
  advancedImport = parsed;
  advancedDraft = normalizeAdvanced(parsed.advanced);
  $("catFilterError").hidden = true;
  fillCatalogFilterChoices();
  renderAdvancedInputs();
  const game = parsed.game ? catGameCachedNames.get(parsed.game) || label(parsed.game) : t("All games");
  const sort = [...$("catSort").options].find((o) => o.value === parsed.sort)?.textContent || "";
  status.textContent =
    t("Loaded: {0} · {1}. Review the filters and select Apply filters.", game, sort) + (warning ? " " + warning : "");
}
$("catFilterImport").onclick = importAdvancedLink;
$("catFilterLink").oninput = () => {
  $("catFilterImportStatus").hidden = true;
};
$("catAdvanced").onclick = openAdvancedFilters;
$("catFilterClose").onclick = () => $("catFilterDialog").close();
$("catFilterRetry").onclick = loadCatalogCategories;
$("catFilterApply").onclick = applyAdvancedDraft;
$("catFilterReset").onclick = () => {
  advancedImport = null;
  $("catFilterLink").value = "";
  $("catFilterImportStatus").hidden = true;
  advancedDraft = normalizeAdvanced();
  $("catFilterError").hidden = true;
  fillCatalogFilterChoices();
  renderAdvancedInputs();
};
$("catFilterDialog").addEventListener("keydown", (e) => {
  if (e.key === "Enter" && e.target instanceof HTMLInputElement && e.target.type !== "checkbox") {
    e.preventDefault();
    if (e.target.id === "catFilterLink") importAdvancedLink();
    else applyAdvancedDraft();
  }
});
$("catFilterDialog").addEventListener("close", () => {
  advancedDraft = null;
  advancedImport = null;
  $("catAdvanced").focus({ preventScroll: true });
});
// Advanced filter state changes made from other files; catalog-filters.js owns these variables.
export function setAdvancedFilters(next) {
  advancedFilters = next;
}
export function restoreAdvancedState(advanced) {
  advancedFilters = advanced;
  advancedFacets = advancedFacetCache.get(catGame) || {};
  advancedFacetLoading = false;
  advancedFacetError = false;
}
