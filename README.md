# Nexus Deck

**English** · [Русский](README.ru.md)

Nexus Deck is an unofficial Windows app for Nexus Mods. Browse the catalog, keep track of downloads and recently viewed mods, check for updates, and queue downloads. Deck saves archives; it does not install mods into game folders.

[Download for Windows x64 and see what’s new](https://github.com/Ruslik31/NexusDeck/releases/latest)

**A personal Nexus Mods API key is required for update checks, tracked mods, and downloads.** The public catalog works without a key. See [how to connect your key](#personal-nexus-mods-api-key).

## Install on Windows

1. Download and run the Setup EXE from **Releases**. The same release provides a portable ZIP and SHA-256 checksums. Setup installs for the current user without administrator rights, by default in `%LOCALAPPDATA%\Programs\Nexus Deck`.
2. Launch **Nexus Deck** from the Start menu. To uninstall, use **Settings → Apps → Installed apps** or run the uninstaller in the app folder. Uninstalling keeps your library and downloaded archives.
3. The installer includes the .NET Desktop Runtime. The app also requires [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

**Data and settings.** Deck stores `settings.json` next to the executable, and your library, favorites, history, and credentials in `%APPDATA%\NexusDeck`. WebView2 profiles and cache stay in `%LOCALAPPDATA%\NexusDeck`. Windows DPAPI protects your API key, so copying the key file to a different PC does not transfer access. On first launch, Deck migrates data from the old location without overwriting files already migrated. Downloads go into `NexusDeck Mods` in your Downloads folder.

**Portable ZIP.** Extract the whole ZIP to a writable folder and run `NexusDeck.exe`. No installation is needed, but WebView2 Runtime is still required. Settings, library, local browser session, and downloaded archives stay in the adjacent `portable-data` folder, separate from the installed copy. If you move the portable version to another PC, you may need to re-enter your API key and sign in to Nexus Mods again.

## Update Nexus Deck

In **Settings**, select **Check for app updates** next to the version number. Deck also checks for stable releases on GitHub in the background, at most once every 12 hours. It asks before downloading the update and restarting. Update files come only from this repository and are verified against their SHA-256 checksums.

- **Installed:** Deck closes and switches to an update progress window, without the setup wizard. When the update completes, Deck reopens in the same installation. Settings, shortcuts, and the Windows app registration are kept.
- **Portable:** Deck downloads the portable ZIP, closes, replaces only changed program files, and restarts. Settings, downloads, and other data are kept. On failure it restores the previous files. If an interrupted update prevents launch, keep the old folder. Extract a verified ZIP to a new folder and copy only `portable-data`. The log and app-file backup live in a hidden `.nexusdeck-update-*` working folder next to the app.
- **Uninstalled build from source:** Deck offers to open the release page rather than replacing files in your working folder.

## Features

- Public Nexus Mods catalog with title and author search, author profiles, and direct lookup by Nexus URL or mod ID.
- Advanced filters with multiple categories and tags, languages, numeric ranges, and import from a Nexus mod-list URL.
- Mod translations with quick downloads, lists of mods that require the current mod, and collections that include it.
- Download history import and update checks against your last download, not the files installed in your game.
- Individual file descriptions, requirements, and download markers. **Download** saves the archive; **Mod manager download** hands the link to your configured manager.
- Download markers from local downloads or the Nexus Files tab for the same account. To pick up website markers, sign in through **Import history** and open the mod's file list in Deck.
- 18 interface languages. Deck follows the Windows display language by default and remembers manual selections.

## Connect to Nexus Mods

### Personal Nexus Mods API key

1. Sign in to Nexus Mods, open [API Access](https://www.nexusmods.com/users/myaccount?tab=api), and create or copy your **Personal API Key**.
2. In Nexus Deck, open **Settings** or select **Connect Nexus**. Paste your key in the **Personal Nexus Mods API key** field and connect it. Use the same Nexus Mods account you use to import your history.

The key is stored on this PC and protected by Windows DPAPI. Do not share it or publish it.

### Import history and download files

The sidebar lists games by the number of mods last downloaded in the past 30 days by default. Change it in **Settings → Game list** to all-time downloads or A–Z. Game pickers in the catalog, library, collections, and browsing history can follow the sidebar or use their own order. Each mod counts once, by its most recent recorded download.

1. Select **Import history** and sign in separately on Nexus Mods. The API key does not replace the website sign-in. If the in-app browser cannot open your history, use the local helper in [`browser-helper`](browser-helper/) and import the JSON file.
2. Select **Download** on a mod card and choose a file if prompted. The **Files** tab shows the author's descriptions and the dates provided by Nexus. Archives go to `NexusDeck Mods` in Downloads, or stay inside `portable-data` in the portable version.
3. Use **Mod manager download** to hand a download to another app. Windows needs an NXM handler, such as Vortex or Mod Organizer 2. Deck does not change your default NXM handler.

With the website session saved, Deck can import new download history in the background. Update checks use the API separately. You can turn either feature off in Settings.

Deck is an unofficial app for personal use and testing. Wider distribution requires registration under the [Nexus Mods API Acceptable Use Policy](https://help.nexusmods.com/article/114-api-acceptable-use-policy). History import depends on the format of the Nexus history page.

## Search by link or ID

Paste a Nexus Mods URL into catalog search to open a mod, an author profile, or the catalog for a game. On mod links, Deck recognizes supported tabs (for example, `?tab=files`) and ignores unrelated parameters. Pasting never starts a download or changes your NXM handler.

If you have selected a game, you can enter just the mod ID. For example, `117908` opens **NPCs Learn to Aim** when Skyrim Special Edition is selected. Mod IDs are specific to each game.

### Import filters from Nexus Mods

1. Copy the URL of a Nexus Mods **mod list** with filters selected.
2. In Deck, open **Advanced filters**, paste the URL, and select **Load from link**.
3. Review the preview and select **Apply filters** to replace your current filters. Closing without applying leaves those filters unchanged.

Import supports the game, multiple categories and tags, excluded tags, languages, field-specific search, size, download and endorsement ranges, supported date ranges, and sorting. Deck reports unsupported filters, such as random sorting. Page numbers are not imported.

## Authors in the catalog

You can restrict a search by author name. Selecting an author's name opens a profile in Deck with mods published by that account and a separate list of mods that credit the author. If the name is just a credit rather than a Nexus account, you can still search by that name.

## Links and dependencies

For supported mod pages and tabs, Deck offers a choice between opening the link in the app and opening it in a browser. External links and links to a specific file, comment, or thread can be opened in a browser.

Before downloading, Deck shows the requirements and author notes from Nexus. Queue the main file and selected dependencies together, or download them individually. Deck uses the latest main file for a dependency. If the author calls for a specific version, open **Versions on Nexus** and choose that file. Check external dependencies and DLC manually.

## Keyboard navigation

Use **Backspace**, **Alt + Left Arrow**, or the browser Back button on your keyboard or mouse to go back. **Esc** closes the active dialog or panel first; otherwise it goes back. Backspace still deletes text when a field is focused.

## Nexus Mods Collections

In **Collections**, search for collections, select a game, sort results, and save local favorites. The general collections catalog hides adult collections unless you enable them. The **Collections containing this mod** tab lists all matching collections, including those marked 18+. Mod and collection links can open in Deck or in a browser.

Collection details have three tabs: **Description**, **Changelog**, and **Mods**. **Changelog** follows the selected revision. **Mods** opens the searchable list of required and optional mods and external resources directly, without scrolling through the description or expanding the list. Going back to the catalog returns you to the same place in the results.

Deck does not install or deploy collections. It can hand off a Vortex collection to Vortex when Windows has the matching handler registered; otherwise, it opens the selected revision on Nexus. Wabbajack collections open on Nexus. Deck does not change the usual NXM handler.

### Download collection archives

Open a Vortex collection revision and select **Download collection**. Deck downloads Nexus archives one at a time in the revision's listed order, into a named folder under `NexusDeck Mods/Collections`. You can exclude optional mods. The collection view and **Downloads** show the count and percentage. Stopping keeps completed archives. If you restart the same revision, Deck skips completed files whose record and size still match.

For **exact** files, Deck uses the pinned file ID. For **prefer exact**, it looks for an update if the pinned file is unavailable. For **latest**, it follows Nexus's file update links rather than replacing the requested variant with whatever main file is newest. If Deck cannot identify the right file unambiguously, it flags the entry in the report. Open external resources manually. Archive downloads do not run Vortex, extract files, or apply FOMOD choices, plugin load order, or Vortex deployment steps.

## Viewing history and translation

**Viewing history** is local to this PC and separate from your Nexus download history. Reopening a mod moves it to the top and updates its last-viewed time. You can filter the list or clear it without touching your library.

**Translate** sends only the text of the active description or comments tab to Google Translate. It does not send your Nexus API key, cookies, link destinations, or attachments. Auto-translation is off by default and can be enabled in the mod view or Settings. Deck groups paragraphs with markers using the approach of [TWP](https://github.com/FilipePS/Traduzir-paginas-web). Translation depends on Google's web service availability. The target language follows the Windows display language or your manually selected Deck language until you set a separate translation language. Select **Original** to switch back.

## Repository layout

- [src/](src/) — Windows application code, grouped by feature.
- [ui/](ui/) — WebView interface and its runtime resources; [assets/](assets/) — application artwork.
- [tests/](tests/) — native QA entry points, offline JavaScript tests, and Windows smoke tests.
- [installer/](installer/) — installer and portable ZIP packaging; [release-notes/](release-notes/) — release notes.
- [localization/](localization/) — translation sources and checks; [browser-helper/](browser-helper/) — optional history import helper.

The root project file remains the entry point for .NET builds and CI.

## Run from source

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), and [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Run these commands from the repository root:

```powershell
dotnet run --project NexusDeck.csproj
```

To publish a Windows x64 folder that uses the system's .NET runtime:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o release/NexusDeck
```

The target PC needs .NET Desktop Runtime 10. Run `NexusDeck.exe` from the output folder alongside the other published files.

## Tests

Use Windows x64, PowerShell 7, the .NET 10 SDK, and [WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for app and UI checks. The offline JavaScript tests require Node.js 22. Run from the repository root in PowerShell 7 (`pwsh`):

```powershell
$suites = @(Get-ChildItem tests/js -File -Filter 'test-*.cjs'; Get-ChildItem localization -File -Filter 'test-*.cjs')
$paths = $suites.FullName
node --test @paths
npm ci --ignore-scripts
npm run format:check
npm run typecheck
dotnet tool restore
dotnet csharpier check .
dotnet test tests/NexusDeck.Tests
dotnet build NexusDeck.csproj -c Release -o review-build
.\tests\windows\test-single-instance.ps1 -Exe .\review-build\NexusDeck.exe
.\tests\windows\test-app-update-feed.ps1
.\tests\windows\test-portable-apply.ps1
```

### In-app QA suites

The `--qa-*` suites, the `--verify-*` account checks and the page hooks in `ui/qa` exist only in the Debug build, which doubles as the QA build: `dotnet build NexusDeck.csproj -c Debug -o qa-build`. Each suite runs on a throwaway profile and writes its report, such as `qa-catalog.json`, next to `NexusDeck.exe`. Release accepts only the smoke probes the installer and portable checks use (`--qa-startup-window`, `--qa-storage`) and `--test-update-1.6.3`. Every switch is listed in [src/App/QaOptions.cs](src/App/QaOptions.cs). A switch the build doesn't know, such as a typo or a Debug-only suite run on Release, writes `qa-error.json` and exits with code 2 instead of starting the app.

For live public catalog checks, run the QA build with `--qa-deck-links` (URL and ID search) or `--qa-catalog-filters` (filters and import). These checks do not download mods or use a personal account.

For mod tabs, run `NexusDeck.exe --qa-section-speed` from the QA build on a clean test profile. Add `--translations-first` to measure a cold Translations tab. Results and timings are recorded in `qa-section-speed.json`.

## Build the installer and portable ZIP

Both packages use the same self-contained Windows x64 build. They include the .NET Desktop Runtime but not WebView2 or user data. Building the Setup EXE also requires [Inno Setup 6.7.4 or newer](https://jrsoftware.org/inno-setup/downloads). The portable ZIP needs no Inno Setup compiler.

```powershell
dotnet publish NexusDeck.csproj -c Release -r win-x64 --self-contained true -o release/payload
.\installer\Build-Installer.ps1 -PublishDirectory release/payload -OutputDirectory release/dist
.\installer\Build-Installer.ps1 -PublishDirectory release/payload -OutputDirectory release/dist -Portable
```

Use clean output directories when rebuilding. See the [packaging guide](installer/README.md) for version selection, checksum verification, and isolated testing.

## Build test artifacts from a branch

1. On GitHub, open **Actions → Build Windows test artifacts → Run workflow** and select the branch you want to test.
2. After the run finishes, download **Artifacts → NexusDeck-test-windows-x64** from the run page. It contains the standard Setup EXE, the portable ZIP, and both SHA-256 checksums. Packaging and validation logs are in `windows-package-logs`.
3. Artifacts are kept for 14 days. The build uses the version in the branch's `NexusDeck.csproj`. It does not bump the version, create a commit or tag, publish a release, or appear in the app's update feed.

**For safer testing, use the portable ZIP.** Extract it to a new folder without copying in your existing `portable-data`. The Actions test installer uses the same app identity as the stable installer and can replace your installed copy. It is not the isolated local `-QaBuild` package.

## Publish a stable release

The version is set in `<Version>` in `NexusDeck.csproj`. Before publishing, add `release-notes/v<next-version>.md` to the default branch using the [template](release-notes/template.md). Write the full notes under `## English`, then the matching Russian notes under `## Русский`. The workflow increments the version with decimal rollover (for example, `1.6.9 → 1.7.0`) and skips occupied tags. It will not publish if either language section is missing.

On GitHub, open **Actions → Validate and release Windows → Run workflow** and select the default branch. The Node checks, Windows checks, and packaging run in parallel. Once all three jobs succeed, the workflow verifies the Setup EXE and portable ZIP against their checksums, pushes the version bump and tag together, and publishes the GitHub Release. Normal pushes and pull requests run checks only. Publishing requires write access to the repository.

Turn on **rehearsal** to run all three jobs and download next-version packages from the workflow run without pushing a version commit, creating a tag, or publishing a release. Rehearsals can use any branch and do not require completed release notes.

## License

MIT. See [LICENSE](LICENSE).

<!-- Keep README.md and README.ru.md in sync when changing features or build instructions. -->
