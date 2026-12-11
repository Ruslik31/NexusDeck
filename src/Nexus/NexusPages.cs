using System.Globalization;
using System.Text.Json;
using static NexusJson;

/// <summary>One read of a page of the Nexus website. The real source is a hidden guest WebView2.</summary>
interface INexusPageSource
{
    Task<JsonElement> ReadAsync(Entry mod, string tab, int page, int item, CancellationToken cancel, string term = "");
}

/// <summary>
/// The Nexus mod-page tabs Deck shows: sections read from the website (cached), the stats from the API, the
/// translations list, and dependents from the website with an API fallback. Used on the UI thread only.
/// Results are JSON the UI reads as they are: { state: "ok" | "empty" | "unavailable" | ..., ... }.
/// </summary>
sealed class NexusPages
{
    const int RelationsPageSize = 24;
    const int RelationBatchSize = 80;
    const int RelationSearchLimit = 8000;
    const string RelationFields = "totalCount nodes{modId modName gameId notes}";
    static readonly TimeSpan SectionLifetime = TimeSpan.FromMinutes(6);

    public sealed record RelationRow(string title, string url, string notes);

    sealed record RelationSearchCache(DateTime expires, long total, List<RelationRow> rows);

    readonly Func<INexusPageSource> source;
    readonly NexusApiClient api;
    readonly TimeSpan siteBudget;
    readonly TimeSpan retryDelay;
    readonly Func<DateTime> now;

    readonly Dictionary<string, (DateTime time, JsonElement data)> sectionCache = new();
    readonly Dictionary<string, RelationSearchCache> relationSearchCache = new();
    readonly Dictionary<string, (DateTime expires, JsonElement data)> modTranslations = new();
    readonly Dictionary<(string uid, int page, string term), (DateTime expires, JsonElement data)> fullRelationsPages =
        new();

    /// <param name="source">Created on first use: the WebView is only made when a page is read.</param>
    /// <param name="siteBudget">How long the dependents site read may take before the API fallback (8 s).</param>
    /// <param name="retryDelay">The wait before the one retry of an "unavailable" dependents read (250 ms).</param>
    public NexusPages(
        Func<INexusPageSource> source,
        NexusApiClient api,
        TimeSpan? siteBudget = null,
        TimeSpan? retryDelay = null,
        Func<DateTime>? now = null
    )
    {
        this.source = source;
        this.api = api;
        this.siteBudget = siteBudget ?? TimeSpan.FromSeconds(8);
        this.retryDelay = retryDelay ?? TimeSpan.FromMilliseconds(250);
        this.now = now ?? (() => DateTime.UtcNow);
    }

    public static object Unavailable() => new { state = "unavailable" };

    /// <summary>A tab of the mod page. "ok" and "empty" results that are not partial are kept 6 minutes from
    /// their last use; <paramref name="fresh"/> skips the cache.</summary>
    public async Task<JsonElement> LoadSectionAsync(
        Entry mod,
        string tab,
        int page,
        int item,
        bool fresh,
        CancellationToken cancel
    )
    {
        var cacheKey = $"{mod.game}/{mod.modId}/{tab}/{page}/{item}";
        JsonElement data;
        if (!fresh && sectionCache.TryGetValue(cacheKey, out var cached) && now() - cached.time < SectionLifetime)
            data = cached.data;
        else if (tab == "stats")
            data = await QueryStatsAsync(mod, cancel);
        else
            data = await source().ReadAsync(mod, tab, page, item, cancel);
        if (
            (S(data, "state") is "ok" or "empty")
            && (!data.TryGetProperty("partial", out var partial) || partial.ValueKind != JsonValueKind.True)
        )
        {
            if (sectionCache.Count >= 90 && !sectionCache.ContainsKey(cacheKey))
                sectionCache.Remove(sectionCache.Keys.First());
            sectionCache[cacheKey] = (now(), data);
        }
        return data;
    }

