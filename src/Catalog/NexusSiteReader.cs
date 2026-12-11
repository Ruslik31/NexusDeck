using System.Globalization;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class NexusReaderRoutes
{
    static readonly HashSet<string> Tabs =
    [
        "description",
        "images",
        "videos",
        "articles",
        "docs",
        "posts",
        "forum",
        "bugs",
        "logs",
        "stats",
    ];

    public static bool IsTab(string tab) => Tabs.Contains(tab);

    public static Uri Section(string game, int id, string tab) =>
        new(
            "https://www.nexusmods.com/"
                + Uri.EscapeDataString(game)
                + "/mods/"
                + id.ToString(CultureInfo.InvariantCulture)
                + "?tab="
                + (IsTab(tab) ? tab : "description")
        );
}

sealed partial class Deck
{
    NexusSectionSource? sectionSource;
    CancellationTokenSource? sectionRequest;

    NexusSectionSource SectionSource()
    {
        if (sectionSource is null)
        {
            sectionSource = new NexusSectionSource(ProfileAt("nexus-data-guest"));
            Controls.Add(sectionSource.Control);
            sectionSource.Control.SendToBack();
        }
        return sectionSource;
    }

    readonly Dictionary<string, (DateTime time, JsonElement data)> sectionCache = new();

    async Task LoadNexusSection(JsonElement p)
    {
        var uid = S(p, "uid");
        var tab = S(p, "tab");
        var id = S(p, "value");
        var mod = FindMod(uid);
        if (
            mod is null
            || mod.modId <= 0
            || !ValidGame(mod.game)
            || !NexusReaderRoutes.IsTab(tab)
            || !int.TryParse(id, out int serial)
            || serial <= 0
        )
            return;
        var page = int.TryParse(S(p, "page"), out var pn) ? Math.Clamp(pn, 1, 1000) : 1;
        var item = int.TryParse(S(p, "item"), out var found) && found > 0 ? found : 0;
        sectionRequest?.Cancel();
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        sectionRequest = work;
        var cacheKey = $"{mod.game}/{mod.modId}/{tab}/{page}/{item}";
        try
        {
            JsonElement data;
            if (
                S(p, "fresh") != "1"
                && sectionCache.TryGetValue(cacheKey, out var cached)
                && DateTime.UtcNow - cached.time < TimeSpan.FromMinutes(6)
            )
                data = cached.data;
            else if (tab == "stats")
                data = await QueryNexusStats(mod, work.Token);
            else
                data = await SectionSource().ReadAsync(mod, tab, page, item, work.Token);
            if (
                (S(data, "state") is "ok" or "empty")
                && (!data.TryGetProperty("partial", out var partial) || partial.ValueKind != JsonValueKind.True)
            )
            {
                if (sectionCache.Count >= 90 && !sectionCache.ContainsKey(cacheKey))
                    sectionCache.Remove(sectionCache.Keys.First());
                sectionCache[cacheKey] = (DateTime.UtcNow, data);
            }
            Send(
                new
                {
                    type = "nexusSection",
                    id,
                    uid,
                    tab,
                    data,
                }
            );
        }
        catch (Exception e)
        {
            if (e is not OperationCanceledException)
                DeckLog.Warn("Nexus section '" + tab + "' failed for " + mod.game + "/" + mod.modId, e);
            // Always answer, also when another request replaced this one: the UI ignores ids it no longer waits for.
            Send(
                new
                {
                    type = "nexusSection",
                    id,
                    uid,
                    tab,
                    data = new { state = "unavailable" },
                }
            );
        }
        finally
        {
            if (ReferenceEquals(sectionRequest, work))
                sectionRequest = null;
        }
    }

    async Task<JsonElement> QueryNexusStats(Entry mod, CancellationToken cancel)
    {
        var gid = await ResolveGameId(mod, cancel);
        if (string.IsNullOrEmpty(gid))
            throw new InvalidOperationException();
        const string q =
            "query DeckCounters($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){downloads endorsements createdAt updatedAt version}}";
        var result = await CatalogQuery(
            q,
            new { modId = mod.modId.ToString(CultureInfo.InvariantCulture), gameId = gid },
            "mod",
            cancel
        );
        return JsonSerializer.SerializeToElement(
            new
            {
                state = "ok",
                page = 1,
                pages = 1,
                groups = new[]
                {
                    new
                    {
                        title = L("Mod details"),
                        rows = new[]
                        {
                            new
                            {
                                title = L("Downloads"),
                                info = CatNumber(result, "downloads").ToString("N0", InterfaceCulture),
                                date = "",
                            },
                            new
                            {
                                title = L("Endorsements"),
                                info = CatNumber(result, "endorsements").ToString("N0", InterfaceCulture),
                                date = "",
                            },
                            new
                            {
                                title = L("Current version"),
                                info = S(result, "version"),
                                date = "",
                            },
                            new
                            {
                                title = L("Published on"),
                                info = "",
                                date = S(result, "createdAt"),
                            },
                            new
                            {
                                title = L("Updated"),
                                info = "",
                                date = S(result, "updatedAt"),
                            },
                        },
                    },
                },
            }
        );
    }
}

