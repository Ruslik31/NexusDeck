"use strict";
import { publish } from "./deck-globals.js";
import { DeckLocale, t } from "./deck-locale.js";
import { DeckDiskStorage } from "./deck-storage.js";
import { createGameOrder, gameOrderModes } from "./game-order-rules.js";
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  DeckGameOrder: [() => DeckGameOrder],
});

const rules = createGameOrder({ storage: DeckDiskStorage.preferences, language: DeckLocale.language, t });
/** The sort picker the game lists put next to their game filter. */
function control(id, scope, onchange) {
  const node = document.createElement("select");
  node.id = id;
  for (const mode of scope === "sidebar" ? gameOrderModes : ["default", ...gameOrderModes])
    node.add(new Option(rules.caption(mode), mode));
  node.value = rules.current(scope);
  node.onchange = () => {
    rules.save(scope, node.value);
    onchange();
  };
  const wrap = document.createElement("label"),
    caption = document.createElement("span");
  caption.textContent = t("Sort games");
  wrap.append(caption, node);
  return wrap;
}
export const DeckGameOrder = { ...rules, control };
