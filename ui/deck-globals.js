"use strict";
// The page modules import what they use from each other. The host (ExecuteScriptAsync) and the
// native QA still reach page state and functions by bare global name, and publish() keeps those
// names working: each becomes an accessor on the global object that reads the module's own
// binding and, for let and function bindings, writes it (QA replaces functions and sets state by
// name). types/ui-globals.d.ts does not declare these names, so tsc makes the modules import them.
// A name a classic script already declared as a global (non-configurable) is left as it is.
/** @param {Record<string, [() => any, ((value: any) => void)?]>} names */
export function publish(names) {
  for (const [name, [get, set]] of Object.entries(names)) {
    if (Object.getOwnPropertyDescriptor(globalThis, name)?.configurable === false) continue;
    Object.defineProperty(globalThis, name, { get, set, configurable: true, enumerable: true });
  }
}
