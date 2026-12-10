# Nexus Deck localization

The original Russian messages act as source keys. UI and native messages share the flat UTF-8 JSON maps under `ui/locales`. A locale is listed in `available.json` only after passable UI, native dialog, and settings coverage. Unrecognized Windows UI languages fall back to English; an unavailable individual translation falls back to English and then to the original source.

- Keep indexed placeholders such as `{0}` and `{1}` intact. They can change order. Prefer one phrase with placeholders over translated pieces joined with strings.
- Do not translate game names, mod names, account names, API enum values, or CSS selectors. Preserve names and terms supplied by Nexus Mods in catalog data. Distinguish **Endorsements**, **Tracked mods**, and **Favorites**; use **Files**, **Requirements**, and **Download History** where they refer to the matching Nexus features.
- The interface follows Windows display language until the user picks a locale in Settings. Translation target is separate: an explicit target takes precedence, otherwise it follows the manual interface language or Windows. Reset either setting independently. Application strings are bundled and are not sent to any translation service.

From repository root: `node localization/test-packs.cjs`, `node localization/test-native.cjs`, `node tests/js/test-locales.cjs`, `node tests/js/test-translation.cjs`. For an isolated WebView test on Windows: `NexusDeck.exe --qa-localization --windows-ui=de-DE --all-locales`. Report file: `qa-localization.json` alongside the QA build. Never ship QA outputs.
