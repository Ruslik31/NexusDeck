using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (DeckInstance.RunProbe(args))
            return;
        if (PortableAppUpdate.TryRunHelper(args))
            return;
        bool testing = args.Any(x =>
            x.StartsWith("--qa", StringComparison.Ordinal) || x.StartsWith("--verify-", StringComparison.Ordinal)
        );
        bool portable = DeckStorage.PortableDownloads(AppContext.BaseDirectory) is not null;
        Action? launch;
        using (
            var instance = testing
                ? null
                : DeckInstance.Start(portableApplication: portable ? AppContext.BaseDirectory : null)
        )
        {
            if (!testing && instance is null)
                return;
            ApplicationConfiguration.Initialize();
            if (!testing && portable && PortableAppUpdate.IsApplicationUpdateBlocked(AppContext.BaseDirectory))
            {
                MessageBox.Show(
                    Deck.L("The portable update did not finish. Check the backup next to the app."),
                    "Nexus Deck",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                return;
            }
            using var deck = new Deck(args);
            using var wake = instance?.Watch(deck);
            Application.Run(deck);
            launch = deck.TakeSetupLaunch();
        }
        // Release the installer mutex before Setup checks for a running copy.
        try
        {
            launch?.Invoke();
        }
        catch (Exception e)
            when (e
                    is IOException
                        or UnauthorizedAccessException
                        or InvalidOperationException
                        or FormatException
                        or System.ComponentModel.Win32Exception
            )
        {
            MessageBox.Show(
                Deck.L("Could not update Nexus Deck. You can download the new release from GitHub."),
                "Nexus Deck",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
        }
    }
}

sealed record Entry(
    string uid,
    string name,
    string game,
    int modId = 0,
    string author = "",
    string summary = "",
    string image = "",
    string version = "",
    string? updated = null,
    string? downloaded = null,
    bool? changed = null,
    int endorsements = 0
);

sealed partial class Deck : Form
{
    const string AppUrl = "https://nexusdeck.local/";
    const string HistoryUrl = "https://www.nexusmods.com/users/myaccount?tab=download+history";
    const string LoginUrl = "https://users.nexusmods.com/auth/sign_in";
    const string KeysUrl = "https://www.nexusmods.com/users/myaccount?tab=api";
    static readonly string AppVersion = typeof(Deck).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    readonly string[] args;
    readonly WebView2 main = new() { Dock = DockStyle.Fill };
    readonly HttpClient api = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(25),
    };
    readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
    List<Entry> library = [];
    Dictionary<string, bool> stars = new();
    string user = "",
        key = "";
    bool busy = false,
        demo = true;
    int refreshDone = 0,
        refreshTotal = 0;
    bool VerifyRefresh => args.Contains("--verify-refresh");
    Form? session;

    public Deck(string[] a)
    {
        args = a;
        InitializeStorage();
        LoadInterfaceLocale();
        SetSectionTitle("library");
        ApplyStartupWindowBounds();
        BackColor = Color.FromArgb(17, 19, 21);
        Controls.Add(main);
        Shown += async (_, _) =>
        {
#if QA
            if (args.Contains("--qa-history-import"))
            {
                VerifyHistoryImport();
                Close();
                return;
            }
#endif
            // Smoke probes shipped in Release: the installer and the portable package checks run them.
            if (args.Contains("--qa-storage"))
            {
                VerifyStorage();
                Close();
                return;
            }
            if (args.Contains("--qa-startup-window"))
            {
                VerifyStartupWindow();
                Close();
                return;
            }
            try
            {
                await Init();
            }
            catch (Exception e)
            {
                DeckLog.Error("Startup failed", e);
                MessageBox.Show(L("Couldn't start Nexus Deck: {0}", e.Message));
            }
        };
    }

    string FileAt(string file) => storage.Data(file);

    string ProfileAt(string directory) => storage.Profile(directory);

    T Read<T>(string file, T fallback) => storage.Read(file, fallback);

    void Save<T>(string file, T value) => storage.Save(file, value);

    async Task Init()
    {
        if (storageStartError != null)
        {
            storage.Initialize();
            storageStartError = null;
            LoadInterfaceLocale();
            RefreshNativeSectionTitle();
        }
        bool qa =
            args.Contains("--qa-game-order")
            || args.Contains("--qa-section-speed")
            || args.Contains("--qa-mod-relations")
            || args.Contains("--qa-collections-ui")
            || args.Contains("--qa-storage-ui")
            || args.Contains("--qa-localization")
            || args.Contains("--qa-catalog-filters")
            || args.Contains("--qa-catalog-authors")
            || args.Contains("--qa-deck-links")
            || args.Contains("--qa-dependencies")
            || args.Contains("--qa-translation-long")
            || args.Contains("--qa-view-history")
            || args.Contains("--qa-deck-translation")
            || args.Contains("--qa-nla-media")
            || args.Contains("--qa-mod-media")
            || args.Contains("--qa-sync")
            || args.Contains("--qa-layout")
            || args.Contains("--qa-native-sections")
            || args.Contains("--qa-catalog")
            || args.Contains("--qa")
            || args.Contains("--qa-login")
            || QaFiles
            || nativeTesting;
        bool diskStorageEnabled = !qa || args.Contains("--qa-storage-ui");
        if (!qa)
        {
            library = Read("mods.json", new List<Entry>());
            LoadSyncPreferences();
            stars = Read("stars.json", new Dictionary<string, bool>());
            catalogFavorites = Read("catalog-favorites.json", new Dictionary<string, Entry>());
            catalogReceipts = Read(ReceiptFile, new Dictionary<string, LocalModReceipt>());
            preferFirefox = Read("prefer-firefox.json", true);
            user = Read("user.json", "");
            try
            {
                key = Secrets.Transform(File.ReadAllBytes(FileAt("key.dat")), false);
            }
            catch (Exception e)
            {
                if (e is not (FileNotFoundException or DirectoryNotFoundException))
                    DeckLog.Warn("Could not read the saved API key", e);
            }
            demo = library.Count == 0 && key.Length == 0;
        }
#if QA
        if (args.Contains("--verify-entitlement"))
        {
            string result = "unavailable";
            try
            {
                if (key.Length > 0)
                {
                    var a = await Request("https://api.nexusmods.com/v1/users/validate.json", key);
                    if (
                        a.TryGetProperty("is_premium", out var p)
                        && p.ValueKind is JsonValueKind.True or JsonValueKind.False
                    )
                        result = p.GetBoolean() ? "premium" : "free";
                }
            }
            catch { }
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-entitlement.txt"), result);
            Close();
            return;
        }
        if (VerifyRefresh)
        {
            await VerifyRealRefresh();
            Close();
            return;
        }
        if (args.Contains("--verify-window-chrome"))
        {
            VerifyWindowChrome();
            Close();
            return;
        }
        if (args.Contains("--verify-tracked-games"))
        {
            await VerifyTrackedGames();
            Close();
            return;
        }
        if (args.Contains("--verify-tracked-mods"))
        {
            await VerifyTrackedMods();
            Close();
            return;
        }
        if (args.Contains("--verify-catalog-viewer"))
        {
            var sample = library
                .Where(x => IsCatalogId(x.uid))
                .OrderByDescending(x => x.downloaded)
                .Take(20)
                .Select(x => x.uid)
                .ToArray();
            await ReadViewerMarks(sample, broadcast: false);
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "qa-catalog-viewer.json"),
                JsonSerializer.Serialize(
                    new
                    {
                        configured = key.Length > 0,
                        checkedCount = sample.Length,
                        received = viewerMarks.Count,
                        downloaded = viewerMarks.Values.Count(x => x.downloaded != null),
                        updates = viewerMarks.Values.Count(x => x.kind == "update"),
                    }
                )
            );
            Close();
            return;
        }
