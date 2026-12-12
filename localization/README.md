# Nexus Deck localization

English is the source language for the desktop app. Write readable English fallback text in HTML, JavaScript and C#, and add the same key to the explicit English catalog, [en.json](../ui/locales/en.json). Russian uses [ru.json](../ui/locales/ru.json) like other translations; keep the Russian wording natural rather than mirroring English word order. The app still follows the Windows display language by default. It falls back to the English catalog and then to the English source text. The localization directory contains inventories for the web UI, native app and preferences.

- Keep indexed placeholders such as `{0}` and `{1}` intact. They can change order. Prefer one phrase with placeholders over translated pieces joined with strings.
- Do not translate game names, mod names, account names, API enum values, or CSS selectors. Preserve names and terms supplied by Nexus Mods in catalog data. Distinguish **Endorsements**, **Tracked mods**, and **Favorites**; use **Files**, **Requirements**, and **Download History** where they refer to the matching Nexus features.
- The interface follows Windows display language until the user picks a locale in Settings. Translation target is separate: an explicit target takes precedence, otherwise it follows the manual interface language or Windows. Reset either setting independently. Application strings are bundled and are not sent to any translation service.

After moving or reformatting code, refresh the file and line references in the inventories with `node localization/inventory.cjs`. It also drops strings the code no longer uses and lists UI strings that no inventory covers yet; add those once every pack has a translation.

From repository root: `node localization/test-packs.cjs`, `node localization/test-native.cjs`, `node localization/test-inventory.cjs`, `node tests/js/test-locales.cjs`, `node tests/js/test-translation.cjs`. For an isolated WebView test on Windows: `NexusDeck.exe --qa-localization --windows-ui=de-DE --all-locales`. Report file: `qa-localization.json` alongside the QA build. Never ship QA outputs.