    /// <summary>The translations listed on the mod page; "ok" and "empty" lists are kept 6 minutes.</summary>
    public async Task<object> LoadTranslationsAsync(Entry mod, CancellationToken cancel)
    {
        if (!modTranslations.TryGetValue(mod.uid, out var cached) || cached.expires <= now())
        {
            var data = await source().ReadAsync(mod, "mod-translations", 1, 0, cancel);
            cached = (now().AddMinutes(6), data);
            if (S(data, "state") is "ok" or "empty")
            {
                if (modTranslations.Count >= 40 && !modTranslations.ContainsKey(mod.uid))
                    modTranslations.Remove(modTranslations.Keys.First());
                modTranslations[mod.uid] = cached;
            }
        }
        cancel.ThrowIfCancellationRequested();
        return new
        {
            state = S(cached.data, "state"),
            rows = Child(cached.data, "rows").ValueKind == JsonValueKind.Array
                ? Child(cached.data, "rows")
                : JsonSerializer.SerializeToElement(Array.Empty<object>()),
        };
    }

    /// <summary>Whether the translations list last read for <paramref name="uid"/> includes this mod.</summary>
    public bool ListsTranslation(string uid, string game, long modId) =>
        modTranslations.TryGetValue(uid, out var translations)
        && ArrayOf(Child(translations.data, "rows"))
            .Any(row => S(row, "game") == game && Number(row, "modId") == modId);