#endif
        var env = await CoreWebView2Environment.CreateAsync(
            null,
            ProfileAt(qa ? "qa-ui-" + Environment.ProcessId : "ui")
        );
        await main.EnsureCoreWebView2Async(env);
        var c = main.CoreWebView2;
        c.Settings.AreDevToolsEnabled = qa;
        c.Settings.AreDefaultContextMenusEnabled = false;
        c.Settings.AreHostObjectsAllowed = false;
        c.Settings.IsZoomControlEnabled = false;
        c.SetVirtualHostNameToFolderMapping(
            "nexusdeck.local",
            Path.Combine(AppContext.BaseDirectory, "ui"),
            CoreWebView2HostResourceAccessKind.Deny
        );
        c.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith(AppUrl, StringComparison.Ordinal))
                e.Cancel = true;
        };
        c.NewWindowRequested += (_, e) => e.Handled = true;
        // Every UI message goes through this table (src/Bridge/BridgeRouter.cs).
        var bridge = new BridgeRouter(Send);
        bridgeRouter = bridge;
        bridge.Map("clientError", (p, value) =>
        {
            DeckLog.Warn(
                "UI error: "
                    + (value.Length > 2000 ? value[..2000] : value)
                    + (S(p, "tab") is { Length: > 0 and <= 300 } where ? " at " + where : "")
            );
        });
        bridge.Map("ready", (p, value) =>
        {
            State();
            if (!qa)
            {
                StartAutoSync();
                StartAppUpdateAutoCheck();
            }
        });
        bridge.Map("appUpdateCheck", async (p, value) =>
        {
            if (!qa)
                await ShowAppUpdateAsync();
        });
        bridge.Map("syncPrefs", (p, value) =>
        {
            if (!qa)
                SetSyncPreference(value, S(p, "tab"));
        });
        bridge.Map("deckZoom", (p, value) =>
        {
            if (int.TryParse(value, out var zoom) && zoom is 70 or 80 or 90 or 100 or 110 or 125 or 140 or 150 or 160)
                main.ZoomFactor = zoom / 100d;
        });
        bridge.Map("setSection", (p, value) =>
        {
            SetSectionTitle(value);
        });
        bridge.Map("setInterfaceLocale", async (p, value) =>
        {
            await SetInterfaceLocaleAsync(value, c);
        });
        bridge.Map("rememberViewedMod", (p, value) =>
        {
            RememberViewedMod(p);
        });
        bridge.Map("loadViewedCovers", async (p, value) =>
        {
            await LoadViewedCovers(p);
        });
        bridge.Map("sidebarArtwork", async (p, value) =>
        {
            await SidebarArtwork(value);
        });
        bridge.Map("collectionDownloadStart", async (p, value) =>
        {
            if (!qa)
                await StartCollectionBatch(p);
        });
        bridge.Map("collectionDownloadCancel", (p, value) =>
        {
            if (!qa)
                CancelCollectionBatch(value);
        });
        bridge.Map("collectionDownloadFolder", (p, value) =>
        {
            if (!qa)
                OpenCollectionBatchFolder(value);
        });
        bridge.Map("collectionManagerOpen", (p, value) =>
        {
            if (!qa)
                OpenCollectionInVortex(value);
        });
        bridge.Map("openDescriptionLink", (p, value) =>
        {
            if (
                value.Length <= 2100
                && Uri.TryCreate(value, UriKind.Absolute, out var link)
                && link.Scheme is "https" or "http"
                && link.HostNameType == UriHostNameType.Dns
                && link.Host.Contains('.')
                && !link.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
                && link.UserInfo.Length == 0
            )
                Open(link.AbsoluteUri);
        });
        bridge.Map("history", async (p, value) =>
        {
            if (!autoSyncRunning)
                await History();
            else
                Notice(L("Background sync is running. You can open Import History when it finishes."));
        });
        bridge.Map("keypage", (p, value) =>
        {
            Open(KeysUrl);
        });
        bridge.Map("savekey", async (p, value) =>
        {
            await SetKey(value);
        });
        bridge.Map("refresh", async (p, value) =>
        {
            if (!autoSyncRunning && !busy)
            {
                await Refresh();
                if (library.Count > 0 && !demo && key.Length > 0)
                {
                    lastCheckedAt = DateTimeOffset.UtcNow;
                    nextCheck = lastCheckedAt.Value.AddMinutes(30);
                    SaveSyncTimes();
                    State();
                    Send(new { type = "refreshVisible" });
                }
            }
        });
        bridge.Map("demo", (p, value) =>
        {
            demo = true;
            State();
        });
        bridge.Map("showlibrary", (p, value) =>
        {
            demo = false;
            State();
        });
        bridge.Map("star", (p, value) =>
        {
            ToggleStar(value, qa);
        });
        bridge.Map("open", (p, value) =>
        {
            var m = FindMod(value);
            if (m != null && m.modId > 0 && ValidGame(m.game))
            {
                var tab = S(p, "tab");
                var url =
                    $"https://www.nexusmods.com/{m.game}/mods/{m.modId}"
                    + (tab is "files" or "requirements" || NexusReaderRoutes.IsTab(tab) ? "?tab=" + tab : "");
                Send(new { type = "deckLinkOffer", url });
            }
        });
        bridge.Map("files", async (p, value) =>
        {
            var fileMod = FindMod(value);
            if (fileMod != null)
            {
                try
                {
                    Send(new { type = "files", data = await GetFiles(fileMod) });
                }
                catch (Exception ex)
                {
                    Send(
                        new
                        {
                            type = "filesError",
                            uid = value,
                            message = ex is HttpRequestException ? L("Nexus didn't load the file list.") : ex.Message,
                        }
                    );
                }
            }
        });
        bridge.Map("nativeDownload", async (p, value) =>
        {
            if (int.TryParse(S(p, "tab"), out var localId))
                await StartBackground(value, localId, S(p, "link"));
        });
        bridge.Map("managerDownload", async (p, value) =>
        {
            if (int.TryParse(S(p, "tab"), out var managerId))
                await StartBackground(value, managerId, "", manager: true);
        });
        bridge.Map("managerWebsite", (p, value) =>
        {
            if (FindMod(value) is Entry managerMod && int.TryParse(S(p, "tab"), out var managerFile))
                StartNexusDownload(managerMod, managerFile, preferFirefox, true);
        });
        bridge.Map("cancelDownload", (p, value) =>
        {
            CancelTransfer(value);
        });
        bridge.Map("downloadsFolder", (p, value) =>
        {
            OpenTransfersFolder();
        });
        bridge.Map("download", (p, value) =>
        {
            var target = FindMod(value);
            if (target != null && int.TryParse(S(p, "tab"), out var fileId))
                StartNexusDownload(
                    target,
                    fileId,
                    !string.Equals(S(p, "browser"), "default", StringComparison.Ordinal)
                );
        });
        bridge.Map("chooseBrowser", (p, value) =>
        {
            preferFirefox = value != "default";
            if (!qa)
                Save("prefer-firefox.json", preferFirefox);
        });
        bridge.Map("export", (p, value) =>
        {
            Export();
        });
        bridge.Map("disconnect", async (p, value) =>
        {
            if (
                !CollectionBatchIsActive
                && !busy
                && !autoSyncRunning
                && !transfers.Any(t => t.Status is "queued" or "link" or "active")
                && !qa
                && MessageBox.Show(
                    L("Remove the local key, history, and Nexus Mods session?"),
                    "Nexus Deck",
                    MessageBoxButtons.YesNo
                ) == DialogResult.Yes
            )
            {
                websiteFileReadSuspended = true;
                try
                {
                    ClearWebsiteFileMarks();
                    session?.Close();
                    var env2 = await CoreWebView2Environment.CreateAsync(null, ProfileAt("nexus-session"));
                    using var control = new WebView2();
                    await control.EnsureCoreWebView2Async(env2);
                    await control.CoreWebView2.Profile.ClearBrowsingDataAsync();
                    key = user = "";
                    ResetSyncState();
                    library = [];
                    stars.Clear();
                    ClearCatalog();
                    foreach (
                        var file in new[]
                        {
                            "key.dat",
                            "user.json",
                            "mods.json",
                            "stars.json",
                            "catalog-favorites.json",
                            ReceiptFile,
                        }
                    )
                        File.Delete(FileAt(file));
                    demo = true;
                    State();
                }
                finally
                {
                    websiteFileReadSuspended = false;
                }
            }
        });
        // The Nexus reader requests share one guest WebView, so a new one replaces the one in flight.
        // Settings and history writes: no slot, so a newer write never cancels an older one.
        var storageBudget = TimeSpan.FromSeconds(10);
        object StorageFailure() => new { success = false };
        bridge.MapRequest(
            "importWebSettings",
            null,
            storageBudget,
            (p, _) => Task.FromResult<object?>(diskStorageEnabled ? WriteBrowserSettings(p, true) : StorageFailure()),
            StorageFailure
        );
        bridge.MapRequest(
            "writeWebSettings",
            null,
            storageBudget,
            (p, _) => Task.FromResult<object?>(diskStorageEnabled ? WriteBrowserSettings(p, false) : StorageFailure()),
            StorageFailure
        );
        bridge.MapRequest(
            "writeViewingHistory",
            null,
            storageBudget,
            (p, _) => Task.FromResult<object?>(diskStorageEnabled ? WriteViewingHistory(p) : StorageFailure()),
            StorageFailure
        );
        bridge.MapRequest("translateBlocks", null, TimeSpan.FromSeconds(25), TranslateBlocks, () =>
            new { error = L("Google didn't return a translation. The original is preserved.") }
        );
        // Catalog: the GraphQL catalog answers in seconds; the budgets leave room for a slow network.
        bridge.MapRequest("catalogSearch", CatalogSearchSlot, TimeSpan.FromSeconds(45), CatalogSearch, () =>
            new { message = L("Couldn't load the Nexus Mods catalog. Check your connection or try again later.") }
        );
        bridge.MapRequest<CatalogGamesRequest>(
            "catalogGames",
            CatalogGamesSlot,
            TimeSpan.FromSeconds(30),
            CatalogGames,
            () => new { error = true }
        );
        bridge.MapRequest<CatalogCategoriesRequest>(
            "catalogCategories",
            CatalogCategoriesSlot,
            TimeSpan.FromSeconds(30),
            CatalogCategories,
            EmptyCatalogCategories
        );
        bridge.MapRequest<CatalogDetailsRequest>(
            "catalogDetails",
            CatalogDetailsSlot,
            TimeSpan.FromSeconds(45),
            CatalogDetails,
            () => new { error = true }
        );
        bridge.MapRequest<CatalogFilesRequest>("catalogFiles", null, TimeSpan.FromSeconds(60), CatalogFiles, () =>
            new { error = true }
        );
        // Dependencies: the plan reads Nexus within 24 s. Queuing has no limit, because files it queued
        // stay queued and the reply must say which; the dialog warns after 30 s and waits for it.
        bridge.MapRequest("dependencyPlan", "dependency-plan", TimeSpan.FromSeconds(24), DependencyPlan, () =>
            new { error = L("Couldn't check requirements on Nexus. Try again.") }
        );
        bridge.MapRequest("dependencyFetch", null, Timeout.InfiniteTimeSpan, DependencyFetch, () =>
            new { error = L("Couldn't prepare the selected files."), count = 0 }
        );
        bridge.MapRequest("catalogSearchLink", "catalog-link", TimeSpan.FromSeconds(17), CatalogSearchLink, () =>
            new { error = true }
        );
        // Tracked lists read every tracked mod from Nexus, which can take a while for long lists.
        bridge.MapRequest(
            "trackedGames",
            "tracked-games",
            TimeSpan.FromSeconds(60),
            (_, call) => TrackedGames(call),
            () => new { error = true }
        );
        bridge.MapRequest("trackedMods", TrackedModsSlot, TimeSpan.FromSeconds(90), TrackedMods, () =>
            new { rows = Array.Empty<Entry>(), error = true }
        );
        // The signed-in website read has its own 10 s budget after a 3 s wait for its turn.
        bridge.MapRequest(
            "siteFileMarks",
            null,
            TimeSpan.FromSeconds(30),
            (p, call) =>
                qa ? Task.FromResult<object?>(new { rows = Array.Empty<object>() }) : WebsiteFileMarks(p, call),
            () => new { rows = Array.Empty<object>() }
        );
        // Like dependencyFetch, no limit: once a download starts, the reply must say so.
        bridge.MapRequest("downloadLatest", null, Timeout.InfiniteTimeSpan, DownloadLatestCatalog, () =>
            new { choose = true, error = L("Couldn't get the latest version. Try choosing a file manually.") }
        );
        // Collections: a new search, detail or game lookup replaces the one of its kind in flight.
        var collectionBudget = TimeSpan.FromSeconds(20);
        object CollectionFailure() => new { error = true };
        bridge.MapRequest<CollectionSearchRequest>(
            "collectionSearch",
            "collections",
            collectionBudget,
            (request, call) => SearchCollections(request, call, forMod: false),
            CollectionFailure
        );
        bridge.MapRequest<CollectionSearchRequest>(
            "modCollections",
            "mod-collections",
            collectionBudget,
            (request, call) => SearchCollections(request, call, forMod: true),
            CollectionFailure
        );
        bridge.MapRequest<CollectionDetailRequest>(
            "collectionDetails",
            "collection-detail",
            collectionBudget,
            CollectionDetails,
            CollectionFailure
        );
        bridge.MapRequest<CollectionGamesRequest>(
            "collectionGamesSearch",
            "collection-games",
            collectionBudget,
            CollectionGames,
            CollectionFailure
        );
        bridge.MapRequest<CatalogAuthorRequest>("catalogAuthor", null, TimeSpan.FromSeconds(15), CatalogAuthor, () =>
            new { error = true }
        );
        bridge.MapRequest<ModTranslationResolveRequest>(
            "modTranslationResolve",
            null,
            TimeSpan.FromSeconds(16),
            ResolveModTranslation,
            () => new { error = true }
        );
        bridge.MapRequest<DeckLinkRequest>("resolveDeckLink", null, TimeSpan.FromSeconds(17), ResolveDeckLink, () =>
            new { error = L("Couldn't load this mod in Nexus Deck. You can open it in a browser.") }
        );
        bridge.MapRequest<ModRelationsRequest>(
            "modRelations",
            NexusReaderSlot,
            NexusReaderBudget,
            LoadModRelations,
            UnavailableSection
        );
        bridge.MapRequest<NexusSectionRequest>(
            "loadNexusSection",
            NexusReaderSlot,
            NexusReaderBudget,
            LoadNexusSection,
            UnavailableSection
        );
        c.WebMessageReceived += async (_, e) =>
        {
            if (appUpdateShuttingDown || !e.Source.StartsWith(AppUrl, StringComparison.Ordinal))
                return;
            using var msg = JsonDocument.Parse(e.WebMessageAsJson);
            var p = msg.RootElement;
            var action = S(p, "action");
            try
            {
                await bridge.DispatchAsync(p);
            }
            catch (Exception ex)
            {
                DeckLog.Error("Message '" + action + "' failed", ex);
                Notice(
                    ex is HttpRequestException
                        ? L("Nexus Mods isn't responding right now. Try again later.")
                        : ex.Message
                );
            }
        };
