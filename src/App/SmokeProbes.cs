// Probes that the installer and the portable package run against the shipped exe.
// Keep the flag names and report files: installer/NexusDeck.iss and installer/Test-*.ps1 depend on them.
using System.Text;
using System.Text.Json;

sealed partial class Deck
{
    void VerifyStorage()
    {
        var temp = Path.Combine(Path.GetTempPath(), "NexusDeck-QA", "storage-" + Guid.NewGuid().ToString("N"));
        string local = Path.Combine(temp, "local"),
            roaming = Path.Combine(temp, "roaming"),
            app = Path.Combine(temp, "app");
        var checks = new Dictionary<string, bool>();
        void Put(string p, string s) => DeckStorage.AtomicWrite(p, Encoding.UTF8.GetBytes(s));
        try
        {
            Put(Path.Combine(local, "mods.json"), "[1]");
            Put(Path.Combine(local, "stars.json"), "{}");
            Put(Path.Combine(roaming, "stars.json"), "{\"saved\":true}");
            Put(Path.Combine(local, "key.dat"), "synthetic-dpapi-bytes");
            Put(Path.Combine(local, "sync-preferences.json"), "{\"history\":false,\"mods\":true}");
            Put(Path.Combine(local, "interface-locale.json"), "\"ja\"");
            Put(Path.Combine(local, "nexus-session", "session.marker"), "existing");
            var store = new DeckStorage(local, roaming, app);
            store.Initialize();
            checks["migratesDataWithoutRemovingLegacy"] =
                File.ReadAllText(store.Data("mods.json")) == "[1]" && File.Exists(store.Profile("mods.json"));
            checks["existingRoamingWins"] = File.ReadAllText(store.Data("stars.json")) == "{\"saved\":true}";
            checks["copiesOpaqueCredential"] = File.ReadAllText(store.Data("key.dat")) == "synthetic-dpapi-bytes";
            checks["sessionStaysLocal"] =
                File.Exists(store.Profile("nexus-session/session.marker"))
                && !Directory.Exists(store.Data("nexus-session"));
            checks["settingsMigrateBesideExe"] =
                File.Exists(Path.Combine(app, "settings.json"))
                && store.Read("interface-locale.json", "") == "ja"
                && !File.Exists(store.Data("interface-locale.json"));
            checks["syncSettingsMigrate"] = !store.Read("sync-preferences.json", new SyncOptions()).history;
            using (
                var incoming = JsonDocument.Parse(
                    """{"deckLayout":"list","unknown":"discard","nexusDeck.translation.target":"es"}"""
                )
            )
                store.SaveWeb(incoming.RootElement, true);
            using (var incoming = JsonDocument.Parse("""{"deckLayout":"grid"}"""))
                store.SaveWeb(incoming.RootElement, true);
            checks["webMigrationDoesNotOverwrite"] =
                store.Web["deckLayout"] == "list" && !store.Web.ContainsKey("unknown");
            using (var incoming = JsonDocument.Parse("""{"nexusDeck.translation.target":null}"""))
                store.SaveWeb(incoming.RootElement, false);
            store.Save("interface-locale.json", "");
            using (var rows = JsonDocument.Parse("""[{"openedAt":"2026-01-01"}]"""))
                store.SaveHistory(rows.RootElement);
            checks["historySavedInRoaming"] =
                File.Exists(store.Data(DeckStorage.HistoryFile)) && store.ReadHistory()?.Contains("openedAt") == true;
            using (var rows = JsonDocument.Parse("[]"))
                store.SaveHistory(rows.RootElement);
            File.Delete(store.Data("key.dat"));
            File.Delete(store.Data("mods.json"));
            var reopened = new DeckStorage(local, roaming, app);
            reopened.Initialize();
            checks["noResurrectionAfterDisconnect"] =
                !File.Exists(store.Data("key.dat")) && !File.Exists(store.Data("mods.json"));
            checks["explicitHistoryClearSurvives"] = reopened.ReadHistory() == "[]";
            checks["explicitResetSurvives"] =
                reopened.Read("interface-locale.json", "invalid") == ""
                && reopened.Web.ContainsKey("nexusDeck.translation.target")
                && reopened.Web["nexusDeck.translation.target"] == null;
            var portable = Path.Combine(temp, "portable");
            Put(Path.Combine(portable, "NexusDeck.portable"), "");
            var portableStore = DeckStorage.ForApplication(portable, local, roaming);
            portableStore.Initialize();
            portableStore.Save("mods.json", new[] { 2 });
            checks["portableStoresDataBesideExe"] =
                portableStore.Data("mods.json") == Path.Combine(portable, "portable-data", "data", "mods.json")
                && File.ReadAllText(portableStore.Data("mods.json")) == "[2]";
            checks["portableProfileAndDownloadsAreIsolated"] =
                portableStore.Profile("nexus-session")
                    == Path.Combine(portable, "portable-data", "profile", "nexus-session")
                && DeckStorage.PortableDownloads(portable) == Path.Combine(portable, "portable-data", "downloads");
            checks["portableDoesNotTouchInstalledData"] =
                !File.Exists(store.Data("mods.json")) && DeckStorage.PortableDownloads(app) == null;
            checks["updateUsesCorrectEdition"] =
                AppUpdatePolicy.Detect(portable, null) == AppUpdateMode.Portable
                && AppUpdatePolicy.Detect(app, app + Path.DirectorySeparatorChar) == AppUpdateMode.Installed
                && AppUpdatePolicy.Detect(app, portable) == AppUpdateMode.Manual;
            checks["updateDoesNotInterruptActiveWork"] =
                AppUpdatePolicy.MayApply(false, false, false, false)
                && !AppUpdatePolicy.MayApply(true, false, false, false)
                && !AppUpdatePolicy.MayApply(false, true, false, false)
                && !AppUpdatePolicy.MayApply(false, false, true, false)
                && !AppUpdatePolicy.MayApply(false, false, false, true);
            var fakeSetup = Path.Combine(temp, "NexusDeck-9.9.9-win-x64-Setup.exe");
            Put(fakeSetup, "not a real installer");
            try
            {
                AppUpdatePolicy.StartVerifiedSetup(fakeSetup, new string('0', 64), app, "en");
                checks["setupRejectsChangedBytes"] = false;
            }
            catch (InvalidDataException)
            {
                checks["setupRejectsChangedBytes"] = true;
            }
            var blocked = Path.Combine(temp, "not-a-directory");
            File.WriteAllText(blocked, "occupied");
            var readOnly = new DeckStorage(Path.Combine(temp, "local-2"), Path.Combine(temp, "roaming-2"), blocked);
            readOnly.Initialize();
            readOnly.Save("prefer-firefox.json", false);
            var recovered = new DeckStorage(Path.Combine(temp, "local-2"), Path.Combine(temp, "roaming-2"), blocked);
            recovered.Initialize();
            checks["readOnlyAppDirectoryFallsBack"] =
                File.Exists(Path.Combine(temp, "local-2", "settings-fallback.json"))
                && !recovered.Read("prefer-firefox.json", true);
        }
        catch
        {
            checks["completed"] = false;
        }
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-storage.json"), JsonSerializer.Serialize(checks));
    }
}
