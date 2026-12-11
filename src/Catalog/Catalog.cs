using System.Text.Json;
using System.Text.RegularExpressions;

sealed record CatalogCard(
    Entry mod,
    string gameName,
    string category,
    long downloads,
    string gameId,
    ModDownloadMark? mark = null,
    string[]? tags = null,
    string picture = "",
    ModAuthor? uploader = null,
    long fileSizeKb = 0
);

sealed partial class Deck
{
    const string CatalogApi = "https://api.nexusmods.com/v2/graphql";
    const int CatalogPageSize = 24;
    readonly Dictionary<string, CatalogCard> catalogCards = new();
    Dictionary<string, Entry> catalogFavorites = new();
    CancellationTokenSource? catalogSearch,
        catalogGames,
        catalogDetails;

    Entry? FindMod(string uid) =>
        library.FirstOrDefault(x => x.uid == uid)
        ?? catalogCards.GetValueOrDefault(uid)?.mod
        ?? catalogFavorites.GetValueOrDefault(uid)
        ?? trackedModCache.GetValueOrDefault(uid)
        ?? recentViewingCards.GetValueOrDefault(uid)
        ?? Demo().FirstOrDefault(x => x.uid == uid);

    IEnumerable<Entry> PinnedCatalog() =>
        catalogFavorites.Values.Where(x => stars.GetValueOrDefault(x.uid) && !library.Any(m => m.uid == x.uid));

    void ToggleStar(string uid, bool qa)
    {
        if (uid.Length is <= 0 or >= 100)
            return;
        stars[uid] = !stars.GetValueOrDefault(uid);
        if (
            stars[uid]
            && !library.Any(x => x.uid == uid)
            && (catalogCards.GetValueOrDefault(uid)?.mod ?? trackedModCache.GetValueOrDefault(uid)) is Entry mod
        )
            catalogFavorites[uid] = mod;
        else if (!stars[uid])
            catalogFavorites.Remove(uid);
        if (!qa)
        {
            Save("stars.json", stars);
            Save("catalog-favorites.json", catalogFavorites);
        }
        State();
    }

    void ClearCatalog()
    {
        catalogSearch?.Cancel();
        catalogGames?.Cancel();
        catalogDetails?.Cancel();
        catalogCards.Clear();
        catalogFavorites.Clear();
        catalogReceipts.Clear();
        viewerMarks.Clear();
        ResetTrackedMods();
        Send(new { type = "catalogReset" });
    }

