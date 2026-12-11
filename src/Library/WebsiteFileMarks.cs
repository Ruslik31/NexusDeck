using System.Globalization;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Deck
{
    const string FileBadgeScript = """
        wanted => {
         const root = document.querySelector('.tabcontent-mod-page');
         if (!root || !Array.isArray(wanted)) return [];
         const known = new Set(wanted);
         const found = [];
         for (const row of root.querySelectorAll('dt[data-id]')) {
          if (!/^[1-9]\d{0,9}$/.test(row.dataset.id)) continue;
          const id = Number(row.dataset.id);
          if (!known.has(id)) continue;
          for (const badge of row.querySelectorAll(':scope > div > i[title]')) {
           if (badge.closest('dt') !== row) continue;
           const m = badge.title.trim().match(/^You downloaded this mod file on (\d{1,2} [A-Z][a-z]{2} \d{4})[.]?$/);
           if (!m) continue;
           found.push({id,date:m[1]});
           known.delete(id);
           break;
          }
          if (!known.size) break;
         }
         return found;
        }
        """;

    sealed record WebsiteFileBadge(int fileId, string downloaded);

    sealed record FileBadgeCache(DateTime valid, IReadOnlyList<WebsiteFileBadge> marks);

    readonly Dictionary<string, FileBadgeCache> websiteFileMarks = new();
    readonly Dictionary<string, Task<IReadOnlyList<WebsiteFileBadge>>> websiteFileRequests = new();
    readonly SemaphoreSlim websiteFileGate = new(1, 1);
    int websiteFileGeneration;
    bool websiteFileReadSuspended;

    void ClearWebsiteFileMarks()
    {
        websiteFileGeneration++;
        websiteFileMarks.Clear();
        websiteFileRequests.Clear();
        Send(new { type = "siteFileMarksReset" });
    }

    static string FilesPageUrl(Entry mod) => $"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files";

    static bool IsExactFilesPage(string raw, Entry mod) =>
        Uri.TryCreate(raw, UriKind.Absolute, out var page)
        && page.Scheme == "https"
        && page.Host == "www.nexusmods.com"
        && page.IsDefaultPort
        && page.UserInfo.Length == 0
        && page.AbsolutePath == $"/{mod.game}/mods/{mod.modId}"
        && page.Query == "?tab=files"
        && page.Fragment.Length == 0;

    static IReadOnlyList<WebsiteFileBadge> ParseWebsiteFileMarks(JsonElement value, IEnumerable<int> wanted)
    {
        var known = wanted.ToHashSet();
        var marks = new List<WebsiteFileBadge>();
        foreach (var row in ArrayOf(value))
        {
            var id = Child(row, "id");
            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out int fileId) || !known.Contains(fileId))
                continue;
            if (
                !DateOnly.TryParseExact(
                    S(row, "date"),
                    ["d MMM yyyy", "dd MMM yyyy"],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date
                )
            )
                continue;
            known.Remove(fileId);
            marks.Add(new(fileId, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }
        return marks;
    }

    async Task SendWebsiteFileMarks(string uid, string requestId, string scope)
    {
        if (
            scope is not ("catalog" or "library")
            || requestId.Length is < 1 or > 12
            || !requestId.All(char.IsAsciiDigit)
        )
            return;
        var mod = FindMod(uid);
        if (mod is null || mod.modId <= 0 || !ValidGame(mod.game) || !fileCache.TryGetValue(uid, out var known))
            return;
        var ids = known.data.files.Select(x => x.id).Where(x => x > 0).Distinct().Take(1000).ToArray();
        if (
            ids.Length == 0
            || key.Length == 0
            || IsDisposed
            || websiteFileReadSuspended
            || session != null
            || !Directory.Exists(ProfileAt("nexus-session"))
        )
            return;
        var generation = websiteFileGeneration;
        var fingerprint = string.Join(",", ids.Order());
        var cacheId = mod.game + "/" + mod.modId + ":" + fingerprint;
        if (!websiteFileMarks.TryGetValue(cacheId, out var cached) || cached.valid < DateTime.UtcNow)
        {
            if (!websiteFileRequests.TryGetValue(cacheId, out var task))
            {
                if (websiteFileRequests.Count >= 4)
                    return;
                task = ReadWebsiteFileMarks(mod, ids, generation);
                websiteFileRequests[cacheId] = task;
            }
            var marks = await task;
            if (generation != websiteFileGeneration || IsDisposed)
                return;
            websiteFileRequests.Remove(cacheId);
            if (websiteFileMarks.Count >= 80)
                websiteFileMarks.Remove(websiteFileMarks.MinBy(x => x.Value.valid).Key);
            cached = new(DateTime.UtcNow.AddSeconds(marks.Count == 0 ? 25 : 180), marks);
            websiteFileMarks[cacheId] = cached;
        }
        if (cached.marks.Count != 0 && generation == websiteFileGeneration && !IsDisposed)
            Send(
                new
                {
                    type = "siteFileMarks",
                    uid,
                    id = requestId,
                    scope,
                    rows = cached.marks,
                }
            );
    }

    async Task<IReadOnlyList<WebsiteFileBadge>> ReadWebsiteFileMarks(Entry mod, int[] ids, int generation)
    {
        var secret = key;
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var cancel = budget.Token;
        using var site = new WebView2
        {
            Bounds = new Rectangle(0, 0, Math.Max(900, ClientSize.Width), Math.Max(650, ClientSize.Height)),
            TabStop = false,
        };
        bool entered = false;
        bool Valid() =>
            !IsDisposed
            && !websiteFileReadSuspended
            && secret == key
            && generation == websiteFileGeneration
            && session == null;
        try
        {
            if (!Valid() || !await websiteFileGate.WaitAsync(TimeSpan.FromSeconds(3), cancel))
                return [];
            entered = true;
            if (!Valid())
                return [];
            Controls.Add(site);
            site.SendToBack();
            var env = await CoreWebView2Environment.CreateAsync(null, ProfileAt("nexus-session")).WaitAsync(cancel);
            await site.EnsureCoreWebView2Async(env).WaitAsync(cancel);
            var web = site.CoreWebView2;
            web.Settings.IsWebMessageEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.DownloadStarting += (_, e) =>
            {
                e.Handled = true;
                e.Cancel = true;
            };
            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var navigations = 0;
            web.NavigationStarting += (_, e) =>
            {
                ++navigations;
                if (!IsExactFilesPage(e.Uri, mod))
                {
                    e.Cancel = true;
                    loaded.TrySetResult(false);
                }
            };
            web.NavigationCompleted += (_, e) =>
                loaded.TrySetResult(
                    e.IsSuccess && e.HttpStatusCode is >= 200 and < 300 && IsExactFilesPage(web.Source, mod)
                );
            web.Navigate(FilesPageUrl(mod));
            if (!await loaded.Task.WaitAsync(cancel) || !Valid())
                return [];
            var loadedGeneration = navigations;

            string? accountId = null;
            for (int attempts = 0; attempts < 8 && accountId == null; attempts++)
            {
                if (!Valid() || navigations != loadedGeneration || !IsExactFilesPage(web.Source, mod))
                    return [];
                var found = await web.ExecuteScriptAsync(HistoryAccountIdScript).WaitAsync(cancel);
                accountId = JsonSerializer.Deserialize<string>(found);
                if (accountId == null)
                    await Task.Delay(250, cancel);
            }
            if (accountId == null)
                return [];
            var account = await Request("https://api.nexusmods.com/v1/users/validate.json", secret, cancel: cancel);
            var apiId = Child(account, "user_id");
            if (
                apiId.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)
                || !ulong.TryParse(
                    apiId.ToString(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out ulong confirmed
                )
                || confirmed == 0
                || !string.Equals(confirmed.ToString(CultureInfo.InvariantCulture), accountId, StringComparison.Ordinal)
                || !Valid()
                || navigations != loadedGeneration
                || !IsExactFilesPage(web.Source, mod)
            )
                return [];

            var value = await web.ExecuteScriptAsync(
                    $"(()=>{{const expected={JsonSerializer.Serialize(accountId)};if(({HistoryAccountIdScript})!==expected)return null;return ({FileBadgeScript})({JsonSerializer.Serialize(ids)});}})()"
                )
                .WaitAsync(cancel);
            if (!Valid() || navigations != loadedGeneration || !IsExactFilesPage(web.Source, mod))
                return [];
            using var result = JsonDocument.Parse(value);
            return ParseWebsiteFileMarks(result.RootElement, ids);
        }
        catch (Exception e)
            when (e
                    is HttpRequestException
                        or InvalidOperationException
                        or OperationCanceledException
                        or System.Runtime.InteropServices.COMException
                        or JsonException
                        or IOException
                        or TimeoutException
            )
        {
            return [];
        }
        finally
        {
            if (!IsDisposed)
                Controls.Remove(site);
            if (entered)
                websiteFileGate.Release();
        }
    }
}