    /// <summary>
    /// A page of the mods that require this one. The website is read first (kept 3 minutes); when it doesn't
    /// answer in time, the API is asked instead (apiFallback). An API search reads up to 8000 dependents, kept
    /// 5 minutes, and is partial past that.
    /// </summary>
    public async Task<object> LoadDependentsAsync(Entry mod, int page, string term, CancellationToken cancel)
    {
        var cacheKey = (mod.uid, page, term);
        JsonElement web;
        if (fullRelationsPages.TryGetValue(cacheKey, out var full) && full.expires > now())
            web = full.data;
        else
        {
            web = default;
            using var primary = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            primary.CancelAfter(siteBudget);
            try
            {
                var site = source();
                web = await site.ReadAsync(mod, "mod-dependents", page, 0, primary.Token, term);
                // A short-lived site error should not immediately downgrade to the incomplete API.
                // Do not retry denied responses or extend the request's original budget.
                if (S(web, "state") == "unavailable")
                {
                    await Task.Delay(retryDelay, primary.Token);
                    web = await site.ReadAsync(mod, "mod-dependents", page, 0, primary.Token, term);
                }
            }
            catch when (!cancel.IsCancellationRequested) { }
            if (S(web, "state") is "ok" or "empty")
            {
                if (fullRelationsPages.Count >= 80 && !fullRelationsPages.ContainsKey(cacheKey))
                    fullRelationsPages.Remove(fullRelationsPages.Keys.First());
                fullRelationsPages[cacheKey] = (now().AddMinutes(3), web);
            }
        }
        cancel.ThrowIfCancellationRequested();
        if (S(web, "state") is "ok" or "empty")
        {
            return new
            {
                state = S(web, "state"),
                rows = Child(web, "rows"),
                total = Child(web, "total"),
                page,
                pages = Math.Clamp((int)Number(web, "pages"), 1, 10000),
                partial = false,
            };
        }
        var gid = await api.ResolveGameIdAsync(mod, cancel);
        if (!uint.TryParse(gid, out uint numericGame) || numericGame == 0)
            throw new InvalidOperationException();
        RelationRow[] rows;
        long total;
        bool partial = false;
        if (term.Length == 0)
        {
            var block = (await FetchRelations(mod, gid, (page - 1) * RelationsPageSize, RelationsPageSize, 1, cancel))[
                0
            ];
            total = Number(block, "totalCount");
            rows = ParseRelations(block, mod.game, numericGame).ToArray();
        }
        else
        {
            if (!relationSearchCache.TryGetValue(mod.uid, out var cache) || cache.expires <= now())
            {
                var first = (await FetchRelations(mod, gid, 0, RelationBatchSize, 1, cancel))[0];
                var corpusTotal = Number(first, "totalCount");
                var dataset = ParseRelations(first, mod.game, numericGame).ToList();
                var cap = (int)Math.Min(corpusTotal, RelationSearchLimit);
                for (var offset = RelationBatchSize; offset < cap; offset += RelationBatchSize * 8)
                {
                    var groups = Math.Min(8, (cap - offset + RelationBatchSize - 1) / RelationBatchSize);
                    var blocks = await FetchRelations(mod, gid, offset, RelationBatchSize, groups, cancel);
                    foreach (var block in blocks)
                        dataset.AddRange(ParseRelations(block, mod.game, numericGame));
                }
                cache = new(now().AddMinutes(5), corpusTotal, dataset);
                if (relationSearchCache.Count >= 6 && !relationSearchCache.ContainsKey(mod.uid))
                    relationSearchCache.Remove(relationSearchCache.Keys.First());
                relationSearchCache[mod.uid] = cache;
            }
            partial = cache.total > RelationSearchLimit;
            var filtered = cache.rows.Where(x => x.title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
            total = filtered.LongLength;
            rows = filtered.Skip((page - 1) * RelationsPageSize).Take(RelationsPageSize).ToArray();
        }
        cancel.ThrowIfCancellationRequested();
        return new
        {
            state = rows.Length > 0 ? "ok" : "empty",
            rows,
            total,
            page,
            pages = Math.Clamp((int)Math.Min(10000, (total + RelationsPageSize - 1) / RelationsPageSize), 1, 10000),
            partial,
            apiFallback = true,
        };
    }

    async Task<JsonElement[]> FetchRelations(
        Entry mod,
        string gameId,
        int offset,
        int size,
        int groups,
        CancellationToken cancel
    )
    {
        // GraphQL returns at most 80 per alias. Aliases batch offset reads without increasing
        // the depth of the query or issuing dozens of concurrent requests on search.
        var fields = string.Join(
            ' ',
            Enumerable
                .Range(0, groups)
                .Select(i => $"p{i}:modsRequiringThisMod(offset:{offset + i * size},count:{size}){{{RelationFields}}}")
        );
        var q =
            "query DeckDependents($m:ID!,$g:ID!){mod(modId:$m,gameId:$g){modRequirements(skipDisabledRequirements:true){"
            + fields
            + "}}}";
        var result = Child(
            await api.CatalogQueryAsync(
                q,
                new { m = mod.modId.ToString(CultureInfo.InvariantCulture), g = gameId },
                "mod",
                cancel
            ),
            "modRequirements"
        );
        var blocks = Enumerable.Range(0, groups).Select(i => Child(result, "p" + i)).ToArray();
        if (blocks.Any(x => Child(x, "nodes").ValueKind != JsonValueKind.Array))
            throw new InvalidOperationException();
        return blocks;
    }

    static IEnumerable<RelationRow> ParseRelations(JsonElement block, string game, uint gameId)
    {
        foreach (var row in ArrayOf(Child(block, "nodes")))
        {
            var title = Input(row, "modName", 240);
            if (title == "")
                continue;
            string url = "";
            if (
                uint.TryParse(S(row, "gameId"), out var neighbourGame)
                && neighbourGame == gameId
                && int.TryParse(S(row, "modId"), out var modId)
                && modId > 0
            )
                url = $"https://www.nexusmods.com/{game}/mods/{modId}";
            yield return new(title, url, Input(row, "notes", 3000));
        }
    }

    async Task<JsonElement> QueryStatsAsync(Entry mod, CancellationToken cancel)
    {
        var gid = await api.ResolveGameIdAsync(mod, cancel);
        if (string.IsNullOrEmpty(gid))
            throw new InvalidOperationException();
        const string q =
            "query DeckCounters($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){downloads endorsements createdAt updatedAt version}}";
        var result = await api.CatalogQueryAsync(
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
                        title = Deck.L("Mod details"),
                        rows = new[]
                        {
                            new
                            {
                                title = Deck.L("Downloads"),
                                info = Number(result, "downloads").ToString("N0", Deck.InterfaceCulture),
                                date = "",
                            },
                            new
                            {
                                title = Deck.L("Endorsements"),
                                info = Number(result, "endorsements").ToString("N0", Deck.InterfaceCulture),
                                date = "",
                            },
                            new
                            {
                                title = Deck.L("Current version"),
                                info = S(result, "version"),
                                date = "",
                            },
                            new
                            {
                                title = Deck.L("Published on"),
                                info = "",
                                date = S(result, "createdAt"),
                            },
                            new
                            {
                                title = Deck.L("Updated"),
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