    static JsonElement Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var found) ? found : default;

    static IEnumerable<JsonElement> ArrayOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray().ToArray() : [];

    static long CatNumber(JsonElement item, string name) =>
        long.TryParse(S(item, name), out var n) ? Math.Max(0, n) : 0;

    static string CatInput(JsonElement item, string name, int max)
    {
        var s = S(item, name).Trim();
        return s.Length > max ? s[..max] : s;
    }

    async Task<JsonElement> CatalogQuery(string query, object variables, string field, CancellationToken cancel)
    {
        var res = await Request(CatalogApi, "", new { query, variables }, cancel);
        var data = Child(Child(res, "data"), field);
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(L("Nexus Mods didn't return catalog data. Try again."));
        return data;
    }

    static string[] CatalogTags(JsonElement item) =>
        ArrayOf(Child(item, "tags"))
            .Where(x => Child(x, "retired").ValueKind != JsonValueKind.True)
            .Select(x => CatInput(x, "name", 120))
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    static object EqualsFilter(string name, string value) =>
        new Dictionary<string, object> { { name, new[] { new { value, op = "EQUALS" } } } };

    async Task CatalogSearch(JsonElement p)
    {
        catalogSearch?.Cancel();
        using var work = new CancellationTokenSource();
        catalogSearch = work;
        string id = CatInput(p, "value", 24),
            game = CatInput(p, "game", 81),
            term = CatInput(p, "term", 100),
            category = CatInput(p, "category", 120),
            tag = CatInput(p, "tag", 120);
        int page = int.TryParse(S(p, "page"), out var n) ? Math.Clamp(n, 0, 415) : 0;
        try
        {
            var filter = new List<object>();
            if (ValidGame(game))
                filter.Add(EqualsFilter("gameDomainName", game));
            ApplyAdvancedCatalogFilters(filter, p, category, tag);
            var author = CatInput(p, "credited", 100);
            if (author.Length > 0)
                filter.Add(EqualsFilter("author", author));
            else if (int.TryParse(S(p, "authorId"), out var authorId) && authorId > 0)
                filter.Add(
                    EqualsFilter("uploaderId", authorId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                );
            string mode = CatInput(p, "mode", 12);
            if (term.Length > 0)
            {
                var names = new { nameStemmed = new[] { new { value = term, op = "MATCHES" } } };
                var creators = new { author = new[] { new { value = term, op = "MATCHES" } } };
                if (mode == "title")
                    filter.Add(names);
                else if (mode == "author")
                    filter.Add(creators);
                else
                    filter.Add(new { filter = new object[] { names, creators }, op = "OR" });
            }
            string sort = CatInput(p, "sort", 20) switch
            {
                "new" => "createdAt",
                "downloads" => "downloads",
                "unique" => "uniqueDownloads",
                "likes" => "endorsements",
                "name" => "name",
                "size" => "size",
                "comments" => "lastComment",
                "relevance" when term.Length > 0 => "relevance",
                _ => "updatedAt",
            };
            var advanced = Child(p, "advanced");
            string direction = CatInput(advanced, "sortDirection", 4) switch
            {
                "ASC" => "ASC",
                "DESC" => "DESC",
                _ => sort == "name" ? "ASC" : "DESC",
            };
            if (int.TryParse(S(advanced, "timeDays"), out var days) && days is 1 or 7 or 14 or 28 or 365)
                filter.Add(
                    CatalogClause(
                        sort == "updatedAt" ? "updatedAt" : "createdAt",
                        DateTimeOffset
                            .UtcNow.AddDays(-days)
                            .ToUnixTimeSeconds()
                            .ToString(System.Globalization.CultureInfo.InvariantCulture),
                        "GTE"
                    )
                );
            const string query =
                "query DeckCatalog($filter:ModsFilter,$sort:[ModsSort!],$offset:Int,$count:Int){mods(filter:$filter,sort:$sort,offset:$offset,count:$count){totalCount nodes{uid modId name author summary thumbnailUrl pictureUrl updatedAt version endorsements downloads fileSize category uploader{memberId name avatar modCount} tags{name retired} game{id domainName name}}}}";
            var result = await CatalogQuery(
                query,
                new
                {
                    filter = new { filter, op = "AND" },
                    sort = new[] { new Dictionary<string, object> { { sort, new { direction } } } },
                    offset = page * CatalogPageSize,
                    count = CatalogPageSize,
                },
                "mods",
                work.Token
            );
            work.Token.ThrowIfCancellationRequested();
            var rows = new List<CatalogCard>();
            foreach (var row in ArrayOf(Child(result, "nodes")))
            {
                var g = Child(row, "game");
                var domain = S(g, "domainName");
                var uid = S(row, "uid");
                if (
                    !ValidGame(domain)
                    || !Regex.IsMatch(uid, @"^\d{1,22}$")
                    || !int.TryParse(S(row, "modId"), out var mid)
                    || mid <= 0
                )
                    continue;
                var picture = S(row, "pictureUrl");
                var cover = S(row, "thumbnailUrl");
                if (cover == "")
                    cover = picture;
                var own = library.FirstOrDefault(x => x.uid == uid);
                var mod = new Entry(
                    uid,
                    S(row, "name"),
                    domain,
                    mid,
                    S(row, "author"),
                    S(row, "summary"),
                    cover,
                    S(row, "version"),
                    S(row, "updatedAt"),
                    own?.downloaded,
                    own?.changed,
                    (int)Math.Min(int.MaxValue, CatNumber(row, "endorsements"))
                );
                var card = new CatalogCard(
                    mod,
                    S(g, "name"),
                    S(row, "category"),
                    CatNumber(row, "downloads"),
                    S(g, "id"),
                    MarkFor(mod),
                    CatalogTags(row),
                    picture,
                    ParseModAuthor(Child(row, "uploader")),
                    CatNumber(row, "fileSize")
                );
                if (catalogCards.Count >= 2500 && !catalogCards.ContainsKey(uid))
                    catalogCards.Remove(catalogCards.Keys.First());
                catalogCards[uid] = card;
                rows.Add(card);
            }
            Send(
                new
                {
                    type = "catalogResults",
                    id,
                    rows,
                    page,
                    total = CatNumber(result, "totalCount"),
                }
            );
            await ReadViewerMarks(rows.Select(x => x.mod.uid), work.Token);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type = "catalogError",
                    id,
                    message = L("Couldn't load the Nexus Mods catalog. Check your connection or try again later."),
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, catalogSearch))
                catalogSearch = null;
        }
    }

    async Task CatalogGames(JsonElement p)
    {
        catalogGames?.Cancel();
        using var work = new CancellationTokenSource();
        catalogGames = work;
        string id = CatInput(p, "value", 24),
            term = CatInput(p, "term", 80);
        int offset = int.TryParse(S(p, "offset"), out var n) ? Math.Clamp(n, 0, 6000) : 0;
        try
        {
            const string q =
                "query DeckGames($filter:GamesSearchFilter,$offset:Int,$sort:[GamesSearchSort!]){games(filter:$filter,offset:$offset,count:60,sort:$sort){totalCount nodes{domainName name modCount}}}";
            bool alphabetical = CatInput(p, "sort", 12) == "name";
            var vars = new Dictionary<string, object>
            {
                { "offset", offset },
                {
                    "sort",
                    new[]
                    {
                        new Dictionary<string, object>
                        {
                            { alphabetical ? "name" : "mods", new { direction = alphabetical ? "ASC" : "DESC" } },
                        },
                    }
                },
            };
            if (term.Length > 0)
                vars["filter"] = new { name = new[] { new { value = term, op = "WILDCARD" } } };
            var result = await CatalogQuery(q, vars, "games", work.Token);
            work.Token.ThrowIfCancellationRequested();
            var rows = ArrayOf(Child(result, "nodes"))
                .Select(x => new
                {
                    domain = S(x, "domainName"),
                    name = S(x, "name"),
                    count = CatNumber(x, "modCount"),
                })
                .Where(x => ValidGame(x.domain))
                .ToArray();
            Send(
                new
                {
                    type = "catalogGames",
                    id,
                    rows,
                    offset,
                    next = offset + 60 < CatNumber(result, "totalCount"),
                }
            );
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type = "catalogGames",
                    id,
                    error = true,
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, catalogGames))
                catalogGames = null;
        }
    }

    async Task CatalogCategories(JsonElement p)
    {
        string game = CatInput(p, "game", 81),
            id = CatInput(p, "value", 24);
        if (game.Length > 0 && !ValidGame(game))
            return;
        try
        {
            const string q =
                "query DeckCategories($filter:ModsFilter){mods(filter:$filter,facets:{categoryName:[],tag:[],languageName:[]},count:1){facetsData}}";
            var filters = new List<object> { new { adultContent = new[] { new { value = false, op = "EQUALS" } } } };
            if (game.Length > 0)
                filters.Add(EqualsFilter("gameDomainName", game));
            var result = await CatalogQuery(q, new { filter = new { filter = filters, op = "AND" } }, "mods", default);
            var facets = Child(result, "facetsData");
            var categories = ReadCatalogFacets(facets, "categoryName");
            var tags = ReadCatalogFacets(facets, "tag");
            var languages = ReadCatalogFacets(facets, "languageName");
            Send(
                new
                {
                    type = "catalogCategories",
                    id,
                    rows = categories.Select(x => x.value).ToArray(),
                    categories,
                    tags,
                    languages,
                }
            );
        }
        catch
        {
            Send(
                new
                {
                    type = "catalogCategories",
                    id,
                    rows = Array.Empty<string>(),
                    tags = Array.Empty<object>(),
                    error = true,
                }
            );
        }
    }

    async Task CatalogDetails(JsonElement p)
    {
        catalogDetails?.Cancel();
        using var work = new CancellationTokenSource();
        catalogDetails = work;
        string uid = CatInput(p, "value", 24),
            id = CatInput(p, "tab", 24);
        var mod = FindMod(uid);
        if (mod is null)
        {
            catalogDetails = null;
            return;
        }
        try
        {
            var gameId = catalogCards.GetValueOrDefault(uid)?.gameId;
            if (string.IsNullOrEmpty(gameId))
                gameId = await ResolveGameId(mod, work.Token);
            if (string.IsNullOrEmpty(gameId))
                throw new InvalidOperationException();
            var q =
                "query DeckDetails($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){description pictureUrl uploader{memberId name avatar modCount} tags{name retired} "
                + RequirementFields
                + "}}";
            var result = await CatalogQuery(q, new { modId = mod.modId.ToString(), gameId }, "mod", work.Token);
            work.Token.ThrowIfCancellationRequested();
            var requirements = ParseRequirements(Child(result, "modRequirements"), mod.game, gameId);
            Send(
                new
                {
                    type = "catalogDetails",
                    id,
                    uid,
                    description = CatInput(result, "description", 160000),
                    requirements,
                    uploader = ParseModAuthor(Child(result, "uploader")),
                    tags = CatalogTags(result),
                    picture = S(result, "pictureUrl"),
                    mark = MarkFor(mod),
                }
            );
            await ReadViewerMarks([uid], work.Token);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type = "catalogDetails",
                    id,
                    uid,
                    error = true,
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, catalogDetails))
                catalogDetails = null;
        }
    }
}