#if QA
        if (args.Contains("--qa-login"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (e.IsSuccess)
                    await History();
            };
        if (QaFiles || nativeTesting)
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                if (nativeTesting)
                    await NativeChecks();
                await Task.Delay(350);
                await c.ExecuteScriptAsync(
                    nativeTesting ? "window.qaNative=true; window.qaFiles()" : "window.qaFiles()"
                );
                for (int i = 0; i < 80; i++)
                {
                    await Task.Delay(200);
                    var result = await c.ExecuteScriptAsync("window.fileQaResult || null");
                    if (result != "null")
                    {
                        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-files.json"), result);
                        Close();
                        return;
                    }
                }
                File.WriteAllText(
                    Path.Combine(AppContext.BaseDirectory, "qa-files.json"),
                    JsonSerializer.Serialize(new { timeout = true })
                );
                Close();
            };
        if (args.Contains("--qa"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                await Task.Delay(1500);
                var report = await c.ExecuteScriptAsync("window.qa()");
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa.json"), report);
                using (var fs = File.Create(Path.Combine(AppContext.BaseDirectory, "preview.png")))
                    await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                Close();
            };
        if (args.Contains("--qa-catalog"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await c.ExecuteScriptAsync("window.qaCatalog()");
                    for (int i = 0; i < 150; i++)
                    {
                        await Task.Delay(250);
                        var report = await c.ExecuteScriptAsync("window.qaCatalogResult || null");
                        if (report != "null")
                        {
                            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-catalog.json"), report);
                            using (var fs = File.Create(Path.Combine(AppContext.BaseDirectory, "catalog-preview.png")))
                                await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                            Close();
                            return;
                        }
                    }
                    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-catalog.json"), "{\"timeout\":true}");
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-collections-ui"))
            c.NavigationCompleted += async (_, e) =>
            {
                try
                {
                    if (e.IsSuccess)
                        await VerifyCollectionsUi();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-collections-ui.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-game-order"))
            c.NavigationCompleted += async (_, e) =>
            {
                try
                {
                    if (e.IsSuccess)
                        await VerifyGameOrder();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-game-order.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-section-speed"))
            c.NavigationCompleted += async (_, e) =>
            {
                try
                {
                    if (e.IsSuccess)
                        await VerifySectionSpeed();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-section-speed-error.txt"),
                        ex.ToString()
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-mod-relations"))
            c.NavigationCompleted += async (_, e) =>
            {
                try
                {
                    if (e.IsSuccess)
                        await VerifyModRelations();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-mod-relations.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-native-sections"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyNativeSections();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-native-sections.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-layout"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyLayout();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-layout.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-sync"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifySync();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-sync.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-mod-media"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyModMedia();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-mod-media.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-nla-media"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyNlaMedia();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-nla-media.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-deck-translation"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyDeckTranslation();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-deck-translation.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-view-history"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyViewingHistory();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-view-history.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-translation-long"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyLongTranslation();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-translation-long.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-deck-links") || args.Contains("--qa-dependencies"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    if (args.Contains("--qa-deck-links"))
                        await VerifyDeckLinks();
                    else
                        await VerifyDependencies();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(
                            AppContext.BaseDirectory,
                            args.Contains("--qa-deck-links") ? "qa-deck-links.json" : "qa-dependencies.json"
                        ),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-catalog-authors"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyCatalogAuthors();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-catalog-authors.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-catalog-filters"))
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                    return;
                try
                {
                    await VerifyCatalogAdvanced();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-catalog-filters.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        if (args.Contains("--qa-localization"))
        {
            bool started = false;
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess || started)
                    return;
                started = true;
                try
                {
                    await VerifyInterfaceLocaleAsync(c);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-localization.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        }
        if (args.Contains("--qa-storage-ui"))
        {
            bool started = false;
            c.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess || started)
                    return;
                started = true;
                try
                {
                    await VerifyStorageUi(c);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "qa-storage-ui.json"),
                        JsonSerializer.Serialize(new { error = ex.ToString() })
                    );
                }
                finally
                {
                    Close();
                }
            };
        }
        await LoadQaScripts(c);
#endif
        if (diskStorageEnabled)
            await InjectDiskStorage(c);
        await InjectWindowsLocale(c);
        c.Navigate(AppUrl + "index.html");
    }

    static string S(JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object
        && e.TryGetProperty(k, out var v)
        && v.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? v.ToString()
            : "";

    static bool ValidGame(string v) => Regex.IsMatch(v, @"^[a-z0-9][a-z0-9_-]{0,80}$");

    void Send(object data) => main.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(data, json));

    void Notice(string message) => Send(new { type = "notice", message });

    void State() =>
        Send(
            new
            {
                type = "state",
                programVersion = AppVersion,
                appLanguage = InterfaceLanguage,
                entries = demo ? Demo() : library,
                catalogPins = PinnedCatalog().ToArray(),
                stars,
                user,
                connected = key.Length > 0,
                demo,
                busy,
                refreshDone,
                refreshTotal,
                syncHistoryAuto,
                syncModsAuto,
                historySyncState,
                lastChecked = lastCheckedAt,
                lastImported = lastImportedAt,
            }
        );

    static void Open(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });

    async Task<JsonElement> Request(string url, string secret, object? query = null, CancellationToken cancel = default)
    {
        using var req = new HttpRequestMessage(query == null ? HttpMethod.Get : HttpMethod.Post, url);
        req.Headers.Add("Application-Name", "Nexus Deck");
        req.Headers.Add("Application-Version", AppVersion);
        req.Headers.UserAgent.ParseAdd("NexusDeck/" + AppVersion);
        req.Headers.Accept.ParseAdd("application/json");
        if (secret.Length > 0)
            req.Headers.Add("apikey", secret);
        if (query != null)
            req.Content = JsonContent.Create(query);
        using var res = await api.SendAsync(req, cancel);
        if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException(L("Nexus denied access. Check the API key or try again later."));
        if ((int)res.StatusCode == 429)
            throw new NexusQuotaException(L("You've reached the Nexus Mods rate limit. Loaded mod cards were saved."));
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    async Task SetKey(string value)
    {
        if (
            CollectionBatchIsActive
            || busy
            || autoSyncRunning
            || transfers.Any(t => t.Status is "queued" or "link" or "active")
        )
        {
            Notice(L("Wait for current downloads or sync to finish."));
            return;
        }
        value = value.Trim();
        if (!Regex.IsMatch(value, @"^[!-~]{20,512}$"))
        {
            Notice(L("Paste your personal API key from Nexus Mods."));
            return;
        }
        busy = true;
        State();
        try
        {
            var data = await Request("https://api.nexusmods.com/v1/users/validate.json", value);
            var name = S(data, "name");
            if (name == "")
                throw new InvalidOperationException(L("Nexus didn't return an account name. The key wasn't saved."));
            if (user.Length > 0 && !string.Equals(user, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    L("This is a different account. Disconnect the previous account in Settings first.")
                );
            DeckStorage.AtomicWrite(FileAt("key.dat"), Secrets.Protect(value));
            ClearWebsiteFileMarks();
            viewerMarks.Clear();
            ResetTrackedMods();
            key = value;
            user = name;
            Save("user.json", user);
            ResetSyncState();
            Send(new { type = "catalogAuthChanged" });
            demo = false;
            Notice(L("API connected: {0}", user));
        }
        finally
        {
            busy = false;
            State();
        }
        await RunAutoSync(force: true);
    }

    async Task Refresh(bool quiet = false)
    {
        if (busy)
            return;
        if (demo)
        {
            Notice(L("Demo mode shows sample mods. Import your history to check real mods."));
            return;
        }
        if (library.Count == 0)
        {
            if (!quiet)
                Notice(L("Your library is empty. Sign in to Nexus through Import History or import from a file."));
            return;
        }
        busy = true;
        var refreshQueue = library
            .Where(m => Regex.IsMatch(m.uid, @"^\d+$"))
            .OrderBy(m => m.changed.HasValue)
            .ToArray();
        refreshDone = 0;
        refreshTotal = refreshQueue.Length;
        if (!quiet)
            State();
        int checkedCount = 0;
        var pendingReceipts = new List<Entry>();
        try
        {
            const string query =
                "query Deck($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{uid modId name author summary thumbnailUrl pictureUrl updatedAt version endorsements viewerDownloaded viewerUpdateAvailable game{domainName}}}}";
            foreach (var batch in refreshQueue.Chunk(35))
            {
                var answer = await Request(
                    "https://api.nexusmods.com/v2/graphql",
                    key,
                    new { query, variables = new { uids = batch.Select(x => x.uid).ToArray(), count = batch.Length } }
                );
                if (
                    !answer.TryGetProperty("data", out var data)
                    || data.ValueKind != JsonValueKind.Object
                    || !data.TryGetProperty("modsByUid", out var page)
                    || page.ValueKind != JsonValueKind.Object
                    || !page.TryGetProperty("nodes", out var nodes)
                )
                    throw new InvalidOperationException(
                        L("Nexus didn't return the mod cards. Your history is safe; try checking again later.")
                    );
                var map = nodes.EnumerateArray().Where(o => S(o, "uid") != "").ToDictionary(o => S(o, "uid"));
                foreach (var old in batch)
                {
                    int idx = library.FindIndex(x => x.uid == old.uid);
                    if (idx < 0)
                        continue;
                    var current = library[idx];
                    if (!map.TryGetValue(old.uid, out var n))
                        continue;
                    string d = S(n, "viewerDownloaded"),
                        u = S(n, "updatedAt");
                    bool? status = null;
                    if (
                        key.Length > 0
                        && DateTimeOffset.TryParse(d, out _)
                        && n.TryGetProperty("viewerUpdateAvailable", out var f)
                        && f.ValueKind is JsonValueKind.True or JsonValueKind.False
                    )
                        status = f.GetBoolean();
                    var thumb = S(n, "thumbnailUrl");
                    if (thumb == "")
                        thumb = S(n, "pictureUrl");
                    var game = n.TryGetProperty("game", out var g) ? S(g, "domainName") : "";
                    int.TryParse(S(n, "modId"), out int id);
                    int.TryParse(S(n, "endorsements"), out int likes);
                    var baseline = ChooseRefreshBaseline(current, d, u, status);
                    library[idx] = current with
                    {
                        name = S(n, "name") is { Length: > 0 } name ? name : old.name,
                        game = ValidGame(game) ? game : old.game,
                        modId = id > 0 ? id : old.modId,
                        author = S(n, "author"),
                        summary = S(n, "summary"),
                        image = thumb,
                        version = S(n, "version"),
                        updated = u,
                        downloaded = baseline.date,
                        changed = baseline.changed,
                        endorsements = likes,
                    };
                    if (
                        catalogReceipts.TryGetValue(current.uid, out var local)
                        && !(status.HasValue && HasNewerExternalDownload(local, d))
                    )
                    {
                        // Do not turn a recent optional/old-file receipt into evidence of the latest version.
                        var entry = library[idx];
                        bool? exact = null;
                        var hasFiles = TryReceiptFiles(entry, out var known);
                        if (hasFiles)
                            exact = CompareDownloadedMain(known, local);
                        var reconciled = ReconcileReceiptRefreshStatus(exact, current.changed, local, d, status);
                        if (!hasFiles || reconciled is null)
                            pendingReceipts.Add(entry);
                        library[idx] = entry with { changed = reconciled };
                    }
                    checkedCount++;
                }
                refreshDone += batch.Length;
                if (!quiet)
                    Send(
                        new
                        {
                            type = "checkProgress",
                            refreshDone,
                            refreshTotal,
                        }
                    );
            }
            await VerifyPendingReceiptStatuses(pendingReceipts);
            if (!quiet)
                Notice(
                    key.Length == 0
                        ? L("Mod cards loaded: {0}. Connect an API key to see update statuses.", checkedCount)
                        : L(
                            "Checked: {0}/{1}. Updates: {2}. No Nexus data: {3}.",
                            refreshDone,
                            refreshTotal,
                            library.Count(x => x.changed == true),
                            library.Count(x => !x.changed.HasValue)
                        )
                );
        }
        finally
        {
            busy = false;
            Save("mods.json", library);
            State();
            PublishLibraryMarks(library);
        }
    }

    async Task AcceptHistory(HistoryResult result, Form win)
    {
        if (result.entries is not { Count: > 0 } rows)
            throw new InvalidOperationException(
                result.message switch
                {
                    "Couldn't recognize the Nexus Mods history table." => L(
                        "Couldn't recognize the Nexus Mods history table."
                    ),
                    "This file is too large to import into Nexus Deck history." => L(
                        "This file is too large to import into Nexus Deck history."
                    ),
                    "The Nexus Mods history table didn't load." => L("The Nexus Mods history table didn't load."),
                    null or "" => L("History not found. Check your sign-in."),
                    _ => L(result.message),
                }
            );
        var clean = CleanHistoryImport(rows);
        if (clean.Length == 0)
            throw new InvalidOperationException(L("The file doesn't contain recognizable Nexus mods."));
        int added = MergeHistory(clean).added;
        demo = false;
        Save("mods.json", library);
        lastImportedAt = DateTimeOffset.UtcNow;
        nextHistory = lastImportedAt.Value.AddMinutes(20);
        historySyncState = "ready";
        nextCheck = DateTimeOffset.UtcNow.AddMinutes(30);
        SaveSyncTimes();
        State();
        win.Close();
        Notice(L("New mods imported: {0}.", added));
        await Refresh();
        if (key.Length > 0)
        {
            lastCheckedAt = DateTimeOffset.UtcNow;
            nextCheck = lastCheckedAt.Value.AddMinutes(30);
            SaveSyncTimes();
            State();
            Send(new { type = "refreshVisible" });
        }
    }

    async Task History()
    {
        if (session != null)
        {
            session.Activate();
            return;
        }
        ClearWebsiteFileMarks();
        bool loginTest = args.Contains("--qa-login");
        WebView2 site = new() { Dock = DockStyle.Fill };
        var win = new Form
        {
            Text = L("Nexus Deck · Nexus Mods sign-in and history"),
            StartPosition = FormStartPosition.CenterParent,
            Size = new(1180, 800),
            MinimumSize = new(740, 520),
            BackColor = BackColor,
            ForeColor = Color.White,
        };
        session = win;
        win.HandleCreated += (_, _) => ApplyDarkCaption(win);
        if (loginTest)
            win.Opacity = .01;
        var flowDirection = InterfaceCulture.TextInfo.IsRightToLeft ? RightToLeft.Yes : RightToLeft.No;
        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            RightToLeft = flowDirection,
            BackColor = Color.FromArgb(30, 33, 35),
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new(9, 7, 9, 3),
            Margin = Padding.Empty,
            WrapContents = true,
        };
        Button Btn(string t) =>
            new()
            {
                Text = t,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(88, 33),
                Padding = new(10, 2, 10, 2),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(48, 52, 54),
            };
        var login = Btn(L("Sign in to Nexus"));
        var home = Btn(L("Download History"));
        var capture = Btn(L("Import"));
        var external = Btn(L("In browser ↗"));
        var importFile = Btn(L("From file…"));
        var note = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new(13, 2, 13, 9),
            Margin = Padding.Empty,
            Text = L("Opening the Nexus Mods sign-in page…"),
            ForeColor = Color.Gainsboro,
        };
        capture.Enabled = home.Enabled = login.Enabled = false;
        void KeepHistoryControlsInBounds()
        {
            int width = Math.Max(1, win.ClientSize.Width);
            bar.MaximumSize = new Size(width, 0);
            note.MaximumSize = new Size(width, 0);
        }
        win.ClientSizeChanged += (_, _) => KeepHistoryControlsInBounds();
        KeepHistoryControlsInBounds();
        bar.Controls.AddRange([login, home, capture, external, importFile]);
        top.Controls.Add(bar, 0, 0);
        top.Controls.Add(note, 0, 1);
        win.Controls.Add(site);
        win.Controls.Add(top);
        win.FormClosed += (_, _) => session = null;
        win.Show(this);
        external.Click += (_, _) =>
        {
            Open(HistoryUrl);
            note.Text = L(
                "History opened in your browser. To import it, use the included browser helper, then choose From file."
            );
        };
        importFile.Click += async (_, _) =>
        {
            if (busy || autoSyncRunning)
                return;
            using var chooser = new OpenFileDialog
            {
                Filter = L("Nexus Deck history") + " (*.json)|*.json",
                InitialDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads"
                ),
                CheckFileExists = true,
            };
            if (chooser.ShowDialog(win) != DialogResult.OK)
                return;
            try
            {
                if (new FileInfo(chooser.FileName).Length > 8_000_000)
                    throw new InvalidOperationException(L("This file is too large to import into Nexus Deck history."));
                var record = JsonSerializer.Deserialize<HistoryResult>(
                    await File.ReadAllTextAsync(chooser.FileName),
                    json
                );
                if (record?.format != "nexus-deck-history-v1")
                    throw new InvalidOperationException(
                        L("Choose a JSON file saved by the Nexus Deck browser helper.")
                    );
                await AcceptHistory(record, win);
            }
            catch (Exception ex)
            {
                if (!win.IsDisposed)
                    note.Text = ex is JsonException ? L("This file doesn't look like Nexus Deck history.") : ex.Message;
                else
                    Notice(ex.Message);
            }
        };
        CoreWebView2 core;
        try
        {
            var env = await CoreWebView2Environment
                .CreateAsync(null, ProfileAt(loginTest ? "qa-nexus-" + Environment.ProcessId : "nexus-session"))
                .WaitAsync(TimeSpan.FromSeconds(15));
            if (win.IsDisposed)
                return;
            await site.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(15));
            core = site.CoreWebView2;
        }
        catch (Exception)
        {
            if (!win.IsDisposed)
                note.Text = L("The embedded browser didn't start. Open your history in a regular browser instead.");
            if (loginTest)
            {
                File.WriteAllText(
                    Path.Combine(AppContext.BaseDirectory, "login-qa.txt"),
                    "WebView initialization failed"
                );
                Close();
            }
            return;
        }
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDevToolsEnabled = false;
        bool Allowed(string s) =>
            Uri.TryCreate(s, UriKind.Absolute, out var uri)
            && uri.Scheme == "https"
            && (uri.Host == "nexusmods.com" || uri.Host.EndsWith(".nexusmods.com", StringComparison.Ordinal));
        bool IsHistory(string s) =>
            Uri.TryCreate(s, UriKind.Absolute, out var u)
            && u.Scheme == "https"
            && u.Host == "www.nexusmods.com"
            && u.AbsolutePath.EndsWith("/users/myaccount", StringComparison.OrdinalIgnoreCase)
            && Uri.UnescapeDataString(u.Query.Replace('+', ' '))
                .Contains("tab=download history", StringComparison.OrdinalIgnoreCase);
        int generation = 0;
        bool blocked = false;
        string? firstCheck = null;
        var timeout = new System.Windows.Forms.Timer() { Interval = 14000 };
        timeout.Tick += (_, _) =>
        {
            timeout.Stop();
            if (!capture.Enabled)
                note.Text = L(
                    "The page took too long to respond. Click Sign in to Nexus again or open the site in your browser."
                );
            if (loginTest)
            {
                File.WriteAllText(
                    Path.Combine(AppContext.BaseDirectory, "login-qa.txt"),
                    "login: " + firstCheck + Environment.NewLine + "timeout: " + note.Text
                );
                win.Close();
                Close();
            }
        };
        win.FormClosed += (_, _) => timeout.Dispose();
        core.NavigationStarting += (_, e) =>
        {
            if (!Allowed(e.Uri))
            {
                e.Cancel = true;
                blocked = true;
                timeout.Stop();
                note.Text = L("This window can only open Nexus Mods pages. Use In browser.");
                return;
            }
            generation++;
            blocked = false;
            capture.Enabled = false;
            note.Text = L("Loading Nexus Mods…");
            timeout.Stop();
            timeout.Start();
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Allowed(e.Uri))
                core.Navigate(e.Uri);
            else
                note.Text = L("This sign-in method requires opening Nexus Mods in your regular browser.");
        };
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.NavigationCompleted += async (_, e) =>
        {
            timeout.Stop();
            int g = generation;
            if (win.IsDisposed)
                return;
            var observed = Uri.TryCreate(core.Source, UriKind.Absolute, out var u) ? u.Host : "";
            if (!e.IsSuccess)
            {
                capture.Enabled = false;
                if (!blocked)
                    note.Text = e.HttpStatusCode is 403 or 429 or 503
                        ? L("Nexus didn't open the page (HTTP {0}). Try In browser.", (int)e.HttpStatusCode)
                        : L("Nexus didn't open the page. Try Sign in to Nexus or In browser.");
            }
            else
            {
                string signals = "";
                try
                {
                    signals = await core.ExecuteScriptAsync(
                        "JSON.stringify({login:!!document.querySelector('input[type=password]'),challenge:/just a moment|attention required|access denied/i.test(document.title)||!!document.querySelector('#challenge-form,#cf-challenge-running'),body:!!document.body?.innerText.trim()})"
                    );
                }
                catch (Exception error)
                {
                    DeckLog.Warn("Could not check the history page", error);
                }
                if (win.IsDisposed || g != generation)
                    return;
                var challenge = signals.Contains("challenge\\\":true") || e.HttpStatusCode is 403 or 429 or 503;
                var blank = !signals.Contains("body\\\":true");
                capture.Enabled =
                    IsHistory(core.Source) && !challenge && !blank && e.HttpStatusCode is >= 200 and < 400;
                note.Text =
                    challenge ? L("Nexus requested browser verification. Complete it yourself or click In browser.")
                    : blank ? L("Nexus didn't show the page. Try Sign in to Nexus or In browser.")
                    : capture.Enabled ? L("History is open. Click Import.")
                    : L("Sign in on Nexus Mods, then click Download History.");
                if (loginTest)
                    observed += $"; {e.HttpStatusCode}; " + signals;
            }
            if (loginTest)
            {
                observed += $"; success={e.IsSuccess}; error={e.WebErrorStatus}; import={capture.Enabled}";
                if (firstCheck == null)
                {
                    firstCheck = observed;
                    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "login-qa.txt"), "login: " + observed);
                    core.Navigate(HistoryUrl);
                }
                else
                {
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "login-qa.txt"),
                        "login: " + firstCheck + Environment.NewLine + "history: " + observed
                    );
                    win.Close();
                    Close();
                }
            }
        };
        home.Enabled = login.Enabled = true;
        login.Click += (_, _) => core.Navigate(LoginUrl);
        home.Click += (_, _) => core.Navigate(HistoryUrl);
        capture.Click += async (_, _) =>
        {
            if (!IsHistory(core.Source) || busy || autoSyncRunning)
                return;
            capture.Enabled = false;
            note.Text = L("Reading history…");
            try
            {
                var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", "auto-history.js"));
                var secret = key;
                if (secret.Length > 0)
                {
                    var account = await Request("https://api.nexusmods.com/v1/users/validate.json", secret);
                    var accountId = S(account, "user_id");
                    if (secret != key || !IsHistory(core.Source) || !ulong.TryParse(accountId, out var id) || id == 0)
                        throw new InvalidOperationException(L("Couldn't match the account to your API key."));
                    script =
                        $"(async()=>{{const identity=()=>({HistoryAccountIdScript}); const expected={JsonSerializer.Serialize(accountId)}; if(identity()!==expected)return null; const result=await ({script}); return identity()===expected?result:null;}})()";
                }
                var read = await core.CallDevToolsProtocolMethodAsync(
                    "Runtime.evaluate",
                    JsonSerializer.Serialize(
                        new
                        {
                            expression = script,
                            awaitPromise = true,
                            returnByValue = true,
                        }
                    )
                );
                using var remote = JsonDocument.Parse(read);
                if (remote.RootElement.TryGetProperty("exceptionDetails", out _) || !IsHistory(core.Source))
                    throw new InvalidOperationException(L("Couldn't read the Nexus page."));
                var result = remote
                    .RootElement.GetProperty("result")
                    .GetProperty("value")
                    .Deserialize<HistoryResult>(json);
                if (result == null)
                    throw new InvalidOperationException(L("Sign in to Nexus with the account that owns the API key."));
                await AcceptHistory(result, win);
            }
            catch (Exception ex)
            {
                if (!win.IsDisposed)
                    note.Text = ex.Message;
                else
                    Notice(ex.Message);
            }
            finally
            {
                if (!win.IsDisposed)
                    capture.Enabled = IsHistory(core.Source);
            }
        };
        core.Navigate(loginTest ? LoginUrl : HistoryUrl);
    }

    sealed record NexusFile(
        int id,
        string name,
        string version,
        string category,
        long date,
        long bytes,
        bool primary,
        List<string>? changes = null,
        string? downloaded = null,
        string description = ""
    );

    sealed record FilePicker(
        string uid,
        string title,
        int defaultId,
        List<NexusFile> files,
        bool preferFirefox,
        bool hasFirefox
    );

    readonly Dictionary<string, (DateTime until, FilePicker data)> fileCache = new();
    bool preferFirefox = true;
    bool QaFiles => args.Contains("--qa-files");

    static string? FirefoxPath()
    {
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\firefox.exe";
        foreach (var registry in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var sub = registry.OpenSubKey(path);
            if (sub?.GetValue(null) is string exe && File.Exists(exe.Trim('"')))
                return exe.Trim('"');
        }
        foreach (
            var dir in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            }
        )
        {
            var p = Path.Combine(dir, "Mozilla Firefox", "firefox.exe");
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    readonly Dictionary<string, string> gameIds = new(StringComparer.OrdinalIgnoreCase);

    async Task<string> ResolveGameId(Entry mod, CancellationToken cancel = default)
    {
        if (
            ulong.TryParse(mod.uid, out ulong packed)
            && (packed & uint.MaxValue) == (uint)mod.modId
            && (packed >> 32) > 0
        )
        {
            var fromUid = (packed >> 32).ToString(System.Globalization.CultureInfo.InvariantCulture);
            gameIds[mod.game] = fromUid;
            return fromUid;
        }
        if (gameIds.TryGetValue(mod.game, out var cached))
            return cached;
        const string gameQuery = "query DeckGame($domain:String){game(domainName:$domain){id domainName}}";
        var response = await Request(
            "https://api.nexusmods.com/v2/graphql",
            key,
            new { query = gameQuery, variables = new { domain = mod.game } },
            cancel
        );
        if (
            response.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("game", out var g)
        )
        {
            var id = S(g, "id");
            if (id != "")
            {
                gameIds[mod.game] = id;
                return id;
            }
        }
        return "";
    }

    async Task<FilePicker> GetFiles(Entry mod, bool fresh = false)
    {
        if (mod.modId <= 0 || !ValidGame(mod.game))
            throw new InvalidOperationException(L("Load the mod details with Check for updates first."));
        if (!fresh && fileCache.TryGetValue(mod.uid, out var cache) && cache.until > DateTime.UtcNow)
            return DecorateDownloadedFiles(
                cache.data with
                {
                    preferFirefox = preferFirefox,
                    hasFirefox = FirefoxPath() != null,
                }
            );
        var gameId = await ResolveGameId(mod);
        if (gameId == "")
            throw new InvalidOperationException(L("Nexus couldn't identify the game for this mod."));
        const string query =
            "query DeckFiles($modId:ID!,$gameId:ID!){modFiles(modId:$modId,gameId:$gameId){fileId category primary date name version sizeInBytes modUid changelogText description}}";
        var answer = await Request(
            "https://api.nexusmods.com/v2/graphql",
            key,
            new { query, variables = new { modId = mod.modId.ToString(), gameId } }
        );
        if (
            !answer.TryGetProperty("data", out var root)
            || root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("modFiles", out var nodes)
            || nodes.ValueKind != JsonValueKind.Array
        )
            throw new InvalidOperationException(
                L("Nexus didn't return files for this page. Open Files on the website.")
            );
        var files = ParseOfficialFiles(mod, nodes);
        int defaultId = (
            PrimaryMain(files) ?? files.FirstOrDefault(x => x.category != "OLD_VERSION") ?? files.FirstOrDefault()
        )?.id
            ?? 0;
        var result = new FilePicker(mod.uid, mod.name, defaultId, files, preferFirefox, FirefoxPath() != null);
        fileCache[mod.uid] = (DateTime.UtcNow.AddMinutes(4), result);
        if (catalogReceipts.ContainsKey(mod.uid))
            latestReceiptFiles[mod.uid] = (mod.updated, DateTime.UtcNow.AddHours(24), files);
        return DecorateDownloadedFiles(result);
    }

    static List<NexusFile> ParseOfficialFiles(Entry mod, JsonElement nodes)
    {
        List<NexusFile> files = [];
        foreach (var n in ArrayOf(nodes))
        {
            var category = S(n, "category");
            if (category is not ("MAIN" or "UPDATE" or "OPTIONAL" or "MISCELLANEOUS" or "OLD_VERSION"))
                continue;
            if (!int.TryParse(S(n, "fileId"), out int id) || id <= 0)
                continue;
            if (ulong.TryParse(mod.uid, out _) && S(n, "modUid") != mod.uid)
                continue;
            long.TryParse(S(n, "date"), out long date);
            long.TryParse(S(n, "sizeInBytes"), out long bytes);
            files.Add(
                new NexusFile(
                    id,
                    S(n, "name") is { Length: > 0 } name ? name : L("File {0}", id),
                    S(n, "version"),
                    category,
                    date,
                    bytes,
                    (S(n, "primary") == "1" || Child(n, "primary").ValueKind == JsonValueKind.True),
                    ArrayOf(Child(n, "changelogText"))
                        .Where(x => x.ValueKind == JsonValueKind.String)
                        .Take(20)
                        .Select(x => x.GetString() ?? "")
                        .Where(x => x.Length > 0)
                        .Select(x => x.Length > 8000 ? x[..8000] : x)
                        .ToList(),
                    description: Child(n, "description").ValueKind == JsonValueKind.String
                        ? S(n, "description").Trim()
                        : ""
                )
            );
        }
        return files.DistinctBy(x => x.id).OrderByDescending(x => x.date).ThenByDescending(x => x.id).ToList();
    }

    void StartNexusDownload(Entry mod, int fileId, bool firefox, bool manager = false)
    {
        if (
            !fileCache.TryGetValue(mod.uid, out var known)
            || !known.data.files.Any(f => f.id == fileId)
            || !ValidGame(mod.game)
            || mod.modId <= 0
        )
            throw new InvalidOperationException(L("The file list is out of date. Open it again."));
        string url =
            $"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files&file_id={fileId}"
            + (manager ? "&nmm=1" : "");
        if (QaFiles)
        {
            Send(new { type = "downloadQa", url });
            return;
        }
        var path = firefox ? FirefoxPath() : null;
        if (path is not null)
        {
            var launch = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true };
            launch.ArgumentList.Add("-new-tab");
            launch.ArgumentList.Add(url);
            Process.Start(launch);
        }
        else
            Open(url);
        Notice(L("The selected file is open on Nexus Mods. Finish the download on the website."));
    }

    void Export()
    {
        if (demo || library.Count == 0)
        {
            Notice(L("Import your history first."));
            return;
        }
        using var d = new SaveFileDialog
        {
            FileName = "nexus-deck.csv",
            Filter = "CSV UTF-8|*.csv",
            OverwritePrompt = true,
        };
        if (d.ShowDialog() != DialogResult.OK)
            return;
        static string Q(string? src)
        {
            var s = src ?? "";
            if (s.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
                s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        File.WriteAllLines(
            d.FileName,
            new[]
            {
                string.Join(
                    ';',
                    Q(L("Mod")),
                    Q(L("Game")),
                    Q(L("Version")),
                    Q(L("Downloaded")),
                    Q(L("Updated")),
                    Q(L("Update available"))
                ),
            }.Concat(
                library.Select(x =>
                    string.Join(
                        ';',
                        Q(x.name),
                        Q(x.game),
                        Q(x.version),
                        Q(x.downloaded),
                        Q(x.updated),
                        Q(x.changed?.ToString())
                    )
                )
            ),
            new UTF8Encoding(true)
        );
        Notice(L("CSV saved."));
    }

    sealed record HistoryResult(List<Entry> entries, string? message, string? format = null);

    static List<Entry> Demo() =>
        [
            new(
                "d1",
                "SkyUI",
                "skyrimspecialedition",
                12604,
                "SkyUI Team",
                L("A redesigned interface for inventory, trading, and magic."),
                "",
                "5.2",
                "2026-12-05",
                "2026-12-01",
                true,
                43525
            ),
            new(
                "d2",
                "Cyber Engine Tweaks",
                "cyberpunk2077",
                107,
                "Maximegmd",
                L("Console, settings, and tools for Cyberpunk 2077 mods."),
                "",
                "1.37.0",
                "2026-12-02",
                "2026-12-04",
                false,
                21260
            ),
            new(
                "d3",
                "Party Limit Begone",
                "baldursgate3",
                327,
                "Sildur",
                L("More companions in single-player and co-op."),
                "",
                "2.5",
                "2026-12-06",
                "2026-12-01",
                true,
                8372
            ),
            new(
                "d4",
                "Stardew Valley Expanded",
                "stardewvalley",
                3753,
                "FlashShifter",
                L("New areas, characters, and stories in the valley."),
                "",
                "1.15.8",
                "2026-12-01",
                "2026-12-03",
                false,
                32549
            ),
            new(
                "d5",
                "Immersive HUD",
                "skyrimspecialedition",
                12440,
                "Gopher",
                L("Shows interface elements only when you need them."),
                "",
                "0.2b",
                "2026-11-24",
                "2026-12-02",
                false,
                8481
            ),
            new(
                "d6",
                "Equipment-EX",
                "cyberpunk2077",
                6945,
                "psiberx",
                L("More clothing slots and saved outfits."),
                "",
                "1.6",
                "2026-12-06",
                "2026-12-02",
                true,
                4180
            ),
        ];
}

static class Secrets
{
    [StructLayout(LayoutKind.Sequential)]
    struct Blob
    {
        public int size;
        public IntPtr data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptProtectData(
        ref Blob input,
        string desc,
        IntPtr ent,
        IntPtr r,
        IntPtr prompt,
        int flags,
        out Blob output
    );

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(
        ref Blob input,
        IntPtr desc,
        IntPtr ent,
        IntPtr r,
        IntPtr prompt,
        int flags,
        out Blob output
    );

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr p);

    public static byte[] Protect(string s) => Bytes(Encoding.UTF8.GetBytes(s), true);

    public static string Transform(byte[] b, bool encrypt) => Encoding.UTF8.GetString(Bytes(b, encrypt));

    static byte[] Bytes(byte[] b, bool enc)
    {
        var input = new Blob { size = b.Length, data = Marshal.AllocHGlobal(b.Length) };
        try
        {
            Marshal.Copy(b, 0, input.data, b.Length);
            Blob o;
            bool okay = enc
                ? CryptProtectData(ref input, "Nexus Deck", 0, 0, 0, 1, out o)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, 1, out o);
            if (!okay)
                throw new InvalidOperationException(Deck.L("Windows couldn't process the encrypted key."));
            try
            {
                var bytes = new byte[o.size];
                Marshal.Copy(o.data, bytes, 0, o.size);
                return bytes;
            }
            finally
            {
                LocalFree(o.data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.data);
        }
    }
}
