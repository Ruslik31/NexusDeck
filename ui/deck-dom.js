"use strict";
import { publish } from "./deck-globals.js";
// DOM helpers with no other dependencies. Modules in the deck.js ↔ catalog.js cycle call them
// while they load to wire their controls, so they live outside the cycle (see main.js).
// Names other scripts, the host or QA use by name; see deck-globals.js.
publish({
  $: [() => $],
  send: [() => send],
  el: [() => el],
  btn: [() => btn],
});

/** Page elements by id; typed loosely because callers use dialog, input and select members. @type {(id: string) => any} */
export const $ = (id) => document.getElementById(id);
export const send = (action, value = "", tab = "") => window.chrome?.webview?.postMessage({ action, value, tab });
export function el(tag, css, txt) {
  const node = document.createElement(tag);
  if (css) node.className = css;
  if (txt !== undefined) node.textContent = txt;
  return node;
}
export function btn(txt, css, cb) {
  const b = el("button", css, txt);
  b.onclick = cb;
  return b;
}