// The guest collector has no visible surface and no bridge to app or download cookies.
sealed class NexusSectionSource
{
    readonly WebView2 web = new()
    {
        Visible = false,
        Size = new(1024, 840),
        AllowExternalDrop = false,
    };
    public Control Control => web;
    readonly string folder;
    readonly SemaphoreSlim gate = new(1, 1);
    Task? initialization;
    CoreWebView2? core;
    Uri? target;
    bool readingBug;
    Uri? readyDescription;
    DateTime descriptionExpires;

    // The file is one function expression; drop a trailing ';' a formatter may add so "(...)(options)" stays valid.
    readonly string extract = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", "nexus-extract.js"))
        .TrimEnd()
        .TrimEnd(';');

    public NexusSectionSource(string cacheFolder) => folder = cacheFolder;

    async Task Init()
    {
        var env = await CoreWebView2Environment.CreateAsync(null, folder).WaitAsync(TimeSpan.FromSeconds(12));
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        _ = web.Handle;
        await web.EnsureCoreWebView2Async(env, options).WaitAsync(TimeSpan.FromSeconds(12));
        var c = web.CoreWebView2;
        c.Settings.IsWebMessageEnabled = false;
        c.Settings.AreHostObjectsAllowed = false;
        c.Settings.AreDefaultScriptDialogsEnabled = false;
        c.Settings.IsPasswordAutosaveEnabled = false;
        c.Settings.IsGeneralAutofillEnabled = false;
        c.NewWindowRequested += (_, e) => e.Handled = true;
        c.DownloadStarting += (_, e) =>
        {
            e.Handled = true;
            e.Cancel = true;
        };
        c.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        c.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        c.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
        c.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        c.FrameNavigationStarting += (_, e) =>
            e.Cancel =
                e.Uri != "about:blank"
                && !(
                    Uri.TryCreate(e.Uri, UriKind.Absolute, out var frame)
                    && frame.Scheme == "https"
                    && frame.IsDefaultPort
                    && frame.IdnHost == "challenges.cloudflare.com"
                );
        c.NavigationStarting += (_, e) =>
        {
            e.Cancel =
                target is null
                || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
                || uri.Scheme != "https"
                || !uri.IsDefaultPort
                || uri.UserInfo.Length != 0
                || uri.IdnHost is not ("nexusmods.com" or "www.nexusmods.com")
                || uri.AbsolutePath.TrimEnd('/') != target.AbsolutePath.TrimEnd('/')
                || uri.Query != target.Query;
        };
        c.AddWebResourceRequestedFilter(
            "*",
            CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All
        );
        c.WebResourceRequested += (_, e) =>
        {
            // This reader extracts native data, not a rendered site. Media and third-party scripts can delay DOM readiness.
            if (
                e.ResourceContext
                    is CoreWebView2WebResourceContext.Image
                        or CoreWebView2WebResourceContext.Media
                        or CoreWebView2WebResourceContext.Font
                || e.ResourceContext == CoreWebView2WebResourceContext.Script
                    && Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var scriptUri)
                    && !IsSectionScript(scriptUri)
            )
            {
                e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store\r\n");
                return;
            }
            if (e.Request.Method is "GET" or "HEAD" or "OPTIONS")
                return;
            if (
                Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)
                && u.Scheme == "https"
                && u.IsDefaultPort
                && (u.IdnHost is "nexusmods.com" or "www.nexusmods.com" or "challenges.cloudflare.com")
                && u.AbsolutePath.StartsWith("/cdn-cgi/challenge-platform/", StringComparison.Ordinal)
            )
                return;
            if (
                readingBug
                && e.Request.Method == "POST"
                && Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var bug)
                && bug.Scheme == "https"
                && bug.IsDefaultPort
                && bug.IdnHost == "www.nexusmods.com"
                && bug.Query.Length == 0
                && bug.AbsolutePath == "/Core/Libs/Common/Widgets/ModBugReplyList"
            )
                return;
            e.Response = env.CreateWebResourceResponse(null, 405, "Method Not Allowed", "Cache-Control: no-store\r\n");
        };
        core = c;
    }

    static bool IsSectionScript(Uri uri)
    {
        if (uri.Scheme != "https" || !uri.IsDefaultPort)
            return false;
        if (
            uri.IdnHost is "nexusmods.com" or "challenges.cloudflare.com"
            || uri.IdnHost.EndsWith(".nexusmods.com", StringComparison.Ordinal)
        )
            return true;
        // Nexus uses these libraries to initialize its comment/pagination widgets.
        return uri.IdnHost == "cdnjs.cloudflare.com"
            && uri.AbsolutePath
                is "/ajax/libs/PapaParse/5.0.0/papaparse.min.js"
                    or "/ajax/libs/toastr.js/latest/toastr.min.js";
    }

    static JsonElement Error(string state) => JsonSerializer.SerializeToElement(new { state });

    public async Task<JsonElement> ReadAsync(
        Entry mod,
        string tab,
        int page,
        int item,
        CancellationToken cancel,
        string term = ""
    )
    {
        await gate.WaitAsync(cancel);
        try
        {
            if (initialization?.IsFaulted == true)
                initialization = null;
            await (initialization ??= Init()).WaitAsync(cancel);
            var c = core!;
            readingBug = tab == "bugs" && item > 0;
            target = NexusReaderRoutes.Section(mod.game, mod.modId, tab);
            if (tab == "articles" && item > 0)
                target = new Uri(
                    "https://www.nexusmods.com/"
                        + Uri.EscapeDataString(mod.game)
                        + "/articles/"
                        + item.ToString(CultureInfo.InvariantCulture)
                );
            bool relations = tab is "mod-translations" or "mod-dependents";
            bool early = relations || tab is "docs" or "images" or "videos";
            if (!relations || readyDescription != target || descriptionExpires <= DateTime.UtcNow)
            {
                readyDescription = null;
                var completion = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
                var dom = new TaskCompletionSource();
                ulong? navId = null;
                int? documentStatus = null;
                var documentUri = target.AbsoluteUri;
                EventHandler<CoreWebView2WebResourceResponseReceivedEventArgs> response = (_, e) =>
                {
                    if (e.Request.Uri == documentUri)
                        documentStatus = e.Response.StatusCode;
                };
                EventHandler<CoreWebView2NavigationStartingEventArgs> started = (_, e) =>
                {
                    if (!e.Cancel)
                        navId = e.NavigationId;
                };
                EventHandler<CoreWebView2NavigationCompletedEventArgs> done = (_, e) =>
                {
                    if (e.NavigationId == navId)
                        completion.TrySetResult(e);
                };
                EventHandler<CoreWebView2DOMContentLoadedEventArgs> ready = (_, e) =>
                {
                    if (e.NavigationId == navId)
                        dom.TrySetResult();
                };
                c.NavigationStarting += started;
                c.NavigationCompleted += done;
                if (early)
                    c.DOMContentLoaded += ready;
                if (early && !relations)
                    c.WebResourceResponseReceived += response;
                try
                {
                    c.Navigate(target.AbsoluteUri);
                    bool domFirst =
                        early && await Task.WhenAny(completion.Task, dom.Task).WaitAsync(cancel) != completion.Task;
                    // Relations extractors detect error pages themselves. Other tabs would read a 403/404 page as empty,
                    // so they use the early DOM only when the document is known to have loaded with a success status.
                    if (domFirst && !relations && documentStatus is not (>= 200 and < 300))
                        domFirst = false;
                    if (!domFirst)
                    {
                        var result = await completion.Task.WaitAsync(cancel);
                        if (!result.IsSuccess || result.HttpStatusCode >= 400)
                            return Error(result.HttpStatusCode is 401 or 403 ? "blocked" : "unavailable");
                    }
                }
                finally
                {
                    c.NavigationStarting -= started;
                    c.NavigationCompleted -= done;
                    if (early)
                        c.DOMContentLoaded -= ready;
                    if (early && !relations)
                        c.WebResourceResponseReceived -= response;
                }
            }
            cancel.ThrowIfCancellationRequested();
            var token = Guid.NewGuid().ToString("N");
            var options = JsonSerializer.Serialize(
                new
                {
                    tab,
                    page,
                    item,
                    token,
                    modId = mod.modId,
                    term,
                }
            );
            await c.ExecuteScriptAsync("(" + extract + ")(" + options + ")").WaitAsync(cancel);
            // Allow the bounded page fetch and optional emoticon reads to finish within the outer cancellation deadline.
            for (int i = 0; i < 100; i++)
            {
                if (i > 0)
                    await Task.Delay(100, cancel);
                var raw = await c.ExecuteScriptAsync(
                        "window.__deckParsed?.token==="
                            + JsonSerializer.Serialize(token)
                            + "?window.__deckParsed?.data:null"
                    )
                    .WaitAsync(cancel);
                if (raw == "null" || raw.Length > 700000)
                    continue;
                var data = JsonSerializer.Deserialize<JsonElement>(raw);
                if (relations && data.TryGetProperty("state", out var state) && state.GetString() is "ok" or "empty")
                {
                    readyDescription = target;
                    descriptionExpires = DateTime.UtcNow.AddMinutes(2);
                }
                return data;
            }
            return Error("unavailable");
        }
        finally
        {
            try
            {
                if (cancel.IsCancellationRequested)
                {
                    readyDescription = null;
                    core?.Stop();
                }
            }
            catch (Exception e)
            {
                DeckLog.Warn("Could not stop the section reader", e);
            }
            readingBug = false;
            gate.Release();
        }
    }
}
