using System.Globalization;
using System.Text.Json;

sealed partial class Deck
{
    const int RelationsPageSize = 24;
    const int RelationBatchSize = 80;
    const int RelationSearchLimit = 8000;
    const string RelationFields = "totalCount nodes{modId modName gameId notes}";

    sealed record RelationRow(string title, string url, string notes);

    sealed record RelationSearchCache(DateTime expires, long total, List<RelationRow> rows);

    readonly Dictionary<string, RelationSearchCache> relationSearchCache = new();
    readonly Dictionary<string, (DateTime expires, JsonElement data)> modTranslations = new();
    readonly Dictionary<(string uid, int page, string term), (DateTime expires, JsonElement data)> fullRelationsPages =
        new();

    async Task LoadModRelations(JsonElement request)
    {
        var uid = CatInput(request, "uid", 120);
        var id = CatInput(request, "value", 48);
        var kind = S(request, "kind");
        if (!DependencyRequestId(id) || kind is not ("translations" or "dependents"))
            return;
        var mod = FindMod(uid);
        if (mod is null || mod.modId <= 0 || !ValidGame(mod.game))
        {
            Send(
                new
                {
                    type = "modRelations",
                    id,
                    uid,
                    kind,
                    state = "unavailable",
                }
            );
            return;
        }
        sectionRequest?.Cancel();
        // The site read may use 8 s; the API fallback needs the rest to search large dependent lists.
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        sectionRequest = work;
        try
        {
            if (kind == "translations")
            {
                if (!modTranslations.TryGetValue(uid, out var cached) || cached.expires <= DateTime.UtcNow)
                {
                    var data = await SectionSource().ReadAsync(mod, "mod-translations", 1, 0, work.Token);
                    cached = (DateTime.UtcNow.AddMinutes(6), data);
                    if (S(data, "state") is "ok" or "empty")
                    {
                        if (modTranslations.Count >= 40 && !modTranslations.ContainsKey(uid))
                            modTranslations.Remove(modTranslations.Keys.First());
                        modTranslations[uid] = cached;
                    }
                }
                work.Token.ThrowIfCancellationRequested();
                Send(
                    new
                    {
                        type = "modRelations",
                        id,
                        uid,
                        kind,
                        state = S(cached.data, "state"),
                        rows = Child(cached.data, "rows").ValueKind == JsonValueKind.Array
                            ? Child(cached.data, "rows")
                            : JsonSerializer.SerializeToElement(Array.Empty<object>()),
                    }
                );
                return;
            }
            var term = CatInput(request, "term", 100);
            var page = int.TryParse(S(request, "page"), out var p) ? Math.Clamp(p, 1, 10000) : 1;
            var cacheKey = (uid, page, term);
            JsonElement web;
            if (fullRelationsPages.TryGetValue(cacheKey, out var full) && full.expires > DateTime.UtcNow)
                web = full.data;
            else
            {
                web = default;
                using var primary = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
                primary.CancelAfter(TimeSpan.FromSeconds(8));
                try
                {
                    var source = SectionSource();
                    web = await source.ReadAsync(mod, "mod-dependents", page, 0, primary.Token, term);
                    // A short-lived site error should not immediately downgrade to the incomplete API.
                    // Do not retry denied responses or extend the request's original budget.
                    if (S(web, "state") == "unavailable")
                    {
                        await Task.Delay(250, primary.Token);
                        web = await source.ReadAsync(mod, "mod-dependents", page, 0, primary.Token, term);
                    }
                }
                catch when (!work.IsCancellationRequested) { }
                if (S(web, "state") is "ok" or "empty")
                {
                    if (fullRelationsPages.Count >= 80 && !fullRelationsPages.ContainsKey(cacheKey))
                        fullRelationsPages.Remove(fullRelationsPages.Keys.First());
                    fullRelationsPages[cacheKey] = (DateTime.UtcNow.AddMinutes(3), web);
                }
            }
            work.Token.ThrowIfCancellationRequested();
            if (S(web, "state") is "ok" or "empty")
            {
                Send(
                    new
                    {
                        type = "modRelations",
                        id,
                        uid,
                        kind,
                        state = S(web, "state"),
                        rows = Child(web, "rows"),
                        total = Child(web, "total"),
                        page,
                        pages = Math.Clamp((int)CatNumber(web, "pages"), 1, 10000),
                        partial = false,
                    }
                );
                return;
            }
            var gid = await ResolveGameId(mod, work.Token);
            if (!uint.TryParse(gid, out uint numericGame) || numericGame == 0)
                throw new InvalidOperationException();
            RelationRow[] rows;
            long total;
            bool partial = false;
            if (term.Length == 0)
            {
                var block = (
                    await FetchRelations(mod, gid, (page - 1) * RelationsPageSize, RelationsPageSize, 1, work.Token)
                )[0];
                total = CatNumber(block, "totalCount");
                rows = ParseRelations(block, mod.game, numericGame).ToArray();
            }
            else
            {
                if (!relationSearchCache.TryGetValue(uid, out var cache) || cache.expires <= DateTime.UtcNow)
                {
                    var first = (await FetchRelations(mod, gid, 0, RelationBatchSize, 1, work.Token))[0];
                    var corpusTotal = CatNumber(first, "totalCount");
                    var dataset = ParseRelations(first, mod.game, numericGame).ToList();
                    var cap = (int)Math.Min(corpusTotal, RelationSearchLimit);
                    for (var offset = RelationBatchSize; offset < cap; offset += RelationBatchSize * 8)
                    {
                        var groups = Math.Min(8, (cap - offset + RelationBatchSize - 1) / RelationBatchSize);
                        var blocks = await FetchRelations(mod, gid, offset, RelationBatchSize, groups, work.Token);
                        foreach (var block in blocks)
                            dataset.AddRange(ParseRelations(block, mod.game, numericGame));
                    }
                    cache = new(DateTime.UtcNow.AddMinutes(5), corpusTotal, dataset);
                    if (relationSearchCache.Count >= 6 && !relationSearchCache.ContainsKey(uid))
                        relationSearchCache.Remove(relationSearchCache.Keys.First());
                    relationSearchCache[uid] = cache;
                }
                partial = cache.total > RelationSearchLimit;
                var filtered = cache
                    .rows.Where(x => x.title.Contains(term, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                total = filtered.LongLength;
                rows = filtered.Skip((page - 1) * RelationsPageSize).Take(RelationsPageSize).ToArray();
            }
            work.Token.ThrowIfCancellationRequested();
            Send(
                new
                {
                    type = "modRelations",
                    id,
                    uid,
                    kind,
                    state = rows.Length > 0 ? "ok" : "empty",
                    rows,
                    total,
                    page,
                    pages = Math.Clamp(
                        (int)Math.Min(10000, (total + RelationsPageSize - 1) / RelationsPageSize),
                        1,
                        10000
                    ),
                    partial,
                    apiFallback = true,
                }
            );
        }
        // Always answer, also when another request replaced this one: the UI ignores ids it no longer waits for.
        catch (Exception e)
        {
            if (e is not OperationCanceledException)
                DeckLog.Warn("Mod " + kind + " failed for " + mod.game + "/" + mod.modId, e);
            Send(
                new
                {
                    type = "modRelations",
                    id,
                    uid,
                    kind,
                    state = "unavailable",
                }
            );
        }
        finally
        {
            if (ReferenceEquals(sectionRequest, work))
                sectionRequest = null;
        }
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
            await CatalogQuery(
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
            var title = CatInput(row, "modName", 240);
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
            yield return new(title, url, CatInput(row, "notes", 3000));
        }
    }

    async Task ResolveModTranslation(JsonElement request)
    {
        var uid = CatInput(request, "uid", 120);
        var id = CatInput(request, "value", 48);
        var game = CatInput(request, "game", 81);
        if (!DependencyRequestId(id))
            return;
        void Err() =>
            Send(
                new
                {
                    type = "modTranslationResolved",
                    id,
                    uid,
                    error = true,
                }
            );
        if (
            !ValidGame(game)
            || !int.TryParse(S(request, "modId"), out var modId)
            || modId <= 0
            || !modTranslations.TryGetValue(uid, out var translations)
            || !ArrayOf(Child(translations.data, "rows"))
                .Any(row => S(row, "game") == game && CatNumber(row, "modId") == modId)
        )
        {
            Err();
            return;
        }
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(16));
        try
        {
            var card = await FindLinkedCard(game, modId, work.Token);
            Send(
                new
                {
                    type = "modTranslationResolved",
                    id,
                    uid,
                    card,
                }
            );
        }
        catch
        {
            Err();
        }
    }
}
